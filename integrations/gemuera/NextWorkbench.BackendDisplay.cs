#nullable enable
using System;
using System.IO;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private void RegisterNativeDisplay(BackendSettingsBridge b)
    {
        const string display = "显示与性能";
        b.Choice(0, display, "Fps", "帧率上限", "垂直同步和设备性能会限制实际帧率",
            () => FrameRateHelper.CurrentFrameRate, fps =>
            {
                // The host setter updates its cache even when ConfigFile.Save fails.
                // Reject unsafe inputs before calling it and verify the actual file afterwards.
                const string path = "user://settings.cfg";
                using var settings = new ConfigFile();
                if (new FileInfo(ProjectSettings.GlobalizePath(path)).LinkTarget != null ||
                    settings.Load(path) is not (Error.Ok or Error.FileNotFound)) throw new IOException();
                int index = FrameRateHelper.FrameRates.IndexOf(fps);
                FrameRateHelper.frame_rate_index = index;
                FrameRateHelper.Apply();
                using var saved = new ConfigFile();
                if (saved.Load(path) != Error.Ok || saved.GetValue("Display", "FrameRateIndex", -1) is not
                    { VariantType: Variant.Type.Int } stored || stored.AsInt64() != index) throw new IOException();
                KeepNative("FrameRateIndex", index);
            }, FrameRateHelper.FrameRates.ToArray(), 60, fps => fps + " FPS");
        if (DisplayServer.GetName() != "headless" && !OS.HasFeature("mobile"))
        {
            b.Switch(0, display, "Fullscreen", "全屏", "可用 F11 随时切换",
                () => GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen,
                v => GetWindow().Mode = v ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed, false, BackendTiming.Session);
            var win = GetWindow();
            int[] SupportedHeights() => win.Mode == Window.ModeEnum.Windowed ? SupportedWindowHeights() : [];

            bool Resize(long? requested, bool persist)
            {
                var size = win.Size;
                if (BackendSettingsBridge.WindowTarget(requested, SupportedHeights(), size.X, size.Y)
                    is not { } target) return false;
                if (persist)
                {
                    SaveField("user://settings.cfg", "Display", "ResolutionHeight", target.Height);
                    KeepNative("ResolutionHeight", target.Height);
                }
                win.Size = new Vector2I(target.Width, target.Height);
                return true;
            }

            // The modern entry owns window sizing. An explicit launch size wins
            // over the saved height, and restoring never rewrites preferences.
            if (!BackendSettingsBridge.ExplicitWindowSize(OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs())
                    .Concat(System.Environment.GetCommandLineArgs())))
            {
                using var settings = new ConfigFile();
                if (settings.Load("user://settings.cfg") == Error.Ok)
                {
                    var raw = settings.GetValue("Display", "ResolutionHeight", -1);
                    if (raw.VariantType == Variant.Type.Int) Resize(raw.AsInt64(), false);
                }
            }
            // Manual resizing and launch overrides can mask a different saved
            // height. A reset must also remove that difference on the next run.
            bool SavedHeightMatches(int height)
            {
                bool Matches(string path)
                {
                    string? raw = PreferenceFile.Read(ProjectSettings.GlobalizePath(path));
                    if (raw == null) return true;
                    using var config = new ConfigFile();
                    if (config.Parse(raw) != Error.Ok) throw new InvalidDataException();
                    if (!config.HasSectionKey("Display", "ResolutionHeight")) return true;
                    var saved = config.GetValue("Display", "ResolutionHeight");
                    return saved.VariantType == Variant.Type.Int && saved.AsInt64() == height;
                }
                string mounted = PlayerSettingPath("next-backend.cfg");
                return Matches("user://settings.cfg") &&
                    (mounted.StartsWith("user://", StringComparison.Ordinal) || Matches(mounted));
            }

            b.DynamicChoice(0, display, "Resolution", "窗口高度", "窗口模式下按显示器支持的尺寸调整",
                    () => GetWindow().Size.Y, height =>
                    {
                        if (!Resize(height, true)) throw new IOException();
                    }, SupportedHeights, () => SupportedHeights().MinBy(n => Math.Abs(720 - n)), n => n + "p",
                    ready: () => SupportedHeights().Length > 0, savedMatches: SavedHeightMatches);
        }
    }

    private void RegisterReadingControls(BackendSettingsBridge b)
    {
        ScrollView.RegisterDrawerControls(b, () => _scroll);
    }
}
