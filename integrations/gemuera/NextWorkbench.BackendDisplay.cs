#nullable enable
using System;
using System.IO;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;
using HostConfig = MinorShift.Emuera.Config;

public partial class NextWorkbench
{
    private void RegisterNativeDisplay(BackendSettingsBridge b)
    {
        const string display = "显示与性能", native = "原生控制台";
        bool Loaded() => _nativeMain != null && HostConfig.MaxLog > 0;
        b.Choice(0, display, "Fps", "帧率上限", "垂直同步和设备性能会限制实际帧率",
            () => FrameRateHelper.CurrentFrameRate, fps =>
            {
                FrameRateHelper.frame_rate_index = FrameRateHelper.FrameRates.IndexOf(fps);
                FrameRateHelper.Apply();
                KeepNative("FrameRateIndex", FrameRateHelper.frame_rate_index);
            }, FrameRateHelper.FrameRates.ToArray(), 60, fps => fps + " FPS");
        if (DisplayServer.GetName() != "headless" && !OS.HasFeature("mobile"))
        {
            b.Switch(0, display, "Fullscreen", "全屏", "可用 F11 随时切换",
                () => GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen,
                v => GetWindow().Mode = v ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed, false, BackendTiming.Session);
            int[] SupportedHeights()
            {
                ResolutionHelper.RefreshResolutions();
                var win = GetWindow();
                var border = DisplayServer.WindowGetSizeWithDecorations() - win.Size;
                var usable = DisplayServer.ScreenGetUsableRect(win.CurrentScreen).Size - border;
                return BackendSettingsBridge.WindowHeights(ResolutionHelper.resolutions.ToArray(), usable.X,
                    usable.Y, win.Size.X, win.Size.Y);
            }
            b.DynamicChoice(0, display, "Resolution", "窗口高度", "窗口模式下按显示器支持的尺寸调整",
                    () => GetWindow().Size.Y, height =>
                    {
                        int index = ResolutionHelper.resolutions.IndexOf(height);
                        if (index < 0) throw new IOException();
                        ResolutionHelper.resolution_index = index;
                        ResolutionHelper.Apply();
                        KeepNative("ResolutionHeight", height);
                    }, SupportedHeights, () => SupportedHeights().MinBy(n => Math.Abs(720 - n)), n => n + "p",
                    ready: () => GetWindow().Mode == Window.ModeEnum.Windowed &&
                        GetWindow().Size.X > GetWindow().Size.Y && SupportedHeights().Length > 0);
        }
        static string ReadMode()
        {
            using var cfg = new ConfigFile();
            cfg.Load("user://settings.cfg");
            return string.Equals(cfg.GetValue("Display", "ConsoleRenderBackend", "canvas").AsString(),
                "controls", StringComparison.OrdinalIgnoreCase) ? "controls" : "canvas";
        }
        string mode = ReadMode();
        b.Choice(0, native, "Console", "绘制方式", "切换原生控制台的画布与控件绘制",
            () => mode, v =>
            {
                SaveField("user://settings.cfg", "Display", "ConsoleRenderBackend", v);
                mode = v;
                KeepNative("ConsoleRenderBackend", v);
            },
            ["canvas", "controls"], "canvas", s => s == "canvas" ? "画布" : "控件", BackendTiming.Restart);
        // Extended profiles migrate the old default cap (360 on desktop, 240 on mobile) on load.
        int original = OS.HasFeature("mobile") ? 240 : EmueraContent.DefaultMaxVisibleLines;
        int extended = OS.HasFeature("mobile") ? 600 : 1500;
        int[] limits = [120, 240, 360, 600, 1000, 1500, 2000, 2500, 3000];
        b.DynamicChoice(0, native, "VisibleLines", "原生保留行数", "减小时裁去较早的可见行",
            () => EmueraContent.ConfiguredMaxVisibleLines,
            v => { EmueraContent.ConfiguredMaxVisibleLines = v; KeepNative("MaxVisibleLines", v); },
            () => MinorShift.Emuera.Program.Compatibility.UsesExtendedDisplayHistory
                ? limits.Where(n => n != original).ToArray() : limits,
            () => MinorShift.Emuera.Program.Compatibility.UsesExtendedDisplayHistory ? extended : original,
            n => n + " 行", ready: Loaded);
        b.Choice(0, native, "Language", "原生工具语言", "只更改原生工具面板的文字",
            () => MultiLanguage.CurrentLanguage, v => { MultiLanguage.Load(v); KeepNative("Language", v); }, ["default", "zh_cn", "en_us", "jp"], "default",
            lang => lang switch { "zh_cn" => "中文", "en_us" => "英语", "jp" => "日语", _ => "默认" });
        b.Choice(3, native, "QuickWidth", "快捷按钮宽度", "仅作用于原生快捷面板",
            () => QuickButtons.ConfiguredButtonWidth,
            v =>
            {
                QuickButtons.ConfiguredButtonWidth = v;
                EmueraContent.instance?.RefreshQuickButtonSettings();
                KeepNative("QuickButtonWidth", v);
            },
            [48, 60, 75, 90, 105, 120, 150, 180, 220], 90, n => n + " px", ready: Loaded);
        b.Choice(3, native, "QuickFont", "快捷按钮字号", "保留正文自己的字号",
            () => QuickButtons.ConfiguredFontSize,
            v =>
            {
                QuickButtons.ConfiguredFontSize = v;
                EmueraContent.instance?.RefreshQuickButtonSettings();
                KeepNative("QuickButtonFontSize", v);
            },
            Enumerable.Range(8, 25).ToArray(), 12, n => n + " px", ready: Loaded);
        b.Choice(3, native, "Drag", "拖动灵敏度", "同时作用于原生正文和快捷面板",
            () => EmueraContent.ContentDragSensitivity, v => { EmueraContent.ContentDragSensitivity = v; KeepNative("ContentDragSensitivity", v); },
            [.5f, .75f, 1, 1.25f, 1.5f, 1.75f, 2], 2f, n => $"{n:0.##} 倍", ready: Loaded);
        b.Switch(3, native, "Pinch", "双指缩放", "需使用支持多点触控的设备",
            () => EmueraContent.ContentPinchZoomEnabled, v => { EmueraContent.ContentPinchZoomEnabled = v; KeepNative("ContentPinchZoomEnabled", v); }, false, ready: Loaded);
    }

    private void RegisterReadingControls(BackendSettingsBridge b)
    {
        bool Ready() => _readingDialog != null && !EditingPalette && _appearancePath != null;
        void Apply(ReadingPalette palette, BodyTypeface face, bool still)
        {
            if (_appearancePath == null) return;
            var next = new AppearancePreference(palette, _appliedAccent, face, still);
            try { PublishDefaultAppearance(_appearancePath, next); }
            catch (Exception error) when (IsAppearanceFailure(error)) { throw new IOException("外观未保存", error); }
            _savedAppearance = next;
            _appearanceNotice = null;
            (_appliedPalette, _appliedTypeface, _appliedReducedMotion) = (palette, face, still);
            ApplyPalette();
        }
        const string group = "工作台外观";
        b.Choice(0, group, "Palette", "工作台配色", "保留自定义强调色",
            () => _appliedPalette, p => Apply(p, _appliedTypeface, _appliedReducedMotion),
            [WarmPaper, BlueHour], WarmPaper, p => p.Name, ready: Ready);
        b.Choice(0, group, "Typeface", "正文字体", "字库不可用时使用系统回退字体",
            () => _appliedTypeface, f => Apply(_appliedPalette, f, _appliedReducedMotion),
            [BodyTypeface.Sans, BodyTypeface.Serif], BodyTypeface.Sans, f => f == BodyTypeface.Sans ? "黑体" : "宋体", ready: Ready);
        b.Switch(0, group, "Still", "减少动态", "减少立绘动态并关闭换景淡入",
            () => _appliedReducedMotion, v => Apply(_appliedPalette, _appliedTypeface, v), false, ready: Ready);
        ScrollView.RegisterDrawerControls(b, () => _scroll);
    }
}
