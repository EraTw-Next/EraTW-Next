using EraTW.Next.GEmuera;
using static Program;

internal static class SettingsBackendChecks
{
    public static void Run()
    {
        const string fallback = "user://next-backend.cfg";
        Check(PreferenceFile.SessionOnly(fallback, null, "pack") &&
            PreferenceFile.SessionOnly(fallback, "unavailable", null) &&
            !PreferenceFile.SessionOnly(fallback, null, null) &&
            !PreferenceFile.SessionOnly("/profile/next-backend.cfg", "/profile", "pack"),
            "Disposable package preferences reported as persistent");
        string digest = new('a', 64);
        Check(PreferenceFile.ArtworkName(null, null) == "next-media-v1.json" &&
            PreferenceFile.ArtworkName("first", digest) == $"next-media-v1-{digest}.json" &&
            PreferenceFile.ArtworkName("first", digest) == PreferenceFile.ArtworkName("moved", digest) &&
            PreferenceFile.ArtworkName("first", digest) != PreferenceFile.ArtworkName("second", new string('b', 64)) &&
            PreferenceFile.ArtworkName("pack", null) == null &&
            PreferenceFile.ArtworkName("pack", "../" + digest[3..]) == null,
            "A different or unidentified package inherited artwork paths");
        CheckOutputRoutes();
        CheckStaleOutputNames();
        const string profile = "[logging]\r\n  level = \"warn\" # keep\r\n[logging.categories]\r\ninput = false\r\n";
        string revised = BackendLogField.Edit(profile, "logging", "level", "\"debug\"");
        Check(revised == profile.Replace("\"warn\"", "\"debug\""), "Diagnostics update rewrote an unrelated line");
        string added = BackendLogField.Edit(revised, "logging", "input", "true");
        Check(added.Contains("input = true\r\n[logging.categories]\r\ninput = false"),
            "Logging module changed a category with the same key");
        Check(BackendLogField.Edit("", "logging", "enabled", "true").Contains("[logging]\nenabled = true"),
            "First preference did not create a section");
        Check(BackendLogField.Accepts("logging.categories", "input", "false") &&
            BackendLogField.Accepts("logging", "level", "\"warn\"") &&
            BackendLogField.Accepts("logging", "max_message_chars", "2048") &&
            !BackendLogField.Accepts("logging", "level", "\"warn\"\nfile_sink=true") &&
            !BackendLogField.Accepts("logging", "export_directory", "\"game://\"") &&
            !BackendLogField.Accepts("logging", "diagnostic_ring_capacity", "999999999") &&
            !BackendLogField.Accepts("unrelated", "enabled", "true"), "Unsafe persisted diagnostics field");
        int fps = 60, rows = 200;
        bool enabled = false, loaded = false;
        var bindings = new BackendSettingsBridge();
        bindings.Choice(0, "Display", "Fps", "FPS", "", () => fps, v => fps = v, [30, 60, 120], 60);
        bindings.Choice(4, "Memory", "Rows", "Rows", "", () => rows, v => rows = v, [100, 200, 500], 200,
            timing: BackendTiming.Restart);
        bindings.Switch(3, "Keys", "Tab", "Tab", "", () => enabled, v => enabled = v, false, ready: () => loaded);
        bindings.Info(4, "Game", "Author", "Author", "", () => "game", BackendTiming.SaveBound);
        IBackendSettingsBridge bridge = bindings;
        var items = bridge.Items.ToArray();
        Check(bridge.Select(items[0], 0) && fps == 30 && bridge.Select(items[0], 1) && fps == 60,
            "Direct selection must reach exactly the chosen preset");
        Check(!bridge.Select(items[0], -1) && !bridge.Select(items[0], 3) && fps == 60 &&
            !bridge.Select(items[2], 0) && !bridge.Select(items[3], 0) &&
            !bridge.Select(items[0] with { Id = "unknown" }, 1), "Invalid or protected selection was applied");
        bindings.Choice(0, "Theme", "Protected", "Test", "", () => fps, n => fps = n, [30, 60], 60,
            confirmChange: () => "needs confirmation");
        Check(!bridge.Select(bridge.Items.Last(), 0) && fps == 60, "Direct selection bypassed confirmation");
        Check(!bridge.Change(items[0] with { }, 1) && !bridge.Select(items[0] with { }, 1) && fps == 60,
            "A copied setting bypassed the registered control identity");
        Check(bridge.Change(items[0], 1) && fps == 120 && rows == 200, "Engine step leaked across bindings");
        Check(bridge.Change(items[1], -1) && rows == 100 && items[1].Timing == BackendTiming.Restart,
            "Missing restart preference");
        Check(!bridge.Change(items[2], 1) && !enabled, "Unmounted controls must be inert");
        loaded = true;
        Check(bridge.Change(items[2], 1) && enabled && items[2].Value == "已开启", "Live binding not refreshed");
        Check(!bridge.Change(items[3], 1) && !items[3].Editable && items[3].Value == "game",
            "Save-owned values exposed a setter");
        Check(bridge.Reset(0) && fps == 60 && enabled && rows == 100, "Cross-page engine reset");
        Check(bridge.Reset(4) && rows == 200 && items[3].Value == "game", "Read-only reset");
        bool trace = false;
        bindings.Switch(4, "Log", "Log", "Log", "", () => trace, value => trace = value, true, reset: false);
        Check(bridge.Reset(4) && !trace && bridge.Change(bridge.Items.Last(), 1) && trace,
            "A page reset must not re-enable opt-in logging");
        int level = 73;
        bindings.Choice(1, "Sound", "Level", "Level", "", () => level, value => level = value, [0, 50, 75, 100], 100);
        Check(bridge.Change(bridge.Items.Last(), 1) && level == 75, "An existing 73% volume must step upward");
        level = 73;
        Check(bridge.Change(bridge.Items.Last(), -1) && level == 50, "An existing 73% volume must step downward");
        Check(BackendSettingsBridge.WindowHeights([1920, 1080, 900, 720, 540], 1920, 1040, 1280, 720)
            .SequenceEqual(new[] { 540, 720, 900 }), "Window choices could extend past the desktop");
        Check(!BackendSettingsBridge.WindowHeights([1920, 1080, 900, 720, 540], 800, 470, 640, 360).Any(),
            "Small desktops must not offer oversized windows");
        Check(BackendSettingsBridge.ExplicitWindowSize(["--resolution", "800x600"]) &&
            BackendSettingsBridge.ExplicitWindowSize(["--next-window-size=720x420"]) &&
            !BackendSettingsBridge.ExplicitWindowSize(["--windowed"]), "Launch size precedence");
        int[] heights = [540, 720, 900];
        foreach (var invalid in new long?[] { null, -1, 543, 1080, (1L << 32) + 720 })
            Check(BackendSettingsBridge.WindowTarget(invalid, heights, 1280, 720) == null, "Invalid saved height");
        Check(BackendSettingsBridge.WindowTarget(720, heights, 1280, 720) == (1280, 720) &&
            BackendSettingsBridge.WindowTarget(720, heights, 1001, 600) == (1202, 720) &&
            BackendSettingsBridge.WindowTarget(720, heights, 600, 1001) == null,
            "Restored size must use current landscape aspect and round up");
        Check(!BackendSettingsBridge.WindowHeights(heights, 1201, 720, 1001, 600).Contains(720),
            "Monitor change left an over-wide window available");
        int storedHeight = 900, heightWrites = 0;
        bool rejectHeight = true;
        bindings.DynamicChoice(0, "Native", "Height", "Height", "", () => 720, height =>
        {
            heightWrites++;
            if (rejectHeight) throw new IOException();
            storedHeight = height;
        }, () => [720, 900], () => 720, savedMatches: height => height == storedHeight);
        Check(!bridge.Reset(0) && storedHeight == 900 && heightWrites == 1, "Launch override masked failed reset");
        rejectHeight = false;
        Check(bridge.Reset(0) && storedHeight == 720 && bridge.Reset(0) && heightWrites == 2,
            "Reset left a different saved height or rewrote an unchanged profile");
        bool extended = false;
        int lines = 120;
        bindings.DynamicChoice(0, "Native", "Visible", "Max", "", () => lines, v => lines = v,
            () => extended ? [120, 1500] : [120, 360], () => extended ? 1500 : 360);
        extended = true;
        Check(bridge.Change(bridge.Items.Last(), 1) && lines == 1500, "Used startup display profile after mounting");
        extended = false;
        Check(bridge.Reset(0) && lines == 360, "Used a stale default after the display profile changed");
        bindings.Switch(1, "Sound", "Muted", "Muted", "", () => false, _ => throw new IOException(), false);
        Check(!bridge.Change(bridge.Items.Last(), 1), "Failed persistence must not announce success");

        int pace = 30, attempts = 0;
        bool blocked = true;
        bindings.Choice(3, "Reading", "Pace", "Pace", "", () => pace, next =>
        {
            pace = next;
            attempts++;
            if (blocked) throw new UnauthorizedAccessException();
        }, [15, 30, 60], 30);
        var paceItem = bridge.Items.Last();
        Check(!bridge.Change(paceItem, 1) && paceItem.Value == "60" &&
            !bridge.Select(paceItem, 0) && paceItem.Value == "15" &&
            !bridge.Reset(3) && paceItem.Value == "30", "Unsaved live settings reported as persisted");

        Check(!bridge.Reset(3) && !bridge.Select(paceItem, 1) && attempts == 5, "Same-value retry skipped a failed save");
        blocked = false;
        Check(bridge.Select(paceItem, 1) && bridge.Reset(3) && attempts == 6, "Retry was lost or clean reset wrote twice");
        bool sound = true;
        int writes = 0;
        bindings.Switch(6, "Audio", "Sound", "Sound", "", () => sound, next =>
        {
            sound = next;
            if (++writes < 3) throw new IOException();
        }, false);
        Check(!bridge.Reset(6) && !sound && !bridge.Reset(6) && bridge.Reset(6) && bridge.Reset(6) &&
            writes == 3, "Switch reset did not retry only failed saves");

        var tools = Directory.CreateTempSubdirectory();
        try
        {
            string Tool(string name) => Path.Combine(tools.FullName, OperatingSystem.IsWindows() ? name + ".exe" : name);
            string Status() => BackendSettingsBridge.DecoderFiles(tools.FullName);
            Check(Status() == "均未找到", "Empty override silently fell back to PATH");
            File.WriteAllText(Tool("ffprobe"), "");
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(Tool("ffprobe"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Check(Status() == "缺 FFmpeg", "Probe alone reported a decoder");
            var media = new BackendSettingsBridge();
            bool playing = true;
            media.DecoderInfo(() => playing);
            var decoder = media.Items.Single(x => x.Id == "Decoder");
            var opening = media.Items.Single(x => x.Id == "OriginalOpening");
            media.CheckDecoderFilesAsync(tools.FullName).GetAwaiter().GetResult();
            Check(!decoder.Editable && !opening.Editable && decoder.Value == "缺 FFmpeg" && opening.Value == "播放中",
                "Original opening masked missing video decoder");
            playing = false;
            Check(decoder.Value == "缺 FFmpeg" && opening.Value == "未播放", "Opening state changed decoder results");
            File.WriteAllText(Tool("ffmpeg"), "");
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(Tool("ffmpeg"), UnixFileMode.UserRead);
                Check(Status() == "FFmpeg 无执行权限", "Non-executable override reported as usable");
                File.SetUnixFileMode(Tool("ffmpeg"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }
            Check(Status() == "已找到", "File discovery tried to play media");
            File.Delete(Tool("ffprobe"));
            Check(Status() == "缺 FFprobe", "Missing probe was not detected on refresh");
        }
        finally { tools.Delete(true); }
    }

    private static void CheckStaleOutputNames()
    {
        foreach (bool loseSource in new[] { false, true })
        {
            var bridge = new BackendSettingsBridge();
            string active = "USB";
            string[] devices = ["USB", "HDMI", "Default"];
            bool muted = false;
            bridge.AudioOutput(() => "test", () => devices, () => active, name =>
            {
                Check(muted, "Hotplug changed the device without protection.");
                active = name; // The driver still echoes a name removed during the switch.
                devices = loseSource ? ["Default"] : ["USB", "Default"];
            }, value => { muted = value; return true; });
            var output = bridge.Items.Single();
            Check(!bridge.Change(output, 1, bridge.Review(output, 1)),
                "An unplugged output was accepted from its stale name.");
            if (!loseSource)
            {
                Check(active == "USB" && !muted, "An available source was not restored.");
                continue;
            }
            Check(muted && !output.Editable && bridge.Reset(1) && muted,
                "An unlisted output released protection.");
            Check(output.LockedReason!()!.Contains("保护静音") && output.LockedReason!()!.Contains("重新连接"),
                "Stale output offered no protected recovery path.");
            active = "Default";
            var release = bridge.Review(output, 1);
            Check(release?.Route?.From == "Default" && bridge.Change(output, 1, release) && !muted,
                "A verified route could not recover from a stale output.");
        }
    }

    private static void CheckOutputRoutes()
    {
        var b = new BackendSettingsBridge();
        string driver = "Dummy", active = "Default";
        string[] options = ["Default", "USB", "HDMI"];
        int writes = 0;
        bool refuse = false, unplug = false, muted = false;
        b.AudioOutput(() => driver, () => options, () => active,
            name =>
            {
                Check(muted, "Audio device changed without protection");
                writes++;
                if (unplug) options = ["Default"];
                active = refuse && name == "HDMI" ? "Default" : name;
            }, value => { muted = value; return true; });
        var item = b.Items.Single();
        Check(!BackendSettingsBridge.HasOutputDriver(driver) && !BackendSettingsBridge.HasOutputDriver("") &&
            item.Value == "无物理输出" && !item.Editable && !b.Change(item, 1) && writes == 0,
            "Dummy with Default device exposed output routing");
        driver = "test";
        var usb = b.Review(item, 1);
        Check(item.Editable && usb?.Route?.To == "USB" && usb.Prompt.Contains("USB") &&
            item.Route!(-1)?.To == "HDMI", "Output confirmation omitted the destination");
        Check(!b.Change(item, 1) && !b.Select(item, 1) && b.Reset(1) && writes == 0,
            "Unconfirmed audio output change");
        usb = b.Review(item, 1);
        options = ["Default", "HDMI", "USB"];
        Check(!b.Change(item, 1, usb) && writes == 0, "Hotplug redirected a confirmed change");
        options = ["Default", "USB", "HDMI"];
        usb = b.Review(item, 1);
        Check(b.Change(item, 1, usb) && active == "USB" && !muted && writes == 1 && !b.Change(item, 1, usb),
            "Output change lost its source identity");
        refuse = true;
        Check(!b.Change(item, 1, b.Review(item, 1)) && active == "USB" && writes == 3 && !muted,
            "Rejected route failed to restore headphones");
        unplug = true;
        Check(!b.Change(item, 1, b.Review(item, 1)) && active == "Default" && writes == 4 && muted &&
            b.Reset(1) && muted && !b.Change(item, 1, usb), "Unexpected fallback played on speakers");
        var resume = b.Review(item, 1);
        Check(resume?.Route?.From == "Default" && resume.Route.To == "Default" && b.Change(item, 1, resume) &&
            !muted && writes == 4, "Confirmed release switched devices");
        options = ["Default", "Default", ""];
        Check(!item.Editable && !b.Change(item, 1, usb) && writes == 4, "Single device offered a fake choice");
    }
}
