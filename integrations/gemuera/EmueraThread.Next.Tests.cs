#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class EmueraThread
{
    // Revoke an envelope in the ACTUAL mailbox before the owner worker can
    // take it. The calling Godot test then awaits the native rejection receipt.
    internal Guid AssertNextQueuedRevocation(NativeFrame frame,
        Func<NativeFrame, string, NativeAgentPermit?> request,
        Func<NativeFrame, string, NativeAgentPermit, long, bool> dispatch, Func<NativeAgentPermit, bool> revoke)
    {
        lock (inputGate)
        {
            var observed = ObserveNextInput()!;
            var competing = GrantNextAgent(frame.DecisionId!, "player")
                ?? throw new InvalidOperationException("Could not delegate test decision.");
            if (request(observed, "player") != null || ObserveNextInput()?.InputControl?.Permit != competing ||
                !RevokeNextAgent(frame.SessionId, competing.Id) || request(observed, "player") != null)
                throw new InvalidOperationException("Plan adopted a competing permit or reused a released epoch.");
            var free = ObserveNextInput()!;
            if (request(free with { SourceLine = free.SourceLine + 1 }, "player") != null)
                throw new InvalidOperationException("Plan ignored a changed source.");
            var permission = request(free, "player")
                ?? throw new InvalidOperationException("Could not grant a fresh observed plan.");
            string value = frame.Choices[0].Value;
            if (TrySubmitNextAgent(frame.DecisionId!, value, permission.Id, Environment.TickCount64) ||
                pendingInput is not null || GrantNextAgent(frame.DecisionId!, "player") != permission)
                throw new InvalidOperationException("Expired intent occupied the mailbox or consumed its permit.");
            var stale = frame with { Revision = frame.Revision + 1 };
            if (dispatch(stale, value, permission, long.MaxValue) ||
                TrySubmitNextAgent(frame.DecisionId!, value, permission.Id, expected: stale) ||
                dispatch(frame, value, permission, Environment.TickCount64) || pendingInput is not null)
                throw new InvalidOperationException("A superseded plan or expired deadline reached the mailbox.");
            if (!dispatch(frame, value, permission, long.MaxValue) || pendingInput is null)
                throw new InvalidOperationException("Could not queue test intent.");
            Guid intent = pendingInput.NextIntent;
            if (TrySubmitNext(frame.SessionId, frame.RequestId, frame.Revision, value) ||
                TrySubmitNextAgent(frame.DecisionId!, value, permission.Id))
                throw new InvalidOperationException("Mailbox accepted a duplicate contender.");
            Input(value, true); // Native UI is not exempt from the occupied slot.
            if (pendingInput?.NextIntent != intent || revoke(competing) ||
                revoke(permission with { SessionId = Guid.Empty }) || !revoke(permission) || revoke(permission))
                throw new InvalidOperationException("UI replaced the intent or revocation failed.");
            return intent;
        }
    }

    // Test only: supersede the observed revision while the actual queued
    // workbench choice cannot be taken. The owner worker still publishes the
    // authentic refusal; no player choice or game data is fabricated.
    internal Guid AssertNextObservedChoiceStales(Action pressConfirm)
    {
        lock (inputGate)
        {
            if (pendingInput is not null) throw new InvalidOperationException("Observed choice probe requires an empty mailbox.");
            pressConfirm();
            if (pendingInput is not { NextOrigin: "external", NextFrame: { } before } queued)
                throw new InvalidOperationException("The actual workbench confirmation did not queue a choice.");
            NextBridge.StoreLatest(before with { Revision = checked(before.Revision + 1) });
            return queued.NextIntent;
        }
    }

    // Exercise the ACTUAL End()/SignalInputEvent() pair with a controlled worker.
    // This is a lifecycle regression, separate from the real-ERB integration.
    internal static async Task AssertNextStopDoesNotHoldLifecycleGateAsync()
    {
        var probe = new EmueraThread
        {
            running = true,
            inputEvent = new ManualResetEventSlim(false)
        };
        using var release = new ManualResetEventSlim(false);
        probe.thread = new Thread(() =>
        {
            release.Wait();
            probe.SignalInputEvent();
        });
        probe.thread.Start();
        Task stopping = Task.Run(probe.End);
        try
        {
            bool signalled = await Task.Run(() => SpinWait.SpinUntil(() => !probe.running, 3000));
            if (!signalled) throw new TimeoutException("Stop did not signal the worker.");
            release.Set();
            await stopping.WaitAsync(TimeSpan.FromSeconds(5));
            if (probe.IsSessionActive) throw new InvalidOperationException("Worker still owns the session.");
        }
        finally
        {
            release.Set();
            // Observe the original failure; never replace it with a passing retry.
            if (!stopping.IsCompleted)
            {
                try { await stopping.WaitAsync(TimeSpan.FromSeconds(5)); }
                catch { /* Original assertion/exception remains the test result. */ }
            }
            probe.thread?.Join(1000);
            if (probe.thread is null || !probe.thread.IsAlive) probe.inputEvent?.Dispose();
        }
    }
}
