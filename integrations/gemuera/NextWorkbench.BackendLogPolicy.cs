#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using gEmuera.Diagnostics;

public partial class NextWorkbench
{
    // The minimal loader clears disabled modules and may override the active model.
    // Read both layers. Never infer a saved preference from an in-memory override.
    private sealed class DrawerLogPolicy(Func<RuntimeDiagnosticsConfig> current)
    {
        private RuntimeDiagnosticsConfig? _snapshot;
        private Dictionary<string, Dictionary<string, string>> _sections = new();
        private RuntimeDiagnosticsConfig Config => current();
        private bool Enabled => Config.LoggingEnabled;

        private bool Saved(string key, bool category = false)
        {
            var config = Config;
            if (_snapshot != config)
            {
                try
                {
                    var source = RuntimeDiagnosticsConfigLoader.Load();
                    _sections = RuntimeTomlParser.Parse(LogSource(source)).Sections;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _sections.Clear();
                }
                _snapshot = config;
            }
            bool? Read(string section, string field) =>
                _sections.TryGetValue(section, out var values) && values.TryGetValue(field, out string? literal) &&
                bool.TryParse(literal, out bool result) ? result : null;
            if (category) return Read("logging.categories", key) == true;
            if (key == "file_sink") return Read("logging", key) ?? Config.FileSinkEnabled;
            if (key == "performance") return Read("logging", key) ?? Read("", key) ??
                Read("logging", "performance_sampling") ?? Read("", "performance_sampling") ?? false;
            return Read("logging", key) ?? Read("", key) ??
                (key == "mirror_to_godot" && (Read("logging", "mirror_non_error_to_godot") ??
                    Read("", "mirror_non_error_to_godot") ?? false));
        }

        public string SavedList()
        {
            var names = new List<string>();
            if (Saved("file_sink")) names.Add("日志文件");
            if (Saved("input_replay")) names.Add("输入回放");
            if (Saved("input")) names.Add("原生输入");
            if (Saved("input", category: true)) names.Add("输入分类");
            if (Saved("script", category: true)) names.Add("脚本分类");
            if (Saved("statement_recognition")) names.Add("语句识别");
            if (Saved("mirror_to_godot")) names.Add("控制台镜像");
            if (Saved("diagnostic_package")) names.Add("诊断打包授权");
            return names.Count == 0 ? "无" : string.Join("、", names);
        }

        public string EffectiveLevel() => Config.GetRuntimeLogLevel().ToString().ToLowerInvariant();
        public bool EffectiveMirror() => Config.GetActiveDebugModel() is { Enabled: true } model
            ? model.MirrorToGodot : Config.LoggingMirrorNonErrorToGodot;

        // Only these modules call EnsureQuickDebugModel. Resource also enables image tracing.
        private static bool ForcesDebug(string key) => key is "touch" or "input" or "image" or "ui_layout"
            or "dynamic_map" or "resource" or "load_save";

        private string? Driver()
        {
            var c = Config;
            if (c.ResourceDebugEnabled) return "资源读取";
            if (c.InputDebugEnabled) return "原生输入";
            if (c.TouchEnabled) return "触控手势";
            if (c.ImageDebugEnabled) return "图像绘制";
            if (c.UiLayoutEnabled) return "界面布局";
            if (c.DynamicMapDebugEnabled) return "动态地图";
            if (c.LoadDebugEnabled || c.SaveDebugEnabled) return "读档与存档";
            return null;
        }

        public string? Locked(string key)
        {
            if (!Enabled) return Saved(key) ? null : "请先开启宿主日志";
            if (key == "image" && Config.ResourceDebugEnabled)
                return "资源读取已启用图像绘制，请先关闭资源读取";
            if (key is "level" or "mirror_to_godot" && Driver() is { } driver)
                return key == "level" ? $"受「{driver}」等诊断模块控制，实际为调试" :
                    $"受「{driver}」等诊断模块控制，关闭相关模块后恢复保存值";
            return null;
        }

        public bool State(string key, Func<RuntimeDiagnosticsConfig, bool> read) => Enabled ? read(Config) : Saved(key);
        public string? Paused(string key) => !Enabled && Saved(key) ? "已暂停" : null;

        public string? ReplayLoss() => Enabled && Config.InputReplayEnabled
            ? "重载日志会清空当前输入回放缓冲。" : null;

        public bool PausedCategory(string key) =>
            !Enabled && key is "input" or "script" && Saved(key, category: true);

        public string? ConfirmCategory(string key, bool active)
        {
            if (PausedCategory(key)) return "取消保存此分类？宿主日志将保持关闭，已有日志文件不会删除。";
            if (!active && key is "input" or "script")
                return "该类日志可能含输入信息或游戏文本，请检查文件与控制台的记录设置。" + ReplayLoss();
            return ReplayLoss();
        }

        public string? ConfirmTextLimit() => Config.LoggingMaxMessageChars < 8192
            ? "调高长度上限可能保留更多游戏和输入文本。" + ReplayLoss() : ReplayLoss();

        public string? ConfirmLevel(bool file)
        {
            bool disabled = file ? Config.FileSinkEnabled &&
                RuntimeDiagnosticsConfig.ParseLogLevel(Config.FileSinkLevel) == EmueraLogLevel.None :
                Config.GetRuntimeLogLevel() == EmueraLogLevel.None;
            if (!disabled) return ReplayLoss();
            return (file ? "将恢复文件中的日志记录。" : "将恢复该级别的日志记录。") + ReplayLoss();
        }

        public string? ConfirmMaster()
        {
            if (Enabled) return ReplayLoss();
            // An external edit may change dormant flags while the
            // confirmation is open. Refresh the payload before prompting and committing.
            _snapshot = null;
            string saved = SavedList();
            string prompt = saved == "无" ? "开启宿主日志并恢复原有的诊断配置？" :
                $"将恢复已保存的设置，包括{saved}。记录可能含游戏内容和输入信息。";
            if (Saved("touch") || Saved("input") || Saved("image") || Saved("ui_layout") ||
                Saved("dynamic_map") || Saved("resource") || Saved("load_save"))
                prompt += "诊断模块会强制使用调试级别并接管镜像。";
            return prompt;
        }

        public string? Confirm(string key, bool active)
        {
            if (!Enabled) return Saved(key) ? "仅取消这一项已保存的设置，宿主日志仍保持关闭。" : null;
            string warning = active ? "" : key switch
            {
                "input_replay" => "输入回放会记录部分输入内容和操作轨迹。",
                "input" => "原生输入日志可能包含输入内容。",
                "statement_recognition" => "语句识别日志可能包含游戏脚本文本。",
                "load_save" => "读写诊断可能记录本机文件信息。",
                "dynamic_map" => "地图诊断可能包含当前地点与场景信息。",
                "file_sink" => "将在本机写入日志文件，可能包含游戏和输入内容。",
                "mirror_to_godot" => "将向控制台输出日志，可能包含游戏和输入内容。",
                "diagnostic_package" => "允许宿主打包可能含游戏和输入信息的诊断记录。",
                _ => ""
            };
            if (!active && key == "resource") warning += "资源读取会同时启用图像绘制诊断。";
            if (!active && ForcesDebug(key) && Driver() == null)
                warning += "此模块将强制使用调试级别并接管控制台镜像。";
            if (active && ForcesDebug(key) && Saved("mirror_to_godot") && !EffectiveMirror())
                warning += "关闭最后一个相关模块会恢复已保存的控制台镜像。";
            return warning.Length == 0 ? ReplayLoss() : warning + ReplayLoss();
        }
    }
}
