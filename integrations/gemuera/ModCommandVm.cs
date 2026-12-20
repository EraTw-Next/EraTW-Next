#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using MinorShift.Emuera.GameView;

public partial class EmueraThread
{
    private sealed record ModRequest(NativeFrame Frame, ModChoice Choice)
    {
        internal TaskCompletionSource<bool> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private ModRequest? nextModRequest;
    internal Task<bool> RequestMod(NativeFrame frame, ModChoice choice)
    {
        ModRequest request;
        lock (inputGate)
        {
            if (NextMailboxBusy || !AgentWaitCurrent(frame) || ModHost.Display(frame)?.Commands.Contains(choice) != true)
                return Task.FromResult(false);
            nextModRequest = request = new(frame, choice);
        }
        SignalInputEvent();
        return request.Done.Task;
    }
    private void NextServiceMod(EmueraConsole? console)
    {
        ModRequest? request;
        bool accepted = false;
        lock (inputGate)
        {
            request = nextModRequest;
            if (request is null) return;
            try
            {
                if (NextBridge.IsOwnerThread && AgentWaitCurrent(request.Frame) &&
                    console?.NextAccepts(request.Frame.RequestId) == true && NativeInputRoles.IsCurrent(request.Frame))
                {
                    accepted = ModHost.Execute(request.Choice.Owner, request.Choice.Id, () =>
                    {
                        NextBridge.Publish(console, force: true);
                        if (NextBridge.Latest is not { } current || current.SessionId != request.Frame.SessionId ||
                            current.RequestId != request.Frame.RequestId || current.LoadEpoch != request.Frame.LoadEpoch ||
                            current.ContentEpoch != request.Frame.ContentEpoch || current.Revision <= request.Frame.Revision)
                            throw new InvalidOperationException("Invalid mod publication");
                    });
                }
            }
            catch (Exception) { accepted = false; }
            finally { nextModRequest = null; }
        }
        request.Done.TrySetResult(accepted);
    }
    private void NextCancelMod()
    {
        lock (inputGate)
        {
            nextModRequest?.Done.TrySetResult(false);
            nextModRequest = null;
        }
    }
}
