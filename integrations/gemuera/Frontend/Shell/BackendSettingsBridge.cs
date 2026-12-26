#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal enum BackendTiming { Live, Restart, Session, ReadOnly, SaveBound }

internal sealed record BackendSetting(int Page, string Group, string Id, string Title, string Note,
    BackendTiming Timing, Func<string> Read, Action<int>? Write = null, Func<bool>? Ready = null, bool IsSwitch = false,
    Func<string?>? ConfirmChange = null, Func<string?>? LockedReason = null)
{
    internal Func<int, bool>? SelectIndex { get; init; }
    public bool Available => Ready?.Invoke() != false;
    public bool Editable => Available && Write != null && Timing is not (BackendTiming.ReadOnly or BackendTiming.SaveBound)
        && LockedReason?.Invoke() == null;
    public string Value => Available ? Read() : "未启用";
}

/// <summary>The drawer can change registered host controls only. Save-owned observations never have a setter.</summary>
internal interface IBackendSettingsBridge
{
    IReadOnlyList<BackendSetting> Items { get; }
    bool Change(BackendSetting item, int step);
    bool Select(BackendSetting item, int index);
    bool Reset(int page);
    Task<string> CheckDecoderFilesAsync();
}

internal sealed class BackendSettingsBridge : IBackendSettingsBridge
{
    private readonly List<BackendSetting> _items = [];
    public IReadOnlyList<BackendSetting> Items => _items;

    internal string DecoderFileStatus { get; private set; } = "未检测";

    public async Task<string> CheckDecoderFilesAsync()
    {
        DecoderFileStatus = "检测中";
        return DecoderFileStatus = await Task.Run(() => DecoderFiles());
    }

    // Match the playback resolver without launching either executable.
    internal static string DecoderFiles(string? directory = null)
    {
        bool Found(string tool)
        {
            try { FfmpegTools.Resolve(tool, directory); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        }
        return (Found("ffmpeg"), Found("ffprobe")) switch
        {
            (true, true) => "已找到",
            (true, false) => "缺 FFprobe",
            (false, true) => "缺 FFmpeg",
            _ => "均未找到"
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

    public void Info(int page, string group, string id, string title, string note, Func<string> read,
        BackendTiming timing = BackendTiming.ReadOnly) => _items.Add(new(page, group, id, title, note, timing, read));

    public void Switch(int page, string group, string id, string title, string note, Func<bool> read, Action<bool> apply,
        bool initial, BackendTiming timing = BackendTiming.Live, Func<bool>? ready = null, bool reset = true,
        Func<string?>? confirmChange = null, Func<string?>? lockedReason = null, Func<string?>? stateLabel = null) =>
        _items.Add(new(page, group, id, title, note, timing, () => stateLabel?.Invoke() ?? (read() ? "已开启" : "已关闭"),
            step => { if (step != 0 || reset && initial != read()) apply(step == 0 ? initial : !read()); },
            ready, true, confirmChange, lockedReason));

    public void Choice<T>(int page, string group, string id, string title, string note, Func<T> read, Action<T> apply,
        T[] choices, T initial, Func<T, string>? label = null, BackendTiming timing = BackendTiming.Live,
        Func<bool>? ready = null, Func<string?>? confirmChange = null, Func<string?>? lockedReason = null) where T : notnull =>
        DynamicChoice(page, group, id, title, note, read, apply, () => choices, () => initial, label, timing, ready, confirmChange, lockedReason);

    public void DynamicChoice<T>(int page, string group, string id, string title, string note, Func<T> read, Action<T> apply,
        Func<T[]> options, Func<T> initial, Func<T, string>? label = null, BackendTiming timing = BackendTiming.Live,
        Func<bool>? ready = null, Func<string?>? confirmChange = null, Func<string?>? lockedReason = null) where T : notnull
    {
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
            if (!EqualityComparer<T>.Default.Equals(current, next)) apply(next);
        }, ready, ConfirmChange: confirmChange, LockedReason: lockedReason)
        {
            SelectIndex = index =>
            {
                T[] choices = options();
                if ((uint)index >= choices.Length) return false;
                if (!EqualityComparer<T>.Default.Equals(read(), choices[index])) apply(choices[index]);
                return true;
            }
        });
    }

    public bool Select(BackendSetting item, int index)
    {
        if (!_items.Exists(entry => ReferenceEquals(entry, item)) || !item.Editable ||
            item.ConfirmChange?.Invoke() != null || item.SelectIndex == null) return false;
        try { return item.SelectIndex(index); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    public bool Change(BackendSetting item, int step)
    {
        if (!_items.Exists(entry => ReferenceEquals(entry, item)) || !item.Editable || step == 0 && item.ConfirmChange?.Invoke() != null) return false;
        try { item.Write!(Math.Sign(step)); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    public bool Reset(int page)
    {
        bool success = true;
        foreach (var item in _items)
            // A page reset cannot consent to recording or loss of a live replay buffer.
            if (item.Page == page && item.Editable && item.ConfirmChange?.Invoke() == null) success &= Change(item, 0);
        return success;
    }
}
