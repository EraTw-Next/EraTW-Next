#nullable enable
using System;
using System.Collections.Generic;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// NO is an identity, never a current character slot. No fallback author.
internal readonly record struct KojoRoute(uint Domain, uint ActorNo, uint Author, uint EventClass,
    uint EventKey, uint Variant);

// Supplied on the VM owner from verified in-memory compiler output. Publish
// installs the native request (or handles Return); rebind only receives the
// replacement key after load, never redraws or executes the original prompt.
internal sealed record KojoMount(ulong Session, CoreProgram Program, RouteDispatch Routes,
    CompatDispatch Compat, ICorePorts Ports, IEnumerable<KeyValuePair<Binding, IAtomicHost>> Services,
    KojoRoute? Entry, Action<Step, PendingWait?> Publish, Action<PendingWait> Rebind);

// Mounted only by the verified native loader. Not an IAtomicHost: callers cannot
// supply a binding number or invoke these operations through the service map.
internal interface ISystemGate
{
    void RequireRoot(KojoSession owner, PackageSession package, PackageKey root, bool dispatch);
    Value Apply(string name, object activation, DataRef source, ReadOnlySpan<Value> args);
    void SnapshotMob();
    void RestoreMob(bool csv);
    void ConsumeLoad(KojoSession session);
    void Boundary(byte state, uint waitId = 0);
}

internal sealed class RouteDispatch
{
    private readonly Dictionary<KojoRoute, NodeRef> entries = new();

    internal RouteDispatch(IEnumerable<KeyValuePair<KojoRoute, NodeRef>> routes)
    {
        foreach (var (key, entry) in routes)
            if (entry.Block == 0 || entry.Node == 0 || !entries.TryAdd(key, entry))
                throw new CoreException("PACK_ROUTE");
    }

    // Sessions staged from the same open reader share immutable route targets,
    // never a body, page lease, arguments or continuation. Bounded by index lifetime.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PackageIndex, Call[]> boundRoutes = new();
    private readonly Call[]? slots;
    internal PackageSession? Package { get; }
    private readonly Func<string, bool>? dispatchAllowed;
    // Inject CompatDispatch.DispatchAllowed from the trusted mount, never from the package.
    internal ISystemGate? Gate { get; init; }
    internal RouteDispatch(PackageSession package, Func<string, bool>? dispatchAllowed = null)
    {
        if (dispatchAllowed == null && package.RequiresDispatch)
            throw new CoreException("CAPABILITY_DENIED");
        this.dispatchAllowed = dispatchAllowed;
        Package = package;
        slots = boundRoutes.GetValue(package.Index, static _ => new Call[64]);
    }
    internal static PackageKey Key(in KojoRoute key) =>
        new(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant);

    internal readonly record struct Call(PackageKey Key, NodeRef Entry, bool IsService);

    internal (CoreProgram Program, NodeRef Entry)? ResolveDispatch(string name)
    {
        if (Package == null || dispatchAllowed?.Invoke(name) != true)
            throw new CoreException("CAPABILITY_DENIED");
        try { return Package.ResolveDispatch(name); }
        catch (PackageException error) when (error.Code == "PACK_CAPABILITY")
        {
            throw new CoreException("CAPABILITY_DENIED");
        }
    }

    internal bool Prepare(in KojoRoute key, out Call call)
    {
        var bound = Key(key);
        // A numeric route must not bypass the scheduler's host name policy.
        if (Package?.DispatchRoute(bound) == true) { call = default; return false; }
        var probe = new RouteCounters.Probe(true);
        bool reused = false;
        bool found;
        if (slots != null)
        {
            lock (slots)
            {
                int home = bound.GetHashCode() & (slots.Length - 1);
                int index = home;
                do
                {
                    if (slots[index].Entry.Block == 0) break;
                    if (slots[index].Key == bound) { reused = true; break; }
                    index = (index + 1) % slots.Length;
                } while (index != home);
                if (reused) { call = slots[index]; found = true; }
                else
                {
                    found = Package!.Index.Resolve(bound, out var entry);
                    call = found ? new(bound, entry, Package.IsCompat(entry)) : default;
                    if (found) slots[index] = call;
                }
            }
        }
        else
        {
            found = entries.TryGetValue(key, out var entry);
            call = new(bound, entry, false);
            reused = found;
        }
        if (found) probe.Prepared(reused);
        probe.Route(found);
        return found;
    }

    internal bool Resolve(in KojoRoute key, out NodeRef entry)
    {
        bool found = Prepare(key, out var call);
        entry = call.Entry;
        return found;
    }
}
