#nullable enable
using System;

namespace EraTW.Next.GEmuera;

// Presentation-only identity. No conversion of text commands to integers,
// no VM references, and no serialization of the current wait.
internal readonly record struct PresentationWaitKey(Guid Session, long Request, long Revision,
    long Load, long Content, long Generation, string? Decision)
{
    // Only a native choice fingerprint can survive a transport-only redisplay.
    // A typed command, gesture or raw wait must always use the exact key.
    internal bool SameDecision(PresentationWaitKey other) => Request >= 0 && other.Request >= 0 &&
        Decision is { Length: > 0 } && Decision == other.Decision && Session == other.Session &&
        Load == other.Load && Content == other.Content;
}

internal interface IHostCommandProxy
{
    bool TryDispatch(PresentationWaitKey wait, string value, Func<string, bool> send);
}

internal sealed class HostCommandProxy(Func<PresentationWaitKey?> current) : IHostCommandProxy
{
    // A semantically identical redisplay may refresh the live key, never
    // the remaining time. The mailbox checks the clock again under its lock.
    internal static PresentationWaitKey? Resolve(PresentationWaitKey shown, PresentationWaitKey live,
        bool exact, long? remaining) =>
        TimedInputWindow.Open(remaining) && (exact ? live == shown : live.SameDecision(shown)) ? live : null;

    public bool TryDispatch(PresentationWaitKey wait, string value, Func<string, bool> send) =>
        wait.Request >= 0 && current() == wait && send(value);
}

internal sealed class UiConfirmation
{
    private long _serial;
    private Action? _pending;

    public long Ask(Action action) { _pending = action; return ++_serial; }
    public void Cancel() => _pending = null;
    public bool Accept(long serial)
    {
        if (serial != _serial || _pending is not { } action) return false;
        _pending = null;
        action();
        return true;
    }
}
