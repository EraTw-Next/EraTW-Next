#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal sealed partial class RiverMemo
{
    private readonly record struct Pulse(int Previous, int At, double Energy, int Momentum, int Level);
    private sealed class Flow(Relation edge)
    {
        internal readonly int From = edge.From, To = edge.To;
        internal readonly double Conductance = edge.Weight;
        internal double Current, Relative;
        internal bool Shortcut, Return;
    }

    private readonly Dictionary<(int, int), Flow> observed = [];
    private readonly Dictionary<int, double[]> resonance = [];
    private Node[] active = [];
    private bool complete = true;

    // memo_sensing.rs. At most two dynamic seats among twenty, never a new edge.
    private IEnumerable<(Relation Edge, bool Promoted)> Neighbours(Pulse pulse)
    {
        var row = tags[pulse.At].Row;
        if (pulse.Level + 1 >= residuals.Count)
        {
            foreach (var edge in row.Take(20)) yield return (edge, false);
            yield break;
        }
        double Priority(Relation edge)
        {
            if (pulse.Energy * edge.Weight * .7 * (pulse.Previous == edge.To ? .15 : 1) < .01 ||
                !resonance.TryGetValue(edge.To, out var scores)) return 0;
            double best = 0;
            for (int i = pulse.Level + 1; i < scores.Length; i++) best = Math.Max(best, scores[i]);
            return best >= .2 ? edge.Weight * Square(Square(best)) : 0;
        }
        var promoted = row.Select(e => (Edge: e, Priority: Priority(e))).Where(r => r.Priority > 0)
            .OrderByDescending(r => r.Priority).Take(2).Select(r => r.Edge).ToArray();
        foreach (var edge in promoted) yield return (edge, true);
        foreach (var edge in row.Where(e => !promoted.Contains(e)).Take(20 - promoted.Length))
            yield return (edge, false);
    }

    private void Sense()
    {
        const int hops = 4, stateLimit = 2000;
        double weight = (1 - .6) / (1 - Math.Pow(.6, hops + 1));
        var pulses = seeds.OrderBy(s => s.Key).Select(s => new Pulse(-1, s.Key, s.Weight, 2, s.Level)).ToArray();
        for (int h = 0; h <= hops && pulses.Length > 0; h++, weight *= .6)
        {
            stop.ThrowIfCancellationRequested();
            foreach (var p in pulses)
            {
                tags[p.At].Energy += p.Energy * weight;
                if (tags[p.At].Hop < 0) tags[p.At].Hop = h;
            }
            if (h == hops) break;
            // Only firing pulses may consume the request-local target budget.
            var firing = pulses.Where(p => p.Energy >= .1 && p.Momentum >= 0).ToArray();
            if (resonance.Count < 4096)
            {
                var targets = firing.Where(p => p.Level + 1 < residuals.Count)
                    .SelectMany(p => tags[p.At].Row).Select(e => e.To)
                    .Where(id => !resonance.ContainsKey(id)).Distinct().Order().Take(4096 - resonance.Count);
                foreach (int id in targets)
                    resonance[id] = residuals.Select(r => Dot(r, tags[id].Vector)).ToArray();
            }

            var next = new Dictionary<(int, int), Pulse>();
            foreach (var p in firing)
            {
                stop.ThrowIfCancellationRequested();
                foreach (var (edge, promoted) in Neighbours(p))
                {
                    bool shortcut = promoted || edge.Shortcut || edge.Weight * tags[edge.To].Gain >= 1;
                    bool returning = edge.To == p.Previous;
                    double current = p.Energy * edge.Weight * (shortcut ? .7 : .25) * (returning ? .15 : 1);
                    if (current < .01) continue;
                    var key = (edge.From, edge.To);
                    if (!observed.TryGetValue(key, out var flow)) observed.Add(key, flow = new(edge));
                    flow.Current += current;
                    flow.Shortcut |= shortcut;
                    flow.Return |= returning;

                    int momentum = p.Momentum - (shortcut ? 0 : 1);
                    if (momentum < 0) continue;
                    next[key] = next.TryGetValue(key, out var prior)
                        ? prior with { Energy = prior.Energy + current, Momentum = Math.Max(momentum, prior.Momentum),
                            Level = Math.Min(prior.Level, p.Level) }
                        : new(edge.From, edge.To, current, momentum, p.Level);
                }
            }
            if (next.Count > stateLimit) complete = false;
            pulses = next.Values.OrderByDescending(p => p.Energy).ThenBy(p => p.Previous).ThenBy(p => p.At)
                .Take(stateLimit).OrderBy(p => p.Previous).ThenBy(p => p.At).ToArray();
        }

        active = tags.Where(t => t.Energy > 0).OrderByDescending(t => t.Energy).ThenBy(t => t.Id).ToArray();
        double peak = observed.Values.Select(e => e.Current).DefaultIfEmpty().Max();
        foreach (var flow in observed.Values) flow.Relative = flow.Current / peak;
    }

    private FieldScale near = null!, far = null!;

    // memo_pipeline.rs FieldScale/relax_field. Keep the original substochastic rows.
    // All propagation finishes before updating either iterate. Each L1 test freezes
    // its own response, including the iteration count.
    private sealed class FieldScale(double alpha, double[] source)
    {
        internal readonly double[] U = [..source], Next = new double[source.Length];
        internal readonly HashSet<int> Domain = [], Support = [];
        internal double[]? Vector;
        internal double Mass, Target, Total, Peak;
        internal bool Converged;
        internal int Steps;

        internal void Relax()
        {
            if (Converged) return;
            double residual = 0;
            for (int i = 0; i < U.Length; i++)
            {
                double value = (1 - alpha) * source[i] + alpha * Next[i];
                residual += Math.Abs(U[i] - value);
                U[i] = value;
                Next[i] = 0;
            }
            Steps++;
            Converged = residual <= 1e-9;
        }

        internal void Retain(double fraction)
        {
            Total = U.Sum();
            Peak = U.Max();
            if (Total <= 0) return;
            foreach (int i in Enumerable.Range(0, U.Length).OrderByDescending(k => U[k]))
            {
                Domain.Add(i);
                Target += U[i];
                if (Target >= fraction * Total) break;
            }
        }
    }

    private void SolveFields()
    {
        double mass = active.Sum(t => t.Energy);
        double[] source = tags.Select(t => mass > 0 ? t.Energy / mass : 0).ToArray();
        near = new(.15, source);
        far = new(.55, source);
        if (mass <= 0) return;
        FieldScale[] fields = [near, far];
        for (int step = 0; step < 80 && (!near.Converged || !far.Converged); step++)
        {
            stop.ThrowIfCancellationRequested();
            foreach (var node in tags)
            {
                if (near.U[node.Id] == 0 && far.U[node.Id] == 0) continue;
                foreach (var edge in node.Row)
                    foreach (var field in fields)
                        if (!field.Converged) field.Next[edge.To] += field.U[node.Id] * edge.Weight;
            }
            foreach (var field in fields) field.Relax();
        }
        near.Retain(.8);
        far.Retain(.9);
        Project(fields);
        foreach (var field in fields)
        {
            double peak = field.U.Max();
            for (int i = 0; i < tags.Length; i++)
            {
                field.U[i] /= peak;
                if (field.U[i] < 1e-12 && tags[i].Hop < 0 && !near.Domain.Contains(i) && !far.Domain.Contains(i))
                    field.U[i] = 0;
            }
        }
    }

    // memo_projection.rs. Disjoint multi-source BFS on observed edges. Admission
    // to the outer projection then requires a real path of admitted predecessors.
    private IEnumerable<int[]> Basins()
    {
        var roots = active.Where(t => t.Hop == 0).OrderBy(t => t.Id).Select(t => t.Id).ToArray();
        var owner = roots.ToDictionary(i => i);
        var queue = new Queue<int>(roots);
        var children = observed.Values.Where(e => tags[e.To].Energy > 0).ToLookup(e => e.From, e => e.To);
        while (queue.TryDequeue(out int source))
            foreach (int next in children[source].Order())
                if (owner.TryAdd(next, owner[source])) queue.Enqueue(next);
        return active.GroupBy(t => owner.GetValueOrDefault(t.Id, t.Id))
            .OrderBy(g => g.Key).Select(g => g.Select(t => t.Id).Order().ToArray());
    }

    private sealed class Lane(FieldScale field, double importance)
    {
        internal readonly FieldScale Field = field;
        internal readonly PriorityQueue<int, (double Cost, int Id)> Queue = new();
        internal readonly Dictionary<int, double> Best = [];
        internal readonly HashSet<int> Settled = [];
        internal int Outer;
        internal double Gain;
        internal bool Live => Field.Mass < Field.Target && Queue.Count > 0;
        internal double Priority => Math.Sqrt(importance) * Math.Max(1e-12, Gain) / (1 + .5 * Outer);
        internal void Offer(int key, double cost)
        {
            Best[key] = cost;
            Queue.Enqueue(key, (cost, key));
        }
    }

    private void Project(FieldScale[] fields)
    {
        const int cap = 256, states = 8192, edges = 65536;
        var union = active.Select(t => t.Id).ToHashSet();
        if (union.Count > cap) { complete = false; return; }
        var lanes = new List<Lane>();
        foreach (var field in fields)
        {
            field.Support.UnionWith(union);
            field.Mass = union.Sum(i => field.U[i]);
        }
        foreach (var basin in Basins())
            foreach (var field in fields)
            {
                var lane = new Lane(field, basin.Sum(i => tags[i].Energy));
                foreach (int i in basin) lane.Offer(i, 0);
                lanes.Add(lane);
            }
        int cursor = 0, scanned = 0, processed = 0, discovered = 2 * union.Count;
        while (processed < states && scanned < edges)
        {
            stop.ThrowIfCancellationRequested();
            int index = -1;
            for (int i = 0; i < lanes.Count; i++)
            {
                int j = (cursor + i) % lanes.Count;
                if (lanes[j].Live && lanes[j].Outer < 2) { index = j; break; }
            }
            int batch = index >= 0 ? 1 : 4;
            if (index < 0) index = Enumerable.Range(0, lanes.Count).Where(i => lanes[i].Live)
                .OrderByDescending(i => lanes[i].Priority).FirstOrDefault(-1);
            if (index < 0) break;
            cursor = (index + 1) % lanes.Count;
            var lane = lanes[index];
            var f = lane.Field;
            int count = 0;
            double gain = 0;
            while (count < batch && processed < states && scanned < edges && lane.Live &&
                   lane.Queue.TryDequeue(out int k, out var priority))
            {
                if (!lane.Settled.Add(k)) continue;
                processed++;
                if (union.Count >= cap && !union.Contains(k)) continue;
                union.Add(k);
                if (priority.Cost > 0) { count++; lane.Outer++; }
                if (f.Support.Add(k))
                {
                    f.Mass += f.U[k];
                    gain += f.U[k] / f.Total;
                }
                foreach (var e in tags[k].Row)
                {
                    if (scanned++ >= edges) break;
                    if (lane.Settled.Contains(e.To) || f.U[e.To] < f.Peak * 1e-12) continue;
                    double cost = priority.Cost - Math.Log(e.Weight);
                    bool known = lane.Best.TryGetValue(e.To, out double previous);
                    if (known ? cost >= previous : discovered >= states) continue;
                    if (!known) discovered++;
                    lane.Offer(e.To, cost);
                }
            }
            if (count > 0) lane.Gain = .5 * (lane.Gain + gain / count);
        }
        double peak = tags.Max(t => t.Inbound);
        foreach (var field in fields)
        {
            var vector = new double[query.Length];
            foreach (int i in field.Support)
            {
                double discount = tags[i].Energy > 0 ? 1 : 1 / (1 + Math.Sqrt(tags[i].Inbound / peak));
                Add(vector, tags[i].Vector, field.U[i] * discount);
            }
            if (Normalize(vector)) field.Vector = vector;
        }
    }
}
