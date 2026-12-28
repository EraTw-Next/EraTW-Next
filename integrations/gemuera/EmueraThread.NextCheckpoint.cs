#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using MinorShift.Emuera.GameProc;
using MinorShift.Emuera.GameView;

public partial class EmueraThread
{
    internal sealed record NextTextCheckpoint(NativeVmCheckpoint Vm, EmueraConsole.NextTextScreen Screen);

    private Func<KojoMount>? nextKojoProfile;

    internal void NextBindKojoProfile(Func<KojoMount>? mount)
    {
        lock (lifecycleGate)
        {
            if (thread?.IsAlive == true) throw new InvalidOperationException("Bind Kojo before starting the VM.");
            nextKojoProfile = mount;
        }
    }

    private void NextStartKojo()
    {
        if (nextKojoProfile is not null)
            MinorShift.Emuera.GlobalStatic.Process.NextBindKojo(nextKojoProfile());
    }

    private static bool NextConsumeKojo(PendingInput input) =>
        input.NextFrame is { } frame && MinorShift.Emuera.GlobalStatic.Process is { NextKojo: not null } process &&
        process.NextKojoInput(frame.RequestId, input.Value, input.MouseButton);

    private WaitCheckpointStore? nextCheckpointStore;
    internal bool NextHasCheckpointProfile => nextCheckpointStore is not null;
    private string nextCheckpointContent = "";
    private Guid nextCheckpointBranch;
    private long nextCheckpointOrdinal;
    private long nextObservedWait = -1;
    private (Guid Session, long Load, long Request)? nextRefusedWait;
    internal string? NextCheckpointRefusal { get; private set; }
    internal bool NextInputInFlight { get { lock (inputGate) return pendingInput is not null; } }

    private bool NextCheckCapture(Process process, bool automatic)
    {
        var decision = process.NextCheckpointDecision(pendingInput is not null);
        NextCheckpointRefusal = decision.Allowed ? null : decision.Code;
        if (decision.Allowed) return true;
        if (!automatic) Godot.GD.PushWarning($"{decision.Code}: 请在调用返回并进入稳定等待后重试。");
        else if (NextBridge.Latest is { } frame)
        {
            var key = (frame.SessionId, frame.LoadEpoch, frame.RequestId);
            if (nextRefusedWait != key)
            {
                nextRefusedWait = key;
                Godot.GD.PushWarning($"Automatic checkpoint refused: {decision.Code}");
            }
        }
        return false;
    }

    private bool NextCommitCheckpoint(Process process, EmueraConsole console, NativeFrame frame,
        ulong epoch, Action commit, bool automatic = false)
    {
        lock (inputGate)
        {
            if (!NextBridge.IsOwnerThread || !NextBridge.IsRecording || NextBridge.Latest is not { } live ||
                !ReferenceEquals(live, frame) || live.LoadEpoch != frame.LoadEpoch ||
                frame.ContentEpoch != NativeKojo.ContentEpoch || !NextBridge.Matches(frame.SessionId, frame.RequestId, frame.Revision) ||
                !console.NextAccepts(frame.RequestId) || !process.NextCheckpointDecision(pendingInput is not null).Allowed)
                return false;
            // A manual action can outlive its prompt during serialization or
            // restore preparation. Automatic captures follow their own policy.
            if (!automatic && !NextOwnerWindowOpen(frame, console)) return false;
            if (process.NextKojo is { } owner) return owner.CommitIfCurrent(epoch, commit);
            if (epoch != 0) return false;
            commit();
            return true;
        }
    }
    private long nextCheckpointRequest = -1;
    private CheckpointNode? nextCheckpointNode;
    private const long N01AutomaticIntervalMs = 10 * 60 * 1000;
    private long? nextN01AutomaticAt, nextN01AutomaticDay, nextN01AutomaticLoadEpoch;

    internal DateTime? NextManualTime(int slot, bool previous = false) =>
        nextCheckpointStore?.ManualTime(slot, previous);

    internal CheckpointNode? LastManualNode { get; private set; }

    private sealed record PendingCheckpoint(NativeFrame Frame, int? Slot, bool Load, bool Previous)
    {
        public TaskCompletionSource<bool> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private PendingCheckpoint? nextPendingCheckpoint;

    internal Task<bool> NextRequestCheckpoint(NativeFrame frame, int? slot, bool load, bool previous = false)
    {
        PendingCheckpoint request;
        lock (inputGate)
        {
            if (!running || nextCheckpointStore is null || slot is < 0 || (!load && slot is null) || (previous && (!load || slot is null)) ||
                NextMailboxBusy || !NextWindowOpen(frame) ||
                !_nextAuthority.PlayerMaySubmit(NextBridge.Latest))
                return Task.FromResult(false);
            nextPendingCheckpoint = request = new(frame, slot, load, previous);
        }
        SignalInputEvent();
        return request.Result.Task;
    }

    private void NextServiceCheckpoint(EmueraConsole? console)
    {
        PendingCheckpoint? request;
        lock (inputGate) request = nextPendingCheckpoint;
        if (request is null) return;
        bool success = false;
        try
        {
            var frame = request.Frame;
            lock (inputGate)
                if (!running || !NextWindowOpen(frame) ||
                    !_nextAuthority.PlayerMaySubmit(NextBridge.Latest)) return;
            if (console is null || !console.NextAccepts(frame.RequestId) ||
                MinorShift.Emuera.GlobalStatic.Process is not { } process) return;
            success = request.Load
                ? NextReadTextCheckpoint(process, console, request.Slot, request.Previous)
                : NextSaveManualCheckpoint(process, console, request.Slot!.Value);
        }
        finally { NextFinishCheckpoint(success); }
    }

    private void NextFinishCheckpoint(bool success)
    {
        lock (inputGate)
        {
            nextPendingCheckpoint?.Result.TrySetResult(success);
            nextPendingCheckpoint = null;
        }
    }

    private (string? Project, string Root, string Slots, bool N01)? nextLocalCheckpointProfile;

    internal void NextConfigureFixtureCheckpoints(string project, string root, string slots) =>
        nextLocalCheckpointProfile = (project, root, slots, false);

    internal void NextConfigureContentCheckpoints(string root, string slots) =>
        nextLocalCheckpointProfile = (null, root, slots, false);

    internal void NextConfigureN01Checkpoints(string root, string slots) =>
        nextLocalCheckpointProfile = (null, root, slots, true);

    private string? NextCheckFixtureBeforeStart(bool debug) =>
        !debug && nextLocalCheckpointProfile is { } profile
            ? ReadCheckpointContent(profile.Project, profile.Root, profile.Slots, profile.N01) : null;

    private static string? ReadCheckpointContent(string? project, string root, string slots, bool n01) =>
        n01 ? NativeN01CheckpointIdentity.Read(root, slots) :
        project is null ? NativeContentCheckpointIdentity.Read(root) :
            NativeFixtureCheckpointIdentity.ReadStatic(project, root);

    private void NextCheckFixtureAfterStart(string? before)
    {
        if (nextLocalCheckpointProfile is not { } profile) return;
        nextCheckpointStore = null;
        nextN01AutomaticAt = nextN01AutomaticDay = nextN01AutomaticLoadEpoch = null;
        if (before is null || MinorShift.Emuera.Program.ExeDir is not { } actualRoot ||
            !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile.Root)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(actualRoot)),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            MinorShift.Emuera.GlobalStatic.Process is not { } process ||
            !process.NextUsesEagerCheckpointContent ||
            (profile.N01 && !NativeN01CheckpointIdentity.Loaded()) ||
            ReadCheckpointContent(profile.Project, actualRoot, profile.Slots, profile.N01) != before)
        {
            if (profile.Project is null)
                Godot.GD.PushWarning("H05 unavailable: the selected content is not a stable full-load game root.");
            return;
        }
        nextCheckpointContent = NativeFixtureCheckpointIdentity.Complete(
            profile.N01 ? "n01-mounted-1:" + before : profile.Project is null ? "local-game-1:" + before : before,
            MinorShift.Emuera.Program.CoreProfile.ToString(), MinorShift.Emuera.JSONConfig.Data,
            typeof(EmueraThread).Module.ModuleVersionId,
            typeof(GEmuera.Core.Compatibility.BuiltInDialectCatalog).Module.ModuleVersionId);
        nextCheckpointStore = new WaitCheckpointStore(profile.Project is null
            ? Path.Combine(profile.Slots, nextCheckpointContent) : profile.Slots);
    }

    // The host must supply the verified effective content/format identity and
    // a private profile directory. Until it can, the real loop leaves this off.
    internal void NextBindCheckpointProfile(string folder, string contentIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentIdentity);
        lock (lifecycleGate)
        {
            if (thread?.IsAlive == true) throw new InvalidOperationException("Bind checkpoint storage before starting the VM.");
            nextCheckpointStore = new WaitCheckpointStore(folder);
            nextCheckpointContent = contentIdentity;
        }
    }

    private void NextBeginCheckpointSession()
    {
        nextCheckpointBranch = Guid.NewGuid();
        nextCheckpointOrdinal = 0;
        nextObservedWait = nextCheckpointRequest = -1;
        nextCheckpointNode = null;
    }

    private CheckpointNode? NextNodeFor(long request, NextTextCheckpoint saved)
    {
        if (nextCheckpointRequest == request) return nextCheckpointNode;
        if (saved.Vm.ContinuationKey() is not { } continuation) return null;
        var node = new CheckpointNode(nextCheckpointBranch, ++nextCheckpointOrdinal,
            nextCheckpointContent, continuation);
        nextCheckpointRequest = request;
        return nextCheckpointNode = node;
    }

    private long? NextN01AutomaticDay(Process process, EmueraConsole console, long request)
    {
        if (NextMailboxBusy || NextBridge.Latest is not { } live || live.RequestId != request ||
            !_nextAuthority.PlayerMaySubmit(live)) return null;
        long now = Environment.TickCount64;
        if (nextN01AutomaticLoadEpoch != live.LoadEpoch)
        {
            // A native or H05 load starts a new cadence from the loaded day;
            // it must not immediately replace the previous rolling backup.
            if (nextN01AutomaticLoadEpoch is not null || live.LastLoadedSlot is not null)
            {
                nextN01AutomaticAt = now;
                nextN01AutomaticDay = NativeRegion.ReadValue("DAY", 0) as long?;
            }
            nextN01AutomaticLoadEpoch = live.LoadEpoch;
        }
        if (request == nextObservedWait || !process.NextIsRootTrainMenu ||
            NativeRegion.ReadValue("DAY", 0) is not long day || day < 1) return null;
        if (nextN01AutomaticAt is long last &&
            !(nextN01AutomaticDay is long savedDay && day > savedDay) &&
            now - last < N01AutomaticIntervalMs) return null;
        return console.NextCaptureCheckpointWait(MinorShift._Library.WinmmTimer.TickCount) is
            { IsSystemInput: true, Timelimit: <= 0, Type: InputType.IntValue or InputType.StrValue }
            ? day : null;
    }

    internal bool NextObserveCheckpointWait(EmueraConsole? console)
    {
        if (nextCheckpointStore is not { } store || console is null ||
            !NextBridge.IsRecording || !NextBridge.IsOwnerThread ||
            MinorShift.Emuera.GlobalStatic.Process is not { } process) return false;
        NextTextCheckpoint? saved;
        long? n01Day = null;
        long id;
        ulong epoch;
        NativeFrame frame;
        lock (inputGate)
        {
            id = console.NextIdentity().RequestId;
            if (id < 0 || id == nextObservedWait || NextBridge.Latest is not { } live || live.RequestId != id ||
                !NextCheckCapture(process, automatic: true)) return false;
            frame = live;
            epoch = process.NextKojo?.Epoch ?? 0;
            if (nextLocalCheckpointProfile is { } profile && profile.N01 && process.NextOwnedWait(id) == null &&
                (n01Day = NextN01AutomaticDay(process, console, id)) is null) return false;
            saved = NextCaptureTextCheckpoint(process, console);
            if (saved is null) return false;
        }
        if (NextNodeFor(id, saved) is not { } node) return false;
        try
        {
            bool written = store.SaveAutomatic(node, () => JsonSerializer.SerializeToUtf8Bytes(saved),
                commit => NextCommitCheckpoint(process, console, frame, epoch, commit, automatic: true));
            if (written) nextObservedWait = id;
            if (written && n01Day is long day)
            {
                nextN01AutomaticAt = Environment.TickCount64;
                nextN01AutomaticDay = day;
            }
            return written;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A failed rolling write leaves the preceding checkpoint usable and
            // must not stall play or retry on every timer tick at this same wait.
            nextObservedWait = id;
            Godot.GD.PushWarning("Automatic checkpoint could not be written; previous slot retained.");
            return false;
        }
    }

    internal bool NextSaveManualCheckpoint(Process process, EmueraConsole console, int slot)
    {
        if (slot < 0 || nextCheckpointStore is not { } store || !NextBridge.IsOwnerThread ||
            !NextBridge.IsRecording || NextBridge.Latest is not { } frame) return false;
        lock (inputGate)
            if (!NextCheckCapture(process, automatic: false) || !console.NextAccepts(frame.RequestId)) return false;
        ulong epoch = process.NextKojo?.Epoch ?? 0;
        if (NextCaptureTextCheckpoint(process, console) is not { } saved)
        {
            Godot.GD.PushWarning("H05 capture refused: " + console.NextDescribeCheckpointDisplay());
            return false;
        }
        if (NextNodeFor(console.NextIdentity().RequestId, saved) is not { } node)
        {
            Godot.GD.PushWarning("H05 capture has no resumable native source line.");
            return false;
        }
        try
        {
            if (!store.SaveManual(slot, node, JsonSerializer.SerializeToUtf8Bytes(saved),
                commit => NextCommitCheckpoint(process, console, frame, epoch, commit))) return false;
            LastManualNode = node;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal bool NextReadTextCheckpoint(Process process, EmueraConsole console, int? slot, bool previous = false)
    {
        if (slot is < 0 || nextCheckpointStore is not { } store ||
            !NextBridge.IsRecording || !NextBridge.IsOwnerThread) return false;
        WaitCheckpoint record;
        NextTextCheckpoint? saved;
        try
        {
            if (previous && slot is null) return false;
            record = previous ? store.ReadPreviousManual(slot!.Value, nextCheckpointContent)
                              : store.Read(slot, nextCheckpointContent);
            saved = JsonSerializer.Deserialize<NextTextCheckpoint>(record.Payload);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return false;
        }
        if (saved is not { Vm.Execution.Stack: not null, Screen: not null } || saved.Vm.ContinuationKey() is not { } continuation ||
            continuation != record.Node.Continuation ||
            !NextRestoreTextCheckpoint(process, console, saved, slot)) return false;
        LastManualNode = !previous && slot.HasValue ? record.Node : null;
        nextCheckpointRequest = nextObservedWait;
        nextCheckpointNode = record.Node; // manual copy of the restored node retains its identity
        return true;
    }

    internal NextTextCheckpoint? NextCaptureTextCheckpoint(Process process, EmueraConsole console)
    {
        if (!NextBridge.IsRecording || !NextBridge.IsOwnerThread) return null;
        lock (inputGate)
        {
            var decision = process.NextCheckpointDecision(pendingInput is not null);
            NextCheckpointRefusal = decision.Allowed ? null : decision.Code;
            if (!decision.Allowed) return null;
            if (console.NextCaptureTextScreen() is { } screen && process.NextCaptureVmCheckpoint() is { } vm)
                return new(vm, screen);
            NextCheckpointRefusal = "CHECKPOINT_UNSUPPORTED";
            return null;
        }
    }

    internal bool NextRestoreTextCheckpoint(Process process, EmueraConsole console, NextTextCheckpoint checkpoint, int? slot)
    {
        if (!NextBridge.IsRecording || !NextBridge.IsOwnerThread || NextBridge.Latest is not { } live) return false;
        ulong epoch = process.NextKojo?.Epoch ?? 0;
        lock (inputGate)
            if (!process.NextCheckpointDecision(pendingInput is not null).Allowed) return false;
        using var stagedPackage = checkpoint.Vm.Kojo != null ? process.NextKojo?.StagePackage() : null;
        NativeVmCheckpoint.Prepared? vm;
        Action? screen;
        try
        {
            vm = process.NextPrepareVmCheckpoint(checkpoint.Vm, stagedPackage);
            screen = vm is null ? null : console.NextPrepareTextScreen(checkpoint.Screen);
        }
        catch (InvalidDataException) { return false; }
        catch (PackageException error) { Godot.GD.PushWarning(error.Message); return false; }
        catch (EraTW.Next.KojoCore.CoreException) { return false; }
        if (vm is null || screen is null) return false;
        if (!NextCommitCheckpoint(process, console, live, epoch, () =>
        {
            NextBridge.CheckpointLoaded(slot);
            vm.CommitVm();
            screen();
            console.NextInstallCheckpointWait(vm.Request);
            process.NextRebindKojo(vm.Request.ID);
            NextBeginCheckpointSession();
            nextObservedWait = vm.Request.ID; // restored frame is not new progress
        })) return false;

        // Workbench consumes the journal, not the native display-line list.
        NextBridge.Record("clear");
        NextBridge.Record("background", unchecked((uint)checkpoint.Screen.Background).ToString("X8"));
        foreach (var line in checkpoint.Screen.Display.Lines)
            NextBridge.Record("append", string.Concat(line.Buttons.SelectMany(NativeTextDisplay.NativeText)));
        NextBridge.Publish(console, force: true);
        return true;
    }
}
