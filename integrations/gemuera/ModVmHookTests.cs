#nullable enable
using System;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc;

namespace MinorShift.Emuera.GameProc
{
    internal sealed partial class CalledFunction
    {
        // A synthetic pair of event groups; the production VM advances and unwinds them.
        internal static CalledFunction ModFirstFixture()
        {
            var first = new FunctionLabelLine(null!, "EVENTFIRST", null!);
            var last = new FunctionLabelLine(null!, "EVENTFIRST", null!);
            var call = new CalledFunction("EVENTFIRST") { IsEvent = true, TopLabel = first,
                eventLabelList = [[first], [], [], [last]] };
            call.ShiftNext();
            return call;
        }
    }
}

namespace EraTW.Next.GEmuera
{
    internal static partial class ModHost
    {
        internal static void CheckFirstTiming()
        {
            if (live != null) throw new InvalidOperationException("Requires isolated VM");
            var state = new ProcessState(null!);
            string log = "";
            live = new ModHookPipeline(new ModNativeBridge());
            try
            {
                live.Register("test.first", "1", false);
                live.On("test.first", ModPoint.NewGame, ModPhase.Before, 0, _ => log += "B");
                live.On("test.first", ModPoint.NewGame, ModPhase.After, 0, _ =>
                    log += state.functionCount == 0 && state.ContextStackCount == 0 ? "A" : "early");
                void Enter() => state.IntoFunction(CalledFunction.ModFirstFixture(), null!, null!);
                Enter();
                log += "1";
                state.Return(0);
                log += "2";
                state.Return(0);
                if (log != "B12A") throw new InvalidOperationException("EVENTFIRST multi-group: " + log);
                Enter();
                log += "3";
                state.Begin(BeginType.SHOP);
                Enter();
                state.Begin(BeginType.TITLE);
                if (log != "B12AB3AB" || live.Faults != 0) throw new InvalidOperationException("EVENTFIRST transfer/abort: " + log);
            }
            finally { live = null; }
        }
    }


    internal static class ModVmHookTests
    {
        internal static void Run()
        {
            static void Require(bool ok, string seam)
            {
                if (!ok) throw new InvalidOperationException("Mod VM: " + seam);
            }

            ModHost.CheckFirstTiming();
            Require(ModVmHooks.Domain("COM_ABLE300", out long gate) == ModPoint.CommandAvailable && gate == 300 &&
                ModVmHooks.Gate(1, 0, false) == 0 && ModVmHooks.Gate(0, 1, true) == 0, "gate decision");
            Require(ModVmHooks.Domain("COM300", out long id) == ModPoint.Command && id == 300 &&
                ModVmHooks.Refusal("COM300", ModPoint.Command, 0) == 0 &&
                ModVmHooks.Domain("COM300_EXTRA", out _) == null, "command refusal, not helper");
            Require(ModVmHooks.Refusal("SHOP_ASK", ModPoint.Purchase, 2) == 1 &&
                ModVmHooks.Discount(80, 65) == 65 && ModVmHooks.Discount(80, -1) == 80, "decline and quote");

            long[] staged = [71, 4, 2];
            ModVmHooks.ApplyAmount("GET_ITEM", staged, 8);
            Require(staged is [71, 8, 2], "staged amount only");

            var label = new FunctionLabelLine(null!, "LOCAL_TEXT", null!) { IsMethod = true, MethodType = EraType.String };
            var call = CalledFunction.CreateCalledFunctionMethod(label, label.LabelName);
            var frame = new MinorShift.Emuera.GameProc.ExecutionContext(label, null!);
            var text = new SingleTerm("fixture");
            Require(ReferenceEquals(ModVmHooks.ReturningMethod(call, frame, text), text), "RETURNF preserves string term");
            frame.Dispose();

            var result = new SparseArray<long> { Length = 2 };
            ModVmHooks.Store(VariableCode.RESULT, result, 1, -17);
            Require(result[0] == 0 && result[1] == -17, "non-domain native store");
        }
    }
}
