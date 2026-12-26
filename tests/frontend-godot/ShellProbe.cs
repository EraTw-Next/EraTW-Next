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
        shell.ShowTitle(options, 9);
        await Wait(() => shell.DecoderId is not null && shell.FrameIndex > 0, "back");
        using var replay = Process.GetProcessById(shell.DecoderId!.Value);
        int skipped = 0, submits = 0;
        (long Revision, string Value) chosen = default;
        shell.Skipped += () => skipped++;
        shell.Chosen += (revision, value) => { ++submits; chosen = (revision, value); };
        var first = (Button)shell.FindChild("TitleChoice0", true, false);
        shell.Skip();
        shell.Skip();
        Require(replay.WaitForExit(1000) && shell.DecoderId is null, "skip");
        await Frame();
        Require(skipped == 1 && submits == 0 && shell.Visible && shell.IsFallback &&
            shell.Phase == BootPhase.TitleOverlay && first.IsVisibleInTree(), "skip lost the live title");
        first.EmitSignal(BaseButton.SignalName.ButtonDown);
        first.EmitSignal(BaseButton.SignalName.Pressed);
        Require(submits == 1 && chosen == (9L, "710"), "skip changed the current title wait");
        shell.Leave();
        await Wait(() => !shell.Visible, "explicit leave after skip");
        shell.Begin(null, .5f, true);
        Require(shell.IsFallback && shell.DecoderId == null, "no asset");
        shell.Begin(Path.Combine(root, "missing.mp4"), .5f, true);
        await Wait(() => shell.IsFallback && shell.MediaError != null, "broken asset");
        shell.ShowFailure("示例加载错误");
        Require(shell.Phase == BootPhase.Failed && shell.Visible && shell.DecoderId == null, "failure");
        viewport.QueueFree();
        await Frame();
        GD.Print("ERATW_SHELL:PASS samePID=true restartCount=0 PCM=true leave=true back=true skip=true fallback=true");
    }
}
