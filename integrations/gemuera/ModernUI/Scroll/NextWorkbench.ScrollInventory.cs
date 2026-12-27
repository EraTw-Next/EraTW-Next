#nullable enable
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private (NativeFrame Frame, Button Key, long Epoch)? _inventoryPress;
        private NativeChoice? _inventoryEdge;
        private (NativeFrame Frame, NativeChoice Choice)? _inventoryStep;
        private string? _inventoryDestination, _inventoryCaller;
        private bool _inventoryTools, _inventoryMove;
        private Button _inventoryStop = null!;
        private Control _nav = null!;
        private bool BrowsingItems => _inventoryEdge?.Source?.Function == "SHOW_ALLITEM";

        // Only the frozen N01 list and its two published callers. In particular, the
        // training menu's 999 belongs to a different command.
        private static NativeChoice? InventoryEdge(NativeFrame frame)
        {
            if (frame is not { RequestId: >= 0, InputType: "IntValue", TimeoutMs: <= 0,
                DecisionId.Length: > 0 } || AtlasMenu(frame) || IsNativeConfirmation(frame)) return null;
            if (frame.FunctionName == "SHOW_ALLITEM")
                return frame is { SourceFile: "N01-1080.ir39", SourceLine: 222,
                    Choices: [{ Value: "999", Source: { Function: "SHOW_ALLITEM", File: "N01-1080.ir39", Line: 221 } } exit] }
                    && IsInventoryPacket(exit) && ScrollOptionAllowed(frame, exit) ? exit : null;
            var entries = frame.Choices.Where(c => c is
                { Value: "805", Source: { Function: "SHOW_USERCOM", File: "N01-1059.ir39", Line: 351 or 352 } } or
                { Value: "104", Source: { Function: "SHOW_SHOP", File: "N01-415.ir39", Line: 86 } }).Take(2).ToArray();
            return entries is [var entry] && frame.Choices.Count(c => c.Value == entry.Value) == 1 &&
                IsInventoryPacket(entry) && ScrollOptionAllowed(frame, entry) ? entry : null;
        }

        private static bool IsInventoryPacket(NativeChoice choice) =>
            NativeRegion.Resolve(choice.Source) is { Revision: "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f" };

        internal static bool InventoryPage(NativeFrame frame) =>
            frame.FunctionName == "SHOW_ALLITEM" && InventoryEdge(frame) is not null;

        private void OpenInventory()
        {
            // Same live wait, including branch, revision and button generation.
            // Never fall back to a previous report or to the raw notice text.
            if (!InventoryPage(_frame) || NextBridge.Latest is not { OwnedItems: { } items } live ||
                !live.SameInput(_frame))
            {
                OpenReport("物品", "当前无法读取物品数量。");
                return;
            }
            if (items.IsEmpty)
            {
                // A visible list entry contradicts an empty name/count join.
                bool printed = _owner._noticeLines.Values.Any(row => row.Site is
                    { Function: "LIST_ITEM", File: "N01-420.ir39", Line: 173 });
                OpenReport("物品", printed ? "当前无法读取物品数量。" : "当前没有持有的物品。");
                return;
            }

            _reportTitle.Text = $"物品 · {items.Length} 种";
            var body = _reportText;
            body.Clear();
            body.PushTable(2);
            body.SetTableColumnExpand(0, true, 4);
            body.SetTableColumnExpand(1, true, 1);
            var look = CurrentLook;
            void Cell(string value, bool header = false)
            {
                body.PushCell();
                body.SetCellPadding(new Rect2(12, 8, 12, 8));
                body.SetCellRowBackgroundColor(header ? look.ActiveSealBg : look.HoverBg,
                    header ? look.ActiveSealBg : Colors.Transparent);
                body.PushFontSize(header ? 18 : System.Math.Clamp(_type - 5, 18, 29));
                body.AddText(value);
                body.Pop();
                body.Pop();
            }
            Cell("物品名称", true);
            Cell("持有数量", true);
            foreach (var item in items)
            {
                Cell(item.Name);
                Cell(item.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            body.Pop();
            body.ScrollToLine(0);
            ShowLayer(_report);
        }

        private void BuildInventoryTabs()
        {
            Button Tab(string label, int x, int y, int width)
            {
                Button key = null!;
                key = AddButton(this, label, x, y, width, 40, () => {
                    var press = _inventoryPress;
                    _inventoryPress = null;
                    if (press is { } down && down.Key == key && ReferenceEquals(down.Frame, _frame) &&
                        key.IsVisibleInTree() && !key.Disabled && PlayerGestureEpoch() == down.Epoch)
                        SelectInventoryTab(label);
                }, 17);
                UiButtons.GuardPress(key, () => _inventoryPress = PlayerGestureEpoch() is long epoch
                        ? (_frame, key, epoch) : null,
                    () => { if (_inventoryPress?.Key == key) _inventoryPress = null; });
                key.MouseForcePassScrollEvents = false;
                key.AccessibilityName = label;
                key.Hide();
                _buttons.Add(key);
                return key;
            }
            _toolsKey = Tab("工具", 1640, 76, 126);
            _itemLookup = Tab("物品", 1772, 76, 132);
            _nav = At(_reading, new Control { Visible = false }, ActionStart + 16, 196, 473, 34);
            foreach (string name in new[] { "行动", "交流", "日常", "休憩", "移动" })
            {
                var tab = Tab(name, 95 * _categories.Count, 0, 89);
                tab.Reparent(_nav, false);
                tab.Size = new Vector2(89, 34);
                tab.Show();
                _categories.Add(tab);
                tab.GuiInput += e => {
                    int step = e switch
                    {
                        InputEventKey { Pressed: true, Keycode: Key.Left } => -1,
                        InputEventKey { Pressed: true, Keycode: Key.Right } => 1,
                        InputEventJoypadButton when e.IsActionPressed("ui_left") => -1,
                        InputEventJoypadButton when e.IsActionPressed("ui_right") => 1,
                        _ => 0
                    };
                    if (step == 0) return;
                    tab.AcceptEvent();
                    for (int next = _categories.IndexOf(tab) + step; (uint)next < (uint)_categories.Count; next += step)
                    {
                        if (_categories[next].Disabled) continue;
                        _categories[next].GrabFocus();
                        break;
                    }
                };
                tab.FocusEntered += () => SelectTabStop(tab);
            }
            _moveTab = _categories[^1];
            _inventoryStop = AddButton(this, "", 1640, 168, 264, 40, StopInventorySwitch, 17);
            _inventoryStop.Hide();
            _buttons.Add(_inventoryStop);
            GetWindow().FocusExited += StopInventorySwitch;
            VisibilityChanged += () => { if (!Visible) StopInventorySwitch(); };
        }

        private void AimInventoryTab(string target)
        {
            _inventoryDestination = target;
            _mode.Text = "正在切换 · " + target;
            _inventoryStop.Text = _inventoryStop.AccessibilityName = _mode.Text + "  ·  停止切换";
            _inventoryStop.Show();
        }

        private void StopInventorySwitch()
        {
            _inventoryStop.Hide();
            _inventoryPress = null;
            _inventoryDestination = null;
            if (_inventoryStep is not null) _mode.Text = "已停止后续切换，正在等当前一步完成";
        }

        public override void _Input(InputEvent input)
        {
            if (!IsVisibleInTree() || OutsideDialog || ScrollModal ||
                _answer.HasImeText() || DialogueInput.HasImeText() || !IsReadingPanelCancel(input) || input.IsEcho()) return;
            if (BackFromDirectory()) GetViewport().SetInputAsHandled();
        }

        private bool BackFromDirectory()
        {
            if (_inventoryDestination is not null) StopInventorySwitch();
            else if (_directoryView.IsVisibleInTree() && !_veil.Visible && !_intent.Visible && !_notice.Visible &&
                !_answer.HasFocus() && !_sendAnswer.HasFocus() && _owner.ScrollReady()) OpenList(false, "行动");
            else return false;
            return true;
        }

        private void SelectInventoryTab(string target)
        {
            if (!IsVisibleInTree() || !GetWindow().HasFocus() || OutsideDialog || ScrollModal || _question is not null) return;
            if (_inventoryStep is { } pending && ReferenceEquals(pending.Frame, _frame))
            {
                // Change only the local destination. The submitted step still owns this wait.
                AimInventoryTab(target);
                return;
            }
            _inventoryDestination = null;
            if (!_owner.ScrollReady()) return;
            if (target == "物品" && BrowsingItems)
            {
                OpenInventory();
                return;
            }
            if (!BrowsingItems && target != "物品")
            {
                if (target == "移动")
                {
                    if (_moveEntry is { } move && ReferenceEquals(move, MovementEntry()))
                    {
                        if (_veil.Visible) CloseOverlay();
                        _owner.DispatchScroll(_frame, move);
                    }
                    else ShowBetaMessage("当前无法移动，请选择其他行动。");
                }
                else if (target == "工具") OpenGroup("工具");
                else if (_training && _group == target && !_folded && !_veil.Visible)
                    _categories.First(key => key.Text == target).GrabFocus();
                else OpenList(false, target);
                return;
            }
            if (_inventoryEdge is not { } choice)
            {
                // Existing text search is local only. It cannot select a native inventory edge.
                ShowOptions("物品检索", "按当前文字检索，点选仅定位。", _options.Where(ItemText), locate: true);
                return;
            }
            if (!ReferenceEquals(choice, InventoryEdge(_frame))) return;
            if (_veil.Visible) CloseOverlay();
            _owner.DispatchScroll(_frame, choice);
            if (_submittedChoice is not { } sent || !ReferenceEquals(sent.Frame, _frame) ||
                !ReferenceEquals(sent.Command, choice)) return;
            _inventoryStep = (_frame, choice);
            AimInventoryTab(target);
            if (PaperMenu)
            {
                _inventoryTools = _toolsKey.Visible;
                _inventoryMove = _moveEntry is not null;
                if (_training) _nav.Show();
            }
        }

        private void SyncInventoryTabs()
        {
            _itemLookup.Visible = _inventoryEdge is not null || _training && _options.Any(ItemText);
            _itemLookup.Text = _itemLookup.AccessibilityName = BrowsingItems ? "物品 · 当前" :
                _inventoryEdge is not null ? "物品" : "物品检索";
            bool fromActions = BrowsingItems && _inventoryCaller == "SHOW_USERCOM";
            _nav.Position = new Vector2(ActionStart + 16, fromActions ? 238 : 196);
            _nav.Visible = _training && !_folded || fromActions;
            if (fromActions)
            {
                _allActions.Hide();
                _hint.Hide();
                _moveTab.Disabled = !_inventoryMove;
                _moveTab.TooltipText = "返回行动后查看可用移动入口";
                SelectTabStop(_categories[0]);
            }
            if (!BrowsingItems) return;
            _toolsKey.Visible = _inventoryTools && (fromActions || _inventoryCaller == "SHOW_SHOP");
            _allActions.Text = _allActions.AccessibilityName = fromActions ? "行动" :
                _inventoryCaller == "SHOW_SHOP" ? "起床菜单" : "返回";
            _answerToggle.Hide();
            _mode.Text = "浏览物品";
            _hint.Text = "点选要切换的页面";
            _noticeTween?.Kill();
            _confirm.Hide();
        }

        private void BindInventory(NativeFrame next)
        {
            _inventoryStop.Hide();
            _inventoryEdge = InventoryEdge(next);
            var caller = _inventoryCaller;
            _inventoryCaller = null;
            _inventoryPress = null;
            string? target = _inventoryDestination;
            _inventoryDestination = null;
            if (_inventoryStep is not { } step)
            {
                // A manually opened list is readable without guessing who called it.
                if (BrowsingItems) ShowInventoryAfterBind(next, "物品");
                return;
            }
            var before = step.Frame;
            _inventoryStep = null;
            // ObserveChoice has already reported a rejected, unconfirmed or repeated wait.
            if (next.SessionId != before.SessionId || next.LoadEpoch != before.LoadEpoch ||
                next.ContentEpoch != before.ContentEpoch || next.RequestId == before.RequestId ||
                next.Receipt is not { Origin: "external", IntentId: not null, Outcome: "handled", Progress: "next-wait" } r ||
                r.SessionId != before.SessionId || r.RequestId != before.RequestId || r.Revision != before.Revision ||
                r.DecisionId != before.DecisionId || r.Value != step.Choice.Value || r.ObservedRevision != next.Revision ||
                r.FollowingRequestId != next.RequestId ||
                r.SubmittedAt != new NativeSource(before.SourceFile, before.SourceLine, before.FunctionName)) return;

            bool entering = step.Choice.Source!.Function != "SHOW_ALLITEM";
            if (entering && BrowsingItems) _inventoryCaller = step.Choice.Source.Function;
            if (target is null || IsNativeConfirmation(next)) return;
            if (entering != BrowsingItems || !entering && (caller is null
                ? target != "返回" : _inventoryEdge?.Source?.Function != caller))
            {
                ShowBetaMessage("未到达目标页，请查看当前选项。");
                return;
            }
            if (target != "返回" && (entering || target != "行动")) ShowInventoryAfterBind(next, target);
        }

        // Present must finish rebuilding the live rows and restoring focus first.
        private void ShowInventoryAfterBind(NativeFrame next, string target)
        {
            _inventoryDestination = target;
            Callable.From(() => {
                if (!ReferenceEquals(next, _frame) || _inventoryDestination != target || _inventoryStep is not null) return;
                _inventoryDestination = null;
                SelectInventoryTab(target);
            }).CallDeferred();
        }
    }
}
