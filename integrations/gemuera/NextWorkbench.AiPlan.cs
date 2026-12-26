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
            internal readonly long Deadline = System.Environment.TickCount64 + 120_000;
            internal NativeAgentPermit? Pending;
            internal bool StopAfterReceipt;
            internal bool PreferNext, Preselected;
        }

        // A local bookmark, never a permit, a saved appointment or a reusable menu index.
        private sealed record DayMark((Guid, long, long) Branch, long Day, long Master, string Person,
            long Index, long Number, string Name, string Profile, string InputType, NativeSource Wait,
            NativeChoice Choice, RegionSource Source);
        private DayMark? _dayMark, _dayPreview, _dayPress;
        private (long Revision, string? Focus)? _dayChecked;
        private Label _dayLabel = null!;
        private Button _dayPrev = null!, _dayNext = null!, _dayToggle = null!, _npcPrefer = null!;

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
                candidate.Kind == "command" && candidate.Availability == "advertised";
        }

        private bool OfferAiPlan(NativeFrame frame, int[] indices)
        {
            if (!CurrentAgentPolicy(frame).Allows(AgentMode.Director) || _plan is not null || indices.Length == 0 ||
                !_owner.ScrollReady() || !SamePlanWait(frame, _frame) ||
                NextBridge.Observe() is not { } live || !SamePlanWait(frame, live) || !FreePlanWait(live, false) ||
                frame.InputControl != live.InputControl || indices.Any(i => (uint)i >= (uint)live.Choices.Length ||
                    (uint)i >= (uint)frame.Choices.Length || frame.Choices[i] != live.Choices[i]) || !BindDecision(live)) return false;
            _plan = new(live, indices.Select(i => live.Choices[i]).ToArray(), _focusPerson?.Id);
            RefreshAiPlanPage();
            return true;
        }

        // Use the live VM watch, not the HUD's first-value/fallback rendering.
        private static long? PlanDay(NativeFrame live)
        {
            if (live.World?.Values.Where(v => v.Key == "day").Take(2).ToArray() is not
                [{ Available: true, Error: null, Value: long day }] || day < 0 || live.Region?.Current?.Day != day)
                return null;
            return day;
        }

        private DayMark? DayItem(NativeFrame live, long day, NativeChoice choice)
        {
            if (live.Region is not { Status: "observed", ProfileId: { Length: > 0 } profile } region ||
                live.Kojo is not { Status: "observed", Error: null } kojo || kojo.Epoch != live.ContentEpoch ||
                NativeStatus.ReadNumber(live, "master") is not long master ||
                NativeStatus.ReadNumber(live, "target") is not long target || target == master ||
                region.People.Where(p => p.IsTarget).Take(2).ToArray() is not [var person] ||
                person.Index != target || person.Number is not long number || number <= 0 ||
                region.People.Count(p => p.Number == number) != 1 || string.IsNullOrEmpty(person.Id) ||
                person.Name is not { Length: > 0 and <= 48 } name || name.Any(char.IsControl) ||
                _focusPerson is { } focus && focus.Id != person.Id ||
                _owner._scrollLine is { Voice: not null } line && _owner.ObservedLiveSpeaker(live, line)?.Id != person.Id ||
                choice.Source is not { File.Length: > 0, Line: > 0, Function.Length: > 0 } ||
                !PlanChoiceAllowed(live, choice)) return null;
            int index = live.Choices.IndexOf(choice);
            if (region.Candidates.Where(c => c.ChoiceIndex == index).Take(2).ToArray() is not [var candidate] ||
                string.IsNullOrEmpty(candidate.Source.Revision) || NativeRegion.Resolve(choice.Source) != candidate.Source) return null;
            return new(RecallBranch(live), day, master, person.Id, target, number, name, profile, live.InputType,
                new(live.SourceFile, live.SourceLine, live.FunctionName), choice, candidate.Source);
        }

        private void RefreshDayMark(int offset = 0)
        {
            if (!_dayToggle.IsVisibleInTree()) return;
            var selected = _dayPreview?.Choice ?? _plan?.Current;
            _dayPreview = null;
            int count = 0, index = 0;
            if (_dayMark is null && Menu && _owner.ScrollReady() && NextBridge.Observe() is { } live &&
                SamePlanWait(_frame, live) && FreePlanWait(live, false) && PlanDay(live) is long day && day < long.MaxValue)
            {
                var items = _options.Where(o => o.Group is not ("其他指令" or "切换对象"))
                    .Select(o => DayItem(live, day, o.Choice)).OfType<DayMark>().ToArray();
                count = items.Length;
                if (count > 0)
                {
                    index = (Math.Max(0, Array.FindIndex(items, mark => mark.Choice == selected)) + count + offset) % count;
                    _dayPreview = items[index];
                }
            }
            _dayPrev.Disabled = _dayNext.Disabled = count < 2;
            _dayToggle.Disabled = _dayMark is null && _dayPreview is null;
            _dayToggle.Text = _dayToggle.AccessibilityName = _dayMark is null ? "留至明日" : "取消提醒";
            _dayLabel.Text = _dayLabel.TooltipText = _dayMark is { } saved
                ? $"本局 · 第 {saved.Day} 日提醒一次 · {saved.Name} · {saved.Choice.Label}"
                : _dayPreview is { } item ? $"明日提醒 {index + 1}/{count} · {item.Name} · {item.Choice.Label}"
                : "需日期明确、聚焦原生目标且有可核实的行动。";
        }

        private void ToggleDayMark()
        {
            var down = _dayPress;
            _dayPress = null;
            if (down is null || !ReferenceEquals(down, _dayMark ?? _dayPreview)) return;
            if (_dayMark is not null) _dayMark = null;
            else if (NextBridge.Observe() is { } live && SamePlanWait(_frame, live) && FreePlanWait(live, false) &&
                PlanDay(live) == down.Day && DayItem(live, down.Day, down.Choice) == down)
                _dayMark = down with { Day = down.Day + 1 };
            _dayChecked = null;
            RefreshDayMark();
        }

        private void CheckDayMark(NativeFrame frame)
        {
            if (_dayMark is not { } saved) return;
            if (RecallBranch(frame) != saved.Branch || frame.Ended || frame.Error is not null || frame.AtBuiltInTitle)
            {
                _dayMark = _dayPress = null;
                return;
            }
            // Wait for presentation and any previous plan's receipt message before consuming the reminder.
            var check = (frame.Revision, _focusPerson?.Id);
            if (_dayChecked == check || !ReferenceEquals(frame, _owner._boundScroll) || BetaBlocked ||
                _plan is { } plan && !SamePlanWait(plan.Wait, frame) || !IsVisibleInTree() || !_owner.ScrollReady() ||
                NextBridge.Observe() is not { } live || !SamePlanWait(frame, live)) return;
            _dayChecked = check;
            if (PlanDay(live) is not long day) return;
            if (day > saved.Day || day < saved.Day - 1) { _dayMark = null; return; }
            if (day != saved.Day || !FreePlanWait(live, false) || !frame.Choices.Contains(saved.Choice) ||
                DayItem(live, day, saved.Choice) != saved) return;
            _dayMark = null;
            ShowBetaMessage($"昨日自留提醒 · {saved.Name} · {saved.Choice.Label}。非约定，请自行决定。");
        }

        private void ObserveAiPlan(NativeFrame frame)
        {
            _dayPreview = _dayPress = null;
            PollAiPlan(frame);
            if (frame.InputActor.Kind == "unavailable") ShowBetaMessage("NPC 身份不可核实，许可不生效。");
            RefreshAiPlanPage();
        }

        private void OfferNpcChoice(NativeFrame frame, NativeChoice? preferred = null)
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
            int index = preferred is null ? -1 : Array.IndexOf(choices, preferred);
            if (index >= 0)
            {
                _plan.Index = index;
                _plan.Preselected = true;
            }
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
            if (!npc && !CurrentAgentPolicy(p.Wait).Allows(AgentMode.Director) ||
                System.Environment.TickCount64 >= p.Deadline || p.Focus != _focusPerson?.Id || !_owner.ScrollSafe(_frame) ||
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
                permit.Epoch != live.InputControl!.Epoch + 1 || System.Environment.TickCount64 >= p.Deadline ||
                NextBridge.Observe() is not { } granted || !SamePlanWait(live, granted) ||
                granted.InputControl is not { Owner: "agent", Pending: false } access || access.Permit != permit ||
                !NextBridge.ChooseAgent(decision, p.Current.Value, permit.Id, p.Deadline))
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
            ObserveAgentLifetime(frame);
            if (_plan is { Npc: false } active && !CurrentAgentPolicy(active.Wait).Allows(AgentMode.Director)) TakeOverPlan();
            if (frame is not null && _plan?.Pending is null) CheckDayMark(frame);
            if (_plan is not { } p)
            {
                // Present can race the previous mailbox being released. Retry only
                // observation, never a grant or a submission, on a still-bound NPC wait.
                if (frame?.InputActor.Kind == "npc" && _frame is not null && ReferenceEquals(_owner._boundScroll, _frame))
                    OfferNpcChoice(frame);
                return;
            }
            var before = p.Wait;
            if (System.Environment.TickCount64 >= p.Deadline || _owner._closing || _owner._transitioning ||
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
            // A one-hop preference is only a cursor hint. Do not cross a different
            // actor, native point, target or kojo root, or carry any permit forward.
            bool sameParticipants = live.InputActor == before.InputActor && live.TrialScrollInput &&
                NativeStatus.ReadNumber(live, "master") == NativeStatus.ReadNumber(before, "master") &&
                NativeStatus.ReadNumber(live, "target") == NativeStatus.ReadNumber(before, "target") &&
                live.Region?.People.FirstOrDefault(c => c.IsTarget)?.Id == before.Region?.People.FirstOrDefault(c => c.IsTarget)?.Id;
            if (p.Npc && p.PreferNext && !p.StopAfterReceipt && sameParticipants &&
                live.SourceFile == before.SourceFile && live.SourceLine == before.SourceLine &&
                live.FunctionName == before.FunctionName && live.InputType == before.InputType &&
                live.Kojo == before.Kojo && live.Region?.ProfileId == before.Region?.ProfileId)
            {
                if (!SamePlanWait(_frame, live) || live.InputControl is { Pending: true }) return;
                p.Pending = null;
                EndPlan("原生已处理本次输入。下一步仍需单独确认。");
                if (ReferenceEquals(_owner._boundScroll, _frame) && FreePlanWait(live, true))
                    OfferNpcChoice(live, p.Current);
                return;
            }
            if (p.Npc || p.StopAfterReceipt || p.Index + 1 == p.Choices.Length)
            {
                p.Pending = null;
                EndPlan("原生已处理本次输入，不再续发。");
                return;
            }
            if (!sameParticipants)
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
        private Button PermitButton(Control parent, string text, int x, int y, int width, Action click, bool local = false)
        {
            var button = AddButton(parent, text, x, y, width, 38, () => {
                if (!parent.IsVisibleInTree() || OutsideDialog ||
                    _veil.Visible && !_veil.IsAncestorOf(parent) && (!local || ScrollModal)) return;
                click();
            }, 17);
            button.AccessibilityName = text;
            button.MouseForcePassScrollEvents = false;
            _buttons.Add(button);
            return button;
        }

        private void BuildAiPlanStrip()
        {
            _planStrip = CreateChrome(this, 396, 66, 900, 42, out _, false);
            _planStrip.Name = "AiPlanStrip";
            _planStrip.Hide();
            _planSummary = AddLabel(_planStrip, "", 12, 0, 490, 42, 18, _inkLabels);
            _planSummary.MouseFilter = MouseFilterEnum.Pass;
            void Cycle(int offset)
            {
                if (_plan is not { Npc: true, Pending: null } p) return;
                p.Index = (p.Index + offset + p.Choices.Length) % p.Choices.Length;
                p.PreferNext = p.Preselected = false;
                _planPress = null;
                RefreshAiPlanPage();
            }
            NativeChoice? preferencePress = null;
            _npcPrefer = PermitButton(_planStrip, "下步预选", 390, 2, 112, () => {
                if (_plan is not { Npc: true, Pending: null } p || !ReferenceEquals(preferencePress, p.Current) ||
                    System.Environment.TickCount64 >= p.Deadline) return;
                _planPress = null;
                p.PreferNext = !p.PreferNext;
                RefreshAiPlanPage();
            });
            _npcPrefer.ButtonDown += () => preferencePress = _plan?.Current;
            _npcPrefer.TooltipText = "仅在本步收到回执后，为紧接的同角色、同来源、同口上上下文预选此项一次。仍需确认；切项即取消。";
            _npcPrev = PermitButton(_planStrip, "上一项", 506, 2, 68, () => Cycle(-1));
            _npcNext = PermitButton(_planStrip, "下一项", 576, 2, 68, () => Cycle(1));
            _npcConfirm = PermitButton(_planStrip, "NPC 许可并提交一次", 646, 2, 158, () => ConfirmPlan(true));
            _npcConfirm.ButtonDown += ArmPlan;
            _stripOpen = KeyButton(_planStrip, "查看计划", 658, 2, 137, 38, () => {
                ShowLayer(_settings);
                _checkpointSettings.Disabled = !EmueraThread.instance.NextHasCheckpointProfile;
                SelectSettingsPage(5);
            });
            _stripCancel = PermitButton(_planStrip, "撤销", 806, 2, 90, TakeOverPlan, local: true);
            TreeExiting += () => {
                if (_plan?.Pending is { } permit) NextBridge.RevokeAgent(permit.SessionId, permit.Id);
                _plan = null;
                _dayMark = _dayPreview = _dayPress = null;
            };
        }

        private void BuildAiPlanPage(Control page)
        {
            _planHeading = AddLabel(page, "", 0, 0, 860, 32, 20, _accentLabels);
            _planBody = ScrollBody(page, 0, 36, 854, 100);
            _planConfirm = KeyButton(page, "确认执行本步", 0, 142, 205, 38, () => ConfirmPlan(false), 19);
            _planConfirm.ButtonDown += ArmPlan;
            _planCancel = PermitButton(page, "撤销计划 / 接管", 214, 142, 166, TakeOverPlan);
            AddLabel(page, "限时 2 分钟 · 费用与结果未知，逐步确认。消费后不可撤回。", 390, 142, 470, 38, 17, _mutedLabels);
            AddRule(page, 0, 192, 854);
            _dayLabel = AddLabel(page, "", 0, 196, 554, 38, 18, _inkLabels);
            _dayLabel.MouseFilter = MouseFilterEnum.Pass;
            _dayPrev = KeyButton(page, "上一项", 560, 196, 80, 38, () => RefreshDayMark(-1));
            _dayNext = KeyButton(page, "下一项", 646, 196, 80, 38, () => RefreshDayMark(1));
            _dayToggle = KeyButton(page, "留至明日", 732, 196, 122, 38, ToggleDayMark);
            _dayToggle.ButtonDown += () => _dayPress = _dayMark ?? _dayPreview;
            _dayToggle.TooltipText = "仅本机会话。下一游戏日同一目标、同一来源的行动再次可选时提醒一次；读档失效。";
            _npcNote = AddLabel(page, "", 0, 236, 856, 28, 17, _mutedLabels);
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
            _npcPrefer.Visible = _npcPrev.Visible = _npcNext.Visible = _npcConfirm.Visible = npc && !pending;
            _stripCancel.Disabled = p is { StopAfterReceipt: true };
            _stripCancel.Text = _stripCancel.AccessibilityName = pending ? "撤回" : npc ? "拒绝" : "接管";
            if (p is not null)
            {
                _planStrip.AddThemeStyleboxOverride("panel", Box(CurrentLook.ChromeBg, CurrentLook.ChromeBorder, 1));
                _planSummary.Size = new Vector2(pending ? 784 : npc ? 372 : 632, 42);
                string subject = npc ? $"NPC {p.Wait.InputActor.Key}={p.Wait.InputActor.Identity}" : status;
                if (npc)
                {
                    _npcPrefer.Disabled = p.Wait is not { SourceLine: > 0, Kojo: { Status: "observed", Error: null } } ||
                        p.Current.Source is not { File.Length: > 0, Line: > 0, Function.Length: > 0 };
                    _npcPrefer.Text = _npcPrefer.AccessibilityName = p.PreferNext ? "取消预选" : "下步预选";
                    _npcConfirm.TooltipText = $"本次仅提交：{p.Current.Label}。成本及结果未知，消费后不可撤回。";
                    if (p.Preselected && !pending) subject = "预选 · " + subject;
                }
                _planSummary.Text = _planSummary.TooltipText = $"{subject}  {p.Index + 1}/{p.Choices.Length}  {p.Current.Label}" +
                    (npc && pending ? " · " + status : "");
            }
            if (_planBody is null) return;
            RefreshDayMark();
            _planBody.AddThemeColorOverride("default_color", CurrentLook.Ink);
            _npcNote.Text = "提醒独立于计划，非约定、不执行，读档失效。" +
                (npc ? "NPC 仅限本次角色与选项。" : "当前无已核实的 NPC 等待，玩家菜单不代选。");
            _planConfirm.Disabled = p is null || npc || pending || !PlanChoiceAllowed(p.Wait, p.Current);
            _planCancel.Disabled = p is null || p.StopAfterReceipt;
            _planHeading.Text = status;
            _planBody.Text = "";
            if (p is null || npc) return;
            _planHeading.Text = $"行动计划 · 第 {p.Index + 1}/{p.Choices.Length} 步 · 目标 {NativeStatus.ReadNumber(p.Wait, "target")?.ToString() ?? "未指定"} · " +
                (!pending && _planConfirm.Disabled ? "仅建议，请从当前行动中选择" : status);
            _planBody.Text = string.Join("\n", p.Choices.Select((choice, i) =>
                $"{(i < p.Index ? "已回执" : i == p.Index ? "▶ 当前" : "待复核")}  {i + 1}.  {choice.Label}"));
            _planBody.ScrollToLine(p.Index);
            _planConfirm.TooltipText = p.Current.Label;
        }
    }
}
