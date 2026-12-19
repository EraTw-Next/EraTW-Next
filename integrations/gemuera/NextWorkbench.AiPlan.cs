#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // A native NPC wait and an outstanding permit both make ScrollReady() false.
    private void TickNpcPlan(NativeFrame? frame) => _scroll?.PollAiPlan(frame);

    private sealed partial class ScrollView
    {
        // The draft holds no authority. Only a click can obtain a single native permit.
        private sealed class PlanDraft(NativeFrame wait, NativeChoice[] choices, string? focus)
        {
            internal NativeFrame Wait = wait;
            internal readonly NativeChoice[] Choices = choices;
            internal string? Focus = focus;
            internal int Index;
            internal NativeChoice Current => Choices[Index];
            internal bool Npc => Wait.InputActor.Kind == "npc";
            internal readonly ulong Deadline = Time.GetTicksMsec() + 120_000;
            internal NativeAgentPermit? Pending;
            internal bool StopAfterReceipt;
        }

        private PlanDraft? _plan;
        private readonly HashSet<string> _planDecisions = new(StringComparer.Ordinal);
        private (Guid Session, long Load) _planBranch;
        private (NativeFrame Wait, NativeChoice Choice)? _planPress;
        private string _planNote = "暂无行动计划。使用顶部 ✧ 获取建议后，在这里逐步确认。";
        private Panel _planStrip = null!;
        private Label _planSummary = null!, _planHeading = null!, _npcNote = null!;
        private RichTextLabel _planBody = null!;
        private Button _planConfirm = null!, _planCancel = null!, _stripCancel = null!, _stripOpen = null!;
        private Button _npcPrev = null!, _npcNext = null!, _npcConfirm = null!;

        private static bool SamePlanWait(NativeFrame a, NativeFrame b) =>
            a.SessionId == b.SessionId && a.LoadEpoch == b.LoadEpoch && a.ContentEpoch == b.ContentEpoch &&
            a.DecisionId is { Length: > 0 } && a.DecisionId == b.DecisionId && a.InputActor == b.InputActor &&
            a.RequestId == b.RequestId && a.Revision == b.Revision;

        private static bool FreePlanWait(NativeFrame frame, bool npc) =>
            frame is { Ended: false, Error: null, RequestId: >= 0, AtBuiltInTitle: false, TimeoutMs: <= 0,
                DecisionId.Length: > 0, TrialScrollInput: true, Region.Status: "observed",
                InputType: "IntValue" or "StrValue", InputControl: { Pending: false, Permit: null } access } &&
            access.Actor == frame.InputActor && access.Owner == (npc ? "native" : "player") &&
            frame.InputActor.Kind == (npc ? "npc" : "player") && frame.InputActor.Error is null;

        private bool BindDecision(NativeFrame frame)
        {
            var branch = (frame.SessionId, frame.LoadEpoch);
            if (_planBranch != branch) { _planBranch = branch; _planDecisions.Clear(); }
            return _planDecisions.Add(frame.DecisionId!);
        }

        // Never reuse an array index on a later wait. Record equality also checks
        // the original label and source; duplicate input values cannot identify a choice.
        private static bool PlanChoiceAllowed(NativeFrame frame, NativeChoice choice)
        {
            if (frame.Region is not { Status: "observed" } region || frame.DecisionId is not { } id ||
                !NativeDecision.Allows(frame, id, choice.Value) || !ScrollOptionAllowed(frame, choice) ||
                frame.Choices.Count(c => c.Value == choice.Value) != 1) return false;
            int index = frame.Choices.IndexOf(choice);
            if (index < 0) return false;
            var candidate = region.Candidates.FirstOrDefault(c => c.ChoiceIndex == index);
            // A registered NPC point may present its own native menu, outside the
            // regional command projection. Player prompts must never become actions.
            if (candidate is null) return frame.InputActor.Kind == "npc";
            return candidate.Unambiguous && candidate.Label == choice.Label && candidate.Value == choice.Value &&
                candidate.Kind == "command" && (candidate.Availability == "advertised" ||
                    frame.InputActor.Kind == "player" && candidate.Availability == "not-evaluated");
        }

        private void OfferAiPlan(NativeFrame frame, int[] indices)
        {
            if (_plan is not null || indices.Length == 0 || !_owner.ScrollReady() || !SamePlanWait(frame, _frame) ||
                NextBridge.Observe() is not { } live || !SamePlanWait(frame, live) || !FreePlanWait(live, false) ||
                frame.InputControl != live.InputControl || indices.Any(i => (uint)i >= (uint)live.Choices.Length ||
                    (uint)i >= (uint)frame.Choices.Length || frame.Choices[i] != live.Choices[i]) || !BindDecision(live)) return;
            _plan = new(live, indices.Select(i => live.Choices[i]).ToArray(), _focusPerson?.Id);
            RefreshAiPlanPage();
        }

        private void ObserveAiPlan(NativeFrame frame)
        {
            PollAiPlan(frame);
            if (frame.InputActor.Kind == "unavailable") ShowBetaMessage("NPC 身份不可核实，许可不生效。");
            RefreshAiPlanPage();
        }

        private void OfferNpcChoice(NativeFrame frame)
        {
            if (frame.InputActor is not { Kind: "npc", Key.Length: > 0, Identity.Length: > 0 } ||
                frame.DecisionId is not { Length: > 0 } id || _planDecisions.Contains(id) ||
                !SamePlanWait(_frame, frame) || NextBridge.Observe() is not { } live || !SamePlanWait(frame, live) ||
                live.InputControl is not { Owner: "native", Pending: false, Permit: null } || !BindDecision(live)) return;
            if (!FreePlanWait(live, true) || NativeInputRoles.Capture(live) != live.InputActor || !NativeInputRoles.IsCurrent(live))
            {
                ShowBetaMessage("当前等待或角色来源不可核实，NPC 许可不生效。");
                return;
            }
            var choices = live.Choices.Where(c => PlanChoiceAllowed(live, c)).ToArray();
            if (choices.Length == 0) { ShowBetaMessage("NPC 许可未生效：没有可唯一确认的原生候选。"); return; }
            _plan = new(live, choices, _focusPerson?.Id);
            RefreshAiPlanPage();
        }

        private void ArmPlan() => _planPress = _plan is { Pending: null } p ? (p.Wait, p.Current) : null;

        private void ConfirmPlan(bool npc)
        {
            var press = _planPress;
            _planPress = null;
            if (_plan is not { Pending: null } p || p.Npc != npc || press is not { } down ||
                !ReferenceEquals(down.Wait, p.Wait) || down.Choice != p.Current || OutsideDialog ||
                !(npc ? _npcConfirm : _planConfirm).IsVisibleInTree() || (npc ? _veil.Visible : !_owner.ScrollReady())) return;
            if (Time.GetTicksMsec() >= p.Deadline || p.Focus != _focusPerson?.Id || !_owner.ScrollSafe(_frame) ||
                !ReferenceEquals(_owner._boundScroll, _frame) || !ReferenceEquals(_owner._shown, _frame) ||
                !SamePlanWait(p.Wait, _frame) || NextBridge.Observe() is not { } live ||
                !SamePlanWait(p.Wait, live) || !FreePlanWait(live, npc) ||
                live.InputControl != p.Wait.InputControl || !PlanChoiceAllowed(live, p.Current))
            {
                EndPlan("等待、对象或可用行动已改变，未提交。");
                return;
            }

            string decision = live.DecisionId!;
            var permit = NextBridge.GrantAgent(decision, npc ? "npc" : "player");
            if (permit is null)
            {
                EndPlan("本次许可未取得，未提交。");
                return;
            }
            if (permit.Actor != live.InputActor || permit.SessionId != live.SessionId || permit.DecisionId != decision ||
                permit.Epoch != live.InputControl!.Epoch + 1 || Time.GetTicksMsec() >= p.Deadline ||
                NextBridge.Observe() is not { } granted || !SamePlanWait(live, granted) ||
                granted.InputControl is not { Owner: "agent", Pending: false } access || access.Permit != permit ||
                !NextBridge.ChooseAgent(decision, p.Current.Value, permit.Id))
            {
                NextBridge.RevokeAgent(permit.SessionId, permit.Id);
                EndPlan("原生入口拒绝提交，计划已停止。");
                return;
            }
            p.Pending = permit;
            LeaveScrollWait();
            RefreshAiPlanPage();
            ShowBetaMessage("已排队，等待原生回执。消费前可撤回。");
        }

        internal void PollAiPlan(NativeFrame? frame)
        {
            if (_plan is not { } p)
            {
                // Present can race the previous mailbox being released. Retry only
                // observation, never a grant or a submission, on a still-bound NPC wait.
                if (frame?.InputActor.Kind == "npc" && _frame is not null && ReferenceEquals(_owner._boundScroll, _frame))
                    OfferNpcChoice(frame);
                return;
            }
            var before = p.Wait;
            if (Time.GetTicksMsec() >= p.Deadline || _owner._closing || _owner._transitioning ||
                NextBridge.Observe() is not { Ended: false, Error: null } live || live.SessionId != before.SessionId ||
                live.LoadEpoch != before.LoadEpoch || live.ContentEpoch != before.ContentEpoch)
            {
                EndPlan("计划已过期或会话已变更。");
                return;
            }
            if (p.Pending is not { } permit)
            {
                if (!SamePlanWait(before, live) || live.InputControl != before.InputControl ||
                    p.Focus != _focusPerson?.Id || _owner._submittedRevision == before.Revision || _answer.HasFocus())
                    EndPlan("输入已接管或等待已变更，计划失效。");
                return;
            }
            if (live.Receipt is not { } receipt || receipt.IntentId != permit.Id)
            {
                if (!SamePlanWait(before, live) || live.InputControl?.Permit?.Id != permit.Id ||
                    NextBridge.LastInput is { Outcome: not "handled" } last && last.IntentId == permit.Id)
                    EndPlan("许可失效或未收到匹配回执，不再提交。");
                return;
            }
            if (receipt.SessionId != before.SessionId || receipt.RequestId != before.RequestId ||
                receipt.Revision != before.Revision || receipt.DecisionId != permit.DecisionId ||
                receipt.Origin != "agent-" + permit.Actor.Kind || receipt.Value != p.Current.Value ||
                receipt.Outcome != "handled" || receipt.Progress != "next-wait" ||
                receipt.ObservedRevision != live.Revision || receipt.FollowingRequestId != live.RequestId)
            {
                EndPlan("原生回执未确认进入下一等待，计划停止。");
                return;
            }
            // A receipt confirms transport progress, not success of a game action.
            if (p.Npc || p.StopAfterReceipt || p.Index + 1 == p.Choices.Length)
            {
                p.Pending = null;
                EndPlan("原生已处理本次输入，不再续发。");
                return;
            }
            if (live.InputActor != before.InputActor || !live.TrialScrollInput ||
                NativeStatus.ReadNumber(live, "master") != NativeStatus.ReadNumber(before, "master") ||
                NativeStatus.ReadNumber(live, "target") != NativeStatus.ReadNumber(before, "target") ||
                live.Region?.People.FirstOrDefault(c => c.IsTarget)?.Id != before.Region?.People.FirstOrDefault(c => c.IsTarget)?.Id)
            {
                p.Pending = null;
                EndPlan("上一步输入已处理；对象或输入界面已变更，计划停止。");
                return;
            }
            // The journal can lag behind the native mailbox. Do not expose a
            // confirmation for a prompt the user has not seen yet.
            if (!SamePlanWait(_frame, live)) return;
            p.Pending = null;
            if (!FreePlanWait(live, false) || !PlanChoiceAllowed(live, p.Choices[p.Index + 1]) || !BindDecision(live))
            {
                EndPlan("上一步输入已处理；下一步未匹配当前行动，请手动操作。");
                return;
            }
            ++p.Index;
            p.Wait = live;
            p.Focus = _focusPerson?.Id;
            RefreshAiPlanPage();
            ShowBetaMessage($"原生已处理上一步输入。第 {p.Index + 1} 步需重新确认。");
        }

        private void EndPlan(string note)
        {
            if (_plan?.Pending is { } permit)
                note += NextBridge.RevokeAgent(permit.SessionId, permit.Id) ? " 待发许可已撤回。" : " 不回滚已消费输入。";
            _plan = null;
            _planPress = null;
            _planNote = note;
            RefreshAiPlanPage();
            ShowBetaMessage(note);
        }

        private void TakeOverPlan()
        {
            if (_plan is not { StopAfterReceipt: false } p) return;
            if (p.Pending is not { } permit)
            {
                EndPlan(p.Npc ? "未授予 NPC 许可，原生等待不变。" : "已接管，剩余步骤已取消。");
                return;
            }
            if (!NextBridge.RevokeAgent(permit.SessionId, permit.Id))
            {
                p.StopAfterReceipt = true;
                RefreshAiPlanPage();
                ShowBetaMessage("未能撤回本次输入，仅核对回执，不再续发。");
                return;
            }
            p.Pending = null;
            EndPlan("待发许可已收回，不再续发。");
        }

        // KeyButton intentionally requires player authority. These controls must
        // remain usable while the mailbox is occupied or owned by a native NPC.
        private Button PermitButton(Control parent, string text, int x, int y, int width, Action click)
        {
            var button = AddButton(parent, text, x, y, width, 38, () => {
                if (!parent.IsVisibleInTree() || OutsideDialog || _veil.Visible && !_veil.IsAncestorOf(parent)) return;
                click();
            }, 17);
            button.AccessibilityName = text;
            button.MouseForcePassScrollEvents = false;
            _buttons.Add(button);
            return button;
        }

        private void BuildAiPlanStrip()
        {
            _planStrip = CreateChrome(this, 396, 16, 900, 42, out _, false);
            _planStrip.Name = "AiPlanStrip";
            _planStrip.Hide();
            _planSummary = AddLabel(_planStrip, "", 12, 0, 490, 42, 18, _inkLabels);
            _planSummary.MouseFilter = MouseFilterEnum.Pass;
            void Cycle(int offset)
            {
                if (_plan is not { Npc: true, Pending: null } p) return;
                p.Index = (p.Index + offset + p.Choices.Length) % p.Choices.Length;
                _planPress = null;
                RefreshAiPlanPage();
            }
            _npcPrev = PermitButton(_planStrip, "上一项", 506, 2, 68, () => Cycle(-1));
            _npcNext = PermitButton(_planStrip, "下一项", 576, 2, 68, () => Cycle(1));
            _npcConfirm = PermitButton(_planStrip, "NPC 许可并提交一次", 646, 2, 158, () => ConfirmPlan(true));
            _npcConfirm.ButtonDown += ArmPlan;
            _stripOpen = KeyButton(_planStrip, "查看计划", 658, 2, 137, 38, () => {
                ShowLayer(_settings);
                _checkpointSettings.Disabled = !EmueraThread.instance.NextHasCheckpointProfile;
                SelectSettingsPage(5);
            });
            _stripCancel = PermitButton(_planStrip, "撤销", 806, 2, 90, TakeOverPlan);
            TreeExiting += () => {
                if (_plan?.Pending is { } permit) NextBridge.RevokeAgent(permit.SessionId, permit.Id);
                _plan = null;
            };
        }

        private void BuildAiPlanPage(Control page)
        {
            _planHeading = AddLabel(page, "", 0, 0, 860, 32, 20, _accentLabels);
            _planBody = ScrollBody(page, 0, 36, 854, 100);
            _planConfirm = KeyButton(page, "确认执行本步", 0, 142, 205, 38, () => ConfirmPlan(false), 19);
            _planConfirm.ButtonDown += ArmPlan;
            _planCancel = PermitButton(page, "撤销计划 / 接管", 214, 142, 166, TakeOverPlan);
            AddLabel(page, "每步单独确认，计划限时 2 分钟。已消费的输入不能撤回。", 390, 142, 470, 38, 17, _mutedLabels);
            AddRule(page, 0, 192, 854);
            _npcNote = AddLabel(page, "", 0, 198, 860, 30, 18, _inkLabels);
            AddLabel(page, "仅在已注册的角色决策点显示独立许可条。许可限该角色和所选项一次，不代答玩家。", 0, 228, 860, 30, 17, _mutedLabels);
            RefreshAiPlanPage();
        }

        private void RefreshAiPlanPage()
        {
            var p = _plan;
            bool npc = p is { Npc: true }, pending = p?.Pending is not null;
            string status = p is null ? _planNote : p.StopAfterReceipt ? "已停止续发 · 仅核对回执" :
                pending ? "已提交 · 等待原生回执" : npc ? "NPC 单次许可" : "逐步确认 · 设置第 6 页";
            _planStrip.Visible = p is not null;
            _stripOpen.Visible = !npc && !pending;
            _npcPrev.Visible = _npcNext.Visible = _npcConfirm.Visible = npc && !pending;
            _stripCancel.Disabled = p is { StopAfterReceipt: true };
            _stripCancel.Text = _stripCancel.AccessibilityName = pending ? "撤回" : npc ? "拒绝" : "接管";
            if (p is not null)
            {
                _planStrip.AddThemeStyleboxOverride("panel", Box(CurrentLook.ChromeBg, CurrentLook.ChromeBorder, 1));
                _planSummary.Size = new Vector2(pending ? 784 : npc ? 490 : 632, 42);
                string subject = npc ? $"NPC {p.Wait.InputActor.Key}={p.Wait.InputActor.Identity}" : status;
                _planSummary.Text = _planSummary.TooltipText = $"{subject}  {p.Index + 1}/{p.Choices.Length}  {p.Current.Label}" +
                    (npc && pending ? " · " + status : "");
            }
            if (_planBody is null) return;
            _planBody.AddThemeColorOverride("default_color", CurrentLook.Ink);
            _npcNote.Text = npc ? "NPC · 仅限顶部所示角色与当次选项" : "NPC · 当前无可用的可信角色决策点，许可不生效";
            _planConfirm.Disabled = p is null || npc || pending || !PlanChoiceAllowed(p.Wait, p.Current);
            _planCancel.Disabled = p is null || p.StopAfterReceipt;
            _planHeading.Text = status;
            _planBody.Text = "";
            if (p is null || npc) return;
            _planHeading.Text = $"行动计划 · 第 {p.Index + 1}/{p.Choices.Length} 步 · 目标 {NativeStatus.ReadNumber(p.Wait, "target")?.ToString() ?? "未指定"} · " +
                (!pending && _planConfirm.Disabled ? "仅建议，请回原生菜单操作" : status);
            _planBody.Text = string.Join("\n", p.Choices.Select((choice, i) =>
                $"{(i < p.Index ? "已回执" : i == p.Index ? "▶ 当前" : "待复核")}  {i + 1}.  {choice.Label}"));
            _planBody.ScrollToLine(p.Index);
            _planConfirm.TooltipText = p.Current.Label;
        }
    }
}
