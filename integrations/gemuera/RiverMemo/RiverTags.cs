#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal sealed partial class RiverMemo
{
    // memo_geometry.rs and memo_artifact_builder.rs. One co-occurrence per ordered
    // pair and event, even when an embedding limit split the body into many pieces.
    private static double Semantic(double dot) => .5 + .8 * Math.Exp(-8 * Square(dot - .65));

    private Column[] Neighbours(Node node, int limit) => node.Links.Values
        .OrderByDescending(edge => edge.Support).ThenBy(edge => edge.To).Take(limit)
        .Select(edge => {
            var other = tags[edge.To];
            double dot = Dot(node.Vector, other.Vector);
            return new Column(other.Id, other.Vector, Math.Log(1 + edge.Support) * (dot <= 0 ? .35 : Semantic(dot)));
        }).ToArray();

    private void BuildGraph()
    {
        foreach (var c in curves.DistinctBy(c => c.Record))
        {
            stop.ThrowIfCancellationRequested();
            // Oversized tag lists cannot author a dense clique. Their bodies are still eligible.
            int n = c.Keys.Length;
            if (n is < 2 or > 100) continue;
            void Link(int from, int to, double support, double position, double origin, bool reverse = false)
            {
                var row = tags[from].Links;
                if (!row.TryGetValue(to, out var edge)) row.Add(to, edge = new(from, to));
                edge.Origins[c.Record] = origin;
                if (reverse) edge.Reverse += position;
                else edge.Weight += position;
                edge.Support += support;
            }
            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                double gap = j - i - 1;
                double support = Math.Exp(-.15 * gap), origin = Math.Exp(-.08 * gap);
                double weight = origin * (.9 - .4 * i / (n - 1)) * (.9 - .4 * j / (n - 1));
                Link(c.Keys[i], c.Keys[j], support, weight, origin);
                Link(c.Keys[j], c.Keys[i], support, weight, .35 * origin, true);
            }
        }
        foreach (var tag in tags)
        {
            stop.ThrowIfCancellationRequested();
            if (tag.Links.Count < 3) continue;
            var selected = Axes(Neighbours(tag, 96), tag.Vector, 24);
            var columns = selected.Select(c => tags[c.Key].Vector).ToArray();
            if (Cone(tag.Vector, columns) is { } fit)
                tag.Residual = Clamp(Math.Sqrt(Dot(fit.Residual, fit.Residual)));
            else complete = false;
        }

        var incoming = new double[tags.Length];
        foreach (var node in tags)
        {
            stop.ThrowIfCancellationRequested();
            foreach (var edge in node.Links.Values)
            {
                var target = tags[edge.To];
                double cosine = Dot(node.Vector, target.Vector);
                double semantic = cosine < .15 ? .4 + cosine : Semantic(cosine);
                double reverse = .35 * Math.Min(1.35, target.Gain);
                // Position may be reversed in some events but not others.
                double raw = edge.Weight + reverse * edge.Reverse;
                double evidence = Math.Log(1 + Math.Max(0, raw * semantic));
                edge.Shortcut = evidence * target.Gain >= 1;
                edge.Weight = edge.Shortcut ? 1.35 * evidence : evidence;
                incoming[edge.To] += edge.Weight;
            }
        }
        var positive = incoming.Where(x => x > 0).Order().ToArray();
        if (positive.Length == 0) return;
        double median = positive[positive.Length / 2];
        double scale = median + Math.Max(1e-9, .1 * median);
        foreach (var node in tags)
        {
            stop.ThrowIfCancellationRequested();
            var row = node.Links.Values.Where(e => e.Weight > 0).ToArray();
            double total = 0, shortcuts = 0;
            foreach (var edge in row)
            {
                edge.Weight *= Math.Clamp(Math.Pow(Math.Max(1e-9, incoming[edge.To] / scale), -.3), .55, 1.8);
                total += edge.Weight;
                if (edge.Shortcut) shortcuts += edge.Weight;
            }
            foreach (var edge in row)
            {
                double reserve = shortcuts > 0 ? .05 : 0;
                edge.Weight *= (.95 - reserve) / total + (edge.Shortcut ? reserve / shortcuts : 0);
                tags[edge.To].Inbound += edge.Weight;
            }
            node.Row = row.OrderByDescending(e => e.Weight).ThenBy(e => e.To).ToArray();
        }

        // warped_tag_field.rs: only measured residuals AND positive inbound mass qualify.
        var ranked = tags.Where(t => t.Inbound > 0).OrderBy(t => t.Inbound).ToArray();
        for (int i = 0; i < ranked.Length;)
        {
            int j = i + 1;
            while (j < ranked.Length && ranked[j].Inbound == ranked[i].Inbound) j++;
            double q = ranked.Length > 1 ? .5 * (i + j - 1) / (ranked.Length - 1) : .5;
            for (; i < j; i++)
                if (ranked[i].Residual is double r)
                    ranked[i].Radius = .35 + .3 * Math.Pow(Clamp(.65 * (1 - q) + .35 * r), 1.15);
        }
    }

    // Only the first eight global star axes enter EPA. Both the coverage baseline
    // and the isotropic background refer to this same centred prefix.
    private sealed record Observation(double Logic, double Entropy, double Resonance);
    private Observation? epa;
    private double coherence;

    private Observation? Epa(double[] mean)
    {
        Column Star(Node node, double support)
        {
            var neighbours = Neighbours(node, 48);
            double mass = neighbours.Sum(c => c.Prior);
            var v = new double[query.Length];
            Add(v, node.Vector, .2);
            foreach (var c in neighbours) Add(v, c.Vector, .8 * c.Prior / mass);
            Add(v, mean, -1);
            if (!Normalize(v)) { v = [..node.Vector]; Add(v, mean, -1); Normalize(v); }
            return new(node.Id, v, Math.Pow(support, .65));
        }
        var candidates = tags.Where(t => t.Residual.HasValue)
            .Select(t => (Node: t, Support: t.Links.Values.Sum(e => e.Support)))
            .Where(p => p.Support >= 3).OrderByDescending(p => p.Support).Take(512)
            .Select(p => Star(p.Node, p.Support)).ToArray();
        var axes = Axes(candidates, null, 8);
        if (axes.Count == 0) return null;
        double total = 0, captured = 0;
        foreach (var t in tags)
        {
            stop.ThrowIfCancellationRequested();
            double[] x = [..t.Vector];
            Add(x, mean, -1);
            total += Dot(x, x);
            foreach (var axis in axes) captured += Square(Dot(x, axis.Vector));
        }
        double[] centred = [..query];
        Add(centred, mean, -1);
        double energy = Dot(centred, centred);
        if (energy <= 1e-12 || total <= 1e-12) return new(0, 1, 0);
        double[] projections = axes.Select(a => Square(Dot(centred, a.Vector))).ToArray();
        double sum = projections.Sum();
        if (sum <= 1e-12) return new(0, 1, 0);
        double baseline = Math.Max(1e-4, Clamp(captured / total));
        double background = ((double)axes.Count / query.Length + axes.Sum(a => Square(Dot(mean, a.Vector))))
            / (1 + Dot(mean, mean));
        double gate = baseline > background + 1e-8 ? Clamp((Clamp(sum / energy) - background) / (baseline - background)) : 0;
        var probabilities = projections.Select(e => e / sum).OrderDescending().ToArray();
        double entropy = Clamp(probabilities.Where(p => p > 1e-9).Sum(p => -p * Math.Log(p)) / Math.Log(8));
        double bridges = probabilities.Skip(1).Where(p => p > .05)
            .Select(p => Math.Sqrt(p * probabilities[0])).Where(r => r > .15).Sum();
        return new(gate * (1 - entropy), entropy, bridges);
    }

    private sealed record Seed(int Key, int Level, double Weight, bool Explicit);
    private sealed record Component(Node Node, double Amount, double Similarity, HashSet<string> Tokens);
    private readonly List<Seed> seeds = [];
    private readonly List<double[]> residuals = [];
    private readonly List<int> parents = [];
    private int layers, focus = -1;
    private double explained, confidence;
    private double[]? differentia;

    private void ObserveTags(string text)
    {
        var mean = Mean(tags.Select(t => t.Vector));
        epa = Epa(mean);
        Normalize(mean);
        var terms = Tokens(text);
        var used = new HashSet<int>();
        var superseded = new SortedSet<int>();
        double[] residual = query;
        for (int level = 0; level < 3; level++)
        {
            stop.ThrowIfCancellationRequested();
            double energy = Dot(residual, residual);
            if (energy < .1) break;
            double[] unit = [..residual];
            Normalize(unit);
            double p = .85 * (epa?.Logic ?? 0);
            double position = epa is null ? .25 * (1 + level) :
                p + .75 * (1 - p) * (1 - Math.Pow(Clamp(energy), .35));
            var pole = Polar(unit, mean);
            double Dist(Node t)
            {
                stop.ThrowIfCancellationRequested();
                return Distance(.35 + .3 * Clamp(position), t.Radius, Dot(pole, Polar(t.Vector, mean)));
            }
            var pool = tags.Where(t => t.Radius > 0 && !used.Contains(t.Id)).OrderBy(Dist).Take(10).ToArray();
            if (pool.Length == 0) break;
            var fit = Cone(residual, pool.Select(t => t.Vector).ToArray());
            if (fit is null) { complete = false; break; }
            double delta = energy - Dot(fit.Residual, fit.Residual);
            if (delta < .03) break;
            residuals.Add(unit);
            var parts = pool.Select((t, i) => new Component(t, fit.Coefficients[i] / Math.Sqrt(energy),
                Dot(unit, t.Vector), Tokens(t.Name))).ToArray();
            if (level == 0)
            {
                coherence = Handshake(pool);
                string name = text.Trim().ToLowerInvariant();
                focus = parts.Where(c => c.Amount > 0 && c.Similarity > 0 && name.Length != 0 &&
                    c.Node.Name.Trim().ToLowerInvariant() == name)
                    .OrderByDescending(c => c.Amount).ThenBy(c => c.Node.Id)
                    .Select(c => c.Node.Id).FirstOrDefault(-1);
            }
            Gate(parts, level, terms, superseded);
            foreach (var t in pool) used.Add(t.Id);
            residual = fit.Residual;
            explained += delta;
            layers++;
        }
        if (layers > 0 && Dot(residual, residual) >= .02 && Normalize(residual)) residuals.Add(residual);
        double explicitMax = seeds.Where(s => s.Explicit).Select(s => s.Weight).DefaultIfEmpty().Max();
        double implicitMax = seeds.Where(s => !s.Explicit).Select(s => s.Weight).DefaultIfEmpty().Max();
        if (explicitMax > 0 && implicitMax > .35 * explicitMax)
            for (int i = 0; i < seeds.Count; i++)
                if (!seeds[i].Explicit) seeds[i] = seeds[i] with { Weight = seeds[i].Weight * .35 * explicitMax / implicitMax };

        var basis = new List<double[]>();
        foreach (int id in superseded)
        {
            var axis = Strip(tags[id].Vector, basis);
            if (!Normalize(axis, 1e-5)) continue;
            basis.Add(axis);
            parents.Add(id);
        }
        if (basis.Count == 0) return;
        var remainder = Strip(query, basis);
        double length = Math.Sqrt(Dot(remainder, remainder));
        if (length < 1e-4) return;
        Normalize(remainder);
        differentia = remainder;
        confidence = Clamp(length / .1);
    }

    private double Handshake(Node[] pool)
    {
        var directions = pool.Select(node => {
            double[] v = [..query];
            Add(v, node.Vector, -1);
            Normalize(v, 1e-9);
            return v;
        }).ToArray();
        var mean = Mean(directions);
        double strength = 0;
        int count = 0;
        for (int i = 0; i < Math.Min(5, directions.Length); i++)
            for (int j = 0; j < i; j++)
            {
                strength += Math.Abs(Dot(directions[i], directions[j]));
                count++;
            }
        strength = Clamp(strength / Math.Max(1, count));
        double noise = (1 - Clamp(Math.Sqrt(Dot(mean, mean)))) * (1 - strength);
        return strength * (1 - noise);
    }

    // fuse_observation_with_pool: use enhanced evidence for admission only.
    // Never use it to replace the query direction in the readout.
    private double[]? Enhanced()
    {
        if (active.Length == 0) return null;
        var weights = seeds.ToDictionary(s => s.Key, s => s.Weight);
        var pool = active.Where(t => t.Hop == 0).Concat(active.Where(t => t.Hop > 0).Take(50))
            .Select(t => (t.Vector, t.Id, Weight: Math.Max(t.Energy, weights.GetValueOrDefault(t.Id))))
            .OrderByDescending(p => p.Weight).ThenBy(p => p.Id).Take(128);
        var selected = new List<(double[] Vector, double Weight)>();
        foreach (var item in pool)
        {
            stop.ThrowIfCancellationRequested();
            int match = selected.FindIndex(s => Dot(s.Vector, item.Vector) > .88);
            if (match < 0) selected.Add((item.Vector, item.Weight));
            else selected[match] = (selected[match].Vector, selected[match].Weight + .2 * item.Weight);
        }
        var context = new double[query.Length];
        foreach (var item in selected) Add(context, item.Vector, item.Weight);
        if (!Normalize(context)) return null;
        double factor = epa is null ? 0 : epa.Logic * (1 + Math.Log(1 + epa.Resonance)) *
            (.5 + Clamp(explained * coherence)) / (1 + .5 * epa.Entropy);
        double alpha = Clamp(.6 * Math.Clamp(factor, .3, 2));
        for (int i = 0; i < context.Length; i++)
            context[i] = (1 - alpha) * query[i] + alpha * context[i];
        return Normalize(context) ? context : null;
    }

    // memo_pipeline.rs: lexical coverage only gates a tag measured in an accepted
    // cone layer. It never adds a record, an edge, or a score for a matching word.
    private static HashSet<string> Tokens(string value)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        static bool Han(char ch) => ch is >= '\u4e00' and <= '\u9fff';
        for (int i = 0; i < value.Length;)
        {
            int begin = i;
            if (Han(value[i]))
            {
                while (i < value.Length && Han(value[i])) i++;
                if (i == begin + 1) result.Add(value[begin..i]);
                for (int j = begin; j + 1 < i; j++) result.Add(value.Substring(j, 2));
            }
            else if (char.IsAsciiLetterOrDigit(value[i]))
            {
                while (i < value.Length && char.IsAsciiLetterOrDigit(value[i])) i++;
                result.Add(value[begin..i].ToLowerInvariant());
            }
            else i++;
        }
        return result;
    }

    private void Gate(Component[] parts, int level, HashSet<string> terms, SortedSet<int> superseded)
    {
        double max = parts.Max(c => c.Amount), threshold = Math.Max(.05, .1 * max);
        var strong = parts.Where(c => c.Amount >= threshold && c.Similarity > 0).ToArray();
        var first = parts[0];
        int slots = 2;
        foreach (var c in parts)
        {
            if (c.Amount < threshold && c.Tokens.Count > 0 && strong.Any(other =>
                c.Tokens.IsProperSubsetOf(other.Tokens) && Dot(c.Node.Vector, other.Node.Vector) < .90))
            {
                if (Dot(query, c.Node.Vector) >= .65) superseded.Add(c.Node.Id);
                continue;
            }
            bool literal = c.Tokens.Count > 0 && 2 * c.Tokens.Count(terms.Contains) >= c.Tokens.Count;
            double sponsor = strong.Where(other => other != c)
                .Select(other => (other.Amount, Dot: Dot(c.Node.Vector, other.Node.Vector)))
                .Where(pair => pair.Dot >= .8).Select(pair => pair.Amount * pair.Dot).DefaultIfEmpty().Max();
            bool alias = sponsor > 0 && c.Similarity >= .2;
            if (!literal && !alias && (c.Amount < threshold || c.Similarity <= 0)) continue;
            double a = c.Amount;
            if (literal) a = Math.Max(a, .6 * Math.Max(sponsor, max));
            else if (Square(first.Amount) > .85 && first.Similarity > 0 && a < 1e-6 &&
                c.Similarity >= .75 && Dot(c.Node.Vector, first.Node.Vector) >= .9)
            {
                if (slots-- <= 0) continue;
                a = Math.Max(a, .15 * first.Amount * Clamp(c.Similarity / first.Similarity) *
                    Clamp(Dot(c.Node.Vector, first.Node.Vector)));
            }
            else if (alias) a = Math.Max(a, .6 * sponsor * Clamp(c.Similarity));
            double decay = Math.Pow(.7, level);
            double scale = literal ? 1.6 : decay + (1 - decay) * Clamp(a / max);
            if (a > 0) seeds.Add(new(c.Node.Id, level, Clamp(a * scale), literal));
        }
    }
}
