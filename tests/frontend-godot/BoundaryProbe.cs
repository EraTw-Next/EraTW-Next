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

    private async Task ProbePresentationBoundary(string root)
    {
        CheckPresentationReferences();
        var folder = Directory.CreateTempSubdirectory("eratw-boundary-");
        var viewport = new SubViewport { Size = new Vector2I(1024, 720) };
        AddChild(viewport);
        var panel = new SceneMediaWindow();
        viewport.AddChild(panel);
        string prefs = Path.Combine(folder.FullName, "preferences.json");
        string asset = Path.Combine(folder.FullName, "visible.gif");
        File.Copy(Path.Combine(root, "sample.gif"), asset);
        try
        {
            var settings = new PresentationSettings(prefs);
            int writes = 0;
            settings.Changed += _ => writes++;
            using var session = new SceneMediaSession(panel, SnakeMediaCatalog.Load(folder.FullName), settings);
            var current = new MediaBoundary(Guid.NewGuid(), 1, 1, 0, 1, "test.erb", "PRINT_IMAGE_ANIMATION", true);
            session.Observe(current, ["visible_0"]);
            var clock = Stopwatch.StartNew();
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
