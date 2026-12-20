#nullable enable
using System.Collections.Generic;
using System.Text.Json.Serialization;
using EraTW.Next.GEmuera;

namespace EraTW.Next.GEmuera
{
    // A call instance is evidence of execution ancestry, not by itself a
    // story segment or a proof that a player command produced a result.
    internal sealed record NativePresentationInvocation(long Id, long? ParentId, NativeSource? Entry);
    internal sealed record NativePresentationCall(long LoadEpoch, long Id,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        NativePresentationInvocation[]? NewInvocations = null);
}

namespace MinorShift.Emuera.GameProc
{
    internal sealed partial class ExecutionContext
    {
        // VM owner only, attached to the actual live invocation. In
        // particular each member of an event group gets its own context.
        private static long _nextPresentationId;
        private NativePresentationCall? _presentationCall;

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
                declarations[j] = new(id, next.Parent?._presentationCall?.Id, entry);
            }
            return current._presentationCall! with { NewInvocations = declarations };
        }
    }
}
