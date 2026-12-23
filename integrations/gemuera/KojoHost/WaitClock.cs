#nullable enable
using System;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// Owner writes; the view only reads immutable snapshots. A force-published
// revision of the same request does not buy more time or restart the phase.
internal sealed class WaitClock
{
    private sealed record Armed(NativeFrame Frame, WaitKey Key, long? Deadline, long Period,
        long NextTick, long RefreshRevision);
    private Armed? armed;
    private long period, nextTick;

    internal void Schedule(long now, long delay, long interval)
    {
        if (delay <= 0 || interval <= 0) throw new CoreException("INVALID_DEADLINE");
        period = interval;
        nextTick = checked(now + delay);
    }

    internal void Bind(NativeFrame frame, long now, long? nativeDeadline, PendingWait? wait)
    {
        var previous = armed;
        var key = wait?.Key ?? default;
        bool same = previous != null && previous.Key == key && previous.Frame.SessionId == frame.SessionId &&
            previous.Frame.LoadEpoch == frame.LoadEpoch && previous.Frame.ContentEpoch == frame.ContentEpoch &&
            previous.Frame.RequestId == frame.RequestId;
        long? deadline = same ? previous!.Deadline : null;
        deadline ??= nativeDeadline;
        if (deadline == null && wait != null && (wait.Timing & 1) != 0)
            deadline = checked(now + wait.Deadline.Scalar);
        if (!same && period == 0 && wait is { Timing: 2, Deadline.Scalar: > 0 })
            Schedule(now, wait.Deadline.Scalar, wait.Deadline.Scalar);
        var next = new Armed(frame, key, deadline, same ? previous!.Period : period,
            same ? previous!.NextTick : nextTick, same ? previous!.RefreshRevision : 0);
        period = nextTick = 0;
        Volatile.Write(ref armed, next);
    }

    internal void Clear()
    {
        period = nextTick = 0;
        Volatile.Write(ref armed, null);
    }

    internal WaitKey Tick(NativeFrame frame, long now)
    {
        var current = armed;
        if (current == null || !ReferenceEquals(current.Frame, frame)) return default;
        if (current.Key != default && current.Deadline is long due && now >= due) return current.Key;
        if (current.Period > 0 && now >= current.NextTick)
        {
            long delay = current.Period - (now - current.NextTick) % current.Period;
            Volatile.Write(ref armed, current with { NextTick = checked(now + delay),
                RefreshRevision = current.RefreshRevision + 1 });
        }
        return default;
    }

    internal long? RemainingMs(NativeFrame shown, long now)
    {
        var current = Volatile.Read(ref armed);
        if (current?.Deadline is not long deadline || !current.Frame.SameInput(shown) ||
            current.Frame.LoadEpoch != shown.LoadEpoch || current.Frame.ContentEpoch != shown.ContentEpoch ||
            current.Frame.DecisionId != shown.DecisionId) return null;
        return Math.Max(0L, deadline - now);
    }

    internal long? RefreshRevision(NativeFrame shown)
    {
        var current = Volatile.Read(ref armed);
        return current is { Period: > 0 } && current.Frame.SameInput(shown) &&
            current.Frame.LoadEpoch == shown.LoadEpoch && current.Frame.ContentEpoch == shown.ContentEpoch
            ? current.RefreshRevision : null;
    }
}
