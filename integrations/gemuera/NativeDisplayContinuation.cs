#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

// A source review adds data here, not another input path. Callers must still
// use the existing Scroll player/gesture/one-submission gate.
internal static class NativeDisplayContinuation
{
    private const string Pack = "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";
    internal enum Report { None, Result, Settlement, Activity, Skill, Dice, StageEntry, SystemReport, NarratedActivity, StatusBulletin, StatusHandoff, Battle }
    internal sealed record Step(NativeFrame Frame, NativeFrame Previous, long ParentForSuccessor, NativeSource? Successor,
        NativeSource? SuccessorDefinition, bool EntersQuestion, Report Phase = Report.None, long OutputOwner = 0,
        long EchoSequence = -1, NativeFrame? PauseOrigin = null)
    {
        internal (long Loop, long Producer, long First, long Last)? EnvironmentPage { get; init; }
        internal bool IsEnvironmentOutput(NativeEvent row) => EnvironmentPage is { } page &&
            row.SessionId == Frame.SessionId && row.Sequence >= page.First && row.Sequence <= page.Last &&
            row.PresentationCall?.Id == OutputOwner && !string.IsNullOrWhiteSpace(row.Text);
        internal long[]? BattleRows { get; init; }
        internal bool IsBattleOutput(NativeEvent row) => row.SessionId == Frame.SessionId &&
            Phase == Report.Battle && BattleRows?.Contains(row.Sequence) == true;
    }
    private sealed record Rule(NativeSource Wait, NativeSource Definition, NativeSource Previous,
        NativeSource Parent, int[] PageLines, NativeSource Successor, NativeSource SuccessorDefinition, bool EntersQuestion);
    // Reviewed root-owned print + WAIT and its preceding empty line. This
    // shape is independent of which helper returned before the report.
    private static readonly (NativeSource Definition, int Blank, NativeSource Print) MorningReport =
        (new("N01-436.ir39", 12, "EVENTTRAIN"), 287, new("N01-436.ir39", 298, "EVENTTRAIN"));
    // Frozen Pack, N01-2947:70 and N01-2948:350 share 21 dynamic targets.
    // Keyed by definition, with every same-line text/format + newline + WAIT.
    // These sites identify candidates only. Nested calls (including ASK_DIARY)
    // cannot borrow the identity of a weather printer.
    private static readonly Dictionary<int, (string Function, int[] Stops)> WeatherReports = new()
    {
        [78] = ("CHANGE_WEATHER_SYSTEM_1",
            [99, 112, 124, 126, 135, 141, 151, 158, 160, 181, 183, 197, 203, 212, 247]),
        [314] = ("CHANGE_WEATHER_SYSTEM_2", [330, 337, 342, 350, 355, 363, 371, 376]),
        [457] = ("CHANGE_WEATHER_SYSTEM_3", [473, 483, 487, 497, 504, 535, 541, 545]),
        [612] = ("CHANGE_WEATHER_SYSTEM_4",
            [625, 629, 634, 641, 645, 650, 655, 662, 670, 676, 681, 685, 713, 722, 736,
             742, 749]),
        [817] = ("CHANGE_WEATHER_SYSTEM_5",
            [837, 841, 845, 853, 857, 865, 873, 877, 885, 893, 897, 902, 913, 917, 921,
             928, 932, 936, 940, 950, 954, 958, 965, 969, 973, 981, 990, 994, 1003, 1007,
             1011, 1020, 1024, 1038, 1042, 1050, 1054, 1059, 1087, 1096, 1110, 1116, 1123, 1128, 1132]),
        [1199] = ("CHANGE_WEATHER_SYSTEM_6",
            [1221, 1234, 1247, 1249, 1259, 1265, 1275, 1282, 1284, 1305, 1307, 1323, 1327, 1334, 1344,
             1348, 1357, 1384, 1386, 1395, 1407, 1409, 1427, 1436, 1440, 1447, 1457, 1461, 1470, 1505]),
        [1516] = ("CHANGE_WEATHER_SYSTEM_7", [1531, 1536, 1540, 1546, 1550, 1553, 1557, 1558]),
        [1584] = ("CHANGE_WEATHER_SYSTEM_8", [1602, 1608, 1612, 1618, 1622, 1628, 1632, 1638, 1642, 1664, 1673]),
        [1684] = ("CHANGE_WEATHER_SYSTEM_9",
            [1702, 1707, 1717, 1732, 1734, 1741, 1749, 1756, 1762, 1764, 1777, 1784, 1793, 1801, 1869,
             1873, 1877]),
        [1895] = ("CHANGE_WEATHER_SYSTEM_10",
            [1911, 1918, 1923, 1931, 1938, 1942, 1953, 1957, 1968, 1972, 1983, 1987, 1995, 1999, 2052]),
        [2074] = ("CHANGE_WEATHER_SYSTEM_11",
            [2090, 2096, 2110, 2114, 2121, 2125, 2132, 2136, 2142, 2146, 2151, 2206, 2211, 2215]),
        [2232] = ("CHANGE_WEATHER_SYSTEM_12", [2248, 2259, 2264, 2271, 2277, 2281, 2288, 2297, 2306]),
        [2372] = ("CHANGE_WEATHER_SYSTEM_13",
            [2390, 2394, 2398, 2406, 2410, 2418, 2426, 2430, 2438, 2446, 2450, 2455, 2510, 2515, 2519]),
        [2536] = ("CHANGE_WEATHER_SYSTEM_14",
            [2551, 2556, 2558, 2564, 2570, 2574, 2580, 2585, 2589, 2596, 2598, 2612, 2622, 2643]),
        [2654] = ("CHANGE_WEATHER_SYSTEM_15",
            [2676, 2682, 2686, 2691, 2696, 2702, 2706, 2714, 2718, 2724, 2728, 2732, 2743, 2747, 2760,
             2764, 2769, 2773, 2778, 2784, 2788, 2794, 2798, 2810, 2814, 2819, 2843, 2852, 2866, 2872,
             2879]),
        [2890] = ("CHANGE_WEATHER_SYSTEM_16", [2915, 2919, 2925, 2929, 2940, 2944, 2949, 2953, 2970, 2980]),
        [2993] = ("CHANGE_WEATHER_SYSTEM_21",
            [3028, 3032, 3038, 3043, 3047, 3052, 3063, 3067, 3072, 3076, 3082, 3086, 3108, 3112, 3117,
             3129, 3140]),
        [3153] = ("CHANGE_WEATHER_SYSTEM_17", [3168, 3178]),
        [3195] = ("CHANGE_WEATHER_SYSTEM_18", [3210, 3219, 3229, 3233, 3239, 3248, 3252]),
        [3272] = ("CHANGE_WEATHER_SYSTEM_19", [3287]),
        [3309] = ("CHANGE_WEATHER_SYSTEM_20",
            [3326, 3331, 3335, 3343, 3348, 3352, 3358, 3362, 3383, 3392, 3406, 3412, 3419]),
    };
    private static readonly NativeSource Status = new("N01-1077.ir39", 8, "SHOW_STATUS");
    private static readonly NativeSource Visitor = new("N01-503.ir39", 1, "来訪フラグ");
    private static readonly NativeSource VisitorPrint = Visitor with { Line = 114 };
    private static readonly NativeSource Today = new("N01-191.ir39", 185, "TODAYS_CHARISMA");
    private static readonly NativeSource TodayPrint = Today with { Line = 195 };
    private static readonly NativeSource Morning = new("N01-436.ir39", 457, "GOODMORNING");
    private static readonly Rule VersionPage =
        new(new("N01-374.ir39", 192, "NEWGAME_VERUP"), new("N01-374.ir39", 184, "NEWGAME_VERUP"),
            new("N01-374.ir39", 189, "NEWGAME_VERUP"), new("N01-425.ir39", 8, "EVENTFIRST"),
            [191, 192], new("N01-215.ir39", 1097, "ASK_YN"), new("N01-215.ir39", 1088, "ASK_YN"), true);
    private static readonly Rule[] Rules =
    [
        VersionPage,
        new(new("N01-191.ir39", 357, "SHOW_CHARISMA"), new("N01-191.ir39", 335, "SHOW_CHARISMA"),
            TodayPrint, Today,
            [355, 356, 357], MorningReport.Print, MorningReport.Definition, false)
    ];

    private static NativeSource WaitSource(NativeFrame f) => new(f.SourceFile, f.SourceLine, f.FunctionName);

    private static bool Continues(NativeFrame prior, NativeFrame next) => Settled(prior, next, "");

    private static bool Settled(NativeFrame prior, NativeFrame next, string value) =>
        !prior.Ended && !next.Ended && prior.Error is null && next.Error is null &&
        prior.RequestId >= 0 && next.RequestId > prior.RequestId &&
        next.SessionId == prior.SessionId && next.LoadEpoch == prior.LoadEpoch &&
        next.ContentEpoch == prior.ContentEpoch && next.Receipt is
            { IntentId: not null, Origin: "external", Outcome: "handled", Progress: "next-wait" } ack &&
        ack.Value == value && ack.SessionId == prior.SessionId && ack.RequestId == prior.RequestId &&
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

    // An engine callback can return and leave its Region.Action sample
    // visible during a later callback. Only the active VM ancestry identifies
    // the execution owning a wait. Never turn an evicted parent into a root.
    internal static long? ExecutionRoot(long? start, Func<long, NativePresentationInvocation?> lookup)
    {
        while (start is long id && lookup(id) is { Entry: { } at } call &&
            NativeRegion.Resolve(at)?.Revision == Pack)
        {
            if (call.ParentId is not long parent) return id;
            if (parent >= id) break;
            start = parent;
        }
        return null;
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

    // -1 denotes generic dispatch, not an actor number or SELECTCOM.
    // The dispatcher, resolver and actual called definition must all match.
    private static bool GenericCommand(KojoContext part) =>
        part is { Route: "native-generic", Voice.Kind: "unknown", Source.Revision: Pack,
            CommandRequestId: >= 0, Author: { Resolver.Revision: Pack } author,
            SelectedBranch: { Event: "COMMAND", Number: -1,
                Dispatcher: { Function: "KOJO_MESSAGE_SEND", Revision: Pack },
                Destination: { Revision: Pack } target } branch } &&
        branch.DispatcherId < author.CallId && author.CallId < part.CallId &&
        target.File == part.Source.File && target.Function == part.Source.Function &&
        target.DefinitionLine == part.Source.DefinitionLine;

    // The resolver may call an author wrapper before TRAIN_MESSAGE. Bind
    // the nearest real dispatcher, never a sibling under the same root.
    private static bool CommandDispatcher(NativePresentationInvocation train, long root,
        KojoSource selected, Func<long, NativePresentationInvocation?> lookup)
    {
        var current = train;
        while (current.ParentId is long id && id < current.Id && id > root &&
            lookup(id) is { Entry: { } entry } parent)
        {
            if (entry.Function == "KOJO_MESSAGE_SEND")
                return entry.File == selected.File && entry.Line == selected.DefinitionLine;
            current = parent;
        }
        return false;
    }

    // Bind the actual dynamically selected command formatter, not a name
    // prefix. A direct print must belong to that very invocation. A nested
    // helper still needs independently reviewed output provenance.
    private static bool GenericActionResult(NativeEvent row, RegionAction action, string submitted,
        NativePresentationInvocation wait, long root, Func<long, NativePresentationInvocation?> lookup)
    {
        if (action.After is null || action.Function != "COM" + submitted ||
            wait.Entry is not { File: "N01-1220.ir39", Function: "TRAIN_MESSAGE", Line: 2 } ||
            row.PresentationCall is not { } writer || lookup(writer.Id) is not { ParentId: long caller,
                Entry: { Line: > 0 } printer } || row.Line?.Reviewed is not null ||
            row.Kojo is not { Phase: "display", Boundary: "append", Event: "COMMAND", EventNumber: -1,
                Route: "native-generic", Author: { Result: 1 } resolver, ParentCallId: long parent } trace ||
            trace.CommandRequestId != action.RequestId || parent <= resolver.CallId || parent >= trace.CallId ||
            CommandLine(row) is not { } part || part.Author != resolver || part.RootId != trace.RootId ||
            part.CallId != trace.CallId || part.Epoch != trace.Epoch || trace.Source.Revision != Pack ||
            trace.Source.File != printer.File || trace.Source.Function != printer.Function ||
            trace.Source.DefinitionLine != printer.Line || trace.Source.Line != row.Source?.Line ||
            part.SelectedBranch is not { } branch || branch.DispatcherId != trace.RootId ||
            !CommandDispatcher(wait, root, branch.Dispatcher, lookup))
            return false;

        string handler = "MESSAGE_" + action.Function;
        if (caller == wait.Id)
            return printer.Function == handler && trace.Source.Line > printer.Line &&
                trace.Disposition is "unknown" or "original";
        return printer is { File: "N01-365.ir39", Function: "自由行動内容_5", Line: 26 } &&
            row.Source?.Line == 87 && string.IsNullOrEmpty(resolver.DisplayName) &&
            lookup(caller) is { ParentId: long train, Entry: { File: "N01-1221.ir39", Line: > 0 } entry } &&
            train == wait.Id && entry.Function == handler;
    }

    // A reviewed result may have multiple physical sentences. Only the
    // producer's explicit command-output spans may extend that exact dispatch.
    // A new writer, actor, answer or unclassified substring ends the proof.
    private static KojoContext? CommandLine(NativeEvent row, KojoContext? anchor = null)
    {
        if (row.KojoSpans is not { IsDefaultOrEmpty: false } spans) return null;
        var first = anchor ?? spans[0].Context;
        int offset = 0;
        foreach (var span in spans)
        {
            var part = span.Context;
            if (span.Start != offset || span.Length <= 0 || span.Length > row.Text.Length - offset ||
                !GenericCommand(part) || part.Answer is not null || part.Voice.CharacterNumber is not null ||
                part.Disposition is not ("unknown" or "original") || part.RootId != first.RootId ||
                part.CallId != first.CallId || part.Author != first.Author || part.SelectedBranch != first.SelectedBranch ||
                part.CommandRequestId != first.CommandRequestId || part.Epoch != first.Epoch ||
                anchor is not null && part.Voice != KojoVoice.Command) return null;
            offset += span.Length;
        }
        return offset == row.Text.Length ? first : null;
    }

    // Prove the current no-value pause at creation. A callback can return
    // before Publish. Its output is still in (After, Through], in cursor order.
    // A later mutation, an incomplete interval or another request disqualifies it.
    private static bool Sealed(NativeEvent previous, NativeEvent state, NativeFrame frame,
        IReadOnlyList<NativeEvent> rows, NativeDisplayBarrier barrier)
    {
        if (barrier.Request != frame.RequestId || barrier.After != previous.Sequence ||
            barrier.Through <= barrier.After || barrier.Through >= state.Sequence ||
            frame.InputType != "EnterKey" || frame.InputActor.Kind != "player" ||
            barrier.LastWriter is null || !(barrier.Origin == "script-wait" && barrier.Site == WaitSource(frame) ||
                barrier.Origin == "action-end" && barrier.Site is null)) return false;
        long cursor = barrier.After;
        long? writer = null;
        foreach (var e in rows)
        {
            // The cursor checks contiguous sequence numbers and omits only
            // kojo diagnostics. No new display mutation may follow the fence.
            if (e.SessionId != frame.SessionId || e.Sequence <= cursor || e.Sequence > barrier.Through ||
                e.Kind is not ("append" or "remove") || e.MenuBreaks is { IsDefaultOrEmpty: false })
                return false;
            cursor = e.Sequence;
            if (e.Kind == "append" && !string.IsNullOrWhiteSpace(e.Text)) writer = e.PresentationCall?.Id;
        }
        return writer == barrier.LastWriter;
    }

    // Resolve physical retractions inside this sealed interval only. A remove
    // has no call ID. It must immediately follow both indicator rows from
    // one actual movement invocation and cannot reach older screen content.
    private static IReadOnlyList<NativeEvent>? EffectiveReports(IReadOnlyList<NativeEvent> rows,
        long root, long load, Func<long, NativePresentationInvocation?> lookup, long? returningRoot = null)
    {
        if (!rows.Any(e => e.Kind == "remove")) return rows;
        var kept = new List<NativeEvent>(rows.Count);
        for (int index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.Kind == "append") { kept.Add(row); continue; }
            if (row.Kind != "remove" || row.Count != 2 || kept.Count < 2 || row.Kojo is not null ||
                !ReferenceEquals(kept[^2], rows[index - 2]) || !ReferenceEquals(kept[^1], rows[index - 1]) ||
                row.Source is not { File: "N01-258.ir39", Function: "CHARA_MOVEMENT", Line: 89 } remove ||
                kept[^1].PresentationCall is not { } call || lookup(call.Id)?.Entry != (remove with { Line = 7 }) ||
                ExecutionRoot(call.Id, lookup) is not long owner || owner != root && owner != returningRoot) return null;
            for (int i = kept.Count - 2; i < kept.Count; i++)
            {
                var part = kept[i];
                if (part.Source != (remove with { Line = 9 }) || part.PresentationCall is not { } printed ||
                    printed.Id != call.Id || printed.LoadEpoch != load || part.Line is not { PlainText: true, Reviewed: null } ||
                    part.Kojo is not null || part.KojoSpans is { IsDefaultOrEmpty: false } ||
                    string.IsNullOrWhiteSpace(part.Text) != (i == kept.Count - 2)) return null;
            }
            kept.RemoveRange(kept.Count - 2, 2);
        }
        return kept;
    }

    private static bool MorningBulletin(NativePresentationInvocation wait, long root, long load,
        NativeSource stop, IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup)
    {
        if (lookup(root)?.Entry != MorningReport.Definition) return false;
        // The clock, visitor and month can each be the first report after setup.
        if (stop is { File: "N01-2948.ir39", Function: "CHANGE_MONTH", Line: 29 })
            return wait.ParentId == root && wait.Entry == (stop with { Line = 8 }) &&
                DirectPrints(rows, 0, wait.Id, load, stop, stop.Line);
        if (WeatherRoute(wait, root, stop, lookup))
            return WeatherText(rows, 0, wait.Id, load, stop);
        if (stop == MorningReport.Print)
            return wait.Id == root && rows.Count > 1 &&
                ReportRow(rows[0], root, load, MorningReport.Definition with { Line = MorningReport.Blank }) &&
                string.IsNullOrWhiteSpace(rows[0].Text) && rows.Skip(1).All(row => ReportRow(row, root, load, stop));
        // The direct EVENTTRAIN visitor helper has other waits and a role
        // dispatch. Only its reviewed format/newline/WAIT closes this report.
        if (stop == VisitorPrint)
            return wait.Entry == Visitor && wait.ParentId == root && rows.Count == 1 &&
                rows[0] is { Kind: "append", Kojo: null, PresentationCall: { } print,
                    Line: { PlainText: true, IsLogicalLine: true, IsLineEnd: true, Reviewed: null } } report &&
                report.Source == stop && print.Id == wait.Id && print.LoadEpoch == load &&
                report.KojoSpans is not { IsDefaultOrEmpty: false } && !string.IsNullOrWhiteSpace(report.Text);
        if (stop != TodayPrint || wait.Entry != Today || wait.ParentId is not long morning ||
            lookup(morning) is not { ParentId: long eventId } owner || owner.Entry != Morning ||
            eventId != root) return false;
        int lastMorningLine = 0;
        bool printedToday = false;
        foreach (var row in rows)
        {
            if (row.Kind != "append" || row.Source is not { } site || row.Kojo is not null ||
                row.KojoSpans is { IsDefaultOrEmpty: false } || row.Line is not { PlainText: true, Reviewed: null } ||
                row.PresentationCall is not { } call || call.LoadEpoch != load) return false;
            if (string.IsNullOrWhiteSpace(row.Text))
            {
                if (ReferenceEquals(row, rows[0]) && ExecutionRoot(call.Id, lookup) == root) continue;
                return false;
            }
            if (!printedToday && call.Id == morning && site.Line is (563 or 579) &&
                site.Line > lastMorningLine && site == (Morning with { Line = site.Line }))
                lastMorningLine = site.Line;
            else if (lastMorningLine == 579 && call.Id == wait.Id && site == TodayPrint) printedToday = true;
            else return false;
        }
        return printedToday;
    }

    // Every physical row needs full provenance. A lead can remain pending
    // only inside this sealed interval, until the actual report closes.
    private static KojoContext? InterludeLine(NativeEvent row, NativeSource definition, long epoch, bool arrival,
        out bool lead)
    {
        lead = false;
        if (row.KojoSpans is not { IsDefaultOrEmpty: false } spans) return null;
        var end = spans[^1].Context;
        // The arrival report closes its own print buffer at the same WAIT.
        // Classify the whole sealed line only, never the individual lead.
        bool closedArrival = arrival && end.Voice == KojoVoice.InterludeLead &&
            row.Line is { IsLogicalLine: true, IsLineEnd: true } &&
            spans.All(s => s.OriginOffset == 0 && s.Context.Source == end.Source &&
                s.Context.Voice == KojoVoice.InterludeLead);
        if (end.Source.Line != row.Source?.Line) return null;
        if (end.Voice != KojoVoice.Interlude && !closedArrival)
        {
            if (row.Line is not { IsLogicalLine: true, IsLineEnd: true } ||
                !spans.All(s => s.Context.Voice == KojoVoice.InterludeLead)) return null;
            lead = true;
        }
        int offset = 0;
        foreach (var span in spans)
        {
            var c = span.Context;
            if (span.Start != offset || span.Length <= 0 || span.Length > row.Text.Length - offset ||
                span.OriginOffset < 0 || char.IsLowSurrogate(row.Text[offset]) ||
                char.IsHighSurrogate(row.Text[offset + span.Length - 1]) ||
                c is not { RootId: > 0, CallId: > 0, FragmentId: > 0, Route: "reviewed-print",
                    SelectedBranch: null, Answer: null, Author: null, ResultCommand: null,
                    Disposition: "unknown", Source.Revision: Pack } ||
                c.Epoch != epoch || c.RootId != end.RootId || c.CallId != end.CallId ||
                c.Source.File != definition.File || c.Source.Function != definition.Function ||
                c.Source.DefinitionLine != definition.Line || c.Source.Line <= definition.Line ||
                c.Voice != KojoVoice.InterludeLead && c.Voice != KojoVoice.Interlude) return null;
            offset += span.Length;
        }
        return offset == row.Text.Length ? end : null;
    }

    // Only an acknowledged encounter may leave a blank in its own
    // invocation while returning. Never discard a visible character line.
    private static bool EncounterTail(NativeEvent? consumed, NativeEvent row, NativeSource writer)
    {
        if (consumed is not { State: { InputType: "EnterKey" or "AnyKey", TimeoutMs: <= 0,
                Choices.IsEmpty: true } prior, PresentationCall: { } read } ||
            read.Id != row.PresentationCall?.Id || read.LoadEpoch != prior.LoadEpoch ||
            row.KojoSpans is not { IsDefaultOrEmpty: false } spans) return false;
        var first = spans[0].Context;
        if (consumed.Kojo is { } previous && (previous.RootId != first.RootId || previous.CallId != first.CallId) ||
            row.Kojo is { } trace && (trace.RootId != first.RootId || trace.CallId != first.CallId)) return false;
        return spans.All(s => s.Length > 0 && s.Context.Voice == KojoVoice.Encounter &&
            s.Context.Epoch == prior.ContentEpoch && s.Context.RootId == first.RootId &&
            s.Context.CallId == first.CallId && s.Context.Answer is null &&
            s.Context.Source.Revision == Pack && s.Context.Source.File == writer.File &&
            s.Context.Source.Function == writer.Function && s.Context.Source.DefinitionLine == writer.Line);
    }

    private static bool StatusBulletin(NativePresentationInvocation wait, long root, NativeFrame frame,
        NativeSource stop, IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup,
        NativeEvent? consumed)
    {
        if (lookup(root) is not { TrainStatus: true, Entry.Function: "SHOW_STATUS" } ||
            wait.Entry is not { } entry || entry.File != stop.File || entry.Function != stop.Function)
            return false;
        // Only the weather update's own report in the native time-change
        // stage. Neither a changed watch value nor plain prose is authority.
        if (WeatherRoute(wait, root, stop, lookup))
        {
            int first = rows.Count > 0 && StatusBlank(rows[0], root, frame.LoadEpoch) ? 1 : 0;
            return consumed?.PresentationCall is { } priorWait && priorWait.LoadEpoch == frame.LoadEpoch &&
                ExecutionRoot(priorWait.Id, lookup) == root && WeatherText(rows, first, wait.Id, frame.LoadEpoch, stop);
        }
        long? last = null;
        (long Writer, long Root, long Call)? pending = null;
        foreach (var row in rows)
        {
            if (row.Kind != "append" || row.Line is not { PlainText: true, Reviewed: null } ||
                row.Source is not { } site || row.PresentationCall is not { } call ||
                call.LoadEpoch != frame.LoadEpoch || ExecutionRoot(call.Id, lookup) != root ||
                lookup(call.Id)?.Entry is not { } writer || writer.File != site.File ||
                writer.Function != site.Function || site.Line <= writer.Line) return false;
            if (pending is { } open && call.Id != open.Writer && call.Id != wait.Id) return false;
            if (string.IsNullOrWhiteSpace(row.Text))
            {
                if (row.Kojo is null && row.KojoSpans is not { IsDefaultOrEmpty: false }) continue;
                if (last.HasValue || call.Id == wait.Id || !EncounterTail(consumed, row, writer))
                    return false;
                continue;
            }
            if (row.Kojo is not null) return false;
            // A seasonal report in the outgoing visit is supporting output,
            // never permission to advance by itself. The incoming visit must
            // still end in a fully covered interlude under the same renewal.
            if (site is { Function: "SEASONAL", Line: 104 } &&
                row.KojoSpans is not { IsDefaultOrEmpty: false } &&
                wait.ParentId is long renewal && lookup(renewal)?.Entry?.Function == "INFO_RENEW_TARGET" &&
                lookup(call.Id)?.ParentId is long meeting &&
                lookup(meeting) is { Entry.Function: "FIRSTMEETTODAY", ParentId: long visit } &&
                visit != wait.Id && lookup(visit)?.ParentId == renewal)
            {
                last = call.Id;
                continue;
            }
            else
            {
                bool arrival = last is null && ReferenceEquals(row, rows[^1]) && call.Id == wait.Id &&
                    site == stop && site is { File: "N01-500.ir39", Function: "AFFAIR_DISCLOSURE", Line: 504 } &&
                    wait.ParentId is long owner && lookup(owner)?.Entry?.Function == "INFO_RENEW_TARGET";
                if (InterludeLine(row, writer, frame.ContentEpoch, arrival, out bool lead) is not { } part)
                    return false;
                if (pending is { } prior && call.Id == prior.Writer &&
                    (part.RootId != prior.Root || part.CallId != prior.Call)) return false;
                if (lead)
                {
                    // Only the actual writer or its direct caller within this
                    // target renewal may supply uncommitted introductory rows.
                    if (call.Id != wait.Id && (wait.ParentId != call.Id || call.Id >= wait.Id ||
                        lookup(call.Id)?.ParentId is not long updateOwner ||
                        lookup(updateOwner)?.Entry?.Function != "INFO_RENEW_TARGET")) return false;
                    pending = (call.Id, part.RootId, part.CallId);
                }
                else if (pending.HasValue)
                {
                    if (call.Id != wait.Id || site != stop) return false;
                    pending = null;
                }
            }
            last = call.Id;
        }
        return last == wait.Id && !pending.HasValue;
    }

    private static readonly NativeSource MovementLoop = new("N01-258.ir39", 7, "CHARA_MOVEMENT");
    private static readonly NativeSource EnvironmentBase = new("N01-253.ir39", 1, "BASE自然変動");

    // This is continuity evidence only. The command has already returned.
    private static bool SameMovementAction(NativeFrame prior, NativeFrame next) =>
        prior.Region?.Action is { RequestId: >= 0, Source.Revision: Pack } old &&
        next.Region?.Action is { After: not null, FollowingRequestId: null } action &&
        action.RequestId == old.RequestId && action.Function == old.Function && action.Source == old.Source;

    // The player may have finished reading an encounter immediately before
    // EVENTCOMEND. Only this fresh movement bulletin can use that handoff.
    // The retained receipt settled the reading, never the timer itself.
    private static bool MovementPause(NativeEvent? origin, NativeEvent transition, NativeFrame next,
        long root, Func<long, NativePresentationInvocation?> lookup)
    {
        if (origin?.State is not { } submitted || !SameMovementAction(submitted, next) ||
            transition.State is not { InputType: "EnterKey", TimeoutMs: 100, SourceFile: "N01-438.ir39",
                FunctionName: "EVENTCOMEND", SourceLine: 451 } pause ||
            !TimedTransition(transition) || !SameMovementAction(pause, next)) return false;
        if (AfterPause(origin, transition, next, root, lookup)) return true;
        return origin is { State: { InputType: "EnterKey", TimeoutMs: <= 0, AuthorShowsTimer: false,
                DecisionId.Length: > 0, InputActor.Kind: "player", Choices.IsEmpty: true } read,
                PresentationCall: { } source } && source.LoadEpoch == read.LoadEpoch &&
            Continues(read, pause) && pause.Revision > read.Revision &&
            pause.Receipt is { } ack && ack.IntentId != read.Receipt?.IntentId &&
            transition.PresentationCall is { } timer && ExecutionRoot(source.Id, lookup) is long earlier &&
            earlier < timer.Id && timer.Id < root && ExecutionRoot(timer.Id, lookup) == timer.Id &&
            lookup(timer.Id)?.Entry == (WaitSource(pause) with { Line = 8 }) &&
            pause.SessionId == next.SessionId && pause.LoadEpoch == next.LoadEpoch &&
            pause.ContentEpoch == next.ContentEpoch && pause.RequestId < next.RequestId &&
            pause.Revision < next.Revision && next.Receipt is { } carried &&
            (carried with { Before = null, After = null }) == (ack with { Before = null, After = null });
    }

    private static bool MovementProgress(Step prior, NativeFrame frame, long root) =>
        prior.ParentForSuccessor == root && SameMovementAction(prior.Frame, frame) &&
        frame.Revision > prior.Frame.Revision && Continues(prior.Frame, frame) &&
        frame.Receipt?.IntentId != prior.Frame.Receipt?.IntentId;

    private static Step? EnvironmentReport(NativeEvent? origin, NativeEvent previous, NativeFrame frame,
        NativePresentationInvocation wait, long root, NativeDisplayBarrier barrier, IReadOnlyList<NativeEvent> rows,
        Func<long, NativePresentationInvocation?> lookup, Step? prior)
    {
        if (previous.State is not { } before || barrier.Site is not { } stop || barrier.LastWriter != wait.Id ||
            rows.Count == 0 || lookup(root)?.Entry != Status || frame.ButtonSurface is not null ||
            frame.Primitive is not null) return null;
        long producer = wait.Id;
        if (wait.Entry == ColorReport)
        {
            if (stop != (ColorReport with { Line = 77 }) || wait.ParentId is not long caller ||
                barrier.ReportCaller is not { Line: 341 or 345 or 348 or 356 or 376 or 378 } site ||
                site != (EnvironmentBase with { Line = site.Line })) return null;
            producer = caller;
        }
        else if (stop.Line is not (231 or 235 or 239 or 243 or 249 or 252 or 257 or 261) ||
            stop != (EnvironmentBase with { Line = stop.Line })) return null;
        if (lookup(producer) is not { ParentId: long wrapper, Entry: { } definition } || definition != EnvironmentBase ||
            lookup(wrapper) is not { ParentId: long loop, Entry: { File: "N01-260.ir39", Line: 18 } } ||
            lookup(loop) is not { ParentId: long clock, Entry: { } movement } || movement != MovementLoop ||
            lookup(clock) is not { ParentId: long status, Entry: { File: "N01-1077.ir39",
                Function: "INFO_TIME_PASSING", Line: 876 } } || status != root) return null;

        int first = 0;
        NativeFrame? pauseOrigin = null;
        if (rows[0].PresentationCall?.Id == loop)
        {
            // The indicator wraps into two physical rows. Both may be marked
            // line-end. Neither is part of the report or a new input.
            var header = MovementLoop with { Line = 9 };
            if (rows.Count < 3 || !ReportRow(rows[0], loop, frame.LoadEpoch, header) ||
                !ReportRow(rows[1], loop, frame.LoadEpoch, header) ||
                !string.IsNullOrWhiteSpace(rows[0].Text) || string.IsNullOrWhiteSpace(rows[1].Text) ||
                !MovementPause(origin, previous, frame, root, lookup)) return null;
            first = 2;
            pauseOrigin = origin!.State;
        }
        else if (prior is not { Phase: Report.StatusBulletin, EnvironmentPage: { } page } ||
            !ReferenceEquals(prior.Frame, before) || page.Loop != loop || page.Producer != producer ||
            !MovementProgress(prior, frame, root) || wait.Id <= prior.OutputOwner) return null;

        if (!DirectPrints(rows, first, wait.Id, frame.LoadEpoch, stop, stop.Line)) return null;
        return new(frame, before, root, null, null, false, Report.StatusBulletin, wait.Id, PauseOrigin: pauseOrigin)
        {
            EnvironmentPage = (loop, producer, rows[first].Sequence, rows[^1].Sequence)
        };
    }

    // The movement indicator belongs to the enclosing execution. The
    // suspended writer itself must have printed only reviewed narration.
    private static bool NarratedActivity(NativePresentationInvocation wait, long root, NativeFrame frame,
        IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup, Step? prior)
    {
        if (rows.Count == 0 || lookup(root)?.Entry?.Function != "SHOW_STATUS" ||
            wait.Entry is not { } writer || writer.Function != frame.FunctionName || writer.File != frame.SourceFile ||
            rows[0].PresentationCall is not { } first) return false;
        int header = first.Id == wait.Id ? 0 : 2;
        long movement = first.Id;
        if (header == 0 && prior is { Phase: Report.StatusBulletin, EnvironmentPage: { } page })
        {
            // The weather printer returned. Only a later sibling in this
            // exact loop may supply the reviewed movement narration below.
            if (!MovementProgress(prior, frame, root) || frame.SourceLine != 254 ||
                writer is not { File: "N01-261.ir39", Line: 203 } || wait.ParentId is not long parent ||
                parent <= prior.OutputOwner || lookup(parent) is not { ParentId: long loop,
                    Entry: { File: "N01-261.ir39", Line: 15 } } || loop != page.Loop ||
                rows.Any(r => r.Source?.Line != 216)) return false;
            movement = loop;
        }
        else if (header == 0)
        {
            // The loop prints its heading once. Only the next iteration of
            // this same live loop can reuse the preceding page's provenance.
            if (prior is not { Phase: Report.NarratedActivity } || prior.ParentForSuccessor != root ||
                lookup(prior.OutputOwner) is not { ParentId: long last, Entry: { } old } || old != writer ||
                lookup(last) is not { ParentId: long owner, Entry: { } handler } ||
                wait.ParentId is not long current || current <= prior.OutputOwner ||
                lookup(current) is not { ParentId: long loop, Entry: { } next } ||
                loop != owner || handler != next) return false;
            movement = owner;
        }
        if (rows.Count <= header || !InScope(wait.Id, movement, lookup) ||
            lookup(movement)?.Entry != new NativeSource("N01-258.ir39", 7, "CHARA_MOVEMENT")) return false;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Kind != "append" || row.PresentationCall is not { } call || call.LoadEpoch != frame.LoadEpoch ||
                row.Line is not { PlainText: true } line || row.Source is not { } at ||
                string.IsNullOrWhiteSpace(row.Text) != (header > 0 && i == 0)) return false;
            if (i < header)
            {
                if (call.Id != movement || at is not { File: "N01-258.ir39", Function: "CHARA_MOVEMENT", Line: 9 } ||
                    line.Reviewed is not null || row.Kojo is not null || row.KojoSpans is { IsDefaultOrEmpty: false })
                    return false;
                continue;
            }
            // ReviewedLine binds an original, whole-line narrator statement
            // when ResultCommand is null. A target never identifies a speaker.
            if (call.Id != wait.Id || row.Kojo is not null ||
                line.Reviewed is not { ResultCommand: null, Statement: { Revision: Pack } print } ||
                print.File != writer.File || print.Function != writer.Function || print.DefinitionLine != writer.Line ||
                at.File != print.File || at.Function != print.Function || at.Line != print.Line ||
                row.KojoSpans is { IsDefaultOrEmpty: false } spans && spans.Any(s =>
                    s.Context is not { Disposition: "original", Voice.Kind: "narrator", Voice.CharacterNumber: null,
                        Answer: null, ResultCommand: null, SelectedBranch: null } ||
                    s.Context.Source != print || s.Context.Epoch != frame.ContentEpoch)) return false;
        }
        return true;
    }

    // Origin never classifies prose. Check the full page against the actual
    // reporting stage, result evidence and structured presentation objects.
    private static Report ReviewReport(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        long root, NativeDisplayBarrier barrier, IReadOnlyList<NativeEvent> rows,
        Func<long, NativePresentationInvocation?> lookup, out long outputOwner)
    {
        outputOwner = wait.Id;
        if (previous.State is not { } prior || frame.SessionId != prior.SessionId ||
            frame.LoadEpoch != prior.LoadEpoch || frame.ContentEpoch != prior.ContentEpoch ||
            frame.RequestId <= prior.RequestId ||
            wait.Entry is not { } at || at.File != frame.SourceFile || at.Function != frame.FunctionName ||
            frame.Receipt is not { Origin: "external", IntentId: not null, Outcome: "handled", Progress: "next-wait" } ack)
            return Report.None;

        var before = ExecutionRoot(previous.PresentationCall?.Id, lookup);
        var action = frame.Region?.Action;
        bool sameCommand = action is { Source.Revision: Pack } &&
            prior.Region?.Action is { } old && old.RequestId == action.RequestId &&
            old.Function == action.Function && old.Source == action.Source;
        Report phase;
        if (barrier.Origin == "action-end")
        {
            // This pause belongs to the completed engine settlement, not to
            // whatever program counter is visible when the mailbox publishes.
            if (before is not long completed || lookup(completed)?.SourceCheck != true ||
                !sameCommand || action?.After is null) return Report.None;
            outputOwner = completed;
            phase = Report.Settlement;
        }
        else if (wait.Id == root && lookup(root)?.SourceCheck == true &&
            rows.Any(row => row.PresentationCall?.SkillBar is not null))
            phase = Report.Skill;
        else if (lookup(root)?.SourceCheck == true &&
            action is { FollowingRequestId: null, Source.Revision: Pack } &&
            (action.RequestId == prior.RequestId || sameCommand && before == root))
            phase = Report.Result;
        else if (ActivityRoute(wait, root, lookup))
            phase = Report.Activity;
        else return Report.None;
        bool opening = phase == Report.Result && action?.RequestId == prior.RequestId;
        if (!opening && !Continues(prior, frame)) return Report.None;

        bool seen = false, heading = false;
        KojoContext? resultAnchor = null;
        int transient = 0;
        long? title = null;
        foreach (var e in rows)
        {
            if (e.Kind == "remove")
            {
                // The owner journal counts physical rows. The only reviewed
                // retraction here removes the immediately preceding motion
                // indicators. It cannot retract a result or an older page.
                if (e.Count <= 0 || e.Count > transient ||
                    e.Source is not { File: "N01-258.ir39", Function: "CHARA_MOVEMENT", Line: 89 })
                    return Report.None;
                transient -= e.Count;
                continue;
            }
            if (phase == Report.Activity &&
                e.Source is { File: "N01-258.ir39", Function: "CHARA_MOVEMENT", Line: 9 } &&
                e.PresentationCall is { } move && move.LoadEpoch == frame.LoadEpoch &&
                lookup(move.Id)?.Entry == new NativeSource("N01-258.ir39", 7, "CHARA_MOVEMENT") &&
                ExecutionRoot(move.Id, lookup) == root && e.KojoSpans is not { IsDefaultOrEmpty: false })
            {
                ++transient;
                continue;
            }
            transient = 0;
            if (string.IsNullOrWhiteSpace(e.Text) && e.KojoSpans is not { IsDefaultOrEmpty: false }) continue;
            if (opening && ReferenceEquals(e, rows[0]) && e.Sequence == previous.Sequence + 1 &&
                e.Source is (null or { File: "", Line: <= 0 }) && e.PresentationCall is null &&
                e.KojoSpans is not { IsDefaultOrEmpty: false } && e.Line is { PlainText: true } &&
                e.Text == ack.Value) continue;
            if (e.PresentationCall is not { } call || call.LoadEpoch != frame.LoadEpoch ||
                lookup(call.Id)?.Entry is not { } origin || e.Source is not { } site ||
                site.File != origin.File || site.Function != origin.Function || NativeRegion.Resolve(site)?.Revision != Pack ||
                ExecutionRoot(call.Id, lookup) != (phase == Report.Settlement ? before : root) ||
                e.KojoSpans is { IsDefaultOrEmpty: false } spans && spans.Any(s =>
                    phase != Report.Result || s.Context.Voice.Kind != "unknown" ||
                    s.Context.SelectedBranch is not null && !GenericCommand(s.Context) ||
                    s.Context.Epoch != frame.ContentEpoch || s.Context.CommandRequestId != action?.RequestId ||
                    s.Context.Source.Revision != Pack || s.Context.Source.File != site.File ||
                    s.Context.Source.Function != site.Function || s.Context.Source.DefinitionLine != origin.Line ||
                    // A physical line can flush several earlier prints of this
                    // invocation. Only CommandLine may admit a buffered result.
                    s.Context.Source.Line != site.Line && (e.Line?.Reviewed is not null ||
                        call.Id == wait.Id || s.Context.Source.Line <= origin.Line)))
                return Report.None;
            if (phase == Report.Result && call.Id == wait.Id &&
                (site == barrier.Site && string.IsNullOrWhiteSpace(e.Text) ||
                 site is { File: "N01-1220.ir39", Function: "TRAIN_MESSAGE", Line: 18 })) continue;
            if (e.Line is not { PlainText: true } || phase != Report.Result && e.Line.Reviewed is not null)
                return Report.None;

            switch (phase)
            {
                case Report.Result:
                    // CALL_COM prints the selected command's title in a sibling
                    // before the dispatcher. The title is not a result. The
                    // action and reviewed result must match the local choice.
                    if (opening && !seen && !heading && call.Id < wait.Id &&
                        lookup(call.Id)?.ParentId == root &&
                        e.Line is { IsLogicalLine: true, IsLineEnd: true, Reviewed: null } &&
                        e.KojoSpans is not { IsDefaultOrEmpty: false } &&
                        site is { File: "N01-1192.ir39", Function: "CALL_COM", Line: 174 })
                    {
                        heading = true;
                        continue;
                    }
                    if (resultAnchor is not null && call.Id == outputOwner && e.Line.Reviewed is null &&
                        CommandLine(e, resultAnchor) is not null) break;
                    if (opening && heading && !seen && action is not null && ack.Value is { } value &&
                        GenericActionResult(e, action, value, wait, root, lookup))
                    {
                        resultAnchor = CommandLine(e);
                        outputOwner = call.Id;
                        break;
                    }
                    if (e.Line?.Reviewed is not { ResultCommand: int number, Statement: { Revision: Pack } print } ||
                        print.File != site.File || print.Function != site.Function || print.Line != site.Line ||
                        print.DefinitionLine != origin.Line || !InScope(call.Id, wait.Id, lookup) ||
                        action?.Function != "COM" + number.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                        opening && number.ToString(System.Globalization.CultureInfo.InvariantCulture) != ack.Value)
                        return Report.None;
                    resultAnchor = CommandLine(e);
                    outputOwner = call.Id;
                    break;
                case Report.Settlement:
                    // No event output, author dispatch, commands, or restored
                    // text can borrow the engine's implicit reporting pause.
                    if (e.Kojo is not null || e.Line.CommandRequest is not null ||
                        call.SkillBar is not null) return Report.None;
                    break;
                case Report.Activity:
                    if (call.Id != wait.Id || site != barrier.Site) return Report.None;
                    break;
                case Report.Skill:
                    // A structural divider before an actual meter. It cannot
                    // qualify a page on its own, or interrupt a title/bar pair.
                    if (call.Id == root && title is null && !seen &&
                        site is { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 614 } &&
                        e.Line is { IsLogicalLine: true, IsLineEnd: true } && e.Text.Length > 8 &&
                        e.Text.All(c => c == '-')) continue;
                    if (call.Id == root && site.Line == 653 && title is null) continue;
                    if (site is { File: "N01-430.ir39", Function: "QOL_PRINTBAR", Line: 45 } &&
                        origin.Line == 38 && title is null &&
                        lookup(call.Id)?.ParentId is long parent &&
                        lookup(parent) is { ParentId: long caller, Entry: { File: "N01-430.ir39",
                            Function: "QOL_SKILLPROGRESSBAR", Line: 11 } } && caller == root)
                    {
                        outputOwner = call.Id;
                        title = e.Sequence;
                        continue;
                    }
                    if (call.Id != root || site.Line != 655 || title != e.Sequence - 1 ||
                        call.SkillBar is not { Maximum: > 0 } bar || bar.Original != e.Text.Trim()) return Report.None;
                    title = null;
                    break;
            }
            seen = true;
        }
        return seen && title is null ? phase : Report.None;
    }

    private static bool ActivityRoute(NativePresentationInvocation wait, long root,
        Func<long, NativePresentationInvocation?> lookup) =>
        wait.Entry is { File: "N01-365.ir39", Function: "自由行動内容_5", Line: 26 } &&
        wait.ParentId is long step && lookup(step) is { ParentId: long movement,
            Entry: { File: "N01-371.ir39", Function: "自由行動処理" } } &&
        lookup(movement)?.Entry == new NativeSource("N01-258.ir39", 7, "CHARA_MOVEMENT") &&
        lookup(root)?.Entry is { Function: "SHOW_STATUS" };

    private static bool ReportRow(NativeEvent row, long writer, long load, NativeSource at, long? command = null) =>
        row.Kind == "append" && row.Source == at && row.PresentationCall is { } call &&
        call.Id == writer && call.LoadEpoch == load && row.Kojo is null &&
        row.KojoSpans is not { IsDefaultOrEmpty: false } &&
        row.Line is { PlainText: true, Reviewed: null } line && line.CommandRequest == command;

    private static bool TimezoneRoute(long clock, long root, Func<long, NativePresentationInvocation?> lookup) =>
        lookup(clock) is { ParentId: long owner, Entry: { File: "N01-2948.ir39",
            Function: "CHANGE_TIMEZONE", Line: 104 } } && owner == root &&
        (lookup(root)?.Entry == MorningReport.Definition || lookup(root)?.Entry == Status);

    // The dispatcher is independent of the stage. SHOW_STATUS can call
    // either one, even consecutively in the same time transition.
    private static bool WeatherRoute(NativePresentationInvocation wait, long root, NativeSource stop,
        Func<long, NativePresentationInvocation?> lookup) =>
        wait.Entry is { File: "N01-2947.ir39" } entry &&
        entry.File == stop.File && entry.Function == stop.Function &&
        wait.ParentId is long update && lookup(update) is { ParentId: long clock, Entry: { } producer } &&
        producer is ({ File: "N01-2947.ir39", Function: "CHANGE_WEATHER_SYSTEM", Line: 5 } or
            { File: "N01-2948.ir39", Function: "CHANGE_WEATHER", Line: 284 }) &&
        TimezoneRoute(clock, root, lookup) &&
        WeatherReports.TryGetValue(entry.Line, out var report) &&
        entry.Function == report.Function && report.Stops.Contains(stop.Line);

    private static bool WeatherText(IReadOnlyList<NativeEvent> rows, int first, long writer, long load, NativeSource stop) =>
        DirectPrints(rows, first, writer, load, stop, stop.Line);

    // A flush can wrap across several physical rows. Every part must come
    // from the same invocation, at the same instruction and in this load.
    private static bool ReadPrint(IReadOnlyList<NativeEvent> rows, ref int i, long writer, long load,
        NativeSource site, long? command, out bool visible)
    {
        visible = false;
        int start = i;
        while (i < rows.Count)
        {
            var row = rows[i];
            if (!ReportRow(row, writer, load, site, command) || row.Line is not { } line ||
                line.IsLogicalLine != (i == start)) return false;
            visible |= !string.IsNullOrWhiteSpace(row.Text);
            ++i;
            if (line.IsLineEnd) return true;
        }
        return false;
    }

    private static bool DirectPrints(IReadOnlyList<NativeEvent> rows, int first, long writer, long load,
        NativeSource stop, params int[] sites)
    {
        int i = first;
        foreach (int site in sites)
            if (!ReadPrint(rows, ref i, writer, load, stop with { Line = site }, null, out bool visible) ||
                site == stop.Line && !visible) return false;
        return i == rows.Count;
    }

    // Frozen IR: only these immediate ABL/TALENT increment -> format -> newline
    // -> WAIT runs. This identifies the printed report, not an actor or a
    // measured attribute delta. The two entry points are separate executions.
    private static bool AbilityReport(NativePresentationInvocation wait, long root, NativeSource stop,
        NativePrintCall print, long load, IReadOnlyList<NativeEvent> rows,
        Func<long, NativePresentationInvocation?> lookup)
    {
        if (stop is not { File: "N01-1202.ir39", Function: "SOURCE_ABLUP",
                Line: 6 or 14 or 23 or 31 or 41 or 53 or 61 or 103 or 112 or 121 or 132 or 148 or 168 or 186 or 201 or 221 } ||
            wait.Entry != (stop with { Line = 1 }) || wait.ParentId != root ||
            lookup(root) is not { Entry: { } parent } owner || print.Sequence != rows[^1].Sequence)
            return false;
        bool training = owner.SourceCheck && parent is { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 1 } &&
            print.Caller == (parent with { Line = 675 });
        bool overnight = parent is { File: "N01-432.ir39", Function: "EVENTEND", Line: 4 } &&
            print.Caller == (parent with { Line = 468 });
        return (training || overnight) && DirectPrints(rows, 0, wait.Id, load, stop, stop.Line);
    }

    private static readonly NativeSource Challenge = new("N01-1005.ir39", 5, "COM480");
    private static readonly NativeSource Battle = new("N01-1015.ir39", 89, "DANMAKU_BATTLE");
    private static readonly NativeSource Roll = new("N01-1015.ir39", 565, "DICE_PRINT");
    private static readonly NativeSource ColorReport = new("N01-1074.ir39", 58, "COLORMESSAGE");

    // An answer inside COM480 is not a new command. Require the actual active
    // owner, the returned prompt and its receipt, then review this page afresh.
    private static Step? BattleReport(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        long root, NativeDisplayBarrier barrier, IReadOnlyList<NativeEvent> rows,
        Func<long, NativePresentationInvocation?> lookup)
    {
        if (barrier.Site is not { } stop || rows.Count == 0 ||
            (barrier.LastWriter != wait.Id && stop != (Battle with { Line = 358 })) ||
            frame.Primitive is not null || frame.ButtonSurface is not null ||
            frame.Region?.Action is not { Function: "COM480", RequestId: >= 0, After: null,
                FollowingRequestId: null, Source.Revision: Pack } action ||
            new NativeSource(action.Source.File, action.Source.Line, action.Source.Function) != Challenge ||
            previous.State is not { InputActor.Kind: "player", TimeoutMs: <= 0, AuthorShowsTimer: false,
                DecisionId.Length: > 0, Region.Action: { After: null, FollowingRequestId: null } old } prior ||
            old.RequestId != action.RequestId || old.Source != action.Source || old.Function != action.Function ||
            prior.RequestId <= action.RequestId || frame.Revision <= prior.Revision ||
            frame.Receipt is not { Value: { } answer } ack || ack.IntentId == prior.Receipt?.IntentId ||
            !Settled(prior, frame, answer) || previous.PresentationCall is not { } before ||
            before.LoadEpoch != frame.LoadEpoch || lookup(before.Id) is not { } from ||
            lookup(root)?.Entry is not { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 1 })
            return null;

        bool start = wait.Entry == Challenge && stop == (Challenge with { Line = 56 });
        bool color = wait.Entry == ColorReport && stop == (ColorReport with { Line = 77 });
        var owner = wait;
        if (color)
        {
            if (wait.ParentId is not long parent || lookup(parent) is not { } sender ||
                barrier.ReportCaller is not { } caller) return null;
            if (sender.Entry == Battle && caller == (Battle with { Line = caller.Line }) &&
                caller.Line is 352 or 431 or 437 or 526 or 544 or 548) owner = sender;
            else if (sender.Entry is { File: "N01-1015.ir39", Line: 650 } bomb &&
                caller == (bomb with { Line = 658 }) && sender.ParentId is long id && lookup(id) is { } battle)
                owner = battle;
            else return null;
        }
        if (!start && (owner.Entry != Battle || !color && stop != (Battle with { Line = stop.Line }))) return null;
        long? command = start ? wait.Id : owner.ParentId;
        if (command is not long com || lookup(com) is not { ParentId: long dispatcher, Entry: { } entry } ||
            entry != Challenge || lookup(dispatcher) is not { ParentId: long check,
                Entry: { File: "N01-1192.ir39", Line: 8, Function: "CALL_COM" } } || check != root ||
            !InScope(from.Id, owner.Id, lookup)) return null;

        int i = 0;
        long echo = -1;
        if (answer.Length != 0)
        {
            var input = WaitSource(prior);
            bool ask = input is { File: "N01-215.ir39", Function: "ASK_M", Line: 74 } &&
                from.Entry == (input with { Line = 56 });
            bool item = input is { File: "N01-1015.ir39", Function: "DANMAKU_ITEM_USE", Line: 684 } &&
                from.Entry == (input with { Line = 670 });
            if (from.ParentId != owner.Id || !(ask || !start && item) ||
                prior.InputType is not ("IntValue" or "IntButton") || prior.Choices.IsDefaultOrEmpty ||
                prior.Choices.Count(c => c.Value == answer) != 1 ||
                !prior.Choices.Any(c => c.Value == answer && c.Source is { Line: > 0 } source &&
                    NativeRegion.Resolve(source)?.Revision == Pack) ||
                rows[0].Sequence != previous.Sequence + 1 || rows[0].Text.Trim() != answer ||
                !Take(from.Id, input, true) || i != 1) return null;
            echo = rows[0].Sequence;
        }
        else if (start || prior.InputType != "EnterKey" || prior.Choices is not { IsDefault: false, IsEmpty: true } ||
            before.Barrier is not { Origin: "script-wait" } priorFence ||
            priorFence.Request != prior.RequestId || priorFence.Site != WaitSource(prior) ||
            from.Id == wait.Id && priorFence.Site == stop && stop.Line is not (299 or 358)) return null;

        // No optional prose. Read each logical print, including all wrapped
        // physical parts, in source order. 454 clears the screen, 505 can
        // contain actor output. Neither belongs to these closed intervals.
        bool complete = start ? Take(wait.Id, stop, true) :
            color ? (barrier.PrintCall is null || barrier.ReportCaller?.Line == 431 && Dice(428)) &&
                Take(wait.Id, stop, true) :
            stop.Line switch
            {
                299 => Prelude(277, 278, 279, 280, 281) && Dice(298) && End(),
                355 => Prelude(354) && End(),
                // The parent flush is required but can be blank after this roll.
                358 => Prelude(356) && Dice(357) && Take(wait.Id, stop, false),
                388 => Prelude(382) && End(),
                403 => Prelude(402) && End(),
                418 or 469 or 507 or 529 => End(),
                426 => Prelude(425) && End(),
                461 or 464 => Recovery() && Prelude(459) && End(),
                480 or 483 => Prelude(479) && End(),
                493 => Prelude(492) && End(),
                520 => Prelude(515, 516) && End(),
                543 => Prelude(541) && End(),
                _ => false
            };
        if (!complete || i != rows.Count) return null;
        return new(frame, prior, root, null, null, false, Report.Battle, owner.Id, echo)
        {
            BattleRows = rows.Where(e => e.Sequence != echo && !string.IsNullOrWhiteSpace(e.Text))
                .Select(e => e.Sequence).ToArray()
        };

        bool Take(long writer, NativeSource at, bool ink)
        {
            int startRow = i;
            bool visible = false;
            do
            {
                // A nested CALL_COM need not own a top-level CanSettle trace.
                // Never accept a command ID belonging to a different action.
                if (i >= rows.Count || rows[i].Line is not { } part ||
                    part.CommandRequest is long request && request != action.RequestId ||
                    !ReportRow(rows[i], writer, frame.LoadEpoch, at, part.CommandRequest) ||
                    part.IsLogicalLine != (i == startRow) || i > startRow && rows[i - 1].Line?.LineNo + 1 != part.LineNo)
                    return false;
                visible |= !string.IsNullOrWhiteSpace(rows[i++].Text);
            } while (i < rows.Count && rows[i].Line?.IsLogicalLine == false);
            return rows[i - 1].Line?.IsLineEnd == true && (!ink || visible);
        }
        bool Prelude(params int[] sites) => sites.All(n => Take(owner.Id, Battle with { Line = n }, false));
        bool End() => Take(wait.Id, stop, true);
        bool Dice(int site)
        {
            if (barrier.PrintCall is not { } print || print.Caller != (Battle with { Line = site }) ||
                i >= rows.Count || rows[i].PresentationCall is not { } child ||
                lookup(child.Id) is not { } printer || printer.ParentId != owner.Id || printer.Entry != Roll ||
                child.NewInvocations?.Any(c => c.Id == child.Id) != true) return false;
            do
            {
                if (rows[i].Source is not { Line: 590 or 609 or 620 } at ||
                    !Take(child.Id, Roll with { Line = at.Line }, true)) return false;
            } while (i < rows.Count && rows[i].PresentationCall?.Id == child.Id);
            return rows[i - 1].Sequence == print.Sequence &&
                (site != 357 || barrier.LastWriter == wait.Id || barrier.LastWriter == child.Id);
        }
        bool Recovery()
        {
            if (i >= rows.Count || rows[i].PresentationCall is not { } child ||
                lookup(child.Id)?.Entry != ColorReport) return true;
            if (lookup(child.Id)?.ParentId is not long parent || lookup(parent) is not { } recover ||
                recover.ParentId != owner.Id || recover.Entry is not { File: "N01-215.ir39", Line: 545, Function: "RECOVER" } site ||
                barrier.PrintCall is not { Caller.Line: 559 or 561 } print ||
                print.Caller != (site with { Line = print.Caller.Line })) return false;
            return Take(child.Id, ColorReport with { Line = 75 }, true) && print.Sequence == rows[i - 1].Sequence;
        }
    }

    // The battle also calls this printer at 313 and 428. The child definition
    // alone cannot distinguish those calls from the two adjacent report fences.
    private static bool DiceReport(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        long root, NativeSource stop, NativePrintCall print, IReadOnlyList<NativeEvent> rows,
        Func<long, NativePresentationInvocation?> lookup, out long echo)
    {
        echo = -1;
        if (stop is not { File: "N01-1015.ir39", Function: "DANMAKU_BATTLE", Line: 299 or 358 } ||
            wait.Entry != (stop with { Line = 89 }) || print.Caller != (stop with { Line = stop.Line - 1 }) ||
            wait.ParentId is not long caller || lookup(caller)?.Entry is not
                ({ File: "N01-445.ir39", Function: "GO_OUT_EV1", Line: 26 } or
                 { File: "N01-857.ir39", Line: 53 } or { File: "N01-1005.ir39", Function: "COM480", Line: 5 }) ||
            previous.State is not { TimeoutMs: <= 0, AuthorShowsTimer: false, InputActor.Kind: "player" } prior ||
            frame.Receipt is not { Value: { } value } || rows.Count < 2) return false;

        int i = 0;
        if (value.Length > 0)
        {
            // Only a real command can open a roll. UI binding checks the
            // original local choice object and this exact hidden echo.
            if (stop.Line != 299 || prior.InputType is not ("IntValue" or "IntButton") ||
                !Settled(prior, frame, value) || prior.Choices.IsDefaultOrEmpty ||
                prior.Choices.Count(c => c.Value == value) != 1 ||
                !prior.Choices.Any(c => c.Value == value && c.Source is { Function: "SHOW_USERCOM" } src &&
                    NativeRegion.Resolve(src)?.Revision == Pack) ||
                frame.Region?.Action is not { } opened || opened.RequestId != prior.RequestId ||
                opened.Function != "COM" + value || rows[0] is not { Kind: "append", PresentationCall: null,
                    Source: null or { File: "", Line: <= 0 }, Kojo: null, Line: { PlainText: true, Reviewed: null } } answer ||
                answer.Sequence != previous.Sequence + 1 || answer.Text != value ||
                answer.KojoSpans is { IsDefaultOrEmpty: false }) return false;
            echo = answer.Sequence;
            ++i;
        }
        else if (!Continues(prior, frame) || prior.InputType is not ("EnterKey" or "AnyKey") ||
            prior.Choices is not { IsDefault: false, IsEmpty: true }) return false;

        if (rows[i].PresentationCall is not { } child || child.Id <= wait.Id ||
            lookup(child.Id) is not { ParentId: long parent, Entry: { File: "N01-1015.ir39",
                Function: "DICE_PRINT", Line: 565 } printer } || parent != wait.Id) return false;
        if (WaitSource(prior) == stop && (previous.PresentationCall is not { Barrier.Site: { } old } before ||
            old != stop || before.Id != wait.Id || before.LoadEpoch != frame.LoadEpoch ||
            child.NewInvocations?.Any(c => c.Id == child.Id) != true)) return false;

        long? command = rows[i].Line?.CommandRequest;
        if (command is not null || echo >= 0)
        {
            if (frame.Region?.Action is not { After: null, Source.Revision: Pack } action ||
                command != action.RequestId || action.Source.Function != action.Function ||
                lookup(root)?.Entry != new NativeSource(action.Source.File, action.Source.Line, action.Function))
                return false;
        }
        bool dice = false;
        while (i < rows.Count && rows[i].PresentationCall?.Id == child.Id)
        {
            if (rows[i].Source is not { Line: 590 or 609 or 620 } flush ||
                !ReadPrint(rows, ref i, child.Id, frame.LoadEpoch, printer with { Line = flush.Line },
                    command, out bool ink)) return false;
            dice |= ink;
        }
        // LastWriter tracks ink, not blank lines. Even a blank ending
        // must be a complete print at the parent's actual WAIT site.
        return dice && rows[i - 1].Sequence == print.Sequence &&
            ReadPrint(rows, ref i, wait.Id, frame.LoadEpoch, stop, command, out _) && i == rows.Count;
    }

    // A returned ASK helper can start a separate calendar report. StageEntry
    // additionally requires the local selected object and its hidden echo.
    private static bool CalendarAnswer(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        NativeEvent echo, bool multiple, Func<long, NativePresentationInvocation?> lookup)
    {
        var site = multiple ? new NativeSource("N01-215.ir39", 74, "ASK_M") : VersionPage.Successor;
        var definition = multiple ? site with { Line = 56 } : VersionPage.SuccessorDefinition;
        return previous.State is { InputType: "IntValue", InputActor.Kind: "player",
                TimeoutMs: <= 0, AuthorShowsTimer: false, Choices.IsDefaultOrEmpty: false } prompt &&
            WaitSource(prompt) == site && previous.PresentationCall is { } helper &&
            helper.LoadEpoch == frame.LoadEpoch && lookup(helper.Id) is { ParentId: long parent } asked &&
            parent == wait.Id && asked.Entry == definition && frame.Receipt is { Value.Length: > 0 } ack &&
            Settled(prompt, frame, ack.Value) && prompt.Choices.Count(c => c.Value == ack.Value) == 1 &&
            echo.Sequence == previous.Sequence + 1 && echo.Text.Trim() == ack.Value &&
            ReportRow(echo, helper.Id, frame.LoadEpoch, site);
    }

    private static Report DirectReport(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        long root, NativeSource stop, IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup)
    {
        if (previous.State is not { } prior || wait.Entry is not { } entry ||
            entry.File != stop.File || entry.Function != stop.Function || rows.Count == 0 ||
            frame.Revision <= prior.Revision || frame.Receipt?.IntentId == prior.Receipt?.IntentId) return Report.None;
        bool continued = Continues(prior, frame) && prior.TimeoutMs <= 0 && !prior.AuthorShowsTimer &&
            prior.InputType is "EnterKey" or "AnyKey" && prior.Choices is { IsDefault: false, IsEmpty: true };
        // Repeated source positions must be a new page of the same live
        // invocation, with a fresh consumed request and a new sealed print.
        if (WaitSource(prior) == stop && (!continued || previous.PresentationCall?.Id != wait.Id))
            return Report.None;

        bool month = entry is { File: "N01-2948.ir39", Function: "CHANGE_MONTH", Line: 8 } &&
            wait.ParentId == root && lookup(root)?.Entry == MorningReport.Definition &&
            stop.Line is 72 or 73 or 79 or 82;
        bool weather = entry is { File: "N01-2948.ir39", Function: "CHANGE_WEATHER", Line: 284 } &&
            wait.ParentId is long clock && TimezoneRoute(clock, root, lookup) && stop.Line is 317 or 325;
        if (month || weather)
        {
            bool answered = stop.Line is 72 or 79 or 317 or 325 &&
                CalendarAnswer(previous, frame, wait, rows[0], stop.Line == 79, lookup);
            if (!answered && (!continued || stop.Line is 79 or 317)) return Report.None;
            if (stop.Line is 73 or 82 && (previous.PresentationCall?.Id != wait.Id ||
                prior.SourceLine != (stop.Line == 73 ? 72 : 79))) return Report.None;
            int[] sites = stop.Line switch { 72 => [71, 72], 82 => [80, 81, 82], _ => [stop.Line] };
            if (!DirectPrints(rows, answered ? 1 : 0, wait.Id, frame.LoadEpoch, stop, sites))
                return Report.None;
            return answered ? Report.StageEntry : Report.SystemReport;
        }

        if (entry is { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 1 } &&
            wait.Id == root && wait.SourceCheck && stop.Line is 129 or 141 or 147 && continued &&
            ExecutionRoot(previous.PresentationCall?.Id, lookup) == root &&
            DirectPrints(rows, 0, wait.Id, frame.LoadEpoch, stop, stop.Line))
            return Report.SystemReport;

        return Report.None;
    }

    private static bool StatusBlank(NativeEvent row, long root, long load) =>
        ReportRow(row, root, load, Status with { Line = 92 }) && string.IsNullOrWhiteSpace(row.Text);

    // The final EVENTTRAIN report and first SHOW_STATUS report can share
    // one fence. Only the two recorded callbacks may own the surviving rows.
    private static bool StatusHandoff(NativeEvent previous, NativeFrame frame, NativePresentationInvocation wait,
        long root, NativeSource stop, IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup,
        out long prior)
    {
        prior = 0;
        if (lookup(root)?.Entry != Status || !WeatherRoute(wait, root, stop, lookup) ||
            previous.State is not { } before || !Continues(before, frame) ||
            previous.PresentationCall is not { } from || from.LoadEpoch != frame.LoadEpoch ||
            from.Id >= root || ExecutionRoot(from.Id, lookup) != from.Id ||
            lookup(from.Id)?.Entry != MorningReport.Definition ||
            EffectiveReports(rows, root, frame.LoadEpoch, lookup, from.Id) is not { Count: >= 5 } page) return false;
        prior = from.Id;
        for (int i = 0; i < 3; ++i)
            if (!ReportRow(page[i], prior, frame.LoadEpoch, MorningReport.Definition with { Line = 364 + i }))
                return false;
        return StatusBlank(page[3], root, frame.LoadEpoch) && WeatherText(page, 4, wait.Id, frame.LoadEpoch, stop);
    }

    // A choice is not a continue. Require its own first echo, then a
    // separately reviewed report. BindDisplayWait also checks the original
    // local button, exact receipt, revision and hidden echo sequence.
    private static bool AfterSetupChoice(NativeEvent previous, NativeFrame next, NativePresentationInvocation wait,
        long root, NativeSource stop, IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup)
    {
        if (previous.State is not { InputType: "IntValue" or "IntButton" or "StrValue" or "StrButton",
                TimeoutMs: <= 0, InputActor.Kind: "player", Choices.IsDefaultOrEmpty: false } prompt || next.Receipt is not { Origin: "external",
                Outcome: "handled", Progress: "next-wait", IntentId: not null, Value.Length: > 0 } ack ||
            prompt.Choices.Count(c => c.Value == ack.Value) != 1 || rows.Count < 2 ||
            rows[0] is not { Kind: "append", Kojo: null, Line: { PlainText: true, Reviewed: null } } echo ||
            echo.Sequence != previous.Sequence + 1 || echo.Text.Trim() != ack.Value ||
            echo.KojoSpans is { IsDefaultOrEmpty: false }) return false;
        // The engine menu may have no script invocation. Its actual answer
        // opens EVENTTRAIN, whose first visible report depends on game state.
        // Remove only this verified echo from the evidence for that report.
        if (lookup(root)?.Entry == MorningReport.Definition)
        {
            if (echo.Source is not (null or { File: "", Line: <= 0 }) || echo.PresentationCall is not null ||
                echo.Text != ack.Value || previous.PresentationCall is { } before &&
                    (before.LoadEpoch != next.LoadEpoch || before.Id >= root)) return false;
            return EffectiveReports(rows.Skip(1).ToArray(), root, next.LoadEpoch, lookup) is { } visible &&
                MorningBulletin(wait, root, next.LoadEpoch, stop, visible, lookup);
        }

        // ASK_YN has returned to its caller on the no-update path. The
        // update branch calls game logic and cannot use this report.
        var setup = VersionPage;
        return stop == (setup.Definition with { Line = 198 }) && wait.Entry == setup.Definition &&
            wait.ParentId == root && lookup(root)?.Entry == setup.Parent &&
            WaitSource(prompt) == setup.Successor && ack.Value == "1" &&
            previous.PresentationCall is { } helper && helper.LoadEpoch == next.LoadEpoch &&
            lookup(helper.Id) is { ParentId: long caller, Entry: { } entry } &&
            caller == wait.Id && entry == setup.SuccessorDefinition &&
            rows.Count == 3 && ReportRow(echo, helper.Id, next.LoadEpoch, setup.Successor) &&
            ReportRow(rows[1], wait.Id, next.LoadEpoch, stop with { Line = 197 }) &&
            ReportRow(rows[2], wait.Id, next.LoadEpoch, stop) && !string.IsNullOrWhiteSpace(rows[2].Text);
    }

    // An answered setup helper can return into a new display procedure inside
    // the same EVENTFIRST. Neither an arbitrary answer nor an arbitrary sibling
    // call releases the prompt lock. Reuse the reviewed phase's entry boundary.
    private static bool StartsDisplayStage(NativeEvent previous, NativeFrame next,
        NativePresentationInvocation current, NativeDisplayBarrier barrier,
        IReadOnlyList<NativeEvent> rows, Func<long, NativePresentationInvocation?> lookup)
    {
        if (previous.State is not { InputType: "IntValue", TimeoutMs: <= 0 } prompt ||
            previous.PresentationCall is not { } helper || helper.LoadEpoch != next.LoadEpoch ||
            next.Receipt is not { Value: "100", Outcome: "handled", Progress: "next-wait" } ack ||
            WaitSource(prompt) != new NativeSource("N01-379.ir39", 80, "ASK_CHOICES") ||
            prompt.Choices.Count(c => c.Value == ack.Value) != 1 || next.RequestId <= prompt.RequestId ||
            current.Id <= helper.Id || InScope(current.Id, helper.Id, lookup) ||
            current.ParentId is not long parent || lookup(parent)?.Entry is not { } entry ||
            current.Entry is not { } definition || barrier.Site is not { } stop ||
            !Rules.Any(r => r.Previous == stop && r.Definition == definition && r.Parent == entry &&
                stop.Function == definition.Function && stop.File == definition.File) ||
            rows.Count < 2 || rows[0].Sequence != previous.Sequence + 1 ||
            rows[0].Kind != "append" || rows[0].PresentationCall?.Id != helper.Id ||
            rows[0].Source != WaitSource(prompt) || rows[0].Text.Trim() != ack.Value) return false;
        // The UI independently requires this exact row to have passed the
        // local-choice echo check. Only this new invocation may supply prose.
        return rows.Skip(1).All(e => e.Kind == "append" && e.PresentationCall is { } writer &&
            writer.LoadEpoch == next.LoadEpoch && writer.Id == current.Id && e.Source is { } site &&
            site.Function == definition.Function && site.File == definition.File &&
            site.Line > definition.Line && site.Line <= stop.Line &&
            e.Line is { PlainText: true, Reviewed: null } && e.KojoSpans is not { IsDefaultOrEmpty: false });
    }

    // Retain the predecessor only. This does not authorize timer input.
    internal static bool TimedTransition(NativeEvent entry) =>
        entry.State is { Ended: false, Error: null, TimeoutMs: > 0, Choices.IsEmpty: true } pause &&
        (pause.InputType == "Void" || pause is { InputType: "EnterKey", InputActor.Kind: "player",
            EngineState: "WaitInput" } && entry.PresentationCall is { Barrier: null } timer &&
            timer.LoadEpoch == pause.LoadEpoch);

    // A timed wait can expire without creating a receipt. The
    // prior receipt belongs to the choice that entered the timer, never to
    // its expiration. Only a separate status execution can start a new chain.
    private static bool AfterPause(NativeEvent? origin, NativeEvent transition, NativeFrame next,
        long root, Func<long, NativePresentationInvocation?> lookup)
    {
        if (origin is not { State: { Ended: false, Error: null, InputActor.Kind: "player",
                DecisionId.Length: > 0, Choices.Length: > 0 } choice, PresentationCall: { } call } ||
            !TimedTransition(transition) || transition.State is not {
                Receipt: { Origin: "external", Outcome: "handled", Progress: "next-wait",
                    IntentId: not null, Value.Length: > 0 } ack } pause ||
            choice.SessionId != pause.SessionId || choice.LoadEpoch != pause.LoadEpoch ||
            choice.ContentEpoch != pause.ContentEpoch || call.LoadEpoch != choice.LoadEpoch ||
            ExecutionRoot(call.Id, lookup) is not long previousRoot || previousRoot >= root ||
            pause.SessionId != next.SessionId || pause.LoadEpoch != next.LoadEpoch ||
            pause.ContentEpoch != next.ContentEpoch || choice.RequestId >= pause.RequestId ||
            pause.RequestId >= next.RequestId || pause.Revision >= next.Revision ||
            ack.SessionId != choice.SessionId || ack.RequestId != choice.RequestId ||
            ack.DecisionId != choice.DecisionId || ack.Revision != choice.Revision ||
            ack.SubmittedAt != WaitSource(choice) || ack.IntentId == choice.Receipt?.IntentId ||
            ack.FollowingRequestId != pause.RequestId || ack.ObservedRevision != pause.Revision ||
            choice.Choices.Count(c => c.Value == ack.Value && c.Source is { } at &&
                NativeRegion.Resolve(at)?.Revision == Pack) != 1) return false;
        // EVENTCOMEND offers a timed EnterKey, not a display barrier. Only
        // recognize it retrospectively, after the next execution has begun.
        if (pause.InputType == "EnterKey" &&
            (transition.PresentationCall is not { } timer || timer.Id <= previousRoot || timer.Id >= root ||
             ExecutionRoot(timer.Id, lookup) != timer.Id ||
             lookup(timer.Id)?.Entry is not { Function: "EVENTCOMEND" } stage ||
             stage.File != pause.SourceFile || stage.Function != pause.FunctionName ||
             pause.SourceLine <= stage.Line)) return false;
        // Journal deserialization creates distinct world arrays on every
        // frame. Compare the identity of the settled input, not those arrays.
        return next.Receipt is { } carry &&
            (carry with { Before = null, After = null }) == (ack with { Before = null, After = null });
    }

    // Supply the complete original interval, not a display-filtered subset.
    // No authorization is inferred from PRINTW, a blank value or a call name.
    internal static Step? ReviewedStep(NativeEvent previousState, NativeEvent currentState,
        IReadOnlyList<NativeEvent> between, Func<long, NativePresentationInvocation?> invocation,
        NativeEvent? pauseOrigin = null, Step? priorReview = null)
    {
        if (previousState.State is not { } previous || currentState.State is not { } frame ||
            previousState.Sequence >= currentState.Sequence || previousState.SessionId != currentState.SessionId ||
            frame is not { Ended: false, Error: null, TrialScrollInput: true, RequestId: >= 0,
                DecisionId.Length: > 0, InputType: "EnterKey" or "AnyKey", TimeoutMs: <= 0, AuthorShowsTimer: false,
                Choices: { IsDefault: false, IsEmpty: true }, Region: { Status: "observed", ProfileId: "n01-tw-a-4910" } } ||
            currentState.PresentationCall is not { Barrier: { } barrier } call || call.LoadEpoch != frame.LoadEpoch ||
            !Sealed(previousState, currentState, frame, between, barrier) ||
            NativeRegion.Resolve(WaitSource(frame))?.Revision != Pack ||
            invocation(call.Id) is not { } current) return null;
        if (ExecutionRoot(call.Id, invocation) is long root)
        {
            if (barrier.Site is { } stageSite && barrier.LastWriter == call.Id && frame.Region?.Action is null)
            {
                if (AfterSetupChoice(previousState, frame, current, root, stageSite, between, invocation))
                    return new(frame, previous, root, null, null, false, Report.StageEntry, call.Id, between[0].Sequence);
                if (StatusHandoff(previousState, frame, current, root, stageSite, between, invocation, out long priorRoot))
                    return new(frame, previous, root, null, null, false, Report.StatusHandoff, priorRoot);
            }
            if (current.Entry == EnvironmentBase || current.Entry == ColorReport &&
                current.ParentId is long producer && invocation(producer)?.Entry == EnvironmentBase)
                return EnvironmentReport(pauseOrigin, previousState, frame, current, root, barrier, between,
                    invocation, priorReview);
            if (barrier.Site is not null && barrier.LastWriter == call.Id && Continues(previous, frame) &&
                NarratedActivity(current, root, frame, between, invocation,
                    ReferenceEquals(priorReview?.Frame, previous) ? priorReview : null))
                return new(frame, previous, root, null, null, false, Report.NarratedActivity, call.Id);
            if (barrier.Site is { } stop && barrier.LastWriter == call.Id &&
                (invocation(root)?.Entry == MorningReport.Definition || invocation(root)?.TrainStatus == true) &&
                EffectiveReports(between, root, frame.LoadEpoch, invocation) is { } visible)
            {
                bool continued = Continues(previous, frame);
                if (frame.Region?.Action is null && continued &&
                    (stop == TodayPrint || stop == MorningReport.Print ||
                        ExecutionRoot(previousState.PresentationCall?.Id, invocation) == root) &&
                    MorningBulletin(current, root, frame.LoadEpoch, stop, visible, invocation))
                    return new(frame, previous, root, null, null, false, Report.SystemReport, call.Id);
                if (StatusBulletin(current, root, frame, stop, visible, invocation, continued ? previousState : null) &&
                    (continued || AfterPause(pauseOrigin, previousState, frame, root, invocation)))
                    return new(frame, previous, root, null, null, false, Report.StatusBulletin, call.Id,
                        PauseOrigin: continued ? null : pauseOrigin?.State);
            }
            if (StartsDisplayStage(previousState, frame, current, barrier, between, invocation))
                return new(frame, previous, root, null, null, false, Report.StageEntry, call.Id, between[0].Sequence);
            // An unproved COM480 interval cannot fall back to a legacy one-line
            // dice check or to an unrelated generic command result.
            if (barrier.Site is not null && (current.Entry == Challenge ||
                current.Entry == Battle && invocation(current.ParentId ?? -1)?.Entry == Challenge ||
                current.Entry == ColorReport && frame.Region?.Action?.Function == "COM480"))
                return BattleReport(previousState, frame, current, root, barrier, between, invocation);
            var phase = ReviewReport(previousState, frame, current, root, barrier, between, invocation, out long owner);
            if (phase != Report.None)
                return new(frame, previous, root, null, null, false, phase, owner);
            // Preserve the previously reviewed PRINTFORMW, but require the
            // same real WAIT and a complete non-actor interval as other pages.
            if (barrier.Site is { File: "N01-1015.ir39", Line: 299, Function: "DANMAKU_BATTLE" } dice &&
                WaitSource(previous) != dice && between.All(e => e.Kind == "append" &&
                    e.KojoSpans is not { IsDefaultOrEmpty: false } && e.Line?.Reviewed is null &&
                    e.PresentationCall?.Id == call.Id && e.Source is { Line: 298 or 299 } site &&
                    site.File == dice.File && site.Function == dice.Function))
                return new(frame, previous, root, null, null, false, Report.Dice, call.Id);
            if (barrier is { Site: { } siteAtWait, PrintCall: { } dispatch } &&
                dispatch.Sequence > barrier.After && dispatch.Sequence <= barrier.Through && between.Count > 0 &&
                previous.DecisionId is { Length: > 0 } && frame.Revision > previous.Revision &&
                frame.Receipt?.IntentId != previous.Receipt?.IntentId &&
                frame.Primitive is null && frame.ButtonSurface is null)
            {
                if (DiceReport(previousState, frame, current, root, siteAtWait, dispatch, between, invocation, out long echo))
                    return new(frame, previous, root, null, null, false, Report.Dice, call.Id, echo);
                if (barrier.LastWriter == call.Id && Continues(previous, frame) &&
                    previous is { TimeoutMs: <= 0, AuthorShowsTimer: false, InputType: "EnterKey" or "AnyKey",
                        Choices: { IsDefault: false, IsEmpty: true }, InputActor.Kind: "player" } &&
                    WaitSource(previous) != siteAtWait &&
                    AbilityReport(current, root, siteAtWait, dispatch, frame.LoadEpoch, between, invocation))
                    return new(frame, previous, root, null, null, false, Report.SystemReport, call.Id);
            }
            if (barrier.Site is { } print && barrier.LastWriter == call.Id)
            {
                var direct = DirectReport(previousState, frame, current, root, print, between, invocation);
                if (direct != Report.None)
                    return new(frame, previous, root, null, null, false, direct, call.Id,
                        direct == Report.StageEntry ? between[0].Sequence : -1);
            }
        }
        if (barrier.Site is null || !Continues(previous, frame) || previousState.PresentationCall is not { } before ||
            before.LoadEpoch != frame.LoadEpoch || current.ParentId is not { } parentId ||
            invocation(parentId) is not { } parent) return null;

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
                    morning.Entry != Morning ||
                    invocation(trainId)?.Entry != rule.SuccessorDefinition) return null;
                successorParent = trainId;
            }

            long seq = previousState.Sequence;
            int seen = 0;
            foreach (var entry in between)
            {
                // PresentationCursor verifies every sequence and omits only
                // kojo diagnostics. Those gaps are not missing display rows.
                if (entry.SessionId != frame.SessionId || entry.Sequence <= seq ||
                    entry.Kind is "begin" or "clear" or "remove" or "trim" or "state")
                    return null;
                seq = entry.Sequence;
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
            return seq < currentState.Sequence && seen == (1 << rule.PageLines.Length) - 1
                ? new(frame, previous, successorParent, rule.Successor, rule.SuccessorDefinition, rule.EntersQuestion) : null;
        }
        return null;
    }

    // A receipt closes exactly one submission. It confers no authority on
    // the successor; that request has its own origin, interval and controls.
    internal static bool Consumed(Step step, NativeEvent state) =>
        state.State is { } next && Continues(step.Frame, next) &&
        next.Receipt?.IntentId != step.Frame.Receipt?.IntentId;

    // Only an affiliation hint for existing reviewed question layouts.
    internal static bool ExpectedSuccessor(Step step, NativeEvent state, Func<long, NativePresentationInvocation?> invocation)
    {
        if (step.Phase != Report.None || state.State is not { } next || !Consumed(step, state)) return false;
        if (state.PresentationCall is not { } call || call.LoadEpoch != next.LoadEpoch ||
            WaitSource(next) != step.Successor || invocation(call.Id) is not { } actual ||
            actual.Entry != step.SuccessorDefinition)
            return false;
        return step.EntersQuestion ? actual.ParentId == step.ParentForSuccessor &&
            next.InputType == "IntValue" && next.Choices.Length == 2 :
            actual.Id == step.ParentForSuccessor && next.InputType is "EnterKey" or "AnyKey" &&
            next.TimeoutMs <= 0 && next.Choices.IsEmpty;
    }
}