#nullable enable
using System;
using System.Collections.Generic;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// The host supplies resolved, typed endpoints, not a lookup by script/builtin name.
// A scheduler wait is outside IAtomicHost: it owns input presentation until Resume.
internal sealed class KojoSession : IAtomicHost, ICorePorts, ICoreDispatch
{
    private const string Violation = "BRIDGE_ATOMIC_VIOLATION";
    private readonly object gate = new();
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private CoreProgram program;
    private bool graphReady = true;
    private PackageKey? activeRoute;
    internal PackageSession? StagePackage() => routes.Package?.Stage();
    private readonly ulong session;
    private readonly RouteDispatch routes;
    private readonly CompatDispatch compat;
    private readonly ICorePorts ports;
    private readonly Dictionary<uint, (IAtomicHost Endpoint, bool CrossesBridge)> services = new();
    private readonly Func<long> nativeRequest;
    private Execution execution;
    private ulong epoch = 1, lastInvocation, completed;
    private uint parents, executionParents, atomicDepth, bridgeDepth;
    private bool running, violated;
    private ServiceResult lastResult;
    private uint lastCapability;

    internal KojoSession(ulong session, CoreProgram program, RouteDispatch routes, CompatDispatch compat,
        ICorePorts ports, IEnumerable<KeyValuePair<Binding, IAtomicHost>> approved, Func<long> nativeRequest)
    {
        this.session = session;
        this.program = program;
        this.routes = routes;
        activeRoute = routes.Package?.Title;
        this.compat = compat;
        this.ports = ports;
        this.nativeRequest = nativeRequest;
        foreach (var (binding, endpoint) in approved)
        {
            // Mode 1 covers both Read (bit 0) and Pure (bit 2); the verifier
            // enforces the specific operation against the trusted descriptor.
            int permission = binding.Mode switch { 1 => 5, 2 or 3 => 2, 4 or 6 or 7 => 4, _ => 0 };
            if (binding.Id == 0 || (binding.Permission & permission) == 0 || endpoint is null ||
                routes.Package is { } package && (binding.Id > package.Grants.Count ||
                    package.Grants[(int)binding.Id - 1] != binding) ||
                !services.TryAdd(binding.Id, (endpoint, binding.Mode is 2 or 3 or 4)))
                throw new CoreException("CAPABILITY_DENIED");
        }
        execution = new(program, this, this, epoch);
    }

    private bool IsOwner => Environment.CurrentManagedThreadId == ownerThread;
    internal uint Depth => execution.Depth;
    internal PendingWait? Waiting => execution.Waiting;
    internal PendingWait? OwnedWait { get { lock (gate) return parents > executionParents ? null : Waiting; } }
    internal ulong Epoch { get { lock (gate) return epoch; } }

    internal Step Start(in KojoRoute route) => Start(route, out _);
    internal Step Start(in KojoRoute route, out bool service)
    {
        service = false;
        if (!IsOwner) return new(3, default, default, default, "INPUT_STALE");
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!routes.Prepare(route, out var call)) return new(3, default, default, default, "CAPABILITY_DENIED");
        if (!call.IsService) return Run(call.Entry, null, true, call.Key, started);
        service = true;
        return RunService(call);
    }

    // Host scheduler entry for a linked source site. Never allow a forged
    // mapping to fall through to a core entry or publish a title return.
    internal Step RunNativeSite(in LegacySite site)
    {
        if (!IsOwner) return new(3, default, default, default, "INPUT_STALE");
        var route = compat.NativeRoute(site);
        if (!routes.Prepare(route, out var call) || !call.IsService)
            throw new CoreException("CAPABILITY_DENIED");
        return RunService(call, site);
    }

    private Step RunService(in RouteDispatch.Call call, LegacySite? caller = null)
    {
        var body = routes.Package!.ReadCompat(call.Key, call.Entry);
        bool suspended = compat.DispatchNative(this, call.Key, body, caller);
        return new(suspended ? (byte)1 : (byte)2, call.Entry, default, default, "OK");
    }

    // The old scheduler owns the native request, never a second core WaitKey.
    private CompatDispatch.Continuation? nativeParent;
    internal long? NativeWaitRequestId { get; private set; }

    internal void BeginNativeWait(CompatDispatch.Permit permit, LegacyValue payload,
        Action<CompatDispatch.Permit, LegacyValue> begin)
    {
        if (!IsOwner || nativeParent != null) throw new CoreException(Violation);
        var parent = EnterCompat();
        nativeParent = parent;
        try
        {
            begin(permit, payload);
            long request = nativeRequest();
            if (request < 0 || request == parent.NativeParentRequest) throw new CoreException(Violation);
            NativeWaitRequestId = request;
        }
        catch
        {
            nativeParent = null;
            parent.Dispose();
            throw;
        }
    }

    // Called after native completion, timeout, cancellation or unwind, on the VM owner.
    internal bool FinishNativeWait(long request)
    {
        if (!IsOwner || NativeWaitRequestId != request || nativeParent is not { } parent) return false;
        NativeWaitRequestId = null;
        nativeParent = null;
        parent.Dispose();
        return true;
    }

    internal Step Continue(NodeRef cursor) => Run(cursor, null, false);
    internal Step Resume(in Answer answer) => Run(default, answer, false);

    private Step Run(NodeRef cursor, Answer? input, bool start, PackageKey route = default, long started = 0)
    {
        lock (gate)
        {
            if (atomicDepth != 0 || running)
            {
                violated = true;
                return new(3, cursor, default, default, Violation);
            }
            if (!IsOwner || nativeParent != null || (start ? Depth != 0 : Depth == 0) ||
                (!start && parents > executionParents) ||
                (input is { } answer && Waiting?.Key != answer.Key))
                return new(3, cursor, default, default, "INPUT_STALE");
            if (start) executionParents = parents;
            running = true;
            violated = false;
            ++epoch;
        }
        try
        {
            if (start && routes.Package is { } package && (!graphReady || route != activeRoute))
            {
                // Start requires zero core depth; foreign parents remain tracked for capture.
                package.ReleaseGraph();
                graphReady = false;
                program = package.EnterResolved(route, cursor, started);
                execution = new(program, this, this, epoch);
                activeRoute = route;
                graphReady = true;
            }
            var step = input is { } a ? execution.Resume(a) : execution.Advance(session, cursor);
            if ((step.State == 2 || step.State == 3 && Depth == 0) && routes.Package is { } finished)
            {
                finished.ReleaseGraph();
                graphReady = false;
            }
            return step;
        }
        finally { lock (gate) running = false; }
    }

    // Invocation IDs are minted and consumed synchronously in increasing order.
    // One terminal receipt plus the high-water mark rejects all older requests,
    // including failures and IDs retired by a cold restore, without a read cache.
    ulong ICorePorts.NextInvocationId() => checked(++lastInvocation);
    int ICorePorts.Draw(uint site, int count) => ports.Draw(site, count);
    void ICorePorts.Say(ReadOnlySpan<Rendered> text, uint style, byte flags) => ports.Say(text, style, flags);
    void ICorePorts.Accept(in Answer answer) => ports.Accept(answer);

    (CoreProgram Program, NodeRef Entry)? ICoreDispatch.ResolveDispatch(string name)
    {
        if (!IsOwner || !running || atomicDepth != 0) throw new CoreException(Violation);
        return routes.ResolveDispatch(name);
    }

    public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId)
    {
        (IAtomicHost Endpoint, bool CrossesBridge) service;
        lock (gate)
        {
            if (atomicDepth != 0)
            {
                violated = true;
                return new(2, default, Violation);
            }
            if (!services.TryGetValue(capability, out service)) return new(1, default, "CAPABILITY_DENIED");
            if (!IsOwner || invocationId == 0 || invocationId != lastInvocation) return new(2, default, Violation);
            if (invocationId == completed)
                return lastCapability == capability ? lastResult : new(2, default, Violation);
            if (!running || invocationId < completed) return new(2, default, Violation);
            ++atomicDepth;
            if (service.CrossesBridge) ++bridgeDepth;
            ++epoch;
        }
        ServiceResult result = new(2, default, "HOST_FAULT");
        try
        {
            long before = nativeRequest();
            RouteCounters.RecordParameterPreparation();
            result = service.Endpoint.Invoke(capability, args, invocationId);
            if (nativeRequest() != before || result.State > 2 || result.Code is "WAIT" or "INPUT")
                result = new(2, default, Violation);
        }
        catch (CoreException error) { result = new(2, default, error.Code); }
        finally
        {
            lock (gate)
            {
                if (violated) result = new(2, default, Violation);
                completed = invocationId;
                lastCapability = capability;
                lastResult = result;
                if (service.CrossesBridge) --bridgeDepth;
                --atomicDepth;
            }
        }
        return result;
    }

    internal void Schedule(uint target, ReadOnlySpan<Value> args)
    {
        // Binary services require a checked route and site, never just an ID.
        if (routes.Package != null) throw new CoreException("CAPABILITY_DENIED");
        compat.Dispatch(this, target, args);
    }

    // Leases belong to this session, not to a ThreadStatic. A yielded public ERB
    // retains the parent across thread hops, nested callbacks and scheduler turns.
    internal CompatDispatch.Continuation EnterCompat()
    {
        lock (gate)
        {
            if (atomicDepth != 0 || running || !IsOwner || nativeParent != null)
            {
                violated = true;
                throw new CoreException(Violation);
            }
            var parent = new CompatDispatch.Continuation(this, Waiting?.Key ?? default, nativeRequest());
            ++parents;
            ++epoch;
            return parent;
        }
    }

    internal void LeaveCompat()
    {
        lock (gate) { --parents; ++epoch; }
    }

    internal StackState Stack(uint nativeDepth, bool dynamicOrRef, bool pending, bool stable)
    {
        lock (gate)
            return new(Depth, nativeDepth + parents, bridgeDepth + parents, parents != 0 || execution.HasDispatch,
                dynamicOrRef, pending, stable && !running && (Depth == 0 || Waiting != null));
    }

    internal bool CommitIfCurrent(ulong expected, Action install)
    {
        lock (gate)
        {
            if (!IsOwner || epoch != expected || running || parents != 0 || atomicDepth != 0) return false;
            install();
            return true;
        }
    }

    internal KojoCheckpoint Capture(in StackState stack, long[] randomState)
    {
        lock (gate)
        {
            var live = Stack(stack.CompatDepth, stack.DynamicOrRef, stack.PendingInput, IsOwner && stack.AtStableWait);
            var decision = new WaitCaptureGuard().CanCapture(live);
            if (!decision.Allowed) throw new CoreException(decision.Code);
            return new(execution.Capture(stack, [.. randomState]), lastInvocation, Route: activeRoute);
        }
    }

    internal Action PrepareRestore(KojoCheckpoint saved, PackageSession? stagedPackage = null)
    {
        if (saved.ContinuationKey() is null || saved.LastInvocation == ulong.MaxValue ||
            saved.Core.Wait.Key.Epoch == ulong.MaxValue) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        foreach (var frame in saved.Core.Frames)
        {
            if (frame is null || frame.Committed.IsDefault) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
            foreach (ulong id in frame.Committed)
                if (id > saved.LastInvocation) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        }
        ulong expected = Epoch;
        ulong next = checked(Math.Max(expected, saved.Core.Wait.Key.Epoch) + 1);
        var restoredProgram = program;
        if (routes.Package != null)
        {
            if (stagedPackage == null || saved.Route is not { } route || stagedPackage.Identity != routes.Package.Identity)
                throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
            restoredProgram = stagedPackage.Enter(route, out var root);
            if (root != saved.Core.Frames[0].Entry) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        }
        else if (saved.Route != null) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        var staged = new Execution(restoredProgram, this, this, next);
        Step step = staged.Restore(saved.Core, session, next);
        if (step.State != 1) throw new CoreException(step.Code);
        return () =>
        {
            if (!CommitIfCurrent(expected, () =>
            {
                if (routes.Package is { } live) live.InstallGraph(stagedPackage!);
                activeRoute = saved.Route;
                program = restoredProgram;
                graphReady = true;
                executionParents = 0;
                execution = staged;
                epoch = next;
                lastInvocation = completed = Math.Max(lastInvocation, saved.LastInvocation);
                lastCapability = 0;
                lastResult = default;
            })) throw new CoreException("CHECKPOINT_NOT_STABLE");
        };
    }
}
