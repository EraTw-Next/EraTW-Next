#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameView;
using GlobalStatic = MinorShift.Emuera.GlobalStatic;

public partial class EmueraThread
{
    private sealed record AgentLine(Guid Session, long Load, long Content, long Request, long Root,
        long Command, string Speaker, string Raw, string File, int Line);
    private sealed record AgentView(AgentLine Line, long PreviousRevision, long Baseline, string? Text);
    private sealed record AgentBinding(NativeFrame Frame, AgentPolicy Policy, CancellationToken Stop,
        RegionPerson? Target, AgentLine? Line)
    {
        internal bool Submitted;
    }
    private sealed record PendingAgent(AgentBinding Grant, AgentCommand Command)
    {
        internal TaskCompletionSource<AgentResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private PendingAgent? nextPendingAgent;
    private AgentBinding? nextAgentBinding;
    private AgentPolicy nextAgentPolicy;
    private (Guid Session, long Load, long Content)? nextDeveloperBranch;
    private AgentView? nextAgentView;
    private AgentTransaction nextAgentTransaction = new(); // VM only; never handed to the view

    private static bool SameAgentWait(NativeFrame a, NativeFrame b) => a.SessionId == b.SessionId &&
        a.LoadEpoch == b.LoadEpoch && a.ContentEpoch == b.ContentEpoch && a.RequestId == b.RequestId &&
        a.Revision == b.Revision && a.DecisionId == b.DecisionId;

    // inputGate held. Ignore only the pending bit of our own envelope, not a grant/revoke epoch.
    private bool AgentWaitCurrent(NativeFrame frame) => running && NextBridge.IsRecording &&
        pendingInput is null && nextPendingCheckpoint is null &&
        NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) &&
        NextBridge.Latest is { Error: null, TimeoutMs: <= 0, AtBuiltInTitle: false, DecisionId.Length: > 0,
            Region.Status: "observed", InputActor.Kind: "player", TrialScrollInput: true } live &&
        live.FunctionName != "SYSTEM_TITLE" && SameAgentWait(frame, live) && ReferenceEquals(frame.Region, live.Region) &&
        frame.InputControl is { Owner: "player", Pending: false, Permit: null } &&
        _nextAuthority.PlayerMaySubmit(live) && _nextAuthority.Access(live, false) == frame.InputControl;

    internal AgentMode SetNextAgentPolicy(AgentPolicy policy, NativeFrame? approval)
    {
        lock (inputGate)
        {
            nextAgentBinding = null; // also retires a queued grant on downgrade then re-confirmation
            nextDeveloperBranch = null;
            if (policy.Allows(AgentMode.Developer))
            {
                if (approval is null || NextMailboxBusy || !AgentWaitCurrent(approval)) policy = default;
                else nextDeveloperBranch = (approval.SessionId, approval.LoadEpoch, approval.ContentEpoch);
            }
            nextAgentPolicy = policy;
            return policy.EffectiveMode;
        }
    }

    private AgentPolicy LiveAgentPolicy(NativeFrame frame) => nextAgentPolicy.Allows(AgentMode.Developer) &&
        nextDeveloperBranch != (frame.SessionId, frame.LoadEpoch, frame.ContentEpoch) ? default : nextAgentPolicy;

    private static RegionPerson? AgentTarget(NativeFrame frame)
    {
        if (frame.Region is not { Status: "observed" } region ||
            region.People.Where(p => p.IsTarget).Take(2).ToArray() is not [var target] ||
            target.Index < 0 || target.Number is null || target.Fields.Where(f => f.Variable == "CFLAG" &&
                f.Indices.Length == 2 && f.Indices[0] == target.Index && f.Indices[1] == 2).Take(2).ToArray() is not
                [{ Unit: "native-affection-unit", Unknown: null, Value: long, Source.File.Length: > 0 }]) return null;
        return target;
    }

    private static AgentLine? AgentLineAt(NativeFrame frame, string? speaker)
    {
        if (speaker is null || frame is not { FunctionName: "COM300", InputType: "EnterKey",
            Kojo: { Status: "observed", LastRootId: long root } kojo,
            Region: { Status: "observed", Action: { Function: "COM300" } action } region } ||
            kojo.Epoch != frame.ContentEpoch || frame.Lines.IsDefaultOrEmpty || string.IsNullOrWhiteSpace(frame.Lines[^1]) ||
            !region.People.Any(p => p.Id == speaker && p.Number is not null)) return null;
        return new(frame.SessionId, frame.LoadEpoch, frame.ContentEpoch, frame.RequestId, root,
            action.RequestId, speaker, frame.Lines[^1], frame.SourceFile, frame.SourceLine);
    }

    internal AgentVmScope BindNextAgent(NativeFrame observed, AgentPolicy policy, CancellationToken stop) =>
        BindNextAgent(observed, policy, stop, null);

    internal AgentVmScope BindNextAgent(NativeFrame observed, AgentPolicy policy, CancellationToken stop, string? speaker)
    {
        lock (inputGate)
        {
            if (!stop.CanBeCanceled || stop.IsCancellationRequested || nextAgentBinding?.Stop == stop ||
                NextMailboxBusy || !AgentWaitCurrent(observed)) return new(false, [], null);
            var live = NextBridge.Latest!;
            var effective = policy.Intersect(LiveAgentPolicy(live));
            var target = AgentTarget(live);
            var line = effective.Allows(AgentMode.Developer) ? AgentLineAt(live, speaker) : null;
            nextAgentBinding = new(observed, effective, stop, target, line);
            long baseline = nextAgentView is { } view && view.Line == line ? view.Baseline : 0;
            return new(target is not null, [], line is null ? null : baseline.ToString(CultureInfo.InvariantCulture));
        }
    }

    internal string? NextAgentDialogue(NativeFrame frame)
    {
        lock (inputGate)
            return nextAgentView is { Text: not null } view && frame.Revision > view.PreviousRevision &&
                NextBridge.Latest is { Ended: false, Error: null } live && SameAgentWait(frame, live) &&
                AgentLineAt(live, view.Line.Speaker) == view.Line ? view.Text : null;
    }

    private AgentCode CheckAgent(AgentBinding grant, AgentCommand command)
    {
        if (grant.Stop.IsCancellationRequested || !ReferenceEquals(grant, nextAgentBinding)) return AgentCode.Cancelled;
        if (!AgentWaitCurrent(grant.Frame)) return AgentCode.Stale;
        return grant.Policy.Intersect(LiveAgentPolicy(grant.Frame)).Check(command,
            c => AgentTransaction.Supports(c, grant.Target is not null, grant.Line is not null));
    }

    internal Task<AgentResult> NextRequestAgent(NativeFrame observed, AgentCommand command, CancellationToken stop)
    {
        PendingAgent request;
        lock (inputGate)
        {
            if (stop.IsCancellationRequested) return Task.FromResult(new AgentResult(AgentCode.Cancelled));
            if (nextAgentBinding is not { Submitted: false } grant || grant.Stop != stop ||
                !ReferenceEquals(grant.Frame, observed)) return Task.FromResult(new AgentResult(AgentCode.Forbidden));
            grant.Submitted = true;
            var code = NextMailboxBusy ? AgentCode.Conflict : CheckAgent(grant, command);
            if (code != AgentCode.Ready) return Task.FromResult(new AgentResult(code));
            nextPendingAgent = request = new(grant, command);
        }
        SignalInputEvent(); // lifecycleGate is never acquired under inputGate
        return request.Result.Task;
    }

    private static CharacterData? AgentCharacter(RegionPerson person)
    {
        var roster = GlobalStatic.VariableData?.CharacterList;
        if (roster is null || person.Index < 0 || person.Index >= roster.Count) return null;
        var actor = roster[(int)person.Index];
        return actor.NO == person.Number && (person.Name is null || person.Name ==
            actor.DataString[(int)(VariableCode.CALLNAME & VariableCode.__LOWERCASE__)]) ? actor : null;
    }

    private static SparseArray<long>? AgentAffection(RegionPerson target)
    {
        if (GlobalStatic.VEvaluator?.TARGET != target.Index || AgentCharacter(target) is not { } actor) return null;
        var table = actor.DataIntegerArray;
        const int index = (int)(VariableCode.CFLAG & VariableCode.__LOWERCASE__);
        if (index >= table.Length || table[index] is not { Length: > 2 } flags ||
            NativeRegion.ReadValue("CFLAG", target.Index, 2) is not long value || flags[2] != value ||
            !target.Fields.Any(f => f.Variable == "CFLAG" && f.Unit == "native-affection-unit" &&
                f.Indices.Length == 2 && f.Indices[0] == target.Index && f.Indices[1] == 2 && Equals(f.Value, value)))
            return null;
        return flags;
    }

    private void NextServiceAgent(EmueraConsole? console)
    {
        // Capture isolates probe failures and checks the VM owner, even with no Agent request.
        ModNativeAdapter.Capture(console);
        PendingAgent? request;
        lock (inputGate) request = nextPendingAgent;
        if (request is null) return;
        AgentResult result;
        try { result = ConsumeAgent(console, request); }
        catch (Exception) { result = new(AgentCode.Failed, null, "原生安全点不可用"); }
        lock (inputGate) nextPendingAgent = null;
        request.Result.TrySetResult(result);
    }

    private AgentResult ConsumeAgent(EmueraConsole? console, PendingAgent request)
    {
        var (grant, command) = request;
        var frame = grant.Frame;
        if (!NextBridge.IsOwnerThread || console is null || !ReferenceEquals(console, GlobalStatic.Console) ||
            GlobalStatic.Process is null || !console.NextAccepts(frame.RequestId) ||
            console.NextCaptureCheckpointWait(0) is not { Timelimit: <= 0 } wait || wait.Type.ToString() != frame.InputType ||
            NativeKojo.ContentEpoch != frame.ContentEpoch || !NativeInputRoles.IsCurrent(frame)) return new(AgentCode.Stale);
        var live = NextBridge.Latest;
        if (live is null || !SameAgentWait(frame, live) || NativeStatus.ReadNumber(live, "target") is long index &&
            GlobalStatic.VEvaluator?.TARGET != index) return new(AgentCode.Stale);

        SparseArray<long>? flags = null;
        if (command is AgentCommand.Affection or AgentCommand.Read or AgentCommand.Write)
        {
            if (grant.Target is not { } target || !ReferenceEquals(AgentTarget(live), target) ||
                (flags = AgentAffection(target)) is null) return new(AgentCode.Stale);
        }
        if (command is AgentCommand.Patch or AgentCommand.Console { Id: "rollback" })
        {
            if (grant.Line is not { } line || AgentLineAt(live, line.Speaker) != line || NativeKojo.Snapshot() != live.Kojo ||
                live.Region!.People.SingleOrDefault(p => p.Id == line.Speaker) is not { } speaker ||
                AgentCharacter(speaker) is null) return new(AgentCode.Stale);
            var screen = console.NextCapture(live.SessionId, live.Revision);
            if (screen.Lines.IsDefaultOrEmpty || screen.Lines[^1] != line.Raw || screen.SourceFile != line.File ||
                screen.SourceLine != line.Line || screen.FunctionName != live.FunctionName) return new(AgentCode.Stale);
        }

        AgentPolicy policy;
        AgentView? previous;
        lock (inputGate)
        {
            // Final consumption point. The envelope stays busy through publication and restoration.
            var code = CheckAgent(grant, command);
            if (code != AgentCode.Ready) return new(code);
            policy = grant.Policy.Intersect(LiveAgentPolicy(live));
            if (nextAgentView is { } old && AgentLineAt(live, old.Line.Speaker) != old.Line)
            {
                nextAgentView = null;
                nextAgentTransaction.ClearDialogue();
            }
            previous = nextAgentView;
        }

        (long Revision, string Decision)? published = null;
        void Publish()
        {
            if (flags is null && grant.Line is { } line)
            {
                // Stage for exactly the following revision. The UI consumes the journal concurrently.
                lock (inputGate) nextAgentView = new(line, live.Revision, nextAgentTransaction.Baseline, nextAgentTransaction.Dialogue);
            }
            NextBridge.Publish(console, force: true);
            if (NextBridge.Latest is not { Ended: false, Error: null } next || next.SessionId != live.SessionId ||
                next.RequestId != live.RequestId || next.LoadEpoch != live.LoadEpoch || next.ContentEpoch != live.ContentEpoch ||
                next.Revision <= live.Revision || (flags is not null && (AgentTarget(next) is not { } updated ||
                    updated.Id != grant.Target!.Id || !ReferenceEquals(AgentAffection(updated), flags))) ||
                (flags is null && grant.Line is { } anchor && AgentLineAt(next, anchor.Speaker) != anchor))
                throw new InvalidOperationException();
            if (next.DecisionId is { Length: > 0 } decision) published = (next.Revision, decision);
        }
        var result = nextAgentTransaction.Apply(policy, command, flags, live.RequestId, () =>
        {
            if (flags is null) Publish();
            else NativeRegion.PublishAgentAffection(grant.Target!, flags[2], Publish);
        });
        if (result.Code == AgentCode.Failed)
        {
            lock (inputGate) nextAgentView = previous;
            if (NextBridge.Latest is { } current && current.Revision != live.Revision && current.SessionId == live.SessionId &&
                current.LoadEpoch == live.LoadEpoch && console.NextAccepts(live.RequestId)) NextBridge.Publish(console, force: true);
        }
        return result.Code == AgentCode.Applied && published.HasValue ? result with { Published = published } : result;
    }

    private void NextCancelAgent()
    {
        PendingAgent? pending;
        lock (inputGate)
        {
            pending = nextPendingAgent;
            nextPendingAgent = null;
            nextAgentBinding = null;
            nextAgentPolicy = default;
            nextDeveloperBranch = null;
            nextAgentView = null;
            nextAgentTransaction = new();
        }
        pending?.Result.TrySetResult(new(AgentCode.Cancelled));
    }
}

namespace EraTW.Next.GEmuera
{
    internal static partial class NativeRegion
    {
        // INFO_TARGET_SITUATION caches the observed tuple. The menu-only path reads CFLAG on capture.
        internal static void PublishAgentAffection(RegionPerson target, long value, Action publish)
        {
            if (!Relations.TryGetValue(target.Index, out var fields)) { publish(); return; }
            var field = fields.Single(f => f.Variable == "CFLAG" && f.Unit == "native-affection-unit" &&
                f.Indices.Length == 2 && f.Indices[0] == target.Index && f.Indices[1] == 2);
            Relations[target.Index] = fields.SetItem(fields.IndexOf(field), field with { Value = value });
            try { publish(); }
            catch { Relations[target.Index] = fields; throw; }
        }
    }
}
