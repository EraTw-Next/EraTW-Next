#nullable enable
using System;
using MinorShift.Emuera.GameView;
using EraTW.Next.GEmuera;

public partial class EmueraThread
{
    private readonly NativeInputAuthority _nextAuthority = new();
    private bool NextMailboxBusy => pendingInput is not null || nextPendingCheckpoint is not null || nextPendingAgent is not null || nextModRequest is not null;

    internal void ResetNextAuthority() { lock (inputGate) _nextAuthority.Reset(); }
    internal void PublishNextInput(NativeFrame? frame)
    {
        lock (inputGate)
        {
            _nextAuthority.Observe(frame);
            NextBridge.StoreLatest(frame);
        }
    }
    internal bool CanSubmitNextPlayer(NativeFrame displayed)
    {
        lock (inputGate)
            return !NextMailboxBusy &&
                NextBridge.Matches(displayed.SessionId, displayed.RequestId, displayed.Revision) &&
                _nextAuthority.PlayerMaySubmit(NextBridge.Latest);
    }
    internal NativeFrame? ObserveNextInput()
    {
        lock (inputGate)
        {
            var frame = NextBridge.Latest;
            return frame is null ? null : frame with { InputControl = _nextAuthority.Access(frame, NextMailboxBusy) };
        }
    }

    // This slot belongs to the presenting view, not the native input mailbox.
    internal sealed record BetaRender(int[] Actions, string? Overlay, string? Text);
    private (Guid Session, long Load) _betaBranch;
    private System.Collections.Generic.HashSet<string> _betaPlayed = new(StringComparer.Ordinal);

    internal string CommitNextBetaAdvice(NativeFrame observed, bool viewCurrent, BetaRender? candidate,
        ref BetaRender? display)
    {
        lock (inputGate)
        {
            var live = NextBridge.Latest;
            if (live is null || live.LoadEpoch != observed.LoadEpoch || live.SessionId != observed.SessionId ||
                live.DecisionId is not { Length: > 0 } decision || decision != observed.DecisionId ||
                live.ContentEpoch != observed.ContentEpoch || live.Error is not null || NextMailboxBusy ||
                !NextBridge.Matches(observed.SessionId, observed.RequestId, observed.Revision) ||
                observed.InputControl is not { Owner: "player", Pending: false, Permit: null } ||
                _nextAuthority.Access(live, false) != observed.InputControl || !viewCurrent) return "stale";

            // Cancel, redisplay and grant/revoke cannot unlock an already played decision.
            var branch = (live.SessionId, live.LoadEpoch);
            if (branch != _betaBranch)
            {
                _betaBranch = branch;
                _betaPlayed = new(StringComparer.Ordinal);
            }
            if (_betaPlayed.Contains(decision)) return "duplicate";
            if (candidate is null) return "invalid";
            _betaPlayed.Add(decision);
            display = candidate; // Atomic render handoff. No callbacks, Godot, parsing or I/O here.
            return "applied";
        }
    }

    internal NativeAgentPermit? GrantNextAgent(string context, string role)
    {
        lock (inputGate)
        {
            var frame = NextBridge.Latest;
            return NextMailboxBusy || frame is null || !NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) ||
                !NativeInputRoles.IsCurrent(frame) ? null : _nextAuthority.Grant(frame, context, role);
        }
    }
    internal bool RevokeNextAgent(Guid session, Guid permit)
    {
        lock (inputGate) return _nextAuthority.Revoke(session, permit);
    }

    // Reuse the real mailbox and its lifetime. Manual control remains manual;
    // an Agent cannot acquire control by winning an arrival race.
    internal bool TrySubmitNext(Guid session, long request, long revision, string value)
    {
        lock (inputGate)
        {
            var frame = NextBridge.Latest;
            if (NextMailboxBusy || !NextBridge.Matches(session, request, revision) ||
                !_nextAuthority.PlayerMaySubmit(frame) || NextBridge.RemainingMs(frame!) == 0) return false;
            pendingInput = BindNextInput(new PendingInput(value, false, 0, true), frame!, "external");
            TrialInteractionTiming.Queued(frame!, pendingInput.NextIntent, value);
        }
        SignalInputEvent();
        return true;
    }

    internal Guid? TrySubmitNextGesture(NativeFrame displayed, NativeInputAccess access,
        NativeGesture? gesture, int startX = 0, int startY = 0, int index = -1, int mouseVk = 0)
    {
        Guid intent;
        lock (inputGate)
        {
            var live = NextBridge.Latest;
            if (NextMailboxBusy || live is null || !live.SameInput(displayed) ||
                !NextBridge.Matches(displayed.SessionId, displayed.RequestId, displayed.Revision) ||
                !_nextAuthority.PlayerMaySubmit(live) || _nextAuthority.Access(live, false) != access) return null;
            PendingInput input;
            if (gesture is { } g)
            {
                if (live.InputType != "PrimitiveMouseKey" || live.Primitive is null ||
                    !ReferenceEquals(live.Primitive, displayed.Primitive) ||
                    (g.Key == 0 && g.Wheel == 0 && g.Data is not (1 or 2 or 4))) return null;
                string value = g.Key != 0 ? FormattableString.Invariant($"key:{g.Key}:{g.Data}") :
                    FormattableString.Invariant($"pointer:{g.Data}:{g.X}:{g.Y}:{g.Wheel}");
                input = new PendingInput(value, false, 0, false) { NextPrimitive = g, NextStart = (startX, startY) };
            }
            else
            {
                if (live.ButtonSurface is not { } buttons || !ReferenceEquals(buttons, displayed.ButtonSurface) ||
                    buttons.Targets.Length != displayed.Choices.Length || mouseVk is not (0 or 1 or 2 or 4) ||
                    buttons.Pointer && mouseVk == 0) return null;
                string value;
                if (index == -1 && buttons.Targets.IsEmpty && (buttons.BlankButtons & mouseVk) != 0)
                    value = "";
                else
                {
                    if ((uint)index >= (uint)buttons.Targets.Length ||
                        buttons.Targets[index].Choice != displayed.Choices[index]) return null;
                    value = buttons.Targets[index].Choice.Value;
                    for (int i = 0; i < buttons.Targets.Length; ++i)
                        if (i != index && buttons.Targets[i].Choice.Value == value) return null;
                }
                input = new PendingInput(value, false, mouseVk, true) { NextButtonIndex = index };
            }
            input.NextAccess = access;
            pendingInput = BindNextInput(input, live, gesture.HasValue ? "primitive-ui" : "native-ui");
            intent = input.NextIntent;
        }
        SignalInputEvent();
        return intent;
    }

    internal void CancelNextGesture(Guid intent)
    {
        lock (inputGate)
            if (pendingInput is { NextAccess: not null, NextStarted: false } input && input.NextIntent == intent)
                input.NextCancelled = true;
    }

    internal bool TrySubmitNextAgent(string context, string value, Guid permit, long? deadline = null)
    {
        lock (inputGate)
        {
            var frame = NextBridge.Latest;
            if (NextMailboxBusy || !NativeDecision.Allows(frame, context, value) ||
                !NextBridge.Matches(frame!.SessionId, frame.RequestId, frame.Revision) ||
                !NativeInputRoles.IsCurrent(frame)) return false;
            var permission = _nextAuthority.Submit(frame, permit);
            if (permission is null) return false;
            pendingInput = BindNextInput(new PendingInput(value, false, 0, true), frame, "agent-" + permission.Actor.Kind);
            pendingInput.NextIntent = permission.Id; // Reconcile even when the transport reply is lost.
            pendingInput.NextPermit = permission.Id;
            pendingInput.NextEpoch = permission.Epoch;
            pendingInput.NextDeadline = deadline;
        }
        SignalInputEvent();
        return true;
    }

    internal bool TrySubmitNextButton(string value, long generation, bool skip, int mouseButton)
    {
        lock (inputGate)
        {
            var frame = NextBridge.Latest;
            if (NextMailboxBusy || frame is null || generation != frame.ButtonGeneration ||
                !NextPlayerMaySubmit()) return false;
            pendingInput = BindNextInput(new PendingInput(value, skip, mouseButton, true), frame, "native-ui");
        }
        SignalInputEvent();
        return true;
    }

    // These two hooks are called inside the existing inputGate in native Input().
    private bool NextPlayerMaySubmit() => !NextBridge.Enabled || nextPendingCheckpoint is null && nextPendingAgent is null && nextModRequest is null && _nextAuthority.PlayerMaySubmit(NextBridge.Latest);
    private void NextBindPlayerInput(PendingInput input)
    {
        if (NextBridge.Enabled && NextBridge.Latest is { } frame)
            BindNextInput(input, frame, "native-ui");
    }
    private static PendingInput BindNextInput(PendingInput input, NativeFrame frame, string origin)
    {
        input.NextFrame = frame;
        input.NextOrigin = origin;
        input.NextIntent = Guid.NewGuid();
        return input;
    }

    private bool NextInputMatches(PendingInput input, EmueraConsole console)
    {
        lock (inputGate)
        {
            if (!NextBridge.Enabled) return input.NextAccess is null;
            if (!ReferenceEquals(pendingInput, input) || input.NextFrame is not { } frame ||
                !NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) ||
                !console.NextAccepts(frame.RequestId) ||
                (frame.TimeoutMs > 0 && (NextBridge.RemainingMs(frame) == 0 ||
                    console.NextTimerExpired(frame.RequestId, MinorShift._Library.WinmmTimer.TickCount)))) return false;
            // This is the final authorization point, on the VM owner thread.
            // After it returns true the operation has begun; revocation cannot
            // retroactively roll back game rules or authorize a resend.
            if (input.NextAccess is { } access)
            {
                if (input.NextCancelled || !ReferenceEquals(frame, NextBridge.Latest) ||
                    !_nextAuthority.PlayerMaySubmit(frame) || _nextAuthority.Access(frame, false) != access ||
                    console.LastButtonGeneration != frame.ButtonGeneration ||
                    (input.NextPrimitive is { } g
                        ? !console.NextGestureCurrent(frame, g, input.NextStart.X, input.NextStart.Y)
                        : !console.NextTargetCurrent(frame, input.NextButtonIndex, input.MouseButton))) return false;
                input.NextStarted = true;
                return true;
            }
            if (input.NextPermit is not { } permit) return _nextAuthority.PlayerMaySubmit(NextBridge.Latest);
            if (!NativeInputRoles.IsCurrent(frame) ||
                input.NextDeadline is long deadline && System.Environment.TickCount64 >= deadline)
            {
                _nextAuthority.Revoke(frame.SessionId, permit);
                return false;
            }
            return _nextAuthority.BeginConsume(NextBridge.Latest, permit, input.NextEpoch);
        }
    }

    // Entered only after NextInputMatches succeeds on the VM owner, under
    // the same consume/finally path as all other pending input.
    private static bool NextConsumePrimitive(PendingInput input, EmueraConsole console)
    {
        if (input.NextPrimitive is not { } g) return false;
        if (g.Key != 0) console.PressPrimitiveKey(g.Key, g.Data, 0);
        else
        {
            var point = new uEmuera.Drawing.Point(g.X, g.Y);
            global::GenericUtils.SetPointerPosition(g.X, g.Y);
            if (g.Wheel != 0) console.MouseWheel(point, g.Wheel);
            else console.MouseDown(point, g.Data switch
            {
                1 => MinorShift._Library.MouseButtons.Left,
                2 => MinorShift._Library.MouseButtons.Right,
                4 => MinorShift._Library.MouseButtons.Middle,
                _ => throw new InvalidOperationException()
            });
        }
        return true;
    }

    private static void NextCompleteInput(PendingInput input, string outcome)
    {
        if (input.NextFrame is { } frame)
        {
            NextBridge.InputCompleted(frame, input.NextIntent, input.Value, input.NextOrigin, outcome);
            TrialInteractionTiming.Receipt();
        }
    }

    sealed partial class PendingInput
    {
        internal NativeFrame? NextFrame;
        internal Guid NextIntent;
        internal string NextOrigin = "native-ui";
        internal Guid? NextPermit;
        internal long NextEpoch;
        internal long? NextDeadline;
        internal NativeInputAccess? NextAccess;
        internal NativeGesture? NextPrimitive;
        internal (int X, int Y) NextStart;
        internal int NextButtonIndex;
        internal bool NextStarted, NextCancelled;
    }
}
