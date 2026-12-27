#nullable enable
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EraTW.Next.GEmuera;

internal sealed record PresentationPreferences
{
    public WindowMediaLayout MediaLayout { get; init; } = WindowMediaLayout.Default;
    public WindowMediaLayout ArtLayout { get; init; } = new(.14f, .16f, 1, 1, DockEdge.None);
    public int PrivacyKey { get; init; } = 10;
    public bool PrivacyCurtain { get; init; }
    public bool ClipMuted { get; init; }
    public string? BootVideo { get; init; }
    public bool ShowBootHint { get; init; } = true;
    public float MasterVolume { get; init; } = 1f;
    public float BackgroundVolume { get; init; } = 1f;
    public float MediaVolume { get; init; } = .7f;
    public bool MuteInBackground { get; init; }
    public int ScalePercent { get; init; }
    public int SettingsPage { get; init; }
    public int PanelOpacity { get; init; } = 100;

    internal PresentationPreferences Normalized() => this with
    {
        MediaLayout = MediaLayout.Normalized(),
        ArtLayout = ArtLayout.Normalized(),
        SettingsPage = SettingsPage is >= 0 and < 5 ? SettingsPage : 0,
        PanelOpacity = Math.Clamp(PanelOpacity, 70, 100),
        PrivacyKey = PrivacyKey is >= 6 and <= 10 or 12 ? PrivacyKey : 10,
        MasterVolume = float.IsFinite(MasterVolume) ? Math.Clamp(MasterVolume, 0, 1) : 1,
        BackgroundVolume = float.IsFinite(BackgroundVolume) ? Math.Clamp(BackgroundVolume, 0, 1) : 1,
        MediaVolume = float.IsFinite(MediaVolume) ? Math.Clamp(MediaVolume, 0, 1) : .7f,
        ScalePercent = ScalePercent is 100 or 125 or 150 or 175 or 200 ? ScalePercent : 0
    };
}

internal interface IPresentationSettings
{
    PresentationPreferences Current { get; }
    bool SavePending { get; }
    event Action<PresentationPreferences>? Changed;
    void Update(PresentationPreferences value, bool persist = true);
    void Flush();
}

/// <summary>One local UI profile, independent of game roots, native saves and the journal.</summary>
internal sealed class PresentationSettings : IPresentationSettings
{
    private readonly string _path;
    private string? _original;
    private bool _damaged;
    private readonly bool _sessionOnly;
    public bool SavePending => _pending;
    public PresentationPreferences Current { get; private set; } = new();
    public event Action<PresentationPreferences>? Changed;
    public event Action<string>? SaveFailed;

    public PresentationSettings(string path, float legacyMaster = 1, bool sessionOnly = false)
    {
        _sessionOnly = sessionOnly;
        _path = Path.GetFullPath(path);
        Current = (Current with { MasterVolume = legacyMaster }).Normalized();
        try
        {
            if (File.Exists(_path))
            {
                _original = File.ReadAllText(_path);
                using var doc = JsonDocument.Parse(_original);
                var value = doc.RootElement.Deserialize<PresentationPreferences>() ?? throw new JsonException();
                if (!doc.RootElement.TryGetProperty(nameof(value.MasterVolume), out _))
                    value = value with { MasterVolume = Current.MasterVolume };
                Current = value.Normalized();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Tab changes are auto-saved too. Never overwrite a recoverable profile.
            _damaged = true;
        }
    }

    private bool _pending;

    public void Update(PresentationPreferences value, bool persist = true)
    {
        var next = value.Normalized();
        bool changed = Current != next;
        Current = next;
        _pending |= changed;
        if (persist) Flush();
        if (changed) Changed?.Invoke(next);
    }

    private static void Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (name, value) in patch)
        {
            if (target[name] is JsonObject existing && value is JsonObject nested) Merge(existing, nested);
            else target[name] = value?.DeepClone();
        }
    }

    // Cooperating windows must compare and publish under the same lock.
    // Do not block the render thread waiting for another window to finish.
    private void Publish(string temp, string output)
    {
        // Keep a stable, empty sibling. Locking the JSON itself would lock
        // the old inode after replacement. OS handles are released on exit.
        string gate = _path + ".lock";
        if (new FileInfo(gate).LinkTarget != null) throw new IOException("偏好锁文件已被重定向。");
        using var lease = new FileStream(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (new FileInfo(_path).LinkTarget != null ||
            (File.Exists(_path) ? File.ReadAllText(_path) : null) != _original)
            throw new IOException("偏好文件已被替换或由其他窗口更新，本次改动仅在内存中生效。");
        File.Move(temp, _path, _original != null);
        _original = output;
        _pending = false;
    }

    public void Flush()
    {
        if (!_pending) return;
        try
        {
            if (_sessionOnly) throw new IOException("挂载偏好目录不可用，本次改动仅在内存中生效。");
            if (_damaged) throw new IOException("偏好文件已损坏，本次改动仅在内存中生效。");
            var doc = _original == null ? new JsonObject() : JsonNode.Parse(_original)!.AsObject();
            Merge(doc, JsonSerializer.SerializeToNode(Current)!.AsObject());
            string output = doc.ToJsonString();
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, output);
                Publish(temp, output);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            SaveFailed?.Invoke(ex.Message);
        }
    }
}
