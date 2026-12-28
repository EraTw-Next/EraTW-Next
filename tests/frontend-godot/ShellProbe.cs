using System.Diagnostics;
using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeShell(string root)
    {
        var viewport = new SubViewport { Size = new Vector2I(1280, 720) };
        AddChild(viewport);
        var owner = new Control { Size = viewport.Size };
        viewport.AddChild(owner);
        var shell = new BootTitleMediaShell();
        owner.AddChild(shell);
        var clip = Path.Combine(root, "sample.mp4");
        var options = new TitleOption[] { new("新游戏", "710"), new("读取存档", "711") };
        async Task Wait(Func<bool> condition, string step)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                Require(clock.Elapsed.TotalSeconds < 8, "shell stalled at " + step);
                await Frame();
            }
        }
        shell.Begin(clip, .6f, true);
        shell.Progress("正在准备界面");
        await Wait(() => shell.FrameIndex >= 3 && shell.PlayedFrames > 8000, "boot");
        long before = shell.FrameIndex, sound = shell.PlayedFrames;
        using var process = Process.GetProcessById(shell.DecoderId!.Value);
        shell.ShowTitle(options, 5);
        shell.ShowTitle(options, 5);
        Require(shell.Phase == BootPhase.TitleOverlay && shell.DecoderId == process.Id &&
            shell.FrameIndex >= before && shell.PlayedFrames >= sound, "title restarted the stream");
        await Wait(() => shell.FrameIndex > before + 3 && shell.PlayedFrames > sound + 8000, "continued playback");
        Require(!process.HasExited && process.Id == shell.DecoderId, "title switched decoder");
        shell.Leave();
        Require(shell.DecoderId is null && process.WaitForExit(1000), "live game kept a decoder");
        await Wait(() => !shell.Visible && shell.FrameIndex < 0, "fade");
        var word = (Label)shell.FindChild("TitleWordmark", true, false);
        var wide = word.Position;
        owner.Size = new Vector2(720, 600);
        await Frame();
        Require(word.Position == wide, "Inactive title responded to an in-game resize");
        shell.ShowTitle(options, 9);
        await Wait(() => shell.DecoderId is not null && shell.FrameIndex > 0, "back");
        using var replay = Process.GetProcessById(shell.DecoderId!.Value);
        int skipped = 0, submits = 0;
        (long Revision, string Value) chosen = default;
        shell.Skipped += () => skipped++;
        shell.Chosen += (revision, value) => { ++submits; chosen = (revision, value); };
        var first = (Button)shell.FindChild("TitleChoice0", true, false);
        Require(word.Position != wide && owner.GetGlobalRect().Encloses(first.GetGlobalRect()),
            "Returning title did not adopt the smaller viewport");
        owner.Size = viewport.Size;
        await Frame();
        Require(word.Position == wide, "Live title did not update after widening");
        shell.Skip();
        shell.Skip();
        Require(replay.WaitForExit(1000) && shell.DecoderId is null, "skip");
        await Frame();
        Require(skipped == 1 && submits == 0 && shell.Visible && shell.IsFallback &&
            shell.Phase == BootPhase.TitleOverlay && first.IsVisibleInTree(), "skip lost the live title");
        var pos = first.GetGlobalRect().GetCenter();
        void Press(bool down)
        {
            using var click = new InputEventMouseButton { Position = pos, GlobalPosition = pos, Pressed = down,
                ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0 };
            viewport.PushInput(click, true);
        }
        Press(true);
        foreach (var point in new[] { Vector2.Zero, pos })
        {
            using var move = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                ButtonMask = MouseButtonMask.Left };
            viewport.PushInput(move, true);
        }
        Press(false);
        Require(submits == 0, "Title accepted a returning drag");
        Press(true);
        Press(false);
        Require(submits == 1 && chosen == (9L, "710"), "skip changed the current title wait");
        shell.Leave();
        await Wait(() => !shell.Visible, "explicit leave after skip");
        shell.Begin(null, .5f, true);
        Require(shell.IsFallback && shell.DecoderId == null, "no asset");
        shell.Begin(Path.Combine(root, "missing.mp4"), .5f, true);
        await Wait(() => shell.IsFallback && shell.MediaError != null, "broken asset");
        shell.ShowTitle(options, 10);
        await Frame();
        var status = (Label)shell.FindChild("TitleMediaStatus", true, false);
        Require(status.IsVisibleInTree() && status.Text.Contains("指定视频未播放") &&
            !status.Text.Contains("missing.mp4") && submits == 1, "Missing clip had no safe title notice");
        shell.SetPrivacy(true);
        Require(!status.IsVisibleInTree(), "Media notice leaked during privacy");
        shell.SetPrivacy(false);
        foreach (string invalid in new[] { Path.Combine(root, "opening.mkv"), "opening.mp4" })
        {
            var selection = BootMedia.Resolve(invalid, root, root);
            shell.Begin(selection.Clip, .5f, true, rejected: selection.Rejected);
            shell.ShowTitle(options, 11);
            await Frame();
            Require(shell.IsFallback && shell.DecoderId == null && status.IsVisibleInTree() &&
                status.Text.Contains("指定视频未播放") && status.Text.Contains("路径与格式") &&
                !status.Text.Contains("opening") && submits == 1, "Invalid explicit opening was silently ignored");
        }
        shell.Begin(null, .5f, true);
        shell.ShowTitle(options, 11);
        Require(!status.Text.Contains("未播放") && submits == 1, "Fallback notice survived a fresh title");
        shell.ShowFailure("示例加载错误");
        Require(shell.Phase == BootPhase.Failed && shell.Visible && shell.DecoderId == null, "failure");
        int exits = 0;
        shell.ExitRequested += () => { exits++; shell.SetDrawerOpen(true); };
        var exit = (Button)shell.FindChild("BootExit", true, false);
        var failure = (Button)shell.FindChild("LoadingStatus", true, false);
        await Frame();
        var diagnostics = (Button)shell.FindChild("BootDiagnostics", true, false);
        Require(!diagnostics.Visible, "Startup failure offered unbound session diagnostics");
        Require(exit.IsVisibleInTree() && failure.Text == "示例加载错误" &&
            !exit.GetGlobalRect().Intersects(failure.GetGlobalRect()), "Missing or obstructed failure exit");
        pos = exit.GetGlobalRect().GetCenter();
        Press(true);
        Press(false);
        Require(exits == 1 && submits == 1, "Failure exit did not request confirmation once");
        void Escape(bool echo = false)
        {
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = Key.Escape, Pressed = down, Echo = down && echo };
                viewport.PushInput(key, true);
            }
        }
        Escape();
        shell.SetDrawerOpen(false);
        Escape(true);
        Require(exits == 1 && failure.Text == "示例加载错误", "Repeated exit or lost failure details");
        Escape();
        Require(exits == 2 && submits == 1, "Escape failed to request exit after cancellation");
        shell.SetDrawerOpen(false);
        shell.Begin(null, .5f, true);
        Require(!exit.Visible && !diagnostics.Visible, "A new launch kept its old failure control");
        shell.ShowTitle(options, 12);
        await Frame();
        void Pad(JoyButton button, bool pressed)
        {
            using var key = new InputEventJoypadButton { ButtonIndex = button, Pressed = pressed };
            viewport.PushInput(key, true);
        }
        void PadTap(JoyButton button) { Pad(button, true); Pad(button, false); }
        PadTap(JoyButton.DpadDown);
        var load = (Button)shell.FindChild("TitleChoice1", true, false);
        Require(load.HasFocus(), "Controller direction missed the second title option");
        Pad(JoyButton.A, true);
        shell.SetPrivacy(true);
        shell.SetPrivacy(false);
        Pad(JoyButton.A, false);
        Require(load.HasFocus() && submits == 1, "Interrupted title confirmation crossed concealment");
        Pad(JoyButton.A, true);
        shell.ShowTitle(options, 13);
        await Frame();
        Pad(JoyButton.A, false);
        Require(submits == 1, "Old controller release submitted a new title revision");
        PadTap(JoyButton.DpadDown);
        await Frame();
        PadTap(JoyButton.A);
        Require(submits == 2 && chosen == (13L, "711"), "Controller did not submit the focused title choice once");
        int settings = 0;
        shell.SettingsRequested += () => ++settings;
        PadTap(JoyButton.DpadDown);
        PadTap(JoyButton.A);
        Require(settings == 1 && submits == 2, "Title settings shortcut reached the game");
        GD.Print("ERATW_TITLE_PAD:PASS concealed=true replaced=true submitOnce=true settings=true");
        viewport.QueueFree();
        await Frame();
        GD.Print("ERATW_SHELL:PASS samePID=true restartCount=0 PCM=true leave=true back=true skip=true fallback=true");
    }
}
