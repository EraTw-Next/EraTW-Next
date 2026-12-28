using MinorShift.Emuera.Sub;
using System.Text.Json;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameProc.Function;
using J = System.Text.Json.JsonElement;

namespace MinorShift.Emuera.GameProc;

internal sealed partial class ErbLoader
{
    // Only the legacy N01 transport needs to reconstruct the edge from bound
    // operations. Core waits carry it explicitly. Do not key on source identity.
    private static bool PresentationWait(J[] ops, int input, string kind, J value, out J period)
    {
        period = default;
        if (kind is not ("timed-int" or "timed-text")) return false;
        string Kind(int i) => i >= 0 && i < ops.Length ? ops[i].GetProperty("kind").GetString() : "";
        J Val(int i) => ops[i].GetProperty("value");
        static bool Is(J v, string type) => v.ValueKind == JsonValueKind.Object && v.GetProperty("type").ValueEquals(type);
        static bool BinaryOp(J v, string op) => Is(v, "Expr") && v.GetProperty("op").ValueEquals(op) &&
            v.GetProperty("args").GetArrayLength() == 2;
        static bool Builtin(J v, string name) => Is(v, "Builtin") && v.GetProperty("name").ValueEquals(name) &&
            v.GetProperty("args").GetArrayLength() == 0;
        bool Result(J v) => Is(v, "Slot") && v.GetProperty("bank").ValueEquals(kind == "timed-int" ? "RESULT" : "RESULTS") &&
            v.GetProperty("indices").GetArrayLength() == 1 && v.GetProperty("indices")[0].GetRawText() == "0";
        J delay = value[0], fallback = value[1];
        if (kind == "timed-int" ? fallback.ValueKind != JsonValueKind.Number : !Is(fallback, "Literal")) return false;
        if (Is(delay, "Slot")) period = delay;
        else if (BinaryOp(delay, "-"))
        {
            J args = delay.GetProperty("args");
            if (!Is(args[0], "Slot") || !BinaryOp(args[1], "%")) return false;
            J phase = args[1].GetProperty("args");
            if (!Builtin(phase[0], "GETMILLISECOND") || !J.DeepEquals(args[0], phase[1])) return false;
            period = args[0];
        }
        else return false;

        bool Identity(int i)
        {
            if (Kind(i) != "store" || !Is(Val(i), "Store") || !Val(i).GetProperty("operator").ValueEquals("=")) return false;
            J dest = Val(i).GetProperty("dest");
            if (!Is(dest, "Slot") || !J.DeepEquals(dest, Val(i).GetProperty("value"))) return false;
            foreach (var axis in dest.GetProperty("indices").EnumerateArray())
                if (axis.ValueKind != JsonValueKind.Number) return false;
            return true;
        }
        int gate = input - 1;
        while (Kind(gate) == "redraw" || Identity(gate)) --gate;
        int pc = input + 1;
        while (Identity(pc)) ++pc;
        if (Kind(gate) != "if" || !BinaryOp(Val(gate), "&&") || Kind(pc++) != "else" ||
            Kind(pc++) != (kind == "timed-int" ? "input-int" : "input-text") || Kind(pc++) != "end") return false;
        // Follow only sibling tests and the miss path, never a nested player's body.
        int depth = 0;
        bool select = false, matched = false;
        for (; pc < ops.Length; ++pc)
        {
            string k = Kind(pc);
            J v = Val(pc);
            if (depth == 0)
            {
                if (k == "tooltip-delay" || Identity(pc)) continue;
                if (k != "if" && !(k == "select" && Result(v))) return false;
                select = k == "select";
            }
            if (k is "if" or "if-flag" or "select") ++depth;
            if (k is "end" or "end-select") { --depth; continue; }
            if (depth != 1) continue;
            if (k is "else" or "default") return false;
            if (!select && k is ("if" or "elseif") && BinaryOp(v, "=="))
            {
                J a = v.GetProperty("args");
                matched = Result(a[0]) && J.DeepEquals(a[1], fallback) || Result(a[1]) && J.DeepEquals(a[0], fallback);
            }
            if (select && k == "case")
                foreach (var item in v.EnumerateArray()) matched |= J.DeepEquals(item, fallback);
            if (matched) { ++pc; break; }
        }
        if (!matched || Kind(pc) != "store") return false;
        var saved = Val(pc++);
        if (!Is(saved, "Store") || !saved.GetProperty("operator").ValueEquals("=") ||
            saved.GetProperty("dest").GetProperty("bank").GetString() is "RESULT" or "RESULTS" ||
            !Builtin(saved.GetProperty("value"), "CURRENTREDRAW")) return false;
        if (Kind(pc) == "redraw" && Val(pc).ValueKind == JsonValueKind.Number) ++pc;
        if (Kind(pc) != "clear-lines" || !BinaryOp(Val(pc), "-")) return false;
        var lines = Val(pc++).GetProperty("args");
        if (!Is(lines[0], "Slot") || !lines[0].GetProperty("bank").ValueEquals("LINECOUNT") || !Is(lines[1], "Slot")) return false;
        if (Kind(pc) == "break" && Val(pc).ValueEquals("do"))
        {
            int nesting = 1;
            while (nesting > 0 && ++pc < ops.Length)
            {
                if (Kind(pc) == "do") ++nesting;
                if (Kind(pc) == "loop") --nesting;
            }
            if (Kind(++pc) != "if" || Kind(pc + 2) != "end") return false;
            ++pc;
        }
        if (Kind(pc) != "local-edge") return false;
        for (int i = 0; i < gate; ++i)
            if (Kind(i) == "local-point" && J.DeepEquals(Val(i), Val(pc))) return true;
        return false;
    }

    private sealed class RefreshCadence(IOperandTerm period, IOperandTerm clock, IOperandTerm fallback,
        IOperandTerm display, IOperandTerm timeout) : IOperandTerm(EraType.Integer)
    {
        public override long GetIntValue(ExpressionMediator exm)
        {
            long interval = period.GetIntValue(exm);
            long delay = clock == null ? interval : interval - clock.GetIntValue(exm) % interval;
            if (fallback.IsString) fallback.GetStrValue(exm); else fallback.GetIntValue(exm);
            display?.GetIntValue(exm);
            timeout?.GetStrValue(exm);
            EraTW.Next.GEmuera.NextBridge.ScheduleRefresh(delay, interval);
            return 1;
        }
    }

    private (string, SpTInputsArgument, IOperandTerm) BindTimedInput(J[] ops, int index, string kind, J value)
    {
        Require(orderedWriters != null && value.ValueKind == JsonValueKind.Array, "ordered timed input");
        var (command, textDefault) = kind switch
        {
            "timed-int" => ("TINPUT", false),
            "timed-text" => ("TINPUTS", true),
            "timed-one-text" => ("TONEINPUTS", true),
            _ => throw Reject("timed input kind")
        };
        var args = Items(value, 4, 2);
        foreach (var arg in args)
            Require(arg.ValueKind is JsonValueKind.Number or JsonValueKind.Object, "timed input operand");

        // Bind live terms only. Native input owns truncation, defaults and WaitInput.
        var time = Integer(args[0]);
        var fallback = textDefault ? Operand(args[1]) : Integer(args[1]);
        Require(!textDefault || fallback.IsString, "timed input text default");
        var display = args.Length >= 3 ? Integer(args[2]) : null;
        var timeout = args.Length == 4 ? Operand(args[3]) : null;
        Require(timeout == null || timeout.IsString, "timed input timeout");
        if (EraTW.Next.GEmuera.NextBridge.Enabled && PresentationWait(ops, index, kind, value, out var period))
        {
            var clock = args[0].TryGetProperty("op", out _)
                ? Integer(args[0].GetProperty("args")[1].GetProperty("args")[0]) : null;
            return (command, null, new RefreshCadence(clock == null ? time : Integer(period), clock,
                fallback, display, timeout));
        }
        return (command, new SpTInputsArgument(time, fallback, display, timeout), null);
    }
}
