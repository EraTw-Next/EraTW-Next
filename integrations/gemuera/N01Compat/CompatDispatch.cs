#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// Only the native scheduler installs these already resolved endpoints. No script text,
// reflection or operation name crosses this boundary. Mode 5 is never an atomic call.
internal sealed class CompatDispatch
{
    internal delegate void Schedule(ReadOnlySpan<Value> arguments, Continuation parent);
    private readonly Dictionary<uint, Schedule> targets = new();

    internal CompatDispatch(IEnumerable<KeyValuePair<Binding, Schedule>> allowed)
    {
        foreach (var (binding, target) in allowed)
            if (binding.Id == 0 || binding.Mode != 5 || (binding.Permission & 4) == 0 ||
                target is null || !targets.TryAdd(binding.Id, target))
                throw new CoreException("CAPABILITY_DENIED");
    }

    // A successful dispatch transfers the lease to the old scheduler. Public ERB may
    // wait or callback before completing, even on another thread. Never pop on yield.
    internal void Dispatch(KojoSession owner, uint target, ReadOnlySpan<Value> arguments)
    {
        if (!targets.TryGetValue(target, out var schedule)) throw new CoreException("CAPABILITY_DENIED");
        RouteCounters.RecordParameterPreparation();
        var parent = owner.EnterCompat();
        try { schedule(arguments, parent); }
        catch { parent.Dispose(); throw; }
    }

    internal sealed class Continuation(KojoSession owner, WaitKey request, long nativeRequest) : IDisposable
    {
        private KojoSession? active = owner;
        internal WaitKey ParentRequest { get; } = request;
        internal long NativeParentRequest { get; } = nativeRequest;
        public void Dispose() => Interlocked.Exchange(ref active, null)?.LeaveCompat();
    }
}
