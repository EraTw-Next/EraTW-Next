#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;
using HostConfig = MinorShift.Emuera.Config;
using HostProgram = MinorShift.Emuera.Program;

public partial class NextWorkbench
{
    private void RegisterCompatibility(BackendSettingsBridge b)
    {
        const string group = "引擎与兼容性";
        static bool Ready() => HostProgram.CurrentCompatibilityPlan != null && HostConfig.MaxLog > 0;
        b.Info(4, group, "Renderer", "渲染驱动", "引擎实际选用的图形接口",
            () => DisplayServer.GetName() == "headless" ? "无显示器" : RenderingServer.GetCurrentRenderingDriverName());
        b.Info(4, group, "Profile", "兼容配置", "由启动入口选择，与检查点身份关联",
            () => Ready() ? HostProgram.CoreProfile.ToString() : "未初始化");
        b.Info(4, group, "EngineLog", "脚本历史上限", "独立于正文显示行数和诊断日志",
            () => Ready() ? HostConfig.MaxLog + " 行" : "未初始化");
        b.Info(4, group, "Random", "随机数实现", "与检查点中的随机状态绑定",
            () => !Ready() ? "未初始化" : HostConfig.UseNewRandom ? "新版" : "传统");
        b.Info(4, "口上与演出", "Kojo", "多作者默认选择", "请在游戏内的口上选择菜单里查看或更改",
            () => _shown is { Ended: false, FunctionName: "QOL_KOJO_SELECTION" } ? "选择菜单中" :
                _shown is { Ended: false } ? "由游戏管理" : "未进入游戏", BackendTiming.SaveBound);
        b.Info(4, "口上与演出", "KojoStatus", "口上观测", "当前会话是否提供演出来源",
            () => _shown?.Kojo is { Error: not null } ? "不可用" : LiveRolesAvailable ? "已接入" : "未接入");
        // These flags change interpretation or persistence. Their authority is the
        // native profile, never a player-facing frontend preference.
        void Flag(string id, string name, Func<bool> value) =>
            b.Info(4, "脚本兼容", id, name, "由当前核心配置指定",
                () => Ready() ? OnOff(value()) : "未初始化");
        Flag("CompatRand", "RAND 兼容", () => HostConfig.CompatiRAND);
        Flag("Scope", "局部变量指令", () => HostConfig.UseScopedVariableInstruction);
        Flag("ErrorLine", "报错行号兼容", () => HostConfig.CompatiErrorLine);
        Flag("CallName", "CALLNAME 兼容", () => HostConfig.CompatiCALLNAME);
        Flag("Linefeed", "旧版换行", () => HostConfig.CompatiLinefeedAs1739);
        Flag("AutoConvert", "实参自动转换", () => HostConfig.CompatiFuncArgAutoConvert);
        Flag("Optional", "允许省略实参", () => HostConfig.CompatiFuncArgOptional);
        Flag("CallEvent", "事件调用兼容", () => HostConfig.CompatiCallEvent);
        Flag("SPChara", "特殊角色兼容", () => HostConfig.CompatiSPChara);
        Flag("ICFunction", "函数忽略大小写", () => HostConfig.ICFunction);
        Flag("ICVariable", "变量忽略大小写", () => HostConfig.ICVariable);
        Flag("FullSpace", "允许全角空格", () => HostConfig.SystemAllowFullSpace);
        Flag("Lazy", "延迟加载", () => HostConfig.UseLazyLoading);
        Flag("AllowOverload", "允许函数重载", () => HostConfig.AllowFunctionOverloading);
        Flag("DebugCommand", "调试指令", () => HostConfig.UseDebugCommand);
        Flag("AutoSave", "自动存档", () => HostConfig.AutoSave);
        Flag("Binary", "二进制存档", () => HostConfig.SystemSaveInBinary);
        Flag("Zip", "存档压缩", () => HostConfig.ZipSaveData);
    }
}
