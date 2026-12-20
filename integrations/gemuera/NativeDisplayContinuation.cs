#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

// A source review adds data here, not another input path. Callers must still
// use the existing Scroll player/gesture/one-submission gate.
internal static class NativeDisplayContinuation
{
    private const string Pack = "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";
    internal sealed record Step(NativeFrame Frame, NativeFrame Previous, long ParentForSuccessor, NativeSource Successor,
        NativeSource SuccessorDefinition, bool EntersQuestion);
    private sealed record Rule(NativeSource Wait, NativeSource Definition, NativeSource Previous,
        NativeSource Parent, int[] PageLines, NativeSource Successor, NativeSource SuccessorDefinition, bool EntersQuestion);
    private static readonly Rule[] Rules =
    [
        new(new("N01-374.ir39", 192, "NEWGAME_VERUP"), new("N01-374.ir39", 184, "NEWGAME_VERUP"),
            new("N01-374.ir39", 189, "NEWGAME_VERUP"), new("N01-425.ir39", 8, "EVENTFIRST"),
            [191, 192], new("N01-215.ir39", 1097, "ASK_YN"), new("N01-215.ir39", 1088, "ASK_YN"), true),
        new(new("N01-191.ir39", 357, "SHOW_CHARISMA"), new("N01-191.ir39", 335, "SHOW_CHARISMA"),
            new("N01-191.ir39", 195, "TODAYS_CHARISMA"), new("N01-191.ir39", 185, "TODAYS_CHARISMA"),
            [355, 356, 357], new("N01-436.ir39", 298, "EVENTTRAIN"), new("N01-436.ir39", 12, "EVENTTRAIN"), false)
    ];

    private static NativeSource WaitSource(NativeFrame f) => new(f.SourceFile, f.SourceLine, f.FunctionName);

    private static bool Continues(NativeFrame prior, NativeFrame next) =>
        !prior.Ended && !next.Ended && prior.Error is null && next.Error is null &&
        prior.RequestId >= 0 && next.RequestId > prior.RequestId &&
        next.SessionId == prior.SessionId && next.LoadEpoch == prior.LoadEpoch &&
        next.ContentEpoch == prior.ContentEpoch && next.Receipt is
            { IntentId: not null, Value: "", Origin: "external", Outcome: "handled", Progress: "next-wait" } ack &&
        ack.SessionId == prior.SessionId && ack.RequestId == prior.RequestId &&
        ack.Revision == prior.Revision && ack.DecisionId == prior.DecisionId && ack.SubmittedAt == WaitSource(prior) &&
        ack.FollowingRequestId == next.RequestId && ack.ObservedRevision == next.Revision;

    // Display provenance only. A related call is never permission to submit.
    internal static bool InScope(long id, long root, Func<long, NativePresentationInvocation?> lookup)
    {
        while (lookup(id) is { Entry: not null } call)
        {
            if (id == root) return true;
            // VM assigns monotonically increasing IDs, declaring parents first.
            if (call.ParentId is not { } parent || parent >= id) break;
            id = parent;
        }
        return false;
    }

    internal static long? NoticeRoot(NativeEvent? state, bool question,
        Func<long, NativePresentationInvocation?> lookup)
    {
        if (state is not { State: { } f, PresentationCall: { } call } || call.LoadEpoch != f.LoadEpoch ||
            lookup(call.Id) is not { Entry: { } entry } site ||
            entry.File != f.SourceFile || entry.Function != f.FunctionName ||
            NativeRegion.Resolve(entry)?.Revision != Pack) return null;
        // A verified prompt is a helper inside its caller. Unrelated sibling
        // functions are not equivalent just because they share an event loop.
        return question && site.ParentId is { } parent && lookup(parent)?.Entry is not null ? parent : call.Id;
    }

    // Supply the complete original interval, not a display-filtered subset.
    // No authorization is inferred from PRINTW, a blank value or a call name.
    internal static Step? ReviewedStep(NativeEvent previousState, NativeEvent currentState,
        IReadOnlyList<NativeEvent> between, Func<long, NativePresentationInvocation?> invocation)
    {
        if (previousState.State is not { } previous || currentState.State is not { } frame ||
            frame is not { Ended: false, Error: null, TrialScrollInput: true, RequestId: >= 0,
                DecisionId.Length: > 0, InputType: "EnterKey" or "AnyKey", TimeoutMs: <= 0, AuthorShowsTimer: false,
                Choices: { IsDefault: false, IsEmpty: true }, Region: { Status: "observed", ProfileId: "n01-tw-a-4910" } } ||
            !Continues(previous, frame) ||
            previousState.PresentationCall is not { } before || currentState.PresentationCall is not { } call ||
            before.LoadEpoch != frame.LoadEpoch || call.LoadEpoch != frame.LoadEpoch ||
            NativeRegion.Resolve(WaitSource(frame))?.Revision != Pack ||
            invocation(call.Id) is not { ParentId: { } parentId } current || invocation(parentId) is not { } parent)
            return null;

        foreach (var rule in Rules)
        {
            if (rule.Wait != WaitSource(frame) || rule.Previous != WaitSource(previous) ||
                rule.Definition != current.Entry || rule.Parent != parent.Entry)
                continue;
            long successorParent;
            if (rule.EntersQuestion)
            {
                if (before.Id != call.Id) return null;
                successorParent = call.Id;
            }
            else
            {
                if (before.Id != parentId || parent.ParentId is not { } morningId ||
                    invocation(morningId) is not { ParentId: { } trainId } morning ||
                    morning.Entry != new NativeSource("N01-436.ir39", 457, "GOODMORNING") ||
                    invocation(trainId)?.Entry != rule.SuccessorDefinition) return null;
                successorParent = trainId;
            }

            long seq = previousState.Sequence;
            int seen = 0;
            foreach (var entry in between)
            {
                if (entry.SessionId != frame.SessionId || entry.Sequence != ++seq ||
                    entry.Kind is "begin" or "clear" or "remove" or "trim" or "state")
                    return null;
                if (entry.Kind != "append") continue;
                if (entry.PresentationCall is not { } outputCall || outputCall.Id != call.Id ||
                    outputCall.LoadEpoch != call.LoadEpoch || entry.MenuBreaks is not null ||
                    entry.KojoSpans is { IsDefaultOrEmpty: false } || entry.Source is not { } source ||
                    source.File != rule.Wait.File || source.Function != rule.Wait.Function)
                    return null;
                int index = Array.IndexOf(rule.PageLines, source.Line);
                if (index < 0) return null;
                seen |= 1 << index;
            }
            return seq + 1 == currentState.Sequence && seen == (1 << rule.PageLines.Length) - 1
                ? new(frame, previous, successorParent, rule.Successor, rule.SuccessorDefinition, rule.EntersQuestion) : null;
        }
        return null;
    }

    // Report/stop after the single submission; this never authorizes feeding the successor.
    internal static bool ExpectedSuccessor(Step step, NativeEvent state, Func<long, NativePresentationInvocation?> invocation)
    {
        if (state.State is not { } next || state.PresentationCall is not { } call ||
            call.LoadEpoch != next.LoadEpoch || !Continues(step.Frame, next) ||
            WaitSource(next) != step.Successor || invocation(call.Id) is not { } actual ||
            actual.Entry != step.SuccessorDefinition)
            return false;
        return step.EntersQuestion ? actual.ParentId == step.ParentForSuccessor &&
            next.InputType == "IntValue" && next.Choices.Length == 2 :
            actual.Id == step.ParentForSuccessor && next.InputType is "EnterKey" or "AnyKey" &&
            next.TimeoutMs <= 0 && next.Choices.IsEmpty;
    }
}