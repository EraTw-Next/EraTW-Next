using EraTW.Next.GEmuera;
using static Program;

internal static class SafeAreaChecks
{
    private static readonly ILayoutSafeAreaCoordinator Solver = new LayoutSafeAreaCoordinator();
    private static readonly LayoutRequest Art = new(1459, 702, .5f, .2f);
    private static readonly LayoutRequest Media = new(380, 254, 1, .08f);

    public static void Run()
    {
        LayoutRect viewport = new(20, 10, 1920, 1080);
        LayoutRect[] blocked = [new(0, 0, 2000, 90), new(0, 980, 2000, 200)];
        var only = Solver.Solve(viewport, blocked, null, Media);
        Check(only.Art.IsEmpty && only.Media == new LayoutRect(20, 90, 1920, 890),
            "single media lost travel between navigation and input");

        Check(only.Media.Place(Media) == new LayoutRect(1560, 141, 380, 254), "media anchor or rounding");
        Check(Solver.Solve(viewport, blocked, null, null) == default, "unexpected window");
        Check(Solver.Solve(default, [], Art, Media) == default &&
            Solver.Solve(viewport, [viewport], Art, Media) == default, "obstructed canvas");
        Check(Solver.Solve(new(0, 0, 243, 144), [], null, Media) == default &&
            Solver.Solve(new(0, 0, 244, 143), [], null, Media) == default, "media below minimum");
        Check(Solver.Solve(new(0, 0, 244, 144), [], Art, Media) == new SafeAreas(new(0, 0, 244, 144), default),
            "media displaced character art");
        Check(Solver.Solve(new(0, 0, 199, 110), [], Art, null) == default &&
            Solver.Solve(new(0, 0, 200, 109), [], Art, null) == default, "art below minimum");
        var strip = Solver.Solve(new(0, 0, 444, 144), [], Art, Media);
        Check(strip == new SafeAreas(new(0, 0, 200, 144), new(200, 0, 244, 144)), "exact horizontal fit");
        var opposite = Solver.Solve(new(0, 0, 444, 144), [], Art with { X = 1 }, Media with { X = 0 });
        Check(opposite.Media.X == 0 && opposite.Art.Right == 444, "shrinking reversed docking anchors");
        var unmeasured = Solver.Solve(new(0, 0, 444, 144), [], new(0, 0, 0, 0), new(0, 0, 1, 1));
        Check(unmeasured == strip, "unmeasured panels still need their minimum area");
        var stack = Solver.Solve(new(0, 0, 244, 254), [], Art, Media with { Y = 1 });
        Check(stack == new SafeAreas(new(0, 0, 244, 110), new(0, 110, 244, 144)), "exact vertical fit");
        LayoutRect[] split = [new(600, 0, 80, 800)];
        foreach (int edge in new[] { 0, 1 })
        {
            var area = Solver.Solve(new(0, 0, 1280, 720), split, null, Media with { X = edge });
            Check(area.Media == new LayoutRect(680 * edge, 0, 600, 720), "wrong side of divider");
        }
        var full = Solver.Solve(viewport, blocked, Art, Media);
        Check(full.Art.Width >= Art.Width && full.Art.Height >= Art.Height &&
            full.Media.Width >= Media.Width && full.Media.Height >= Media.Height &&
            full.Media.Right == viewport.Right, "full windows should fit at preferred edge");

        foreach (int width in new[] { 244, 300, 360, 400 })
        foreach (int edge in new[] { 0, 1 })
        {
            var page = LayoutRequest.Art(1, .5f, edge);
            var clip = LayoutRequest.Media(2, .5f, 1 - edge);
            var pair = Solver.Solve(new(0, 0, width, 700), [], page, clip);
            var a = pair.Art.Place(page);
            var m = pair.Media.Place(clip);
            Check(a.Height == 420 && m.Height == 40 + width * 9 / 16 && Overlap(a, m) == 0 &&
                (edge == 0 ? a.Y == 0 && m.Bottom == 700 : m.Y == 0 && a.Bottom == 700),
                $"Narrow stack cut or reversed at width {width}/{edge}");
        }
        ResolutionMatrix();
        RandomLayouts();
    }

    private static void ResolutionMatrix()
    {
        foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440), (3840, 2160) })
        {
            LayoutRect canvas = new(0, 0, width, height);
            var blocked = new List<LayoutRect> { new(0, 0, width, 76), new(0, height - 80, width, 80) };
            for (int i = 0; i < 24; i++)
                blocked.Add(new(i % 6 * (width / 6), height - 300 + 50 * (i / 6), width / 6 - 4, 46));
            var obstacles = blocked.ToArray();
            var original = Solver.Solve(canvas, obstacles, Art, Media);
            Check(!original.Art.IsEmpty && !original.Media.IsEmpty, "dense menu hid floating windows");
            Verify(canvas, obstacles, original);
            for (int cycle = 0; cycle < 3; cycle++)
            {
                LayoutRect compact = new(0, 0, 443, 253);
                var small = Solver.Solve(compact, [], Art, Media);
                Check(small.Art == compact && small.Media.IsEmpty, "compact layout priority");
                Check(Solver.Solve(canvas, obstacles, Art, Media) == original, "restoring changed dock areas");
            }
        }
    }

    private static void RandomLayouts()
    {
        var random = new Random(1729);
        for (int i = 0; i < 500; ++i)
        {
            LayoutRect view = new(-20, 10, random.Next(190, 960), random.Next(100, 720));
            var blocks = new LayoutRect[random.Next(9)];
            for (int n = 0; n < blocks.Length; ++n)
                blocks[n] = new(random.Next(-100, view.Right), random.Next(-100, view.Bottom),
                    random.Next(1, 340), random.Next(1, 220));
            LayoutRequest art = new(random.Next(200, 480), random.Next(110, 320), random.NextSingle(), random.NextSingle());
            LayoutRequest media = new(random.Next(244, 500), random.Next(144, 330), random.NextSingle(), random.NextSingle());
            var result = Solver.Solve(view, blocks, art, media);
            Verify(view, blocks, result);
            var minimumArt = Placements(view, blocks, 200, 110);
            var minimumMedia = Placements(view, blocks, 244, 144);
            Check(!result.Art.IsEmpty == (minimumArt.Count > 0), $"missed feasible art #{i}");
            Check(!result.Media.IsEmpty == CanPair(minimumArt, minimumMedia), $"missed feasible pair #{i}");
            if (CanPair(Placements(view, blocks, art.Width, art.Height), Placements(view, blocks, media.Width, media.Height)))
                Check(result.Art.Width >= art.Width && result.Art.Height >= art.Height &&
                    result.Media.Width >= media.Width && result.Media.Height >= media.Height, $"unnecessary shrink #{i}");
        }
    }

    // Independent feasibility oracle. Slide each window away from the other along
    // a separating axis, then to a boundary on the other axis.
    private static List<LayoutRect> Placements(LayoutRect view, LayoutRect[] blocks, int w, int h)
    {
        var xs = new List<int> { view.X, view.Right - w };
        var ys = new List<int> { view.Y, view.Bottom - h };
        foreach (var b in blocks)
        {
            xs.Add(b.Right);
            xs.Add(b.X - w);
            ys.Add(b.Bottom);
            ys.Add(b.Y - h);
        }
        var result = new List<LayoutRect>();
        foreach (int x in xs)
        foreach (int y in ys)
        {
            var r = new LayoutRect(x, y, w, h);
            if (Free(r, view, blocks)) result.Add(r);
        }
        return result;
    }

    private static bool CanPair(List<LayoutRect> art, List<LayoutRect> media) =>
        art.Any(a => media.Any(m => Overlap(a, m) == 0));

    private static int Overlap(LayoutRect a, LayoutRect b) =>
        Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X)) *
        Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y));

    private static bool Free(LayoutRect r, LayoutRect view, LayoutRect[] blocks) =>
        Overlap(r, view) == r.Width * r.Height && blocks.All(b => Overlap(r, b) == 0);

    private static void Verify(LayoutRect view, LayoutRect[] blocks, SafeAreas areas)
    {
        Check(areas.Art == default || (areas.Art.Width >= 200 && areas.Art.Height >= 110 &&
            Free(areas.Art, view, blocks)), "art bounds or collision");
        Check(areas.Media == default || (areas.Media.Width >= 244 && areas.Media.Height >= 144 &&
            Free(areas.Media, view, blocks)), "media bounds or collision");
        Check(Overlap(areas.Art, areas.Media) == 0, "overlapping docking regions");
    }
}
