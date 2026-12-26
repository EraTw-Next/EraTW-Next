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
    }

    private void RegisterReadingControls(BackendSettingsBridge b)
    {
        ScrollView.RegisterDrawerControls(b, () => _scroll);
    }
}
