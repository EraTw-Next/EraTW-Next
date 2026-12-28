#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

internal readonly record struct LayoutRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public LayoutRect Place(LayoutRequest request)
    {
        int w = Math.Min(request.Width, Width), h = Math.Min(request.HeightAt(Width), Height);
        return new(X + (int)MathF.Round((Width - w) * Math.Clamp(request.X, 0, 1)),
            Y + (int)MathF.Round((Height - h) * Math.Clamp(request.Y, 0, 1)), w, h);
    }
}

// X and Y are fractions of available travel after applying any dock preference.
internal readonly record struct LayoutRequest(int Width, int Height, float X, float Y)
{
    public const int ArtMinWidth = 200, ArtMinHeight = 110, MediaMinWidth = 244, MediaMinHeight = 144;
    private bool FitVideo { get; init; }

    public static LayoutRequest Art(float scale, float x, float y) =>
        new((int)(640 * scale), (int)(420 * scale), x, y);

    public static LayoutRequest Media(float scale, float x, float y)
    {
        int width = (int)(380 * scale);
        return new(width, ClipHeight(width), x, y) { FitVideo = true };
    }

    private static int ClipHeight(int width) => 40 + width * 9 / 16;

    public int HeightAt(int availableWidth) =>
        FitVideo ? ClipHeight(Math.Min(Width, availableWidth)) : Height;
}
internal readonly record struct SafeAreas(LayoutRect Art, LayoutRect Media);

internal interface ILayoutSafeAreaCoordinator
{
    // One logical coordinate system. Null requests mean hidden. Empty results mean
    // no space. Each returned area permits free movement within its own bounds.
    SafeAreas Solve(LayoutRect viewport, ReadOnlySpan<LayoutRect> blocked, LayoutRequest? art, LayoutRequest? media);
}

internal sealed class LayoutSafeAreaCoordinator : ILayoutSafeAreaCoordinator
{
    private const int ArtWidth = LayoutRequest.ArtMinWidth, ArtHeight = LayoutRequest.ArtMinHeight;
    private const int MediaWidth = LayoutRequest.MediaMinWidth, MediaHeight = LayoutRequest.MediaMinHeight;
    // One coordinator per UI thread. Reuse both buffers across frames.
    private List<LayoutRect> _free = new(), _next = new();

    public SafeAreas Solve(LayoutRect viewport, ReadOnlySpan<LayoutRect> blocked,
        LayoutRequest? art, LayoutRequest? media)
    {
        _free.Clear();
        if (viewport.Width < ArtWidth || viewport.Height < ArtHeight || (art is null && media is null))
            return default;
        _free.Add(viewport);
        foreach (var obstacle in blocked)
        {
            if (obstacle.IsEmpty) continue;
            _next.Clear();
            foreach (var r in _free)
            {
                if (!Overlaps(r, obstacle))
                {
                    Keep(r);
                    continue;
                }
                // Keep full strips on all four sides. A disjoint partition would lose
                // valid windows spanning the seam between two leftover pieces.
                Keep(r with { Width = obstacle.X - r.X });
                Keep(r with { Height = obstacle.Y - r.Y });
                Keep(r with { X = obstacle.Right, Width = r.Right - obstacle.Right });
                Keep(r with { Y = obstacle.Bottom, Height = r.Bottom - obstacle.Bottom });
            }
            (_free, _next) = (_next, _free);
        }

        SafeAreas best = default;
        (int Count, double Fit, float Proximity, int Travel) score = default;
        var a = AtLeast(art.GetValueOrDefault(), ArtWidth, ArtHeight);
        var m = AtLeast(media.GetValueOrDefault(), MediaWidth, MediaHeight);
        foreach (var r in _free)
        {
            if (art.HasValue) Consider(r, default);
            if (!media.HasValue || r.Width < MediaWidth || r.Height < MediaHeight) continue;
            if (!art.HasValue)
            {
                Consider(default, r);
                continue;
            }
            foreach (var s in _free)
            {
                if (!Overlaps(s, r))
                {
                    Consider(s, r);
                    continue;
                }
                // Disjoint windows always admit a horizontal or vertical separating
                // line. Try both orders on both axes, even within the same free rect.
                Split(s, r, a, m, true);
                Split(r, s, m, a, false);
            }
        }
        return best;

        void Split(LayoutRect first, LayoutRect second, LayoutRequest f, LayoutRequest s, bool artFirst)
        {
            if (second.Right - first.X >= ArtWidth + MediaWidth)
            {
                int x = Cut(first.X, second.Right, f.Width, s.Width, artFirst ? ArtWidth : MediaWidth,
                    artFirst ? MediaWidth : ArtWidth);
                var left = first with { Width = Math.Min(first.Right, x) - first.X };
                int rightX = Math.Max(second.X, x);
                var right = second with { X = rightX, Width = second.Right - rightX };
                if (artFirst) Consider(left, right);
                else Consider(right, left);
            }
            if (second.Bottom - first.Y >= ArtHeight + MediaHeight)
            {
                int y = Cut(first.Y, second.Bottom, f.HeightAt(first.Width), s.HeightAt(second.Width),
                    artFirst ? ArtHeight : MediaHeight,
                    artFirst ? MediaHeight : ArtHeight);
                var top = first with { Height = Math.Min(first.Bottom, y) - first.Y };
                int bottomY = Math.Max(second.Y, y);
                var bottom = second with { Y = bottomY, Height = second.Bottom - bottomY };
                if (artFirst) Consider(top, bottom);
                else Consider(bottom, top);
            }
        }

        void Consider(LayoutRect artArea, LayoutRect mediaArea)
        {
            int count = (artArea.IsEmpty ? 0 : 1) + (mediaArea.IsEmpty ? 0 : 1);
            if (count < score.Count) return;
            var value = (count, Fit(artArea, a) + Fit(mediaArea, m),
                -Distance(artArea, viewport, a) - Distance(mediaArea, viewport, m),
                artArea.Width * artArea.Height + mediaArea.Width * mediaArea.Height);
            if (value.CompareTo(score) <= 0) return;
            score = value;
            best = new(artArea, mediaArea);
        }
    }

    private static LayoutRequest AtLeast(LayoutRequest r, int width, int height) =>
        r with { Width = Math.Max(width, r.Width), Height = Math.Max(height, r.Height) };

    // Share the available span proportionally, respecting both hard minima.
    private static int Cut(int start, int end, int first, int second, int minFirst, int minSecond) =>
        start + Math.Clamp((int)((long)(end - start) * first / ((long)first + second)),
            minFirst, end - start - minSecond);

    private static double Fit(LayoutRect rect, LayoutRequest request)
    {
        int height = request.HeightAt(rect.Width);
        return (double)Math.Min(rect.Width, request.Width) / request.Width *
            Math.Min(rect.Height, height) / height;
    }

    // Compare corresponding anchors, even when the requested size exceeds the space.
    private static float Distance(LayoutRect area, LayoutRect viewport, LayoutRequest request) =>
        area.IsEmpty ? 0 : Math.Abs(area.X - viewport.X - (viewport.Width - area.Width) * request.X) +
            Math.Abs(area.Y - viewport.Y - (viewport.Height - area.Height) * request.Y);

    private static bool Overlaps(LayoutRect a, LayoutRect b) =>
        a.X < b.Right && a.Right > b.X && a.Y < b.Bottom && a.Bottom > b.Y;

    private void Keep(LayoutRect candidate)
    {
        if (candidate.Width < ArtWidth || candidate.Height < ArtHeight) return;
        for (int i = _next.Count - 1; i >= 0; --i)
        {
            if (Contains(_next[i], candidate)) return;
            if (Contains(candidate, _next[i])) _next.RemoveAt(i);
        }
        _next.Add(candidate);
    }

    private static bool Contains(LayoutRect a, LayoutRect b) =>
        a.X <= b.X && a.Y <= b.Y && a.Right >= b.Right && a.Bottom >= b.Bottom;
}
