#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal sealed partial class RiverMemo
{
    private static double Clamp(double x) => Math.Clamp(x, 0, 1);
    private static double Square(double x) => x * x;

    private static double Dot(double[] a, double[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    private static void Add(double[] sum, double[] v, double scale)
    {
        for (int i = 0; i < sum.Length; i++) sum[i] += scale * v[i];
    }

    private static bool Normalize(double[] v, double minimum = 1e-12)
    {
        double norm = Math.Sqrt(Dot(v, v));
        if (!double.IsFinite(norm) || norm <= minimum) return false;
        for (int i = 0; i < v.Length; i++) v[i] /= norm;
        return true;
    }

    private static double[]? Unit(float[] raw, int dimension)
    {
        if (raw.Length != dimension || dimension == 0) return null;
        var v = Array.ConvertAll(raw, x => (double)x);
        return Normalize(v) ? v : null;
    }

    private double[] Mean(IEnumerable<double[]> values)
    {
        var mean = new double[query.Length];
        int count = 0;
        foreach (var v in values) { Add(mean, v, 1); count++; }
        if (count > 0) for (int i = 0; i < mean.Length; i++) mean[i] /= count;
        return mean;
    }

    private static double[] Strip(double[] original, List<double[]> axes)
    {
        double[] v = [..original];
        for (int pass = 0; pass < 2; pass++)
            foreach (var axis in axes) Add(v, axis, -Dot(v, axis));
        return v;
    }

    // chunk_metric.rs. Ties in the empirical distribution share a single midpoint.
    private static double[] Quantiles(IEnumerable<double> values)
    {
        var ordered = values.Order().ToArray();
        var knots = new double[64];
        for (int i = 0; i < knots.Length; i++)
        {
            double at = (double)i * (ordered.Length - 1) / (knots.Length - 1);
            int left = (int)at, right = (int)Math.Ceiling(at);
            knots[i] = ordered[left] + (ordered[right] - ordered[left]) * (at - left);
        }
        return knots;
    }

    private static double Percentile(double[] knots, double x)
    {
        int left = 0;
        while (left < knots.Length && knots[left] < x) left++;
        int end = left;
        while (end < knots.Length && knots[end] == x) end++;
        if (left != end) return .5 * (left + end - 1) / (knots.Length - 1);
        if (left == 0) return 0;
        if (left == knots.Length) return 1;
        double t = (x - knots[left - 1]) / (knots[left] - knots[left - 1]);
        return (left - 1 + t) / (knots.Length - 1);
    }

    // Locked-2: angular direction loses 70% of the component along the current mean axis.
    // The original unit columns remain unchanged for NNLS, cosine and rotation.
    private static double[] Polar(double[] unit, double[] axis)
    {
        double[] v = [..unit];
        Add(v, axis, -.7 * Dot(v, axis));
        Normalize(v);
        return v;
    }

    // Clairaut geodesic for ds² = dr² + φ² dθ², φ = 2(1.5 + r + .15 r³).
    // See vcp-tdb-index/.../hyperbolic/warped_geometry.rs. Integrate in u where
    // r-a = u²-u0² and u0² = (φ(a)-L)/φ'(a) to remove the tangent singularity.
    // Fixed Gauss-Legendre nodes, no proxy distances or precomputed corpus.
    private static double Phi(double r) => 3 + r * (2 + .3 * r * r);

    private static (double Angle, double Length) Leg(double a, double b, double momentum)
    {
        if (b <= a) return default;
        ReadOnlySpan<double> points = [.125233408511469, .367831498998180, .587317954286617,
            .769902674194305, .904117256370475, .981560634246719];
        ReadOnlySpan<double> weights = [.249147045813403, .233492536538355, .203167426723066,
            .160078328543346, .106939325995318, .047175336386512];
        double slope = 2 + .9 * a * a;
        double start2 = Math.Max(0, (Phi(a) - momentum) / slope);
        double start = Math.Sqrt(start2), end = Math.Sqrt(start2 + (b - a));
        double mid = .5 * (start + end), half = .5 * (end - start);
        double angle = 0, length = 0;
        for (int i = 0; i < points.Length; i++)
        for (int side = -1; side <= 1; side += 2)
        {
            double u = mid + side * half * points[i];
            double dr = u * u - start2, r = a + dr, p = Phi(r);
            double gap = slope * u * u + .3 * dr * dr * (r + 2 * a);
            double w = weights[i] * 2 * u / Math.Sqrt(gap * (p + momentum));
            angle += w * momentum / p;
            length += w * p;
        }
        return (angle * half, length * half);
    }

    private static double Distance(double ra, double rb, double cosine)
    {
        double a = Math.Min(ra, rb), b = Math.Max(ra, rb);
        double theta = Math.Acos(Math.Clamp(cosine, -1, 1));
        if (theta == 0) return b - a;
        (double Angle, double Length) Turn(double r)
        {
            double momentum = Phi(r);
            var first = Leg(r, a, momentum);
            var second = Leg(r, b, momentum);
            return (first.Angle + second.Angle, first.Length + second.Length);
        }
        // A long arc touches the throat, a short arc is radially monotone.
        var boundary = Turn(0);
        if (theta >= boundary.Angle) return boundary.Length + Phi(0) * (theta - boundary.Angle);
        bool direct = theta <= Leg(a, b, Phi(a)).Angle;
        double low = 0, high = direct ? Phi(a) : a;
        for (int i = 0; i < 48; i++)
        {
            double mid = (low + high) / 2;
            double angle = direct ? Leg(a, b, mid).Angle : Turn(mid).Angle;
            if ((angle < theta) == direct) low = mid;
            else high = mid;
        }
        double root = (low + high) / 2;
        return direct ? Leg(a, b, root).Length : Turn(root).Length;
    }

    // memo_geometry.rs. Common weighted Gram-Schmidt for the local cone dictionary
    // and the global semantic span. Only the former uses an explanation target.
    private sealed record Column(int Key, double[] Vector, double Prior);
    private List<Column> Axes(Column[] columns, double[]? target, int limit)
    {
        var selected = new List<Column>();
        var axes = new List<double[]>();
        var residuals = columns.Select(c => (double[])c.Vector.Clone()).ToArray();
        while (selected.Count < limit)
        {
            stop.ThrowIfCancellationRequested();
            int best = -1;
            double highest = 0;
            for (int i = 0; i < columns.Length; i++)
            {
                var v = residuals[i];
                double norm2 = Dot(v, v);
                if (norm2 <= 1e-12) continue;
                double gain = target is null ? norm2 : Math.Abs(Dot(target, v));
                if (target is not null && gain < .015 * Math.Sqrt(norm2)) continue;
                double score = columns[i].Prior * gain;
                if (score > highest || (score == highest && best >= 0 && columns[i].Key < columns[best].Key))
                    (best, highest) = (i, score);
            }
            if (best == -1) break;
            var chosen = columns[best];
            var axis = Strip(chosen.Vector, axes);
            if (target is null && Dot(axis, axis) < .02 * .02) break;
            if (!Normalize(axis, 1e-6)) { Array.Clear(residuals[best]); continue; }
            axes.Add(axis);
            selected.Add(chosen with { Vector = axis });
            foreach (var v in residuals) Add(v, axis, -Dot(axis, v));
        }
        return selected;
    }

    // Non-negative least squares in original unit tag columns. Lawson-Hanson with a
    // twice-orthogonalised QR active solve in double precision (upstream memo_nnls.rs
    // uses SVD). Dependent rays cannot supply an independent improvement. Check KKT
    // and energy in the original coordinates before accepting any layer.
    private sealed record Fit(double[] Coefficients, double[] Residual);

    private Fit? Cone(double[] input, double[][] columns)
    {
        int n = columns.Length;
        var x = new double[n];
        double[] residual = [..input];
        var active = new List<int>();
        var dependent = new HashSet<int>();
        for (int iteration = 0; iteration <= 4 * n + 8; iteration++)
        {
            stop.ThrowIfCancellationRequested();
            int enter = -1;
            double gradient = 1e-10;
            for (int j = 0; j < n; j++)
            {
                if (x[j] > 0 || dependent.Contains(j)) continue;
                double slope = Dot(columns[j], residual);
                if (slope > gradient) (enter, gradient) = (j, slope);
            }
            if (enter < 0)
            {
                for (int j = 0; j < n; j++)
                {
                    double g = Dot(columns[j], residual);
                    if (!double.IsFinite(g) || !double.IsFinite(x[j]) || x[j] < 0 ||
                        g > 1e-7 || Math.Abs(x[j] * g) > 1e-7) return null;
                }
                if (Math.Abs(Dot(residual, input) - Dot(residual, residual)) > 1e-7) return null;
                return new(x, residual);
            }
            active.Add(enter);
            while (active.Count > 0)
            {
                if (LeastSquares(input, columns, active) is not { } trial)
                {
                    if (!active.Remove(enter)) return null;
                    dependent.Add(enter);
                    break;
                }
                double fraction = 1;
                foreach (int j in active)
                    if (trial[j] <= 0 && x[j] > trial[j])
                        fraction = Math.Min(fraction, x[j] / (x[j] - trial[j]));
                foreach (int j in active)
                    x[j] = fraction == 1 ? trial[j] : x[j] + fraction * (trial[j] - x[j]);
                if (active.All(j => x[j] > 1e-12)) break;
                dependent.Clear();
                active.RemoveAll(j => {
                    if (x[j] > 1e-12) return false;
                    x[j] = 0;
                    return true;
                });
            }
            Array.Copy(input, residual, input.Length);
            foreach (int j in active) Add(residual, columns[j], -x[j]);
        }
        return null;
    }

    private static double[]? LeastSquares(double[] input, double[][] columns, List<int> active)
    {
        int n = active.Count;
        double[,] r = new double[n, n];
        double[] y = new double[n], x = new double[columns.Length];
        var q = new List<double[]>();
        for (int j = 0; j < n; j++)
        {
            double[] v = [..columns[active[j]]];
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < j; i++)
            {
                double projection = Dot(v, q[i]);
                r[i, j] += projection;
                Add(v, q[i], -projection);
            }
            r[j, j] = Math.Sqrt(Dot(v, v));
            if (!Normalize(v, 1e-10)) return null;
            q.Add(v);
            y[j] = Dot(v, input);
        }
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = i + 1; j < n; j++) y[i] -= r[i, j] * x[active[j]];
            x[active[i]] = y[i] / r[i, i];
        }
        return x;
    }
}
