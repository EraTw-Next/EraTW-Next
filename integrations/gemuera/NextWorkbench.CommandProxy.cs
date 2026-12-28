#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private IHostCommandProxy _commands = null!;
    private readonly IInteractionMap _interactionMap = new InteractionMap();

    private static PresentationWaitKey KeyOf(NativeFrame frame) => new(frame.SessionId, frame.RequestId,
        frame.Revision, frame.LoadEpoch, frame.ContentEpoch, frame.ButtonGeneration, frame.DecisionId);

    // A wait can survive a round trip through agent control. Read ownership at
    // both ends of a gesture, independently of the final command dispatch.
    private static long? PlayerGestureEpoch(NativeFrame? shown, bool timedRoute = false)
    {
        if (shown == null || NextBridge.Observe() is not { Ended: false, Error: null,
            InputControl: { Owner: "player", Pending: false, Permit: null } access } live) return null;
        if (live.SameInput(shown)) return access.Epoch;
        // The presenter can still be binding the next tick of the same route.
        return timedRoute && shown is { FunctionName: "COM400", TimeoutMs: > 0 } &&
            live.RequestId > shown.RequestId && SameRouteWait(KeyOf(shown), live) ? access.Epoch : null;
    }

    private PresentationWaitKey? CurrentCommandWait()
    {
        if (_closing || _transitioning || _privacy || _shown is not { Ended: false, Error: null } frame ||
            _submittedRevision == frame.Revision || NextBridge.Latest is not { Ended: false, Error: null } latest ||
            _submittedRevision == latest.Revision) return null;
        return HostCommandProxy.Resolve(KeyOf(frame), KeyOf(latest), latest.SameInput(frame),
            NextBridge.RemainingMs(latest));
    }

    private NativeFrame? ResolveChoice(ChoiceIntent intent)
    {
        if (CurrentCommandWait() is not { } wait) return null;
        var original = KeyOf(intent.Frame);
        if (NextBridge.Latest is not { } live || KeyOf(live) != wait) return null;
        if (wait != original && (!original.SameDecision(wait) ||
            !NativeDecision.Allows(live, original.Decision!, intent.Value))) return null;
        if (intent.SearchIndex is int index && !SameTextTarget(intent.Frame, live, index)) return null;
        return wait == original ? intent.Frame : live;
    }

    // The display fingerprint does not carry the live graphical-input flag.
    private static bool SameTextTarget(NativeFrame shown, NativeFrame live, int index) =>
        live.ScrollTargets && (uint)index < (uint)shown.Choices.Length && (uint)index < (uint)live.Choices.Length &&
        live.Choices[index] == shown.Choices[index] && TextChoiceAllowed(live, live.Choices[index]);

    private bool DispatchPresented(NativeFrame frame, string value, Func<string, bool> submit) =>
        _commands.TryDispatch(KeyOf(frame), value, submit);

    // Resolve semantic redisplays once. Neither the mailbox nor the receipt
    // may silently move to another request after the proxy checks this key.
    private bool DispatchChoice(NativeFrame frame, string decision, string value) =>
        NativeDecision.Allows(frame, decision, value) && DispatchWait(frame, value);

    private bool DispatchWait(NativeFrame frame, string value) =>
        DispatchPresented(frame, value, original =>
            NextBridge.Submit(frame.SessionId, frame.RequestId, frame.Revision, original));

    private NativeAgentPermit? RequestAgentPermit(NativeFrame frame, string role)
    {
        NativeAgentPermit? permit = null;
        return frame.DecisionId is { Length: > 0 } decision && DispatchPresented(frame, role,
            requested => (permit = NextBridge.GrantAgent(decision, requested, frame)) != null) ? permit : null;
    }

    private bool DispatchAgentChoice(NativeFrame frame, string value, NativeAgentPermit permit, long deadline) =>
        DispatchPresented(frame, value, original =>
            NextBridge.ChooseAgent(permit.DecisionId, original, permit.Id, deadline, frame));

    // The immutable input permit and geometry are checked again by the engine.
    // The presentation proxy guards the wait, including release after a resize.
    private Guid? DispatchGesture(NativeFrame frame, string value, Func<Guid?> send)
    {
        Guid? receipt = null;
        return DispatchPresented(frame, value, _ => (receipt = send()).HasValue) ? receipt : null;
    }

    private Guid? DispatchPrimitive(NativeFrame frame, NativeInputAccess access, NativeGesture gesture, int x, int y) =>
        DispatchGesture(frame, "", () => NextBridge.SubmitPrimitive(frame, access, gesture, x, y));

    private Guid? DispatchButton(NativeFrame frame, NativeInputAccess access, int index, int vk) =>
        DispatchGesture(frame, index < 0 ? "" : frame.ButtonSurface!.Targets[index].Choice.Value,
            () => NextBridge.SubmitButton(frame, access, index, vk));

    // Cancellation belongs to the permit, not the newly displayed wait.
    // Never gate a revoked or abandoned view's cleanup on visible controls.
    private static bool RevokePlanPermit(NativeAgentPermit permit) =>
        NextBridge.RevokeAgent(permit.SessionId, permit.Id);

    private static void CancelPresentedGesture(Guid intent) => NextBridge.CancelGesture(intent);
}
