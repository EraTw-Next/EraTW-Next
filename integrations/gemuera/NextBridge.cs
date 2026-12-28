#nullable enable
using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using MinorShift.Emuera.GameView;

namespace EraTW.Next.GEmuera;

/// <summary>
/// The native worker owns game state and input timing. Latest is only an input
/// snapshot. Presentation is an ordered, replayable journal, never a latest slot.
/// </summary>
internal static class NextBridge
{
    public static bool Enabled { get; set; }
    public static string HistoryDirectory { get; set; } = "";
    private static NativeFrame? _latest;
    // The journal cursor can see the newly appended state just before the
    // mailbox publishes it. This slot supplies display witnesses only.
    private static NativeFrame? _publishingSurface;
    internal static NativeFrame? SurfaceFor(NativeFrame shown)
    {
        // Publication installs Latest before clearing the transient slot.
        // Read in this order so a handoff between the two loads cannot hide both.
        if (Volatile.Read(ref _publishingSurface) is { } next && next.SameInput(shown)) return next;
        return Latest is { } live && live.SameInput(shown) ? live : null;
    }
    private static NativeInputReceipt? _lastInput;
    public static NativeInputReceipt? LastInput => Volatile.Read(ref _lastInput);
    private static PresentationJournal? _journal;
    private static Guid _session;
    private static long _revision, _lastRequest = long.MinValue;
    private static long _loadEpoch;
    private static int? _lastLoadedSlot;
    private static string _lastState = "";
    private static int _stopping, _recording, _ownerThread;
    public static NativeFrame? Latest => Volatile.Read(ref _latest);
    // Publication and authority invalidation share the existing mailbox lock.
    internal static void StoreLatest(NativeFrame? frame) => Volatile.Write(ref _latest, frame);
    public static PresentationJournal? Journal => Volatile.Read(ref _journal);
    public static Guid SessionId => Latest?.SessionId ?? Guid.Empty;
    public static bool IsRecording => Enabled && Volatile.Read(ref _recording) != 0;
    public static bool IsOwnerThread => Environment.CurrentManagedThreadId == Volatile.Read(ref _ownerThread);

    // VM-owner observations for this one output interval, never input rights.
    internal static long OutputStart { get; private set; }
    internal static long? LastWriter { get; private set; }

    public static void Begin()
    {
        if (!Enabled) return;
        Directory.CreateDirectory(HistoryDirectory);
        // Retire the last projection under inputGate before changing the branch.
        global::EmueraThread.instance.PublishNextInput(null);
        _clock.Clear();
        _session = Guid.NewGuid();
        global::EmueraThread.instance.ResetNextAuthority();
        Volatile.Write(ref _ownerThread, Environment.CurrentManagedThreadId);
        NativeRegion.Begin(_session);
        var journal = new PresentationJournal(
            Path.Combine(HistoryDirectory, _session.ToString("N") + ".etnlog"), _session);
        Journal?.Dispose();
        OutputStart = _revision = 0;
        LastWriter = null;
        ++_loadEpoch;
        _lastLoadedSlot = null;
        _lastRequest = long.MinValue;
        _lastState = "";
        Volatile.Write(ref _lastInput, null);
        Volatile.Write(ref _journal, journal);
        Volatile.Write(ref _stopping, 0);
        Volatile.Write(ref _recording, 1);
        journal.Append("begin");
        ModHost.Start();
    }

    public static void Record(string kind, string text = "", int count = 0, NativeSource? source = null,
        NativeFrame? state = null, KojoTrace? kojo = null, ImmutableArray<KojoSpan>? spans = null,
        NativeLineShape? line = null, ImmutableArray<int>? menuBreaks = null, NativeSkillBar? skillBar = null,
        NativeDisplayBarrier? barrier = null)
    {
        if (!IsRecording) return;
        var call = IsOwnerThread && (kind == "append" && source is { Line: > 0 } ||
            kind == "state" && state is { Ended: false, RequestId: >= 0 })
            ? MinorShift.Emuera.GameProc.ExecutionContext.CapturePresentationCall(_loadEpoch) : null;
        if (call is not null && skillBar is not null) call = call with { SkillBar = skillBar };
        if (call is not null && barrier is not null) call = call with { Barrier = barrier };
        var entry = Journal!.Append(kind, text, count, source, state, kojo, spans, line, menuBreaks, call);
        if (!IsOwnerThread) return;
        if (state is not null)
        {
            OutputStart = entry.Sequence;
            LastWriter = null;
        }
        else if (kind == "append" && !string.IsNullOrWhiteSpace(text)) LastWriter = call?.Id;
    }

    // Mirror the armed native deadline without polling console state on the UI
    // thread or issuing a new revision when a timer starts after publication.
    private static readonly WaitClock _clock = new();
    private static WaitStamp Stamp(NativeFrame frame) =>
        new(frame.SessionId, frame.LoadEpoch, frame.ContentEpoch, frame.RequestId, frame.Revision);
    internal static WaitTime? CaptureTime(KojoCore.WaitKey key) => _clock.Capture(key, Environment.TickCount64);
    internal static void RestoreTime(WaitTime time) => _clock.Restore(time, Environment.TickCount64);
    internal static bool Expired(KojoCore.WaitKey key) => Latest is { } frame &&
        _clock.Due(Stamp(frame), Environment.TickCount64) == key;

    internal static void ScheduleRefresh(long delay, long period) =>
        _clock.Schedule(Environment.TickCount64, delay, period);

    internal static void ObserveTimer(EmueraConsole console, NativeFrame frame)
    {
        var wait = MinorShift.Emuera.GlobalStatic.Process?.NextOwnedWait(frame.RequestId);
        long now = Environment.TickCount64;
        long? remaining = console.NextTimerRemaining(frame.RequestId, MinorShift._Library.WinmmTimer.TickCount);
        _clock.Bind(Stamp(frame), now, now + remaining, wait);
    }

    internal static long? RefreshRevision(NativeFrame shown) =>
        Latest is { } live && live.SameInput(shown)
            ? _clock.RefreshRevision(Stamp(shown), (long)Godot.Engine.GetProcessFrames(), Environment.TickCount64) : null;

    // Cancellation is a submission for the observed key, not a reset of the
    // current wait. A stale dispatcher must not cancel the subsequent request.
    internal static KojoCore.Step CancelWait(long request, KojoCore.WaitKey key) =>
        IsOwnerThread && MinorShift.Emuera.GlobalStatic.Process is { } process
            ? process.NextResumeKojo(request, new(key, 0, default, 3))
            : new(3, default, default, default, "INPUT_STALE");

    internal static (long AttachedAt, long Deadline)? TimerAttachment(NativeFrame shown) =>
        _clock.Attachment(Stamp(shown));

    internal static long? RemainingMs(NativeFrame shown)
    {
        if (shown.TimeoutMs <= 0 || Latest is not { } live || !live.SameInput(shown)) return null;
        return _clock.RemainingMs(Stamp(shown), Environment.TickCount64);
    }

    public static void Publish(EmueraConsole? console, bool force = false)
    {
        if (!Enabled || console is null || Volatile.Read(ref _recording) == 0) return;
        var identity = console.NextIdentity();
        if (IsOwnerThread && Latest is { } held && held.RequestId == identity.RequestId &&
            held.RequestId >= 0 && held.LoadEpoch == _loadEpoch && held.ContentEpoch == NativeKojo.ContentEpoch)
        {
            var due = _clock.Tick(Stamp(held), Environment.TickCount64);
            if (due != default && MinorShift.Emuera.GlobalStatic.Process is { } process &&
                process.NextKojo?.Waiting?.Key == due)
            {
                var step = process.NextResumeKojo(held.RequestId, new(due, 0, default, 2));
                if (step.Code != "INPUT_STALE")
                {
                    force = true;
                    identity = console.NextIdentity();
                }
            }
        }
        if (!force && identity.RequestId == _lastRequest && identity.State == _lastState)
        {
            if (Latest is { TimeoutMs: > 0 } current && _clock.RemainingMs(Stamp(current), Environment.TickCount64) is null)
                ObserveTimer(console, current);
            return;
        }
        var frame = console.NextCapture(_session, ++_revision) with { LoadEpoch = _loadEpoch, LastLoadedSlot = _lastLoadedSlot };
        frame = frame with { Region = NativeRegion.Capture(frame), Kojo = NativeKojo.Snapshot(),
            ContentEpoch = NativeKojo.ContentEpoch };
        if (MinorShift.Emuera.GlobalStatic.Process?.NextOwnedWait(frame.RequestId) is { Timing: 1 or 3 } wait)
            frame = frame with { TimeoutMs = wait.Deadline.Scalar, AuthorShowsTimer = true };
        var receipt = LastInput;
        if (receipt is { FollowingRequestId: null } && receipt.SessionId == _session)
        {
            receipt = receipt with { After = frame.World, FollowingRequestId = frame.RequestId,
                ObservedRevision = frame.Revision, Progress = receipt.Outcome != "handled" ? "rejected-or-failed" :
                    frame.RequestId < 0 ? "not-waiting" : frame.RequestId == receipt.RequestId ? "same-wait" : "next-wait" };
            Volatile.Write(ref _lastInput, receipt);
        }
        frame = frame with { Receipt = receipt, InputActor = NativeInputRoles.Capture(frame) };
        frame = frame with { DecisionId = NativeDecision.Fingerprint(frame) };
        ModHost.Project(frame);
        _lastRequest = identity.RequestId;
        _lastState = identity.State;
        // Screen mutations already have their own events; do not serialize the
        // entire accumulated screen again at every input boundary.
        bool surface = frame.ScrollTargets || frame.ValueEntry is not null ||
            frame.Primitive is not null || frame.ButtonSurface is not null;
        if (surface) Volatile.Write(ref _publishingSurface, frame);
        try
        {
            Record("state", state: frame with { Lines = ImmutableArray<string>.Empty },
                kojo: NativeKojo.Boundary(frame), barrier: console.NextDisplayBarrier(frame));
            global::EmueraThread.instance.PublishNextInput(frame, console);
            TrialInteractionTiming.Mark(frame, TrialInteractionTiming.Stage.Published);
        }
        finally { if (surface) Volatile.Write(ref _publishingSurface, null); }
    }

    // Runs on the VM owner after the original save reader returns successfully.
    // The load itself is native; this only retires projections from before it.
    internal static void LoadedSave(int slot) => CheckpointLoaded(slot);

    internal static void CheckpointLoaded(int? slot)
    {
        if (!IsRecording || !IsOwnerThread) return;
        global::EmueraThread.instance.PublishNextInput(null);
        _clock.Clear();
        NativeRegion.ResetAfterLoad();
        ++_loadEpoch;
        _lastLoadedSlot = slot;
        _lastRequest = long.MinValue;
        Volatile.Write(ref _lastInput, null);
    }

    public static void SuspendInput()
    {
        Volatile.Write(ref _stopping, 1);
        global::EmueraThread.instance.ResetNextAuthority();
    }

    internal static bool CanSubmitPlayer(NativeFrame? displayed) =>
        displayed is not null && global::EmueraThread.instance.CanSubmitNextPlayer(displayed);

    public static NativeFrame? Observe() => global::EmueraThread.instance.ObserveNextInput();
    public static NativeAgentPermit? GrantAgent(string context, string role, NativeFrame? expected = null) =>
        global::EmueraThread.instance.GrantNextAgent(context, role, expected);
    public static bool RevokeAgent(Guid session, Guid permit) =>
        global::EmueraThread.instance.RevokeNextAgent(session, permit);
    public static bool ChooseAgent(string context, string value, Guid permit, long? deadline = null,
        NativeFrame? expected = null) =>
        global::EmueraThread.instance.TrySubmitNextAgent(context, value, permit, deadline, expected);

    public static bool Submit(Guid session, long request, long revision, string value)
    {
        var frame = Latest;
        if (!Enabled || Volatile.Read(ref _stopping) != 0 || frame is null || frame.Ended ||
            frame.RequestId < 0 || session != frame.SessionId || request != frame.RequestId || revision != frame.Revision || frame.InputType == "Void" ||
            frame.InputType == "PrimitiveMouseKey") return false;
        return global::EmueraThread.instance.TrySubmitNext(session, request, revision, value);
    }

    // Local Godot adapters only. Neither the text transport nor an Agent can
    // turn a string choice into a primitive key or supply pointer coordinates.
    internal static Guid? SubmitPrimitive(NativeFrame frame, NativeInputAccess access, NativeGesture gesture,
        int startX, int startY) =>
        global::EmueraThread.instance.TrySubmitNextGesture(frame, access, gesture, startX, startY);

    internal static Guid? SubmitButton(NativeFrame frame, NativeInputAccess access, int index, int mouseVk) =>
        global::EmueraThread.instance.TrySubmitNextGesture(frame, access, null, index: index, mouseVk: mouseVk);

    internal static void CancelGesture(Guid intent) => global::EmueraThread.instance.CancelNextGesture(intent);

    public static bool Choose(string context, string value)
    {
        var current = Latest;
        // No retries and no acceptance of an old raw request: rebind exactly once
        // to the CURRENT request only after the observed choice guard still matches.
        return NativeDecision.Allows(current, context, value) &&
            Submit(current!.SessionId, current.RequestId, current.Revision, value);
    }

    public static bool Matches(Guid session, long request, long revision) =>
        Enabled && Volatile.Read(ref _stopping) == 0 && Latest is { Ended: false } frame &&
        frame.RequestId >= 0 && frame.SessionId == session && frame.RequestId == request && frame.Revision == revision;

    internal static void InputCompleted(NativeFrame before, Guid intent, string value, string origin, string outcome)
    {
        // The input that selected the slot belonged to the pre-load branch.
        if (before.LoadEpoch != _loadEpoch) return;
        var receipt = new NativeInputReceipt(before.SessionId, before.RequestId, before.Revision,
            outcome, _revision + 1, origin) {
            IntentId = intent, DecisionId = before.DecisionId, Value = value, Before = before.World,
            SubmittedAt = new(before.SourceFile, before.SourceLine, before.FunctionName)
        };
        Volatile.Write(ref _lastInput, receipt);
    }

    public static void End(Exception? error = null)
    {
        if (!Enabled) return;
        ModHost.Before(ModPoint.Shutdown, "session");
        SuspendInput();
        var previous = Latest;
        var terminal = previous is null
            ? new NativeFrame(_session, ++_revision, -1, "Void", -1, "Ended", [], [],
                false, "", 0, "", true, error?.ToString())
            : previous with { Revision = ++_revision, Ended = true, Error = error?.ToString() ?? previous.Error };
        try { Record("state", state: terminal with { Lines = ImmutableArray<string>.Empty }); }
        catch (Exception recordingError)
        {
            terminal = terminal with { Error = (error is null ? recordingError :
                new AggregateException(error, recordingError)).ToString() };
        }
        finally
        {
            ModHost.End();
            Volatile.Write(ref _recording, 0);
            try { Journal?.Dispose(); }
            catch (Exception closeError) { terminal = terminal with { Error = terminal.Error + "\n" + closeError }; }
            // Terminal failure remains observable even when the disk itself failed.
            global::EmueraThread.instance.PublishNextInput(terminal);
        }
    }
}
