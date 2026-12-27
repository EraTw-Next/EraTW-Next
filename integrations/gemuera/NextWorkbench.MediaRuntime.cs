#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // Main-thread projection only. No VM references, source text, resource loader or audio ownership.
    // File identifies the rendered image. PresetFile is the stable day token of
    // an exact room's set, including when the displayed file is a night image.
    private sealed record MediaPicture(string File, string Label, bool External = false, string? PresetFile = null,
        string? Sha256 = null, int? Season = null, string? Light = null);
    private readonly HashSet<string> _ambiguousScenes = new(StringComparer.Ordinal);
    private sealed record SceneSet(string Label, string Day, string Dusk, string Night, bool Automatic,
        string? Sha256 = null, int? Season = null, string? Light = null);
    private sealed record MediaPlace(string Label, SceneSet[] Sets);
    private sealed record MediaPerson(string Label, List<MediaPicture> Variants);
    private enum MediaLight { Day, Dusk, Night }
    private const int MediaPreferenceLimit = 512 * 1024;
    private string? _mediaRoot, _mediaPreferencePath;
    private byte[]? _mediaPreferenceSnapshot;
    private Dictionary<string, string> _mediaPreferences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MediaPlace> _mediaPlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MediaPerson> _mediaPeople = new(StringComparer.Ordinal);
    private readonly List<MediaPicture> _mediaChoices = new();
    private sealed record ScenePreset(MediaPicture Picture, string Path);
    private ScenePreset[]? _scenePresets;
    private Task<ScenePreset[]>? _checkingPresets;
    private readonly Dictionary<string, (string Actor, Task<MediaPicture[]> Check)> _portraitChecks = new(StringComparer.Ordinal);
    private readonly System.Threading.SemaphoreSlim _presetDecoder = new(1);
    private readonly HashSet<Task> _presetWorkers = [];
    private System.Threading.CancellationTokenSource _presetScope = new();
    private TaskCompletionSource? _portraitDemand;
    private bool _portraitWakeQueued;
    private sealed class ImageChecks : ConcurrentDictionary<string, (long Bytes, long Modified, string? Sha256)>
    {
        internal ImageChecks() : base(ScenePathComparer) { }
    }
    private ImageChecks _imageChecks = new();
    private bool _recheckScenePresets;
    private TextureRect? _mediaBackground, _mediaPortrait;
    private MediaPicture? _mediaBackdropChoice, _mediaPortraitChoice;
    private MediaPerson? _mediaPerson;
    private MediaLight _mediaLight;
    private Guid _mediaSession;
    private long _mediaEpoch, _mediaLoadEpoch;

    private static string GensokyoArtRoot => ProjectSettings.GlobalizePath("res://Next/media/gensokyo");
    private bool MediaEnabled => _mediaRoot is not null;
    private string MediaSceneKey { get; set; } = "";
    private string MediaActorKey { get; set; } = "";
    private string MediaSceneLabel { get; set; } = "等待场景";
    private string MediaActorLabel => _mediaPerson?.Label ?? "无可确认角色";
    private string MediaMusicLabel => _stagePlaying.ContainsKey(StageTrack.Music) ? "演出配乐中" :
        _sceneMusic?.Stream is not null ? "场景配乐" : "暂无场景配乐";
    private string MediaBackgroundLabel => _mediaBackdropChoice?.Label ?? "原生背景";
    private string MediaPortraitLabel => _mediaPortraitChoice?.Label ?? "无立绘";
    private int MediaPortraitCount => _mediaPerson?.Variants.Count ?? 0;
    private int MediaBackgroundCount => _mediaChoices.Count;
    private string MediaBackgroundName(int index) => (uint)index < (uint)MediaBackgroundCount ? _mediaChoices[index].Label : "";

    private static bool MediaFileFailure(Exception error) => BackdropWorkingSet.ExpectedFailure(error) ||
        error is JsonException or InvalidOperationException or System.Security.SecurityException;

    private void ConfigureMedia(string root)
    {
        if (MediaEnabled || string.IsNullOrWhiteSpace(root)) return;
        try
        {
            if (!Path.IsPathFullyQualified(root)) return;
            string full = Path.GetFullPath(root);
            if (!MediaLocalPath(full) || !Directory.Exists(full)) return;
            _mediaRoot = full;
            _imageChecks = new();
            InvalidatePresetScope();
        }
        catch (Exception error) when (MediaFileFailure(error)) { return; }

        ReadMediaIndex("scenes");
        ReadLocationPresets();
        ReadMediaIndex("actors");
        if (!string.Equals(_mediaRoot, Path.GetFullPath(GensokyoArtRoot), StringComparison.OrdinalIgnoreCase))
            ReadGensokyoPresets();
        ReadMediaPreferences();
    }

    private void ReadMediaPreferences()
    {
        _mediaPreferencePath = null;
        _mediaPreferenceSnapshot = null;
        _mediaPreferences.Clear();
        try
        {
            // Mounted sessions discard user://. Keep local artwork choices in
            // the same user profile as the drawer, outside saves and history.
            string? name = PreferenceFile.ArtworkName(System.Environment.GetEnvironmentVariable("ERATW_N01_PACK"),
                System.Environment.GetEnvironmentVariable("ERATW_N01_SHA256"));
            if (name == null) return;
            string destination = PlayerSettingPath(name);
            if (SessionOnlyPreference(destination)) return;
            string path = destination.StartsWith("user://", StringComparison.Ordinal)
                ? Path.GetFullPath(ProjectSettings.GlobalizePath("user://next/media-v1.json"))
                : Path.GetFullPath(destination);
            if (!MediaLocalPath(Path.GetDirectoryName(path)!, allowMissingLeaf: true)) return;
            if (File.Exists(path))
            {
                if (!MediaLocalPath(path)) return;
                byte[] bytes = ReadBackdropFile(path, MediaPreferenceLimit);
                var values = JsonSerializer.Deserialize<Dictionary<string, string>>(bytes);
                if (values is null || values.Values.Any(string.IsNullOrWhiteSpace)) return;
                _mediaPreferences = values;
                _mediaPreferenceSnapshot = bytes;
            }
            _mediaPreferencePath = path;
        }
        // Preserve unreadable or unknown preferences rather than overwriting them on the next edit.
        catch (Exception error) when (MediaFileFailure(error)) { }
    }

    private static string MediaText(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var property) &&
        property.ValueKind == JsonValueKind.String && property.GetString() is { Length: > 0 and <= 1024 } text &&
        !text.Any(char.IsControl) ? text : "";

    private static bool MediaRelative(string file, string folder) =>
        file.StartsWith(folder + "/", StringComparison.Ordinal) && !file.Contains('\\') && !file.Contains(':') &&
        file.Split('/').All(part => part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ')) &&
        Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp";

    private static List<MediaPicture> MediaPictures(JsonElement parent, string key, string folder)
    {
        var results = new List<MediaPicture>();
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(key, out var list) ||
            list.ValueKind != JsonValueKind.Array) return results;
        var seen = new HashSet<string>(ScenePathComparer);
        foreach (var item in list.EnumerateArray())
        {
            string file = MediaText(item, "file"), label = MediaText(item, "label");
            if (label.Length > 0 && MediaRelative(file, folder) && seen.Add(file)) results.Add(new(file, label));
        }
        return results;
    }

    private static SceneSet[] SceneSets(JsonElement item, string label, bool overlay = false)
    {
        var sets = new List<SceneSet>();
        var seen = new HashSet<string>(ScenePathComparer);
        void Add(JsonElement row, string name, string field)
        {
            string day = MediaText(row, field);
            // Old time-only artwork remains an automatic fallback. A new set
            // must have a stable relative token even if that file goes missing.
            if (!MediaRelative(day, "scenes"))
            {
                if (field == "file") return;
                day = "";
            }
            if (overlay)
            {
                // These are independent choices. Do not synthesize pairs by
                // season, alias, basename or a shared label.
                string digest = MediaText(row, "sha256"), light = MediaText(row, "light");
                if (digest.Length != 64 || !digest.All(Uri.IsHexDigit) || light is not ("day" or "night") ||
                    !row.TryGetProperty("season", out var season) || season.ValueKind != JsonValueKind.Number ||
                    !season.TryGetInt32(out int n) || n is < 0 or > 4) return;
                if (seen.Add(day)) sets.Add(new(name, day, "", "", false, digest, n, light));
            }
            else if (seen.Add(day))
                sets.Add(new(name, day, MediaText(row, "dusk"), MediaText(row, "night"), field == "background"));
        }
        if (!overlay) Add(item, label, "background");
        if (item.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array)
            foreach (var row in variants.EnumerateArray())
                if (MediaText(row, "label") is { Length: > 0 } name) Add(row, name, "file");
        return sets.ToArray();
    }

    private void ReadLocationPresets()
    {
        try
        {
            string path = Path.Combine(_mediaRoot!, "scenes", "location-presets.json");
            if (!MediaLocalPath(path)) return;
            using var document = JsonDocument.Parse(ReadBackdropFile(path, 8 * 1024 * 1024));
            if (!document.RootElement.TryGetProperty("scenes", out var entries) ||
                entries.ValueKind != JsonValueKind.Object) return;
            foreach (var group in entries.EnumerateObject().GroupBy(e => e.Name, StringComparer.Ordinal))
            {
                string key = group.Key;
                if (group.Count() != 1 || _ambiguousScenes.Contains(key) || key.Split(':') is not [var area, var room] ||
                    !long.TryParse(area, NumberStyles.None, CultureInfo.InvariantCulture, out long map) ||
                    !long.TryParse(room, NumberStyles.None, CultureInfo.InvariantCulture, out long location) ||
                    key != FormattableString.Invariant($"{map}:{location}")) continue;
                var row = group.First().Value;
                if (MediaText(row, "label") is not { Length: > 0 } label) continue;
                var place = _mediaPlaces.GetValueOrDefault(key) ?? new MediaPlace(label, []);
                var seen = place.Sets.Select(s => s.Day).ToHashSet(ScenePathComparer);
                var additions = SceneSets(row, label, overlay: true).Where(set => seen.Add(set.Day)).ToArray();
                if (additions.Length > 0)
                    _mediaPlaces[key] = place with { Sets = [.. place.Sets, .. additions] };
            }
        }
        catch (Exception error) when (MediaFileFailure(error)) { }
    }

    private void ReadGensokyoPresets()
    {
        try
        {
            string path = Path.Combine(GensokyoArtRoot, "scenes", "index.json");
            if (!File.Exists(path) || !MediaLocalPath(path)) return;
            using var document = JsonDocument.Parse(ReadBackdropFile(path, MediaPreferenceLimit));
            foreach (var picture in MediaPictures(document.RootElement, "backgrounds", "scenes"))
                _mediaChoices.Add(picture with { File = Path.Combine(GensokyoArtRoot, picture.File), External = true });
        }
        catch (Exception error) when (MediaFileFailure(error)) { }
    }

    private void ReadMediaIndex(string folder)
    {
        try
        {
            string path = Path.Combine(_mediaRoot!, folder, "index.json");
            if (!MediaLocalPath(path)) return;
            using var document = JsonDocument.Parse(ReadBackdropFile(path, 8 * 1024 * 1024));
            var root = document.RootElement;
            if (folder == "scenes") _mediaChoices.AddRange(MediaPictures(root, "backgrounds", folder));
            if (!root.TryGetProperty(folder, out var entries) || entries.ValueKind != JsonValueKind.Object) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries.EnumerateObject())
            {
                string key = entry.Name;
                if (!seen.Add(key))
                {
                    // Never resolve ambiguous identities by JSON ordering.
                    if (folder == "actors") _mediaPeople.Remove(key);
                    else { _mediaPlaces.Remove(key); _ambiguousScenes.Add(key); }
                    continue;
                }
                var item = entry.Value;
                string label = MediaText(item, "label");
                if (label.Length == 0) continue;
                if (folder == "actors")
                {
                    // The reviewed manifest orders sandbox first, then proven same-NO alternatives.
                    var variants = MediaPictures(item, "variants", folder);
                    if (variants.Count > 0) _mediaPeople.Add(key, new(label, variants));
                }
                else _mediaPlaces.Add(key, new(label, SceneSets(item, label)));
            }
        }
        catch (Exception error) when (MediaFileFailure(error))
        {
            if (folder == "actors") _mediaPeople.Clear();
            else { _mediaPlaces.Clear(); _mediaChoices.Clear(); }
        }
    }

    private void AttachMedia()
    {
        if (!MediaEnabled || _mediaBackground is not null) return;
        var canvas = _fallbackBackdrop.GetParent();
        TextureRect Layer(string name, TextureRect.StretchModeEnum stretch)
        {
            var layer = new TextureRect
            {
                Name = name, MouseFilter = MouseFilterEnum.Ignore, Visible = false,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = stretch
            };
            canvas.AddChild(layer);
            canvas.MoveChild(layer, _stageCaption.GetIndex());
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            return layer;
        }
        _mediaBackground = Layer("MediaBackground", TextureRect.StretchModeEnum.KeepAspectCovered);
        _mediaPortrait = Layer("MediaPortrait", TextureRect.StretchModeEnum.KeepAspectCentered);
        _mediaPortrait.AnchorLeft = .40f;
        _mediaPortrait.OffsetLeft = 0;
        RefreshMedia(_shown);
    }

    private static long MediaValue(NativeWorld world, string key)
    {
        // Live snapshots have Int64; the presentation journal can deserialize boxed JsonElements.
        foreach (var watch in world.Values)
            if (watch.Key == key && watch.Available)
                return watch.Value switch
                {
                    long n => n,
                    int n => n,
                    JsonElement j when j.ValueKind == JsonValueKind.Number && j.TryGetInt64(out long n) => n,
                    _ => -1
                };
        return -1;
    }

    private void RefreshMedia(NativeFrame? frame)
    {
        if (_mediaBackground is null || _mediaPortrait is null) return;
        // Unknown observations can show the default image, but never share an editable scene slot.
        string scene = "", actor = "";
        var light = MediaLight.Day;
        if (frame is { Ended: false, FunctionName: "SYSTEM_TITLE" }) scene = "title";
        else if (frame is { Ended: false, World: { Values.IsDefaultOrEmpty: false } world })
        {
            long map = MediaValue(world, "mainMap"), room = MediaValue(world, "masterLocation");
            long master = MediaValue(world, "master"), target = MediaValue(world, "target");
            long masterNo = MediaValue(world, "masterNo"), targetNo = MediaValue(world, "targetNo");
            long minutes = MediaValue(world, "time") % 1440;
            if (minutes >= 0)
                light = minutes < 360 || minutes >= 1140 ? MediaLight.Night : minutes >= 1020 ? MediaLight.Dusk : MediaLight.Day;
            if (map >= 0 && room >= 0)
            {
                scene = FormattableString.Invariant($"{map}:{room}");
                // Runtime slots only disprove identity. They never index the picture catalogue.
                if (room > 0 && MediaValue(world, "targetLocation") == room &&
                    world.CharacterCount is int count && master >= 0 && master < count &&
                    target >= 0 && target < count && target != master && masterNo >= 0 &&
                    targetNo > 0 && targetNo != masterNo)
                {
                    string key = targetNo.ToString(CultureInfo.InvariantCulture);
                    if (_mediaPeople.ContainsKey(key)) actor = key;
                }
            }
        }

        Guid session = frame?.SessionId ?? Guid.Empty;
        long epoch = frame?.ContentEpoch ?? 0;
        long loadEpoch = frame?.LoadEpoch ?? 0;
        bool reload = _mediaSession != session || _mediaEpoch != epoch || _mediaLoadEpoch != loadEpoch;
        if (reload || scene != MediaSceneKey || light != _mediaLight) InvalidatePresetScope();
        _mediaSession = session;
        _mediaEpoch = epoch;
        _mediaLoadEpoch = loadEpoch;
        if (reload || actor != MediaActorKey)
        {
            MediaActorKey = actor;
            _mediaPerson = actor.Length == 0 ? null : _mediaPeople.GetValueOrDefault(actor);
            ApplyMediaDefault(portrait: true, usePreference: true);
        }
        if (reload || scene != MediaSceneKey || light != _mediaLight)
        {
            if (reload || scene != MediaSceneKey) _sceneMusicMode = 0;
            MediaSceneKey = scene;
            _mediaLight = light;
            RefreshSceneMusic(restart: reload);
            MediaSceneLabel = scene.Length == 0 ? "等待场景" : _mediaPlaces.GetValueOrDefault(scene)?.Label ??
                (scene == "title" ? "标题" : "未映射地点 · " + scene);
            ApplyMediaDefault(portrait: false, usePreference: true);
        }
    }

    private string MediaSlot(bool portrait) => portrait ? "actor:" + MediaActorKey : "scene:" + MediaSceneKey;

    private static IEnumerable<MediaPicture> SceneFiles(SceneSet set, MediaLight light, string prefix = "")
    {
        string timed = light == MediaLight.Night ? set.Night : light == MediaLight.Dusk ? set.Dusk : "";
        string? token = set.Day.Length == 0 ? null : set.Day;
        if (MediaRelative(timed, "scenes"))
            yield return new(timed, prefix + set.Label + (light == MediaLight.Night ? " · 夜间" : " · 黄昏"),
                PresetFile: token);
        if (token is not null) yield return new(token, prefix + set.Label, PresetFile: token,
            Sha256: set.Sha256, Season: set.Season, Light: set.Light);
    }

    private IEnumerable<MediaPicture> MediaCandidates(bool portrait, bool usePreference)
    {
        string? selected = usePreference && (portrait || MediaSceneKey.Length > 0)
            ? _mediaPreferences.GetValueOrDefault(MediaSlot(portrait)) : null;
        if (portrait)
        {
            if (_mediaPerson is null) yield break;
            var variants = _mediaPerson.Variants;
            if (selected is not null && variants.Find(v => v.File == selected) is { } chosen) yield return chosen;
            foreach (var variant in variants) yield return variant;
            yield break;
        }
        if (selected is not null)
        {
            if (_mediaPlaces.TryGetValue(MediaSceneKey, out var exact) &&
                Array.Find(exact.Sets, set => ScenePathComparer.Equals(set.Day, selected)) is { } saved)
            {
                foreach (var file in SceneFiles(saved, _mediaLight)) yield return file;
            }
            else if (_mediaChoices.Find(v => v.File == selected) is { } chosen) yield return chosen;
            else if (Path.IsPathFullyQualified(selected)) yield return new(selected, "自选背景", true);
        }
        int split = MediaSceneKey.IndexOf(':');
        // Region keys use the literal prefix "map:". Room zero remains a distinct exact location.
        string area = split > 0 ? "map:" + MediaSceneKey[..split] : "";
        foreach (string key in new[] { MediaSceneKey, area, "default" })
        {
            if (key.Length == 0 || !_mediaPlaces.TryGetValue(key, out var place)) continue;
            string prefix = key == MediaSceneKey ? "" : key == area ? "区域 · " : "默认 · ";
            foreach (var set in place.Sets.Where(s => s.Automatic))
                foreach (var picture in SceneFiles(set, _mediaLight, prefix)) yield return picture;
        }
        // Keep the existing automatic room, region and default chain ahead of
        // any unselected alternatives. Fall back only within this exact room.
        if (_mediaPlaces.TryGetValue(MediaSceneKey, out var room))
            foreach (var set in room.Sets.Where(s => !s.Automatic))
                foreach (var picture in SceneFiles(set, _mediaLight)) yield return picture;
    }

    private string ApplyMediaDefault(bool portrait, bool usePreference)
    {
        var tried = new HashSet<string>(ScenePathComparer);
        foreach (var picture in MediaCandidates(portrait, usePreference))
        {
            if (!tried.Add(picture.File)) continue;
            if (LoadMediaPicture(picture) is { } texture)
                return PresentMedia(portrait, picture, texture, reset: !usePreference, save: !usePreference);
        }
        if (!usePreference && tried.Count > 0) return "默认图片不可用，已保留原选择。";
        return PresentMedia(portrait, null, null, reset: !usePreference, save: !usePreference);
    }

    private string MediaSelectBackground(int index) => (uint)index < (uint)MediaBackgroundCount
        ? ChooseMediaPicture(false, _mediaChoices[index]) : "背景选项无效。";

    private static StringComparer ScenePathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string MediaPicturePath(string root, MediaPicture picture) =>
        Path.GetFullPath(picture.External ? picture.File : Path.Combine(root, picture.File));

    private void InvalidatePresetScope()
    {
        _presetScope.Cancel();
        _presetScope.Dispose();
        _presetScope = new();
        _checkingPresets = null;
        _scenePresets = null;
        _recheckScenePresets = false;
        _portraitChecks.Clear();
        WakePortraitChecks();
    }

    private void QueuePortraitWake()
    {
        if (_portraitDemand is null || _portraitWakeQueued || _closing) return;
        _portraitWakeQueued = true;
        Callable.From(WakePortraitChecks).CallDeferred();
    }

    private void WakePortraitChecks()
    {
        _portraitWakeQueued = false;
        var demand = _portraitDemand;
        _portraitDemand = null;
        demand?.TrySetResult();
    }

    // AddPortraitRow is also called for rows clipped by the scroll port. Do
    // no file work for these until the row actually enters the viewport.
    private sealed partial class ScrollView
    {
        private bool _watchingPortraitPort;
        internal bool PortraitInView(string number, string actor)
        {
            var port = _sceneList.GetParent<ScrollContainer>();
            if (!_watchingPortraitPort)
            {
                _watchingPortraitPort = true;
                port.GetVScrollBar().ValueChanged += _ => _owner.QueuePortraitWake();
                port.Resized += _owner.QueuePortraitWake;
                port.VisibilityChanged += _owner.QueuePortraitWake;
            }
            return port.IsVisibleInTree() && _portraitRows.Values.Any(row =>
                row.Number == number && row.Person.Id == actor && LivePortraitRow(row) &&
                row.Count.IsVisibleInTree() && port.GetGlobalRect().Intersects(row.Count.GetGlobalRect()));
        }
    }

    private Task<MediaPicture[]> PortraitPresets(string key, MediaPerson person)
    {
        if (_closing || _mediaRoot is null || _shown?.Region is not { } region ||
            !ReferenceEquals(_mediaPeople.GetValueOrDefault(key), person) ||
            region.People.Where(p => p.Number is > 0 && p.Number.Value.ToString(CultureInfo.InvariantCulture) == key)
                .Take(2).ToArray() is not [{ Id.Length: > 0 } actor])
            return Task.FromResult(Array.Empty<MediaPicture>());
        if (_portraitChecks.TryGetValue(key, out var cached) && cached.Actor == actor.Id)
        {
            if (!cached.Check.IsCompleted) QueuePortraitWake();
            return cached.Check;
        }
        var pending = CheckPortraitAsync(key, actor.Id, person, _presetScope.Token);
        _portraitChecks[key] = (actor.Id, pending);
        return pending;
    }

    private async Task<MediaPicture[]> CheckPortraitAsync(string number, string actor, MediaPerson person,
        System.Threading.CancellationToken scope)
    {
        // The row is inserted immediately after PortraitPresets returns.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        while (!scope.IsCancellationRequested && !_closing && _scroll is { } ui &&
            _portraitChecks.TryGetValue(number, out var active) && active.Actor == actor)
        {
            if (ui.PortraitInView(number, actor))
            {
                var result = await CheckPicturesAsync(person.Variants.Select(p => new[] { p }).ToArray(), scope);
                if (scope.IsCancellationRequested || _closing || !_portraitChecks.TryGetValue(number, out var live) ||
                    live.Actor != actor || !ReferenceEquals(_mediaPeople.GetValueOrDefault(number), person)) return [];
                return result.Select(item => item.Picture).ToArray();
            }
            await (_portraitDemand ??= new()).Task;
        }
        return [];
    }

    // Each group is one preset. At most one usable file represents it at
    // the current light. Never count fallback locations or the global gallery.
    private async Task<ScenePreset[]> CheckPicturesAsync(MediaPicture[][] groups,
        System.Threading.CancellationToken scope)
    {
        if (_closing || scope.IsCancellationRequested || _mediaRoot is not { } root || groups.Length == 0) return [];
        var checks = _imageChecks;
        var worker = Task.Run(async () =>
        {
            await _presetDecoder.WaitAsync().ConfigureAwait(false);
            try
            {
                var choices = new List<ScenePreset>();
                var seen = new HashSet<string>(ScenePathComparer);
                foreach (var group in groups)
                    foreach (var picture in group)
                    {
                        if (scope.IsCancellationRequested) return Array.Empty<ScenePreset>();
                        if (DecodeMediaPicture(root, picture, checks) is not { } path) continue;
                        if (seen.Add(path)) choices.Add(new(picture, path));
                        break;
                    }
                return choices.ToArray();
            }
            finally { _presetDecoder.Release(); }
        });
        _presetWorkers.Add(worker);
        try { return await worker; }
        finally { _presetWorkers.Remove(worker); }
    }

    private async Task CheckScenePresetsAsync()
    {
        if (_closing || _mediaRoot is null) return;
        if (_recheckScenePresets)
        {
            _scenePresets = null;
            _recheckScenePresets = false;
            _scroll?.SyncScenePresets();
        }
        if (_scenePresets is not null || _checkingPresets is not null) return;
        var scope = _presetScope.Token;
        string key = MediaSceneKey;
        var light = _mediaLight;
        var groups = key.Contains(':') && _mediaPlaces.TryGetValue(key, out var place)
            ? place.Sets.Where(set => set.Day.Length > 0).Select(set => SceneFiles(set, light).ToArray()).ToArray()
            : Array.Empty<MediaPicture[]>();
        var pending = _checkingPresets = CheckPicturesAsync(groups, scope);
        var validated = await pending;
        if (scope.IsCancellationRequested || _checkingPresets != pending || !GodotObject.IsInstanceValid(this)) return;
        _checkingPresets = null;
        if (_closing || key != MediaSceneKey || light != _mediaLight) return;
        _scenePresets = validated;
        _scroll?.SyncScenePresets();
    }

    private Task DrainMediaPresetChecksAsync()
    {
        // Retired rooms can still own a native decoder until its current
        // image finishes. Never drop such a worker from shutdown accounting.
        _presetScope.Cancel();
        WakePortraitChecks();
        return Task.WhenAll(_presetWorkers);
    }

    private int CurrentScenePreset(ScenePreset[] choices)
    {
        if (!ReferenceEquals(choices, _scenePresets) || _mediaRoot is not { } root ||
            _mediaBackdropChoice is not { } shown || _mediaBackground?.Texture is null) return -1;
        string path = MediaPicturePath(root, shown);
        return Array.FindIndex(choices, item => ScenePathComparer.Equals(item.Path, path));
    }

    private string ScenePresetFallback => _mediaBackdropChoice is not { } shown ? "无图" :
        (shown.External || shown.PresetFile is null &&
            _mediaPreferences.GetValueOrDefault(MediaSlot(false)) == shown.File) ? "自选" : "默认";

    private string MediaChooseFile(string path, bool music)
    {
        if (music) return "配乐未启用。";
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return "请选择本机图片。";
        return ChooseMediaPicture(false, new(path, "自选背景", true));
    }

    private string MediaCyclePortrait(int delta)
    {
        if (_mediaPerson is null || MediaActorKey.Length == 0) return "当前没有可切换的立绘。";
        var variants = _mediaPerson.Variants;
        int current = variants.FindIndex(v => v == _mediaPortraitChoice);
        int index = (int)(((long)Math.Max(current, 0) + delta % variants.Count + variants.Count) % variants.Count);
        return ChooseMediaPicture(true, variants[index]);
    }

    private string MediaReset(string kind)
    {
        if (kind == "music") return "配乐未启用。";
        if (kind is not ("background" or "portrait") || _mediaBackground is null) return "媒体未启用。";
        if (kind == "background" && MediaSceneKey.Length == 0) return "尚未确认场景。";
        if (kind == "portrait" && MediaActorKey.Length == 0) return "当前没有立绘。";
        return ApplyMediaDefault(kind == "portrait", usePreference: false);
    }

    private string ChooseMediaPicture(bool portrait, MediaPicture picture)
    {
        if (_mediaBackground is null || MediaSceneKey.Length == 0) return "媒体未启用。";
        if (LoadMediaPicture(picture) is not { } texture) return "图片不可用，请选择本机静态 PNG、JPG 或 WebP。";
        return PresentMedia(portrait, picture, texture, reset: false, save: true);
    }

    private string PresentMedia(bool portrait, MediaPicture? picture, ImageTexture? texture, bool reset, bool save)
    {
        if (save && !reset && !portrait && picture?.PresetFile is not null &&
            (_scenePresets is null || !_scenePresets.Any(item => ReferenceEquals(item.Picture, picture))))
        {
            texture?.Dispose();
            return "场景已变化，请重新选择。";
        }
        if (save && !SaveMediaPreference(MediaSlot(portrait), reset ? null : (picture?.PresetFile ?? picture?.File)))
        {
            texture?.Dispose();
            return "偏好未保存，已保留原选择。";
        }
        TextureRect layer = portrait ? _mediaPortrait! : _mediaBackground!;
        var previous = layer.Texture;
        if (portrait) _mediaPortraitChoice = picture; else _mediaBackdropChoice = picture;
        layer.Texture = texture;
        layer.Visible = texture is not null;
        // VM updates already sync both layers together. A panel edit may have no following VM frame.
        if (save) SyncInlinePlaceStrip();
        _scroll?.BindMedia(_mediaBackground?.Texture, _mediaPortrait?.Texture);
        if (save && !portrait) _scroll?.SyncScenePresets();
        previous?.Dispose();
        return "";
    }

    private bool SaveMediaPreference(string slot, string? value)
    {
        if (_mediaPreferencePath is not { } path) return false;
        var next = new Dictionary<string, string>(_mediaPreferences, StringComparer.Ordinal);
        if (value is null) next.Remove(slot); else next[slot] = value;
        string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool staged = false;
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(next);
            if (bytes.Length > MediaPreferenceLimit) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!MediaLocalPath(path, allowMissingLeaf: true)) return false;
            using (var stream = new FileStream(staging, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None))
            {
                staged = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (_mediaPreferenceSnapshot is { } old && !ReadBackdropFile(path, MediaPreferenceLimit).AsSpan().SequenceEqual(old))
                return false;
            File.Move(staging, path, overwrite: _mediaPreferenceSnapshot is not null);
            staged = false;
            _mediaPreferenceSnapshot = bytes;
            _mediaPreferences = next;
            return true;
        }
        catch (Exception error) when (MediaFileFailure(error)) { return false; }
        finally
        {
            try { if (staged) File.Delete(staging); }
            catch (Exception error) when (MediaFileFailure(error)) { }
        }
    }

    // Reject UNC/device paths, mapped network drives, alternate streams and directory links.
    // ReadBackdropFile additionally checks the final file and caps bytes before allocating.
    private static bool MediaLocalPath(string path, bool allowMissingLeaf = false)
    {
        if (OperatingSystem.IsLinux())
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            // Linux statfs reports NoRootDirectory on a fresh preference leaf.
            // Validate its existing parent, then check every ancestor below.
            string? volume = allowMissingLeaf && !Path.Exists(path) ? Path.GetDirectoryName(path) : path;
            if (volume == null || new DriveInfo(volume).DriveType is not (DriveType.Fixed or DriveType.Removable))
                return false;
        }
        else if (!OperatingSystem.IsWindows() || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path[2] is not ('/' or '\\') || path.AsSpan(2).Contains(':') ||
            new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable)) return false;
        for (var parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
            if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    private ImageTexture? LoadMediaPicture(MediaPicture picture)
    {
        ImageTexture? texture = null;
        if (_mediaRoot is { } root)
            DecodeMediaPicture(root, picture, _imageChecks, image => texture = ImageTexture.CreateFromImage(image));
        return texture;
    }

    private static string? DecodeMediaPicture(string root, MediaPicture picture, ImageChecks checks, Action<Image>? use = null)
    {
        try
        {
            string path = MediaPicturePath(root, picture);
            string type = Path.GetExtension(path).ToLowerInvariant();
            if (type is not (".png" or ".jpg" or ".jpeg" or ".webp") || !MediaLocalPath(path)) return null;
            var file = new FileInfo(path);
            if (!file.Exists || (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                file.Length is < 1 or > BackdropWorkingSet.MaxFileBytes) return null;
            var stamp = (file.Length, file.LastWriteTimeUtc.Ticks, picture.Sha256);
            // Reuse a verified decode for the count only. A selection always
            // reads the actual bytes again before creating or showing a texture.
            if (use is null && checks.TryGetValue(path, out var known) && known == stamp) return path;
            checks.TryRemove(path, out _);
            byte[] bytes = ReadBackdropFile(path, BackdropWorkingSet.MaxFileBytes);
            if (picture.Sha256 is { } expected && !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                    .Equals(expected, StringComparison.OrdinalIgnoreCase)) return null;
            if (!MediaImageHeader(bytes, type, out int width, out int height)) return null;
            using var image = new Image();
            var status = type switch
            {
                ".png" => image.LoadPngFromBuffer(bytes),
                ".webp" => image.LoadWebpFromBuffer(bytes),
                _ => image.LoadJpgFromBuffer(bytes)
            };
            if (status != Error.Ok || image.IsEmpty() || image.GetWidth() != width || image.GetHeight() != height) return null;
            checks[path] = stamp;
            use?.Invoke(image);
            return path;
        }
        catch (Exception error) when (MediaFileFailure(error)) { return null; }
    }

    // Bound the decoder before allocating pixels. Accept only still images, not APNG/animated WebP.
    private static bool MediaImageHeader(ReadOnlySpan<byte> data, string type, out int width, out int height)
    {
        width = height = 0;
        if (type == ".png")
        {
            if (data.Length < 33 || !data[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                BinaryPrimitives.ReadInt32BigEndian(data[8..]) != 13 || !data[12..16].SequenceEqual("IHDR"u8)) return false;
            width = BinaryPrimitives.ReadInt32BigEndian(data[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(data[20..]);
            data = data[33..];
            while (data.Length >= 12)
            {
                int size = BinaryPrimitives.ReadInt32BigEndian(data);
                if (size < 0 || size > data.Length - 12 || data[4..8].SequenceEqual("acTL"u8)) return false;
                if (data[4..8].SequenceEqual("IDAT"u8)) break;
                data = data[(12 + size)..];
            }
            if (data.Length < 12) return false;
        }
        else if (type == ".webp")
        {
            if (data.Length < 20 || !data[..4].SequenceEqual("RIFF"u8) || !data[8..12].SequenceEqual("WEBP"u8)) return false;
            data = data[12..];
            int canvasWidth = 0, canvasHeight = 0;
            while (data.Length >= 8)
            {
                int size = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
                if (size < 0 || size + (long)(size & 1) > data.Length - 8) return false;
                var tag = data[..4];
                var chunk = data.Slice(8, size);
                if (tag.SequenceEqual("VP8X"u8))
                {
                    if (size != 10 || (chunk[0] & 2) != 0) return false;
                    canvasWidth = 1 + chunk[4] + (chunk[5] << 8) + (chunk[6] << 16);
                    canvasHeight = 1 + chunk[7] + (chunk[8] << 8) + (chunk[9] << 16);
                }
                else if (tag.SequenceEqual("VP8 "u8) && size >= 10)
                {
                    width = BinaryPrimitives.ReadUInt16LittleEndian(chunk[6..]) & 0x3fff;
                    height = BinaryPrimitives.ReadUInt16LittleEndian(chunk[8..]) & 0x3fff;
                    break;
                }
                else if (tag.SequenceEqual("VP8L"u8) && size >= 5 && chunk[0] == 0x2f)
                {
                    int bits = BinaryPrimitives.ReadInt32LittleEndian(chunk[1..]);
                    width = 1 + (bits & 0x3fff);
                    height = 1 + ((bits >> 14) & 0x3fff);
                    break;
                }
                else if (tag.SequenceEqual("ANIM"u8) || tag.SequenceEqual("ANMF"u8)) return false;
                data = data[(8 + size + (size & 1))..];
            }
            if (canvasWidth != 0 && (canvasWidth != width || canvasHeight != height)) return false;
        }
        else
        {
            if (data.Length < 4 || data[0] != 0xff || data[1] != 0xd8) return false;
            data = data[2..];
            while (data.Length >= 4 && data[0] == 0xff)
            {
                if (data[1] == 0xff) { data = data[1..]; continue; }
                int size = BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
                if (size < 2 || size > data.Length - 2) return false;
                if (data[1] is 0xc0 or 0xc1 or 0xc2)
                {
                    if (size < 8) return false;
                    height = BinaryPrimitives.ReadUInt16BigEndian(data[5..]);
                    width = BinaryPrimitives.ReadUInt16BigEndian(data[7..]);
                    break;
                }
                if (data[1] is 0xda or 0xd9) return false;
                data = data[(2 + size)..];
            }
        }
        return width is > 0 and <= 4096 && height is > 0 and <= 4096 && width * height <= BackdropWorkingSet.MaxPixels;
    }

    private void DisposeMedia()
    {
        if (!MediaEnabled) return;
        _mediaRoot = _mediaPreferencePath = null;
        _mediaPreferenceSnapshot = null;
        _mediaPreferences.Clear();
        _mediaPlaces.Clear();
        _ambiguousScenes.Clear();
        _mediaPeople.Clear();
        InvalidatePresetScope();
        _imageChecks.Clear();
        _mediaChoices.Clear();
        _mediaPerson = null;
        _mediaBackdropChoice = _mediaPortraitChoice = null;
        MediaActorKey = MediaSceneKey = "";
        foreach (var layer in new[] { _mediaPortrait, _mediaBackground })
        {
            if (layer is null || !GodotObject.IsInstanceValid(layer)) continue;
            var texture = layer.Texture;
            layer.Texture = null;
            texture?.Dispose();
        }
        _mediaPortrait = _mediaBackground = null;
    }
}
