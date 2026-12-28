#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;
using HostLoader = MinorShift.Emuera.GameProc.ErbLoader;

public partial class NextWorkbench
{
    private int DrawerHistoryRows { get; set; } = PlayerHistoryPaging.DefaultSize;

    private void BindBackendSettings()
    {
        var bridge = _modernSlots.Settings();
        // A replacement settings provider need not own the backdrop cache.
        _backdropWorkingSet ??= new BackdropWorkingSet();
        _drawer.BindBackend(bridge, () => _backdropWorkingSet.ReclaimableBytes(_localBackdrop?.Texture),
            () => _backdropWorkingSet.TryClearIdle(_localBackdrop?.Texture));
    }

    private IBackendSettingsBridge CreateBackendSettings()
    {
        var bridge = new BackendSettingsBridge();
        string path = PlayerSettingPath("next-backend.cfg");
        int[] budgets = [16, 32, 64, 128, 256];
        int[] batches = PlayerHistoryPaging.Sizes;
        int image, texture, vsync;
        bool measure;
        using (var profile = new ConfigFile())
        {
            if (profile.Load(path) == Error.Ok && !path.StartsWith("user://", StringComparison.Ordinal))
                RestoreBackendProfile(profile);
            int Read(string name, int initial, int[] allowed)
            {
                var raw = profile.GetValue("frontend", name, initial);
                if (raw.VariantType == Variant.Type.Int && allowed.Contains(raw.AsInt32()) &&
                    raw.AsInt64() == raw.AsInt32()) return raw.AsInt32();
                return initial;
            }
            DrawerHistoryRows = Read("visible_rows", PlayerHistoryPaging.DefaultSize, batches);
            image = Read("image_mib", 64, budgets);
            texture = Read("texture_mib", 64, budgets);
            vsync = Read("vsync", -1, [-1, 0, 1, 2, 3]);
            measure = Read("measure", 0, [0, 1]) == 1;
        }
        _backdropWorkingSet = new BackdropWorkingSet(image << 20, texture << 20);
        string? requested = System.Environment.GetEnvironmentVariable("ERATW_W3_MEASURE");
        _w3MeasurementEnabled = requested == null ? measure : requested == "1";

        bridge.Choice(0, "显示与性能", "HistoryRows", "回顾每批段数", "打开回顾或向上翻阅时分批载入，完整记录仍保留",
            () => DrawerHistoryRows, rows =>
            {
                SaveField(path, "frontend", "visible_rows", rows);
                DrawerHistoryRows = rows;
            }, batches, PlayerHistoryPaging.DefaultSize, n => n + " 段");
        if (DisplayServer.GetName() != "headless" &&
            RenderingServer.GetCurrentRenderingMethod() is "forward_plus" or "mobile")
        {
            if (vsync >= 0) DisplayServer.WindowSetVsyncMode((DisplayServer.VSyncMode)vsync);
            bridge.Choice(0, "显示与性能", "Vsync", "垂直同步", "驱动不支持时回退，显示实际模式",
                () => (int)DisplayServer.WindowGetVsyncMode(), value =>
                {
                    DisplayServer.WindowSetVsyncMode((DisplayServer.VSyncMode)value);
                    SaveField(path, "frontend", "vsync", (int)DisplayServer.WindowGetVsyncMode());
                }, [0, 1, 2, 3], 1, VsyncName);
        }
        else bridge.Info(0, "显示与性能", "Vsync", "垂直同步", "当前渲染后端决定可用模式",
            () => DisplayServer.GetName() == "headless" ? "无显示器" : VsyncName((int)DisplayServer.WindowGetVsyncMode()));

        RegisterNativeDisplay(bridge);
        RegisterReadingControls(bridge);
        RegisterSoundControls(bridge);
        bridge.Choice(4, "缓存预算", "ImageCache", "背景图像缓存", "CPU 解码后的背景图像上限",
            () => image, v => { SaveField(path, "frontend", "image_mib", v); image = v; }, budgets, 64,
            n => n + " MiB", BackendTiming.Restart);
        bridge.Choice(4, "缓存预算", "TextureCache", "背景纹理缓存", "仅限制可复用的背景纹理",
            () => texture, v => { SaveField(path, "frontend", "texture_mib", v); texture = v; }, budgets, 64,
            n => n + " MiB", BackendTiming.Restart);
        bridge.Info(4, "缓存预算", "ColdBlocks", "口上包冷块", "包读取器的固定预算", () =>
            HostLoader.BinaryIdentity is null ? "未挂载" : "8 MiB");
        bridge.Info(4, "缓存预算", "PatternCache", "正则缓存", "运行时可保留的表达式数量",
            () => RegexRuntime.Cache.Snapshot().Capacity + " 项");
        if (requested == null)
            bridge.Switch(4, "性能观测", "Measure", "宿主帧采样", "退出时输出性能统计，不记录正文",
                () => measure, v => { SaveField(path, "frontend", "measure", v ? 1 : 0); measure = v; }, false, BackendTiming.Restart);
        else bridge.Info(4, "性能观测", "Measure", "宿主帧采样", "启动环境已指定", () => OnOff(_w3MeasurementEnabled));
        RegisterCompatibility(bridge);
        RegisterLogging(bridge);
        return bridge;
    }

    private static string VsyncName(int mode) => mode switch { 0 => "关闭", 1 => "开启", 2 => "自适应", _ => "邮箱" };
    private static string OnOff(bool value) => value ? "已开启" : "已关闭";
}
