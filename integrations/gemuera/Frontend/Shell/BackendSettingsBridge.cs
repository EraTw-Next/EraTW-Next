#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal enum BackendTiming { Live, Restart, Session, ReadOnly, SaveBound }

internal sealed record BackendRoute(string From, string To, string Prompt);

internal sealed record BackendReview(BackendSetting Item, int Direction, object Before,
    string Display, string Prompt, BackendRoute? Route);

internal sealed record BackendSetting(int Page, string Group, string Id, string Title, string Note,
    BackendTiming Timing, Func<string> Read, Action<int>? Write = null, Func<bool>? Ready = null, bool IsSwitch = false,
    Func<string?>? ConfirmChange = null, Func<string?>? LockedReason = null)
{
    internal Func<object>? ReadStored { get; init; }
    internal Func<int, BackendRoute?>? Route { get; init; }
    internal Action<BackendRoute>? Connect { get; init; }
    internal Func<int, bool>? SelectIndex { get; init; }
    public bool Available => Ready?.Invoke() != false;
    internal bool SupportsChanges => (Write != null || Route != null) &&
        Timing is not (BackendTiming.ReadOnly or BackendTiming.SaveBound);
    public bool Editable => SupportsChanges && Available && LockedReason?.Invoke() == null;
    public string Value => Available ? Read() : "未启用";
}

/// <summary>The drawer can change registered host controls only. Save-owned observations never have a setter.</summary>
internal interface IBackendSettingsBridge
{
    IReadOnlyList<BackendSetting> Items { get; }
    BackendReview? Review(BackendSetting item, int step);
    bool Change(BackendSetting item, int step, BackendReview? confirmed = null);
    bool Select(BackendSetting item, int index);
    bool Reset(int page);
    Task<string> CheckDecoderFilesAsync();
}

internal sealed class BackendSettingsBridge : IBackendSettingsBridge
{
    private readonly List<BackendSetting> _items = [];
    public IReadOnlyList<BackendSetting> Items => _items;

    private string _decoderFileStatus = "未检测";

    internal void DecoderInfo(Func<bool> originalPlaying)
    {
        const string group = "音频与解码";
        Info(1, group, "Decoder", "视频解码", "仅检查 FFmpeg 与 FFprobe 程序文件，不启动播放",
            () => _decoderFileStatus);
        Info(1, group, "OriginalOpening", "原版片头", "独立于视频解码工具的原版序列",
            () => originalPlaying() ? "播放中" : "未播放");
    }

    public Task<string> CheckDecoderFilesAsync() => CheckDecoderFilesAsync(null);

    internal async Task<string> CheckDecoderFilesAsync(string? directory)
    {
        _decoderFileStatus = "检测中";
        return _decoderFileStatus = await Task.Run(() => DecoderFiles(directory));
    }

    private enum ToolStatus { Found, Missing, Denied }

    // Match the playback resolver without launching either executable.
    internal static string DecoderFiles(string? directory = null)
    {
        ToolStatus InspectTool(string tool)
        {
            try { FfmpegTools.Resolve(tool, directory); return ToolStatus.Found; }
            catch (UnauthorizedAccessException) { return ToolStatus.Denied; }
            catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
            {
                return ToolStatus.Missing;
            }
        }
        return (InspectTool("ffmpeg"), InspectTool("ffprobe")) switch
        {
            (ToolStatus.Found, ToolStatus.Found) => "已找到",
            (ToolStatus.Missing, ToolStatus.Missing) => "均未找到",
            (ToolStatus.Denied, ToolStatus.Denied) => "均无执行权限",
            (ToolStatus.Denied, ToolStatus.Missing) => "FFmpeg 无执行权限 · 缺 FFprobe",
            (ToolStatus.Missing, ToolStatus.Denied) => "缺 FFmpeg · FFprobe 无执行权限",
            (ToolStatus.Denied, _) => "FFmpeg 无执行权限",
            (_, ToolStatus.Denied) => "FFprobe 无执行权限",
            (ToolStatus.Missing, _) => "缺 FFmpeg",
            _ => "缺 FFprobe"
        };
    }

    internal static bool ExplicitWindowSize(IEnumerable<string> args) => args.Any(arg =>
        arg == "--resolution" || arg.StartsWith("--resolution=", StringComparison.Ordinal) ||
        arg.StartsWith("--next-window-size=", StringComparison.Ordinal));

    internal static (int Width, int Height)? WindowTarget(long? requested, int[] supported, int width, int height)
    {
        if (width <= height || height <= 0 || requested is not (>= 360 and <= 4320) ||
            !supported.Contains((int)requested.Value)) return null;
        long pixels = (requested.Value * width + height - 1) / height;
        return pixels <= int.MaxValue ? ((int)pixels, (int)requested.Value) : null;
    }

    public static int[] WindowHeights(int[] candidates, int maxWidth, int maxHeight, int width, int height)
    {
        if (width <= height || height <= 0) return [];
        // The native list includes the monitor's longest side. A landscape window that
        // tall can place its bottom and right edges entirely outside the usable desktop.
        return candidates.Where(h => h is >= 360 and <= 4320 && h <= maxHeight &&
            (long)h * width <= (long)height * maxWidth).Distinct().Order().ToArray();
    }

    // A device index is unstable across hotplug. Confirm the exact named
    // destination and never reroute audio as a side effect of resetting a page.
    // A device called Default can be backed by the silent headless driver.
    internal static bool HasOutputDriver(string driver) =>
        !string.IsNullOrWhiteSpace(driver) && !string.Equals(driver, "Dummy", StringComparison.OrdinalIgnoreCase);

    internal void AudioOutput(Func<string> driver, Func<string[]> devices, Func<string> current,
        Action<string> connect, Func<bool, bool> protect)
    {
        bool guarded = false;
        string[] Options() => !HasOutputDriver(driver()) ? [] :
            devices().Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToArray();
        // A driver can echo the last requested name after a hot unplug.
        bool Active(string name) => current() == name && Options().Contains(name, StringComparer.Ordinal);
        static string Label(string name) => name == "Default" ? "系统默认" : name;
        BackendRoute? Next(int step)
        {
            var names = Options();
            string from = current();
            int index = Array.IndexOf(names, from);
            if (step == 0 || index < 0) return null;
            if (guarded) return new(from, from, $"上次切换失败，现已保护静音。确认在「{Label(from)}」解除保护？其他静音设置保持不变。");
            if (names.Length < 2) return null;
            string to = names[(index + Math.Sign(step) + names.Length) % names.Length];
            return new(from, to, $"将本次游戏的声音切换到「{Label(to)}」？请先确认设备音量。");
        }
        string? Restriction()
        {
            if (!HasOutputDriver(driver())) return "当前驱动没有物理音频输出";
            var names = Options();
            if (!names.Contains(current(), StringComparer.Ordinal))
                return guarded ? "保护静音中。请重新连接设备，待系统识别后确认解除静音" :
                    "当前设备已断开，请重新连接或检查系统音频输出";
            return guarded || names.Length > 1 ? null : "当前没有其他可用的音频输出";
        }
        _items.Add(new BackendSetting(1, "音频与解码", "OutputDevice", "输出设备", "切换前核对目标设备与音量",
            BackendTiming.Session, () => !HasOutputDriver(driver()) ? "无物理输出" :
                (guarded ? "保护静音 · " : "") + Label(current()),
            LockedReason: Restriction)
        {
            Route = Next,
            Connect = route =>
            {
                if (guarded)
                {
                    if (route.From != route.To || !Active(route.From) || !protect(false))
                        throw new IOException("Output still protected.");
                    guarded = false;
                    return;
                }
                if (!protect(true)) throw new IOException("Unable to silence output.");
                guarded = true;
                try
                {
                    connect(route.To);
                    if (!Active(route.To)) throw new IOException("Audio output unavailable.");
                }
                catch (IOException)
                {
                    // Some drivers revert to Default when the chosen device vanishes.
                    // Never unmute an unexpected route, even if rollback also fails.
                    if (current() != route.From && Options().Contains(route.From)) connect(route.From);
                    if (Active(route.From) && protect(false)) guarded = false;
                    throw;
                }
                if (!protect(false)) throw new IOException("Output still protected.");
                guarded = false;
            }
        });
    }

    public void Info(int page, string group, string id, string title, string note, Func<string> read,
        BackendTiming timing = BackendTiming.ReadOnly) => _items.Add(new(page, group, id, title, note, timing, read));

    // A host can apply a live value before persistence fails. Retry a matching
    // request until the entire write succeeds, without replaying clean no-ops.
    private static Action<T, T> DistinctWriter<T>(Action<T> apply, Func<T, bool>? savedMatches = null) where T : notnull
    {
        T? pending = default;
        bool failed = false;
        return (current, next) =>
        {
            var comparer = EqualityComparer<T>.Default;
            if (comparer.Equals(current, next) && !(failed && comparer.Equals(pending, next)) &&
                (savedMatches == null || savedMatches(next))) return;
            pending = next;
            failed = true;
            apply(next);
            failed = false;
            pending = default;
        };
    }

    public void Switch(int page, string group, string id, string title, string note, Func<bool> read, Action<bool> apply,
        bool initial, BackendTiming timing = BackendTiming.Live, Func<bool>? ready = null, bool reset = true,
        Func<string?>? confirmChange = null, Func<string?>? lockedReason = null, Func<string?>? stateLabel = null)
    {
        var write = DistinctWriter(apply);
        _items.Add(new(page, group, id, title, note, timing, () => stateLabel?.Invoke() ?? (read() ? "已开启" : "已关闭"),
            step =>
            {
                if (step == 0 && !reset) return;
                bool current = read();
                write(current, step == 0 ? initial : !current);
            },
            ready, true, confirmChange, lockedReason) { ReadStored = () => read() });
    }

    public void Choice<T>(int page, string group, string id, string title, string note, Func<T> read, Action<T> apply,
        T[] choices, T initial, Func<T, string>? label = null, BackendTiming timing = BackendTiming.Live,
        Func<bool>? ready = null, Func<string?>? confirmChange = null, Func<string?>? lockedReason = null) where T : notnull =>
        DynamicChoice(page, group, id, title, note, read, apply, () => choices, () => initial, label, timing, ready, confirmChange, lockedReason);

    public void DynamicChoice<T>(int page, string group, string id, string title, string note, Func<T> read, Action<T> apply,
        Func<T[]> options, Func<T> initial, Func<T, string>? label = null, BackendTiming timing = BackendTiming.Live,
        Func<bool>? ready = null, Func<string?>? confirmChange = null, Func<string?>? lockedReason = null,
        Func<T, bool>? savedMatches = null) where T : notnull
    {
        var write = DistinctWriter(apply, savedMatches);
        _items.Add(new(page, group, id, title, note, timing, () => label?.Invoke(read()) ?? read().ToString()!, step =>
        {
            T[] choices = options();
            if (choices.Length == 0) throw new InvalidDataException();
            T current = read();
            int i = Array.IndexOf(choices, current);
            int candidate = i >= 0 ? i + step : step > 0 ? 0 : choices.Length - 1;
            // Native sliders can leave a valid value between the drawer's presets.
            if (i < 0 && current is int or float && choices.SequenceEqual(choices.Order()))
                candidate = ~Array.BinarySearch(choices, current) + (step < 0 ? -1 : 0);
            T next = step == 0 ? initial() : choices[(candidate + choices.Length) % choices.Length];
            write(current, next);
        }, ready, ConfirmChange: confirmChange, LockedReason: lockedReason)
        {
            ReadStored = () => read(),
            SelectIndex = index =>
            {
                T[] choices = options();
                if ((uint)index >= choices.Length) return false;
                write(read(), choices[index]);
                return true;
            }
        });
    }

    public bool Select(BackendSetting item, int index)
    {
        _pending = null;
        if (!_items.Exists(entry => ReferenceEquals(entry, item)) || !item.Editable ||
            item.ConfirmChange?.Invoke() != null || item.SelectIndex == null) return false;
        try { return item.SelectIndex(index); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    // Only the latest prompt can authorize a write. Paused switches can
    // share a display label despite having different stored values.
    private BackendReview? _pending;

    private static BackendReview? Inspect(BackendSetting item, int step)
    {
        var route = item.Route?.Invoke(step);
        string? prompt = route?.Prompt ?? item.ConfirmChange?.Invoke();
        return prompt == null ? null : new(item, Math.Sign(step), item.ReadStored?.Invoke() ?? item.Value,
            item.Value, prompt, route);
    }

    public BackendReview? Review(BackendSetting item, int step) =>
        _pending = step != 0 && _items.Exists(entry => ReferenceEquals(entry, item)) && item.Editable
            ? Inspect(item, step) : null;

    public bool Change(BackendSetting item, int step, BackendReview? confirmed = null)
    {
        var pending = _pending;
        _pending = null;
        if (!_items.Exists(entry => ReferenceEquals(entry, item)) || !item.Editable) return false;
        try
        {
            if (confirmed != null && (!ReferenceEquals(confirmed, pending) || !ReferenceEquals(confirmed.Item, item)) ||
                Inspect(item, step) != confirmed) return false;
            if (item.Route != null)
            {
                if (confirmed?.Route is not { } route || item.Connect == null) return false;
                item.Connect(route);
            }
            else item.Write!(Math.Sign(step));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    public bool Reset(int page)
    {
        _pending = null;
        bool success = true;
        // One reset can disable a sink and remove a later setting's consent prompt.
        // Never expand the original eligible set. Recheck it before each write.
        bool Eligible(BackendSetting item) => item.Page == page && item.Route == null &&
            item.Editable && item.ConfirmChange?.Invoke() == null;
        foreach (var item in _items.Where(Eligible).ToArray())
            if (Eligible(item)) success &= Change(item, 0);
        return success;
    }
}
