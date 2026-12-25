#nullable enable
using System.Linq;
using MinorShift.Emuera.GameView;

namespace MinorShift.Emuera.GameProc;

internal sealed partial class ProcessState
{
    internal sealed record NextStackFrame(CalledFunction.NextCall Call, NativeProgramCounter Function,
        ExecutionContext.NextFrameValues Values);
    internal sealed record NextStack(NativeProgramCounter? Line, SystemStateCode SystemState, BeginType Begin,
        int LineCount, bool CalledWhenNormal, bool SkipBeforeError, NextStackFrame[] Frames);

    // Inspect the entire live chain before copying even the first frame. A root
    // native system menu has no CalledFunction; the process identifies that root.
    internal (uint Depth, bool Unknown, bool Dynamic) NextFrameState()
    {
        uint depth = (uint)System.Math.Max(functionList.Count, contextStack.Count);
        bool unknown = isClone || currentMin != 0 || functionList.Count != contextStack.Count ||
            (currentLine is not null && NativeProgramCounter.Capture(currentLine) is null);
        bool dynamic = false;
        foreach (var call in functionList)
        {
            unknown |= call.TopLabel is null || call.CurrentLabel is null;
            dynamic |= !HasOnlyFrameValues(call.TopLabel) || !HasOnlyFrameValues(call.CurrentLabel);
        }
        foreach (var frame in contextStack)
        {
            unknown |= frame.Function is null;
            dynamic |= !HasOnlyFrameValues(frame.Function);
        }
        return (depth, unknown, dynamic);
    }

    // The sole host-owned bootstrap WAIT is not a compat caller. Preserve the
    // complete frame in the checkpoint and recheck object identity on restore.
    internal bool NextBinaryRoot()
    {
        if (ErbLoader.BinaryFence is not { } fence || !ReferenceEquals(currentLine, fence) ||
            functionList.Count != 1 || contextStack.Count != 1 || currentMin != 0 || isClone) return false;
        var label = fence.ParentLabelLine;
        var call = functionList[0];
        return label != null && ReferenceEquals(contextStack.Peek().Function, label) &&
            ReferenceEquals(call.TopLabel, label) && ReferenceEquals(call.CurrentLabel, label) &&
            call.CaptureNextCall() is { Return: null, IsEvent: false, IsJump: false, VariadicCount: 0 };
    }

    internal bool NextSceneRoot(InstructionLine line) => ReferenceEquals(currentLine, line) &&
        !isClone && currentMin == 0 && functionList.Count == 1 && contextStack.Count == 1 &&
        line.ParentLabelLine is { IsError: false, IsSystem: true, IsMethod: false, Arg.Length: 0 } label &&
        ReferenceEquals(contextStack.Peek().Function, label) && ReferenceEquals(functionList[0].CurrentLabel, label) &&
        functionList[0].CaptureNextCall() is { Return: null, IsJump: false, VariadicCount: 0 };

    internal NextStack? CaptureNextStack()
    {
        // These transient states or reference-backed variables need a separate binding.
        // Do not let a partial snapshot be mistaken for a resumable state.
        if (isClone || currentMin != 0 || inBeforeError || inBeforeThrow ||
            pendingThrowMessage is not null || pendingErrorException is not null ||
            functionList.Count != contextStack.Count) return null;
        var line = currentLine is null ? null : NativeProgramCounter.Capture(currentLine);
        if (currentLine is not null && line is null) return null;
        var contexts = contextStack.ToArray();
        var frames = new NextStackFrame[contexts.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            var call = functionList[i];
            var frame = contexts[^(i + 1)];
            if (!HasOnlyFrameValues(frame.Function) || !HasOnlyFrameValues(call.TopLabel) ||
                !HasOnlyFrameValues(call.CurrentLabel) || call.CaptureNextCall() is not { } saved ||
                NativeProgramCounter.Capture(frame.Function) is not { } function) return null;
            frames[i] = new(saved, function, frame.CaptureNextFrameValues());
        }
        return new(line, sysStateCode, begintype, lineCount, calledWhenNormal, skipBeforeError, frames);
    }

    internal static ProcessState? RestoreNextStack(EmueraConsole? console, LabelDictionary dictionary, NextStack saved)
    {
        // Construct off to the side. Commit of the entire VM checkpoint will swap
        // the state and invalidate the context cache only after all pieces resolve.
        var labels = dictionary.GetAllLabels(false);
        var line = saved.Line?.Resolve(labels);
        if (saved.Line is not null && line is null) return null;
        var result = new ProcessState(console)
        {
            currentLine = line, sysStateCode = saved.SystemState, begintype = saved.Begin,
            lineCount = saved.LineCount, calledWhenNormal = saved.CalledWhenNormal,
            skipBeforeError = saved.SkipBeforeError
        };
        foreach (var frame in saved.Frames)
        {
            var call = CalledFunction.RestoreNextCall(dictionary, frame.Call, labels);
            if (call is null || frame.Function.Resolve(labels) is not FunctionLabelLine function ||
                !HasOnlyFrameValues(function) || !HasOnlyFrameValues(call.TopLabel) ||
                !HasOnlyFrameValues(call.CurrentLabel)) return null;
            result.functionList.Add(call);
            result.contextStack.Push(ExecutionContext.RestoreNextFrameValues(function, result.CurrentContext, frame.Values));
        }
        return result;
    }

    private static bool HasOnlyFrameValues(FunctionLabelLine? function) =>
        function is { hasPrivDynamicVar: false } && function.Arg?.Any(arg => arg.Identifier.IsReference) != true;
}
