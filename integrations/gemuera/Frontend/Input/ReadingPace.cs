#nullable enable
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

internal enum ReadingSpeed { Manual, Auto, Fast }

/// <summary>A play gesture is scoped to uninterrupted, untimed prose waits.
/// A choice cancels it, a temporary obstruction restarts the delay.</summary>
internal sealed class ReadingPace
{
    private PresentationWaitKey? _observed;
    private double _elapsed;
    private bool _sent;
    private ReadingSpeed _mode;
    public ReadingSpeed Mode
    {
        get => _mode;
        set { _mode = value; _elapsed = 0; }
    }

    public bool Advance(PresentationWaitKey? reading, double delta, bool paused)
    {
        if (reading == null) { Mode = ReadingSpeed.Manual; return false; }
        if (_observed != reading)
        {
            _observed = reading;
            _sent = false;
            _elapsed = 0;
        }
        if (paused || Mode == ReadingSpeed.Manual || _sent) { _elapsed = 0; return false; }
        _elapsed += delta;
        if (_elapsed < (Mode == ReadingSpeed.Auto ? 2.8 : .36)) return false;
        return _sent = true;
    }
}

/// <summary>Return a suffix length only for the entire current menu, in exact
/// order. The caller supplies newest lines first. Single-line prose is retained.</summary>
internal static class CommandEcho
{
    public static int Count(IEnumerable<string> newestFirst, IReadOnlyList<string> labels)
    {
        if (labels.Count < 2) return 0;
        int remaining = labels.Count, taken = 0;
        foreach (string line in newestFirst)
        {
            taken++;
            string raw = line.Trim();
            if (raw.Length == 0) continue;
            if (raw != labels[--remaining].Trim()) return 0;
            if (remaining == 0) return taken;
        }
        return 0;
    }
}
