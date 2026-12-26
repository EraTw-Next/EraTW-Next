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

    private PresentationWaitKey? CurrentCommandWait()
    {
        if (_closing || _transitioning || _privacy || _shown is not { Ended: false, Error: null } frame ||
            _submittedRevision == frame.Revision || NextBridge.Latest is not { Ended: false, Error: null } latest ||
            _submittedRevision == latest.Revision) return null;
        var key = KeyOf(latest);
        return latest.SameInput(frame) || key.SameDecision(KeyOf(frame)) ? key : null;
    }

    private NativeFrame? ResolveChoice(ChoiceIntent intent)
    {
        if (CurrentCommandWait() is not { } wait) return null;
        var original = KeyOf(intent.Frame);
        if (wait == original) return intent.Frame;
        if (!original.SameDecision(wait) || NextBridge.Latest is not { } live || KeyOf(live) != wait ||
            !NativeDecision.Allows(live, original.Decision!, intent.Value)) return null;
        return live;
    }

    private bool DispatchPresented(NativeFrame frame, string value, Func<string, bool> submit) =>
        _commands.TryDispatch(KeyOf(frame), value, submit);
}
