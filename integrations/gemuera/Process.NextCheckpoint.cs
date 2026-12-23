#nullable enable
using System;
using System.Linq;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Core = EraTW.Next.KojoCore;
using System.Globalization;
using MinorShift.Emuera.GameData.Function;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.Runtime.Utils.PluginSystem;

namespace MinorShift.Emuera.GameProc;

internal sealed record NativeTrainMenu(int[] Commands, int LastCalled, int LastAdded, int Printed,
    long SystemResult, long DefaultNumber, string DefaultText, bool Flow, bool FlowString, bool CanSkip, bool ForceSkip);

internal sealed record NativeVmCheckpoint(NativeExecutionCheckpoint Execution, NativeBuiltinWorld World,
    NativeTrainMenu? TrainMenu = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    byte[]? ModState = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KojoCheckpoint? Kojo = null)
{
    internal sealed record Prepared(InputRequest Request, Action CommitVm);

    internal string? ContinuationKey() =>
        Kojo is not null ? Kojo.ContinuationKey() :
        Execution.Stack.Line is { } line ? JsonSerializer.Serialize(line) :
        IsRootTrainMenu(Execution) && TrainMenu is not null ? "native-train-menu-v1" : null;

    internal static bool IsRootTrainMenu(NativeExecutionCheckpoint execution) =>
        execution.Stack is { Line: null, SystemState: SystemStateCode.Train_WaitInput,
            Begin: BeginType.NULL, Frames.Length: 0 } &&
        execution.Wait is { IsSystemInput: true, Type: InputType.IntValue or InputType.StrValue };
}

internal sealed partial class Process
{
    // Owner thread only. Other state stores and alternate RNGs are not
    // represented in this checkpoint, so those sessions cannot publish one.
    internal bool NextUsesEagerCheckpointContent =>
        LazyCurrentLazyStatus is LazyStatus.Disabled or LazyStatus.NoLazy;

    private bool NextSupportsCheckpoint() =>
        NextUsesEagerCheckpointContent &&
        state is not null && ReferenceEquals(state, originalState) && !initialiing &&
        vEvaluator is not null && labelDic is not null && !Config.UseNewRandom && !HasSequenceInput &&
        RuntimeDataStore.Maps.Count == 0 && RuntimeDataStore.XmlDocuments.Count == 0 &&
        RuntimeDataStore.DataTables.Count == 0 && RuntimeDataStore.NextDataTableRowId == 1;

    // Read the live root boundary without capturing a screen, stack or world.
    internal bool NextIsRootTrainMenu =>
        NextSupportsCheckpoint() && !isCTrain && comAble is not null &&
        state is { CurrentLine: null, SystemState: SystemStateCode.Train_WaitInput,
            isBegun: false, functionCount: 0, ContextStackCount: 0 };

    internal KojoSession? NextKojo { get; private set; }

    private KojoMount? nextMount;
    private long nextCoreRequest = -1;

    internal void NextBindKojo(KojoMount mount)
    {
        if (!NextBridge.IsOwnerThread || NextKojo is not null) throw new InvalidOperationException("Kojo session owner");
        nextMount = mount;
        NextKojo = new(mount.Session, mount.Program, mount.Routes, mount.Compat, mount.Ports,
            mount.Services, () => console.NextIdentity().RequestId);
        // Cold load attaches the program only. Do not replay the root or draw
        // before the checkpoint supplies its suspended stack and RNG.
        if (mount.Entry is { } entry) NextRunKojo(entry);
    }

    internal Core.Step NextRunKojo(in KojoRoute route)
    {
        var step = NextKojo!.Start(route, out bool service);
        return service ? step : NextDispatchKojo(step);
    }

    private Core.Step NextDispatchKojo(Core.Step step)
    {
        var owner = NextKojo!;
        if (step.State == 3) throw new Core.CoreException(step.Code);
        long before = console.NextIdentity().RequestId;
        nextCoreRequest = -1;
        nextMount!.Publish(step, owner.Waiting);
        if (step.State == 1)
        {
            long id = console.NextIdentity().RequestId;
            if (id < 0 || id == before || !console.NextAccepts(id)) throw new Core.CoreException("CHECKPOINT_NOT_STABLE");
            nextCoreRequest = id;
        }
        return step;
    }

    internal Core.Step NextContinueKojo(Core.NodeRef cursor) => NextDispatchKojo(NextKojo!.Continue(cursor));

    // The old scheduler owns its own request during a public ERB. Never convert
    // such a submission into an answer for the suspended parent.
    internal Core.PendingWait? NextOwnedWait(long request) => request >= 0 && request == nextCoreRequest &&
        NextKojo is { } owner ? owner.OwnedWait : null;

    internal Core.Step NextResumeKojo(long request, in Core.Answer answer)
    {
        if (!NextBridge.IsOwnerThread || request < 0 || request != nextCoreRequest ||
            !console.NextAccepts(request) || NextOwnedWait(request)?.Key != answer.Key)
            return new(3, default, default, default, "INPUT_STALE");
        if (answer.Cause != 2 && NextBridge.Expired(answer.Key))
        {
            NextDispatchKojo(NextKojo!.Resume(new(answer.Key, 0, default, 2)));
            return new(3, default, default, default, "INPUT_STALE");
        }
        var step = NextKojo!.Resume(answer);
        return step.Code == "INPUT_STALE" ? step : NextDispatchKojo(step);
    }

    internal bool NextKojoInput(long request, string text)
    {
        if (NextOwnedWait(request) is not { } wait) return ErbLoader.BinarySelected && state.NextBinaryRoot();
        uint option = 0;
        Core.Value value = default;
        switch (wait.Kind)
        {
            case 2: // Native buttons carry the option identity, not the authored value.
                if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out option) ||
                    option == 0 || !wait.Options.Any(choice => choice.Id == option))
                {
                    option = 0;
                    value = Core.Value.String(text);
                }
                break;
            case 3:
                if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)) return true;
                value = Core.Value.I64(number);
                break;
            case 4: value = Core.Value.String(text); break;
        }
        NextResumeKojo(request, new(wait.Key, option, value, 1));
        return true;
    }

    internal void NextRebindKojo(long request)
    {
        if (NextKojo?.Waiting is not { } wait) return;
        nextCoreRequest = request;
        nextMount!.Rebind(wait);
    }

    internal Core.CaptureDecision NextCheckpointDecision(bool pending) => NextCheckpointDecision(pending, out _);

    private Core.CaptureDecision NextCheckpointDecision(bool pending, out Core.StackState stack)
    {
        var (depth, unknown, dynamic) = state?.NextFrameState() ?? (0u, true, false);
        unknown |= !ReferenceEquals(state, originalState);
        bool core = NextKojo is { Depth: > 0 };
        bool atWait = console.IsWaitingInput;
        // Do not lose a native caller merely because it has no CalledFunction.
        // Only a request installed for this core wait can be a pure core root.
        if (core && atWait && console.NextAccepts(nextCoreRequest) && state?.NextBinaryRoot() == true) depth = 0;
        else if (depth == 0 && (state?.CurrentLine is not null || (atWait &&
            (!core || nextCoreRequest < 0 || !console.NextAccepts(nextCoreRequest))))) depth = 1;
        var decision = WaitCapture.Check(NextKojo, depth, unknown, dynamic, pending, atWait, out stack);
        if (!decision.Allowed) return decision;
        return NextSupportsCheckpoint() ? decision : new(false, "CHECKPOINT_UNSUPPORTED");
    }

    internal NativeVmCheckpoint? NextCaptureVmCheckpoint()
    {
        if (!NextBridge.IsOwnerThread ||
            !NextCheckpointDecision(global::EmueraThread.instance.NextInputInFlight, out var stack).Allowed ||
            NativeExecutionCheckpoint.CaptureAtWait(state, console) is not { } execution)
            return null;
        NativeTrainMenu? menu = null;
        if (NativeVmCheckpoint.IsRootTrainMenu(execution))
        {
            if (isCTrain || comAble is null) return null;
            menu = new(comAble.ToArray(), lastCalledComable, lastAddCom, printComCount, systemResult,
                flowinputDef, flowinputDefString, flowinput, flowinputString, flowinputCanSkip, flowinputForceSkip);
        }
        KojoCheckpoint? kojo = null;
        if (NextKojo is { Depth: > 0 } owner)
        {
            if (!state.NextBinaryRoot() && execution.Stack is not { Frames.Length: 0, Line: null }) return null;
            if (owner.Waiting is not { } wait || NextBridge.CaptureTime(wait.Key) is not { } clock) return null;
            kojo = owner.Capture(stack, NativeRandomCheckpoint.Capture(vEvaluator.Rand).State) with { Clock = clock };
        }
        return new(execution, NativeBuiltinWorld.Capture(vEvaluator.VariableData, vEvaluator.Rand), menu,
            ModHost.CaptureWait(), kojo);
    }

    // The caller must prepare the display, retire the old input mailbox, then
    // commit and install the returned request at the same VM-owner safe point.
    internal NativeVmCheckpoint.Prepared? NextPrepareVmCheckpoint(NativeVmCheckpoint saved, PackageSession? stagedPackage)
    {
        if (!NextSupportsCheckpoint() || !console.IsWaitingInput ||
            saved.Execution.Restore(console, labelDic) is not { } execution) return null;
        var menu = saved.TrainMenu;
        if (NativeVmCheckpoint.IsRootTrainMenu(saved.Execution))
        {
            if (menu is null || isCTrain || comAble is null || menu.Commands.Length != comAble.Length ||
                menu.Commands.Any(command => command < -1 || command >= TrainName.Length)) return null;
        }
        else if (menu is not null) return null;
        var restoreMods = ModHost.PrepareWait(saved.ModState);
        var commands = menu?.Commands.ToArray();
        var world = saved.World.PrepareInto(vEvaluator.VariableData);
        Action? installCore = null;
        if (saved.Kojo is { } kojo)
        {
            bool validRoot = ErbLoader.BinaryFence != null ? execution.State.NextBinaryRoot() :
                saved.Execution.Stack is { Frames.Length: 0, Line: null };
            if (NextKojo is null || !validRoot || kojo.Clock is not { } time ||
                kojo.ContinuationKey() is null || kojo.Core.RandomState.IsDefault ||
                !WaitClock.Valid(time, kojo.Core.Wait, Environment.TickCount64) ||
                saved.Execution.Wait.Timelimit > 0 || saved.Execution.Wait.Type != (kojo.Core.Wait.Kind switch
                {
                    1 => InputType.EnterKey, 2 or 3 => InputType.IntValue, 4 => InputType.StrValue,
                    _ => throw new Core.CoreException("CHECKPOINT_UNKNOWN_FRAME")
                }) ||
                !kojo.Core.RandomState.AsSpan().SequenceEqual(NativeRandomCheckpoint.Capture(world.Random).State)) return null;
            installCore = NextKojo.PrepareRestore(kojo, stagedPackage);
        }
        else if (NextKojo is { Depth: > 0 }) return null;
        return new(execution.Request, () =>
        {
            ModHost.Before(ModPoint.Load, "wait");
            world.Commit();
            if (menu is not null)
            {
                comAble = commands!;
                lastCalledComable = menu.LastCalled;
                lastAddCom = menu.LastAdded;
                printComCount = menu.Printed;
                systemResult = menu.SystemResult;
                flowinputDef = menu.DefaultNumber;
                flowinputDefString = menu.DefaultText;
                flowinput = menu.Flow;
                flowinputString = menu.FlowString;
                flowinputCanSkip = menu.CanSkip;
                flowinputForceSkip = menu.ForceSkip;
            }
            vEvaluator.NextInstallCheckpointRandom(world.Random);
            state = originalState = execution.State;
            if (exm is not null) PluginManager.GetInstance().SetParent(this, state, exm);
            restoreMods();
            installCore?.Invoke();
            if (saved.Kojo?.Clock is { } time) NextBridge.RestoreTime(time);
        });
    }
}
