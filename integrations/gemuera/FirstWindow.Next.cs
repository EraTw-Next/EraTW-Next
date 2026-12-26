#nullable enable
using System;
using System.Linq;
using Godot;

// Keep the upstream selector, permissions and profile choice. Mount the
// workbench once below it so a launch does not detach the playing stream.
public partial class FirstWindow
{
    private NextWorkbench? _next;

    private bool NextDirectLaunch()
    {
        var args = OS.GetCmdlineUserArgs();
        var game = args.FirstOrDefault(arg => arg.StartsWith("--game-root=", StringComparison.Ordinal));
        if (game == null) return false;
        if (DisplayServer.GetName() == "headless" && args.Contains("--next-frontend-test") &&
            args.Contains("--next-probe-selector"))
        {
            BuildLauncherUi();
            _ = ProbeSelectorAsync(game["--game-root=".Length..]);
            return true;
        }
        AddChild(new NextWorkbench { Name = "NextWorkbench" });
        return true;
    }

    private Control NextLauncherBackground() =>
        _next = new NextWorkbench { Name = "NextWorkbench", BehindLauncher = true };

    private void NextLaunchWorkbench(string selectedPath, string? profile = null)
    {
        if (_next is not { } workbench) return;
        _next = null;
        launcherMargin.Hide();
        workbench.LaunchSelected(selectedPath, profile ?? SelectedCoreProfileName);
    }

    // Exercise the selector hand-off without persisting test fixtures to launcher.cfg.
    private async System.Threading.Tasks.Task ProbeSelectorAsync(string game)
    {
        var boot = _next!.GetNode<EraTW.Next.GEmuera.BootTitleMediaShell>("BootTitleMediaShell");
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (boot.FrameIndex < 2 && timer.Elapsed.TotalSeconds < 6)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int? decoder = boot.DecoderId;
        NextLaunchWorkbench(game, "snake");
        while (boot.Phase == EraTW.Next.GEmuera.BootPhase.Booting && timer.Elapsed.TotalSeconds < 20)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (decoder == null || !boot.IsInsideTree() || boot.DecoderId != decoder ||
            boot.Phase != EraTW.Next.GEmuera.BootPhase.TitleOverlay || launcherMargin.Visible)
            GD.PrintErr("ERATW_SELECTOR:FAIL launcher video interrupted");
        else GD.Print("ERATW_SELECTOR:PASS sameDecoder=true");
    }
}
