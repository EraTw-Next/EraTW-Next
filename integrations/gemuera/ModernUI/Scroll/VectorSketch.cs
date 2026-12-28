#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace EraTW.Next.GEmuera;

// A single, disposable drawing. No document reader, resources, clock or input handlers.
internal sealed class VectorSketch
{
    private readonly record struct Stroke(Vector2 From, Vector2 To, float Start, float End);
    private readonly record struct Key(float X, float Y, float Scale, float Degrees);
    private readonly Color _ink;
    private readonly Key[] _keys;
    private readonly Stroke[] _strokes;
    private readonly Vector2[] _visible;
    internal int DurationMs { get; }

    private VectorSketch(Color ink, int ms, Key[] keys, List<Stroke> path, int copies)
    {
        _ink = ink;
        DurationMs = ms;
        _keys = keys;
        _strokes = new Stroke[path.Count * copies];
        _visible = new Vector2[2 * _strokes.Length];
        // Keep a common arc-length clock across all copies. A move never draws a connector.
        for (int i = 0; i < copies; i++)
        {
            var rotate = new Transform2D(Mathf.Tau * i / copies, Vector2.Zero);
            for (int j = 0; j < path.Count; j++)
            {
                var s = path[j];
                _strokes[j * copies + i] = new(rotate * s.From, rotate * s.To, s.Start, s.End);
            }
        }
    }

    // AgentProtocol owns the exact field count, version, operation and duplicate checks.
    internal static VectorSketch? Decode(Dictionary<string, JsonElement> fields)
    {
        static bool Integer(JsonElement item, int min, int max, out int value)
        {
            value = 0;
            return item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out value) &&
                value >= min && value <= max;
        }

        if (!Integer(fields.GetValueOrDefault("ms"), 800, 4000, out int ms) ||
            !Integer(fields.GetValueOrDefault("n"), 1, 12, out int copies) ||
            !fields.TryGetValue("ink", out var ink) || ink.ValueKind != JsonValueKind.String ||
            ink.GetString() is not { Length: 7 } color || color[0] != '#' ||
            !fields.TryGetValue("keys", out var data) || data.ValueKind != JsonValueKind.Array ||
            data.GetArrayLength() != 12 ||
            !fields.TryGetValue("d", out var d) || d.ValueKind != JsonValueKind.String ||
            d.GetString() is not { Length: > 0 and <= 480 } path) return null;
        for (int i = 1; i < color.Length; i++)
            if (!char.IsAsciiHexDigit(color[i])) return null;

        var keys = new Key[3];
        for (int i = 0; i < keys.Length; i++)
        {
            if (!Integer(data[i * 4], 0, 1000, out int x) ||
                !Integer(data[i * 4 + 1], 0, 560, out int y) ||
                !Integer(data[i * 4 + 2], 10, 150, out int scale) ||
                !Integer(data[i * 4 + 3], -360, 360, out int angle)) return null;
            keys[i] = new(x, y, scale / 100f, angle);
        }
        return Flatten(path, copies) is { Count: > 0 } strokes
            ? new VectorSketch(new Color(color), ms, keys, strokes, copies) : null;
    }

    private static List<Stroke>? Flatten(string path, int copies)
    {
        int cursor = 0, commands = 0;
        void Space()
        {
            while (cursor < path.Length && path[cursor] is ' ' or '\t' or '\r' or '\n') cursor++;
        }
        bool Coordinate(bool allowComma, out int value)
        {
            value = 0;
            Space();
            if (allowComma && cursor < path.Length && path[cursor] == ',') { cursor++; Space(); }
            bool negative = cursor < path.Length && path[cursor] == '-';
            if (negative || cursor < path.Length && path[cursor] == '+') cursor++;
            int digits = cursor;
            while (cursor < path.Length && char.IsAsciiDigit(path[cursor]))
            {
                value = value * 10 + (path[cursor++] - '0');
                if (value > 160) return false;
            }
            if (negative) value = -value;
            return cursor > digits;
        }

        var strokes = new List<Stroke>();
        var pen = Vector2.Zero;
        var start = Vector2.Zero;
        float length = 0;
        Span<Vector2> args = stackalloc Vector2[3];
        while (true)
        {
            Space();
            if (cursor == path.Length) return strokes;
            char op = path[cursor++];
            if (++commands > 32 || commands * copies > 288 || commands == 1 && op != 'M') return null;
            int pairs = op switch { 'M' or 'L' => 1, 'Q' => 2, 'C' => 3, 'Z' => 0, _ => -1 };
            if (pairs < 0) return null;
            for (int i = 0; i < pairs; i++)
            {
                if (!Coordinate(i != 0, out int x) || !Coordinate(true, out int y)) return null;
                args[i] = new(x, y);
            }
            if (op == 'M') { pen = start = args[0]; continue; }

            // Count both endpoints of every rendered line, including all rotated copies.
            int steps = op switch { 'Q' => 12, 'C' => 16, _ => 1 };
            if ((strokes.Count + steps) * 2 * copies > 2048) return null;
            var from = pen;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps, u = 1 - t;
                var next = op switch
                {
                    'Z' => start,
                    'Q' => from * (u * u) + args[0] * (2 * u * t) + args[1] * (t * t),
                    'C' => from.BezierInterpolate(args[0], args[1], args[2], t),
                    _ => args[0]
                };
                float end = length + pen.DistanceTo(next);
                if (end > length) strokes.Add(new(pen, next, length, end));
                length = end;
                pen = next;
            }
        }
    }

    // Smooth, monotone Hermite interpolation. Carry motion through the middle key
    // only if it continues in the same direction. Angles retain the authored turns.
    private static float Sample(float a, float b, float c, float progress)
    {
        float left = b - a, right = c - b;
        float slope = left * right > 0 ? 2 * left * right / (left + right) : 0;
        bool first = progress < .5f;
        float t = first ? progress * 2 : progress * 2 - 1;
        float u = 1 - t, ease = t * t * (3 - 2 * t);
        return first ? a + left * ease - slope * t * t * u : b + right * ease + slope * t * u * u;
    }

    // Clip the line, not just its endpoints. Clamping would draw false strokes along the border.
    private static bool Clip(Rect2 rect, ref Vector2 from, ref Vector2 to)
    {
        float enter = 0, exit = 1;
        bool Axis(float p, float delta, float low, float high)
        {
            if (delta == 0) return p >= low && p <= high;
            float a = (low - p) / delta, b = (high - p) / delta;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return enter < exit;
        }
        var change = to - from;
        if (!Axis(from.X, change.X, rect.Position.X, rect.End.X) ||
            !Axis(from.Y, change.Y, rect.Position.Y, rect.End.Y)) return false;
        to = from + change * exit;
        from += change * enter;
        return from != to;
    }

    internal void Draw(Control surface, Rect2 safeArea, float progress)
    {
        if (!(progress > 0 && progress < 1) || !safeArea.IsFinite()) return;
        var area = safeArea.Intersection(new Rect2(Vector2.Zero, surface.Size));
        float unit = Math.Min(area.Size.X / 1000, area.Size.Y / 560);
        if (!(unit > 0)) return;
        var extent = new Vector2(1000, 560) * unit;
        var origin = area.Position + (area.Size - extent) * .5f;
        var a = _keys[0];
        var b = _keys[1];
        var c = _keys[2];
        var center = origin + new Vector2(Sample(a.X, b.X, c.X, progress), Sample(a.Y, b.Y, c.Y, progress)) * unit;
        float scale = Sample(a.Scale, b.Scale, c.Scale, progress);
        float angle = Mathf.DegToRad(Sample(a.Degrees, b.Degrees, c.Degrees, progress));
        var pose = new Transform2D(angle, Vector2.One * (unit * scale), 0, center);
        float width = Mathf.Clamp(2.5f * unit * Mathf.Sqrt(scale), 1.4f, 5);
        float halo = width * 3.5f;
        var clip = new Rect2(origin, extent).Grow(-halo * .5f - 3);
        if (clip.Size.X <= 0 || clip.Size.Y <= 0) return;

        float limit = _strokes[^1].End * Mathf.SmoothStep(0, .32f, progress);
        int count = 0;
        foreach (var s in _strokes)
        {
            if (s.Start >= limit) break;
            var from = pose * s.From;
            var to = pose * (s.End > limit ? s.From.Lerp(s.To, (limit - s.Start) / (s.End - s.Start)) : s.To);
            if (!Clip(clip, ref from, ref to)) continue;
            _visible[count++] = from;
            _visible[count++] = to;
        }
        if (count == 0) return;
        ReadOnlySpan<Vector2> points = _visible.AsSpan(0, count);
        float alpha = 1 - Mathf.SmoothStep(.76f, 1, progress);
        surface.DrawMultiline(points, new Color(_ink, .16f * alpha), halo, true);
        surface.DrawMultiline(points, new Color(.04f, .06f, .09f, .57f * alpha), width * 1.9f, true);
        surface.DrawMultiline(points, new Color(_ink, alpha), width, true);
    }
}
