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

    internal void NextEnterScene(ProcessState caller, InstructionLine line, KojoRoute route)
    {
        if (!NextBridge.IsOwnerThread || !ReferenceEquals(caller, originalState) || !ReferenceEquals(state, caller) ||
            nextSceneLine != null || NextKojo is not { Depth: 0 } || !caller.NextSceneRoot(line))
            throw new Core.CoreException("CAPABILITY_DENIED");
        nextSceneLine = line;
        NextRunKojo(route);
    }

    private void NextReturnScene(long result)
    {
        nextSceneLine = null;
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
        var owner = NextKojo!;
        if (step.State == 3) throw new Core.CoreException(step.Code);
        long before = console.NextIdentity().RequestId;
        nextCoreRequest = -1;
        if (step.State == 1 && owner.Waiting is { WaitId: PhaseSite.SnapshotWait } snapshot)
        {
            if (!ErbLoader.BinarySelected || !NextBridge.IsOwnerThread || !owner.AtSnapshot || nextTitleLoad != null ||
                !ReferenceEquals(this, GlobalStatic.Process) || !ReferenceEquals(state, originalState) || HasSequenceInput ||
                state.isBegun || state.SystemState != SystemStateCode.Train_CallComXX || vEvaluator.SELECTCOM != 444 ||
                nextSceneLine is not { ParentLabelLine.LabelName: "COM444" } line || !state.NextSceneRoot(line) ||
                vEvaluator.RESULT != 1) throw new Core.CoreException("CAPABILITY_DENIED");
            // No prompt, filename, index or continuation is supplied by the package.
            int actor = ErbLoader.NextMobIdentity();
            vEvaluator.SaveChara("TEMP_MOB", "刚刚遇到的女孩子", [actor]);
            return NextDispatchKojo(owner.Resume(new(snapshot.Key, 0, default, 1)));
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
            var transfer = owner.RunNativeSite(owner.PhaseCall(wire));
            if (transfer.State != 2 || owner.Depth != 0 || owner.Waiting != null)
                throw new Core.CoreException("CAPABILITY_DENIED");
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
            nextTitleSelected = false;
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
        internal bool OnPage(int slot) => slot == 1000 || slot >= (Page - 1) * 40 && slot < Page * 40;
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
            (shop ? !NextShopRoot() || vEvaluator.RESULT != (save ? 200 : 300) || NextKojo?.AtManagement(permit.Site, true) != true
                  : !nextTitleSelected || NextKojo is not { InTitleService: true } ||
                    permit.Site != TitleLoadSite.Pin || !state.NextBinaryRoot()))
            throw new Core.CoreException("CAPABILITY_DENIED");
        nextTitleSelected = false;
        var menu = new TitleLoad(console.LineCount, console.Redraw == GameView.ConsoleRedraw.None ? 0 : 1, permit.Site);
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
            slot is < 0 or > 1000 || instruction && !menu.Saving && menu.Mode is not (1002 or 1003) ||
            !FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue("CHKDATA", out var check))
            throw new Core.CoreException("CAPABILITY_DENIED");
        // Both original callers clear RESULT and RESULTS before invoking E. CHKDATA
        // itself sets RESULTS, and only the statement stores its return in RESULT.
        vEvaluator.RESULT_ARRAY.Clear();
        vEvaluator.RESULTS = "";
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
                    if (!NextSaveOwner(menu) || !vEvaluator.SaveTo(slot, note))
                        throw new Core.CoreException("HOST_FAULT");
                    var saved = vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal);
                    if (saved.State != Sub.EraDataState.OK || saved.DataMes != note || !NextSaveOwner(menu))
                        throw new Core.CoreException("HOST_FAULT");
                    if (!note.Contains("⭐即时存档⭐", StringComparison.Ordinal))
                    {
                        mark.SetValue(1L, [slot]);
                        if (!vEvaluator.SaveGlobal()) throw new Core.CoreException("HOST_FAULT");
                    }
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
                        if (vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal).State != Sub.EraDataState.OK)
                            throw new Core.CoreException("HOST_FAULT");
                        vEvaluator.DelData(slot);
                        if (vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal).State != Sub.EraDataState.FILENOTFOUND)
                            throw new Core.CoreException("HOST_FAULT");
                        mark.SetValue(0L, [slot]);
                        if (!vEvaluator.SaveGlobal()) throw new Core.CoreException("HOST_FAULT");
                    }
                    console.PrintSingleLine(confirmed ? $"存档{slot}删除完成" : "未删除存档");
                    NextTitleRequest(InputType.EnterKey);
                }
                owner.RenewTitleWait(request);
                return;
            }
            if (menu.FirstYes != null) throw new Core.CoreException("CAPABILITY_DENIED");
            menu.Confirm = null;
            menu.Notice = true;
            if (!cancel && choice == 0 && vEvaluator.CheckData(slot, Sub.EraSaveFileType.Normal).State == Sub.EraDataState.OK)
            {
                // E LOADDATA: failure may have changed the world. Never resume
                // or retry the old core after attempting the destructive load.
                owner.RetireTitle(request, menu.Site);
                nextSceneLine = null;
                nextCoreRequest = -1;
                nextTitleLoad = null;
                NextKojo = null;
                loadDataStartTick = Environment.TickCount;
                if (!vEvaluator.LoadFrom(slot)) throw new Core.CoreException("HOST_FAULT");
                state.ClearFunctionList();
                state.SystemState = SystemStateCode.LoadData_DataLoaded;
                owner.StartLoadedWorld();
                NextKojo = owner;
                // Resume E without interpreting the confirmation as a second
                // integer submission into the newly loaded RESULT array.
                console.NextInstallCheckpointWait(new InputRequest { InputType = InputType.EnterKey });
                console.PressEnterKey(false, "", false);
                return;
            }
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
            menu.Page = choice switch { 9994 => 1, 9995 => Math.Max(1, menu.Page - 10),
                9996 => Math.Max(1, menu.Page - 1), 9997 => Math.Min(25, menu.Page + 1),
                9998 => Math.Min(25, menu.Page + 10), 9999 => 25, _ => menu.Page };
            NextTitlePage(menu);
        }
        owner.RenewTitleWait(request);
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
        nextTitleSelected = mouseButton != 2 && value is { Kind: 1, Scalar: 1 } && NextKojo!.AtTitleInput;
        try { NextResumeKojo(request, new(wait.Key, option, value, 1)); }
        finally { nextTitleSelected = false; }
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
