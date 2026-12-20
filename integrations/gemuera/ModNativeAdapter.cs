#nullable enable
using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using MinorShift.Emuera;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc;
using MinorShift.Emuera.GameView;

namespace EraTW.Next.GEmuera;

// The VM publishes observations, not capabilities. No token, console or executable delegate crosses threads.
internal static class ModNativeAdapter
{
    internal sealed record Step(string Label, NativeChoice Choice);
    internal sealed record Reading(string Status, string Hint, ImmutableArray<Step> Steps);
    private sealed record Snapshot(NativeFrame Frame, ImmutableDictionary<string, Reading> Values);
    private sealed record Option(string Adapter, int Number, string Name, string Variable, string[] Labels)
    {
        internal string Entry => "GETINFO_DLC_" + Number.ToString(CultureInfo.InvariantCulture);
    }
    private static readonly Option[] Options = [
        new("snake.auto-sweep", 32, "睡前扫地", "AUTO_SWEEP_BEFORE_SLEEP_DIM", ["AUTO_SWEEP_BEFORE_SLEEP_ASK"]),
        new("snake.medicine", 33, "行医", "IS_A_DOCTOR", ["PRACTICING_MEDICINE", "COM452", "COM_ABLE452"]),
        new("snake.magic-233", 34, "魔法 233", "Five_Orgasm_Magic", ["MAGIC_OPTION", "COM233", "COM_ABLE233"]),
        new("snake.self-pregnancy", 28, "自机孕", "SELF_PREGNANCY", ["GET_CHILD"]),
        new("snake.gensokyo-master", 4, "幻想乡之主", "DEBUGGERR", ["IS_DEBUGGERR", "DEBUG_MODE"])
    ];
    private static readonly string[] Menu = ["SHOW_SHOP", "USERSHOP", "OPTION", "OPTION_DLC", "DLCOPTIONPRINT"];
    private static Snapshot? published;

    internal static bool SameWait(NativeFrame? a, NativeFrame b) =>
        a is { Ended: false, Error: null, RequestId: >= 0, DecisionId.Length: > 0 } && !b.Ended && b.Error is null &&
        a.SessionId == b.SessionId && a.LoadEpoch == b.LoadEpoch && a.ContentEpoch == b.ContentEpoch &&
        a.RequestId == b.RequestId && a.Revision == b.Revision && a.ButtonGeneration == b.ButtonGeneration &&
        a.DecisionId == b.DecisionId;

    internal static Reading Read(ModManifest mod, NativeFrame observed)
    {
        var snapshot = Volatile.Read(ref published);
        if (snapshot is null || !SameWait(snapshot.Frame, observed)) return new("状态未验证", "等待原生安全点。", []);
        if (observed.AtBuiltInTitle || observed.FunctionName == "SYSTEM_TITLE")
            return new("状态未验证", "请进入游戏后读取原生存档状态。", []);
        if (mod.Adapter is not { } id || (!mod.Official && id == "snake.gensokyo-master") ||
            !snapshot.Values.TryGetValue(id, out var reading)) return new("底包不可用", "未确认完整的 N01 底包和菜单协议。", []);
        return reading;
    }

    // VM owner only, at the existing input service point, before any early return for an empty Agent mailbox.
    internal static void Capture(EmueraConsole? console)
    {
        if (!NextBridge.IsOwnerThread || !NextBridge.IsRecording || console is null ||
            NextBridge.Latest is not { Ended: false, Error: null, RequestId: >= 0, DecisionId.Length: > 0 } frame ||
            SameWait(Volatile.Read(ref published)?.Frame, frame)) return;
        var values = ImmutableDictionary.CreateBuilder<string, Reading>(StringComparer.Ordinal);
        try
        {
            if (!ReferenceEquals(console, GlobalStatic.Console) || !console.NextAccepts(frame.RequestId) ||
                GlobalStatic.Process?.State is null || NativeKojo.ContentEpoch != frame.ContentEpoch) return;
            if (!frame.AtBuiltInTitle && frame.FunctionName != "SYSTEM_TITLE" && TryMenu(out bool modern))
            {
                var route = Route(frame, modern);
                foreach (var option in Options)
                {
                    try { values[option.Adapter] = Probe(option, frame, modern, route); }
                    catch (Exception) { values[option.Adapter] = new("状态未验证", "当前原生变量无法安全读取。", []); }
                }
            }
        }
        catch (Exception) { values.Clear(); } // A failed optional probe must never interrupt the native wait.
        Volatile.Write(ref published, new Snapshot(frame, values.ToImmutable()));
    }

    private static VariableToken? Variable(string name)
    {
        var ids = GlobalStatic.IdentifierDictionary;
        var token = ids?.GetVariableToken(name, null, false);
        string upper = name.ToUpperInvariant();
        return token is null && upper != name ? ids?.GetVariableToken(upper, null, false) : token;
    }

    private static bool Registered(string name) => GlobalStatic.LabelDictionary?.GetNonEventLabel(name) is not null;

    private static bool UpdatedMenu(VariableToken? table) =>
        table is UserDefinedVariableToken { IsStatic: true, IsSavedata: true, IsInteger: true, Dimension: 2, IsPrivate: false,
            IsCharacterData: false, IsLocal: false, IsReference: false, IsForbid: false, IsCalc: false, IsConst: false } &&
        table.GetLength(0) == 200 && table.GetLength(1) == 10 && Label("UPDATE_DLC_TOGGLE") is not null &&
        Label("SHOW_SHOP_BODY") is not null && Label("HTML_PRINTBUTTONC") is not null &&
        Label("PT01") is not null && Label("COLORMESSAGE") is not null;

    private static bool TryMenu(out bool modern)
    {
        modern = false;
        if (!NativeN01CheckpointIdentity.Loaded() || !Menu.All(name => Label(name) is not null)) return false;
        // Detect registration before validation: a broken new installation is never v17.
        var table = Variable("DLC_Toggle");
        modern = table is not null || Registered("UPDATE_DLC_TOGGLE") || Registered("SHOW_SHOP_BODY") ||
            Options.Any(o => Registered(o.Entry)) || Variable("IFDr") is not null || Variable("DEBUGGER") is not null;
        return Label("GETINFO_DLC") is not null && (!modern || UpdatedMenu(table));
    }

    internal static long? MasterSwitch() => NextBridge.IsOwnerThread && TryMenu(out bool modern)
        ? OptionValue(Options.Single(o => o.Adapter == ModMaster.Id), modern) : null;

    private static long? OptionValue(Option option, bool modern)
    {
        string variable = (modern, option.Number) switch
        {
            (true, 4) => "DEBUGGER", (true, 33) => "IFDr", _ => option.Variable
        };
        string[] required = (modern, option.Number) switch
        {
            (true, 4) => ["DEBUG_MODE"], (true, 33) => ["COM452", "COM_ABLE452"],
            _ => option.Labels
        };
        // Shared and private DIM without an extent both have one cell in N01. IFDr alone has two.
        int size = modern && option.Number == 33 ? 2 : 1;
        if (modern && (Label(option.Entry) is null || (option.Number is 4 or 28 && Label("IFON") is null)) ||
            Variable(variable) is not UserDefinedVariableToken { IsStatic: true, IsSavedata: true, IsInteger: true,
            IsArray1D: true, IsPrivate: false, IsGlobal: false, IsLocal: false, IsCharacterData: false,
            IsCalc: false, IsConst: false, IsReference: false, IsForbid: false } cell || cell.GetLength(0) != size ||
            !required.All(name => Label(name) is not null))
            return null;
        cell.CheckElement([0]);
        return cell.GetIntValue(null, [0]);
    }

    private static Reading Probe(Option option, NativeFrame frame, bool modern,
        (bool Verified, bool Shop, long? Branch, string? Caller) route)
    {
        if (OptionValue(option, modern) is not long value)
            return new("底包不可用", "缺少已链接的功能入口或原生存档变量。", []);
        return Describe(option, value, frame, route.Branch, route.Shop, Config.MaxShopItem,
            modern, route.Caller, origin => route.Verified && Label(origin.Function)?.Position.Filename == origin.File);
    }

    private static FunctionLabelLine? Label(string name)
    {
        var label = GlobalStatic.LabelDictionary?.GetNonEventLabel(name);
        if (label is not { IsError: false, Position: { LineNo: > 0 } pos } || label.LabelName != name ||
            !pos.Filename.StartsWith("N01-", StringComparison.Ordinal) || !pos.Filename.EndsWith(".ir39", StringComparison.Ordinal) ||
            NativeRegion.Resolve(new(pos.Filename, pos.LineNo, name)) is not { Revision.Length: 64 }) return null;
        var first = label.NextLine;
        while (first is GotoLabelLine { IsError: false } && ReferenceEquals(first.ParentLabelLine, label)) first = first.NextLine;
        return first is InstructionLine { IsError: false, Argument: not null } && ReferenceEquals(first.ParentLabelLine, label)
            ? label : null;
    }

    private static (bool Verified, bool Shop, long? Branch, string? Caller) Route(NativeFrame frame, bool modern)
    {
        var state = GlobalStatic.Process.State;
        // SHOW_SHOP returns to a built-in wait. A nested script INPUT is not that wait.
        if (state.SystemState == SystemStateCode.Shop_WaitInput && frame.FunctionName is "" or "SHOW_SHOP" &&
            state.CurrentLine?.ParentLabelLine?.LabelName is null or "SHOW_SHOP")
            return (true, true, null, null);
        if (frame.FunctionName is not ("OPTION" or "OPTION_DLC") &&
            !(modern ? frame.FunctionName == "IFON" || Options.Any(o => o.Entry == frame.FunctionName)
                     : frame.FunctionName == "GETINFO_DLC")) return default;
        if (state.CurrentLine is not InstructionLine { IsError: false } line ||
            !(line.FunctionCode.ToString() == "INPUT" || modern && line.FunctionCode.ToString() == "ONEINPUT") ||
            Label(frame.FunctionName) is not { } label || !ReferenceEquals(line.ParentLabelLine, label) ||
            line.Position.Filename != frame.SourceFile || line.Position.LineNo != frame.SourceLine ||
            label.Position.Filename != frame.SourceFile) return default;
        if (frame.FunctionName == "IFON")
        {
            // The trace switch is optional. Require both the actual adjacent VM frames and the
            // return address to identify the same linked caller, not a caption or a prior click.
            var calls = state.NextRegionCalls;
            if (calls.Count < 2 || !ReferenceEquals(calls[^1].CurrentLabel, label) ||
                calls[^2].CurrentLabel is not { LabelName: "GETINFO_DLC_4" or "GETINFO_DLC_28" } caller ||
                !ReferenceEquals(caller, Label(caller.LabelName)) ||
                calls[^1].ReturnAddress is not { IsError: false, Position.LineNo: > 0 } ret ||
                !ReferenceEquals(ret.ParentLabelLine, caller) || ret.Position.Filename != caller.Position.Filename) return default;
            return (true, false, null, caller.LabelName);
        }
        if (frame.FunctionName != "GETINFO_DLC") return (true, false, null, null);

        // v17: the current private parameter, not RESULT or a previously selected ID.
        if (label.Arg is not { Length: 1 } || label.GetPrivateVariable("NUM") is not
            { IsPrivate: true, IsInteger: true, IsArray1D: true, IsReference: false, IsForbid: false } num ||
            !ReferenceEquals(label.Arg[0].Identifier, num) || num.GetLength(0) != 1) return default;
        num.CheckElement([0]);
        return (true, false, num.GetIntValue(null, [0]), null);
    }

    // The presentation journal recreates choices. DispatchScroll requires its own instance,
    // not the equal VM record. Both lists must still identify the same single button.
    internal static NativeChoice? BindDisplayed(NativeFrame? shown, NativeFrame live, NativeChoice offered)
    {
        if (shown is null || !SameWait(shown, live) || shown.Choices.Length != live.Choices.Length ||
            offered.Source is not { Line: > 0 } || !ReferenceEquals(Unique(live, offered.Value), offered) ||
            Unique(shown, offered.Value) is not { } displayed || displayed != offered ||
            displayed.Source != offered.Source) return null;
        return shown.Choices.IndexOf(displayed) == live.Choices.IndexOf(offered) ? displayed : null;
    }

    internal static NativeChoice? Unique(NativeFrame frame, string value)
    {
        if (frame is not { Ended: false, Error: null, RequestId: >= 0, InputType: "IntValue", TimeoutMs: <= 0,
            AtBuiltInTitle: false, InputActor.Kind: "player", TrialScrollInput: true, DecisionId.Length: > 0 } ||
            frame.Choices.IsDefaultOrEmpty || !NativeDecision.Allows(frame, frame.DecisionId, value) ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted)) return null;
        NativeChoice? found = null;
        foreach (var choice in frame.Choices)
        {
            if (!int.TryParse(choice.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int actual) || actual != wanted) continue;
            if (found is not null || choice.Value != value) return null;
            found = choice;
        }
        return found;
    }

    // Pure projection seam. Only the VM path above may supply evidence to the live UI.
    internal static Reading Project(string adapter, long value, NativeFrame frame, string? sourceFile,
        long? branch, bool shop, int shopLimit, bool modern = false, string? ifOnCaller = null) =>
        Describe(Options.FirstOrDefault(o => o.Adapter == adapter), value, frame, branch, shop, shopLimit,
            modern, ifOnCaller, origin => !string.IsNullOrEmpty(sourceFile) && origin.File == sourceFile);

    private static Reading Describe(Option? option, long value, NativeFrame frame, long? branch, bool shop,
        int shopLimit, bool modern, string? ifOnCaller, Func<NativeSource, bool> verified)
    {
        if (option is null) return new("底包不可用", "未注册的适配。", []);
        if (value < 0 || value > (option.Number == 32 ? 2 : modern && option.Number == 34 ? 3 : 1))
            return new("状态未验证", "原生读数超出已知范围。", []);
        string mode = (option.Number, value) switch
        {
            (_, 0) => "关闭", (32, 1) => "询问", (32, 2) => "静默",
            (34, 1) => "正常", (34, 2) => "EX", (34, 3) => "EX-PANI", _ => "开启"
        };
        string number = option.Number.ToString(CultureInfo.InvariantCulture);
        string path = $"商店 [400] → 选项 [91] → DLC [{number}]";
        var steps = ImmutableArray.CreateBuilder<Step>();
        void Offer(string input, string caption, params string[] functions)
        {
            if (Unique(frame, input) is not { Source: { Line: > 0 } origin } choice ||
                !functions.Contains(origin.Function) || !verified(origin)) return;
            steps.Add(new($"[{input}] {caption}", choice));
        }
        if (shop && frame.FunctionName is "" or "SHOW_SHOP")
        {
            string[] printers = modern ? ["SHOW_SHOP_BODY", "HTML_PRINTBUTTONC"] : ["SHOW_SHOP"];
            if (shopLimit <= 400) Offer("400", "进入选项", printers);
            if (option.Number == 4 && value == 1 && shopLimit <= 666) Offer("666", "单独进入原生调试菜单", printers);
        }
        else if (frame.FunctionName == "OPTION") Offer("91", "进入补丁设置", "OPTION");
        else if (frame.FunctionName == "OPTION_DLC")
        {
            if (!modern) Offer(number, "查看" + option.Name, "DLCOPTIONPRINT");
            else
            {
                Offer(number, "查看" + option.Name, "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
                Offer("1001", "上一页", "OPTION_DLC", "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
                Offer("1002", "下一页", "OPTION_DLC", "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
            }
        }
        else if (modern && frame.FunctionName == "IFON" && option.Number is 4 or 28 && ifOnCaller == option.Entry)
        {
            Offer("0", "确认切换" + option.Name, "IFON");
            Offer("1", "返回", "IFON");
        }
        else if (modern ? frame.FunctionName == option.Entry : frame.FunctionName == "GETINFO_DLC" && branch == option.Number)
        {
            string source = frame.FunctionName;
            if (option.Number is 4 or 28)
            {
                if (!modern)
                {
                    Offer("1", value == 0 ? "确认切换为开启" : "确认切换为关闭", source);
                    Offer("2", "取消切换", source);
                }
            }
            else if (modern && option.Number == 33)
            {
                Offer("0", "切换行医", source);
                Offer("1", "无尽模式", source);
                Offer("9", "返回", source);
            }
            else
            {
                Offer("0", "关闭", source);
                Offer("1", option.Number == 32 ? "询问" : option.Number == 34 && modern ? "正常" : "开启", source);
                if (option.Number == 32) Offer("2", "静默", source);
                if (option.Number == 34)
                {
                    if (modern)
                    {
                        Offer("2", "EX", source);
                        Offer("3", "EX-PANI", source);
                    }
                    Offer(modern ? "4" : "2", "进入原生魔法设置", source);
                    if (modern) Offer("5", "返回", source);
                }
            }
        }
        string hint = steps.Count == 0 ? "当前无可核验按钮，请走原生路径：" + path : path;
        return new(value == 0 ? "未启用" : "已启用", $"{option.Name} · {mode}。{hint}", steps.ToImmutable());
    }
}
