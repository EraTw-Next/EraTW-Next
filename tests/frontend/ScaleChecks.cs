using EraTW.Next.GEmuera;
using static Program;

internal static class ScaleChecks
{
    public static void Run()
    {
        foreach (var (w,h,dpi,expected) in new[] { (1920,1080,96,1f), (2560,1440,120,1.25f),
            (2560,1440,144,1.5f), (3840,2160,192,2f) })
        {
            Check(DisplayScale.Resolve(w,h,dpi,0) == expected, "physical DPI");
            Check(DisplayScale.Resolve(w,h,96,(int)(100 * expected)) == expected, "manual scale");
            for (int i = 0; i < 3; i++)
            {
                Check(DisplayScale.Resolve(640,360,dpi,0) == 1, "minimum logical workspace");
                Check(DisplayScale.Resolve(w,h,dpi,0) == expected, "restored zoom");
            }
        }
        Check(DisplayScale.Resolve(1280,720,-1,0) == 1, "missing DPI");
        Check(DisplayScale.Resolve(320,240,0,200) == .5f, "tiny viewport");
        var p = new PresentationPreferences { MasterVolume = float.PositiveInfinity, BackgroundVolume = -1,
            MediaVolume = 1.7f, ScalePercent = int.MaxValue }.Normalized();
        Check(p is { MasterVolume: 1, BackgroundVolume: 0, MediaVolume: 1, ScalePercent: 0 }, "malformed settings");
    }
}
