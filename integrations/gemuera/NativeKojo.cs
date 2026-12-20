#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MinorShift.Emuera;
using MinorShift.Emuera.GameProc;
using MinorShift.Emuera.GameData.Expression;

namespace EraTW.Next.GEmuera;

/// <summary>Observes the existing VM stack and writes into its existing journal.</summary>
internal static class NativeKojo
{
    internal const string ReadingPacket = "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";

    internal static readonly KojoVoice FormattedContinuation = new("unknown", null, "generic-command-format-fragment");

    internal sealed class Call(long id, long root, Call? parent, KojoSource source,
        long epoch, long? commandRequest, string? eventName, long? eventNumber)
    {
        internal readonly long Id = id, Root = root, Epoch = epoch;
        internal readonly Call? Parent = parent;
        internal readonly KojoSource Source = source;
        internal readonly long? CommandRequest = commandRequest, EventNumber = eventNumber;
        internal readonly string? Event = eventName;
        internal KojoAuthor? Author;
        internal KojoBranch? SelectedBranch;
        internal KojoVoice? Reading;
        internal string Route = "unknown";
    }

    private static readonly Regex Resolver = new(@"^M_KOJO_K\d+(?:_\d+)?$", RegexOptions.CultureInvariant);
    private static readonly Regex AuthorRoute = new(@"^M_KOJO.*_MESSAGE_(?:S?COM|ENCOUNTER|EVENT)_K\d+(?:_|$)",
        RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Dispositions = new(StringComparer.Ordinal) {
        "unknown", "original", "intentional-silence", "explicit-refusal", "supplementable"
    };
    private static readonly Dictionary<(string, string, int), KojoAnnotation> Annotations = [];
    private static readonly HashSet<(string File, string Function, int Definition)> ReviewedFunctions = [];
    private static bool _enabled, _configured;
    private static long _epoch, _callId, _fragmentId;
    private static string? _error;
    private static Call? _last;
    private static long? _settledRequest;
    private static (CalledFunction Owner, KojoSource Caller, KojoSource Wait, long Request, long Revision,
        long LoadEpoch)? _question;

    internal static long ContentEpoch => _epoch;
    internal static bool Enabled => _enabled && NextBridge.IsOwnerThread;
    private static Call? Active => !Enabled ? null : GlobalStatic.Process?.State?.NextRegionCalls
        .LastOrDefault(c => c.NextKojoCall?.Epoch == _epoch)?.NextKojoCall;

    internal static Call? Current => Active is { Route: not "reviewed-print" } call ? call : null;

    internal static void Begin(KojoProfile? profile)
    {
        _enabled = false; _configured = profile is not null; _epoch = 1;
        _callId = 0; _fragmentId = 0; _last = null; _settledRequest = null; _error = null;
        _question = null;
        Annotations.Clear();
        ReviewedFunctions.Clear();
        if (profile is null) return;
        foreach (var item in profile.Annotations ?? [])
        {
            if (item is null || string.IsNullOrWhiteSpace(item.File) || item.Line < 1 || string.IsNullOrWhiteSpace(item.Function) ||
                !Dispositions.Contains(item.Disposition) || item.Voice is not ("unknown" or "narrator" or "character") ||
                (item.Voice == "character" ? item.CharacterNumber is null or < 0 : item.CharacterNumber is not null) ||
                NativeRegion.Resolve(new(item.File, item.Line, item.Function)) is null ||
                !Annotations.TryAdd((item.File.ToUpperInvariant(), item.Function.ToUpperInvariant(), item.Line), item))
            {
                _error = "Invalid, duplicate or unbound kojo annotation; original output remains authoritative.";
                Annotations.Clear();
                return;
            }
        }
        // A reviewed block is a set of exact statements, never an interval
        // spanning unknown instructions. Explicit declarations take precedence.
        var blocks = new Dictionary<(string, string, int), KojoAnnotation?>();
        foreach (var item in profile.Annotations ?? [])
            if (item.AlsoLines is { } lines && item.DefinitionLine is int header &&
                item.Disposition == "original" && lines.All(n => n > header))
                foreach (int n in lines)
                {
                    var key = (item.File.ToUpperInvariant(), item.Function.ToUpperInvariant(), n);
                    if (!blocks.TryAdd(key, item with { Line = n, AlsoLines = null })) blocks[key] = null;
                }
        foreach (var (key, block) in blocks)
            if (block is not null) Annotations.TryAdd(key, block);
        foreach (var item in Annotations.Values)
            if (item.DefinitionLine is int definition)
                ReviewedFunctions.Add((item.File, item.Function, definition));
        _enabled = true;
    }

    private static KojoSource Source(LogicalLine? line, string? function = null)
    {
        var label = line as FunctionLabelLine ?? line?.ParentLabelLine;
        string name = function ?? label?.LabelName ?? "";
        var raw = new NativeSource(line?.Position?.Filename ?? "", line?.Position?.LineNo ?? 0, name);
        var bound = NativeRegion.Resolve(raw);
        return new(bound?.File ?? raw.File.Replace('\\', '/'), raw.Line, name,
            label?.Position?.LineNo ?? 0, bound?.Revision);
    }

    private static KojoAnnotation? Annotation(KojoSource source, Call? call)
    {
        if (source.Revision is null || !Annotations.TryGetValue(
                (source.File.ToUpperInvariant(), source.Function.ToUpperInvariant(), source.Line), out var item) ||
            item.DefinitionLine is not null && (item.DefinitionLine != source.DefinitionLine ||
                item.File != source.File || item.Function != source.Function)) return null;
        if (item.Dispatch is not { } filter) return item;
        static NativeSource Entry(KojoSource s) => new(s.File, s.DefinitionLine, s.Function);
        return call is { SelectedBranch: { } branch, Author: { } author } &&
            branch.Dispatcher.Revision == source.Revision && author.Resolver.Revision == source.Revision &&
            branch.Destination.Revision == source.Revision && Entry(branch.Destination) == Entry(source) &&
            Entry(branch.Dispatcher) == filter.Dispatcher && branch.Event == filter.Event && branch.Number == filter.Number &&
            Entry(author.Resolver) == filter.Resolver && filter.Result is not null && author.Result == filter.Result ? item : null;
    }

    // A single source statement may lower to several instructions. Never
    // attach a reviewed print's meaning to a control or its later input echo.
    private static bool ControlOutput(LogicalLine? line) => line is InstructionLine instruction &&
        instruction.Function.Name is "INPUT" or "INPUTS" or "TINPUT" or "TINPUTS" or "ONEINPUT" or
            "ONEINPUTS" or "TONEINPUT" or "TONEINPUTS" or "PRINTBUTTON" or "PRINTBUTTONC" or
            "PRINTBUTTONLC" or "DEBUGPRINTFORM" or "DEBUGPRINTFORML" or "DRAWLINE" or "CUSTOMDRAWLINE";

    // A whole-line review cannot prove who spoke a buffered substring.
    internal static ReviewedOutput? ReviewedLine()
    {
        if (!Enabled || Annotations.Count == 0) return null;
        var line = GlobalStatic.Process?.State?.CurrentLine;
        if (ControlOutput(line) || line?.Position is not { Filename.Length: > 0 } at || line.ParentLabelLine is not { LabelName.Length: > 0 } label ||
            !Annotations.ContainsKey((at.Filename.ToUpperInvariant(), label.LabelName.ToUpperInvariant(), at.LineNo)))
            return null;
        var statement = Source(line);
        if (Annotation(statement, Active) is not { WholeLine: true, DefinitionLine: > 0, Disposition: "original" } item)
            return null;
        if (item.ResultCommand is null && item.Voice != "narrator") return null;
        return new(statement, item.ResultCommand) {
            CommandRequest = item.ResultCommand is not null && Active is { CommandRequest: { } request } call &&
                statement.File == call.Source.File && statement.Function == call.Source.Function &&
                statement.DefinitionLine == call.Source.DefinitionLine ? request : null
        };
    }

    private static long? Target => GlobalStatic.VEvaluator is null ? null : GlobalStatic.VEvaluator.TARGET;

    private static KojoTrace Trace(Call call, string phase, KojoSource source,
        string? instruction = null, KojoSource? selected = null, long? result = null, string? boundary = null)
    {
        var annotation = Annotation(source, call);
        return new(phase, call.Epoch, call.Root, call.Id, call.Parent?.Id, call.CommandRequest,
            source, Target, call.Event, call.EventNumber, call.Author,
            call.Route, annotation?.Disposition ?? "unknown",
            instruction, selected, result, boundary);
    }

    private static void Emit(KojoTrace trace) =>
        NextBridge.Record("kojo", source: new(trace.Source.File, trace.Source.Line, trace.Source.Function), kojo: trace);

    internal static void Enter(CalledFunction called, UserDefinedFunctionArgument? args)
    {
        if (!NextBridge.IsOwnerThread) return;
        string label = called.CurrentLabel.LabelName;
        // Lifecycle identity remains observable without enabling detailed kojo tracing.
        // LOAD can keep the same VM SessionId; resource readers must discard that old epoch.
        if (label.Equals("SYSTEM_TITLE", StringComparison.OrdinalIgnoreCase) ||
            label.Equals("EVENTFIRST", StringComparison.OrdinalIgnoreCase) ||
            label.Equals("EVENTLOAD", StringComparison.OrdinalIgnoreCase))
        {
            if (_enabled && _last is { } previous)
                Emit(Trace(previous, "reset", Source(called.CurrentLabel), boundary: label.ToUpperInvariant()));
            _epoch++; _last = null; _settledRequest = null; _question = null;
            if (ReviewedFunctions.Count == 0) return;
        }
        if (!_enabled) return;
        string name = label.ToUpperInvariant();
        var parent = GlobalStatic.Process.State.NextRegionCalls
            .LastOrDefault(c => !ReferenceEquals(c, called) && c.NextKojoCall?.Epoch == _epoch)?.NextKojoCall;
        // A reviewed print outside a KOJO dispatch needs an actual call identity for splits.
        // Do not opt its callees into tracing, allocate an action, or change live speaker state.
        if (parent?.Route == "reviewed-print") parent = null;
        var action = NativeRegion.CurrentAction;
        // TRAIN_MESSAGE can run after COM returned. Bind the actual message
        // definition to the still-open action, not the latest input or target.
        var position = called.CurrentLabel.Position;
        long? resultRequest = position?.Filename == "N01-1221.ir39" &&
            action is { RequestId: >= 0, FollowingRequestId: null, Source.Revision: ReadingPacket } &&
            action.Source.Function == action.Function && label == "MESSAGE_" + action.Function
                ? action.RequestId : null;
        bool interlude = position?.Filename == "N01-500.ir39" && label is ("AFFAIR_DISCLOSURE" or "SYOTAIMEN");
        if (parent is null && name is not ("COM300" or "KOJO_MESSAGE_SEND"))
        {
            if (position is not null && (resultRequest.HasValue || interlude ||
                ReviewedFunctions.Contains((position.Filename, label, position.LineNo))))
            {
                long key = ++_callId;
                called.NextKojoCall = new Call(key, key, null, Source(called.CurrentLabel), _epoch,
                    resultRequest, null, null) { Route = "reviewed-print",
                        Reading = resultRequest.HasValue ? KojoVoice.Command : null };
            }
            return;
        }
        var source = Source(called.CurrentLabel);
        long id = ++_callId;
        long? command = parent?.CommandRequest ??
            (action is { FollowingRequestId: null } ? action.RequestId : null);
        var call = new Call(id, parent?.Root ?? id, parent, source, _epoch, command,
            name == "KOJO_MESSAGE_SEND" ? args?.TransporterStr.FirstOrDefault() : parent?.Event,
            name == "KOJO_MESSAGE_SEND" && args?.TransporterInt.Length > 1 ? args.TransporterInt[1] : parent?.EventNumber);
        call.Author = name == "KOJO_MESSAGE_SEND" ? null : parent?.Author;
        call.Route = name == "KOJO_MESSAGE_SEND" ? "unknown" : parent?.Route ?? "unknown";
        if (call.Author is { } author && call.Event is { Length: > 0 } category)
        {
            for (var scope = parent; scope is not null; scope = scope.Parent)
            {
                if (scope.Source.Function != "KOJO_MESSAGE_SEND") continue;
                if (scope.Author == author && scope.Id < author.CallId && author.CallId < id &&
                    source.Revision is not null && source.Revision == scope.Source.Revision &&
                    source.Revision == author.Resolver.Revision)
                    call.SelectedBranch = new(scope.Id, scope.Source, category, call.EventNumber, source);
                break;
            }
        }
        if (source.Revision == ReadingPacket && call.SelectedBranch is { } branch &&
            parent is not null && call.Author?.Result is not null &&
            called.ReturnAddress is InstructionLine caller &&
            Source(caller) is { Revision: ReadingPacket } site && site.File == parent.Source.File &&
            site.Function == parent.Source.Function && site.DefinitionLine == parent.Source.DefinitionLine)
        {
            bool direct = parent.Id == branch.DispatcherId &&
                caller.Function.Name is ("TRYCCALLFORM" or "TRYCALLFORM" or "CALLFORM");
            if (direct && branch.Event == "ENCOUNTER") call.Reading = KojoVoice.Encounter;
            // Some selected handlers delegate to a concrete variant in their
            // own source. A utility inheriting Event or Target is not proof.
            bool variant = parent.Reading == KojoVoice.Command && source.File == parent.Source.File &&
                parent.SelectedBranch is { } selected && selected.DispatcherId == branch.DispatcherId &&
                selected.Number == branch.Number && parent.CommandRequest == command && parent.Author == call.Author &&
                caller.Function.Name is ("CALL" or "TRYCALL" or "TRYCCALL" or "CALLFORM" or "TRYCALLFORM" or "TRYCCALLFORM");
            if (branch.Event == "COMMAND" && branch.Number is >= 0 && command.HasValue && (direct || variant))
                call.Reading = KojoVoice.Command;
        }
        if (resultRequest.HasValue && command == resultRequest && call.Event is (null or "COMMAND"))
            call.Reading = KojoVoice.Command;
        if (source.Revision is not null)
        {
            if (AuthorRoute.IsMatch(name)) call.Route = name.EndsWith("_00", StringComparison.Ordinal) ? "author-generic" : "author-specific";
            else if (name == "TRAIN_MESSAGE") call.Route = "native-generic";
        }
        called.NextKojoCall = call;
        _last = call;
        Emit(Trace(call, "enter", source, selected: called.ReturnAddress is null ? null : Source(called.ReturnAddress)));
    }

    internal static void Returned(CalledFunction called, long? result)
    {
        if (!Enabled) return;
        if (_question is { } question && ReferenceEquals(called, question.Owner)) _question = null;
        if (called.NextKojoCall is not { } call || call.Epoch != _epoch) return;
        if (call.Route == "reviewed-print") { called.NextKojoCall = null; return; }
        if (call.Source.Revision is not null && Resolver.IsMatch(call.Source.Function.ToUpperInvariant()))
        {
            // These are already assigned original values. No expression evaluation / call / RNG.
            var selection = new KojoAuthor(call.Id, call.Source, result,
                NativeRegion.ReadValue("RESULTS", 0) as string, NativeRegion.ReadValue("RESULTS", 1) as string);
            call.Author = selection;
            // A resolver changes this dispatch, not an unrelated previous or outer dispatch.
            for (var parent = call.Parent; parent is not null; parent = parent.Parent)
                if (parent.Source.Function.Equals("KOJO_MESSAGE_SEND", StringComparison.OrdinalIgnoreCase))
                { parent.Author = selection; break; }
        }
        var line = GlobalStatic.Process.State.CurrentLine;
        bool explicitReturn = line is InstructionLine instruction &&
            instruction.Function.Name is "RETURN" or "RETURNF" &&
            ReferenceEquals(line.ParentLabelLine, called.CurrentLabel);
        Emit(Trace(call, "return", explicitReturn ? Source(line) : call.Source,
            result: result, boundary: explicitReturn ? "function-return-not-settlement" : "implicit-return-not-settlement"));
        _last = call.Parent ?? call;
        called.NextKojoCall = null;
    }

    internal static Call? BeforeInstruction(InstructionLine instruction)
    {
        if (!Enabled) return null;
        string name = instruction.Function.Name;
        return name is "IF" or "SIF" or "SELECTCASE" ||
            name.Contains("GOTO", StringComparison.Ordinal) || name.Contains("JUMP", StringComparison.Ordinal) ||
            name.StartsWith("TRYC", StringComparison.Ordinal) ? Current : null;
    }

    internal static void AfterInstruction(Call? call, InstructionLine instruction, LogicalLine? selected)
    {
        if (!Enabled || call is null || call.Epoch != _epoch) return;
        // Read the VM's chosen destination, never evaluate the condition a second time.
        Emit(Trace(call, "control", Source(instruction), instruction.Function.Name, Source(selected),
            boundary: "observed-control-destination"));
    }

    // Bind the wait to its live caller, not to a name, a target or the last COM.
    // Passive waits may suspend the same caller. Another decision or a return
    // retires the question. The UI independently verifies every consumption.
    private static void ObserveQuestion(NativeFrame frame)
    {
        if (_question is { } previous && previous.LoadEpoch == frame.LoadEpoch &&
            frame is { Ended: false, Error: null, RequestId: >= 0, InputType: "EnterKey" or "AnyKey",
                TimeoutMs: <= 0, Choices.IsEmpty: true, InputActor.Kind: "player" } &&
            GlobalStatic.Process.State.NextRegionCalls.Any(c => ReferenceEquals(c, previous.Owner))) return;
        _question = null;
        if (frame is not { RequestId: >= 0, InputType: "IntValue", TimeoutMs: <= 0, InputActor.Kind: "player" } ||
            frame.Choices.IsDefaultOrEmpty) return;
        var state = GlobalStatic.Process.State;
        var stack = state.NextRegionCalls;
        if (stack.Count < 2 || stack[^1].ReturnAddress is not { } site || state.CurrentLine is not { } line) return;
        var wait = Source(line);
        var caller = Source(site);
        if (wait.Revision is null || caller.Revision != wait.Revision ||
            wait.File != frame.SourceFile || wait.Line != frame.SourceLine || wait.Function != frame.FunctionName ||
            !ReferenceEquals(site.ParentLabelLine, stack[^2].CurrentLabel) ||
            !ReferenceEquals(line.ParentLabelLine, stack[^1].CurrentLabel)) return;
        _question = (stack[^2], caller, wait, frame.RequestId, frame.Revision, frame.LoadEpoch);
    }

    private static KojoAnswer? AnswerFor(KojoInteraction? rule, string? revision)
    {
        if (rule is null) return null;
        static KojoSource Anchor(NativeSource s, int definition, string? packet) =>
            new(s.File, s.Line, s.Function, definition, packet);
        if (_question is { } q && q.Wait == Anchor(rule.Wait, rule.WaitDefinitionLine, revision) &&
            q.Caller == Anchor(rule.Caller, rule.CallerDefinitionLine, revision) &&
            GlobalStatic.Process.State.NextRegionCalls.Any(c => ReferenceEquals(c, q.Owner)))
            return new(q.Request, q.Revision, rule.Choice, rule.Value);
        return new(null, null, rule.Choice, rule.Value);
    }

    // Capture at string acceptance. Flush can occur at a later WAIT, in
    // another function, or after the command has already returned.
    private static KojoVoice? ReadingAt(Call call, KojoSource source, LogicalLine? line)
    {
        if (source.Revision != ReadingPacket || call.Source.Revision != ReadingPacket ||
            source.DefinitionLine <= 0 || source.Line <= source.DefinitionLine ||
            source.File != call.Source.File || source.Function != call.Source.Function ||
            source.DefinitionLine != call.Source.DefinitionLine ||
            line is not InstructionLine instruction || instruction.Function.Name is not
                ("PRINT" or "PRINTL" or "PRINTW" or "PRINTFORM" or "PRINTFORML" or "PRINTFORMW" or
                 "PRINTFORMK" or "PRINTFORMKL" or "PRINTFORMKW" or "PRINTFORMD" or "PRINTFORMDL" or
                 "PRINTFORMDW" or "PRINTPLAIN" or "PRINTPLAINFORM" or "PRINTS" or "PRINTSL" or "PRINTSW"))
            return null;
        // Only record the print shape. A completed reviewed result in this
        // exact dispatch must precede it before history can admit the fragment.
        if (call.Reading is null && instruction.Function.Name == "PRINTFORM" &&
            call.CommandRequest.HasValue && call.SelectedBranch is { Event: "COMMAND", Number: -1 } &&
            source.File == "N01-1221.ir39" && ReviewedFunctions.Contains((source.File, source.Function, source.DefinitionLine)))
            return FormattedContinuation;
        // Independent transition statements from the linked packet. Do not
        // include the surrounding menu, prompts or other calls in their file.
        if (source.File == "N01-500.ir39" &&
            (source is { Function: "AFFAIR_DISCLOSURE", Line: 451 or 453 } or { Function: "SYOTAIMEN", Line: 768 }))
            return KojoVoice.Interlude;
        // A name or location can be written before the terminal print.
        // This fragment has no reading authority on its own.
        if (source is { File: "N01-500.ir39", Function: "AFFAIR_DISCLOSURE" } &&
            instruction.Function.Name is ("PRINT" or "PRINTFORM" or "PRINTFORMK" or "PRINTFORMD" or
                "PRINTPLAIN" or "PRINTPLAINFORM" or "PRINTS"))
            return KojoVoice.InterludeLead;
        // The dispatcher can have returned before the resolved handler prints.
        // This only identifies a real text instruction; history must still match
        // the earlier generic dispatch, receipt, resolver and live invocation.
        if (call.SelectedBranch is null && call.CommandRequest.HasValue &&
            call.Author is { Result: not null, Resolver.Revision: ReadingPacket } author &&
            call.Root < author.CallId && author.CallId < call.Id && call.Event is (null or "" or "COMMAND") &&
            (call.EventNumber is null or -1 || call.EventNumber is >= 0 &&
                NativeRegion.CurrentAction is { Source.Revision: ReadingPacket } active &&
                active.RequestId == call.CommandRequest &&
                active.Function == "COM" + call.EventNumber.Value.ToString(CultureInfo.InvariantCulture)))
            return KojoVoice.Command;
        return call.Reading;
    }

    internal static KojoContext? OutputContext()
    {
        var call = Active;
        if (call is null) return null;
        var line = GlobalStatic.Process.State.CurrentLine;
        var source = Source(line);
        var annotation = ControlOutput(line) ? null : Annotation(source, call);
        // Never turn a failed explicit annotation filter into a generic reading.
        var reading = annotation is null ? ReadingAt(call, source, line) : null;
        if (reading is not null && Annotations.ContainsKey((source.File.ToUpperInvariant(),
            source.Function.ToUpperInvariant(), source.Line))) reading = null;
        if (call.Route == "reviewed-print" && ((annotation is null && reading is null) || source.File != call.Source.File ||
            source.DefinitionLine != call.Source.DefinitionLine || source.Function != call.Source.Function)) return null;
        var voice = annotation is { Voice: not "unknown" }
            ? new KojoVoice(annotation.Voice, annotation.CharacterNumber, "reviewed-exact-source-statement")
            : reading ?? new KojoVoice("unknown", null, "no-explicit-speaker-evidence; target-is-not-speaker");
        string route = source.Revision is null ? "unknown" : call.Route;
        string disposition = annotation?.Disposition ?? "unknown";
        if (source.Revision is null) { voice = new("unknown", null, "unbound-source"); }
        return new(_epoch, call.Root, call.Id, ++_fragmentId, call.CommandRequest, source, Target,
            call.Author, route, disposition, voice) {
                Answer = AnswerFor(annotation?.Interaction, source.Revision),
                ResultCommand = annotation?.ResultCommand,
                SelectedBranch = call.SelectedBranch
            };
    }

    internal static KojoTrace? Mutation(string kind) => Current is { } call
        ? Trace(call, "display", Source(GlobalStatic.Process.State.CurrentLine), boundary: kind) : null;

    internal static KojoState? Snapshot() => !_configured ? null :
        new(_enabled ? "observed" : "unavailable", _epoch, _last?.Root, _error);

    internal static KojoTrace? Boundary(NativeFrame frame)
    {
        if (!Enabled) return null;
        ObserveQuestion(frame);
        var call = Current ?? _last;
        if (call is null || call.Epoch != _epoch) return null;
        var action = frame.Region?.Action;
        var source = Source(GlobalStatic.Process.State.CurrentLine);
        if (call.CommandRequest is not null && call.CommandRequest == action?.RequestId &&
            action.FollowingRequestId is { } request && _settledRequest != request)
        {
            _settledRequest = request;
            return Trace(call, "settlement", source, boundary: "H04-following-native-train-wait");
        }
        return Current is not null && frame.RequestId >= 0
            ? Trace(call, "wait", source, boundary: frame.InputType) : null;
    }

    internal static ImmutableArray<KojoSpan> Slice(ImmutableArray<KojoSpan> spans, int start, int length)
    {
        var result = ImmutableArray.CreateBuilder<KojoSpan>();
        foreach (var span in spans)
        {
            int a = Math.Max(start, span.Start), b = Math.Min(start + length, span.Start + span.Length);
            if (b > a) result.Add(span with { Start = a - start, Length = b - a,
                OriginOffset = span.OriginOffset + a - span.Start });
        }
        return result.ToImmutable();
    }
}
