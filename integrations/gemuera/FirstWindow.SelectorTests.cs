#nullable enable
using Godot;
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class FirstWindow
{
    // A disposable entry exercises real hit testing. Keep launcher.cfg out of
    // the test by omitting only the upstream last-used directory write.
    private async Task ProbeSelectorAsync(string game)
    {
        var boot = _next!.GetNode<BootTitleMediaShell>("BootTitleMediaShell");
        void SelectFixture()
        {
            if (TryGetSelectedGameEntry(out var entry) && entry.GameRoot == game)
                NextLaunchWorkbench(entry.GameRoot, entry.ProfileId);
        }
        async Task Layout()
        {
            for (int i = 0; i < 6; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        void Click(Vector2 point)
        {
            foreach (bool down in new[] { true, false })
            {
                using var mouse = new InputEventMouseButton { Position = point, GlobalPosition = point,
                    Pressed = down, ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0 };
                GetViewport().PushInput(mouse, true);
            }
        }
        try
        {
            PopulateGameList([new LauncherGameEntry("Frontend", game, CoreProfileSnake, LauncherGameSource.SnakeRoot)], "");
            startButton.Pressed -= OnStartPressed;
            startButton.Pressed += SelectFixture;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (boot.FrameIndex < 2 && timer.Elapsed.TotalSeconds < 6) await Layout();
            int? decoder = boot.DecoderId;
            foreach (var size in new Vector2I[] { new(1280, 720), new(640, 360), new(920, 500),
                new(1920, 1080), new(1280, 720) })
            {
                GetWindow().Size = size;
                await Layout();
                if (!GetViewportRect().Encloses(startButton.GetGlobalRect()))
                    throw new InvalidOperationException($"Clipped Start in {size} at {startButton.GetGlobalRect()} vs {GetViewportRect()}");
            }
            Click(gameList.GlobalPosition + gameList.GetItemRect(0).GetCenter());
            await Layout();
            if (startButton.Disabled) throw new InvalidOperationException("Game selection did not enable Start");
            Click(startButton.GetGlobalRect().GetCenter());
            if (launcherMargin.Visible) throw new InvalidOperationException("Start click did not reach workbench");
            while (boot.Phase == BootPhase.Booting && timer.Elapsed.TotalSeconds < 20)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (decoder == null || !boot.IsInsideTree() || boot.DecoderId != decoder || boot.Phase != BootPhase.TitleOverlay)
                throw new InvalidOperationException("Launcher video interrupted");
            GD.Print("ERATW_SELECTOR:PASS sameDecoder=true startClick=true sizes=5");
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_SELECTOR:FAIL " + ex);
            await boot.ShutdownAsync();
            GetTree().Quit(1);
        }
        finally { startButton.Pressed -= SelectFixture; }
    }
}
