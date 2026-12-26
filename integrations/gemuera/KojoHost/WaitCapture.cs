#nullable enable
using System;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// The world (including the generator itself) stays native. The core snapshot
// carries the matching cursor for cross-checking before either state is installed.
internal sealed record KojoCheckpoint(CoreSnapshot Core, ulong LastInvocation, WaitTime? Clock = null, PackageKey? Route = null)
{
    internal string? ContinuationKey()
    {
        if (Core is not { Wait: not null } || Core.Frames.IsDefaultOrEmpty ||
            Core.Frames.Length > 64 || Core.Frames[^1] is not { } frame) return null;
        string key = FormattableString.Invariant($"kojo-v1:{Core.Identity.Package}:{Core.Identity.Tables}:{Core.Identity.Owner}:{frame.Cursor.Block}:{frame.Cursor.Node}:{Core.Wait.WaitId}");
        return Route is { } r ? key + FormattableString.Invariant($":{r.Domain}:{r.ActorNo}:{r.Author}:{r.EventClass}:{r.EventKey}:{r.Variant}") : key;
    }
}

internal static class WaitCapture
{
    private static readonly IWaitCaptureGuard Guard = new WaitCaptureGuard();

    internal static CaptureDecision Check(KojoSession? owner, uint nativeDepth, bool unknown,
        bool dynamicOrRef, bool pending, bool stable, out StackState stack)
    {
        stack = owner is null
            ? new(0, nativeDepth, 0, false, dynamicOrRef, pending, stable)
            : owner.Stack(nativeDepth, dynamicOrRef, pending, stable);
        // Keep observed mixed evidence even if some older frames are unreadable.
        if (unknown) stack = stack.CoreDepth == 0
            ? stack with { CompatDepth = uint.MaxValue }
            : stack with { CoreDepth = uint.MaxValue };
        return Guard.CanCapture(stack);
    }
}
