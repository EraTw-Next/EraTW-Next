#nullable enable
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestFrontendAsync()
    {
        try
        {
            var title = await WaitFor(f => f.RequestId >= 0 && Transcript(f).Contains("FRONTEND_TITLE"));
            await WaitForPresentationAsync(title);
            var window = GetNode<SceneMediaWindow>("SceneMediaWindow");
            var scene = await Act(title, "710", "FRONTEND_CUE");
            if (_shown?.Revision != scene.Revision)
                AssertNative(!window.Visible && !window.IsPlaying, "Audio/video overtook a pending display event.");
            await WaitForPresentationAsync(scene);
            AssertNative(scene.SceneMediaKeys is ["NEXT_STATIC"], "No current renderer sprite key.");
            var clock = Stopwatch.StartNew();
            while (!window.IsPlaying && clock.Elapsed.TotalSeconds < 6)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(window.Visible && window.IsPlaying, $"No media in {Size} at {scene.InputType}.");
            var surface = window.GetNode<MediaSurface>("MediaSurface");
            using var process = Process.GetProcessById(surface.DecoderId!.Value);
            long epoch = window.Epoch;
            var focus = GetWindow().GuiGetFocusOwner();
            for (int i = 0; i < 10; i++)
            {
                foreach (var down in new[] { true, false })
                {
                    using var key = new InputEventKey { Keycode = Key.F10, Pressed = down };
                    GetViewport().PushInput(key);
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(window.Visible == (i % 2 == 1) && window.Epoch == epoch &&
                    ReferenceEquals(GetWindow().GuiGetFocusOwner(), focus) && NextBridge.Latest?.SameInput(scene) == true,
                    $"Window shortcut crossed focus or wait at {i}.");
            }
            var cleared = await Act(scene, "", "FRONTEND_CLEAR");
            await WaitForPresentationAsync(cleared);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(!window.Visible && !window.IsPlaying && surface.Texture == null && process.WaitForExit(1000)
                && window.Epoch > epoch && cleared.SceneMediaKeys == null, "Stale media after switching prompts.");
            GD.Print("ERATW_FRONTEND_HOST:PASS key=NEXT_STATIC toggles=10 focus=true sameWait=true cleared=true");
            await CloseAsync(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_FRONTEND_HOST:FAIL " + ex);
            await CloseAsync(1);
        }
    }
}
