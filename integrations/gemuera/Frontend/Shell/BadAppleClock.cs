#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal struct BadAppleClock
{
    public const int Count = 6572;
    // The source's 33 ms wait threshold ends 2.27 s before the soundtrack.
    // At 30 fps the MP3 outlasts the grid by 83 ms. Hold the last grid until it loops.
    private const double Rate = 30;
    private double _lastMix, _heard, _origin;
    public double Position { get; private set; }

    public int Audio(double position, double duration, double offset)
    {
        // The driver can report a slightly older mix during a callback. Only
        // a wrap, not a small backwards step, starts another pass.
        if (_lastMix - position > duration / 2) _origin += duration;
        _lastMix = position;
        _heard = Math.Max(_heard, _origin + position + offset);
        Position = _heard % duration;
        return Frame(Position);
    }

    public static int Silent(double elapsed) => Frame(elapsed % (Count / Rate));

    private static int Frame(double seconds) => Math.Min(Count, (int)(seconds * Rate) + 1);
}
