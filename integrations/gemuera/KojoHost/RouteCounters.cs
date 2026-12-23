#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace EraTW.Next.GEmuera;

internal readonly record struct RouteCounterSnapshot(
    long RouteHits,
    long RouteMisses,
    string[] ProbePoints,
    string[] UnexpectedStacks);

// Counters are incremented only by a real route lookup or dispatch call. They
// intentionally expose no synthetic baseline and no default success verdict.
internal static class RouteCounters
{
    private static long routeHits, routeMisses;
    private static readonly ConcurrentDictionary<string, byte> probePoints = new(StringComparer.Ordinal);
    private static readonly ConcurrentQueue<string> unexpectedStacks = new();

    internal static void RecordHit()
    {
        Interlocked.Increment(ref routeHits);
        probePoints.TryAdd("route.lookup.hit", 0);
    }

    internal static void RecordMiss()
    {
        Interlocked.Increment(ref routeMisses);
        probePoints.TryAdd("route.lookup.miss", 0);
    }

    internal static void RecordParameterPreparation()
    {
        probePoints.TryAdd("route.parameter-preparation", 0);
    }

    internal static void RecordUnexpected(Exception error)
    {
        if (error is null) throw new ArgumentNullException(nameof(error));
        unexpectedStacks.Enqueue(error.StackTrace ?? error.GetType().FullName ?? "unknown");
        probePoints.TryAdd("route.unexpected", 0);
    }

    internal static RouteCounterSnapshot Snapshot() => new(
        Interlocked.Read(ref routeHits), Interlocked.Read(ref routeMisses),
        [.. probePoints.Keys], [.. unexpectedStacks]);
}
