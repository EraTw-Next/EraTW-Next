#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace EraTW.Next.GEmuera;

// One explicit, process-wide replay interval. Sample each synchronous region
// on its own thread: allocations on unrelated threads are not charged to it.
internal static class RouteCounters
{
    private static long hits, misses, preparations;
    private static Window? current;

    internal static void RecordParameterPreparation() => Interlocked.Increment(ref preparations);
    internal static long Misses => Interlocked.Read(ref misses);

    internal sealed class Window
    {
        internal long Pending, Routes, Misses, Prepared, Reused, RouteBytes, RegexBytes, Requests, Hits, Constructions;
        internal readonly ConcurrentQueue<string> Stacks = new();
        internal readonly ConcurrentQueue<string> Unclassified = new();
        internal long Dropped;
        internal void Trace(ConcurrentQueue<string> traces, string site)
        {
            if (traces.Count >= 32) Interlocked.Increment(ref Dropped);
            else traces.Enqueue(site + Environment.NewLine + Environment.StackTrace);
        }
    }

    internal static void BeginSteady()
    {
        if (Interlocked.CompareExchange(ref current, new Window(), null) != null)
            throw new InvalidOperationException("Overlapping W3 replay");
    }

    internal readonly struct Probe
    {
        private readonly Window? window;
        private readonly long before;
        internal Probe(bool enabled)
        {
            window = enabled ? Volatile.Read(ref current) : null;
            if (window == null) return;
            Interlocked.Increment(ref window.Pending);
            if (window != Volatile.Read(ref current)) { window = null; return; }
            before = GC.GetAllocatedBytesForCurrentThread();
        }

        internal void Route(bool found)
        {
            if (found) Interlocked.Increment(ref hits); else Interlocked.Increment(ref misses);
            if (window == null) return;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (found)
            {
                Interlocked.Increment(ref window.Routes);
                Interlocked.Add(ref window.RouteBytes, bytes);
                if (bytes != 0) window.Trace(window.Unclassified, "route.lookup/prepare");
            }
            else Interlocked.Increment(ref window.Misses);
            Interlocked.Decrement(ref window.Pending);
        }

        internal void Prepared(bool reused)
        {
            RecordParameterPreparation();
            if (window == null) return;
            Interlocked.Increment(ref window.Prepared);
            if (reused) Interlocked.Increment(ref window.Reused);
        }

        internal void Constant(bool hit)
        {
            if (window == null) return;
            Interlocked.Add(ref window.RegexBytes, GC.GetAllocatedBytesForCurrentThread() - before);
            Interlocked.Increment(ref window.Requests);
            if (hit) Interlocked.Increment(ref window.Hits);
            else
            {
                Interlocked.Increment(ref window.Constructions);
                window.Trace(window.Stacks, "pattern-cache.construct");
            }
            Interlocked.Decrement(ref window.Pending);
        }
    }

    internal static object EndSteady(long firstUses, long reentries, long historyLost, long dynamicRequests,
        long dynamicChanges, long projectionLost)
    {
        var w = Interlocked.Exchange(ref current, null);
        bool closed = w != null && Interlocked.Read(ref w.Pending) == 0;
        w ??= new Window();
        bool covered = closed && w.Dropped == 0 && historyLost == 0 && projectionLost == 0 &&
            w.Requests > 0 && w.Routes > 0 && w.Prepared == w.Routes && w.Reused == w.Routes && w.Misses == 0 &&
            firstUses > 0 && Interlocked.Read(ref hits) > w.Routes;
        // A zero total proves each subset empty. Positive deltas cannot be
        // type-attributed by GC.GetAllocatedBytesForCurrentThread; never guess.
        long? empty = covered && w.RouteBytes == 0 ? w.RouteBytes : null;
        var points = new System.Collections.Generic.List<string>();
        if (firstUses + reentries > 0) points.Add("pattern-cache.construct");
        if (w.Requests > 0) points.Add("pattern-cache.lookup");
        if (w.Routes > 0) points.Add("route.lookup.hit");
        if (w.Prepared > 0) points.Add("route.parameter-preparation");
        return new
        {
            status = !covered ? "MEASURE_INVALID" : w.Constructions != 0 || w.Hits != w.Requests ||
                w.RouteBytes != 0 ? "FAIL" : "PASS",
            counter_scope = "steady: value-key, lookup, dispatch arguments, constant cache",
            constant_requests = w.Requests, constant_hits = w.Hits, constant_regex_constructions = w.Constructions,
            constant_cache_bytes = w.RegexBytes, constant_first_uses = firstUses, constant_eviction_reentries = reentries,
            dynamic_requests = dynamicRequests, dynamic_changes = dynamicChanges, pattern_history_evictions = historyLost,
            route_hits = w.Routes, route_reused = w.Reused, route_preparations = w.Prepared, route_misses = Misses, steady_misses = w.Misses,
            route_bytes = w.RouteBytes, route_temp_dictionary_allocations = empty, route_temp_array_allocations = empty,
            route_concat_key_allocations = empty, route_temp_dictionary_bytes = empty, route_temp_array_bytes = empty,
            route_concat_key_bytes = empty, probePoints = points, unexpectedStacks = w.Stacks.ToArray(),
            unclassifiedRouteStacks = w.Unclassified.ToArray(), dropped = w.Dropped, complete = closed
        };
    }
}
