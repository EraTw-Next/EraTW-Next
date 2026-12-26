using Godot;
using EraTW.Next.GEmuera;
using System.Diagnostics;

public partial class FrontendProbe : Control
{
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    public override async void _Ready()
    {
        try
        {
            var root = OS.GetCmdlineUserArgs().Single(a => a.StartsWith("--media-root="))["--media-root=".Length..];
            if (OS.GetCmdlineUserArgs().Contains("--slow-boot"))
                await ProbeSlowBoot(root);
            await ProbePlayback(root);
            await ProbeWindow(root);
            await ProbeShell(root);
            await ProbeShellAudio(root);
            // Wait for the final generator to retire on the mix thread before engine teardown.
            await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
            GD.Print("ERATW_FRONTEND:PASS");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_FRONTEND:FAIL " + ex);
            GetTree().Quit(1);
        }
    }

    private async Task ProbePlayback(string root)
    {
        var surface = new MediaSurface();
        AddChild(surface);
        surface.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var ext in new[] { "gif", "mp4" })
        {
            surface.Play(Path.Combine(root, "sample." + ext));
            surface.SetProcess(false);
            var sw = Stopwatch.StartNew();
            Texture2D? first = null;
            long gc = 0;
            int checkedFrames = 0;
            while (checkedFrames < 24)
            {
                await Frame();
                long last = surface.FrameIndex;
                long before = GC.GetAllocatedBytesForCurrentThread();
                surface._Process(GetProcessDeltaTime());
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Require(surface.Failure == null, surface.Failure ?? "decode");
                Require(sw.Elapsed.TotalSeconds < 10, $"stalled {ext} upload at frame {last}");
                if (surface.FrameIndex == last) continue;
                first ??= surface.Texture;
                Require(first != null && first == surface.Texture && first.GetWidth() == 96, "texture was replaced");
                if (last < 4) continue;
                gc += allocated;
                checkedFrames++;
            }
            Require(gc == 0, $"{ext}: allocated {gc} bytes on {checkedFrames} steady uploads");
            if (ext == "mp4") Require(surface.PlayedFrames > 48000, "generator not consuming PCM");
            GD.Print($"ERATW_UPLOAD:PASS {ext} managed={gc} frames={checkedFrames} consumed={surface.PlayedFrames}");
            using var proc = Process.GetProcessById(surface.DecoderId!.Value);
            surface.Stop();
            Require(surface.Texture is null && surface.DecoderId is null && proc.WaitForExit(1000), "detach");
        }
        surface.QueueFree();
        await Frame();
        // AudioServer retires stopped playbacks on subsequent mix callbacks.
        await ToSignal(GetTree().CreateTimer(.15), SceneTreeTimer.SignalName.Timeout);
    }
}
