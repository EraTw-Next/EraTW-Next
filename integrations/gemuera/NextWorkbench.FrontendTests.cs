#nullable enable
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task PickFrontendTitle(NativeFrame frame, string label)
    {
        await WaitForPresentationAsync(frame);
        var clock = Stopwatch.StartNew();
        while (_boot.FrameIndex < 1 && _boot.Phase == BootPhase.TitleOverlay && clock.Elapsed.TotalSeconds < 5)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(_boot.Phase == BootPhase.TitleOverlay && _boot.FrameIndex >= 1 && frame.AtScriptedTitle,
            $"No title at {frame.FunctionName} phase={_boot.Phase} scripted={frame.AtScriptedTitle} " +
            $"choices={frame.Choices.Length} legacy={NativeSurfaceActive} enabled={_playerCanSubmit} error={_boot.MediaError}");
        using var process = Process.GetProcessById(_boot.DecoderId!.Value);
        var button = _boot.GetNode<Control>("TitleNavigation").FindChildren("*", "Button", true, false)
            .OfType<Button>().Single(b => b.Text.Contains(label, StringComparison.Ordinal));
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Vector2 at = button.GetGlobalRect().GetCenter();
        foreach (bool press in new[] { true, false })
        {
            using var click = new InputEventMouseButton {
                Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = press,
                ButtonMask = press ? MouseButtonMask.Left : 0 };
            GetViewport().PushInput(click, true);
        }
        AssertNative(_boot.DecoderId == null && _boot.Phase == BootPhase.InGame && process.WaitForExit(1000),
            $"Title click {label} was not handed off at {at}/{Size}, {_boot.Phase}.");
    }

    private async Task TestFrontendAsync()
    {
        try
        {
            var title = await WaitFor(f => f.RequestId >= 0 && Transcript(f).Contains("FRONTEND_TITLE"));
            await PickFrontendTitle(title, "Begin");
            var window = GetNode<SceneMediaWindow>("SceneMediaWindow");
            var scene = await WaitFor(f => f.RequestId >= 0 && Transcript(f).Contains("FRONTEND_CUE"));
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
            var reading = await Act(cleared, "1", "FRONTEND_MARKER");
            await WaitForPresentationAsync(reading);
            await TestReadingAsync(reading);
            await TestBacklogAsync();
            await TestShortcutsAsync(reading);
            AssertNative(await RestartAsync(), "Restart did not complete.");
            var back = await WaitFor(f => f.SessionId != title.SessionId && f.RequestId >= 0 &&
                Transcript(f).Contains("FRONTEND_TITLE"));
            await PickFrontendTitle(back, "Load");
            var loading = await WaitFor(f => f.SessionId == back.SessionId && f.RequestId >= 0 &&
                f.RequestId != back.RequestId);
            await WaitForPresentationAsync(loading);
            AssertNative(!loading.AtScriptedTitle && _boot.Phase == BootPhase.InGame &&
                !Transcript(loading).Contains("FRONTEND_CUE"), "Load path reopened the title or began a game.");
            GD.Print("ERATW_FRONTEND_HOST:PASS menu=710/711 replay=true load=true key=NEXT_STATIC toggles=10 focus=true sameWait=true cleared=true");
            await CloseAsync(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_FRONTEND_HOST:FAIL " + ex);
            await CloseAsync(1);
        }
    }
}
