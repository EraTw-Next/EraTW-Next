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
using Control = EraTW.Next.GEmuera.ModPresetCatalog.Control;

namespace EraTW.Next.GEmuera;

// The VM publishes observations, not capabilities. No token, console or executable delegate crosses threads.
internal static class ModNativeAdapter
{
    internal sealed record Step(string Label, NativeChoice Choice);
    internal sealed record Reading(string Status, string Hint, ImmutableArray<Step> Steps);
    private sealed record Snapshot(NativeFrame Frame, ImmutableDictionary<string, Reading> Values);
    private sealed record Option(string Adapter, int Number, string Name, string Variable, string[] Labels,
        ModPresetCatalog.Row? Preset = null)
    {
        internal string Entry { get; } = "GETINFO_DLC_" + Number.ToString(CultureInfo.InvariantCulture);
        internal bool UsesIfOn => Preset is null ? Number is 4 or 28 : Preset.Modern == Control.IfOn;
    }
    private static readonly Option[] Options = [
        new("snake.auto-sweep", 32, "睡前扫地", "AUTO_SWEEP_BEFORE_SLEEP_DIM", ["AUTO_SWEEP_BEFORE_SLEEP_ASK"]),
        new("snake.medicine", 33, "行医", "IS_A_DOCTOR", ["PRACTICING_MEDICINE", "COM452", "COM_ABLE452"]),
        new("snake.magic-233", 34, "魔法 233", "Five_Orgasm_Magic", ["MAGIC_OPTION", "COM233", "COM_ABLE233"]),
        new("snake.self-pregnancy", 28, "自机孕", "SELF_PREGNANCY", ["GET_CHILD"]),
        new("snake.gensokyo-master", 4, "幻想乡之主", "DEBUGGERR", ["IS_DEBUGGERR", "DEBUG_MODE"]),
        .. ModPresetCatalog.All.Select(row => new Option(row.Id, row.Number, row.Name, row.Variable, row.Labels, row))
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
            ((!mod.Official || mod.Id != id) && ModPresetCatalog.All.Any(row => row.Id == id)) ||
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
                // Outside GETINFO_DLC inspect the linked signature, never an inactive private cell.
                bool presetMenu = modern || LegacySignature();
                foreach (var option in Options)
                {
                    if (option.Preset is { } row && (!presetMenu || row.At(modern) == Control.Absent)) continue;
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

    private static bool LegacySignature() => Label("GETINFO_DLC") is { Arg.Length: 1 } entry &&
        entry.Arg[0].Identifier is { IsPrivate: true, IsInteger: true, IsArray1D: true, IsReference: false } arg &&
        ReferenceEquals(entry.GetPrivateVariable("NUM"), arg);

    internal static bool LegacyReady() => NextBridge.IsOwnerThread && TryMenu(out bool modern) && !modern && LegacySignature();

    internal static long? MasterSwitch() => NextBridge.IsOwnerThread && TryMenu(out bool modern)
        ? OptionValue(Options.Single(o => o.Adapter == ModMaster.Id), modern) : null;

    private static UserDefinedVariableToken? Saved(string name, int size = 1, int width = 0, bool text = false)
    {
        if (Variable(name) is not UserDefinedVariableToken { IsStatic: true, IsSavedata: true,
            IsPrivate: false, IsGlobal: false, IsLocal: false, IsCharacterData: false,
            IsCalc: false, IsConst: false, IsReference: false, IsForbid: false } cell ||
            !(text ? cell.IsString : cell.IsInteger) ||
            !(width == 0 ? cell.IsArray1D : cell.IsArray2D && cell.GetLength(1) == width) ||
            cell.GetLength(0) != size) return null;
        return cell;
    }

    private static long? SavedValue(string name, int size = 1, int index = 0)
    {
        if (Saved(name, size) is not { } cell) return null;
        cell.CheckElement([index]);
        return cell.GetIntValue(null, [index]);
    }

    private static long? OptionValue(Option option, bool modern)
    {
        if (option.Preset?.At(modern) == Control.Absent || modern && (Label(option.Entry) is null ||
            (option.UsesIfOn || option.Number == 68) && Label("IFON") is null)) return null;
        string[] required = (modern, option.Number) switch
        {
            (true, 4) => ["DEBUG_MODE"], (true, 33) => ["COM452", "COM_ABLE452"],
            (true, 6) => ["CONDITION_面識BONUS"], (true, 24) => ["EJAC_CHECK"],
            _ => option.Labels
        };
        if (!required.All(name => Label(name) is not null)) return null;
        if (option.Preset is { } row) return PresetValue(row, modern);
        return (modern, option.Number) switch
        {
            (true, 4) => SavedValue("DEBUGGER"), (true, 33) => SavedValue("IFDr", 2),
            _ => SavedValue(option.Variable)
        };
    }

    // The menu mirror is not a source of state. Reject incomplete dependencies before projecting
    // any action, including the navigation button for a reused DLC number.
    private static long? PresetValue(ModPresetCatalog.Row row, bool modern)
    {
        int number = row.Number;
        if (modern)
        {
            if (row.Modern == Control.Modes && Label("VALSETF") is null ||
                number is 6 or 23 or 30 or 31 or 38 or 53 or 54 or 63 or 69 or 70 or 71 &&
                Label("OPTION_PRINT_DLC_" + number.ToString(CultureInfo.InvariantCulture)) is null) return null;
        }

        if (modern && number == 54)
        {
            // Target-specific TALENT, not a mirror flag. Never manufacture a global on/off value.
            long target = GlobalStatic.VEvaluator.TARGET;
            if (target < 0 || GlobalStatic.VariableData?.CharacterList.Count is not int count || target >= count) return null;
            return NativeRegion.ReadValue("TALENT", target, 312) as long?;
        }
        if (modern && number == 23)
            return Label("EJBUP") is not null && Label("STBUP") is not null ? SavedValue("BUp", 10, 9) : null;
        if (SavedValue(row.Variable) is not long value) return null;
        int characters = modern ? 300 : 200;
        switch (number)
        {
            case 2 when Saved("SUMIPROTECT") is null:
            case 3 when modern && (Label("QOL_FORCESET_REGION_WEATHER_SYSTEM") is null ||
                Label("QOL_FORCESET_REGION_RAINBOW_SYSTEM") is null || Label("QOL_FORCESET_REGION_WIND_VE_SYSTEM") is null):
            case 14 when Saved("PANGCISTAUS", 2, characters) is null:
            case 15 when Saved("MEETTIME", 3, characters) is null || Saved("COUNT_FOR_FAVOR_AND_TRUST") is null ||
                Saved("COUNT_FOR_STAUS") is null:
            case 22 when !modern && (SavedValue("ANIMATERECOLOREDMAPS") is not >= 0 || SavedValue("AllowMove") is not (0 or 1)):
            case 23 when Saved("HEALTH_DEVELOP") is null || Saved("STAIN_DEVELOP") is null ||
                Saved("SPERM_DEVELOP") is null || Saved("TSP_DEVELOP") is null:
            case 24 when SavedValue("SHOOTINGSTAR_NUM") is not long scale || value == 1 && scale < 1:
            case 41 when !HasEndConsumer():
            case 44 when SavedValue("RATE_OF_PREGNANCY_ACCELERATION") is not (>= 0 and <= 998) ||
                SavedValue("RATE_OF_CHILD_RAISING_ACCELERATION") is not (>= 0 and <= 997):
            case 48 when Saved("射影机") is null:
            case 52 when Saved("自机立绘显示") is null:
            case 66 when Saved("Setting_FLAG", 100) is null:
            case 68 when Saved("背景展示开关") is null:
                return null;
            case 53:
                if (Saved("WPf", 3, text: true) is not { } preferences) return null;
                if (value == 1 && string.IsNullOrEmpty(preferences.GetStrValue(null, [0])) &&
                    string.IsNullOrEmpty(preferences.GetStrValue(null, [1]))) return null;
                break;
            case 63:
                if (value is not (0 or 1) || SavedValue("悟性系统开关") is not long aptitude ||
                    aptitude is not (0 or 1)) return null;
                return value | (aptitude << 1);
            case 69:
                // This menu has no master flag. Report only the named, independently consumed switches.
                if (value is not (0 or 1)) return null;
                for (int i = 1; i < ModPresetCatalog.Life.Length; i++)
                {
                    var part = SavedValue("生活系统_" + ModPresetCatalog.Life[i]);
                    if (part is not (0 or 1)) return null;
                    value |= part.Value << i;
                }
                break;
        }
        return value;
    }

    private static Reading Probe(Option option, NativeFrame frame, bool modern,
        (bool Verified, bool Shop, long? Branch, string? Caller) route)
    {
        if (OptionValue(option, modern) is not long value)
            return new("底包不可用", "缺少已链接的功能入口或原生存档变量。", []);
        return Describe(option, value, frame, route.Branch, route.Shop, Config.MaxShopItem,
            modern, route.Caller, origin => route.Verified && Label(origin.Function)?.Position.Filename == origin.File);
    }

    // The #41 guard is inside the EVENTEND that shares a source with its consumer, not a
    // non-event label. A different registered EVENTEND is not evidence for this setting.
    private static bool HasEndConsumer() => Label("ONANISM") is { } action &&
        GlobalStatic.LabelDictionary?.GetEventLabels("EVENTEND")?.Any(group => group.Any(candidate =>
            Linked("EVENTEND", candidate)?.Position.Filename == action.Position.Filename)) == true;

    private static FunctionLabelLine? Label(string name) =>
        Linked(name, GlobalStatic.LabelDictionary?.GetNonEventLabel(name));

    private static FunctionLabelLine? Linked(string name, FunctionLabelLine? label)
    {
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
                calls[^2].CurrentLabel is not { } caller ||
                !Options.Any(o => o.UsesIfOn && o.Entry == caller.LabelName) ||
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
        var control = option.Preset?.At(modern);
        if (control == Control.Absent) return new("底包不可用", "此版本没有对应的原生选项。", []);
        string status, mode;
        if (option.Preset is { } row)
        {
            if (ModPresetCatalog.State(row, value, modern) is not { } state)
                return new("状态未验证", "原生读数超出已知范围。", []);
            (status, mode) = state;
        }
        else
        {
            if (value < 0 || value > (option.Number == 32 ? 2 : modern && option.Number == 34 ? 3 : 1))
                return new("状态未验证", "原生读数超出已知范围。", []);
            status = value == 0 ? "未启用" : "已启用";
            mode = (option.Number, value) switch
            {
                (_, 0) => "关闭", (32, 1) => "询问", (32, 2) => "静默",
                (34, 1) => "正常", (34, 2) => "EX", (34, 3) => "EX-PANI", _ => "开启"
            };
        }
        string number = option.Number.ToString(CultureInfo.InvariantCulture);
        string path = $"商店 [400] → 选项 [91] → DLC [{number}]";
        var steps = ImmutableArray.CreateBuilder<Step>();
        void Offer(string input, string caption, params string[] functions)
        {
            if (Unique(frame, input) is not { Source: { Line: > 0 } origin } choice ||
                !functions.Contains(origin.Function) || !verified(origin) ||
                control is not null && !shop && origin.Function == frame.FunctionName && origin.File != frame.SourceFile) return;
            steps.Add(new($"[{input}] {caption}", choice));
        }
        if (shop && frame.FunctionName is "" or "SHOW_SHOP")
        {
            string[] printers = modern ? ["SHOW_SHOP_BODY", "HTML_PRINTBUTTONC"] : ["SHOW_SHOP"];
            if (shopLimit <= 400) Offer("400", "进入选项", printers);
            if (option.Number == 4 && value == 1 && shopLimit <= 666) Offer("666", "打开绘卷中的调试菜单", printers);
        }
        else if (frame.FunctionName == "OPTION") Offer("91", "进入补丁设置", "OPTION");
        else if (frame.FunctionName == "OPTION_DLC")
        {
            string enter = (control is null ? "查看" : "打开绘卷设置项 · ") + option.Name;
            if (!modern) Offer(number, enter, "DLCOPTIONPRINT");
            else
            {
                Offer(number, enter, "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
                Offer("1001", "上一页", "OPTION_DLC", "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
                Offer("1002", "下一页", "OPTION_DLC", "DLCOPTIONPRINT", "PT01", "COLORMESSAGE");
            }
        }
        else if (modern && frame.FunctionName == "IFON" && option.UsesIfOn && ifOnCaller == option.Entry)
        {
            Offer("0", "确认切换" + option.Name, "IFON");
            Offer("1", "返回", "IFON");
        }
        else if (modern ? frame.FunctionName == option.Entry : frame.FunctionName == "GETINFO_DLC" && branch == option.Number)
        {
            string source = frame.FunctionName;
            if (control is not null)
            {
                // A shared value does not imply a shared action. In particular the old weather
                // list was [3], not [2], and IFON inputs never belong to its caller's own wait.
                switch (control)
                {
                    case Control.Confirm:
                    case Control.Weather:
                        Offer("1", value == 0 ? "确认切换为开启" : "确认切换为关闭", source);
                        if (modern) Offer("0", "返回", source);
                        else Offer("2", "取消切换", source);
                        if (control == Control.Weather) Offer(modern ? "2" : "3", "查看天气列表", source);
                        break;
                    case Control.Modes when option.Preset?.Choices is { } choices:
                        for (int i = 0; i < choices.Length; i++)
                            Offer(i.ToString(CultureInfo.InvariantCulture), choices[i], source);
                        Offer(choices.Length.ToString(CultureInfo.InvariantCulture), "返回", source);
                        break;
                    case Control.Map:
                        Offer("0", "关闭彩色地图", source);
                        Offer("1", "开启彩色地图", source);
                        Offer("2", "开启动画地图", source);
                        Offer("3", "切换地图移动模式", source);
                        break;
                    case Control.ToggleZero:
                        Offer("0", "切换" + option.Name, source);
                        if (option.Number == 1) Offer("2", "返回", source);
                        break;
                    case Control.Education:
                        Offer("1", "切换再教育", source);
                        Offer("2", "切换悟性", source);
                        Offer("5", "返回", source);
                        break;
                }
            }
            else if (option.Number is 4 or 28)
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
                    Offer(modern ? "4" : "2", "打开魔法设置", source);
                    if (modern) Offer("5", "返回", source);
                }
            }
        }
        string hint = steps.Count == 0 ? "当前无可核验按钮。请在绘卷中依次选择 " + path : path;
        if (control == Control.Native)
            hint += option.Number switch
            {
                6 => "。请在绘卷提示时输入 50–100，100 恢复默认。",
                11 => "。请在绘卷提示时输入 0–90，0 关闭。",
                54 => "。仅显示当前目标的类型，变更与重置须在绘卷的角色菜单确认。",
                58 => "。请在绘卷中核对更新范围后自行决定。",
                70 => "。开关不代表服务已连接，请在绘卷中自行确认。",
                71 => "。关闭可能释放已生成的实体，请先备份，再按绘卷提示操作。",
                _ => "。后续选择、数值和确认请在绘卷中完成。"
            };
        return new(status, $"{option.Name} · {mode}。{hint}", steps.ToImmutable());
    }
}
