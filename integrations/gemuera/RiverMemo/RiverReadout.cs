#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal sealed partial class RiverMemo
{
    private sealed record Calibration(int Source, int Target, double Weight);

    // riverfix/mod.rs and genus_for_parents. The single optional correction
    // changes only the gate of an existing event. No writes to the graph.
    private (double? Natural, double? Final) Genus(Curve c, Calibration? fix)
    {
        if (differentia is null || parents.Count == 0) return (null, null);
        if (fix is not null && !c.Keys.Contains(fix.Source)) fix = null;
        double natural = 1, live = 1;
        foreach (int parent in parents)
        {
            double Affinity(int id) => id == parent ? 1 : Dot(tags[parent].Vector, tags[id].Vector);
            double raw = Dot(tags[parent].Vector, c.Body);
            foreach (int key in c.Keys) raw = Math.Max(raw, Affinity(key));
            // A local author can strengthen measured membership, never create
            // a relationship from a zero natural gate.
            double revised = raw > .50 && fix is { Weight: > 0 }
                ? Math.Min(1, raw + fix.Weight * Math.Max(0, Affinity(fix.Target) - raw)) : raw;
            natural = Math.Min(natural, Clamp((raw - .50) / .22));
            live = Math.Min(live, Clamp((revised - .50) / .22));
        }
        // Exact focus uses only its observed active ordinary edge. Unlike
        // transport and the proxy, it does not require global completeness.
        if (parents.Count == 1 && focus >= 0 && tags[focus].Hop == 0 && tags[focus].Energy > 0 &&
            c.Keys.Any(id => tags[id].Hop == 1 && observed.TryGetValue((focus, id), out var edge) &&
                !edge.Shortcut && !edge.Return && edge.Relative >= .015 && edge.Conductance > 0))
            live = natural = 1;
        // Negative weight requires an exact full-query focus. Possession of the
        // target itself protects a candidate from a counter-witness.
        if (fix is { Weight: < 0 } && fix.Target == focus && !c.Keys.Contains(focus))
            live = Clamp(live + natural * fix.Weight);
        return (natural, live);
    }

    private readonly record struct Contact(int Node, int Tag, int Position, double Cosine, double Quality)
    {
        internal bool Exact => Node == Tag;
    }

    // rivermemo_topology_v3.rs evaluate_topology / intent_coverage. Share measured
    // contacts, not assignments: the two matchings have different eligibility and priority.
    private Contact[] Contacts(Curve c, double[] closure)
    {
        var result = new List<Contact>();
        foreach (var node in active)
        {
            stop.ThrowIfCancellationRequested();
            for (int i = 0; i < c.Keys.Length; i++)
            {
                int tag = c.Keys[i];
                double similarity = node.Id == tag ? 1 : Clamp(Dot(node.Vector, tags[tag].Vector));
                if (similarity <= .48) continue;
                double quality = Math.Sqrt(Clamp((similarity - .48) / .52) * closure[i]);
                if (similarity < .65) quality *= Square(similarity / .65);
                result.Add(new(node.Id, tag, i, similarity, quality));
            }
        }
        return result.ToArray();
    }

    private static Dictionary<int, Contact> Align(IEnumerable<Contact> contacts, Func<Contact, double> priority)
    {
        var matches = new Dictionary<int, Contact>();
        var claimed = new HashSet<int>();
        foreach (var pair in contacts.OrderByDescending(p => p.Exact).ThenByDescending(priority)
                     .ThenBy(p => p.Node).ThenBy(p => p.Tag))
            if (!matches.ContainsKey(pair.Node) && claimed.Add(pair.Tag)) matches.Add(pair.Node, pair);
        return matches;
    }

    private double Intent(Contact[] contacts)
    {
        var roots = active.Where(n => n.Hop == 0).ToArray();
        double energy = roots.Sum(n => n.Energy);
        if (energy <= 1e-12) return 1;
        var hits = Align(contacts.Where(p => tags[p.Node].Hop == 0 && p.Cosine >= .72), p => p.Cosine);
        double covered = hits.Keys.Sum(k => tags[k].Energy);
        return Math.Clamp(Math.Sqrt(covered / Math.Max(.55 * energy, roots.Max(n => n.Energy))), .35, 1);
    }

    private readonly record struct Scalar(double Coverage, double Potential)
    {
        internal double Strength => Math.Max(Math.Sqrt(Clamp(Coverage / .5) * Clamp(Potential / .02)),
            .1 * Math.Sqrt(Potential / (Potential + .02)));
    }

    private static Scalar Measure(Curve c, FieldScale field, Dictionary<int, Contact> substitutes)
    {
        double coverage = 0, potential = 0;
        foreach (int id in c.Keys)
        {
            double credit = 1;
            int key = id;
            if (field.U[id] <= 0 && substitutes.TryGetValue(id, out var best))
            {
                key = best.Node;
                credit = .75 * Clamp((best.Cosine - .82) / .18);
            }
            if (field.Domain.Contains(key)) coverage += credit;
            potential += credit * field.U[key];
        }
        int count = Math.Max(1, c.Keys.Length);
        return new(coverage / count, potential / count);
    }

    private double PathQuality(int[] keys, double closure)
    {
        double mass = 0, coverage = 0;
        int count = keys.Length - 1;
        double Current(int a, int b) => observed.TryGetValue((a, b), out var flow) && flow.Relative >= .015
            ? flow.Relative : 0;
        double Peak(int i) => Math.Max(near.U[i], far.U[i]);
        // Each event has unique tag IDs. A forward span cannot repeat an endpoint pair.
        for (int start = 0; start < count; start++)
        {
            double best = 0;
            for (int span = 1; span <= 2 && start + span <= count; span++)
            {
                int a = keys[start], b = keys[start + span];
                if (!(near.Domain.Contains(a) && near.Domain.Contains(b)) &&
                    !(far.Domain.Contains(a) && far.Domain.Contains(b))) continue;
                double forward = tags[a].Links.GetValueOrDefault(b)?.Weight ?? 0;
                double reverse = tags[b].Links.GetValueOrDefault(a)?.Weight ?? 0;
                if (forward + reverse <= 0) continue;
                double flow = Current(a, b), back = Current(b, a);
                double direction = flow + back > 0 ? flow / (flow + back) : forward / (forward + reverse);
                double local = Math.Sqrt(near.U[a] * near.U[b]);
                double transfer = Math.Sqrt(far.U[a] * far.U[b]);
                double continuity = Clamp(.25 * (1 + Dot(tags[a].Vector, tags[b].Vector))
                    + .5 * Math.Sqrt(Math.Max(local, transfer) * Peak(b)));
                double value = (.6 * local + .4 * transfer) * Math.Sqrt(Math.Max(.05, direction) * continuity)
                    * (.5 + .5 * Math.Sqrt(Math.Max(flow, back))) * (span == 2 ? .7 : 1);
                best = Math.Max(best, Clamp(value));
            }
            if (best > 0) coverage++;
            mass += best;
        }
        if (count == 0) mass = .5 * Peak(keys[0]);
        if (count > 0) { mass /= count; coverage /= count; }
        return Clamp(mass * (.5 + .25 * coverage + .25 * closure));
    }

    private double GraphRequest(Curve c, double[] closure, Contact[] contacts)
    {
        if (contacts.Length == 0) return 0;
        double Weight(int id) => Math.Max(1e-9, tags[id].Energy / active[0].Energy);
        var match = Align(contacts, p => p.Quality * Weight(p.Node));
        var rows = match.Values;
        double density = 1 / (1 + Math.Max(0, c.Keys.Length - rows.Sum(p => p.Quality) - 6) / 16);
        double credit = rows.Sum(p => Weight(p.Node) * p.Quality);
        if (credit <= 0) return 0;
        double nodes = Clamp(density * credit / active.Sum(t => Weight(t.Id)) / .35);
        double alignment = Clamp(rows.Sum(p => Weight(p.Node) * Square(p.Quality)) / credit);
        double meanClosure = rows.Average(p => closure[p.Position]);
        double maxHop = Math.Max(1, active.Max(t => t.Hop));
        double edgeCredit = 0, distance = 0, direction = 0, topology = 0;
        bool linked = false;
        foreach (var e in retained)
        {
            if (!match.TryGetValue(e.From, out var a) || !match.TryGetValue(e.To, out var b)) continue;
            linked = true;
            double steps = Math.Max(1, Math.Abs(tags[e.From].Hop - tags[e.To].Hop)) / maxHop;
            double span = (double)Math.Abs(a.Position - b.Position) / Math.Max(1, c.Keys.Length - 1);
            double proximity = Math.Exp(-Math.Abs(steps - span) / .35);
            double order = b.Position > a.Position ? 1 : .25;
            var provenance = tags[e.From].Links[e.To].Origins;
            double independent = provenance.TryGetValue(c.Record, out double own)
                ? Math.Max(.15, 1 - own / provenance.Values.Sum()) : 1;
            double endpoints = Math.Sqrt(a.Quality * b.Quality), weight = e.Relative * endpoints;
            edgeCredit += weight;
            distance += weight * proximity;
            direction += weight * order;
            topology += weight * endpoints * proximity * order * independent;
        }
        double edges = 0;
        if (edgeCredit > 0)
        {
            edges = Clamp(edgeCredit / retained.Sum(e => e.Relative) / .2);
            distance /= edgeCredit;
            direction /= edgeCredit;
            topology /= edgeCredit;
        }
        double nodeScore = Math.Sqrt(alignment * meanClosure);
        double edgeScore = Clamp(.18 * alignment + .22 * distance + .18 * direction + .42 * topology);
        double graph = Clamp(nodeMix * nodeScore + (1 - nodeMix) * edgeScore);
        double coverage = atomic ? nodes : linked ? .70 * edges + .30 * nodes : .35 * nodes;
        double precision = rows.Any(p => p.Exact || p.Quality >= .65) ? 1 : .65;
        return graph * Math.Sqrt(Clamp(coverage * meanClosure * alignment)) *
            (.25 + .75 * direction) * precision;
    }

    private double OrdinaryProxy(Curve c, double[] closure)
    {
        double best = 0;
        foreach (var e in ordinary)
        {
            int i = Array.IndexOf(c.Keys, e.To);
            if (i < 0) continue;
            var row = tags[e.From].Row;
            if (e.Conductance >= .5 * row[0].Weight)
                best = Math.Max(best, Clamp(e.Conductance / row.Sum(r => r.Weight)) * closure[i]);
        }
        return best;
    }

    private RiverHit Score(Curve c, double[] direction, Calibration? fix)
    {
        stop.ThrowIfCancellationRequested();
        var closure = c.Keys.Select(i => Clamp(Dot(tags[i].Vector, c.Body))).ToArray();
        var contacts = Contacts(c, closure);
        var substitutes = contacts.Where(p => p.Cosine > .82).OrderByDescending(p => p.Cosine)
            .ThenBy(p => p.Node).DistinctBy(p => p.Tag).ToDictionary(p => p.Tag);
        var local = Measure(c, near, substitutes);
        var transfer = Measure(c, far, substitutes);
        double support = Math.Max(local.Strength, transfer.Strength) * Intent(contacts);
        double measured = Clamp(Dot(direction, c.Body));
        double specific = differentia is null ? 0 : Clamp(Dot(differentia, c.Body));
        var (natural, final) = Genus(c, fix);
        double Base(double? gate)
        {
            double mix = gate.HasValue ? .5 * confidence : 0;
            double q = (1 - mix) * measured + mix * gate.GetValueOrDefault() * specific;
            double w = near.Vector is null ? 0 : .2, v = far.Vector is null ? 0 : .1;
            if (w + v == 0) return q;
            double field = Clamp((w * c.Near + v * c.Far) / (w + v));
            double gain = Math.Min(.03, (w + v) / (.7 + w + v) * Math.Max(0, field - q));
            return Clamp(q + gain * support);
        }

        // One settlement. Rotation affects the body measurement alone. Path
        // reliability still sees the original query. Anchors have no bonus.
        const double cap = .08;
        double quality = PathQuality(c.Keys, closure.Length > 0 ? closure.Average() : 0);
        double fieldSupport = Clamp(.35 * local.Coverage + .25 * transfer.Coverage +
            .25 * local.Potential + .15 * transfer.Potential);
        double path = cap * Clamp(.625 * quality + .375 * fieldSupport)
            * Math.Sqrt(Clamp(quality / .15) * Clamp(c.Similarity)) * omega;
        double remaining = Math.Max(0, cap - path);
        double self = Math.Min(remaining, cap * omega * Clamp(GraphRequest(c, closure, contacts)));
        double proxy = omega * OrdinaryProxy(c, closure);
        double graph = Math.Min(remaining, self + (cap - self) * proxy);
        double basis = Base(final), score = Clamp(basis + path + graph);
        double before = final == natural ? score : Clamp(Base(natural) + path + graph);
        return new(c.Record, score, basis, path, graph, before, final != natural) {
            Similarity = c.Similarity, Measured = measured, NaturalGate = natural, FinalGate = final,
            BeforeProxy = Clamp(basis + path + self)
        };
    }
}
