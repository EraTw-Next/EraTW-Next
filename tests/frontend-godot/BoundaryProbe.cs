using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    // This assembly links every pure and Godot presentation component directly.
    // Check the compiled dependencies, including calls in generated async methods.
    private static void CheckPresentationReferences()
    {
        var assembly = typeof(SceneMediaSession).Assembly;
        // Mono may load this project's bytes directly, leaving Location empty.
        string path = assembly.Location.Length > 0 ? assembly.Location :
            ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/FrontendGodot.dll");
        using var image = File.OpenRead(path);
        using var pe = new PEReader(image);
        var metadata = pe.GetMetadataReader();
        Require(metadata.GetGuid(metadata.GetModuleDefinition().Mvid) == assembly.ManifestModule.ModuleVersionId,
            "Reference check is inspecting a different build");
        foreach (var entry in metadata.AssemblyReferences)
        {
            string name = metadata.GetString(metadata.GetAssemblyReference(entry).Name);
            Require(name is "mscorlib" or "netstandard" or "System" or "GodotSharp" or "GodotSharpEditor" ||
                name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal),
                "Unexpected front-end dependency " + name);
        }
        foreach (var entry in metadata.TypeReferences)
        {
            var type = metadata.GetTypeReference(entry);
            var name = metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
            Require(name is not ("System.Random" or "Godot.RandomNumberGenerator"), "RNG reference " + name);
        }
        foreach (var entry in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(entry);
            if (member.Parent.Kind != HandleKind.TypeReference) continue;
            var parent = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (metadata.GetString(parent.Namespace) != "Godot" || metadata.GetString(parent.Name) != "GD") continue;
            var method = metadata.GetString(member.Name);
            Require(!method.StartsWith("Rand", StringComparison.Ordinal) && method != "Seed", "GD." + method);
        }
    }

    private async Task ProbeNarrowStack(Control root, SceneMediaWindow panel)
    {
        var placement = new WindowAvoidance(new LayoutSafeAreaCoordinator());
        var art = new FloatingArtWindow();
        root.AddChild(art);
        var page = new WindowMediaLayout(.5f, 0, 1, 1, DockEdge.Top);
        var movie = new WindowMediaLayout(.5f, 1, 2, 1, DockEdge.Bottom);
        art.SetLayout(page);
        panel.SetLayout(movie);
        art.SetPresented(true);
        foreach (int width in new[] { 244, 300, 360, 400 })
        for (int lines = 12; lines <= 17; lines++)
        {
            art.Content.Text = string.Join("\n", Enumerable.Repeat("Art", lines));
            root.Size = new(width, 700);
            placement.Begin(root);
            var areas = placement.Solve(page, movie);
            art.SetSafeArea(WindowAvoidance.Bounds(areas.Art));
            panel.SetSafeArea(WindowAvoidance.Bounds(areas.Media));
            for (int i = 0; i < 4; i++) await Frame();
            var scroll = art.Content.GetParent<ScrollContainer>();
            Require(art.Visible && panel.Visible && art.Size.Y == 420 && art.Position.Y == 0 &&
                panel.GetRect().End.Y == 700 && panel.Size.Y == MathF.Floor(width * .5625f + 40) &&
                !art.GetRect().Intersects(panel.GetRect()) && !scroll.GetVScrollBar().Visible,
                $"Narrow stack {width}/{lines}: art={art.GetRect()} clip={panel.GetRect()} " +
                $"content={art.Content.Size} area={scroll.Size} scroll={scroll.GetVScrollBar().Visible}");
        }
        GD.Print("ERATW_STACK:PASS widths=4 lines=12..17 pairs=24 overlap=0 scrollbars=0");
        art.QueueFree();
    }

    private async Task ProbeCatalogStartup(Control host, string root, IPresentationSettings settings)
    {
        var ui = System.Environment.CurrentManagedThreadId;
        var wait = new MediaBoundary(Guid.NewGuid(), 1, 1, 0, 1, "fixture", "WAIT", false);
        foreach (bool closing in new[] { false, true })
        {
            var panel = new SceneMediaWindow();
            host.AddChild(panel);
            var surface = panel.GetNode<MediaSurface>("MediaSurface");
            using var started = new ManualResetEventSlim();
            using var finish = new ManualResetEventSlim();
            using var finished = new ManualResetEventSlim();
            bool cancelled = false, offThread = false;
            using var session = new SceneMediaSession(panel, token =>
            {
                offThread = ui != System.Environment.CurrentManagedThreadId;
                started.Set();
                try
                {
                    if (!finish.Wait(5000, token)) throw new TimeoutException("Synchronous indexing");
                    return SnakeMediaCatalog.Load(root, token);
                }
                finally { cancelled = token.IsCancellationRequested; finished.Set(); }
            }, settings);
            var watch = Stopwatch.StartNew();
            while (!started.IsSet && watch.Elapsed.TotalSeconds < 3) await Frame();
            Require(offThread && started.IsSet && !finished.IsSet, "Catalog blocked the UI thread");
            for (int i = 0; i < 12; i++)
            {
                Require(!session.Observe(wait, ["visible_0"]) && !panel.Visible && panel.Epoch == -1 &&
                    surface.DecoderId == null, "Pre-index observation claimed an epoch");
                await Frame();
            }
            if (closing) session.Dispose();
            else finish.Set();
            while (!finished.IsSet && watch.Elapsed.TotalSeconds < 4) await Frame();
            Require(finished.IsSet && cancelled == closing, "Indexing did not stop on scene exit");
            if (!closing)
            {
                var cleared = wait with { Revision = 2, Load = 1 };
                while (!session.Observe(cleared, null) && watch.Elapsed.TotalSeconds < 4) await Frame();
                session.Observe(wait, ["visible_0"]);
                Require(panel.Epoch == 0 && !panel.IsPlaying && !panel.IsProcessing() && surface.Texture == null,
                    "A completed scan opened a pre-load clip");
            }
            else Require(!session.Observe(wait, ["visible_0"]) && surface.DecoderId == null,
                "A closed scan resurrected playback");
            session.Dispose();
            panel.QueueFree();
            await Frame();
        }
        GD.Print("ERATW_INDEX:PASS offThread=true uiFrames=24 cancelled=true stale=false");
    }

    private async Task ProbePresentationBoundary(string root)
    {
        CheckPresentationReferences();
        var folder = Directory.CreateTempSubdirectory("eratw-boundary-");
        var viewport = new SubViewport { Size = new Vector2I(1024, 720) };
        AddChild(viewport);
        var panel = new SceneMediaWindow();
        var host = new Control { Size = viewport.Size };
        viewport.AddChild(host);
        host.AddChild(panel);
        string prefs = Path.Combine(folder.FullName, "preferences.json");
        string asset = Path.Combine(folder.FullName, "visible.gif");
        File.Copy(Path.Combine(root, "sample.gif"), asset);
        try
        {
            var settings = new PresentationSettings(prefs);
            int writes = 0;
            settings.Changed += _ => writes++;
            string directory = folder.FullName;
            await ProbeCatalogStartup(host, directory, settings);
            using var session = new SceneMediaSession(panel, token => SnakeMediaCatalog.Load(directory, token), settings);
            var current = new MediaBoundary(Guid.NewGuid(), 1, 1, 0, 1, "test.erb", "PRINT_IMAGE_ANIMATION", true);
            var clock = Stopwatch.StartNew();
            while (!session.Observe(current, ["visible_0"]) && clock.Elapsed.TotalSeconds < 4) await Frame();
            while (!panel.IsPlaying && clock.Elapsed.TotalSeconds < 5) await Frame();
            var surface = panel.GetNode<MediaSurface>("MediaSurface");
            Require(panel.IsPlaying && panel.Epoch == 0 && surface.DecoderId != null, "Missing real scene animation");
            using var decoder = Process.GetProcessById(surface.DecoderId!.Value);
            for (int i = 1; i <= 40; i++)
            {
                current = current with { Revision = i + 1, Request = i + 1 };
                string[] keys = ["visible_" + i % 4];
                Require(session.ContinuesAnimation(current, keys), "Lost a pending alias");
                session.Observe(current, keys);
                session.SetVisible((i & 1) == 0);
                await Frame();
                Require(panel.Epoch == 0 && surface.DecoderId == decoder.Id, "Visibility or alias restarted decoder");
            }
            await ProbeNarrowStack(host, panel);
            session.Observe(current with { Load = 1, Revision = 42 }, null);
            session.Observe(current, ["visible_0"]);
            await Frame();
            Require(!panel.Visible && !panel.IsPlaying && surface.Texture == null && decoder.WaitForExit(1000),
                "Pre-load animation survived its boundary");
            Require(writes == 0 && !File.Exists(prefs) && folder.GetFileSystemInfos().Length == 1,
                "A read-only observation wrote to the fixture directory");
            GD.Print("ERATW_BOUNDARY:PASS emueraRefs=0 rngRefs=0 aliases=40 preferenceEvents=0 extraFiles=0 stale=false");
        }
        finally
        {
            panel.Stop();
            viewport.QueueFree();
            File.Delete(asset);
            File.Delete(prefs);
            folder.Delete();
        }
    }
}
