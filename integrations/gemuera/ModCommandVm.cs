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
                var frame = request.Frame;
                var choice = request.Choice;
                if (!ModHost.AtPlayerMenu() || !AgentWaitCurrent(frame) || console is null ||
                    !ReferenceEquals(console, MinorShift.Emuera.GlobalStatic.Console) || !console.NextAccepts(frame.RequestId) ||
                    NativeKojo.ContentEpoch != frame.ContentEpoch || !NativeInputRoles.IsCurrent(frame) ||
                    ModHost.Display(frame)?.Commands.Contains(choice) != true ||
                    choice.Owner == ModMaster.Id && !ModHost.MasterCurrent(frame)) return;

                bool editingTarget = choice.Owner == ModMaster.Id && choice.Id.StartsWith(ModMaster.Affection + ".", StringComparison.Ordinal);
                var target = editingTarget ? AgentTarget(frame) : null;
                if (editingTarget && (target is null || AgentAffection(target) is null)) return;
                void Publish()
                {
                    NextBridge.Publish(console, force: true);
                    if (NextBridge.Latest is not { Ended: false, Error: null } current || current.SessionId != frame.SessionId ||
                        current.RequestId != frame.RequestId || current.LoadEpoch != frame.LoadEpoch ||
                        current.ContentEpoch != frame.ContentEpoch || current.Revision <= frame.Revision ||
                        target != null && (AgentTarget(current) is not { } updated || updated.Index != target.Index ||
                            updated.Number != target.Number || AgentAffection(updated) is null))
                        throw new InvalidOperationException("Invalid mod publication");
                }
                accepted = ModHost.Execute(choice.Owner, choice.Id, () =>
                {
                    if (target != null && NativeRegion.ReadValue("CFLAG", target.Index, 2) is long affection)
                        NativeRegion.PublishAgentAffection(target, affection, Publish);
                    else if (target != null) throw new InvalidOperationException("Missing target");
                    else if (choice is { Owner: ModMagic.Id, Id: "cast.heal" })
                        NativeRegion.PublishModStamina(MinorShift.Emuera.GlobalStatic.VEvaluator.MASTER, Publish);
                    else Publish();
                });
                // A failed publication may have reached the journal. Reproject the rolled-back values.
                if (!accepted && NextBridge.Latest is { } now && now.SessionId == frame.SessionId &&
                    now.LoadEpoch == frame.LoadEpoch && now.RequestId == frame.RequestId && console.NextAccepts(frame.RequestId))
                    NextBridge.Publish(console, force: true);
                if (accepted) ModNativeAdapter.Capture(console);
            }
            catch (Exception) { accepted = false; }
            finally
            {
                nextModRequest = null;
                request.Done.TrySetResult(accepted);
            }
        }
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

namespace EraTW.Next.GEmuera
{
    internal static partial class NativeRegion
    {
        // Like affection, the last printed BASE value can be cached across a forced publication.
        internal static void PublishModStamina(long master, Action publish)
        {
            if (!Vitals.TryGetValue(master, out var fields)) { publish(); return; }
            var field = fields.Single(f => f.Variable == "BASE" && f.Indices.Length == 2 &&
                f.Indices[0] == master && f.Indices[1] == 0);
            Vitals[master] = fields.SetItem(fields.IndexOf(field), Field("BASE", [master, 0], field.Unit, field.Source));
            try { publish(); }
            catch { Vitals[master] = fields; throw; }
        }
    }
}
