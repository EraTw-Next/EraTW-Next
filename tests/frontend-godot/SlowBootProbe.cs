using Godot;
using EraTW.Next.GEmuera;
using System.Diagnostics;

public partial class FrontendProbe
{
    private async Task ProbeSlowBoot(string root)
    {
        var viewport = new SubViewport { Size = new(1280, 720), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(viewport);
        var shell = new BootTitleMediaShell();
        viewport.AddChild(shell);
        var status = shell.GetNode<Button>("LoadingStatus");
        var pulse = shell.GetNode<ColorRect>("LoadingPulse");
        int submits = 0;
        shell.Chosen += (_, _) => submits++;
        var save = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--capture-dir="))?["--capture-dir=".Length..];
        async Task Capture(string name)
        {
            if (save == null) return;
            Directory.CreateDirectory(save);
            for (int i = 0; i < 3; i++)
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = viewport.GetTexture().GetImage();
            Require(image.SavePng(Path.Combine(save, name + ".png")) == Error.Ok, name);
        }
        string broken = Path.Combine(Path.GetTempPath(), $"frontend-{Guid.NewGuid():N}.mp4");
        try
        {
            File.WriteAllText(broken, "broken media");
            foreach (var (clip, scenario) in new[] { ((string?)null, "fallback"), (broken, "invalid"),
                (Path.Combine(root, "sample.mp4"), "stream") })
            {
                shell.Begin(clip, .6f, true);
                shell.Progress("正在校验本地游戏包");
                await Frame();
                Require(status.IsVisibleInTree() && (shell.IsFallback || shell.FrameIndex >= 0), "empty first draw");
                await Capture(scenario + "-boot");
                var clock = Stopwatch.StartNew();
                float min = pulse.Position.X, max = min;
                while (clock.Elapsed.TotalSeconds < 5)
                {
                    await Frame();
                    min = Math.Min(min, pulse.Position.X);
                    max = Math.Max(max, pulse.Position.X);
                }
                Require(max - min > 50 && submits == 0, "stalled progress or premature submit");
                Require(scenario == "stream" ? shell.FrameIndex >= 12 && !shell.IsFallback :
                    shell.IsFallback && shell.DecoderId == null, "incorrect background " + scenario);
                Require((shell.MediaError != null) == (scenario == "invalid"), "stale error");
                foreach (bool visible in new[] { false, true })
                {
                    using var h = new InputEventKey { Keycode = Key.H, Pressed = true };
                    viewport.PushInput(h);
                    Require(status.Visible == visible, "loading hint toggle");
                }
                var pid = shell.DecoderId;
                shell.ShowTitle([new("开始新游戏", "1"), new("读取存档", "2"), new("环境设定", "3")], 42);
                Require(pid == shell.DecoderId && !status.Visible && submits == 0, "transition");
                await Capture(scenario + "-title");
                shell.Leave();
                GD.Print($"ERATW_SLOW_BOOT:PASS {scenario} span={max - min:F1} duration={clock.Elapsed.TotalSeconds:F2}s");
            }
            if (save != null)
            {
                foreach (string light in new[] { "bright", "dark" })
                {
                    shell.Begin(Path.Combine(root, light + ".mp4"), .5f, false);
                    var clock = Stopwatch.StartNew();
                    while (shell.FrameIndex < 2 && clock.Elapsed.TotalSeconds < 6) await Frame();
                    Require(shell.FrameIndex >= 2, "missing " + light + " test clip");
                    shell.ShowTitle([new("开始新游戏", "1"), new("读取存档", "2")], 3);
                    await Capture(light + "-title");
                    using var still = viewport.GetTexture().GetImage();
                    // White film must remain light on the right. The title and action area stay dark.
                    float ink = still.GetPixel(380, 263).R;
                    float paper = still.GetPixel(1200, 300).R;
                    float text = 0;
                    for (int y = 342; y < 380; y++)
                        for (int x = 135; x < 290; x++)
                            text = Math.Max(text, still.GetPixel(x, y).SrgbToLinear().Luminance);
                    float ratio = (text + .05f) / (still.GetPixel(350, 350).SrgbToLinear().Luminance + .05f);
                    Require(ink < .4f && (light == "bright" ? paper > .7f : paper < .1f) && ratio >= 4.5f,
                        $"title contrast {ink}, {paper}, {ratio}");
                    GD.Print($"ERATW_CONTRAST:PASS {light} title={ink:F3} film={paper:F3} menu={ratio:F1}");
                    shell.Leave();
                }
            }
        }
        finally
        {
            File.Delete(broken);
            viewport.QueueFree();
        }
        await Frame();
    }
}
