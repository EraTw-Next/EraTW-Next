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

internal sealed class RouteDispatch
{
    private readonly Dictionary<KojoRoute, NodeRef> entries = new();

    internal RouteDispatch(IEnumerable<KeyValuePair<KojoRoute, NodeRef>> routes)
    {
        foreach (var (key, entry) in routes)
            if (entry.Block == 0 || entry.Node == 0 || !entries.TryAdd(key, entry))
                throw new CoreException("PACK_ROUTE");
    }

    internal PackageSession? Package { get; }
    internal RouteDispatch(PackageSession package) => Package = package;
    internal static PackageKey Key(in KojoRoute key) =>
        new(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant);

    internal bool Resolve(in KojoRoute key, out NodeRef entry)
    {
        bool hit = Package is { } package ? package.Index.Resolve(Key(key), out entry) : entries.TryGetValue(key, out entry);
        if (hit) RouteCounters.RecordHit(); else RouteCounters.RecordMiss();
        return hit;
    }
}
