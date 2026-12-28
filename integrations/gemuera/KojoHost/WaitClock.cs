#nullable enable
using System;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

internal readonly record struct WaitStamp(Guid Session, long Load, long Content, long Request, long Revision);
internal sealed record WaitTime(long? Remaining, long Period, long Delay);

// Owner writes; a view only observes an immutable snapshot. A republished
// revision must not renew the real deadline or restart a paint period.
internal sealed class WaitClock
{
    private sealed record Armed(WaitStamp Frame, WaitKey Key, long? Deadline, long Period,
        long NextTick, long RefreshRevision, long AttachedAt);
    private Armed? armed;
    private long period, nextTick;
    private long? restoredDeadline;

    internal void Schedule(long now, long delay, long interval)
    {
        if (delay <= 0 || interval <= 0) throw new CoreException("INVALID_DEADLINE");
        period = interval;
        nextTick = checked(now + delay);
    }

    internal void Bind(WaitStamp frame, long now, long? nativeDeadline, PendingWait? wait)
    {
        var previous = armed;
        var key = wait?.Key ?? default;
        bool same = previous != null && previous.Key == key &&
            (previous.Frame with { Revision = frame.Revision }) == frame;
        long? deadline = same ? previous!.Deadline : restoredDeadline;
        if (wait == null) deadline ??= nativeDeadline;
        else if ((wait.Timing & 1) != 0) deadline ??= checked(now + wait.Deadline.Scalar);
        if (!same && period == 0 && wait is { Timing: 2, Deadline.Scalar: > 0 })
            Schedule(now, wait.Deadline.Scalar, wait.Deadline.Scalar);
        // A refresh without an authored interval (including timing 3) subscribes
        // to the renderer's frame pump. Never treat deadline as a paint period.
        if (!same && period == 0 && wait is { Timing: 2 or 3 }) period = -1;
        var next = new Armed(frame, key, deadline, same ? previous!.Period : period,
            same ? previous!.NextTick : nextTick, same ? previous!.RefreshRevision : 0,
            same && previous!.Deadline.HasValue ? previous.AttachedAt : now);
        period = nextTick = 0;
        restoredDeadline = null;
        Volatile.Write(ref armed, next);
    }

    internal void Clear()
    {
        period = nextTick = 0;
        restoredDeadline = null;
        Volatile.Write(ref armed, null);
    }

    internal WaitTime? Capture(WaitKey key, long now)
    {
        var a = armed;
        if (a == null || a.Key != key || key == default || a.Deadline <= now) return null;
        return new(a.Deadline - now, a.Period, a.Period > 0 ? Math.Max(1, a.NextTick - now) : 0);
    }

    internal static bool Valid(WaitTime time, PendingWait wait, long now) =>
        ((wait.Timing & 1) == 0 ? time.Remaining == null : time.Remaining is long left &&
            left > 0 && left <= wait.Deadline.Scalar && left <= long.MaxValue - now) &&
        ((wait.Timing & 2) == 0 ? time.Period == 0 && time.Delay == 0 :
            time.Period == -1 && time.Delay == 0 || time.Period > 0 && time.Delay > 0 &&
            time.Delay <= time.Period && time.Period <= long.MaxValue - now);

    internal void Restore(WaitTime time, long now)
    {
        restoredDeadline = now + time.Remaining;
        period = time.Period;
        nextTick = now + time.Delay;
    }

    internal WaitKey Due(WaitStamp frame, long now) => armed is { } a && a.Frame == frame &&
        a.Deadline <= now ? a.Key : default;

    internal WaitKey Tick(WaitStamp frame, long now)
    {
        var current = armed;
        if (current == null || current.Frame != frame) return default;
        if (current.Key != default && current.Deadline <= now) return current.Key;
        if (current.Period > 0 && now >= current.NextTick)
        {
            long delay = current.Period - (now - current.NextTick) % current.Period;
            Volatile.Write(ref armed, current with { NextTick = checked(now + delay),
                RefreshRevision = current.RefreshRevision + 1 });
        }
        return default;
    }

    // Diagnostic only. Preserve the first attachment across redraws so a late
    // renderer observation cannot be mistaken for a late native timer.
    internal (long AttachedAt, long Deadline)? Attachment(WaitStamp shown)
    {
        var current = Volatile.Read(ref armed);
        return current?.Deadline is long deadline && current.Frame == shown
            ? (current.AttachedAt, deadline) : null;
    }

    internal long? RemainingMs(WaitStamp shown, long now)
    {
        var current = Volatile.Read(ref armed);
        return current?.Deadline is long deadline && current.Frame == shown ? Math.Max(0L, deadline - now) : null;
    }

    internal long? RefreshRevision(WaitStamp shown, long renderFrame, long? now = null)
    {
        var current = Volatile.Read(ref armed);
        // The UI samples the deadline and revision from one publication.
        // Clock diagnostics may inspect the last revision even after expiry.
        if (current == null || current.Frame != shown || current.Period == 0 || current.Deadline <= now) return null;
        return current.Period < 0 ? renderFrame : current.RefreshRevision;
    }
}
