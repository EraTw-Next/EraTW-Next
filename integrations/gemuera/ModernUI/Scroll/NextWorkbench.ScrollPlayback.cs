#nullable enable
using System.Collections.Generic;
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private Button _auto = null!, _intentKey = null!, _showText = null!;
        private Control _reading = null!;
        private ColorRect _scrimRect = null!;
        private Panel _intent = null!;
        private float _letters, _rest;
        private int _rate = 36;
        private bool OutsideDialog => _owner.ReadingHistory || _owner.EditingPalette || _owner.MediaPanelOpen ||
            _owner._checkpointPanel.Visible || _owner._checkpointAction is { IsCompleted: false } ||
            _owner._playerInfo.Dialog.Visible || _owner._targetInfo.Dialog.Visible;
        internal bool BetaBlocked => _veil.Visible || ReadingInputBlocked;
        private bool ScrollModal => _veil.Visible && _settings.Visible && _settingIndex >= 4;
        private bool ReadingInputBlocked => ReadingNavigationBlocked || _displayPaused && _displayWait.HasValue;
        private bool ReadingNavigationBlocked => OutsideDialog || ScrollModal || _question is not null || _readingNotice || _intent.Visible ||
            _notice.Visible ||
            _answer.HasFocus() || DialogueInput.HasFocus() || _answer.HasImeText() || DialogueInput.HasImeText();
        internal bool BetaAutoEnabled { get; private set; }
        internal bool BetaAutoPaused => BetaBlocked || !_owner.ScrollReady() || !_reading.Visible;

        private void BuildPlayback()
        {
            _reading = At(this, new Control { Name = "BetaReading", MouseFilter = MouseFilterEnum.Ignore }, 0, 786, 1920, 294);
            _scrimRect = At(_reading, new ColorRect { Name = "BetaScrim", MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 294);
            _scrimRect.Material = new ShaderMaterial { Shader = FactionChrome.ScrimShader };
            Paper = At(_reading, new ScrollPaper(), 0, 0, 1920, 294);
            // 为左侧家纹圆形徽章留出 34px 空间
            Speaker = AddLabel(_reading, "", 256, -35, 178, 34, 20, _inkLabels);
            Speaker.AddThemeFontOverride("font", _bold);
            _historyKey = KeyButton(_reading, "回顾", 1366, -36, 67, 36, History);
            _historyKey.AccessibilityName = "历史";
            _auto = KeyButton(_reading, "自动", 1435, -36, 67, 36, () => {
                BetaAutoEnabled = !BetaAutoEnabled;
                _rest = 0;
                GrabFocus();
                Refresh();
            });
            _auto.Name = "BetaAuto";
            _auto.TooltipText = "自动滚读本页正文。纯系统播报会独立继续。";
            GetWindow().FocusExited += PauseDisplay;
            _revealText = KeyButton(_reading, "快进", 1504, -36, 67, 36, () => {
                if (_temporarySketch.HasValue) { StopVector(); return; }
                RevealPassage();
                GrabFocus();
            });
            _hideTextKey = KeyButton(_reading, "隐藏", 1573, -36, 67, 36, () => SetReadingVisible(false));
            _showText = KeyButton(this, "显示正文", 1580, 932, 127, 40, () => SetReadingVisible(true));
            _showText.Hide();
            _intentKey = KeyButton(this, "意图", 599, 1024, 66, 36, () => ToggleIntent(!_intent.Visible));
            _intent = CreateChrome(this, 1236, 664, 668, 66, out _, false);
            _intent.Name = "BetaIntent";
            _intent.Hide();
        }

        private void SetReadingVisible(bool visible)
        {
            _reading.Visible = visible;
            if (_training) _allActions.Visible = visible;
            _showText.Visible = !visible;
            _audioKey.Visible = visible;
            CancelGesture();
            GrabFocus();
        }

        private void ToggleIntent(bool open, bool restoreFocus = true)
        {
            if (open && (_frame.TimeoutMs > 0 || IsNativeConfirmation(_frame))) return;
            if (open && AtlasMenu(_frame)) { OpenAtlas(); return; }
            CancelGesture();
            _intent.Visible = open;
            SyncSideDimming();
            if (open)
            {
                bool share = _aiEnabled && _aiShare && !_veil.Visible;
                _dialogueRecipient = share ? VisibleAiActor() : null;
                if (DialogueInput.Text.Length == 0) _draftAudience = DialogueAudience();
                _recipientName.Visible = share;
                _recipientName.Text = _dialogueRecipient?.Name ?? "仅本地";
                DialogueInput.Position = new Vector2(share ? 162 : 12, 12);
                DialogueInput.Size = new Vector2(share ? 262 : 412, 42);
                DialogueSend.Text = _dialogueRecipient is null ? "发送" : "发 AI";
                DialogueSend.AccessibilityName = DialogueSend.TooltipText = _dialogueRecipient is null
                    ? "仅本地发言" : "发给 AI · 对话人物 " + _dialogueRecipient.Name + (_aiCarry ? " · 附带本地记忆" : "");
                DialogueInput.AccessibilityName = DialogueSend.AccessibilityName + " · /指令离线检索";
                DialogueInput.PlaceholderText = _dialogueRecipient is null ? "自由发言（本地） · /编号或名称查行动" : "发给 AI · /指令仍离线";
                DialogueInput.GrabFocus();
            }
            else if (restoreFocus && IsVisibleInTree()) GrabFocus();
        }

        private IEnumerable<Button> QuestionNavigation()
        {
            if (_question is not { TimeoutMs: <= 0 }) yield break;
            foreach (var key in new[] { _hudSettings, _hudAuthor, _hudSystem, _hudPrivacy })
                if (!key.Disabled && key.IsVisibleInTree() && key.FocusMode == FocusModeEnum.All) yield return key;
        }

        private bool RevealPassage()
        {
            if (Passage.VisibleCharacters < 0) return false;
            Passage.VisibleCharacters = -1;
            _rest = 0;
            return true;
        }

        // The reviewed PRINTFORMW belongs to this packet only. Neither its text nor
        // another edition's source positions identify a safe continuation.
        private const string DicePack = "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";
        private (NativeFrame Frame, NativeInputAccess? Access, NativeDisplayContinuation.Step? Review, ulong? ShownAt)? _displayWait;
        private NativeDisplayContinuation.Step? _sentDisplay;
        private NativeFrame? _drawnDisplay;
        // Multiple sealed WAITs may belong to the same invocation.
        private (Guid Session, long Load, long Content, long Request)? _playedReport;
        private bool _displayPaused;

        // Keep the historical question latch. Only this already-reviewed
        // battle request may pass it, never the next unclassified page.
        private bool QuestionBlocksDisplay => _noticeAsked &&
            !(_displayWait?.Review is { Phase: NativeDisplayContinuation.Report.Battle } page &&
              ReferenceEquals(page.Frame, _noticeFrame) && !IsNativeConfirmation(page.Frame));

        private void PauseDisplay()
        {
            if (_displayWait is null || _displayPaused) return;
            _displayPaused = true;
            _resumeNotice.Visible = _question is null && !QuestionBlocksDisplay;
        }

        private static bool SafeDisplayWait(NativeFrame frame) => frame is
            { Ended: false, Error: null, TrialScrollInput: true, RequestId: >= 0, DecisionId.Length: > 0,
              InputType: "EnterKey" or "AnyKey", TimeoutMs: <= 0, AuthorShowsTimer: false,
              Choices: { IsDefault: false, IsEmpty: true }, Region: { Status: "observed", ProfileId: "n01-tw-a-4910" } };

        private static NativeInputAccess? DisplayControl(NativeFrame frame) =>
            NextBridge.Observe() is { InputControl: { Owner: "player", Permit: null, Pending: false } access } live &&
            SameBetaWait(frame, live) && SafeDisplayWait(live) && live.ButtonGeneration == frame.ButtonGeneration &&
            live.InputType == frame.InputType && live.TimeoutMs == frame.TimeoutMs ? access : null;

        private void BindDisplayWait(NativeFrame next)
        {
            _displayWait = null;
            _drawnDisplay = null;
            _displayPaused = false;
            // A matched successor merely permits an independent review.
            // An unexpected transition, retry or rejection stops this chain.
            if (_sentDisplay is { } sentStep && (_owner._displayEvidenceState is not { } state ||
                !ReferenceEquals(state.State, next) || !ReferenceEquals(sentStep.Frame, _frame) ||
                !NativeDisplayContinuation.Consumed(sentStep, state))) return;
            if (!SafeDisplayWait(next) || _frame is not { } prior ||
                _owner._reviewedDisplayStep is not { } review || !ReferenceEquals(review.Frame, next)) return;
            // The timer may finish before its first draw. Check only the
            // original local submission against its actual immediate receipt.
            var submittedAt = review.PauseOrigin ?? prior;
            var acceptedAt = review.PauseOrigin is null ? next : review.Previous;
            if (review.PauseOrigin is not null && !ReferenceEquals(prior, submittedAt) &&
                !ReferenceEquals(prior, acceptedAt)) return;
            if (review.PauseOrigin is null && !ReferenceEquals(review.Previous, prior) ||
                submittedAt.SessionId != next.SessionId || submittedAt.LoadEpoch != next.LoadEpoch ||
                submittedAt.ContentEpoch != next.ContentEpoch || submittedAt.RequestId == next.RequestId ||
                acceptedAt.Receipt is not { Outcome: "handled", Progress: "next-wait", Value: not null } receipt ||
                !ReceiptBinds(receipt, submittedAt, acceptedAt) || _submittedChoice is { } sent && sent.Value != receipt.Value ||
                _owner._submittedRevision != submittedAt.Revision || submittedAt.InputActor.Kind != "player" ||
                receipt.IntentId == submittedAt.Receipt?.IntentId) return;
            // The original display mutation interval was verified separately.
            // Its visible projection must agree, including the actual meter.
            if (review.Phase == NativeDisplayContinuation.Report.StatusHandoff)
            {
                // Decoration-only rows can disappear from the UI. If both
                // callbacks remain visible, verify their actual render order.
                if (review.ParentForSuccessor != _owner._waitExecution || !_owner._noticeSystemPage &&
                    (!_owner._returnsWithOutput || review.OutputOwner != _owner._firstNoticeExecution)) return;
            }
            else if (review.Phase == NativeDisplayContinuation.Report.Settlement)
            {
                if (!_owner._returnsWithOutput || review.OutputOwner != _owner._firstNoticeExecution) return;
            }
            else if (!_owner._noticeSystemPage || review.Phase != NativeDisplayContinuation.Report.None &&
                review.ParentForSuccessor != _owner._waitExecution) return;
            bool openingRoll = review.Phase == NativeDisplayContinuation.Report.Dice && review.EchoSequence >= 0;
            if (openingRoll && _question is not null) return;
            bool battleAnswer = review.Phase == NativeDisplayContinuation.Report.Battle && review.EchoSequence >= 0;
            if (battleAnswer && !ReferenceEquals(prior, _question)) return;
            if ((review.Phase == NativeDisplayContinuation.Report.StageEntry || openingRoll || battleAnswer) &&
                (!ReferenceEquals(prior, _question) && (_question is not null || !Menu || !DedicatedMenu(prior) ||
                     AtlasMenu(prior)) || _owner._answeredSequence != review.EchoSequence ||
                 _submittedChoice is not { Command: { } selected } answer || !ReferenceEquals(answer.Frame, prior) ||
                 selected.Value != receipt.Value || !prior.Choices.Any(c => ReferenceEquals(c, selected)))) return;
            if (review.Phase == NativeDisplayContinuation.Report.Skill && _owner._pageBars.Count == 0) return;
            if (review.Phase == NativeDisplayContinuation.Report.Result)
            {
                // Either the originating local choice, or a later reviewed
                // page of that same, already bound command. Never re-use a
                // retained Region.Action on its own.
                if (next.Region?.Action is not { } command) return;
                if (command.RequestId == prior.RequestId)
                {
                    if (_submittedChoice is not { } choice || !ReferenceEquals(choice.Frame, prior) ||
                        choice.Value != receipt.Value) return;
                    if (choice.Command is not { Source.Function: "SHOW_USERCOM" } submitted ||
                        !prior.Choices.Any(c => ReferenceEquals(c, submitted)) || submitted.Value != receipt.Value) return;
                }
                else if (_noticeAction != command.RequestId || receipt.Value != "") return;
            }
            // A journal frame can precede publication of the idle mailbox.
            // Keep the reviewed identity, never an unverified submission ticket.
            NativeInputAccess? access = null;
            if (NextBridge.Observe() is { } live && SameBetaWait(next, live))
            {
                if (live.InputControl is not { Owner: "player", Permit: null } current) return;
                access = current with { Pending = false };
            }
            _displayWait = (next, access, review, null);
        }

        private void TickDisplayWait()
        {
            if (_displayWait is not { } pending) return;
            var frame = pending.Frame;
            if (!ReferenceEquals(frame, _frame) || !ReferenceEquals(frame, _owner._shown) ||
                _restoredNotice || _question is not null || QuestionBlocksDisplay || Menu || _submittedChoice is not null ||
                _original.Length != 0 || Speaker.Text.Length != 0 || _localWords.Length != 0 ||
                DialogueInput.Text.Length != 0 || string.IsNullOrWhiteSpace(_owner._scrollNotice))
            {
                _displayWait = null;
                _resumeNotice.Hide();
                return;
            }
            if (!GetWindow().HasFocus()) { PauseDisplay(); return; }
            if (_notice.Visible || OutsideDialog || _veil.Visible || _intent.Visible ||
                _readingNotice || _answer.HasFocus() || DialogueInput.HasFocus() || _armed is not null ||
                Passage.GetSelectedText().Length != 0 || !_reading.Visible)
                PauseDisplay();
            if (!ReferenceEquals(_noticeFrame, frame) || !_hasNoticePage || _segmentText != _liveNotice ||
                !ReferenceEquals(_drawnDisplay, frame) || !_systemBody.IsVisibleInTree() ||
                _noticePhase != "hold" || _noticeSealed ||
                _owner._cursor != _owner._scrollThrough || _owner._stream?.Count != _owner._cursor) return;
            var live = NextBridge.Observe();
            if (live is null || pending.Access is null && live.SessionId == frame.SessionId &&
                live.LoadEpoch == frame.LoadEpoch && live.ContentEpoch == frame.ContentEpoch &&
                live.RequestId < frame.RequestId) return;
            if (!frame.SameInput(live) || live.Primitive is not null || live.ButtonSurface is not null ||
                !SafeDisplayWait(live) || live.InputControl is not { Owner: "player", Permit: null } access ||
                pending.Access is { } held && (access with { Pending = false }) != held)
            {
                _displayWait = null;
                _resumeNotice.Hide();
                return;
            }
            if (access.Pending || _displayPaused || !_owner.ScrollReady())
            {
                if (pending.Access is null || pending.ShownAt.HasValue)
                    _displayWait = (frame, access with { Pending = false }, pending.Review, null);
                return;
            }
            ulong tick = Engine.GetProcessFrames();
            if (pending.ShownAt is not { } shown)
            {
                _displayWait = (frame, access, pending.Review, tick);
                return;
            }
            if (tick == shown || DisplayControl(frame) != access) return;
            _displayWait = null;
            if (SubmitChoice(frame, ""))
            {
                _sentDisplay = pending.Review;
                if (pending.Review is { Phase: not NativeDisplayContinuation.Report.None })
                    _playedReport = (frame.SessionId, frame.LoadEpoch, frame.ContentEpoch, frame.RequestId);
            }
        }

        private void TickReading(float dt)
        {
            ObserveHistoryTurn();
            if (_question is { TimeoutMs: > 0 } prompt && _submittedChoice is null &&
                NextBridge.RemainingMs(prompt) is long remaining)
            {
                if (_timerLabel.Visible)
                {
                    string text = $"剩余 {Math.Ceiling(remaining / 100d) / 10:0.0} 秒";
                    if (_timerLabel.Text != text) _timerLabel.Text = text;
                }
                if (remaining == 0 && _answer.Editable)
                {
                    CancelAnswerPress();
                    _answer.Editable = false;
                    foreach (var button in _answerKeys) button.Disabled = true;
                    _sendAnswer.Disabled = true;
                }
            }
            TickNotice(dt);
            if (_owner._shortcuts.Covered || _owner.Accelerating)
            {
                PauseDisplay();
                if (!_owner._shortcuts.Covered && _reading.Visible && _question == null &&
                    !_intent.Visible && !_veil.Visible && !_notice.Visible) RevealPassage();
                return;
            }
            TickDisplayWait();
            if (BetaAutoPaused) return;
            if (Passage.VisibleCharacters >= 0)
            {
                _letters += dt * _rate;
                if (_rate == 0 || _letters >= Passage.GetTotalCharacterCount()) RevealPassage();
                else Passage.VisibleCharacters = (int)_letters;
                return;
            }
            if (!BetaAutoEnabled || Menu || _localWords.Length != 0 || Passage.GetSelectedText().Length > 0) return;
            _rest += dt;
            if (_rest < 1.2f) return;
            var bar = Passage.GetVScrollBar();
            if (bar.Value + bar.Page < bar.MaxValue) bar.Value += dt * _autoPace;
        }

        internal bool RouteBetaInput(InputEvent input)
        {
            // FocusEntered runs before ButtonDown. Identify the event that
            // moved focus even when the global mouse snapshot is already up.
            _answerPointerDown = input is InputEventMouseButton { Pressed: true } press ? press.ButtonIndex : null;
            if (input is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true } or
                InputEventJoypadButton { Pressed: true })
                PauseDisplay();
            if (!IsVisibleInTree() || OutsideDialog) return false;
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true } &&
                HomeMenu(_frame) && _atlas.IsVisibleInTree()) return true;
            if (input is InputEventKey reportKey && RouteReportKey(reportKey)) return true;
            // A timed question can remain visible across transport requests.
            // Only its search shortcut may browse before the next UI bind.
            bool browse = _question is { TimeoutMs: > 0 } &&
                input is InputEventKey { CtrlPressed: true, Keycode: Key.F, ShiftPressed: false };
            if (!browse && !_owner.ScrollReady()) return false;
            var focus = GetViewport().GuiGetFocusOwner();
            if (RouteModernHud(input, focus)) return true;
            if (browse) return false;
            if (!_veil.Visible && !ReadingNavigationBlocked && focus is Button tool &&
                _playbackKeys.Contains(tool) && _owner._shortcuts.RouteLocalButton(input, tool)) return true;
            if (focus is not null && _settings.IsVisibleInTree() && _settings.IsAncestorOf(focus) && input is InputEventKey shortcut)
            {
                if (focus is LineEdit editor &&
                    (editor.HasImeText() || shortcut.Keycode is not (Key.Tab or Key.Escape))) return false;
                if (shortcut.CtrlPressed && shortcut.Keycode is Key.Left or Key.Right)
                {
                    if (shortcut.Pressed && !shortcut.Echo) SelectSettingsPage(_settingIndex + (shortcut.Keycode == Key.Left ? -1 : 1));
                    return true;
                }
            }
            bool cancel = IsReadingPanelCancel(input) || _useRightClick &&
                input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } &&
                (!_veil.Visible || GetViewport().GuiGetHoveredControl() is { } hit && _veil.IsAncestorOf(hit));
            if (cancel && !input.IsEcho())
            {
                if (_answer.HasImeText() || DialogueInput.HasImeText()) return false;
                if (_questPage.IsVisibleInTree()) SetQuestPage(false);
                else if (_veil.Visible) { if (!BackFromReport()) CloseOverlay(input is InputEventKey { Keycode: Key.Escape }); }
                else if (_intent.Visible) ToggleIntent(false);
                else if (_manualAnswerExpanded && _answerToggle.IsVisibleInTree() &&
                    (focus == _answer || focus == _sendAnswer)) SetLookup(false);
                else if (!_reading.Visible) SetReadingVisible(true);
                else if (_notice.Visible) { _notice.Hide(); FocusWait(); }
                else if (_readingNotice) ReadNotice(false);
                else return BackFromDirectory();
                return true;
            }
            if (input is not InputEventKey key) return false;
            if (_answer.HasFocus() && _answer.HasImeText()) return false;
            if (_question is not null && !_veil.Visible && key.Keycode == Key.Tab && !key.CtrlPressed && !key.AltPressed)
            {
                if (key.Pressed && !key.Echo)
                {
                    CancelAnswerPress();
                    Control[] editor = FreeAnswer(_question) ? [_answer, _sendAnswer] : [];
                    int count = _question.Choices.Length;
                    // Page turns deliberately focus the heading. Enter the visible
                    // group from there, then resume native order across groups.
                    if (focus == _confirmTitle && !key.ShiftPressed && count > _answerCapacity)
                    {
                        for (int i = _answerStart; i < _confirmButtons.End; i++)
                        {
                            if (_confirmButtons[i].Disabled) continue;
                            _confirmButtons[i].GrabFocus();
                            return true;
                        }
                        (editor.FirstOrDefault() ?? _confirmBody).GrabFocus();
                        return true;
                    }
                    Control[] order = [_confirmTitle, .. _answerKeys.Take(count).Where(b => !b.Disabled),
                        .. editor, _confirmBody, .. new[] { _latestNotice }.Where(b => b.Visible),
                        .. _answerKeys.Skip(count).Where(b => b != _sendAnswer && !b.Disabled), .. QuestionNavigation()];
                    int at = System.Array.IndexOf(order, focus);
                    order[(Math.Max(0, at) + (key.ShiftPressed ? order.Length - 1 : 1)) % order.Length].GrabFocus();
                }
                return true;
            }
            if (_useTab && key.Keycode == Key.Tab && !key.CtrlPressed && !key.AltPressed && !key.ShiftPressed &&
                !_veil.Visible && (focus is null || focus == this))
            {
                // Let Godot continue Tab / Shift+Tab from the profile keys.
                var focused = GetViewport().GuiGetFocusOwner();
                if (focused == _playerKey || focused == _actorKey) return false;
                if (key.Pressed && !key.Echo && !_answer.HasImeText() && !DialogueInput.HasImeText()) ToggleIntent(!_intent.Visible);
                return true;
            }
            if (ScrollModal && key.Keycode == Key.Tab && focus is not null && _veil.IsAncestorOf(focus))
            {
                if (key.Pressed && !key.Echo)
                {
                    var next = key.ShiftPressed ? focus.FindPrevValidFocus() : focus.FindNextValidFocus();
                    if (next is not null && _veil.IsAncestorOf(next)) next.GrabFocus();
                    else FocusOverlay(key.ShiftPressed);
                }
                return true;
            }
            if (key.Keycode is not (Key.Enter or Key.KpEnter or Key.Space)) return false;
            if (_answer.HasFocus() || DialogueInput.HasFocus())
            {
                if (_answer.HasFocus() && key.Keycode != Key.Space && !_answer.HasImeText())
                {
                    LookupKey(key);
                    return true;
                }
                CancelGesture();
                return false;
            }
            if (_question is not null && !_veil.Visible)
                return focus is not Button { Disabled: false } answer ||
                    answer != _latestNotice && !_confirmButtons.Contains(answer) && !QuestionNavigation().Contains(answer) &&
                    !(answer == _sendAnswer && _answerRow.IsVisibleInTree() && FreeAnswer(_question));
            if (_veil.Visible || !_reading.Visible)
            {
                // Keep both halves of Enter on the same button, including manual answers.
                if (_veil.IsVisibleInTree() && focus is Button { Disabled: false } button &&
                    IsAncestorOf(button) && button.IsVisibleInTree()) return false;
                CancelGesture();
                return true;
            }
            // Only the visible intent controls own their activation keys.
            // Leave presses outside the panel blocked while composing.
            return _intent.Visible && !(focus is Button { Disabled: false } action &&
                action.IsVisibleInTree() && _intent.IsAncestorOf(action));
        }
    }
}
