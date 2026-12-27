#nullable enable
using System;
using MinorShift.Emuera.GameView;
using EraTW.Next.GEmuera;

public partial class EmueraThread
{
    private readonly NativeInputAuthority _nextAuthority = new();
    private bool NextMailboxBusy => pendingInput is not null || nextPendingCheckpoint is not null || nextPendingAgent is not null || nextModRequest is not null;

    // Under inputGate, publication cannot replace Latest between the key
    // check and the clock sample. A timer may still be awaiting attachment.
    private static bool NextWindowOpen(NativeFrame frame) =>
        NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) &&
        TimedInputWindow.Open(NextBridge.RemainingMs(frame));

    // At consumption the owner can also see a native expiry before the
    // timeout callback publishes a replacement wait.
    private static bool NextOwnerWindowOpen(NativeFrame frame, EmueraConsole console) =>
        frame.TimeoutMs <= 0 || TimedInputWindow.Open(NextBridge.RemainingMs(frame)) &&
            !console.NextTimerExpired(frame.RequestId, MinorShift._Library.WinmmTimer.TickCount);

    internal void ResetNextAuthority() { lock (inputGate) _nextAuthority.Reset(); }
    internal void PublishNextInput(NativeFrame? frame, EmueraConsole? console = null)
    {
        lock (inputGate)
        {
            // Publish the clock before the matching frame becomes eligible
            // for enqueue. Neither key may change under an in-flight sender.
            if (console != null && frame != null) NextBridge.ObserveTimer(console, frame);
            _nextAuthority.Observe(frame);
            NextBridge.StoreLatest(frame);
        }
    }
    internal bool CanSubmitNextPlayer(NativeFrame displayed)
    {
        lock (inputGate)
            return !NextMailboxBusy && NextBridge.Latest is { } live && live.SameInput(displayed) &&
                NextWindowOpen(live) && _nextAuthority.PlayerMaySubmit(live);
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

    internal NativeAgentPermit? GrantNextAgent(string context, string role, NativeFrame? expected = null)
    {
        // NPC source verification can read a whole ERB. Keep it outside the
        // mailbox and recheck the exact publication and clock afterwards.
        var frame = NextBridge.Latest;
        if (frame is null || frame.DecisionId != context || !NativeInputRoles.IsCurrent(frame)) return null;
        lock (inputGate)
        {
            if (NextMailboxBusy || !ReferenceEquals(frame, NextBridge.Latest) || !NextWindowOpen(frame)) return null;
            // A UI confirmation owns only a new grant from its observed free
            // epoch. Never adopt another caller's idempotent grant.
            if (expected != null && (!frame.SameInput(expected) ||
                expected.InputControl is not { Permit: null, Pending: false } observed ||
                _nextAuthority.Access(frame, false) != observed)) return null;
            return _nextAuthority.Grant(frame, context, role);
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
            if (NextMailboxBusy || frame is null || frame.SessionId != session || frame.RequestId != request ||
                frame.Revision != revision || !NextWindowOpen(frame) || !_nextAuthority.PlayerMaySubmit(frame)) return false;
            pendingInput = BindNextInput(new PendingInput(value, false, 0, true), frame, "external");
            TrialInteractionTiming.Queued(frame, pendingInput.NextIntent, value);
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
                !NextWindowOpen(live) ||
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

    internal bool TrySubmitNextAgent(string context, string value, Guid permit, long? deadline = null,
        NativeFrame? expected = null)
    {
        var frame = NextBridge.Latest;
        if (frame is null || (expected != null && !frame.SameInput(expected)) ||
            !NativeDecision.Allows(frame, context, value) ||
            !NativeInputRoles.IsCurrent(frame)) return false;
        lock (inputGate)
        {
            if (NextMailboxBusy || !ReferenceEquals(frame, NextBridge.Latest) ||
                !NextWindowOpen(frame) || (deadline is long due && System.Environment.TickCount64 >= due)) return false;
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
    private bool NextPlayerMaySubmit() => !NextBridge.Enabled || nextPendingCheckpoint is null && nextPendingAgent is null && nextModRequest is null &&
        NextBridge.Latest is { } frame && NextWindowOpen(frame) && _nextAuthority.PlayerMaySubmit(frame);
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
        // A concurrent revoke or timeout during source verification must
        // win before BeginConsume. All mutable authority checks follow it.
        if (input.NextPermit.HasValue && (input.NextFrame is not { } candidate ||
            !NativeInputRoles.IsCurrent(candidate))) return false;
        lock (inputGate)
        {
            if (!NextBridge.Enabled) return input.NextAccess is null;
            if (!ReferenceEquals(pendingInput, input) || input.NextFrame is not { } frame ||
                !NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) ||
                !console.NextAccepts(frame.RequestId) || !NextOwnerWindowOpen(frame, console)) return false;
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
            if (input.NextDeadline is long deadline && System.Environment.TickCount64 >= deadline)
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

    private void NextCompleteInput(PendingInput input, string outcome)
    {
        if (input.NextFrame is { } frame)
        {
            // A timeout can advance to the same decision before consumption.
            // Observe keeps that permit for that decision, so release only this
            // unstarted envelope. Revoke refuses a started or newer permit.
            if (input.NextPermit is { } permit) RevokeNextAgent(frame.SessionId, permit);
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
