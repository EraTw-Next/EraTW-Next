#nullable enable
using System;
using System.Linq;
using System.Text;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private Label _hint = null!, _mode = null!, _answerLabel = null!;
        private LineEdit _answer = null!, DialogueInput = null!;
        private RegionPerson? _dialogueRecipient;
        private sealed record Audience(RegionPerson Actor, long Connection, bool IncludeMemory, bool Full);
        private Audience? _draftAudience;

        private Audience? DialogueAudience() =>
            _aiEnabled && _aiShare && !_veil.Visible && _dialogueRecipient is { } actor && actor == VisibleAiActor()
                ? new(actor, _connectionVersion, _aiCarry, _sendFull) : null;
        private Label _recipientName = null!;
        private Button _sendAnswer = null!, DialogueSend = null!, _commandSearch = null!, _returnStory = null!, _answerToggle = null!;
        private bool _manualAnswerExpanded;
        private (Key Key, NativeFrame Frame, string Query)? _lookupPress;
        private string _original = "", _localWords = "", _storyMode = "", _storyHint = "";
        private readonly record struct PagePress(Control Surface, NativeFrame Frame,
            Key? Key = null, (int Device, JoyButton Button)? Pad = null, Vector2 Origin = default, long? Epoch = null);
        private PagePress? _armed;
        private float _wheelTravel;
        private (NativeFrame Frame, string Text)? _answerPress;
        private Control _answerRow = null!;
        private NativeInputAccess? _pressedAccess;
        private bool _answeredPrompt;
        private const float PageDragThreshold = 7;

        private void BuildReading()
        {
            BuildPlayback();
            Passage = ScrollBody(_reading, 211, 30, 1498, 194);
            Passage.Name = "BetaPassage";
            Passage.FocusMode = FocusModeEnum.All;
            Passage.AccessibilityName = "当前对白";
            Passage.AddThemeFontOverride("normal_font", _song);
            Passage.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, .82f));
            Passage.AddThemeConstantOverride("shadow_offset_x", 1);
            Passage.AddThemeConstantOverride("shadow_offset_y", 1);
            Passage.FocusExited += CancelPagePress;
            FocusExited += CancelPagePress;
            Passage.GuiInput += e => {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.WheelDown or MouseButton.WheelUp }
                    or InputEventKey or InputEventJoypadButton or InputEventMouseMotion) RoutePage(e, Passage);
            };
            _mode = AddLabel(_reading, "", 618, 238, 448, 36, 17, _accentLabels, true);
            _hint = AddLabel(_reading, "", 1230, 238, 479, 36, 17, _mutedLabels, true, HorizontalAlignment.Right);
            _answerRow = At(_reading, new Control { MouseForcePassScrollEvents = false }, 211, 178, 991, 42);
            _answerLabel = AddLabel(_answerRow, "", 0, 0, 96, 42, 17, _accentLabels, true);
            _answer = At(_answerRow, new LineEdit { Name = "ScrollInput", ClearButtonEnabled = true,
                MouseForcePassScrollEvents = false }, 104, 0, 744, 42);
            _sendAnswer = KeyButton(_answerRow, "提交", 860, 0, 124, 42, SendAnswer, 19);
            UiButtons.GuardPress(_sendAnswer, () => {
                CancelAnswerPress();
                if (_answer.HasImeText() || !_answerRow.IsVisibleInTree()) return;
                _answerPress = (_frame, _answer.Text);
                _pressedAccess = AnswerAccess(_frame);
            }, () => { if (_answerPress.HasValue) CancelAnswerPress(); });
            _answerToggle = KeyButton(this, "查找", 491, 1024, 76, 36,
                () => SetLookup(!_manualAnswerExpanded));
            _answerToggle.Name = "BetaAnswerToggle";
            _answerToggle.TooltipText = "Ctrl+F 查找名称或编号，回车只定位";
            _answer.FocusExited += () => _lookupPress = null;
            _answer.TextChanged += _ => {
                _lookupPress = null;
                if (_answerPress.HasValue) CancelAnswerPress();
            };
            _answerToggle.Hide();

            DialogueInput = At(_intent, new LineEdit { Name = "DialogueInput", ClearButtonEnabled = true,
                PlaceholderText = "自由发言（本地） · /编号或名称查行动", AccessibilityName = "本地发言与离线指令检索",
                MouseForcePassScrollEvents = false }, 12, 12, 412, 42);
            _recipientName = AddLabel(_intent, "", 12, 12, 146, 42, 17, _accentLabels);
            DialogueInput.TextSubmitted += _ => SendDialogue(false);
            DialogueSend = KeyButton(_intent, "发送", 430, 12, 68, 42, () => SendDialogue(false));
            DialogueSend.Name = "DialogueSend";
            _commandSearch = KeyButton(_intent, "找行动", 504, 12, 84, 42, () => SendDialogue(true));
            _commandSearch.TooltipText = "离线检索当前行动，点选结果仅定位。";
            KeyButton(_intent, "折叠", 594, 12, 62, 42, () => ToggleIntent(false));
            _returnStory = KeyButton(_reading, "返回剧情", 1078, 238, 106, 36, ShowOriginal);
            foreach (var input in new[] { _answer, DialogueInput })
            {
                input.AddThemeFontOverride("font", _song);
                input.AddThemeFontSizeOverride("font_size", 18);
                input.FocusEntered += () => { CancelGesture(); SyncSideDimming(); };
                input.FocusExited += SyncSideDimming;
                input.GuiInput += e => {
                    if (e is not InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } || _veil.Visible) return;
                    if (input.HasImeText()) input.CancelIme();
                    else if (input == _answer && _question is not null) _confirmTitle.GrabFocus();
                    else GrabFocus();
                    input.AcceptEvent();
                };
            }
        }

        private static string AnswerHint(NativeFrame frame) => AnswerEntry(frame)?.OneInput == true
            ? frame.InputType == "IntValue" ? "请输入一位数字" : "请输入一个字符"
            : frame.InputType switch {
            "IntValue" => "请输入整数",
            "StrValue" => "请输入文字",
            _ => "请输入答案"
        };

        private void SetLookup(bool open)
        {
            if (!_answerToggle.IsVisibleInTree() || _question != null || _veil.Visible || _intent.Visible ||
                !_owner.ScrollReady() || _answer.HasImeText()) return;
            CancelGesture();
            if (open && !_reading.Visible) SetReadingVisible(true);
            _manualAnswerExpanded = open;
            SyncAnswerBarVisibility();
            Refresh();
            if (open && _answer.IsVisibleInTree()) _answer.GrabFocus();
            else _answerToggle.GrabFocus();
        }

        private void SyncAnswerBarVisibility()
        {
            bool free = FreeAnswer(_frame);
            bool interaction = ReferenceEquals(_owner._characterPrompt, _frame) && IsNativeConfirmation(_frame);
            bool lookup = Menu && _options.Count > 0 && !AtlasMenu(_frame) && !BrowsingItems &&
                !IsNativeConfirmation(_frame) && !_frame.AtBuiltInTitle;
            _answerToggle.Visible = lookup;
            _answerToggle.Text = _answerToggle.AccessibilityName = _manualAnswerExpanded ? "收起" : "查找";
            var host = free ? _answers : _reading;
            if (_answerRow.GetParent() != host) _answerRow.Reparent(host, false);
            _answerRow.Position = free ? new Vector2(0, _frame.ButtonSurface?.BlankButtons > 0 ? 48 : 2) :
                new Vector2(211, 178);
            int width = free ? interaction ? 473 : 732 : 991;
            _answerRow.Size = new Vector2(width, 42);
            _answer.Size = new Vector2(width - (free ? 240 : 247), 42);
            _sendAnswer.Position = new Vector2(width - (free ? 124 : 131), 0);
            _sendAnswer.Text = _sendAnswer.AccessibilityName = free ? "提交" : "定位选项";
            _answerLabel.Text = free ? "回答" : "查找";
            _answer.PlaceholderText = _answer.AccessibilityName = free ? AnswerHint(_frame) : "输入名称或编号定位选项";
            _answerRow.Visible = free || lookup && _manualAnswerExpanded;
            bool inline = interaction || PaperMenu && !_folded;
            _hint.Visible = !inline;
            Passage.Size = new Vector2(inline ? ActionStart - 211 - 18 : 1498, !free && _answerRow.Visible ? 132 : 194);
        }

        private void CancelAnswerPress()
        {
            _pressedAnswer = null;
            _answerPress = null;
            _lookupPress = null;
            _padPress = null;
            _pressedAccess = null;
        }

        private NativeInputAccess? AnswerAccess(NativeFrame frame) =>
            GetWindow().HasFocus() && ReferenceEquals(frame, _frame) && _owner.ScrollReady() &&
            !OutsideDialog && !ScrollModal && _submittedChoice is null &&
            NextBridge.Observe() is { InputControl: { Owner: "player", Permit: null, Pending: false } access } live &&
            SameBetaWait(frame, live) && live.ButtonGeneration == frame.ButtonGeneration &&
            live.InputType == frame.InputType ? access : null;

        // Move focus only on release. Holding Enter must not activate
        // the newly focused card, even when the query is a native value.
        private void LookupKey(InputEventKey key)
        {
            if (key.Echo) return;
            var held = _lookupPress;
            CancelGesture();
            if (key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed ||
                !_manualAnswerExpanded || !_answer.IsVisibleInTree() || _question != null ||
                FreeAnswer(_frame) || AnswerAccess(_frame) == null) return;
            if (key.Pressed) _lookupPress = (key.Keycode, _frame, _answer.Text);
            else if (held is { } press && press.Key == key.Keycode &&
                ReferenceEquals(press.Frame, _frame) && press.Query == _answer.Text)
                LocateQuery(_frame, press.Query);
        }

        private void LocateQuery(NativeFrame frame, string value)
        {
            // Lookup never calls Submit, even when the query is an exact input value.
            if (IsNativeConfirmation(frame) || !_answerToggle.Visible) return;
            string query = value.Trim();
            if (query.Length == 0) { _answer.GrabFocus(); return; }
            var matches = _options.Where(o => o.Choice.Value == query).Take(2).ToArray();
            if (matches.Length == 0)
                matches = _options.Where(o => o.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches is [var option] && ScrollOptionAllowed(frame, option.Choice))
                LocateAction(frame, option);
            else ShowBetaMessage(matches.Length > 1 ? "有多个匹配项，请输入更完整的名称" : "没有匹配的可用选项");
        }

        private void SendAnswer()
        {
            var held = _answerPress;
            var access = _pressedAccess;
            CancelAnswerPress();
            if (held is not { } press || press.Text != _answer.Text || access is null ||
                AnswerAccess(press.Frame) != access || !_answer.IsVisibleInTree() ||
                _answer.HasImeText() || AtlasMenu(press.Frame)) return;
            var (frame, value) = press;
            if (!FreeAnswer(frame))
            {
                LocateQuery(frame, value);
                return;
            }
            if (!ReferenceEquals(frame, _question) || !_answers.IsVisibleInTree() ||
                AnswerEntry(frame) is not { } entry) return;
            // Keep the draft intact on an invalid paste. PressEnterKey can split
            // a macro across requests or truncate a one-input string mid-scalar.
            if (entry.OneInput && value.Length > 1 && (entry.Macros || value.EnumerateRunes().Count() > 1))
            {
                _confirmTitle.Text = AnswerHint(frame);
                _answer.GrabFocus();
                return;
            }
            if (entry.Macros && (value.Length > 1 && value.StartsWith('@') || value.Contains('(') ||
                value.Contains("\\n") || value.Contains("\\e") || value.Contains('\n') || value.Contains('\r')))
            {
                _confirmTitle.Text = "请直接填写单个答案，不使用命令或宏";
                _answer.GrabFocus();
                return;
            }
            if (value.Length == 0 && !frame.Choices.IsEmpty && entry.HasDefault && frame.TimeoutMs <= 0)
            {
                _confirmTitle.Text = "请选择一项或填写答案";
                _answer.GrabFocus();
                return;
            }
            bool numeric = long.TryParse(value, out long integer);
            if (frame.InputType == "IntValue" && !numeric &&
                !(value.Length == 0 && entry.HasDefault && frame.TimeoutMs <= 0 && frame.Choices.IsEmpty))
            {
                _confirmTitle.Text = "请输入有效的整数";
                _answer.GrabFocus();
                return;
            }
            // An offered answer has one execution site. Even a differently
            // formatted integer must go through that button's own guards.
            if (!frame.Choices.IsEmpty)
            {
                int match = -1;
                for (int i = 0; i < frame.Choices.Length; ++i)
                {
                    string offered = frame.Choices[i].Value;
                    if (offered != value && !(numeric && frame.InputType != "StrValue" &&
                        long.TryParse(offered, out long n) && n == integer)) continue;
                    if (match >= 0 || _answerKeys[i].Disabled)
                    {
                        _confirmTitle.Text = "这项答案无法确认，请重新选择";
                        _answer.GrabFocus();
                        return;
                    }
                    match = i;
                }
                if (match >= 0)
                {
                    _answerKeys[match].GrabFocus();
                    _confirmTitle.Text = "请点选对应答案";
                    return;
                }
            }
            if (!ScrollChoiceAllowed(frame, value) || numeric &&
                !ScrollChoiceAllowed(frame, integer.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            {
                _confirmTitle.Text = "当前无法使用这个答案，请重新填写";
                _answer.GrabFocus();
                return;
            }
            // Keep the draft until the VM leaves this exact wait. Rejection is not acceptance.
            SubmitChoice(frame, value);
        }

        // Speech and offline lookup never enter the VM input mailbox.
        private void SendDialogue(bool search)
        {
            if (!_owner.ScrollReady() || OutsideDialog || ScrollModal || !DialogueInput.IsVisibleInTree() ||
                DialogueInput.HasImeText() || _answer.HasImeText()) return;
            CancelGesture();
            string text = DialogueInput.Text.Trim();
            if (search || text.StartsWith('/'))
            {
                SearchActions(text.StartsWith('/') ? text[1..].Trim() : text);
                return;
            }
            if (text.Length == 0)
            {
                if (_hint.Visible) _hint.Text = "请输入发言或 /指令";
                else ShowBetaMessage("请输入发言或 /指令");
                DialogueInput.GrabFocus();
                return;
            }
            var audience = DialogueAudience();
            if (audience != null && audience != _draftAudience)
            {
                var wait = _frame;
                string draft = DialogueInput.Text;
                string memory = !audience.IncludeMemory ? "" : audience.Full ? "，并附带已允许的摘要与完整记录" : "，并附带已允许的摘要";
                _owner.ConfirmUi("将已有草稿发给 AI？",
                    $"发送范围已变化。将向当前 AI 服务发送本句、角色「{audience.Actor.Name}」和最近两轮对话{memory}。取消可保留草稿。",
                    "确认发送", () =>
                    {
                        if (!ReferenceEquals(wait, _frame) || !_owner.ScrollReady() || OutsideDialog ||
                            !DialogueInput.IsVisibleInTree() || DialogueInput.HasImeText()) return;
                        if (DialogueInput.Text != draft || DialogueAudience() != audience)
                        {
                            ShowBetaMessage("草稿或发送范围已变化，未发送。请重新核对。");
                            DialogueInput.GrabFocus();
                            return;
                        }
                        PublishDialogue(text, audience);
                    });
                return;
            }
            PublishDialogue(text, audience);
        }

        private void PublishDialogue(string text, Audience? audience)
        {
            _localWords = text;
            SetReadingVisible(true);
            DialogueInput.Clear();
            DisplayPassage();
            ToggleIntent(false);
            // Capture only after releasing the editor, never while composing or searching.
            if (_aiEnabled && _aiShare && !_veil.Visible)
            {
                if (audience != null && DialogueAudience() == audience) _ = RequestAiDialogue(text);
                else ShowBetaMessage("未确认对话人物，本句仅留在本地。");
            }
        }

        internal void FocusWait()
        {
            if (_owner.PresentationOwnsInput) return;
            if (_veil.Visible) FocusOverlay(false);
            else if (_notice.Visible) _noticeBody.GrabFocus();
            else if (_readingNotice && _question is null) _confirmBody.GrabFocus();
            else if (_question is { Choices.IsEmpty: true } && FreeAnswer(_question) && _answer.Editable) _answer.GrabFocus();
            else if (_question is not null) _confirmTitle.GrabFocus();
            else if (_answer.IsVisibleInTree() && _frame.Choices.Length == 0) _answer.GrabFocus();
            else if (_shop && _directory.IsVisibleInTree()) _directory.GrabFocus();
            else GrabFocus();
        }

        private void ResetReading(string name, string raw)
        {
            if (_aiDialogueFrame is { } previous && !SameBetaWait(previous, _frame)) CancelAiDialogue();
            else CancelBetaAdvice();
            _original=raw;
            _reading.Show(); _showText.Hide(); _audioKey.Show();
            _intentKey.Visible = !Menu && _frame.TimeoutMs <= 0;
            Speaker.Text = name;
            string optionKind = PaperMenu ? "可选行动" : "可选项目";
            _storyMode = Menu ? _options.Count > 0 ? $"{optionKind}  ·  {_options.Count}" : "输入" :
                name.Length > 0 ? "对白" : raw.Length > 0 ? "剧情" : "继续";
            if (_frame.Region is { Status: "observed", Movement: { Function: "SKIP_MOVE",
                    Progress: "in-progress", Destination: not null } } && !AtlasMenu(_frame) &&
                !IsNativeConfirmation(_frame) && _frame.InputType is "EnterKey" or "AnyKey")
                _storyMode = "途中 · " + _storyMode;
            if (_frame.TimeoutMs > 0 && NextBridge.Latest is { AuthorShowsTimer: true } live &&
                SameBetaWait(_frame, live)) _storyMode += "  ·  限时";
            _storyHint = Menu ? _options.Count > 0 ? PaperMenu ? "点选行动" : "请选择" : "填写后点提交" :
                "回车或下滚继续 · 上滚或 PgUp 回顾";
            if (_frame.InputType == "Void") { _storyMode = "播放中"; _storyHint = ""; }
            SyncAnswerBarVisibility();
            DisplayPassage();
        }

        private void DisplayPassage()
        {
            bool local = _localWords.Length > 0;
            Speaker.Visible = !local && Speaker.Text.Length > 0;
            Paper.SetLook(_night, _still, Speaker.Visible);
            _returnStory.Visible = local;
            _mode.Text = local ? "我的发言  ·  本地" : _storyMode;
            _hint.Text = local ? "仅本地可见，未提交游戏输入" : _storyHint;
            Passage.Text = local ? "我　" + _localWords : _original;
            if (PaperMenu && !local && string.IsNullOrWhiteSpace(_original))
                _hint.Text = "展开「行动」查看常用选项";
            _letters = _rest = 0;
            Passage.VisibleCharacters = _frame.TimeoutMs <= 0 && !Menu && !local && _original.Length > 0 && _rate > 0 ? 0 : -1;
            Passage.Deselect(); Passage.ScrollToLine(0);
        }

        private void ShowOriginal()
        {
            _localWords="";
            if (_aiDialogueFrame is not null) CancelAiDialogue();
            ToggleIntent(false);
            DisplayPassage(); RevealPassage(); FocusWait();
        }

        internal void CancelPagePress()
        {
            _armed = null;
            _wheelTravel = 0;
        }

        internal void CancelGesture(bool renewSide = false)
        {
            if (!renewSide) { _sidePress = null; _sceneNamePress = null; }
            _portraitPress = null;
            _actionPress = null;
            _atlasPress = null;
            CancelReadingGesture();
        }

        private void CancelReadingGesture()
        {
            CancelPagePress();
            CancelAnswerPress();
            _inventoryPress = null;
            _drag = null;
        }
        internal void LeaveScrollWait()
        {
            CancelGesture();
            CancelAiDialogue();
            PlayBetaEffect("clear");
        }

        private (NativeFrame Frame, string Value, RegionTile? Tile, NativeChoice? Command)? _submittedChoice;

        internal bool SubmitChoice(NativeFrame frame, string value, RegionTile? tile = null, NativeChoice? command = null)
        {
            if (!_owner.Submit(frame, value))
            {
                if (ReferenceEquals(_question, frame))
                    _confirmTitle.Text = FreeAnswer(frame) ? "未能提交，请检查当前问题" : "当前操作已变化，请重新选择";
                else ShowBetaMessage("当前操作已变化，请重新选择");
                return false;
            }
            return LockSubmittedChoice(frame, value, tile, command);
        }

        internal bool LockSubmittedChoice(NativeFrame frame, string value, RegionTile? tile, NativeChoice? command)
        {
            _displayWait = null;
            _resumeNotice.Hide();
            _submittedChoice = (frame, value, tile, command);
            LeaveScrollWait();
            foreach (var key in _rows) key.Disabled = true;
            foreach (var key in _catalogue) key.Disabled = true;
            foreach (var key in _mapKeys) key.Disabled = true;
            _sendAnswer.Disabled = true;
            _mode.Text = "等待处理…";
            if (_question is { } prompt && (ReferenceEquals(prompt, frame) || KeyOf(prompt).SameDecision(KeyOf(frame))))
            {
                _answer.Editable = false;
                foreach (var answer in _answerKeys) answer.Disabled = true;
                _confirmTitle.Text = "等待回应…";
                _confirmTitle.GrabFocus();
            }
            else if (_atlas.Visible) _atlasNote.Text = "正在等待选择结果…";
            return true;
        }

        private static bool ReceiptBinds(NativeInputReceipt receipt, NativeFrame before, NativeFrame next) =>
            receipt is { Origin: "external", IntentId: not null } && ReceiptAtWait(receipt, before, next);

        private static bool ReceiptAtWait(NativeInputReceipt receipt, NativeFrame before, NativeFrame next) =>
            receipt.SessionId == before.SessionId && receipt.RequestId == before.RequestId &&
            receipt.Revision == before.Revision && receipt.DecisionId == before.DecisionId &&
            receipt.ObservedRevision == next.Revision && receipt.FollowingRequestId == next.RequestId &&
            receipt.SubmittedAt == new NativeSource(before.SourceFile, before.SourceLine, before.FunctionName);

        private void ObserveChoice(NativeFrame next)
        {
            _answeredPrompt = false;
            _sendAnswer.Disabled = false;
            _answer.Editable = true;
            if (_frame is null || !NativeDecision.KeepsTextDraft(_frame, next) || _frame.ContentEpoch != next.ContentEpoch ||
                _frame.SourceFile != next.SourceFile || _frame.SourceLine != next.SourceLine ||
                _frame.FunctionName != next.FunctionName || (_question is not null && _answerRow.Visible) != FreeAnswer(next))
            {
                if (_answer.HasImeText()) _answer.CancelIme();
                _answer.Clear();
            }
            // Present still holds the previous displayed wait here, before rebinding the card.
            // Manual and automatic display advances use identical evidence for
            // presentation. The successor never inherits automatic input authority.
            if (!ReferenceEquals(_displayWait?.Frame, next)) BindDisplayWait(next);
            _sentDisplay = null;
            if (_submittedChoice is not { } sent) return;
            _submittedChoice = null;
            _message.Hide();
            var before = sent.Frame;
            if (before.SessionId != next.SessionId || before.LoadEpoch != next.LoadEpoch ||
                before.ContentEpoch != next.ContentEpoch) return;

            // A new prompt or a freshly bound passage already tells the player
            // what to do. This is presentation only, never proof of consumption.
            bool fresh = ReferenceEquals(_owner._scrollWait, next) && next.RequestId != before.RequestId;
            bool encounter = next.FunctionName == "SKIP_MOVE" && _owner.TravelReady(next);
            bool presented = fresh && (IsNativeConfirmation(next) || encounter ||
                next.InputType is ("EnterKey" or "AnyKey") &&
                (!string.IsNullOrWhiteSpace(_owner._scrollText) || !string.IsNullOrWhiteSpace(_owner._scrollNotice)));

            void DescribeChoiceResult(string text)
            {
                if (ReferenceEquals(_question, before) && IsNativeConfirmation(next) &&
                    before.RequestId == next.RequestId && before.SourceFile == next.SourceFile &&
                    before.SourceLine == next.SourceLine)
                    _questionResult = (next, text);
                else ShowBetaMessage(text);
            }
            if (next.Receipt is not { } receipt || !CardReceiptBinds(receipt, before, next) ||
                receipt.Value != sent.Value)
            {
                if (!presented || next.Receipt is { Outcome: not "handled" } failed &&
                    failed.RequestId == before.RequestId && failed.SessionId == before.SessionId)
                    DescribeChoiceResult("结果尚未确认");
                return;
            }
            _answeredPrompt = ReferenceEquals(_question, before);
            if (receipt.Outcome != "handled" || receipt.Progress != "next-wait")
            {
                DescribeChoiceResult(receipt.Outcome == "handled" ? "仍在此步" :
                    sent.Command is null && ReferenceEquals(_question, before) ? "未能提交，请检查答案" : "未能选择，请重新选择");
                return;
            }
            if (ReferenceEquals(_question, before)) return;
            if (HomeMenu(before) && HomeMenu(next) && next.FunctionName == before.FunctionName && before.SourceFile == next.SourceFile)
            {
                if (sent.Value == "1997") return;
                if (next.FunctionName != "SET_MAINHOME") ShowBetaMessage("尚未入住，请重新选择住处。");
                else if (sent.Value == "1999") ShowBetaMessage("仍在预览地区，请重新确认。");
                else if (PreviewArea(next.Region?.Current?.Area)?.Choice.Value != sent.Value)
                    ShowBetaMessage("未切换到所选地区，请按绘卷中的当前地区确认。");
                return;
            }

            // A continuation can finish the same SKIP_MOVE several requests after departure.
            var prior = before.Region?.Movement;
            if (next.Region is { Status: "observed", Current: { Area: { } area, Room: { } room } here,
                    Movement: { Function: "SKIP_MOVE", Destination: { } destination } move } region &&
                (move.RequestId == before.RequestId && move.Before.Position.Area == before.Region?.Current?.Area &&
                    move.Before.Position.Room == before.Region?.Current?.Room ||
                 prior is { Progress: "in-progress" } && move.RequestId == prior.RequestId &&
                    destination == prior.Destination && move.Before.Position == prior.Before.Position))
            {
                if (move.Progress == "in-progress")
                {
                    // SKIP_MOVE has its own atlas heading, a real question has
                    // its own card, and a reading wait shows 途中 in the footer.
                    if (!encounter && !IsNativeConfirmation(next) &&
                        (AtlasMenu(next) || next.InputType is not ("EnterKey" or "AnyKey")))
                        ShowBetaMessage("途中 · 尚未到达");
                }
                else if (ObservedCurrentArrival(region) is not null &&
                    (sent.Tile is null || sent.Tile.Area == area && sent.Tile.Room == room))
                    return; // The observed location is already the persistent result.
                else if (move.Progress == "interrupted-or-diverted" && move.After?.Position.Area == area &&
                    move.After.Position.Room == room)
                    ShowBetaMessage("行程中断或改道 · 当前在" + ObservedTravelPlace(here));
                else if (!presented) ShowBetaMessage("行程结果尚未确认。");
                return;
            }
            if (sent.Tile is { } target && next is { FunctionName: "COM400", InputType: "StrValue",
                Region: { Status: "observed", MapMode: "LOCAL", Current: { } still } map } &&
                still.Area == target.Area && still.Room == before.Region?.Current?.Room && RoomDenied(map,target))
                ShowBetaMessage("无法通行，仍在原地点。");
            else if (sent.Tile is not null && !presented)
                ShowBetaMessage(next.Region?.Current is { } current && current.Area == sent.Tile.Area && current.Room == before.Region?.Current?.Room
                    ? "仍在原地点，尚未确认抵达。" : "已受理，尚未确认抵达。");
            else if (sent.Command is { } command)
            {
                string name = ScrollText(command.Label);
                if (command.Value is "995" or "996" && LocationModeKey(before, command) is string modeWatch)
                {
                    long? was = NativeStatus.ReadNumber(before, modeWatch);
                    long? now = NativeStatus.ReadNumber(next, modeWatch);
                    if (was is null || now is null)
                    {
                        if (!presented) ShowBetaMessage("结果尚未确认 · 查看当前状态");
                    }
                    else if (was == now)
                        ShowBetaMessage("设置未变化");
                }
                else if (command.Value is "355" or "999" && IsTrainingShortcut(command))
                {
                    long? was = NativeStatus.ReadNumber(before, "timeStopped");
                    long? now = NativeStatus.ReadNumber(next, "timeStopped");
                    bool shown = !next.AtBuiltInTitle && next.FunctionName != "SYSTEM_TITLE" &&
                        next.Region?.Current?.Room is not null && next.World?.CharacterCount > 0 &&
                        (command.Value, now) is ("355", 1) or ("999", 0);
                    if (!shown && !presented && (command.Value, was, now) is not (("355", 0, 1) or ("999", 1, 0)))
                        ShowBetaMessage("结果尚未确认 · 查看当前状态");
                }
                else if (command.Value == "666" && IsTrainingShortcut(command))
                {
                    if (!presented) ShowBetaMessage(next is { FunctionName: "催眠発動", InputType: "IntValue" }
                        ? "请选择催眠种类，消耗及条件见选项。" : "已受理，请查看本次提示，尚未确认催眠结果。");
                }
                else if (before.FunctionName == "催眠発動" && command.Value == "0" &&
                    command.Source?.Function == before.FunctionName && command.Source.File == before.SourceFile &&
                    before.SessionId == next.SessionId &&
                    ObservedHypnosis(before) is { Active: 0 } priorEffect &&
                    ObservedHypnosis(next) is { Active: > 0 } applied &&
                    applied.Person.Id == priorEffect.Person.Id &&
                    applied.Person.Index == priorEffect.Person.Index && applied.Person.Number == priorEffect.Person.Number)
                {
                    return; // The verified target effect is already shown in the HUD.
                }
                else if (before.FunctionName == "催眠発動" && command.Source?.Function == before.FunctionName &&
                    command.Source.File == before.SourceFile && next.FunctionName == before.FunctionName &&
                    next.SourceFile == before.SourceFile && next.SourceLine == before.SourceLine)
                {
                    int tag = name.IndexOf("(TSP", StringComparison.Ordinal);
                    int end = tag < 0 ? -1 : name.IndexOf(' ', tag + 4);
                    if (end > tag + 4 && long.TryParse(name.AsSpan(tag + 4, end - tag - 4), out long cost) &&
                        NativeStatus.ReadNumber(before, "tsp") is long points && points < cost &&
                        NativeStatus.ReadNumber(next, "tsp") == points)
                        ShowBetaMessage($"TSP 不足 · 当前 {points}，该选项标注需要 {cost}。");
                    else ShowBetaMessage("仍在催眠选单，请核对对象和选项条件。");
                }
                // A generic handled receipt is not a player-facing result.
            }
        }

        internal void StyleHistory(Control overlay, PanelContainer panel, RichTextLabel body, Control[] controls)
        {
            var look = CurrentLook;
            var theme = BetaThemes[_themeIndex];
            if (overlay is ColorRect scrim) scrim.Color = new Color(look.ChromeShadow, .56f);
            panel.AddThemeStyleboxOverride("panel",
                Box(look.ChromeBg, look.ChromeBorder, theme.Width, theme.Radius, 18, 12));
            body.AddThemeColorOverride("default_color", look.Ink);
            body.AddThemeFontOverride("normal_font", _song);
            body.AddThemeFontSizeOverride("normal_font_size", _type);
            foreach (var label in panel.FindChildren("*", "Label", true, false).OfType<Label>())
                label.AddThemeColorOverride("font_color", look.Ink);
            foreach (var button in controls.OfType<Button>())
                StyleButton(button, Colors.Transparent, null, look.Ink, look.AccentText);
        }

        internal void TrialAdvance() => TurnPage();

        private void TurnPage(bool passageClick = false)
        {
            if (!_owner.ScrollReady() || (passageClick ? ReadingInputBlocked : BetaBlocked) ||
                !_reading.Visible || Passage.GetSelectedText().Length > 0) return;
            if (DialogueInput.Text.Length > 0)
            {
                ShowBetaMessage("意图中还有草稿。" + (_useTab ? "按 Tab" : "点意图") + " 展开，发送或清空后再继续。");
                return;
            }
            if (_localWords.Length > 0) { ShowOriginal(); return; }
            if (Menu || _question is not null || RevealPassage()) return;
            var bar = Passage.GetVScrollBar();
            if (bar.Value + bar.Page + 1 < bar.MaxValue)
            {
                bar.Value += Math.Max(1, bar.Page - 32); return;
            }
            _owner.DispatchScroll(_frame, null);
        }

        public override void _GuiInput(InputEvent e) => RoutePage(e, this);

        private bool ScrollPage(InputEventMouseButton wheel)
        {
            // A wheel burst while holding confirm cancels the whole stroke.
            // Keep its identity until release so inertia cannot turn the page.
            if (_armed is { } held)
            {
                _armed = held with { Epoch = null };
                return true;
            }
            bool up = wheel.ButtonIndex == MouseButton.WheelUp;
            // A long menu or a timed prompt can still scroll its own text.
            if (wheel.Canceled || wheel.CtrlPressed || wheel.AltPressed || wheel.MetaPressed || wheel.ShiftPressed ||
                !_reading.Visible || _veil.Visible || ReadingNavigationBlocked || !_owner.ScrollReady() ||
                (up ? _frame.TimeoutMs > 0 : Menu || ReadingInputBlocked))
            {
                _wheelTravel = 0;
                return false;
            }
            // A discrete notch is one action. High-resolution devices may
            // deliver it in fractions. Never carry credit across a reversal.
            if (_wheelTravel != 0 && (_wheelTravel > 0) != up) _wheelTravel = 0;
            float distance = wheel.Factor > 0 ? wheel.Factor : 1;
            _wheelTravel += up ? distance : -distance;
            if (Math.Abs(_wheelTravel) < 1) return true;
            _wheelTravel = 0;
            if (up) History();
            else TurnPage();
            return true;
        }

        private void RoutePage(InputEvent e, Control surface)
        {
            // A trip outside the drag radius cancels the entire click, even
            // if the cursor is back at its origin when the button goes up.
            var bounds = new Rect2(Vector2.Zero, surface.Size);
            if (e is InputEventMouseMotion move)
            {
                if (_armed is { Key: null, Pad: null } held && held.Surface == surface &&
                    (!bounds.HasPoint(move.Position) || held.Origin.DistanceTo(move.Position) >= PageDragThreshold))
                    CancelPagePress();
                return;
            }
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel &&
                bounds.HasPoint(wheel.Position))
            {
                if (wheel.Pressed && ScrollPage(wheel)) surface.AcceptEvent();
                return;
            }
            bool passageClick = surface == Passage && e is InputEventMouseButton { ButtonIndex: MouseButton.Left };
            if (!_owner.ScrollReady() || Menu || ReadingInputBlocked || !_reading.Visible ||
                _veil.Visible && !passageClick) { CancelPagePress(); return; }
            // A modifier can arrive before or after the confirmation key.
            // Leave shortcuts and IME chords to their owner in either order.
            if (e is InputEventKey chord &&
                (chord.CtrlPressed || chord.AltPressed || chord.MetaPressed || chord.ShiftPressed))
            {
                CancelPagePress();
                return;
            }
            PagePress stroke;
            if (e is InputEventKey key && surface.HasFocus() && !key.Echo &&
                (key.Keycode is Key.Space or Key.Enter or Key.KpEnter ||
                 _frame.InputType == "AnyKey" && (key.Pressed ? key.Unicode >= 32
                     : key.Keycode == _armed?.Key)))
                stroke = new(surface, _frame, Key: key.Keycode);
            else if (e is InputEventJoypadButton pad && surface.HasFocus() &&
                (pad.IsAction("ui_accept", true) || UiButtons.LocalPadAccept(pad)))
                stroke = new(surface, _frame, Pad: (pad.Device, pad.ButtonIndex));
            else if (e is InputEventMouseButton m)
            {
                if (m.ButtonIndex != MouseButton.Left || !bounds.HasPoint(m.Position) || m.DoubleClick ||
                    m.CtrlPressed || m.AltPressed || m.ShiftPressed || m.MetaPressed || Passage.GetSelectionFrom() >= 0)
                {
                    CancelPagePress();
                    return;
                }
                if (m.Pressed) surface.GrabFocus();
                stroke = new(surface, _frame, Origin: m.Position);
            }
            else return;
            if (!passageClick) surface.AcceptEvent();
            if (e.IsPressed())
            {
                // A fresh deliberate press takes ownership. Its release can
                // advance once even while the previous device is still held.
                _wheelTravel = 0;
                _armed = e.IsCanceled() ? null : stroke with { Epoch = PlayerGestureEpoch() };
                return;
            }
            if (_armed is not { } start || start.Surface != surface ||
                start.Key != stroke.Key || start.Pad != stroke.Pad) return;
            CancelPagePress();
            if (!e.IsCanceled() && ReferenceEquals(start.Frame, _frame) &&
                start.Epoch is long epoch && PlayerGestureEpoch() == epoch &&
                start.Origin.DistanceTo(stroke.Origin) < PageDragThreshold)
                TurnPage(passageClick);
        }
    }
}
