#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EraTW.Next.GEmuera;
using gEmuera.Diagnostics;
using Godot;
using File = System.IO.File;

public partial class NextWorkbench
{
    private static void RegisterLogging(BackendSettingsBridge b)
    {
        const string group = "宿主日志";
        var initial = RuntimeDiagnosticsConfigLoader.Load().Config;
        RuntimeDiagnosticsConfig Log() => GenericUtils.GetRuntimeDiagnosticsConfig() ?? initial;
        var policy = new DrawerLogPolicy(Log);
        bool Enabled() => Log().LoggingEnabled;
        static string Bool(bool on) => on ? "true" : "false";
        static string Level(string value) => value switch
        {
            "none" => "关闭", "error" => "错误", "warn" => "警告", "info" => "信息", "debug" => "调试", _ => value
        };
        var pending = new Dictionary<(string Section, string Key), string>();
        string SavedDiagnostics()
        {
            string saved = policy.SavedList();
            if (pending.Count == 0) return saved;
            string warning = "关闭未保存，下次可能恢复：" + string.Join("、", pending.Values);
            return saved == "无" ? warning : warning + "。另已保存：" + saved;
        }

        void LogSwitch(string section, string id, string key, string title, string note, Func<bool> read,
            bool initial, Func<string?> confirm, Func<string?>? label = null, Func<string?>? locked = null,
            Func<bool>? ready = null, bool reset = true, string block = "logging")
        {
            var field = (block, key);
            bool Retry() => pending.ContainsKey(field);
            void Apply(bool value)
            {
                if (Retry() && !read())
                {
                    // The live profile is already off. Do not reload the logger
                    // or clear a replay buffer just to retry the mounted copy.
                    KeepNative(key, "false", block);
                }
                else
                {
                    SetLog(key, Bool(value), block, () => pending[field] =
                        block == "logging.categories" ? title + "分类" : title);
                }
                pending.Remove(field);
            }
            b.Switch(4, section, id, title, note, () => Retry() || read(), Apply, initial,
                ready: () => Retry() || ready == null || ready(), reset: reset,
                confirmChange: () => Retry() ? $"重试保存「{title}」关闭状态？未保存时下次启动可能恢复。" : confirm(),
                lockedReason: () => Retry() ? null : locked?.Invoke(),
                stateLabel: () => Retry() ? "重试关闭" : label?.Invoke());
        }

        LogSwitch(group, "Logging", "enabled", "日志与诊断", "控制宿主日志，不影响游戏回顾",
            Enabled, true, policy.ConfirmMaster, reset: false);
        b.Choice(4, group, "Level", "记录级别", "按严重程度筛选",
            policy.EffectiveLevel, v => SetLog("level", $"\"{v}\""),
            ["none", "error", "warn", "info", "debug"], "warn", Level, ready: Enabled,
            confirmChange: () => policy.ConfirmLevel(false), lockedReason: () => policy.Locked("level"));

        void Toggle(string section, string id, string key, string title, string note, Func<RuntimeDiagnosticsConfig, bool> read)
        {
            bool State() => policy.State(key, read);
            LogSwitch(section, id, key, title, note, State, false, () => policy.Confirm(key, State()),
                () => policy.Paused(key), () => policy.Locked(key));
        }

        Toggle(group, "FileSink", "file_sink", "写入日志文件", "在用户目录记录运行信息，可能包含游戏内容",
            c => c.FileSinkEnabled);
        b.Choice(4, group, "FileLevel", "文件记录级别", "仅影响写入文件的日志",
            () => RuntimeDiagnosticsConfig.ParseLogLevel(Log().FileSinkLevel).ToString().ToLowerInvariant(), v => SetLog("file_sink_level", $"\"{v}\""),
            ["none", "error", "warn", "info", "debug"], "info", Level, ready: Enabled, confirmChange: () => policy.ConfirmLevel(true));
        Toggle(group, "Mirror", "mirror_to_godot", "镜像到控制台", "把非错误日志同步到 Godot",
            _ => policy.EffectiveMirror());
        b.Choice(4, group, "LogRing", "日志缓冲上限", "仅限制内存中的诊断记录条数",
            () => Log().LoggingDiagnosticRingCapacity, v => SetLog("diagnostic_ring_capacity", v.ToString(CultureInfo.InvariantCulture)),
            [256, 500, 1000, 2000, 4000], 1000, n => n + " 条", BackendTiming.Restart, Enabled, confirmChange: policy.ReplayLoss);
        b.Choice(4, group, "LogChars", "单条日志长度", "超长消息截断显示",
            () => Log().LoggingMaxMessageChars, v => SetLog("max_message_chars", v.ToString(CultureInfo.InvariantCulture)),
            [512, 1024, 2048, 4096, 8192], 8192, n => n + " 字", ready: Enabled, confirmChange: policy.ConfirmTextLimit);
        b.Info(4, "记录与隐私", "SavedDiagnostics", "已保存的敏感项", "关闭日志会暂停记录，点击已暂停的项目可取消保存", SavedDiagnostics);

        void Module(string name, string title, string note, Func<RuntimeDiagnosticsConfig, bool> read) =>
            Toggle("诊断模块", "Trace_" + name, name, title, note, read);
        Module("performance", "性能采样", "帧率、资源与队列活动", c => c.PerformanceSamplingEnabled);
        Module("touch", "触控手势", "追踪拖动、惯性与缩放", c => c.TouchEnabled);
        Module("input", "原生输入", "记录输入提交与消费过程", c => c.InputDebugEnabled);
        Module("image", "图像绘制", "追踪图片与精灵", c => c.ImageDebugEnabled);
        Module("ui_layout", "界面布局", "检查控件实际位置", c => c.UiLayoutEnabled);
        Module("dynamic_map", "动态地图", "记录地图绘制信息", c => c.DynamicMapDebugEnabled);
        Module("resource", "资源读取", "追踪资源加载过程", c => c.ResourceDebugEnabled);
        Module("load_save", "读档与存档", "记录读写过程，不更改存档", c => c.LoadDebugEnabled || c.SaveDebugEnabled);
        Module("statement_recognition", "语句识别", "追踪原生脚本语句", c => c.StatementRecognitionEnabled);
        Module("input_replay", "输入回放记录", "缓存在本机，可能包含输入内容", c => c.InputReplayEnabled);
        Module("diagnostic_package", "允许诊断打包", "仅设置宿主授权，本页不会导出文件", c => c.DiagnosticPackageEnabled);
        if (OS.GetName() == "Android")
            Module("android_storage", "存储诊断", "记录 Android 文件访问状态", c => c.AndroidStorageEnabled);

        void Category(string name, string title, Func<RuntimeDiagnosticsConfig.CategorySwitches, bool> read, bool initial = false)
        {
            bool Paused() => policy.PausedCategory(name);
            bool State() => Paused() || read(Log().Categories);
            LogSwitch("日志分类", "Log_" + name, name, title, "筛选该类别的宿主日志", State, initial,
                () => policy.ConfirmCategory(name, State()), () => Paused() ? "已暂停" : null,
                ready: () => Enabled() || Paused(), block: "logging.categories");
        }
        Category("general", "通用", c => c.General, true);
        Category("sprite", "精灵", c => c.Sprite);
        Category("audio", "音频", c => c.Audio);
        Category("input", "输入", c => c.Input);
        Category("script", "脚本", c => c.Script);
        Category("ui", "界面", c => c.UI);
        Category("file_system", "文件系统", c => c.FileSystem);
        Category("load", "读取", c => c.Load);
        Category("save", "写入", c => c.Save);
        Category("config", "配置", c => c.Config, true);
        RegisterExpert(b, Log, policy.ReplayLoss);
    }

    private static void SetLog(string key, string literal, string section = "logging", Action? revokeFailed = null)
    {
        // Revoking a paused choice cannot affect active logging. Persist the
        // revocation first so a refused mount leaves the retry control visible.
        bool paused = literal == "false" && key != "enabled" &&
            GenericUtils.GetRuntimeDiagnosticsConfig() is { LoggingEnabled: false };
        WriteLogFields([(section, key, literal)], paused ? () => KeepNative(key, literal, section) : null);
        if (paused) return;
        try { KeepNative(key, literal, section); }
        catch (Exception error) when (literal == "false" &&
            error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            revokeFailed?.Invoke();
            throw;
        }
    }

    private static string LogSource(RuntimeDiagnosticsConfigLoader.LoadResult loaded) =>
        !loaded.FileFound ? RuntimeDiagnosticsConfigWriter.BuildToml(loaded.Config) :
            loaded.LoadedFrom.Contains("://", StringComparison.Ordinal)
                ? Godot.FileAccess.GetFileAsString(loaded.LoadedFrom) : File.ReadAllText(loaded.LoadedFrom);

    private static void WriteLogFields(IEnumerable<(string Section, string Key, string Value)> fields,
        Action? beforePublish = null)
    {
        // BuildToml intentionally flattens expert settings. Patch only the selected scalar,
        // then let the host validate and reload its own user profile.
        var loaded = RuntimeDiagnosticsConfigLoader.Load();
        if (loaded.FileFound && !string.IsNullOrEmpty(loaded.ErrorMessage)) throw new InvalidDataException();
        string path = ProjectSettings.GlobalizePath(RuntimeDiagnosticsConfigWriter.UserConfigPath);
        if (new FileInfo(path).LinkTarget != null || File.Exists(path) &&
            loaded.LoadedFrom != RuntimeDiagnosticsConfigWriter.UserConfigPath) throw new InvalidDataException();
        string output = LogSource(loaded);
        foreach (var (section, key, literal) in fields)
        {
            if (!BackendLogField.Accepts(section, key, literal)) throw new InvalidDataException();
            output = BackendLogField.Edit(output, section, key, literal);
        }
        var parsed = RuntimeTomlParser.Parse(output);
        foreach (var (section, key, literal) in fields)
            if (parsed.HasErrors || !parsed.Sections.TryGetValue(section, out var block) ||
                !block.TryGetValue(key, out var value) || value != literal.Trim('"')) throw new InvalidDataException();
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(pending, output);
            beforePublish?.Invoke();
            File.Move(pending, path, true);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
        if (!GenericUtils.ReloadRuntimeDiagnosticsConfig(out _)) throw new IOException();
    }
}
