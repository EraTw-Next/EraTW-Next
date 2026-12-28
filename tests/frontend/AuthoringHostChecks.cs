using System.Diagnostics;
using System.Reflection;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using EraTW.Next.GEmuera;
using static Program;

internal static class AuthoringHostChecks
{
    public static void Run() => Exercise().GetAwaiter().GetResult();

    // Retain the handles across retirement so a GC pass cannot mask a leak.
    private static SafeHandle[] CapturePipes(IAuthoringWorkbenchHost host)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var session = host.GetType().GetField("_session", flags)!.GetValue(host)!;
        var child = (Process)session.GetType().GetField("_process", flags)!.GetValue(session)!;
        static SafeHandle Handle(Stream stream) => stream is PipeStream pipe
            ? pipe.SafePipeHandle : ((FileStream)stream).SafeFileHandle;
        return [Handle(child.StandardInput.BaseStream), Handle(child.StandardOutput.BaseStream),
            Handle(child.StandardError.BaseStream)];
    }

    private static void CheckClosed(SafeHandle[] pipes)
    {
        Check(pipes.All(pipe => pipe.IsClosed), "Author service retained redirected pipe handles");
    }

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
        var previous = CapturePipes(host);
        await host.ConnectAsync(other.Root);
        var current = CapturePipes(host);
        try { await host.ReviewAsync(story, edited); throw new Exception("wrong workspace accepted"); }
        catch (AuthorRevisionConflictException) { }
        Check(File.ReadAllBytes(otherFile).SequenceEqual(original), "second project changed");
        await host.DrainAsync();
        Check(!host.Connected, "shutdown did not detach author process");
        CheckClosed(previous);
        CheckClosed(current);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var connecting = host.ConnectAsync(fixture.Root);
            await host.DrainAsync();
            try { await connecting; }
            catch (OperationCanceledException) { }
            Check(!host.Connected, "late startup survived shutdown");
        }
        await CheckShutdownAsync(story);
    }

    private static async Task CheckShutdownAsync(AuthorStory story)
    {
        using var service = new MediaFixtures();
        using var workspace = new MediaFixtures();
        string bridge = Path.Combine(service.Root, "tools", "authoring", "workbench_bridge.py");
        Directory.CreateDirectory(Path.GetDirectoryName(bridge)!);
        // The test service lives outside the workspace. It can stop reading
        // entirely or pause after accepting a save until explicitly released.
        File.WriteAllText(bridge, """
            import json, sys, time
            from pathlib import Path
            root = Path(sys.argv[sys.argv.index("--workspace") + 1])
            sys.stdin.readline()
            def reply(result):
                print(json.dumps(dict(ok=True, result=result)), flush=True)
            reply(dict(root=str(root), writable=True, files=[], errors=[]))
            if (root / "exit").exists():
                for _ in range(400):
                    if (root / "exit-now").exists():
                        sys.exit(0)
                    time.sleep(.025)
                sys.exit(1)
            if not (root / "save").exists():
                sys.stdin.buffer.peek(1)
                (root / "blocked").touch()
                time.sleep(20)
                sys.exit(0)
            request = json.loads(sys.stdin.readline())
            assert request["action"] == "apply"
            (root / "accepted").touch()
            for _ in range(400):
                if (root / "release").exists():
                    reply(dict(root=str(root), path=request["path"], revision="saved",
                               encoding="utf-8", text=request["text"], analysis=None))
                    break
                time.sleep(.025)
            """);
        using var host = new PythonAuthoringWorkbenchHost(service.Root);
        await host.ConnectAsync(workspace.Root);
        var blocked = host.ReviewAsync(story, new string('x', 2 * 1024 * 1024));
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            while (!File.Exists(Path.Combine(workspace.Root, "blocked"))) await Task.Delay(10, timeout.Token);
        Check(!blocked.IsCompleted, "Stalled service unexpectedly replied");
        await host.DrainAsync().WaitAsync(TimeSpan.FromSeconds(6));
        try { await blocked; throw new Exception("Unanswered review succeeded."); }
        catch (Exception error) when (error is IOException or OperationCanceledException) { }
        File.WriteAllText(Path.Combine(workspace.Root, "save"), "");
        await host.ConnectAsync(workspace.Root);
        var publication = host.SaveAsync(story, "edited", "proposal");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!File.Exists(Path.Combine(workspace.Root, "accepted"))) await Task.Delay(10, timeout.Token);
            var drain = host.DrainAsync();
            await Task.Delay(2200);
            Check(!drain.IsCompleted && !publication.IsCompleted && !host.Connected,
                "Closing the tab interrupted a reviewed save");
        }
        finally { File.WriteAllText(Path.Combine(workspace.Root, "release"), ""); }
        Check((await publication).Revision == "saved", "Lost the in-flight save receipt");
        await host.DrainAsync().WaitAsync(TimeSpan.FromSeconds(4));
        File.WriteAllText(Path.Combine(workspace.Root, "exit"), "");
        await host.ConnectAsync(workspace.Root);
        var exited = CapturePipes(host);
        File.WriteAllText(Path.Combine(workspace.Root, "exit-now"), "");
        // No Connected poll, reconnect, drain or GC should be needed to
        // release pipes when a hidden workspace loses its helper.
        Check(SpinWait.SpinUntil(() => exited.All(pipe => pipe.IsClosed), 5000),
            "Idle author pipes survived spontaneous service exit");
        Check(!host.Connected, "Exited author service still reported online");
        await host.DrainAsync();
        CheckClosed(exited);
    }
}
