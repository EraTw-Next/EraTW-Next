#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal sealed partial class RiverMemo
{
    private double omega, routeOmega, nodeMix;
    private bool atomic;
    private Flow[] retained = [], ordinary = [];

    // rivermemo_route_omega.rs. The unfiltered first-hop denominator is shared by
    // all candidate shortcuts from one explicit focus. No reallocation of lost mass.
    private double[] Transport()
    {
        if (!complete || active.Length == 0) return query;
        int[] foci = seeds.Where(s => s.Explicit).Select(s => s.Key).Order().ToArray();
        var first = observed.Values.Where(e => !e.Return && e.Current > 0 && tags[e.To].Hop == 1 &&
            e.Conductance > 0 && Array.BinarySearch(foci, e.From) >= 0).ToArray();
        ordinary = first.Where(e => !e.Shortcut).ToArray();
        var routes = new List<(Flow Edge, double Omega)>();
        foreach (var source in first.GroupBy(e => e.From))
        {
            double mass = source.Sum(e => e.Current);
            foreach (var bridge in source.Where(e => e.Shortcut))
            {
                stop.ThrowIfCancellationRequested();
                double weight = RouteEvidence(bridge) * bridge.Current / mass;
                if (weight > 0) routes.Add((bridge, Clamp(weight)));
            }
        }
        // Test transportability in rank order. Rotate only once, after fixing
        // all other explicit foci. No candidate participates in this choice.
        foreach (var (edge, weight) in routes.OrderByDescending(r => r.Omega)
                     .ThenBy(r => r.Edge.From).ThenBy(r => r.Edge.To))
        {
            var pins = new List<double[]>();
            foreach (int id in foci)
            {
                if (id == edge.From) continue;
                var pin = Strip(tags[id].Vector, pins);
                if (Normalize(pin, 1e-9)) pins.Add(pin);
            }
            var x = Strip(tags[edge.From].Vector, pins);
            var y = Strip(tags[edge.To].Vector, pins);
            if (!Normalize(x, 1e-9) || !Normalize(y, 1e-9)) continue;
            double cosine = Math.Clamp(Dot(x, y), -1, 1);
            Add(y, x, -cosine);
            double sine = Math.Sqrt(Dot(y, y));
            if (!Normalize(y, 1e-9)) continue;
            double a = Dot(query, x), b = Dot(query, y);
            if (Square(a) + Square(b) < 1e-24) continue;
            var (s, c) = Math.SinCos(weight * Math.Atan2(sine, cosine));
            double[] transported = [..query];
            Add(transported, x, a * (c - 1) - b * s);
            Add(transported, y, b * (c - 1) + a * s);
            if (!Normalize(transported)) continue;
            routeOmega = weight;
            return transported;
        }
        return query;
    }

    private IEnumerable<Relation> OrdinaryRow(int index) => tags[index].Row.Take(32)
        .Where(e => !e.Shortcut && observed.GetValueOrDefault((e.From, e.To))?.Shortcut != true);

    private double RouteEvidence(Flow bridge)
    {
        int s = bridge.From, t = bridge.To;
        var two = new Dictionary<int, double>();
        foreach (var a in OrdinaryRow(s).Where(e => e.To != t))
            foreach (var b in OrdinaryRow(a.To).Where(e => e.To != s))
                two[b.To] = two.GetValueOrDefault(b.To) + a.Weight * b.Weight;
        double jump = bridge.Conductance / (bridge.Conductance + two.GetValueOrDefault(t));
        double Support(int i) => OrdinaryRow(i).Where(e => e.To != s && e.To != t)
            .Sum(e => e.Weight * two.GetValueOrDefault(e.To));
        double signal = Support(t);
        if (signal <= 0) return 0;
        double Separation(int i) => Math.Abs(Math.Log(1 + tags[i].Row.Length) - Math.Log(1 + tags[t].Row.Length))
            + Math.Abs(Math.Log(1 + tags[i].Inbound) - Math.Log(1 + tags[t].Inbound));
        int count = Math.Min(256, tags.Length);
        var controls = Enumerable.Range(0, count).Select(k => (int)((t + (long)k * tags.Length / count) % tags.Length))
            .Where(i => i != s && i != t).OrderBy(Separation).ThenBy(i => i).Take(8).ToArray();
        if (controls.Length == 0) return 0;
        double background = controls.Average(Support);
        return signal <= background ? 0 : jump * (signal - background) / (signal + background);
    }

    // compute_omega and compute_query_morphology use only the observed network.
    // The three softmax heads differ only in their node/edge mixture.
    private void ReadNetwork()
    {
        if (active.Length == 0) return;
        var edges = observed.Values.OrderByDescending(e => e.Current).ThenBy(e => e.From).ThenBy(e => e.To).ToArray();
        retained = edges.Where(e => e.Relative >= .015).Take(96).ToArray();
        double mass = edges.Sum(e => e.Current);
        double entropy = edges.Length switch {
            0 => 0, 1 => .5, _ => edges.Select(e => e.Current / mass).Sum(p => -p * Math.Log(p)) / Math.Log(edges.Length)
        };
        var reached = active.Where(t => t.Hop > 0).ToArray();
        double roots = Math.Max(1, active.Length - reached.Length);
        double reliability = complete ? 1 : .5;
        omega = Clamp(Math.Cbrt(Math.Max(.02, Clamp(edges.Length / (.5 * roots))) *
            Math.Max(.02, Clamp(reached.Length / (.3 * roots))) * Math.Max(.02, Clamp(entropy))) *
            reliability * Clamp(explained));

        double energy = active.Sum(t => t.Energy);
        double hops = active.Sum(t => t.Hop * t.Energy) / energy;
        double depth = 1 - Math.Exp(-hops / 1.75);
        double spread = 1 - Math.Exp(-Math.Sqrt(active.Sum(t => Square(t.Hop - hops) * t.Energy) / energy) / 1.5);
        double shallow = active.Where(t => t.Hop <= 1).Sum(t => t.Energy) / energy;
        double uniform = 1.0 / active.Length;
        double concentration = active.Length == 1 ? 1 :
            Clamp((active.Sum(t => Square(t.Energy / energy)) - uniform) / (1 - uniform));
        double level = 0, forward = 0;
        var incoming = new int[tags.Length];
        var outgoing = new int[tags.Length];
        foreach (var edge in edges)
        {
            incoming[edge.To]++;
            outgoing[edge.From]++;
            int delta = Math.Max(0, tags[edge.To].Hop) - Math.Max(0, tags[edge.From].Hop);
            if (delta > 0) forward += edge.Current / mass;
            if (delta == 0) level += edge.Current / mass;
        }
        double n = Math.Max(1, reached.Length);
        double linear = reached.Count(t => incoming[t.Id] <= 1 && outgoing[t.Id] <= 1) / n;
        double branch = Clamp(reached.Sum(t => Math.Max(0, outgoing[t.Id] - 1)) / n);
        double merge = Clamp(reached.Sum(t => Math.Max(0, incoming[t.Id] - 1)) / n);
        double chain = linear * Math.Sqrt(forward) * (.35 + .65 * depth) * (1 - .5 * branch);
        double occupancy = (active.Select(t => t.Hop).Distinct().Count() - 1.0) / Math.Max(1, active.Max(t => t.Hop));
        double persistence = Clamp(occupancy * Math.Sqrt(depth));
        double complexity = Clamp(.35 * level + .35 * branch + .30 * merge);
        double middle = 1 - Math.Abs(2 * depth - 1);
        double[] logits = [
            1.45 * shallow + .9 * concentration - 1.25 * depth - .65 * persistence - .45 * chain,
            1.25 * complexity + .7 * middle + .35 * spread - .25 * chain,
            1.4 * depth + 1.15 * chain + .8 * forward + .65 * persistence - .65 * branch - .3 * concentration
        ];
        double certainty = reliability * Math.Sqrt((1 - Math.Exp(-active.Length / 8.0)) * (1 - Math.Exp(-edges.Length / 8.0)));
        double peak = logits.Max();
        var exp = logits.Select(z => Math.Exp(z - peak)).ToArray();
        double total = exp.Sum();
        double Prob(int i) => (1 - certainty) / 3 + certainty * exp[i] / total;
        atomic = Prob(0) >= Math.Max(Prob(1), Prob(2));
        nodeMix = .75 * Prob(0) + .25 * Prob(1) + .15 * Prob(2);
    }
}
