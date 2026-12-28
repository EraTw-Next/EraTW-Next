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
            if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--focus-dir=")) is string focus)
            {
                await ProbeApplicationFocus(focus["--focus-dir=".Length..]);
                GetTree().Quit();
                return;
            }
            var root = OS.GetCmdlineUserArgs().Single(a => a.StartsWith("--media-root="))["--media-root=".Length..];
            if (DisplayServer.GetName() != "headless")
            {
                await ProbeWindowModes();
                if (OS.GetCmdlineUserArgs().Contains("--shortcut-only"))
                {
                    GetTree().Quit();
                    return;
                }
            }
            if (OS.GetCmdlineUserArgs().Contains("--mixer-only"))
            {
                await ProbeMixer(root);
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--reading-only"))
            {
                await ProbeReading();
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--author-only"))
            {
                await ProbeAuthorCancellation();
                GetTree().Quit();
                return;
            }
            await ProbeMapInput();
            if (OS.GetCmdlineUserArgs().Contains("--map-only"))
            {
                GetTree().Quit();
                return;
            }
            await ProbeAuthorCancellation();
            if (OS.GetCmdlineUserArgs().Contains("--slow-boot"))
                await ProbeSlowBoot(root);
            await ProbePlayback(root);
            await ProbePresentationBoundary(root);
            await ProbeWindow(root);
            await ProbeArtWindow();
            await ProbePrivacy();
            await ProbeReading();
            await ProbeShell(root);
            await ProbeShellAudio(root);
            // Wait for the final generator to retire on the mix thread before engine teardown.
            await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
            await ProbeMixer(root);
            GD.Print("ERATW_FRONTEND:PASS");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_FRONTEND:FAIL " + ex);
            GetTree().Quit(1);
        }
    }

    private async Task StopTones(params AudioStreamPlayer[] players)
    {
        foreach (var player in players)
        {
            if (!player.Playing) continue;
            using var playback = player.GetStreamPlayback();
            player.Stop();
            var timer = Stopwatch.StartNew();
            while (playback.GetReferenceCount() > 1 && timer.Elapsed.TotalSeconds < 2)
                await Frame();
            Require(playback.GetReferenceCount() == 1, "WAV playback still held after Stop");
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
            if (ext == "mp4")
            {
                var player = surface.GetNode<AudioStreamPlayer>("MediaSound");
                ulong id = player.Stream.GetInstanceId();
                var actual = player.GetStreamPlayback();
                ulong playbackId = actual.GetInstanceId();
                using (var mixer = Variant.From(actual))
                {
                    surface.Stop();
                    Require(GodotObject.IsInstanceIdValid(id), "generator freed before the mixer dropped its playback");
                }
                await surface.ShutdownAsync();
                Require(!GodotObject.IsInstanceIdValid(playbackId), "stop did not retire the playback");
                // Confirm that no native owner survives collection of temporary Variant wrappers.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Frame();
                Require(!GodotObject.IsInstanceIdValid(id), "generator survived playback retirement");
                GD.Print("ERATW_AUDIO_RETIRE:PASS ownedThroughLastMix=true released=true");
            }
            else surface.Stop();
            Require(surface.Texture is null && surface.DecoderId is null && proc.WaitForExit(1000), "detach");
        }
        surface.QueueFree();
        await Frame();
    }
}
