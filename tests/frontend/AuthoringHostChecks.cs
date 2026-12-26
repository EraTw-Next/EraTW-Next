using System.Text;
using EraTW.Next.GEmuera;
using static Program;

internal static class AuthoringHostChecks
{
    public static void Run() => Exercise().GetAwaiter().GetResult();

    private static async Task Exercise()
    {
        using var fixture = new MediaFixtures();
        using IAuthoringWorkbenchHost host = new PythonAuthoringWorkbenchHost();
        const string path = "garden/leaf.story";
        const string text = "场景 GARDEN\n说 园中一片叶\n返回 0\n";
        var location = Path.Combine(fixture.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(location)!);
        var original = Encoding.UTF8.GetBytes(text.Replace("\n", "\r\n"));
        File.WriteAllBytes(location, original);
        File.WriteAllText(Path.Combine(fixture.Root, "note.txt"), "unrelated");
        Check(!host.Connected, "opening the tab must not run a subprocess");
        try { await host.ConnectAsync("https://example.invalid/drafts"); throw new Exception("remote project"); }
        catch (ArgumentException) { }
        string? source = Environment.GetEnvironmentVariable("PA_SOURCE");
        try
        {
            Environment.SetEnvironmentVariable("PA_SOURCE", Path.GetDirectoryName(location));
            foreach (string prohibited in new[] { fixture.Root, Path.GetDirectoryName(location)! })
            {
                try { await host.ConnectAsync(prohibited); throw new Exception("source accepted"); }
                catch (ArgumentException) { }
                Check(!host.Connected, "source passed to a service");
            }
        }
        finally { Environment.SetEnvironmentVariable("PA_SOURCE", source); }
        var project = await host.ConnectAsync(fixture.Root);
        Check(host.Connected && !project.Writable && project.Files.SequenceEqual([path]), "read-only story list");
        var story = await host.OpenAsync(path);
        Check(story.Text == text && story.Analysis.Preview == "园中一片叶" &&
              story.Analysis.Scenes.Single().Line == 1, "story structure and literal preview");
        string edited = text.Replace("说 园中一片叶", "若式 FLAG:1 >= 1\n说 甲\n另若式 FLAG:1 >= 2\n说 乙\n结束");
        var analysis = await host.ReviewAsync(story, edited);
        Check(analysis.Diagnostics.Any(d => d.Code == "branch-shadowed" && d.Line == 4 && d.Path == path),
            "missing W1 shadow diagnostic");
        Check(analysis.Proposal != null && analysis.Diff.Contains("乙"), "unreviewable edit");
        try { await host.SaveAsync(story, edited, analysis.Proposal!); throw new Exception("unmarked write"); }
        catch (InvalidOperationException e) { Check(e.Message.Contains("read_only"), "wrong save refusal"); }
        Check(host.Connected && File.ReadAllBytes(location).SequenceEqual(original), "read-only bytes changed");
        host.Disconnect();
        Check(!host.Connected, "subprocess still attached");
        Check((await host.ConnectAsync(fixture.Root)).Files.SequenceEqual([path]), "connection cannot restart");
        using var other = new MediaFixtures();
        var otherFile = Path.Combine(other.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(otherFile)!);
        File.WriteAllBytes(otherFile, original);
        await host.ConnectAsync(other.Root);
        try { await host.ReviewAsync(story, edited); throw new Exception("wrong workspace accepted"); }
        catch (InvalidOperationException e) { Check(e.Message.Contains("conflict"), "wrong session refusal"); }
        Check(File.ReadAllBytes(otherFile).SequenceEqual(original), "second project changed");
        await host.DrainAsync();
        Check(!host.Connected, "shutdown did not detach author process");
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var connecting = host.ConnectAsync(fixture.Root);
            await host.DrainAsync();
            try { await connecting; }
            catch (OperationCanceledException) { }
            Check(!host.Connected, "late startup survived shutdown");
        }
    }
}
