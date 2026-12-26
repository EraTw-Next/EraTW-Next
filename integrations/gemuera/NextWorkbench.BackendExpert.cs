#nullable enable
using System;
using System.Globalization;
using EraTW.Next.GEmuera;
using gEmuera.Diagnostics;
using static EraTW.Next.GEmuera.BackendExpertFields;

public partial class NextWorkbench
{
    private static void RegisterExpert(BackendSettingsBridge b, Func<RuntimeDiagnosticsConfig> log, Func<string?> replayLoss)
    {
        const string limits = "日志限流与采集范围", metrics = "性能采样明细", privacy = "脱敏与保留状态";
        static string State(bool enabled) => enabled ? "已开启" : "已关闭";
        bool Throttled() => log().LoggingEnabled && log().RateLimitEnabled;
        bool Sampling() => log().LoggingEnabled && log().PerformanceSamplingEnabled;
        bool MapTrace() => log().LoggingEnabled && log().DynamicMapDebugEnabled;
        void Number(string section, string key, string title, string note, string unit, int initial,
            Func<RuntimeDiagnosticsConfig, int> read, Func<bool> ready) =>
            b.Choice(4, section == Sample ? metrics : limits, "Expert_" + key, title, note,
                () => read(log()), v => SetLog(key, v.ToString(CultureInfo.InvariantCulture), section),
                Options(section, key), initial, v => v + unit, ready: ready, confirmChange: replayLoss);

        b.Info(4, limits, "ExpertRate", "宿主限流", "日志总开关开启时由宿主强制启用", () => State(Throttled()));
        Number(Rate, "default_per_second", "每秒总量", "超过限额的日志会被丢弃", " 条", 240,
            c => c.RateLimitDefaultPerSecond, Throttled);
        // The router resets default_per_frame after about 50 ms, independent of renderer FPS.
        Number(Rate, "default_per_frame", "短时突发上限", "按宿主约 50 毫秒的时间窗统计", " 条", 64,
            c => c.RateLimitDefaultPerFrame, Throttled);
        Number(Rate, "per_event_per_second", "同类事件上限", "相同事件标识每秒最多记录的条数", " 条", 30,
            c => c.RateLimitPerEventPerSecond, Throttled);
        b.Switch(4, limits, "ExpertDrops", "统计丢弃数量", "只统计限流丢弃的数量",
            () => log().RateLimitRecordDroppedCount,
            v => SetLog("record_dropped_count", v ? "true" : "false", Rate), true, ready: Throttled, confirmChange: replayLoss);
        b.Info(4, limits, "ExpertDropped", "累计丢弃", "本次运行中已计数的丢弃日志",
            () => DiagnosticLogRouter.GetDroppedTotal() + " 条");
        Number(Layout, "mismatch_threshold_px", "布局偏差阈值", "界面布局诊断使用，需允许界面调试日志", " px", 2,
            c => c.UiLayoutMismatchThresholdPx, () => log().LoggingEnabled && log().UiLayoutEnabled);
        Number(Map, "max_lines", "动态地图行数", "限制地图诊断快照，需允许界面调试日志", " 行", 12,
            c => Math.Clamp(c.DynamicMapMaxLines, 1, 64), MapTrace);
        Number(Map, "context_window_ms", "地图跟踪时长", "地图事件发生后继续跟踪的时间", " ms", 5000,
            c => c.DynamicMapContextWindowMs, MapTrace);
        Number(Replay, "max_events", "输入回放容量", "仅在已开启回放时可调，重载日志会重建缓冲", " 条", 240,
            c => Math.Max(16, c.InputReplayMaxEvents), () => log().LoggingEnabled && log().InputReplayEnabled);

        b.Info(4, metrics, "ExpertSampling", "性能采样", "请先在诊断模块中启用性能采样", () => State(Sampling()));
        Number(Sample, "sample_interval_ms", "采样间隔", "两次性能记录之间的最短时间", " ms", 1000,
            c => c.PerformanceSamplingIntervalMs, Sampling);
        void Metric(string key, string name, string detail, Func<RuntimeDiagnosticsConfig, bool> read) =>
            b.Switch(4, metrics, "Expert_" + key, name, detail, () => read(log()),
                v => SetLog(key, v ? "true" : "false", Sample), true, ready: Sampling, confirmChange: replayLoss);
        Metric("include_fps", "帧率", "记录本次采样的帧率", c => c.PerformanceSamplingIncludeFps);
        Metric("include_frame_ms", "帧耗时", "记录平均耗时、最大耗时及已选队列峰值", c => c.PerformanceSamplingIncludeFrameMs);
        Metric("include_ui_queue", "界面队列", "记录等待处理的界面任务", c => c.PerformanceSamplingIncludeUiQueue);
        Metric("include_texture_queue", "纹理队列", "记录等待处理的纹理任务", c => c.PerformanceSamplingIncludeTextureQueue);
        Metric("include_ring_buffer", "日志缓冲", "记录诊断缓冲的使用情况", c => c.PerformanceSamplingIncludeRingBuffer);
        Metric("include_dropped_count", "丢弃计数", "附上限流累计值", c => c.PerformanceSamplingIncludeDroppedCount);
        Metric("include_memory", "内存统计", "记录引擎报告的静态内存用量", c => c.PerformanceSamplingIncludeMemory);

        // The minimal loader enforces redaction and disables automated retention.
        // Never expose a path or let a page reset broaden recorded text or delete files.
        void Status(string id, string name, string note, Func<RuntimeDiagnosticsConfig, string> read) =>
            b.Info(4, privacy, "Expert" + id, name, note, () => read(log()));
        Status("Redaction", "日志脱敏", "仅对支持的字段做截断，内容仍可能敏感",
            c => c.LoggingEnabled ? State(c.RedactionEnabled) : "日志已关闭");
        Status("PathLimit", "路径长度", "过长路径仅保留末尾部分", c => Math.Max(0, c.RedactionMaxPathChars) + " 字");
        Status("ScriptLimit", "脚本文本长度", "脚本追踪中保留的最大字符数", c => Math.Max(0, c.RedactionMaxScriptTextChars) + " 字");
        Status("InputLimit", "输入文本长度", "输入追踪中保留的最大字符数", c => Math.Max(0, c.RedactionMaxUserTextChars) + " 字");
        Status("ReplayText", "回放文本长度", "输入回放单条文本的配置上限", c => Math.Max(0, c.InputReplayMaxTextChars) + " 字");
        Status("MapText", "地图摘要长度", "动态地图单条文本的长度限制", c => Math.Clamp(c.DynamicMapMaxTextChars, 8, 240) + " 字");
        Status("Retention", "自动清理", "设置页不会启动清理或导出", c => State(c.RetentionEnabled));
        Status("Packages", "保留份数", "仅在宿主启用清理时参与计算", c => c.RetentionMaxPackages + " 份");
        Status("RetentionSize", "保留容量", "仅在宿主启用清理时参与计算", c => c.RetentionMaxTotalMb + " MiB");
    }
}
