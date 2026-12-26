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
            _submittedRevision == frame.Revision || NextBridge.Latest is not { } latest || !latest.SameInput(frame))
            return null;
        return KeyOf(frame);
    }

    private bool DispatchPresented(NativeFrame frame, string value, Func<string, bool> submit) =>
        _commands.TryDispatch(KeyOf(frame), value, submit);
}
