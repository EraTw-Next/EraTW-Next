using EraTW.Next.GEmuera;
using static Program;

internal static class SettingsPageChecks
{
    public static void Run()
    {
        var display = new BackendSettingsBridge();
        bool fullscreen = true;
        int height = 900;
        display.Switch(0, "Display", "Fullscreen", "全屏", "", () => fullscreen, value => fullscreen = value, false);
        display.Choice(0, "Display", "Resolution", "窗口高度", "", () => height, value => height = value,
            [720, 900], 720, ready: () => !fullscreen);
        var limited = SettingsPages.ResetNotice(0, display);
        Check(limited.Prompt.Contains("窗口高度") && limited.Success.Contains("窗口高度已保留") &&
            display.Reset(0) && !fullscreen && height == 900, "Reset expanded beyond the fullscreen confirmation");
        var windowed = SettingsPages.ResetNotice(0, display);
        Check(windowed != limited && !windowed.Success.Contains("窗口高度已保留") && display.Reset(0) &&
            height == 720, "Windowed reset did not restore the available height");
        Check(SettingsPages.ResetNotice(0, null) == windowed, "Headless reset invented a window height");
        var custom = new PresentationPreferences
        {
            BootVideo = "keep.mp4", ShowBootHint = false, SettingsPage = 2, ScalePercent = 175,
            PanelOpacity = 76, PrivacyKey = 7, PrivacyCurtain = true, ClipMuted = true,
            MediaLayout = new(.1f, .2f, 1.5f, .4f, DockEdge.Left),
            ArtLayout = new(.8f, .5f, 1.1f, .6f, DockEdge.Top),
            MasterVolume = .4f, BackgroundVolume = .5f, MediaVolume = .8f, MuteInBackground = true
        };
        Check(SettingsPages.Reset(0, custom) == custom with { PanelOpacity = 100, ScalePercent = 0 },
            "Appearance reset changed media or keyboard preferences");
        Check(SettingsPages.Reset(1, custom) == custom with
        {
            MasterVolume = 1, BackgroundVolume = 1, MediaVolume = .7f,
            ShowBootHint = true, MuteInBackground = false
        }, "Playback reset overwrote the player-provided boot path or another page");
        Check(SettingsPages.Reset(2, custom) == custom with
        {
            PrivacyKey = 10, PrivacyCurtain = false, ClipMuted = false,
            ArtLayout = custom.ArtLayout with { Opacity = 1, Scale = 1, Dock = DockEdge.None },
            MediaLayout = custom.MediaLayout with { Opacity = .95f, Scale = 1, Dock = DockEdge.Right }
        }, "Floating window reset discarded custom free coordinates or touched unrelated preferences");
        foreach (int index in new[] { -1, 3, 4, 5 }) Check(SettingsPages.Reset(index, custom) == custom,
            "Read-only and unknown pages must not modify preferences");
        var reading = new SettingsReading(22, 8, 4, 3);
        Check(reading.StepSize(1) == 23 && reading.StepSize(-1) == 20,
            "Drawer must use the same type scale as Ctrl+wheel");
        var scroll = reading with { Points = 21, Scroll = true };
        Check(scroll.StepSize(1) == 23 && scroll.StepSize(-1) == 19 &&
            (scroll with { Points = 41 }).StepSize(1) == 42, "Mounted scroll has its own size range");
        Check(scroll.Defaults == new SettingsReading(21, 4, 12, 0, true) &&
            reading.Defaults == new SettingsReading(18, 4, 12, 0), "Wrong default reading profile");
    }
}
