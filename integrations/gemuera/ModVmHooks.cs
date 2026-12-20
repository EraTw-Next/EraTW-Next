#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using MinorShift.Emuera;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc;
using Frame = MinorShift.Emuera.GameProc.ExecutionContext;

namespace MinorShift.Emuera.GameProc
{
    // Invocation-local, never on a cached CalledFunction / operand or in checkpoint data.
    internal sealed partial class ExecutionContext
    {
        internal long? NextModRefusal, NextModDestination;
        internal (long Item, long Price)? NextModQuote;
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

        // SetTransporter already ran, but the original bind loop has not. No
        // Get*Value here: those expressions can call methods or draw randoms.
        internal static void Enter(CalledFunction call, UserDefinedFunctionArgument? args, Frame frame)
        {
            string label = call.CurrentLabel.LabelName;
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

        // Both SET (including N01 fixed update) and ++/-- reach these stores.
        // Indices and RHS arrive as values. No general write authority over IDs,
        // dates, inventory or a partially processed multi-field transaction.
        internal static void Store(VariableCode code, SparseArray<long> cells, long index, long value, long actor = -1)
        {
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
