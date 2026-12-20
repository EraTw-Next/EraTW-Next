#nullable enable
using System.Collections.Generic;
using EraTW.Next.GEmuera;

namespace MinorShift.Emuera.GameProc
{
    internal sealed partial class ExecutionContext
    {
        // VM owner only, attached to the actual live invocation. In
        // particular each member of an event group gets its own context.
        private static long _nextPresentationId;
        private NativePresentationCall? _presentationCall;

        // A colour change materializes the preceding print buffer as a styled
        // part. Keep only the argument values and an opaque invocation identity,
        // never a reference back into the VM or a "last bar" across rows.
        internal sealed record SkillPrint(NativePresentationCall Owner, long Current, long Maximum);
        private SkillPrint? _skillPrint;

        internal static SkillPrint? CaptureSkillPrint()
        {
            if (!NextBridge.IsOwnerThread || !NextBridge.IsRecording ||
                GlobalStatic.Process?.State is not { CurrentLine.ParentLabelLine: { LabelName: "COLOR_BAR",
                    Position.LineNo: 101 } label, CurrentContext: { } color } ||
                !ReferenceEquals(color.Function, label)) return null;
            if (color._skillPrint is { } prior) return prior;
            if (color.argIntegers is not [_, var current, var maximum, 20, ..] || current < 0 || maximum <= 0 ||
                color.Parent is not { Function.LabelName: "PRINTLEVELBAR", Function.Position.LineNo: 1 } level ||
                level.Parent is not { Function.LabelName: "QOL_PRINTBAR",
                    Function.Position: { Filename: "N01-430.ir39", LineNo: 38 } } print ||
                print.Parent is not { Function.LabelName: "QOL_SKILLPROGRESSBAR",
                    Function.Position: { Filename: "N01-430.ir39", LineNo: 11 } } skill ||
                skill.Parent is not { Function.LabelName: "SOURCE_CHECK",
                    Function.Position.Filename: "N01-1190.ir39" } source ||
                source._presentationCall is not { } owner) return null;
            return color._skillPrint = new(owner, current, maximum);
        }

        internal bool OwnsSkillPrint(SkillPrint print) => ReferenceEquals(_presentationCall, print.Owner);

        internal static NativePresentationCall? CapturePresentationCall(long loadEpoch)
        {
            var state = GlobalStatic.Process?.State;
            if (state?.CurrentContext is not { } current ||
                state.CurrentLine?.ParentLabelLine is not { } label ||
                !ReferenceEquals(current.Function, label)) return null;
            if (current._presentationCall is { } previous && previous.LoadEpoch == loadEpoch)
                return previous;

            // Visit only the new tail of the real ancestry. Unchanged frames
            // reuse their existing identity; nothing retains a popped context.
            List<ExecutionContext> path = [];
            for (ExecutionContext? next = current; next is not null && next._presentationCall?.LoadEpoch != loadEpoch;
                next = next.Parent)
                path.Add(next);
            var declarations = new NativePresentationInvocation[path.Count];
            for (int i = path.Count - 1, j = 0; i >= 0; i--, j++)
            {
                var next = path[i];
                long id = checked(++_nextPresentationId);
                next._presentationCall = new(loadEpoch, id);
                var function = next.Function;
                var entry = function.Position is { LineNo: > 0 } pos
                    ? new NativeSource(pos.Filename ?? "", pos.LineNo, function.LabelName ?? "") : null;
                declarations[j] = new(id, next.Parent?._presentationCall?.Id, entry) {
                    SourceCheck = next.Parent is null && function.IsSystem && !function.IsEvent &&
                        !function.IsMethod && state.SystemState == SystemStateCode.Train_CallSourceCheck,
                    TrainStatus = next.Parent is null && function.IsSystem && !function.IsEvent &&
                        !function.IsMethod && state.SystemState == SystemStateCode.Train_CallShowStatus
                };
            }
            return current._presentationCall! with { NewInvocations = declarations };
        }
    }
}
