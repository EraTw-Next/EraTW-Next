#nullable enable
using System;
using System.Diagnostics;
using System.Threading;

namespace EraTW.Next.GEmuera;

// One explicitly armed local acceptance sample; no telemetry file, streaming
// trace, public protocol field, or timestamps during ordinary play.
internal sealed class TrialInteractionTiming(NativeFrame frame, string value)
{
    private static TrialInteractionTiming? _active;
    private readonly object _gate = new();
    private readonly long _started = Stopwatch.GetTimestamp();
    private long? _release, _enqueue, _receipt, _render;
    private Guid _intent;
    private bool _pressed, _stopped;
    private string? _outcome;
    private long? _following;
    internal string Value { get; } = value;
    internal bool Expired => Stopwatch.GetElapsedTime(_started).TotalSeconds >= 10;
    internal bool Matches(NativeFrame shown) => shown.SessionId == frame.SessionId &&
        shown.RequestId == frame.RequestId && shown.Revision == frame.Revision && shown.LoadEpoch == frame.LoadEpoch;
    internal void Arm() => Volatile.Write(ref _active, this);
    internal void Stop()
    {
        Interlocked.CompareExchange(ref _active, null, this);
        lock (_gate) _stopped = true;
    }

    internal void Pointer(bool pressed, bool inside)
    {
        lock (_gate)
        {
            if (_release.HasValue || Expired) return;
            if (pressed) _pressed = inside;
            else
            {
                if (_pressed && inside) _release = Stopwatch.GetTimestamp();
                _pressed = false;
            }
        }
    }

    internal static void Queued(NativeFrame frame, Guid intent, string value)
    {
        var sample = Volatile.Read(ref _active);
        if (sample is null || !sample.Matches(frame) || sample.Value != value) return;
        lock (sample._gate)
        {
            if (!sample._release.HasValue || sample._enqueue.HasValue || sample._stopped || sample.Expired) return;
            sample._enqueue = Stopwatch.GetTimestamp();
            sample._intent = intent;
        }
    }

    internal static void Receipt()
    {
        var sample = Volatile.Read(ref _active);
        if (sample is null || NextBridge.LastInput is not { } receipt) return;
        lock (sample._gate)
        {
            if (!sample._enqueue.HasValue || sample._receipt.HasValue || sample._stopped || sample.Expired ||
                receipt.IntentId != sample._intent || receipt.SessionId != sample.SessionId) return;
            sample._receipt = Stopwatch.GetTimestamp();
            sample._outcome = receipt.Outcome;
        }
    }

    private Guid SessionId => frame.SessionId;

    // Call after rendering, only for a proven operable viewport.
    internal bool Rendered(NativeFrame shown)
    {
        lock (_gate)
        {
            if (_render.HasValue || !_receipt.HasValue || _stopped || _outcome != "handled" ||
                shown.SessionId != frame.SessionId || shown.LoadEpoch != frame.LoadEpoch ||
                shown.Revision <= frame.Revision || shown.Receipt is not { } receipt || receipt.IntentId != _intent ||
                receipt.FollowingRequestId != shown.RequestId || shown.RequestId == frame.RequestId)
                return false;
            _following = shown.RequestId;
            _render = Stopwatch.GetTimestamp();
            return true;
        }
    }

    internal object Read()
    {
        static double? Ms(long? start, long? end) => start is long a && end is long b && b >= a
            ? Stopwatch.GetElapsedTime(a, b).TotalMilliseconds : null;
        lock (_gate) return new
        {
            ok = true, status = _render.HasValue ? "complete" : _stopped || Expired ? "incomplete" : "waiting",
            session = frame.SessionId, request = frame.RequestId, revision = frame.Revision,
            intent = _intent == Guid.Empty ? (Guid?)null : _intent, outcome = _outcome,
            followingRequest = _following, engineMouseReleaseToEnqueueMs = Ms(_release, _enqueue),
            enqueueToVmReceiptMs = Ms(_enqueue, _receipt), vmReceiptToRenderedOperableMs = Ms(_receipt, _render),
            engineMouseReleaseToRenderedOperableMs = Ms(_release, _render)
        };
    }
}
