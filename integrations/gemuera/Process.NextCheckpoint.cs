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

    private InstructionLine? nextSceneLine;
    private PackageKey nextSceneRoute;

    internal bool NextSystemRoot(KojoSession session, ISystemGate gate, PackageKey root) =>
        ErbLoader.BinarySelected && NextBridge.IsOwnerThread && ReferenceEquals(this, GlobalStatic.Process) &&
        ReferenceEquals(state, originalState) && ReferenceEquals(NextKojo, session) && !HasSequenceInput &&
        nextTitleLoad == null && nextMount?.Routes is { Package: { } package } routes && ReferenceEquals(routes.Gate, gate) &&
        (nextSceneLine is { } line ? root == nextSceneRoute && state.NextSceneRoot(line) && !state.isBegun &&
            package.RouteIdentity(root).EventKey == line.ParentLabelLine.LabelName : root == package.Title && state.NextBinaryRoot());

    internal bool NextDispatchAllowed => systemSave == null;
    internal bool NextCharacterRoot() => nextSceneLine != null && systemSave == null;
    private long nextMobChoice = -1;
    internal bool NextMobRoot() => ErbLoader.BinarySelected && NextBridge.IsOwnerThread &&
        ReferenceEquals(this, GlobalStatic.Process) && ReferenceEquals(state, originalState) &&
        !HasSequenceInput && nextTitleLoad == null && systemSave == null && !state.isBegun &&
        state.SystemState == SystemStateCode.Train_CallComXX && vEvaluator.SELECTCOM == 444 &&
        nextSceneLine is { ParentLabelLine.LabelName: "COM444" } line && state.NextSceneRoot(line);

    private bool NextLoadRoot() => nextTitleLoad == null && (NextShopRoot() ||
        nextSceneLine == null && ErbLoader.BinarySelected && NextBridge.IsOwnerThread &&
        ReferenceEquals(this, GlobalStatic.Process) && ReferenceEquals(state, originalState) &&
        !HasSequenceInput && !state.isBegun && state.NextBinaryRoot());


    internal void NextEnterScene(ProcessState caller, InstructionLine line, KojoRoute route)
    {
        if (!NextBridge.IsOwnerThread || !ReferenceEquals(caller, originalState) || !ReferenceEquals(state, caller) ||
            nextSceneLine != null || NextKojo is not { Depth: 0 } || !caller.NextSceneRoot(line))
            throw new Core.CoreException("CAPABILITY_DENIED");
        nextSceneRoute = RouteDispatch.Key(route);
        nextSceneLine = line;
        // shopWaitInput delivers systemResult before the first USERSHOP node.
        systemSave = NextShopRoot() && systemResult is 200 or 300 && vEvaluator.RESULT == systemResult
            ? new(systemResult == 200) : null;
        NextRunKojo(route);
    }

    private void NextReturnScene(long result)
    {
        nextSceneLine = null;
        NextEndSystemSave();
        bool begin = state.isBegun;
        state.Return(result);
        if (begin) console.ResetStyle();
        if (!console.IsRunning)
        {
            // Resumed from the mailbox, not from inside E's runScriptProc.
            // Resume E without submitting the last answer a second time.
            console.NextInstallCheckpointWait(new InputRequest { InputType = InputType.EnterKey });
            console.PressEnterKey(false, "", false);
        }
    }

    private Core.Step NextDispatchKojo(Core.Step step)
    {
        try { return NextPublishKojo(NextKojo!.ToBoundary(step, static () => NextBridge.Stopping)); }
        catch
        {
            nextCoreRequest = -1;
            nextMobChoice = -1;
            if (NextKojo?.Waiting?.WaitId is RestoreSite.CharacterWait or RestoreSite.MobWait)
                nextMount?.Routes.Gate?.Boundary(3);
            NextEndSystemSave();
            throw;
        }
    }

    private Core.Step NextPublishKojo(Core.Step step)
    {
        var owner = NextKojo!;
        if (step.State == 3) throw new Core.CoreException(step.Code);
        long before = console.NextIdentity().RequestId;
        nextCoreRequest = -1;
        // Only the original post-save notice can suspend a pending mark.
        if (step.State == 1 && systemSave is { Writer: not null } pending &&
            (pending.Marked || !NextShopRoot() || !owner.AtSystemWait ||
             owner.Waiting is not { Kind: 1, Timing: 0, NoFocus: false, Options.IsEmpty: true } notice ||
             notice.WaitId is PhaseSite.Wait or PhaseSite.SnapshotWait or TitleLoadSite.Wait or TitleLoadSite.ManageWait or
                 RestoreSite.CharacterWait or RestoreSite.MobWait or RestoreSite.LiveWait))
            throw new Core.CoreException("CAPABILITY_DENIED");
        if (step.State == 1 && owner.Waiting is { WaitId: PhaseSite.SnapshotWait } snapshot)
        {
            if (!NextMobRoot() || nextMobChoice != 1 || vEvaluator.RESULT != 1)
                throw new Core.CoreException("CAPABILITY_DENIED");
            nextMobChoice = -1;
            owner.SnapshotMob();
            return NextDispatchKojo(owner.Resume(new(snapshot.Key, 0, default, 1)));
        }
        if (step.State == 1 && owner.Waiting?.WaitId is RestoreSite.CharacterWait or RestoreSite.MobWait)
        {
            if (!NextMobRoot() || nextMobChoice != 2) throw new Core.CoreException("CAPABILITY_DENIED");
            nextMobChoice = -1;
            return NextDispatchKojo(owner.RestoreAtWait());
        }
        if (systemSave is { Loading: true, Confirmed: true } &&
            (step.State != 1 || owner.Waiting?.WaitId != RestoreSite.LiveWait))
            throw new Core.CoreException("CAPABILITY_DENIED");
        if (step.State == 1 && owner.Waiting?.WaitId == RestoreSite.LiveWait)
        {
            if (systemSave is not { Writing: false, Loading: true, Confirmed: true, State: Sub.EraDataState.OK,
                    Checking: false, Confirmation: null, Writer: null, Slot: >= 0 and <= 1000 } load ||
                !OnSavePage(load.Page, load.Slot) || !NextLoadRoot() || vEvaluator.RESULT != 0)
                throw new Core.CoreException("CAPABILITY_DENIED");
            return NextTransferLoad(owner, load.Slot, load.Note);
        }
        if (step.State == 1 && owner.Waiting?.WaitId == PhaseSite.Wait)
        {
            if (!ErbLoader.BinarySelected || !ReferenceEquals(state, originalState) || nextTitleLoad != null ||
                state.isBegun || !NextBridge.IsOwnerThread)
                throw new Core.CoreException("CAPABILITY_DENIED");
            // Only E's live command frame may abandon the old activation chain.
            if (nextSceneLine is { } command && state.NextSceneRoot(command) &&
                (state.SystemState == SystemStateCode.Train_CallComXX &&
                    (command.ParentLabelLine.LabelName, vEvaluator.SELECTCOM) is ("COM403", 403) or ("COM402", 402) or ("COM490", 490) ||
                 state.SystemState == SystemStateCode.Train_CallEventComEnd &&
                    command.ParentLabelLine.LabelName is "USERCOM" or "EVENTCOMEND"))
            {
                if (!ReferenceEquals(this, GlobalStatic.Process) || HasSequenceInput ||
                    labelDic.GetEventLabels("EVENTEND")?.Any(group => group.Count != 0) != true)
                    throw new Core.CoreException("PACK_ROUTE");
                var end = owner.RunNativeSite(owner.AfterTrainCall());
                if (end.State != 2 || owner.Depth != 0 || owner.Waiting != null)
                    throw new Core.CoreException("CAPABILITY_DENIED");
                state.SetBegin("AFTERTRAIN", false);
                NextReturnScene(0);
                return end;
            }
            // Select by the current E frame, not by the requested phase or by RESULT.
            var (wire, phase) = nextSceneLine switch
            {
                null when state.NextBinaryRoot() => (PhaseSite.First, "FIRST"),
                { ParentLabelLine.LabelName: "EVENTFIRST" } first when state.NextSceneRoot(first) &&
                    state.SystemState == SystemStateCode.Normal => (PhaseSite.Shop, "SHOP"),
                { ParentLabelLine.LabelName: "USERSHOP" } shop when state.NextSceneRoot(shop) &&
                    state.SystemState == SystemStateCode.Shop_CallEventBuy => (PhaseSite.Train, "TRAIN"),
                _ => throw new Core.CoreException("CAPABILITY_DENIED")
            };
            bool callable = phase switch
            {
                "FIRST" => labelDic.GetEventLabels("EVENTFIRST")?.Any(group => group.Count != 0) == true,
                "SHOP" => labelDic.GetNonEventLabel("SHOW_SHOP") != null && labelDic.GetNonEventLabel("USERSHOP") != null,
                "TRAIN" => labelDic.GetNonEventLabel("SHOW_STATUS") != null && labelDic.GetNonEventLabel("SHOW_USERCOM") != null &&
                    labelDic.GetNonEventLabel("USERCOM") != null && labelDic.GetNonEventLabel("SOURCE_CHECK") != null,
                _ => false
            };
            if (!callable) throw new Core.CoreException("PACK_ROUTE");
            if (wire == PhaseSite.First && (!NextLoadRoot() || !owner.AtSystemWait ||
                systemSave is not { NewGame: true, Confirmed: true, Checking: false, Confirmation: null } ||
                vEvaluator.RESULT != 0 || vEvaluator.ExistCsv(0, false) != 1))
                throw new Core.CoreException("CAPABILITY_DENIED");
            var transfer = owner.RunNativeSite(owner.PhaseCall(wire));
            if (transfer.State != 2 || owner.Depth != 0 || owner.Waiting != null)
                throw new Core.CoreException("CAPABILITY_DENIED");
            if (wire == PhaseSite.First)
            {
                // Retire the verified title activation before touching E's
                // world. RESETDATA preserves GLOBAL and also resets the style.
                NextEndSystemSave();
                vEvaluator.ResetData();
                console.ResetStyle();
                if (Config.CompatiSPChara) vEvaluator.AddCharacter_UseSp(0, false);
                else vEvaluator.AddCharacter(0);
            }
            state.SetBegin(phase, true);
            NextReturnScene(0);
            return transfer;
        }
        if (step.State == 2 && nextSceneLine is { } scene)
        {
            if (!state.NextSceneRoot(scene) || step.Result.Kind > 1) throw new Core.CoreException("CAPABILITY_DENIED");
            if (step.Result.Kind == 1) vEvaluator.RESULT = step.Result.Scalar;
            NextReturnScene(step.Result.Scalar);
            return step;
        }
        if (step.State == 1 && owner.Waiting?.WaitId == TitleLoadSite.ManageWait)
        {
            if (!NextShopRoot() || vEvaluator.RESULT is not (200 or 300) || nextTitleLoad != null)
                throw new Core.CoreException("CAPABILITY_DENIED");
            var service = owner.RunNativeSite(owner.PhaseCall(vEvaluator.RESULT == 200 ? TitleLoadSite.Save : TitleLoadSite.Manage));
            if (service.State != 1 || owner.NativeWaitRequestId is not long id || !console.NextAccepts(id))
                throw new Core.CoreException("CHECKPOINT_NOT_STABLE");
            return service;
        }
        if (step.State == 1 && owner.AtTitleCall)
        {
            if (!nextTitleSelected || !state.NextBinaryRoot() || !ReferenceEquals(state, originalState))
                throw new Core.CoreException("CAPABILITY_DENIED");
            // Never publish the rendezvous as a player-answerable core wait.
            var service = owner.RunNativeSite(TitleLoadSite.Pin);
            if (service.State != 1 || owner.NativeWaitRequestId is not long request || !console.NextAccepts(request))
                throw new Core.CoreException("CHECKPOINT_NOT_STABLE");
            return service;
        }
        if (step.State == 1 && systemSave is { Checking: true } save)
        {
            if (!NextConfirmationRoot(save, owner) ||
                !owner.AtSystemWait || owner.Waiting is not { Kind: 3, Timing: 0, NoFocus: false,
                    DefaultValue.Kind: 0, Prompt.IsEmpty: true, Options.IsEmpty: true } confirm)
                throw new Core.CoreException("CAPABILITY_DENIED");
            save.Checking = false;
            save.Confirmation = confirm.Key;
            // SYSTEM_TITLE prints its own question and both ASK_YN buttons.
            if (!save.NewGame)
                console.PrintSingleLine(save.Writing ? $"确认写入存档 {save.Slot}？[0] 是  [1] 否" :
                    $"确认读取存档 {save.Slot}？[0] 是  [1] 否");
        }
        if (step.State == 1 && owner.AtButtonInput && owner.Waiting is { } button)
        {
            // E SP_INPUT(IntButton) evaluates only the default, finishes the
            // current line, and never asks for input if there are no buttons.
            if (!console.EmptyLine) console.NewLine();
            console.RefreshStrings(true);
            if (!console.HasCurrentGenerationButton(true))
                return NextDispatchKojo(owner.Resume(new(button.Key, 0, button.DefaultValue, 1)));
            console.NextInstallCheckpointWait(new InputRequest { InputType = InputType.IntButton,
                HasDefValue = true, DefIntValue = button.DefaultValue.Scalar });
        }
        else nextMount!.Publish(step, owner.Waiting);
        if (step.State == 1)
        {
            long id = console.NextIdentity().RequestId;
            if (id < 0 || id == before || !console.NextAccepts(id)) throw new Core.CoreException("CHECKPOINT_NOT_STABLE");
            nextCoreRequest = id;
        }
        return step;
    }

    // The old scheduler owns its own request during a public ERB. Never convert
    // such a submission into an answer for the suspended parent.
    internal Core.PendingWait? NextOwnedWait(long request) => request >= 0 && request == nextCoreRequest &&
        NextKojo is { } owner ? owner.OwnedWait : null;

    internal Core.Step NextResumeKojo(long request, in Core.Answer answer)
    {
        if (!NextBridge.IsOwnerThread || request < 0 || request != nextCoreRequest ||
            !console.NextAccepts(request) || NextOwnedWait(request) is not { } wait || wait.Key != answer.Key ||
            wait.ExpiryOnly && answer.Cause != 2)
            return new(3, default, default, default, "INPUT_STALE");
        if (NextKojo!.AtButtonInput && (answer.Cause != 1 || answer.Value.Kind != 1 ||
            !console.NextButtonAccepts(request, answer.Value.Scalar)))
            return new(3, default, default, default, "INPUT_STALE");
        if (answer.Cause != 1) NextEndSystemSave();
        if (answer.Cause != 2 && NextBridge.Expired(answer.Key))
        {
            nextTitleSelected = false;
            NextEndSystemSave();
            NextDispatchKojo(NextKojo!.Resume(new(answer.Key, 0, default, 2)));
            return new(3, default, default, default, "INPUT_STALE");
        }
        var step = NextKojo!.Resume(answer);
        return step.Code == "INPUT_STALE" ? step : NextDispatchKojo(step);
    }

    // Only the VM mailbox can arm this transition. A core RESULT assignment,
    // dispatch service, timeout or direct route entry cannot impersonate input.
    private bool nextTitleSelected;
    private TitleLoad? nextTitleLoad;
    private bool NextShopRoot() => ErbLoader.BinarySelected && NextBridge.IsOwnerThread &&
        ReferenceEquals(this, GlobalStatic.Process) && ReferenceEquals(state, originalState) && !HasSequenceInput &&
        !state.isBegun && state.SystemState == SystemStateCode.Shop_CallEventBuy &&
        nextSceneLine is { ParentLabelLine.LabelName: "USERSHOP" } line && state.NextSceneRoot(line);

    // A script-driven save never borrows the native menu's lease. Arm the
    // page only from a mailbox selection, not from RESULT or an Effect argument.
    private sealed class SystemSave(bool writing)
    {
        internal readonly bool Writing = writing;
        internal bool Fresh = true;
        internal int Page = 1, Slot = -1;
        internal bool Checking, Confirmed, Marked, Loading, NewGame;
        internal Core.WaitKey? Confirmation;
        internal Sub.EraDataState State;
        internal string? Note;
        internal object? Writer;
        internal long PreviousMark;
    }
    private SystemSave? systemSave;
    private bool NextConfirmationRoot(SystemSave save, KojoSession owner) =>
        save.Writing ? NextShopRoot() : NextLoadRoot() && (save.NewGame
            ? nextSceneLine == null && owner.AtSaveConfirmation(2)
            : save.Loading && owner.AtSaveConfirmation(4));

    internal void NextEndSystemSave(bool completed = false)
    {
        var save = systemSave;
        systemSave = null;
        if (save?.Writer == null) return;
        if (save.Marked) ErbLoader.NextSaveMark(save.Slot).SetValue(save.PreviousMark, [save.Slot]);
        if (completed) throw new Core.CoreException("HOST_FAULT");
    }

    private void NextSaveInput(Core.PendingWait wait, Core.Value value, int mouseButton)
    {
        if (NextKojo?.AtSystemWait != true || mouseButton == 2 || !console.NextAccepts(nextCoreRequest))
        {
            NextEndSystemSave();
            return;
        }
        if (systemSave is { Writer: not null, Marked: false } && wait is { Kind: 1, Timing: 0 }) return;
        if (systemSave?.Writer != null) throw new Core.CoreException("CAPABILITY_DENIED");
        if (value.Kind != 1 || wait.Kind != 3 || wait.Timing != 0 && !NextKojo.AtTitleMenu)
        {
            systemSave = null;
            return;
        }
        long choice = value.Scalar;
        if (systemSave == null)
        {
            if (choice == 0 && NextKojo.AtTitleMenu && NextLoadRoot()) systemSave = new(false) { NewGame = true, Slot = 0 };
            if (choice == 1 && NextKojo.AtTitleInput && NextLoadRoot()) systemSave = new(false) { Loading = true };
            return;
        }
        var save = systemSave;
        save.Fresh = false;
        if (save.Confirmation is { } key)
        {
            save.Confirmation = null;
            if (key != wait.Key || !NextConfirmationRoot(save, NextKojo))
                throw new Core.CoreException("CAPABILITY_DENIED");
            if (choice is not (0 or 1)) { save.Checking = true; return; }
            save.Confirmed = choice == 0;
            if (!save.Confirmed && save.NewGame) { NextEndSystemSave(); return; }
            if (!save.Confirmed) save.Slot = -1;
            return;
        }
        if (!save.Writing && (!NextKojo.AtSlotChoice || !NextLoadRoot()))
        {
            NextEndSystemSave();
            return;
        }
        if (!save.Writing && NextShopRoot() && choice is >= 1001 and <= 1004)
        {
            save.Loading = choice == 1002;
            save.Slot = -1;
            return;
        }
        if (choice == 10000 || save.Confirmed || wait.DefaultValue is not { Kind: 1, Scalar: 999999 })
        {
            NextEndSystemSave();
            return;
        }
        save.Page = NextSavePage(save.Page, choice);
        save.Slot = choice is >= 0 and <= 1000 && OnSavePage(save.Page, (int)choice) ? (int)choice : -1;
    }

    private static bool OnSavePage(int page, int slot) => slot == 1000 || slot >= (page - 1) * 40 && slot < page * 40;
    private static int NextSavePage(int page, long choice) => choice switch
    {
        9994 => 1, 9995 => Math.Max(1, page - 10), 9996 => Math.Max(1, page - 1),
        9997 => Math.Min(25, page + 1), 9998 => Math.Min(25, page + 10), 9999 => 25, _ => page
    };

    internal Core.Value NextSystemSave(string name, object activation, Core.DataRef source, ReadOnlySpan<Core.Value> args)
    {
        if (systemSave is not { } save || !(NextShopRoot() || !save.Writing && state.NextBinaryRoot()))
            throw new Core.CoreException("CAPABILITY_DENIED");
        save.Fresh = false;
        long index = args.IsEmpty ? save.Slot : args[0].Scalar;
        if (save.NewGame)
        {
            if (name != "system.check-save" || args is not [{ Kind: 1 }] || !NextLoadRoot() || nextSceneLine != null ||
                NextKojo?.Depth != 1 || save.Checking || save.Confirmed || save.Confirmation != null)
                throw new Core.CoreException("CAPABILITY_DENIED");
            int next = TitleStartSite.NextSlot(save.Slot, index, nextMount!.Routes.Package!.ExecutedSource(source));
            save.Checking = NextCheckData(save.Slot, true) == Sub.EraDataState.OK;
            if (!save.Checking)
            {
                save.Slot = next;
                save.Confirmed = next == -1;
            }
            return default;
        }
        if (index is < 0 or > 1000 || !OnSavePage(save.Page, (int)index)) throw new Core.CoreException("CAPABILITY_DENIED");
        int slot = (int)index;
        if (name == "system.chkdata" && save.Writer == null && !save.Checking && !save.Confirmed && save.Confirmation == null)
            return Core.Value.I64((long)NextCheckData(slot, false));
        if (slot != save.Slot) throw new Core.CoreException("CAPABILITY_DENIED");
        if (name == "system.check-save" && save.Writer == null && !save.Checking && !save.Confirmed && save.Confirmation == null)
        {
            if (save.Loading && (!NextLoadRoot() || NextKojo?.Depth != 3 ||
                nextMount?.Routes.Package?.ExecutedSource(source) is not
                    (RestoreSite.SavePath, RestoreSite.SaveHash, 270, 270, 1, 8520, 8546)))
                throw new Core.CoreException("CAPABILITY_DENIED");
            save.State = NextCheckData(slot, true);
            save.Note = vEvaluator.RESULTS;
            save.Checking = save.Writing ? save.State is Sub.EraDataState.OK or Sub.EraDataState.FILENOTFOUND
                                         : save.Loading && save.State == Sub.EraDataState.OK;
            return default;
        }
        if (!save.Writing || !NextShopRoot()) throw new Core.CoreException("CAPABILITY_DENIED");
        if (name == "system.save-live" && save.Confirmed && save.Writer == null && args[1].Text is { } note)
        {
            save.Confirmed = false;
            if (note.Length == 0 || note.Contains('\r') || note.Contains('\n')) throw new Core.CoreException("CAPABILITY_DENIED");
            bool mark = !note.Contains("⭐即时存档⭐", StringComparison.Ordinal);
            if (mark)
            {
                if (nextMount?.Routes.Package is not { } mounted ||
                    !mounted.Grants.Any(b => mounted.Name(b) == "system.save-mark") ||
                    !mounted.Grants.Any(b => mounted.Name(b) == "system.save-global"))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                _ = ErbLoader.NextSaveMark(slot);
            }
            var before = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
            if (before.State != save.State || before.State == Sub.EraDataState.OK && before.DataMes != save.Note ||
                !NextWriteSlot(slot, note)) throw new Core.CoreException("HOST_FAULT");
            var after = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
            if (!NextShopRoot() || after.State != Sub.EraDataState.OK || after.DataMes != note)
                throw new Core.CoreException("HOST_FAULT");
            if (mark) { save.Writer = activation; save.Note = note; }
            else save.Slot = -1;
            return default;
        }
        if (!ReferenceEquals(activation, save.Writer)) throw new Core.CoreException("CAPABILITY_DENIED");
        if (name == "system.save-mark" && !save.Marked && args[1].Scalar == 1)
        {
            var saved = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
            if (saved.State != Sub.EraDataState.OK || saved.DataMes != save.Note) throw new Core.CoreException("HOST_FAULT");
            var mark = ErbLoader.NextSaveMark(slot);
            save.PreviousMark = mark.GetIntValue(GlobalStatic.EMediator, [slot]);
            mark.SetValue(1L, [slot]);
            save.Marked = true;
        }
        else if (name == "system.save-global" && save.Marked)
        {
            if (!vEvaluator.SaveGlobal()) throw new Core.CoreException("HOST_FAULT");
            save.Writer = null;
            save.Marked = false;
            save.Slot = -1;
        }
        else throw new Core.CoreException("CAPABILITY_DENIED");
        return default;
    }

    private bool NextWriteSlot(int slot, string note)
    {
        try { return vEvaluator.SaveTo(slot, note); }
        finally { InvalidateSaveSlotHeaderCache(slot); }
    }

    private void NextPersistMenuMark(int slot, VariableToken mark, long value)
    {
        long previous = mark.GetIntValue(GlobalStatic.EMediator, [slot]);
        mark.SetValue(value, [slot]);
        try
        {
            if (!vEvaluator.SaveGlobal()) throw new Core.CoreException("HOST_FAULT");
        }
        catch
        {
            mark.SetValue(previous, [slot]);
            throw;
        }
    }

    private sealed class TitleLoad(long baseline, long redraw, LegacySite site)
    {
        internal readonly long Baseline = baseline, Redraw = redraw;
        internal readonly LegacySite Site = site;
        internal bool Management => Site.Route.EventKey is TitleLoadSite.Manage or TitleLoadSite.Save;
        // Explicit save and neutral management have distinct CALL pins.
        internal int Mode = site.Route.EventKey switch { TitleLoadSite.Save => 1001, TitleLoadSite.Manage => 0, _ => 1002 };
        internal bool Saving => Site.Route.EventKey == TitleLoadSite.Save && Mode == 1001;
        internal Sub.EraDataState CheckedState;
        internal string? CheckedNote;
        internal bool DeleteMode => Management && Mode == 1003;
        internal bool OnPage(int slot) => OnSavePage(Page, slot);
        internal int? FirstYes;
        internal int Page = 1;
        internal int? Confirm;
        internal bool Notice;
    }

    internal void NextBeginTitleLoad(CompatDispatch.Permit permit, LegacyValue payload)
    {
        bool save = permit.Site.Route.EventKey == TitleLoadSite.Save;
        bool shop = save || permit.Site.Route.EventKey == TitleLoadSite.Manage;
        if (!NextBridge.IsOwnerThread || !ReferenceEquals(this, GlobalStatic.Process) || nextTitleLoad != null ||
            permit.Operation != 16 || payload.Tag != 0 || !ReferenceEquals(state, originalState) || HasSequenceInput ||
            (shop ? !NextShopRoot() || systemSave is not { Fresh: true } selection || selection.Writing != save ||
                    vEvaluator.RESULT != (save ? 200 : 300) || NextKojo?.AtManagement(permit.Site, true) != true
                  : !nextTitleSelected || NextKojo is not { InTitleService: true } ||
                    permit.Site != TitleLoadSite.Pin || !state.NextBinaryRoot()))
            throw new Core.CoreException("CAPABILITY_DENIED");
        nextTitleSelected = false;
        var menu = new TitleLoad(console.LineCount, console.Redraw == GameView.ConsoleRedraw.None ? 0 : 1, permit.Site);
        NextEndSystemSave(completed: true);
        nextTitleLoad = menu;
        try
        {
            console.SetRedraw(0);
            NextTitlePage(menu);
        }
        catch
        {
            nextTitleLoad = null;
            console.SetRedraw(menu.Redraw);
            throw;
        }
    }

    private bool NextSaveOwner(TitleLoad menu) => ReferenceEquals(menu, nextTitleLoad) &&
        ReferenceEquals(this, GlobalStatic.Process) && ReferenceEquals(state, originalState) && !HasSequenceInput &&
        (menu.Management ? NextShopRoot() && NextKojo?.AtManagement(menu.Site, true) == true
                         : state.NextBinaryRoot() && NextKojo is { InTitleService: true });

    // CHKDATA as expression updates RESULTS only; the instruction form
    // additionally assigns the returned state to RESULT (Creator.Method.cs).
    private Sub.EraDataState NextTitleCheck(int slot, bool instruction)
    {
        if (!NextBridge.IsOwnerThread || nextTitleLoad is not { } menu || !NextSaveOwner(menu) || !menu.OnPage(slot) ||
            slot is < 0 or > 1000 || instruction && !menu.Saving && menu.Mode is not (1002 or 1003))
            throw new Core.CoreException("CAPABILITY_DENIED");
        // Both original callers clear RESULT and RESULTS before invoking E. CHKDATA
        // itself sets RESULTS, and only the statement stores its return in RESULT.
        vEvaluator.RESULT_ARRAY.Clear();
        vEvaluator.RESULTS = "";
        return NextCheckData(slot, instruction);
    }

    private Sub.EraDataState NextCheckData(int slot, bool instruction)
    {
        if (!FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue("CHKDATA", out var check))
            throw new Core.CoreException("CAPABILITY_DENIED");
        long status = check.GetIntValue(GlobalStatic.EMediator, [new GameData.Expression.SingleTerm(slot)]);
        if (instruction) vEvaluator.RESULT = status;
        return (Sub.EraDataState)status;
    }

    private void NextTitleRequest(InputType type, bool withDefault = false)
    {
        console.PrintFlush(false);
        var input = new InputRequest { InputType = type, HasDefValue = withDefault,
            EnablePointerInputMetadata = withDefault, DefIntValue = withDefault ? 999999 : 0 };
        console.NextInstallCheckpointWait(input);
        if (!console.NextAccepts(input.ID)) throw new Core.CoreException("CHECKPOINT_NOT_STABLE");
    }

    private void NextTitleClear(TitleLoad menu)
    {
        long lines = console.LineCount - menu.Baseline;
        if (lines > 0) console.deleteLine(checked((int)lines));
    }

    private void NextTitlePage(TitleLoad menu)
    {
        NextTitleClear(menu);
        menu.Confirm = null;
        menu.Notice = false;
        menu.FirstYes = null;
        if (menu.Saving) console.PrintSingleLine($"请选择要※保存※的存档位置 - 第{menu.Page}/25页");
        else if (menu.Management)
        {
            console.PrintSingleLine($"存档管理 - 第{menu.Page}/25页");
            console.PrintButton(menu.Mode == 1002 ? "[读取模式] " : "[切换到读取模式] ", 1002L);
            console.PrintButton(menu.DeleteMode ? "[删除模式]" : "[切换到删除模式]", 1003L);
            console.NewLine();
        }
        else console.PrintSingleLine($"请选择要※读取※的存档位置 - 第{menu.Page}/25页");
        void Row(int slot)
        {
            var status = NextTitleCheck(slot, false);
            string flag = status switch { Sub.EraDataState.OK => "", Sub.EraDataState.FILENOTFOUND => "空位 ", _ => "不可读取 " };
            // Save descriptions are display text, never HTML or button values.
            string mark = ErbLoader.NextSaveMark(slot).GetIntValue(GlobalStatic.EMediator, [slot]) == 1 ? "[NEW!] " : "";
            console.PrintButton($"{mark}[{slot,4}] - {flag}{vEvaluator.RESULTS}", (long)slot);
            console.NewLine();
        }
        for (int slot = (menu.Page - 1) * 40; slot < menu.Page * 40; ++slot) Row(slot);
        Row(1000);
        if (menu.Page > 1) console.PrintButton("[首页] ", 9994L);
        if (menu.Page > 10) console.PrintButton("[上十页] ", 9995L);
        if (menu.Page > 1) console.PrintButton("[上一页] ", 9996L);
        if (menu.Page < 25) console.PrintButton("[下一页] ", 9997L);
        if (menu.Page <= 15) console.PrintButton("[下十页] ", 9998L);
        if (menu.Page < 25) console.PrintButton("[末页] ", 9999L);
        console.PrintButton("[退出]", 10000L);
        console.NewLine();
        NextTitleRequest(InputType.IntValue, true);
    }

    // Only the actual yes branch can arm a load. The D1 endpoint has no
    // operand; it must consume this receipt synchronously on its owning VM.
    private sealed record LoadReceipt(KojoSession Owner, Core.WaitKey Key, int Slot, string? Note,
        TitleLoad? Menu, long? Request);
    private LoadReceipt? pendingLoad;

    private Core.Step NextTransferLoad(KojoSession owner, int slot, string? note, TitleLoad? menu = null, long? request = null)
    {
        if (pendingLoad != null || owner.Waiting is not { } wait || !NextBridge.IsOwnerThread)
            throw new Core.CoreException("CAPABILITY_DENIED");
        pendingLoad = new(owner, wait.Key, slot, note, menu, request);
        Core.Step terminal;
        try
        {
            terminal = owner.RestoreAtWait();
            if (pendingLoad != null || terminal.State != 2 || owner.Depth != 0)
                throw new Core.CoreException("CAPABILITY_DENIED");
        }
        finally
        {
            pendingLoad = null;
            if (menu != null && request is long id)
            {
                // Failed admission must not leave a reusable yes or a leased request.
                menu.Confirm = null;
                nextTitleLoad = null;
                if (owner.NativeWaitRequestId == id) owner.FinishNativeWait(id);
                console.SetRedraw(menu.Redraw);
            }
        }
        NextLoadWorld(owner, slot);
        return terminal;
    }

    internal void NextConsumeLoad(KojoSession owner)
    {
        if (pendingLoad is not { } receipt || !ReferenceEquals(owner, receipt.Owner) ||
            !ReferenceEquals(NextKojo, owner) || owner.Waiting?.Key != receipt.Key ||
            owner.NativeWaitRequestId != receipt.Request || !NextBridge.IsOwnerThread || vEvaluator.RESULT != 0)
            throw new Core.CoreException("CAPABILITY_DENIED");
        pendingLoad = null;
        if (receipt.Menu is { } menu)
        {
            if (receipt.Request is not long request || !console.NextAccepts(request) || !NextSaveOwner(menu) ||
                menu.Mode != 1002 || menu.Notice || menu.FirstYes != null || menu.Confirm != receipt.Slot ||
                !menu.OnPage(receipt.Slot) || menu.CheckedState != Sub.EraDataState.OK || menu.CheckedNote != receipt.Note ||
                menu.Site.Route.EventKey is not (TitleLoadSite.Name or TitleLoadSite.Manage))
                throw new Core.CoreException("CAPABILITY_DENIED");
            menu.Confirm = null;
            nextTitleLoad = null;
        }
        else
        {
            if (receipt.Request != null || !NextLoadRoot() || systemSave is not { Loading: true, Confirmed: true } load ||
                load.Slot != receipt.Slot || load.Note != receipt.Note)
                throw new Core.CoreException("CAPABILITY_DENIED");
            NextEndSystemSave();
        }
        NextRecheckLoad(receipt.Slot, receipt.Note);
    }

    private void NextRecheckLoad(int slot, string? note)
    {
        if (slot is < 0 or > 1000 || !NextBridge.IsOwnerThread || !NativeN01CheckpointIdentity.Loaded())
            throw new Core.CoreException("CAPABILITY_DENIED");
        var now = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
        if (now.State != Sub.EraDataState.OK || now.DataMes != note) throw new Core.CoreException("HOST_FAULT");
    }

    // Both menus hand over only after retiring the old graph and confirmation.
    // E's successful LoadFrom already calls NextBridge.LoadedSave once.
    private void NextLoadWorld(KojoSession owner, int slot)
    {
        nextSceneLine = null;
        nextSceneRoute = default;
        nextCoreRequest = -1;
        nextTitleLoad = null;
        nextTitleSelected = false;
        nextMobChoice = -1;
        NextKojo = null;
        loadDataStartTick = Environment.TickCount;
        // A failed destructive load cannot be resumed as the previous world.
        if (!vEvaluator.LoadFrom(slot)) throw new Core.CoreException("HOST_FAULT");
        state.ClearFunctionList();
        state.SystemState = SystemStateCode.LoadData_DataLoaded;
        owner.StartLoadedWorld();
        NextKojo = owner;
        console.NextInstallCheckpointWait(new InputRequest { InputType = InputType.EnterKey });
        console.PressEnterKey(false, "", false);
    }

    private void NextTitleInput(TitleLoad menu, long request, string text, int mouseButton)
    {
        var owner = NextKojo!;
        if (!NextBridge.IsOwnerThread || !NextSaveOwner(menu) || owner.NativeWaitRequestId != request ||
            !console.NextAccepts(request) || owner.Waiting is not { } parent ||
            parent.WaitId != (menu.Management ? TitleLoadSite.ManageWait : TitleLoadSite.Wait))
            throw new Core.CoreException("INPUT_STALE");
        bool cancel = mouseButton == 2;
        long choice = 999999;
        if (!cancel && !menu.Notice && text.Length != 0 && !long.TryParse(text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out choice)) return;
        if (!menu.Notice)
        {
            vEvaluator.RESULT = choice;
            vEvaluator.RESULT_ARRAY[1] = mouseButton;
        }
        if (menu.Notice) NextTitlePage(menu);
        else if (menu.Confirm is int slot)
        {
            if (!cancel && choice is not (0 or 1)) return;
            if (!menu.OnPage(slot) || slot is < 0 or > 1000 || menu.Mode != 1002 && !menu.DeleteMode && !menu.Saving)
                throw new Core.CoreException("CAPABILITY_DENIED");
            if (menu.Saving)
            {
                // Consume confirmation before any I/O. Never turn a partial write
                // into success or replay a failed write on the next input.
                menu.Confirm = null;
                menu.Notice = true;
                if (cancel || choice != 0) console.PrintSingleLine("未存储存档");
                else
                {
                    var mark = ErbLoader.NextSaveMark(slot);
                    var before = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
                    if (before.State != menu.CheckedState || before.State is not (Sub.EraDataState.OK or Sub.EraDataState.FILENOTFOUND) ||
                        before.State == Sub.EraDataState.OK && before.DataMes != menu.CheckedNote)
                        throw new Core.CoreException("HOST_FAULT");
                    vEvaluator.RESULTS_ARRAY.Clear();
                    string note = ErbLoader.NextCreateSaveInfo();
                    if (!NextSaveOwner(menu) || !NextWriteSlot(slot, note))
                        throw new Core.CoreException("HOST_FAULT");
                    var saved = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
                    if (saved.State != Sub.EraDataState.OK || saved.DataMes != note || !NextSaveOwner(menu))
                        throw new Core.CoreException("HOST_FAULT");
                    if (!note.Contains("⭐即时存档⭐", StringComparison.Ordinal))
                        NextPersistMenuMark(slot, mark, 1L);
                    console.PrintSingleLine($"已存档{slot}，存档备注信息：{note}");
                }
                NextTitleRequest(InputType.EnterKey);
                owner.RenewTitleWait(request);
                return;
            }
            if (menu.DeleteMode)
            {
                if (!cancel && choice == 0 && menu.FirstYes == null)
                {
                    console.PrintSingleLine($"注意：删除不可逆。确定要删除存档{slot}吗？");
                    console.PrintButton("[0] 是  ", 0L);
                    console.PrintButton("[1] 否", 1L);
                    console.NewLine();
                    NextTitleRequest(InputType.IntValue);
                    owner.RenewTitleWait(request);
                    menu.FirstYes = slot;
                    return;
                }
                else
                {
                    bool confirmed = !cancel && choice == 0 && menu.FirstYes == slot;
                    // Consume both answers before entering E, even if deletion or persistence fails.
                    menu.FirstYes = menu.Confirm = null;
                    menu.Notice = true;
                    if (confirmed)
                    {
                        var mark = ErbLoader.NextSaveMark(slot);
                        var current = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
                        if (menu.CheckedState != Sub.EraDataState.OK || current.State != menu.CheckedState ||
                            current.DataMes != menu.CheckedNote || !NextSaveOwner(menu))
                            throw new Core.CoreException("HOST_FAULT");
                        try { vEvaluator.DelData(slot); }
                        finally { InvalidateSaveSlotHeaderCache(slot); }
                        if (vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal).State != Sub.EraDataState.FILENOTFOUND)
                            throw new Core.CoreException("HOST_FAULT");
                        NextPersistMenuMark(slot, mark, 0L);
                    }
                    console.PrintSingleLine(confirmed ? $"存档{slot}删除完成" : "未删除存档");
                    NextTitleRequest(InputType.EnterKey);
                }
                owner.RenewTitleWait(request);
                return;
            }
            if (menu.FirstYes != null) throw new Core.CoreException("CAPABILITY_DENIED");
            if (!cancel && choice == 0 && menu.CheckedState == Sub.EraDataState.OK)
            {
                NextTransferLoad(owner, slot, menu.CheckedNote, menu, request);
                return;
            }
            menu.Confirm = null;
            menu.Notice = true;
            console.PrintSingleLine("未读取存档");
            NextTitleRequest(InputType.EnterKey);
        }
        else if (cancel || choice == 10000)
        {
            NextTitleClear(menu);
            console.SetRedraw(menu.Redraw);
            if (!owner.FinishNativeWait(request)) throw new Core.CoreException("INPUT_STALE");
            nextTitleLoad = null;
            vEvaluator.RESULT = 1;
            NextDispatchKojo(owner.Resume(new(parent.Key, 0, default, 1)));
            return;
        }
        else if (menu.Site.Route.EventKey == TitleLoadSite.Manage && choice is >= 1001 and <= 1004)
        {
            if (choice is not (1002 or 1003)) throw new Core.CoreException("CAPABILITY_DENIED");
            menu.Mode = (int)choice;
            NextTitlePage(menu);
        }
        else if (choice is >= 0 and <= 1000 && menu.OnPage((int)choice) && (menu.Saving || menu.Mode == 1002 || menu.DeleteMode))
        {
            var status = NextTitleCheck((int)choice, true);
            if (menu.Saving && status is not (Sub.EraDataState.OK or Sub.EraDataState.FILENOTFOUND))
            {
                menu.Notice = true;
                console.PrintSingleLine("无法确认存档状态，未写入");
                NextTitleRequest(InputType.EnterKey);
            }
            else if (!menu.Saving && status == Sub.EraDataState.FILENOTFOUND)
            {
                menu.Notice = true;
                console.PrintSingleLine("此处没有存档文件");
                NextTitleRequest(InputType.EnterKey);
            }
            else
            {
                menu.Confirm = (int)choice;
                menu.CheckedState = status;
                menu.CheckedNote = vEvaluator.RESULTS;
                if (status != Sub.EraDataState.FILENOTFOUND)
                    console.PrintSingleLine($"已存在存档{choice}，备注信息：{vEvaluator.RESULTS}");
                console.PrintSingleLine(menu.Saving ? (status == Sub.EraDataState.OK ? $"是否覆盖存档{choice}？" : $"是否保存至空位{choice}？") :
                    menu.DeleteMode ? $"是否要删除存档{choice}？" : "是否要读取该存档？");
                console.PrintButton("[0] 是  ", 0L);
                console.PrintButton("[1] 否", 1L);
                console.NewLine();
                NextTitleRequest(InputType.IntValue);
            }
        }
        else
        {
            // Real_Time_Save(1002, -1): 1001..1004 never switch modes.
            menu.Page = NextSavePage(menu.Page, choice);
            NextTitlePage(menu);
        }
        owner.RenewTitleWait(request);
    }

    // doInputToEmueraProgram echoes only after accepting a value. Keep the
    // submitted spelling (e.g. +02) until that exact core answer is consumed.
    private (Core.WaitKey Key, string? Integer)? nextEcho;
    internal void NextEchoInput(in Core.Answer answer)
    {
        if (answer.Cause == 3 || answer.Value.Kind is not (1 or 2)) return;
        string? spelling = null;
        if (answer.Cause == 1)
        {
            if (nextEcho is not { } input || input.Key != answer.Key) return;
            spelling = input.Integer;
            nextEcho = null;
        }
        console.Print(answer.Value.Kind == 2 ? answer.Value.Text : spelling ?? answer.Value.Scalar.ToString());
        console.PrintFlush(false);
    }

    internal bool NextKojoInput(long request, string text, int mouseButton = 0)
    {
        if (nextTitleLoad is { } menu)
        {
            NextTitleInput(menu, request, text, mouseButton);
            return true;
        }
        if (NextOwnedWait(request) is not { } wait)
            return ErbLoader.BinarySelected && (state.NextBinaryRoot() || nextSceneLine != null);
        if (wait.ExpiryOnly) return true;
        if (wait.Kind is 3 or 4 && wait.OneInput && text.Length > 1 && (mouseButton == 0 || !Config.AllowLongInputByMouse))
            text = text[..1];
        uint option = 0;
        Core.Value value = default;
        switch (wait.Kind)
        {
            case 2: // Native buttons carry the option identity, not the authored value.
                if (NextKojo!.AtW4ButtonInput)
                {
                    if (W4AbcdFacade.ButtonOption(wait, text) is not { } selected) return true;
                    option = selected;
                    break;
                }
                if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out option) ||
                    option == 0 || !wait.Options.Any(choice => choice.Id == option))
                {
                    option = 0;
                    value = Core.Value.String(text);
                }
                break;
            case 3:
                // The mailbox bypasses EmueraConsole's default substitution.
                // SP_INPUT uses only the first term; it does not opt into mouse metadata.
                if (string.IsNullOrEmpty(text) && wait.Timing == 0 && wait.DefaultValue.Kind == 1)
                    value = wait.DefaultValue;
                else if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
                    value = Core.Value.I64(number);
                else return true;
                break;
            case 4:
                value = string.IsNullOrEmpty(text) && wait.Timing == 0 && wait.DefaultValue.Kind == 2
                    ? wait.DefaultValue : Core.Value.String(text);
                break;
        }
        if (!NextBridge.IsOwnerThread) throw new Core.CoreException("INPUT_STALE");
        NextSaveInput(wait, value, mouseButton);
        nextMobChoice = mouseButton != 2 && wait is { Kind: 3, Timing: 0, DefaultValue.Kind: 0 } &&
            value is { Kind: 1, Scalar: 1 or 2 } && NextMobRoot() && NextKojo!.AtMobChoice ? value.Scalar : -1;
        nextTitleSelected = mouseButton != 2 && value is { Kind: 1, Scalar: 1 } && NextKojo!.AtTitleInput;
        nextEcho = (wait.Key, wait.Kind == 3 && text.Length != 0 ? text : null);
        try { NextResumeKojo(request, new(wait.Key, option, value, 1)); }
        finally { nextEcho = null; nextTitleSelected = false; nextMobChoice = -1; }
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
        // The v1 checkpoint has no button-generation identity.
        unknown |= !ReferenceEquals(state, originalState) || systemSave != null || NextKojo?.AtButtonInput == true;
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
        if (systemSave != null || nextTitleLoad != null || !NextSupportsCheckpoint() || !console.IsWaitingInput ||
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
