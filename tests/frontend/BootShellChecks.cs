using EraTW.Next.GEmuera;
using static Program;

internal static class BootShellChecks
{
    public static void Run()
    {
        using var fixture = new MediaFixtures();
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "user media")).FullName;
        Check(BootMedia.Find(null, folder, fixture.Root) == null, "missing media should fall back");
        Check(BootMedia.Resolve(null, folder, fixture.Root) == (null, false), "No source reported as rejected");
        string packaged = fixture.Clip("gif", "bad_apple");
        Check(BootMedia.Find(null, folder, fixture.Root) == packaged, "resource fallback");
        var external = Path.Combine(folder, "bad_apple.mp4");
        File.Copy(fixture.Clip("mp4"), external);
        Check(BootMedia.Find(null, folder, fixture.Root) == external, "user should override resource");
        Check(BootMedia.Choose(packaged, external) == (packaged, "环境指定"), "Environment takes precedence");
        Check(BootMedia.Choose("   ", external) == (external, "用户指定"), "Blank override masked user video");
        Check(BootMedia.Choose(" ", "\t") == (null, "自动查找"), "Blank sources must use discovery");
        Check(BootMedia.Find(packaged, folder, fixture.Root) == packaged, "configured clip");
        Check(BootMedia.Find("https://example.invalid/bad_apple.mp4", folder, fixture.Root) == null, "external URLs");
        foreach (var invalid in new[] { Path.Combine(folder, "opening.mkv"), "opening.mp4" })
            Check(BootMedia.Resolve(invalid, folder, fixture.Root) == (null, true),
                "Invalid explicit clip was ignored or replaced by an automatic source");
        var flow = new BootFlow();
        Check(flow.Phase == BootPhase.Booting, "boot");
        Check(!flow.ShowTitle() && !flow.ShowTitle() && flow.Phase == BootPhase.TitleOverlay,
            "first title must retain original playback");
        flow.Leave();
        Check(flow.Phase == BootPhase.InGame && flow.ShowTitle() && !flow.ShowTitle(), "one restart on return");
        flow.Skip();
        Check(!flow.ShowTitle() && flow.Phase == BootPhase.InGame, "skip followed by redisplay");
        flow.Leave();
        Check(flow.ShowTitle(), "manual skip must not suppress next title");
        flow.Fail();
        Check(flow.Phase == BootPhase.Failed && !flow.ShowTitle(), "failed load");
        flow.Begin();
        Check(flow.Phase == BootPhase.Booting && !flow.ShowTitle(), "clean retry");
    }
}
