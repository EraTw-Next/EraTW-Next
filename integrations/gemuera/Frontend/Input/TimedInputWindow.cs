#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal static class TimedInputWindow
{
    // WinmmTimer is a wrapping uint. Subtract before widening, including
    // when the first sample arrives on the other side of the wrap.
    internal static long Remaining(long start, long end, uint now) =>
        Math.Max(0, end - start - unchecked(now - (uint)start));

    internal static bool Open(long? remaining) => remaining is null or > 0;

    // Probes need a fresh request for synthetic key release. Real players
    // retain the whole interval, including the last positive millisecond.
    internal static bool Fresh(long duration, long? remaining) =>
        duration > 0 && remaining <= duration && remaining >= duration - duration / 2;
}
