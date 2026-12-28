#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace EraTW.Next.GEmuera;

// The caller supplies one already authorised snapshot, with one embedding version.
// Record is an event identity, never a text hash. Several fragments can share the same event.
internal sealed record RiverTag(string Name, float[] Vector);
internal sealed record RiverChunk(int Record, float[] Vector, RiverTag[] Tags);
internal sealed record RiverFix(string Source, string Target, double Weight);
internal sealed record RiverHit(int Record, double Score, double Base, double Path, double Graph,
    double BeforeFix, bool Calibrated)
{
    internal double Similarity { get; init; }
    internal double Measured { get; init; }
    internal double BeforeProxy { get; init; }
    internal double? NaturalGate { get; init; }
    internal double? FinalGate { get; init; }
}

internal sealed record RiverResult(RiverHit[] Hits, int Chunks, int Tags, int Edges, int LocalSteps,
    int TransferSteps, double Omega, double RouteOmega, bool Rotated, bool Calibrated)
{
    internal const string Algorithm = "rivermemo.topological-transport-omega-v6.1";
    internal int PoolCount => Hits.Length;
    internal bool HasEpa { get; init; }
    internal int Seeds { get; init; }
    internal int Reached { get; init; }
    internal double Explained { get; init; }
    internal int Layers { get; init; }
    internal int Parents { get; init; }
    internal int TagCandidates { get; init; }
    internal bool Complete { get; init; }
}

// Mathematical reference for this directory: lioensky/VCPToolBox, CC BY-NC-SA 4.0,
// https://github.com/lioensky/VCPToolBox/tree/2e7512726545b685ad300f1122c30e7efb908e4d
// docs/RIVERMEMO_TOPOLOGY_V3.md, rag_params.json and rust-vexus-lite/src.
// Independent C# implementation for a small in-memory corpus. No persistent index, global
// statistics, foreign executables, model calls or search outside the supplied records.
internal sealed partial class RiverMemo
{
    private readonly CancellationToken stop;
    private readonly double[] query;
    private readonly Curve[] curves;
    private readonly Node[] tags;
    private readonly Dictionary<string, int> ids = new(StringComparer.Ordinal);

    private sealed class Curve(int id, int record, double[] body, int[] keys)
    {
        internal readonly int Id = id, Record = record;
        internal readonly double[] Body = body;
        internal readonly int[] Keys = keys;
        internal double Similarity, Distance, Near, Far, Union;
        internal int Sources;
    }

    private sealed class Node(int id, string name, double[] vector)
    {
        internal readonly int Id = id;
        internal readonly string Name = name;
        internal readonly double[] Vector = vector;
        internal readonly Dictionary<int, Relation> Links = [];
        internal Relation[] Row = [];
        internal double? Residual;
        internal double Gain => Residual is double r ? .75 + 1.25 * r : 1;
        internal double Inbound, Radius, Energy;
        internal int Hop = -1;
    }

    private sealed class Relation(int from, int to)
    {
        internal readonly int From = from, To = to;
        internal readonly Dictionary<int, double> Origins = [];
        internal double Weight, Reverse, Support;
        internal bool Shortcut;
    }

    internal static RiverResult Search(string text, float[] query, RiverChunk[] chunks, RiverFix? fix,
        CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (chunks.Length == 0 || Unit(query, query.Length) is not { } q)
            return new([], 0, 0, 0, 0, 0, 0, 0, false, false);
        return new RiverMemo(q, chunks, stop).Read(text, fix);
    }

    private RiverMemo(double[] q, RiverChunk[] input, CancellationToken cancellation)
    {
        stop = cancellation;
        query = q;
        var nodes = new List<Node>();
        var documents = new List<Curve>();
        foreach (var group in input.GroupBy(c => c.Record))
        {
            stop.ThrowIfCancellationRequested();
            var bodies = new List<double[]>();
            var keys = new List<int>();
            var seen = new HashSet<int>();
            foreach (var chunk in group)
            {
                stop.ThrowIfCancellationRequested();
                if (Unit(chunk.Vector, q.Length) is not { } body) continue;
                bodies.Add(body);
                foreach (var tag in chunk.Tags)
                {
                    if (string.IsNullOrWhiteSpace(tag.Name) || Unit(tag.Vector, q.Length) is not { } v) continue;
                    if (!ids.TryGetValue(tag.Name, out int id))
                    {
                        id = nodes.Count;
                        ids.Add(tag.Name, id);
                        nodes.Add(new(id, tag.Name, v));
                    }
                    else if (Dot(nodes[id].Vector, v) < 1 - 1e-6)
                        throw new ArgumentException("标签嵌入版本不一致。");
                    if (seen.Add(id)) keys.Add(id);
                }
            }
            int[] ordered = keys.ToArray();
            foreach (var body in bodies) documents.Add(new(documents.Count, group.Key, body, ordered));
        }
        curves = documents.ToArray();
        tags = nodes.ToArray();
    }

    private RiverResult Read(string text, RiverFix? fix)
    {
        if (curves.Length == 0) return new([], 0, 0, 0, 0, 0, 0, 0, false, false);
        BuildGraph();
        int eligible = tags.Count(t => t.Radius > 0);
        if (eligible >= 2) ObserveTags(text);
        Sense();
        SolveFields();
        var pool = Candidates();
        // One immutable chart for the whole pool. Calibration is deliberately bound last.
        ReadNetwork();
        var direction = pool.Length > 0 ? Transport() : query;
        var calibration = fix is { Weight: >= -1 and <= 2 and not 0 } &&
            ids.TryGetValue(fix.Source, out int source) && ids.TryGetValue(fix.Target, out int target) &&
            source != target ? new Calibration(source, target, fix.Weight) : null;
        var ranked = pool.Select(c => (c.Union, Hit: Score(c, direction, calibration)))
            .OrderByDescending(row => row.Hit.Score).ThenByDescending(row => row.Hit.BeforeProxy)
            .ThenByDescending(row => row.Union)
            .GroupBy(row => row.Hit.Record)
            .Select(group => group.First().Hit with {
                BeforeFix = group.Max(row => row.Hit.BeforeFix),
                Calibrated = group.Any(row => row.Hit.Calibrated)
            })
            .ToArray();
        stop.ThrowIfCancellationRequested();
        // Keep the very same admitted identities in both calibration views. A zero
        // final score is still inspectable in the pool, never proof for sending.
        return new(ranked, curves.Length, tags.Length, observed.Count,
            near.Steps, far.Steps, omega, routeOmega, routeOmega > 0, ranked.Any(h => h.Calibrated)) {
            Layers = layers, Parents = parents.Count, TagCandidates = eligible,
            Complete = complete && active.Length > 0, HasEpa = epa is not null,
            Seeds = seeds.Count, Reached = active.Length, Explained = Clamp(explained)
        };
    }

    // Exact, including beyond the upstream 128-fragment scan switch. The request-local
    // union limits are retrieval quotas only. Missing sources (e.g. external BM25) do not vote.
    private Curve[] Candidates()
    {
        var axis = Mean(curves.Select(c => c.Body));
        Normalize(axis);
        var knots = Quantiles(curves.Select(c => Math.Abs(Dot(axis, c.Body))));
        double Radius(double[] v) => .35 + .30 * Math.Pow(1 - Percentile(knots, Math.Abs(Dot(axis, v))), 1.1);
        double radius = Radius(query);
        var pole = Polar(query, axis);
        foreach (var c in curves)
        {
            stop.ThrowIfCancellationRequested();
            c.Distance = Distance(radius, Radius(c.Body), Dot(pole, Polar(c.Body, axis)));
            c.Similarity = Dot(c.Body, query);
            c.Near = near.Vector is { } local ? Clamp(Dot(c.Body, local)) : 0;
            c.Far = far.Vector is { } transfer ? Clamp(Dot(c.Body, transfer)) : 0;
        }
        var offered = curves.OrderBy(c => c.Distance).Take(300).ToArray();
        if (layers == 0)
            return offered.Where(c => c.Similarity > 0).ToArray();

        var sums = new double[curves.Length];
        var ranks = new double[curves.Length];
        void Contribute(Func<Curve, double> measure, int count)
        {
            var rows = offered.Select(c => (Curve: c, Raw: measure(c))).Where(r => r.Raw > 0)
                .OrderByDescending(r => r.Raw).ThenBy(r => r.Curve.Id).Take(count).ToArray();
            if (rows.Length == 0) return;
            double low = rows[^1].Raw, range = rows[0].Raw - low;
            for (int i = 0; i < rows.Length; i++)
            {
                var (curve, raw) = rows[i];
                double vote = range > 1e-12 ? Clamp((raw - low) / range) : 1.0 / (i + 1);
                curve.Sources++;
                curve.Union = Math.Max(curve.Union, vote);
                sums[curve.Id] += vote;
                ranks[curve.Id] += 1.0 / (61 + i);
            }
        }
        Contribute(c => c.Similarity, 100);
        if (Enhanced() is { } enhanced) Contribute(c => Dot(enhanced, c.Body), 100);
        Contribute(c => c.Near, 100);
        Contribute(c => c.Far, 100);
        Contribute(c => c.Keys.Count(k => near.Domain.Contains(k)), 50);
        foreach (var c in offered.Where(c => c.Sources > 0))
            c.Union = Clamp(.5 * c.Union + .25 * sums[c.Id] / c.Sources + .25 * Clamp(20 * ranks[c.Id])
                + Math.Min(.2, .05 * (c.Sources - 1)));
        return offered.Where(c => c.Sources > 0).OrderByDescending(c => c.Sources)
            .ThenByDescending(c => c.Union).ThenBy(c => c.Id).Take(300).ToArray();
    }
}
