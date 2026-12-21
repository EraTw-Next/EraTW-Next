#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using MinorShift.Emuera;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc;
using MinorShift.Emuera.GameProc.Function;
using MinorShift.Emuera.Sub;
using Frame = MinorShift.Emuera.GameProc.ExecutionContext;

namespace MinorShift.Emuera.GameProc
{
    // Invocation-local, never on a cached CalledFunction / operand or in checkpoint data.
    internal sealed partial class ExecutionContext
    {
        internal long? NextModRefusal, NextModDestination;
        internal (long Item, long Price)? NextModQuote;
        internal long? NextModActor => argIntegers is { Length: > 0 } ? argIntegers[0] : null;
    }
}

namespace EraTW.Next.GEmuera
{
    internal static class ModVmHooks
    {
        private static readonly Dictionary<string, ModPoint> Labels = new(StringComparer.OrdinalIgnoreCase)
        {
            ["GOODMORNING"] = ModPoint.Morning,
            ["EVENTTRAIN"] = ModPoint.TurnStart, ["EVENTCOMEND"] = ModPoint.TurnEnd,
            ["EVENTTURNEND"] = ModPoint.TurnEnd, ["TIME_PROGRESS"] = ModPoint.TimeAdvance,
            ["SET_SLEEP"] = ModPoint.Sleep, ["SLEEPSOUNDLY"] = ModPoint.Sleep, ["OYASUMI"] = ModPoint.Sleep,
            ["SKIP_MOVE"] = ModPoint.MoveRequest, ["MAP_CAN_MOVE"] = ModPoint.MoveRequest,
            ["ROOMSETTING"] = ModPoint.Room, ["WEATHERCHECK"] = ModPoint.Weather,
            ["WEATHERCONTROL"] = ModPoint.Weather, ["WEATHERCHANGESTAUS"] = ModPoint.Weather,
            ["SHOW_USERCOM"] = ModPoint.CommandList, ["SHOW_SHOP"] = ModPoint.ShopList,
            ["ITEM_BUY"] = ModPoint.ShopList, ["LIST_ITEM"] = ModPoint.ShopList,
            ["SHOW_SHOPPING"] = ModPoint.ShopList, ["SHOP_ASK"] = ModPoint.Purchase,
            ["ITEM_MATOMEGAI"] = ModPoint.Purchase, ["ITEM_CARTON"] = ModPoint.Purchase,
            ["DRUG_PRICE"] = ModPoint.Price, ["EIRIN_SHOP_PRODUCT_PRICE"] = ModPoint.Price,
            ["CALCULATE_IFS_PRICE"] = ModPoint.Price, ["GET_ITEM"] = ModPoint.Grant,
            ["GET_MONEY_YEN"] = ModPoint.Grant, ["GET_MONEY_CM"] = ModPoint.Grant,
            ["PAY_MONEY_YEN"] = ModPoint.Cost, ["PAY_MONEY_CM"] = ModPoint.Cost,
            ["BATTLE_SYSTEM"] = ModPoint.BattleStart, ["MUSHI_BATTLE"] = ModPoint.BattleStart,
            ["DANMAKU_BATTLE"] = ModPoint.DanmakuStart, ["BATTLE_ATK"] = ModPoint.BattleTurn,
            ["BATTLE_DEF"] = ModPoint.BattleTurn, ["MUSHI_BATTLE_COMBAT"] = ModPoint.BattleTurn,
            ["DANMAKU_GIPS_REWARD"] = ModPoint.Loot,
            ["RECOVER"] = ModPoint.Attribute, ["FAVOR_CALC"] = ModPoint.Affection,
            ["TRUSTCHANGE_FAVOR"] = ModPoint.Affection, ["MARK_GOT_CHECK"] = ModPoint.Mark,
            ["GET_CHILD"] = ModPoint.Pregnancy, ["MASTERPREGNANCY"] = ModPoint.Pregnancy,
            ["BIRTH"] = ModPoint.Pregnancy, ["PERCIEVE"] = ModPoint.Pregnancy,
            ["BUFF_BASE"] = ModPoint.SpecialState, ["BUFF_RESET"] = ModPoint.SpecialState,
            ["KOJO_MESSAGE_SEND"] = ModPoint.Kojo, ["BGM_CUTIN"] = ModPoint.Bgm,
            ["PRINT_FACE"] = ModPoint.Portrait, ["GET_EFFECT_RESOURCE"] = ModPoint.Effect
        };

        private static bool Numbered(string key, string prefix, out long id)
        {
            id = 0;
            return key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                long.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
        }

        internal static ModPoint? Domain(string key, out long id)
        {
            if (Numbered(key, "COM_ABLE", out id)) return ModPoint.CommandAvailable;
            if (Numbered(key, "COM", out id)) return ModPoint.Command;
            if (key.StartsWith("M_KOJO_", StringComparison.OrdinalIgnoreCase)) return ModPoint.Kojo;
            return Labels.TryGetValue(key, out var point) ? point : null;
        }

        private static ModPoint? Activity(long id) => id switch
        {
            403 => ModPoint.Rest, 402 or 417 => ModPoint.Sleep, _ => null
        };

        private static bool Event(CalledFunction call) => call.IsEvent &&
            call.FunctionName is not ("BEFORE_ERROR" or "BEFORE_THROW");

        // A forced return to the title, restart or error unwind is not a completed new game.
        internal static bool CompletedFirst(ProcessState state, BeginType target) =>
            target is not (BeginType.TITLE or BeginType.FIRST) && !state.HasPendingThrow &&
            state.PendingErrorException is null && !state.InBeforeThrow && !state.InBeforeError;

        // Only a known scalar amount may change. A reference, variadic or absent
        // slot has no staged number, even though TransporterInt has space for it.
        private static bool IntegerAt(CalledFunction call, UserDefinedFunctionArgument? args, int index) =>
            args != null && index < args.Arguments.Length && call.TopLabel.Arg is { } formal &&
            index < formal.Length && !args.isRef[index] &&
            args.Arguments[index] is { IsInteger: true } and not VariadicArgTerm &&
            formal[index].GetEraType() == EraType.Integer;

        internal static void ApplyAmount(string key, long[] staged, long candidate)
        {
            if (key is not ("GET_ITEM" or "RECOVER" or "BATTLE_ATK")) return;
            long original = staged[1];
            // Keep sentinels, costs and the sign of recovery intact; never turn a
            // missing amount into a grant or overflow the native arithmetic.
            if (original > 0 && candidate > 0 && candidate <= (key == "GET_ITEM" ? 999 : int.MaxValue))
                staged[1] = candidate;
        }

        internal static long? Refusal(string key, ModPoint point, int arity) => (key, point, arity) switch
        {
            (_, ModPoint.Command or ModPoint.CommandAvailable, 0) => 0,
            ("SHOP_ASK", ModPoint.Purchase, 2) => 1, // ASK_YN: zero accepts and charges
            ("ITEM_MATOMEGAI", ModPoint.Purchase, 2) or ("ITEM_CARTON", ModPoint.Purchase, 4) => 0,
            _ => null
        };

        // N01 file numbers vary by pack. Bind to live label identity, native header and
        // instruction positions instead of guessing a file number or matching a caption.
        private static bool LegacyLabel(FunctionLabelLine? label, string name, int header, int arity = 0, bool method = false)
        {
            if (label is not { IsError: false, Position: { } pos, Arg: { } formals, VariadicArgIndex: < 0 } ||
                label.LabelName != name || pos.LineNo != header || label.IsMethod != method ||
                method && label.MethodType != EraType.Integer || formals.Length != arity ||
                arity == 1 && (formals[0].Identifier.Code != VariableCode.ARG || formals[0].Identifier.IsReference) ||
                !pos.Filename.StartsWith("N01-", StringComparison.Ordinal) || !pos.Filename.EndsWith(".ir39", StringComparison.Ordinal) ||
                NativeRegion.Resolve(new(pos.Filename, header, name)) is not { Revision.Length: 64 }) return false;
            var first = label.NextLine;
            while (first is GotoLabelLine { IsError: false } && first.ParentLabelLine == label) first = first.NextLine;
            return first is InstructionLine { IsError: false, Argument: not null } && first.ParentLabelLine == label;
        }

        private static InstructionLine? Site(FunctionLabelLine owner, int at)
        {
            for (var line = owner.NextLine; line != null && line.ParentLabelLine == owner; line = line.NextLine)
            {
                if (line is not InstructionLine op) continue;
                if (op.Position.LineNo > at) break;
                if (op.Position.LineNo == at && !op.IsError && op.Position.Filename == owner.Position.Filename) return op;
            }
            return null;
        }

        private static bool Direct(InstructionLine? site, FunctionLabelLine target) =>
            site is { IsError: false, FunctionCode: FunctionCode.CALL,
                Argument: SpCallArgment { IsConst: true, UDFArgument: not null, RowArgs: { } actual } arg } &&
            target is { IsError: false, IsEvent: false, IsMethod: false, VariadicArgIndex: < 0, Arg: { } formal } &&
            site.JumpTo == target && arg.CallFunc?.TopLabel == target && arg.ConstStr == target.LabelName &&
            actual.Length == formal.Length;

        // Called via the read-only bridge, after LegacyReady. A partial or mixed pack
        // must not advertise a switch or apply an already-bound save to another body.
        internal static bool LegacyLinked(ModField field)
        {
            var labels = GlobalStatic.LabelDictionary;
            var ids = GlobalStatic.IdentifierDictionary;
            if (labels == null || ids == null) return false;
            if (field is ModField.LegacyEndCall or ModField.LegacyFollow && NativeRegion.ReadValue("RESULT", 0) is not long)
                return false;
            bool Absent(string name) => ids.GetVariableToken(name, null, false) == null &&
                (name == name.ToUpperInvariant() || ids.GetVariableToken(name.ToUpperInvariant(), null, false) == null);
            switch (field)
            {
                case ModField.LegacyEndCall:
                    var end = labels.GetNonEventLabel("ONANISM");
                    if (!Absent("NO_ONANISM") || !LegacyLabel(end, "ONANISM", 585) ||
                        labels.GetEventLabels("EVENTEND") is not { } groups) return false;
                    foreach (var group in groups)
                        foreach (var parent in group)
                            if (LegacyLabel(parent, "EVENTEND", 4) && parent.Position.Filename == end.Position.Filename &&
                                Direct(Site(parent, 445), end)) return true;
                    return false;
                case ModField.LegacyFollow:
                    var move = labels.GetNonEventLabel("CHARA_MOVEMENT");
                    var holiday = labels.GetNonEventLabel(ModPresetRules.Holiday);
                    var follow = labels.GetNonEventLabel(ModPresetRules.Countdown);
                    return Absent("Always_Following") && LegacyLabel(move, "CHARA_MOVEMENT", 7) &&
                        LegacyLabel(holiday, ModPresetRules.Holiday, 185, 1) && LegacyLabel(follow, ModPresetRules.Countdown, 76, 1) &&
                        holiday.Position.Filename == follow.Position.Filename && Direct(Site(move, 61), holiday) && Direct(Site(move, 67), follow) &&
                        Site(follow, 87)?.Argument is SpSetArgument { VariableDest.Identifier.Code: VariableCode.CFLAG };
                case ModField.LegacySleep:
                    var minimum = labels.GetNonEventLabel(ModPresetRules.Minimum);
                    var wake = labels.GetNonEventLabel("起床時間設定");
                    var duration = labels.GetNonEventLabel("睡眠時間予測");
                    var shop = labels.GetNonEventLabel("SHOW_SHOP");
                    return Absent("zzz1min") && NativeRegion.ReadValue("TIME", 3) is long &&
                        LegacyLabel(minimum, ModPresetRules.Minimum, 153) && LegacyLabel(shop, "SHOW_SHOP", 8) &&
                        Direct(Site(shop, 21), minimum) && LegacyLabel(wake, "起床時間設定", 160) &&
                        LegacyLabel(duration, "睡眠時間予測", 121, 1, true) &&
                        minimum.Position.Filename == wake.Position.Filename && wake.Position.Filename == duration.Position.Filename &&
                        Site(minimum, 154)?.Argument is SpSetArgument { VariableDest.Identifier.Code: VariableCode.TIME } &&
                        Site(wake, 196)?.FunctionCode == FunctionCode.IF && Site(wake, 203)?.FunctionCode == FunctionCode.IF &&
                        Direct(Site(wake, 215), minimum);
                default: return false;
            }
        }

        // Enter precedes pushing the callee. Inspect the executing CALL and the actual
        // caller, not a potentially reused CalledFunction's previous return address.
        private static void LegacyCall(CalledFunction call, UserDefinedFunctionArgument? args, Frame frame)
        {
            if (call.IsEvent || call.IsJump || call.TopLabel != call.CurrentLabel || call.TopLabel.IsMethod ||
                call.TopLabel.VariadicArgIndex >= 0 || Active is not { } state ||
                state.CurrentLine is not InstructionLine { IsError: false } site || !Direct(site, call.TopLabel)) return;
            var caller = state.NextRegionCalls[^1];
            var parent = caller.CurrentLabel;
            if (site.ParentLabelLine != parent || site.Position.Filename != parent.Position.Filename ||
                GlobalStatic.LabelDictionary.GetNonEventLabel(call.FunctionName) != call.TopLabel) return;
            bool refuse;
            if (call.FunctionName == "ONANISM")
            {
                if (!caller.IsEvent || parent.LabelName != "EVENTEND" || parent.Position.LineNo != 4 || site.Position.LineNo != 445 ||
                    site.Position.Filename != call.TopLabel.Position.Filename || call.TopLabel.Arg.Length != 0 ||
                    args is { Arguments.Length: > 0 }) return;
                refuse = ModHost.Before(ModPoint.LegacyRule, ModPresetRules.EndCall).Cancelled;
            }
            else
            {
                if (caller.IsEvent || parent.LabelName != "CHARA_MOVEMENT" || site.Position.LineNo != 61 ||
                    parent != GlobalStatic.LabelDictionary.GetNonEventLabel("CHARA_MOVEMENT") ||
                    args is not { Arguments.Length: 1 } || !IntegerAt(call, args, 0)) return;
                long actor = args.TransporterInt[0];
                if (actor < 1 || actor == GlobalStatic.VEvaluator.MASTER ||
                    NativeRegion.ReadValue("CFLAG", actor, 320) is not long remaining || remaining <= 0) return;
                refuse = ModHost.Before(ModPoint.LegacyRule, ModPresetRules.Holiday, remaining).Cancelled;
            }
            // Use the existing normal return path without clobbering the preceding RESULT.
            if (refuse && NativeRegion.ReadValue("RESULT", 0) is long prior) frame.NextModRefusal = prior;
        }

        // SetTransporter already ran, but the original bind loop has not. No
        // Get*Value here: those expressions can call methods or draw randoms.
        internal static void Enter(CalledFunction call, UserDefinedFunctionArgument? args, Frame frame)
        {
            string label = call.CurrentLabel.LabelName;
            if (label is "ONANISM" or ModPresetRules.Holiday && ModHost.Has(ModPoint.LegacyRule))
                LegacyCall(call, args, frame);
            if (Event(call) && ModHost.Has(ModPoint.Event))
                ModHost.Before(ModPoint.Event, label, call.CurrentLabel.Index);
            if (Domain(label, out long id) is not { } point) return;
            var activity = point == ModPoint.Command ? Activity(id) : null;
            bool subscribed = ModHost.Has(point);
            if (!subscribed && !(activity is { } a && ModHost.Has(a)) &&
                !(point == ModPoint.MoveRequest && ModHost.Has(ModPoint.Arrival))) return;
            string key = label.ToUpperInvariant();
            int index = key is "GET_ITEM" or "RECOVER" or "BATTLE_ATK" or "SKIP_MOVE" ? 1 : 0;
            bool numeric = IntegerAt(call, args, index);
            if (key == "SKIP_MOVE" && numeric) frame.NextModDestination = args!.TransporterInt[index];
            long value = numeric ? args!.TransporterInt[index] : id;
            string? text = args?.TransporterStr is { Length: > 0 } strings ? strings[0] : null;
            bool cancel = false;
            if (subscribed)
            {
                var change = ModHost.Before(point, key, value, text);
                cancel = change.Cancelled;
                if (!cancel && numeric && index == 1 && !call.IsEvent && !call.TopLabel.IsMethod)
                    ApplyAmount(key, args!.TransporterInt, change.Value);
            }
            if (activity is { } sub && ModHost.Has(sub))
                cancel |= ModHost.Before(sub, key, id).Cancelled;
            if (!cancel || call.IsJump || call.IsEvent || call.TopLabel.IsMethod ||
                call.TopLabel.VariadicArgIndex >= 0 || args != null && Array.IndexOf(args.isRef, true) >= 0) return;
            frame.NextModRefusal = Refusal(key, point, call.TopLabel.Arg?.Length ?? 0);
        }

        internal static long Gate(long native, long proposed, bool cancelled) =>
            cancelled ? 0 : proposed is 0 or 1 ? proposed : native;

        internal static long Discount(long native, long proposed) =>
            proposed > 0 && proposed <= native ? proposed : native;

        private static long Finish(CalledFunction call, Frame frame, long result)
        {
            string label = call.CurrentLabel.LabelName;
            if (Domain(label, out long id) is { } point)
            {
                if (point == ModPoint.Command && Activity(id) is { } sub && ModHost.Has(sub))
                    ModHost.After(sub, label.ToUpperInvariant(), result);
                if (ModHost.Has(point))
                {
                    string key = label.ToUpperInvariant();
                    var change = ModHost.After(point, key, result, frame.NextModRefusal.HasValue ? "cancelled" : null);
                    if (!call.IsEvent && !call.IsJump && !frame.NextModRefusal.HasValue)
                    {
                        if (point == ModPoint.CommandAvailable)
                            result = Gate(result, change.Value, change.Cancelled);
                        else if (point == ModPoint.Price && call.TopLabel.IsMethod && !change.Cancelled)
                            result = Discount(result, change.Value);
                        else if (key == "MAP_CAN_MOVE" && result == 1 && (change.Cancelled || change.Value == 0))
                            result = 0; // veto only: never manufacture a route
                    }
                }
            }
            if (Event(call) && ModHost.Has(ModPoint.Event)) ModHost.After(ModPoint.Event, label, result);
            return result;
        }

        internal static void Returning(CalledFunction call, Frame frame, ref long result)
        {
            long effective = Finish(call, frame, result);
            if (effective != result) GlobalStatic.VEvaluator.RESULT = result = effective;
        }

        internal static SingleTerm? ReturningMethod(CalledFunction call, Frame frame, SingleTerm? result)
        {
            if (result == null) return null;
            if (result.GetEraType() == EraType.Integer)
            {
                long effective = Finish(call, frame, result.Int);
                if (call.CurrentLabel.LabelName == "睡眠時間予測" && ModHost.Has(ModPoint.LegacyRule) &&
                    !call.IsJump && !call.IsEvent && call.TopLabel == call.CurrentLabel &&
                    call.ReturnAddress is InstructionLine { IsError: false, FunctionCode: FunctionCode.IF,
                        Position.LineNo: 196 or 203 } test && Active is { } state &&
                    state.NextRegionCalls is { Count: >= 2 } stack && stack[^1] == call &&
                    stack[^2].CurrentLabel == test.ParentLabelLine &&
                    test.ParentLabelLine == GlobalStatic.LabelDictionary.GetNonEventLabel("起床時間設定") &&
                    test.Position.Filename == call.TopLabel.Position.Filename &&
                    call.TopLabel == GlobalStatic.LabelDictionary.GetNonEventLabel("睡眠時間予測"))
                    effective = ModHost.Before(ModPoint.LegacyRule, ModPresetRules.WakeGate, effective).Value;
                return effective == result.Int ? result : new SingleTerm(effective);
            }
            if (result.GetEraType() == EraType.String && Domain(call.CurrentLabel.LabelName, out _) is { } point &&
                ModHost.Has(point)) ModHost.After(point, call.CurrentLabel.LabelName.ToUpperInvariant(), 0, result.Str);
            return result;
        }

        internal static void BattleExit(CalledFunction call, long result, bool popped)
        {
            if (!ModHost.Has(ModPoint.BattleEnd) || call.IsEvent ||
                Domain(call.TopLabel.LabelName, out _) is not (ModPoint.BattleStart or ModPoint.DanmakuStart)) return;
            string key = call.TopLabel.LabelName.ToUpperInvariant();
            if (popped) ModHost.After(ModPoint.BattleEnd, key, result);
            else ModHost.Before(ModPoint.BattleEnd, key, result);
        }

        internal static bool DefaultGate(string key, long native)
        {
            if (!ModHost.Has(ModPoint.CommandAvailable)) return native != 0;
            var before = ModHost.Before(ModPoint.CommandAvailable, key, native, "default");
            var after = ModHost.After(ModPoint.CommandAvailable, key, native, "default");
            // No label ran. A veto can hide a default entry, but cannot create a command.
            return native != 0 && Gate(native, after.Value, before.Cancelled || after.Cancelled) != 0;
        }

        internal static void CommandList(int[] options, bool complete)
        {
            if (!ModHost.Has(ModPoint.CommandList)) return;
            if (!complete) ModHost.Before(ModPoint.CommandList, "TRAIN", options.Length);
            else
            {
                int enabled = 0;
                foreach (int code in options) if (code >= 0) enabled++;
                ModHost.After(ModPoint.CommandList, "TRAIN", enabled);
            }
        }

        // The native system shop bypasses both CALL and the ITEMPRICE token.
        // SCRIPT SHOP_ASK reads the same quote for affordability and debit.
        internal static long Price(long item, long native, bool script = false)
        {
            if (!ModHost.Has(ModPoint.Price)) return native;
            Frame? frame = null;
            if (script)
            {
                if (Active is not { } state) return native;
                if (string.Equals(state.Scope, "SHOP_ASK", StringComparison.OrdinalIgnoreCase))
                    frame = state.CurrentContext;
                if (frame?.NextModQuote is { } cached && cached.Item == item) return cached.Price;
            }
            string key = $"ITEMPRICE:{item}";
            var before = ModHost.Before(ModPoint.Price, key, native);
            long quote = before.Cancelled ? native : Discount(native, before.Value);
            var after = ModHost.After(ModPoint.Price, key, quote);
            if (!before.Cancelled && !after.Cancelled) quote = Discount(native, after.Value);
            if (frame != null) frame.NextModQuote = (item, quote);
            return quote;
        }

        private static ProcessState? Active => GlobalStatic.Process?.State is
            { IsClone: false, functionCount: > 0, CurrentLine: InstructionLine } state ? state : null;

        private static ModPoint? Field(VariableCode code, long index) => code switch
        {
            VariableCode.DAY when index == 0 => ModPoint.DayChange,
            VariableCode.TIME when index == 0 => ModPoint.TimeAdvance,
            VariableCode.TIME when index == 5 => ModPoint.Weather,
            VariableCode.ITEM => ModPoint.Item,
            VariableCode.BASE when index == 0 => ModPoint.Stamina,
            VariableCode.BASE when index == 1 => ModPoint.Spirit,
            VariableCode.BASE or VariableCode.MAXBASE or VariableCode.ABL or VariableCode.EXP or
                VariableCode.PALAM => ModPoint.Attribute,
            VariableCode.DOWNBASE or VariableCode.LOSEBASE => ModPoint.Cost,
            VariableCode.MARK => ModPoint.Mark,
            VariableCode.RELATION => ModPoint.Relationship,
            VariableCode.CFLAG when index == 2 => ModPoint.Affection,
            VariableCode.CFLAG when index == 4 => ModPoint.Relationship,
            VariableCode.CFLAG when index == 300 => ModPoint.Room,
            VariableCode.CFLAG when index == 313 => ModPoint.Sleep,
            VariableCode.TALENT when index == 153 => ModPoint.Pregnancy,
            VariableCode.TALENT when index == 274 => ModPoint.Title,
            VariableCode.TALENT => ModPoint.SpecialState,
            _ => null
        };

        private static long LegacyStore(VariableCode code, SparseArray<long> cells, long index, long value, long actor)
        {
            if (Active is not { } state || state.CurrentLine is not InstructionLine { IsError: false,
                FunctionCode: FunctionCode.SET, Argument: SpSetArgument set } op || set.VariableDest.Identifier.Code != code ||
                state.NextRegionCalls is not { Count: >= 2 } stack) return value;
            var call = stack[^1];
            var caller = stack[^2];
            var owner = call.CurrentLabel;
            var parent = caller.CurrentLabel;
            if (call.IsEvent || call.IsJump || owner != call.TopLabel || op.ParentLabelLine != owner ||
                op.Position.Filename != owner.Position.Filename || call.ReturnAddress is not InstructionLine { IsError: false } site ||
                site.ParentLabelLine != parent || site.Position.Filename != parent.Position.Filename ||
                !Direct(site, owner) || GlobalStatic.LabelDictionary.GetNonEventLabel(owner.LabelName) != owner) return value;

            if (code == VariableCode.CFLAG && owner.LabelName == ModPresetRules.Countdown && op.Position.LineNo == 87 &&
                site.Position.LineNo == 67 && parent == GlobalStatic.LabelDictionary.GetNonEventLabel("CHARA_MOVEMENT") &&
                actor > 0 && actor != GlobalStatic.VEvaluator.MASTER && state.CurrentContext?.NextModActor == actor &&
                value >= 0 && value < cells[index] && ModHost.Before(ModPoint.LegacyRule, ModPresetRules.Countdown, cells[index]).Cancelled)
                return cells[index]; // Keep following; let the next native instruction move the actor.

            if (code == VariableCode.TIME && owner.LabelName == ModPresetRules.Minimum && op.Position.LineNo == 154 &&
                (caller.IsEvent
                    ? site.Position.LineNo == 475 && LegacyLabel(parent, "EVENTEND", 4) &&
                        GlobalStatic.LabelDictionary.GetNonEventLabel("ONANISM") is { } end &&
                        end.Position.Filename == parent.Position.Filename && Direct(Site(parent, 445), end) &&
                        GlobalStatic.LabelDictionary.GetEventLabels("EVENTEND") is { } events &&
                        Array.Exists(events, group => group.Contains(parent))
                    : (parent.LabelName, site.Position.LineNo) is ("SHOW_SHOP", 21) or ("起床時間設定", 215) &&
                        parent == GlobalStatic.LabelDictionary.GetNonEventLabel(parent.LabelName)))
                return ModHost.Before(ModPoint.LegacyRule, ModPresetRules.Minimum, value, parent.LabelName).Value;
            return value;
        }

        // Both SET (including N01 fixed update) and ++/-- reach these stores.
        // Indices and RHS arrive as values. No general write authority over IDs,
        // dates, inventory or a partially processed multi-field transaction.
        internal static void Store(VariableCode code, SparseArray<long> cells, long index, long value, long actor = -1)
        {
            // The first minimum assignment can equal the previous alarm. Intercept it
            // before the unchanged-value fast path, but never probe the protocol on other slots.
            if ((code == VariableCode.CFLAG && index == 320 || code == VariableCode.TIME && index == 3) &&
                ModHost.Has(ModPoint.LegacyRule)) value = LegacyStore(code, cells, index, value, actor);
            if (Field(code, index) is not { } point ||
                !(ModHost.Has(point) || point == ModPoint.Room && ModHost.Has(ModPoint.Arrival) ||
                  point == ModPoint.Stamina && ModHost.Has(ModPoint.Damage)) || Active is not { } state ||
                cells[index] == value)
            {
                cells[index] = value;
                return;
            }
            string key = actor < 0 ? $"{code}:{index}" : $"{code}:{actor}:{index}";
            bool arrival = point == ModPoint.Room && ModHost.Has(ModPoint.Arrival) &&
                state.CurrentContext?.NextModDestination == value && actor == GlobalStatic.VEvaluator.MASTER;
            bool damage = point == ModPoint.Stamina && ModHost.Has(ModPoint.Damage) &&
                string.Equals(state.Scope, "BATTLE_DEF", StringComparison.OrdinalIgnoreCase) && value < cells[index];
            long old = cells[index];
            if (damage) value = Hit(key, old, value);
            if (arrival) ModHost.Before(ModPoint.Arrival, "SKIP_MOVE", value);
            if (ModHost.Has(point))
            {
                var change = ModHost.Before(point, key, value);
                if (point == ModPoint.Cost && old >= 0 && value > old && !change.Cancelled &&
                    change.Value >= old && change.Value <= value) value = change.Value;
            }
            cells[index] = value;
            if (ModHost.Has(point)) ModHost.After(point, key, value);
            if (arrival) ModHost.After(ModPoint.Arrival, "SKIP_MOVE", value);
            if (damage) ModHost.After(ModPoint.Damage, key, unchecked(old - value));
        }

        private static long Hit(string key, long old, long value)
        {
            long loss = unchecked(old - value);
            var change = ModHost.Before(ModPoint.Damage, key, loss);
            return !change.Cancelled && change.Value > 0 && change.Value < loss ? old - change.Value : value;
        }

        internal static void CombatStore(string name, long[] cells, long index, long value)
        {
            // Shared enemy HP and invocation-local danmaku counters are not BASE.
            if (name is not ("ENEMY_HP" or "MUSHI_HP" or "ターン数" or "プレイヤー残機" or "相手残機") ||
                Active is not { } state)
            {
                cells[index] = value;
                return;
            }
            string scope = state.Scope.ToUpperInvariant();
            long old = cells[index];
            if (name == "ターン数" && scope == "DANMAKU_BATTLE" && ModHost.Has(ModPoint.BattleTurn))
            {
                ModHost.Before(ModPoint.BattleTurn, scope, value);
                cells[index] = value;
                ModHost.After(ModPoint.BattleTurn, scope, value);
            }
            else if (old > value && ModHost.Has(ModPoint.Damage) && (name, scope) is
                ("ENEMY_HP", "BATTLE_ATK" or "BATTLE_SYSTEM") or ("MUSHI_HP", "MUSHI_DAMAGE") or
                ("プレイヤー残機" or "相手残機", "DANMAKU_BATTLE"))
            {
                string key = $"{scope}:{name}:{index}";
                cells[index] = Hit(key, old, value);
                ModHost.After(ModPoint.Damage, key, unchecked(old - cells[index]));
            }
            else cells[index] = value;
        }

        internal static string? Dialogue(ref string text, bool editable)
        {
            if (!ModHost.Has(ModPoint.Dialogue) || Active is not { } state) return null;
            var calls = state.NextRegionCalls;
            for (int i = calls.Count - 1; i >= 0; i--)
            {
                string label = calls[i].CurrentLabel.LabelName;
                if (Domain(label, out _) != ModPoint.Kojo) continue;
                var change = ModHost.Before(ModPoint.Dialogue, label, text.Length, text);
                if (editable && !change.Cancelled && change.Text is { Length: > 0 and <= 1024 } replacement &&
                    replacement != text && Plain(text) && Plain(replacement)) text = replacement;
                return label;
            }
            return null;
        }

        private static bool Plain(string text) => text.IndexOfAny(['<', '>', '[', ']', '\r', '\n']) < 0;

        internal static void Printed(string? label, string text)
        {
            if (label != null) ModHost.After(ModPoint.Dialogue, label, text.Length, text);
        }
    }
}
