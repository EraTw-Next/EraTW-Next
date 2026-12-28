#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private Panel _notice = null!;
        private RichTextLabel _noticeBody = null!;
        private Button _noticeKey = null!;
        private Tween? _noticeTween;
        private NativeFrame? _noticeFrame;
        private NativeDisplayContinuation.Step? _noticeReview;
        private long? _noticeRootId, _noticeExecution, _previousOwner;
        private long? _noticeAction;
        private bool _returnToReader;
        private int _noticePagesShown;
        private long _segmentId;
        // Card history and the current decision's playback lock have different lifetimes.
        private bool _noticeHadQuestion, _noticeAsked, _noticeSealed, _hasNoticePage, _readingNotice, _noticeFollow = true;
        private string _noticePages = "", _segmentText = "", _noticePhase = "hidden";
        private double _noticeTail;
        private Button _latestNotice = null!, _resumeNotice = null!, _pastNotice = null!, _closeNotice = null!;
        private int _promptParagraph, _noticeEnters, _noticeExits;

        // Only the opt-in trial snapshot queries the rendered label and its actual thumb.
        internal object NoticeSnapshot()
        {
            var bar = _systemBody.GetVScrollBar();
            return new {
                logicalSegmentId = _segmentId, cardInstanceId = _confirm.GetInstanceId(),
                bodyInstanceId = _systemBody.GetInstanceId(), scrollInstanceId = bar.GetInstanceId(),
                visible = _confirm.IsVisibleInTree(), interaction = _interactionPrompt.IsVisibleInTree(),
                throughSequence = _owner._scrollThrough,
                invocation = _noticeRootId, executionRoot = _noticeExecution,
                firstRowRoot = _owner._firstNoticeExecution, actionRequest = _noticeAction, pages = _noticePagesShown,
                segmentLength = _segmentText.Length, answersVisible = _answers.IsVisibleInTree(),
                answerEditor = _question is not null && _answer.IsVisibleInTree(),
                answerCount = _question?.Choices.Length, clockText = _timerLabel.Visible ? _timerLabel.Text : null,
                bodyLength = _systemBody.GetParsedText().Length, scrollVisible = bar.IsVisibleInTree(),
                value = bar.Value, max = bar.MaxValue, page = bar.Page, questionRequestId = _question?.RequestId,
                phase = _noticePhase, alpha = _confirm.Modulate.A, enters = _noticeEnters, exits = _noticeExits,
                following = _noticeFollow, reading = _readingNotice, sealedSegment = _noticeSealed,
                reviewedPhase = _noticeReview?.Phase.ToString(), successorRegistered = _noticeReview?.Successor is not null,
                reviewedWait = _noticeReview is not null, systemPage = _owner._noticeSystemPage,
                returnedPage = _owner._returnsWithOutput, sourceCheck = _noticeExecution is long root &&
                    _owner.DisplayInvocation(root)?.SourceCheck == true,
                barrier = _owner._displayEvidenceState?.PresentationCall?.Barrier,
                drawnRequest = _drawnDisplay?.RequestId,
                autoSubmitted = _sentDisplay?.Frame.RequestId, asked = _noticeAsked, hadQuestion = _noticeHadQuestion,
                pendingRequest = _displayWait?.Frame.RequestId, paused = _displayPaused && _displayWait.HasValue
            };
        }
        private string _liveNotice = "";
        private bool _restoredNotice;
        private bool _noticeBarStyled;
        private string? _renderedNotice;
        private readonly Queue<string> _noticeLog = new();
        private NativeFrame? _question;
        private (NativeFrame Frame, string Text)? _questionResult;
        private Panel _confirm = null!;
        private Label _systemTitle = null!, _rolePromptTitle = null!, _timerLabel = null!;
        private Label _confirmTitle => _interactionPrompt.Visible ? _rolePromptTitle : _systemTitle;
        private Button _historyKey = null!, _logKey = null!, _settingsKey = null!, _artKey = null!, _hideTextKey = null!;
        private RichTextLabel _systemBody = null!, _rolePromptBody = null!;
        private RichTextLabel _confirmBody => _interactionPrompt.Visible ? _rolePromptBody : _systemBody;
        // One scrollable grid in native order. Painting, hit testing and
        // keyboard activation share the current range and its header tools.
        // Source indices never become page-relative slot numbers.
        private readonly List<Button> _answerKeys = [];
        private readonly record struct AnswerPage(List<Button> Keys, int Start, int Capacity, int Total)
            : IEnumerable<Button>
        {
            public int End => Math.Min(Total, Start + Capacity);
            public bool Includes(int index) => index >= Start && index < End;
            public Button this[int index] => Includes(index) ? Keys[index] :
                throw new ArgumentOutOfRangeException(nameof(index));
            public IEnumerator<Button> GetEnumerator()
            {
                for (int i = Start; i < End; ++i) yield return Keys[i];
                for (int i = Total; i < Keys.Count; ++i) yield return Keys[i];
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private AnswerPage _confirmButtons => new(_answerKeys, _answerStart, _answerCapacity, _question?.Choices.Length ?? 0);
        private Control _answers = null!, _interactionPrompt = null!;
        private Button? _pressedAnswer;
        private MouseButton? _answerPointerDown;
        // Remember the source item, never a rounded page boundary. Reflow
        // can then change column count in either direction without drift.
        private int _answerAnchor, _answerCapacity = 1, _answerColumns, _revealedAnswer = -1;
        private int _answerStart => _answerAnchor / _answerCapacity * _answerCapacity;
        private string _questionText = "", _questionHeading = "", _answerBody = "";
        private Control _baseEdit = null!;
        private readonly Label[] _baseText = new Label[2];
        private readonly ColorRect[] _baseBars = new ColorRect[2];
        internal bool NoticeVisible => _notice.IsVisibleInTree();
        private Button _agent = null!, _mapKey = null!;
        private Button _playerKey = null!, _actorKey = null!, _audioKey = null!, _saveKey = null!;
        internal bool HasBackdrop => _sky.IsVisibleInTree() && _sky.Texture is not null;

        private Label _clock = null!, _period = null!, _weather = null!, _day = null!;
        private string _playerState = "", _interaction = "";
        private Label _tspText = null!;
        private ColorRect _tspBar = null!;
        private readonly Label[] _vitalText = new Label[3];
        private readonly ColorRect[] _vitalBars = new ColorRect[2];
        private static readonly string[] VitalKeys = ["health", "spirit", "money", "energy", "tsp"];
        private static readonly string[] VitalNames = ["体力", "气力", "金钱", "精力", "TSP"];
        private readonly Queue<string> _changes = new();
        private static readonly string[] WeatherNames = ["晴天", "晴朗", "多云", "阴天", "雨", "大雨", "雾雨", "雾",
            "雪", "暴雪", "细雪", "雾雪", "雨雪交加", "冰雹", "豪雨", "冰雹", "太阳雨", "疏雨", "风雨", "晴岚", "川雾", "无风", "梅雨"];

        private ColorRect Meter(Control parent, float x, float y, float width)
        {
            var track = At(parent, new ColorRect { Color = new Color(0, 0, 0, .42f),
                MouseFilter = MouseFilterEnum.Ignore }, x, y, width, 5);
            // 压凹暗槽框（上暗下亮）
            At(track, new ColorRect { Color = new Color(0, 0, 0, .58f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, width, 1);
            At(track, new ColorRect { Color = new Color(1, 1, 1, .16f), MouseFilter = MouseFilterEnum.Ignore }, 0, 4, width, 1);
            var fill = At(track, new ColorRect { MouseFilter = MouseFilterEnum.Ignore }, 0, 1, 0, 3);
            for (int i = 1; i <= 4; i++)
                At(track, new ColorRect { Color = new Color(0, 0, 0, .46f),
                    MouseFilter = MouseFilterEnum.Ignore }, width * i / 5f, 1, 1, 3);
            return fill;
        }

        private Control _scenePicker = null!;
        private Label _sceneNumber = null!, _sceneHeading = null!;
        private Button _sceneBack = null!, _sceneNext = null!;
        private sealed record ScenePress(NativeFrame Frame, string Slot, MediaPicture? Before,
            ScenePreset[] Choices, ScenePreset Target, Button Trigger, Key? Direction);
        private ScenePress? _scenePress;

        private Panel _navigationStrip = null!;
        private Control _navigationDeco = null!;

        private void BuildModeNavigation()
        {
            // Location + weekday + presets + the independent travel key can reach x=752.
            _navigationStrip = CreateChrome(this, 764, 16, 320, 42, out _navigationDeco, false);
            _navigationStrip.Name = "ModeNavigation";
            Button Link(string name, string caption, int slot, Action open, string hint)
            {
                var button = KeyButton(_navigationStrip, caption, 6 + 78 * slot, 2, 74, 38, open, 19);
                button.Name = name;
                button.TooltipText = button.AccessibilityName = hint;
                return button;
            }
            _hudSettings = Link("ScrollSettings", "设置", 0, _owner.ToggleSettings, "打开设置");
            _hudAuthor = Link("ScrollAuthor", "作者", 1, _owner.OpenAuthoring, "作者工作台");
            _hudSystem = Link("ScrollSystem", "系统", 2, _owner.OpenSystemMenu, "系统菜单");
            _hudPrivacy = Link("ScrollPrivacy", "隐私", 3, () => _owner.TogglePrivacy(false), "立即遮蔽画面");
        }

        private void BuildLocationCard()
        {
            _locPanel = CreateChrome(this, 16, 16, 360, 42, out _locDeco, false);
            _locPanel.Name = "LocationHud";
            _period = AddLabel(_locPanel, "", 9, 0, 20, 42, 16, _accentLabels, true);
            _clock = AddLabel(_locPanel, "", 30, 0, 53, 42, 16, _inkLabels, true);
            _day = AddLabel(_locPanel, "", 85, 0, 75, 42, 16, _inkLabels, true);
            _weather = AddLabel(_locPanel, "", 164, 0, 56, 42, 16, _mutedLabels, true);
            _mapKey = KeyButton(_locPanel, "", 220, 0, 140, 42, OpenAtlas);
            _mapKey.Name = "BetaMap";
            _mapKey.AccessibilityName = "区域地图";
            _locNameLabel = AddLabel(_mapKey, "", 4, 0, 129, 42, 21, _inkLabels);
            _locNameLabel.AddThemeFontOverride("font", _bold);

            // Siblings of the location button: these controls never open or submit a map.
            _scenePicker = At(_locPanel, new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop,
                MouseForcePassScrollEvents = false }, 360, 0, 244, 42);
            _sceneHeading = AddLabel(_scenePicker, "背景", 4, 0, 44, 42, 18, _inkLabels);
            _sceneNumber = AddLabel(_scenePicker, "", 88, 0, 112, 42, 18, _inkLabels,
                align: HorizontalAlignment.Center);
            _sceneBack = Arrow(-1, 48);
            _sceneNext = Arrow(1, 200);
            GetWindow().FocusExited += () => _scenePress = null;

            Button Arrow(int delta, int x)
            {
                Button key = null!;
                key = KeyButton(_scenePicker, delta < 0 ? "‹" : "›", x, 1, 40, 40,
                    () => FinishScenePress(key, null), 26);
                key.Name = delta < 0 ? "ScenePrevious" : "SceneNext";
                key.AccessibilityName = key.TooltipText = delta < 0 ? "上一套背景" : "下一套背景";
                key.ButtonDown += () => ArmScenePress(key, delta, null);
                key.FocusExited += () => { if (_scenePress?.Trigger == key) _scenePress = null; };
                key.MouseExited += () => { if (_scenePress is { Direction: null } press && press.Trigger == key) _scenePress = null; };
                key.GuiInput += input =>
                {
                    if (input is not InputEventKey e || e.Keycode is not (Key.Left or Key.Right) ||
                        e.AltPressed || e.CtrlPressed || !key.HasFocus()) return;
                    key.AcceptEvent();
                    if (e.Echo) return;
                    if (e.Pressed) ArmScenePress(key, e.Keycode == Key.Left ? -1 : 1, e.Keycode);
                    else FinishScenePress(key, e.Keycode);
                };
                return key;
            }

            _topPanel = CreateChrome(this, 1096, 16, 808, 42, out _topDeco, false);
            _topPanel.Name = "VitalsHud";
            for (int i = 0; i < 3; ++i)
            {
                float x = 12 + i * 112;
                _vitalText[i] = AddLabel(_topPanel, "", x, 1, 104, 32, 17, _inkLabels, true);
                if (i < 2) _vitalBars[i] = Meter(_topPanel, x, 33, 100);
            }
            _tspText = AddLabel(_topPanel, "", 348, 1, 196, 32, 16, _inkLabels, true);
            _tspBar = Meter(_topPanel, 348, 33, 192);
            Button Icon(int index, string symbol, string label, Action action)
            {
                var key = KeyButton(_topPanel, symbol, 552 + 62 * index, 2, 60, 38, action, 18);
                key.AccessibilityName = label;
                key.TooltipText = label;
                return key;
            }
            _logKey = Icon(0, "日志", "数据变动日志", () => OpenReport("数据变动日志", ChangeReport()));
            _logKey.Name = "BetaLog";
            _saveKey = Icon(1, "存档", "存读档", OpenGallery);
            _saveKey.Name = "BetaSave";
            _agent = Icon(2, "建议", "行动建议", () => {
                ToggleIntent(false);
                if (!BetaBlocked) RequestBetaAdvice();
            });
            _agent.Name = "BetaAdvice";
            BuildModeNavigation();
            _settingsKey = Icon(3, "绘卷", "阅读与外观", OpenSettings);
            _settingsKey.Name = "BetaSettingsKey";
        }

        internal static long? ReadMetric(NativeFrame frame, string key)
        {
            // Watch profiles may name the same native MONEY:0 cell differently.
            if (key == "money" && frame.World is { } world)
            {
                var balance = world.Values.FirstOrDefault(v => v.Available && v.Variable == "MONEY" && v.Indices is [0]);
                if (balance is not null && long.TryParse(balance.Value?.ToString(), out long value)) return value;
            }
            return NativeStatus.ReadNumber(frame, key);
        }

        private void RecordChanges(NativeFrame? before, NativeFrame after)
        {
            if (before is null || before.SessionId != after.SessionId || before.LoadEpoch != after.LoadEpoch ||
                before.ContentEpoch != after.ContentEpoch)
            {
                _changes.Clear();
                return;
            }
            var values = new List<string>();
            for (int i = 0; i < VitalKeys.Length; i++)
            {
                long? previous = ReadMetric(before, VitalKeys[i]);
                long? current = ReadMetric(after, VitalKeys[i]);
                if (previous.HasValue && current.HasValue && previous != current)
                    values.Add($"{VitalNames[i]} {previous} → {current}");
            }
            if (values.Count == 0) return;
            if (_changes.Count == 100) _changes.Dequeue();
            var pos = after.Region?.Current;
            string at = pos?.Time is long t ? $"第 {pos.Day} 日　{t / 60 % 24:00}:{t % 60:00}" : "";
            _changes.Enqueue($"{at}　{pos?.Name}\n{string.Join("　", values)}");
        }

        private string ChangeReport() => (_changes.Count == 0 ? "当前尚无数值变化。" :
            string.Join("\n\n", _changes.Reverse())) + (_baseEdit.Visible ? "\n\n本次消息\n" + _owner._scrollNotice :
                _noticeBody.Text.Length > 0 ? "\n\n本次消息\n" + _noticeBody.Text : "");

        internal void SyncScenePresets()
        {
            if (_scenePicker is not { Visible: true }) return;
            _scenePress = null;
            var choices = _owner._scenePresets;
            int count = choices?.Length ?? 0;
            int current = choices is null ? -1 : _owner.CurrentScenePreset(choices);
            string fallback = _owner.ScenePresetFallback;
            _sceneHeading.Text = "背景";
            _sceneNumber.Text = choices is null ? "核对中" : count == 0 ? "无预设" :
                current >= 0 ? $"{current + 1} / {count}" : $"{fallback} · {count} 套";
            _sceneNumber.AccessibilityName = $"背景 · {_sceneNumber.Text} · {_owner.MediaBackgroundLabel}";
            bool writable = _owner._mediaPreferencePath is not null;
            bool hadFocus = _sceneBack.HasFocus() || _sceneNext.HasFocus();
            _sceneBack.Visible = writable && count > 1;
            _sceneNext.Visible = writable && (count > 1 || count == 1 && current < 0);
            if (hadFocus && !_sceneNext.Visible) _mapKey.GrabFocus();
        }

        private bool ScenePressCurrent(ScenePress press) =>
            ReferenceEquals(press.Frame, _frame) && ReferenceEquals(_owner._shown, _frame) &&
            press.Trigger.IsVisibleInTree() && !press.Trigger.Disabled && GetWindow().HasFocus() &&
            _owner.ScrollReady() && !OutsideDialog && !ScrollModal && _question is null &&
            NextBridge.Latest is { } live && live.SessionId == _frame.SessionId &&
            live.Revision == _frame.Revision && live.LoadEpoch == _frame.LoadEpoch &&
            live.ContentEpoch == _frame.ContentEpoch && _owner.MediaSlot(false) == press.Slot &&
            ReferenceEquals(_owner._scenePresets, press.Choices) && _owner._mediaBackdropChoice == press.Before;

        private void ArmScenePress(Button key, int delta, Key? direction)
        {
            _scenePress = null;
            if (_owner._scenePresets is not { Length: > 0 } choices) return;
            int at = _owner.CurrentScenePreset(choices);
            if (choices.Length == 1 && (at >= 0 || delta < 0)) return;
            int index = at < 0 ? (delta > 0 ? 0 : choices.Length - 1) :
                (at + delta + choices.Length) % choices.Length;
            var press = new ScenePress(_frame, _owner.MediaSlot(false), _owner._mediaBackdropChoice,
                choices, choices[index], key, direction);
            if (ScenePressCurrent(press)) _scenePress = press;
        }

        private void FinishScenePress(Button key, Key? direction)
        {
            var press = _scenePress;
            _scenePress = null;
            if (press is null || press.Trigger != key || press.Direction != direction || !ScenePressCurrent(press)) return;
            var texture = _owner.LoadMediaPicture(press.Target.Picture);
            if (!ScenePressCurrent(press)) { texture?.Dispose(); return; }
            string error = texture is null ? "背景不可用，已保留原选择。" :
                _owner.PresentMedia(false, press.Target.Picture, texture, reset: false, save: true);
            if (error.Length == 0) return;
            if (texture is null)
            {
                _owner._recheckScenePresets = true;
                _ = _owner.CheckScenePresetsAsync();
            }
            _sceneHeading.Text = "失败";
            ShowBetaMessage(error);
        }

        private void SetLocationCard(NativeFrame frame, string location, bool title)
        {
            long? Get(string key) => NativeStatus.ReadNumber(frame, key);
            var place = frame.Region?.Current;
            bool inWorld = !title && place?.Room is not null && frame.World?.CharacterCount > 0;
            if (HomeMenu(frame)) location = frame.FunctionName == "SET_MAINHOME" ? "选区绘卷" : "住处绘卷";
            _locNameLabel.Text = _locNameLabel.TooltipText = string.IsNullOrWhiteSpace(location) ? "地图" : location;
            // Title and setup screens have no measured vitals. Collapse the empty chrome.
            _topPanel.Position = new Vector2(inWorld ? 1096 : 1640, 16);
            _topPanel.Size = new Vector2(inWorld ? 808 : 264, 42);
            int actionX = inWorld ? 552 : 8;
            foreach (var key in new[] { _logKey, _saveKey, _agent, _settingsKey })
            {
                key.Position = new Vector2(actionX, 2);
                actionX += 62;
            }
            _mapKey.TooltipText = _mapKey.AccessibilityName = "区域地图 · " + _locNameLabel.Text;
            float length = Math.Clamp(_bold.GetStringSize(location, HorizontalAlignment.Left, -1, 19).X + 24, 86, 140);
            _mapKey.Size = new Vector2(length, 42);
            _locNameLabel.Size = new Vector2(length - 10, 42);
            _scenePress = null;
            bool scene = inWorld && !AtlasMenu(frame) && !IsNativeConfirmation(frame) &&
                place is { Area: >= 0, Room: >= 0 } &&
                _owner.MediaSceneKey == FormattableString.Invariant($"{place.Area}:{place.Room}");
            string? weekday = ReferenceEquals(_owner._scrollWait, frame) ? _owner._shopWeekday : null;
            int extra = weekday is null ? 0 : 48;
            _day.Size = new Vector2(75 + extra, 42);
            _weather.Position = new Vector2(164 + extra, 0);
            _mapKey.Position = new Vector2(220 + extra, 0);
            _scenePicker.Position = new Vector2(220 + extra + length, 0);
            _scenePicker.Visible = scene;
            _locPanel.Size = _locDeco.Size = new Vector2(220 + extra + length + (scene ? _scenePicker.Size.X : 0), 42);
            if (scene)
            {
                SyncScenePresets();
                _ = _owner.CheckScenePresetsAsync();
            }
            _period.Visible = _clock.Visible = _day.Visible = _weather.Visible = inWorld;
            if (!inWorld)
            {
                _mapKey.Position = new Vector2(8, 0);
                _locPanel.Size = new Vector2(length + 16, 42);
            }
            _period.Text = inWorld && place?.Time is long time ? time % 1440 is >= 360 and < 1140 ? "☀" : "☾" : "";
            _clock.Text = inWorld && place?.Time is long ticks ? $"{ticks / 60 % 24:00}:{ticks % 60:00}" : "—";
            string season = Get("season") switch { 1 => "春", 2 => "夏", 3 => "秋", 4 => "冬", _ => "" };
            _day.Text = inWorld && place?.Day is long d ? $"{season} 第{d}日" : "";
            if (weekday is not null) _day.Text += "  " + weekday;
            _weather.Text = _playerState = _interaction = "";
            foreach (var key in _vitalText) { key.Visible = inWorld; key.Text = ""; }
            foreach (var bar in _vitalBars) bar.GetParent<Control>().Visible = inWorld;
            _tspText.Visible = inWorld;
            _tspText.Text = "";
            _tspBar.GetParent<Control>().Hide();
            if (inWorld)
            {
                var sky = Get("weather");
                _weather.Text = Get("weatherEvent") switch {
                    9 => "台风", 10 => "暴风雪", 11 => "钻石尘", 12 => "黄沙", 13 => "烈日", 14 => "极光",
                    > 0 => "异常天气", _ => sky is long n && n >= 0 && n < WeatherNames.Length ? WeatherNames[(int)n] : "—"
                };
                if (Get("mealAt") is long meal && Get("elapsed") is long elapsed)
                    _playerState = (meal - elapsed) switch { > 270 => "饱腹", > 180 => "八分饱", > 0 => "普通", _ => "可进食" };
                string stopped = Get("timeStopped") switch { > 0 => "开", 0 => "关", _ => "未取得" };
                var tsp = Get("tsp");
                var maximum = Get("tspMax");
                _tspText.Text = $"时停 {stopped}   TSP {tsp?.ToString() ?? "—"}/{maximum?.ToString() ?? "—"}";
                if (tsp is long points && maximum is > 0)
                {
                    _tspBar.Size = new Vector2(192 * Math.Clamp((float)points / maximum.Value, 0f, 1f), 3);
                    _tspBar.GetParent<Control>().Show();
                }
                if (_playerState.Length > 0) _playerState += "  ·  ";
                _playerState += $"时停 {stopped}";
                if (Get("alcohol") is long alcohol && alcohol > 0) _playerState += $" · 酒气 {alcohol}";
                for (int i = 0; i < _vitalText.Length; i++)
                {
                    long? value = ReadMetric(frame, VitalKeys[i]);
                    _vitalText[i].Text = $"{VitalNames[i]}  {value?.ToString() ?? "—"}";
                    if (i >= _vitalBars.Length) continue;
                    var limit = Get(VitalKeys[i] + "Max");
                    var fill = _vitalBars[i];
                    fill.GetParent<Control>().Visible = value.HasValue && limit is > 0;
                    if (value is long v && limit is > 0)
                        fill.Size = new Vector2(100 * Math.Clamp((float)v / limit.Value, 0f, 1f), 3);
                }
                var states = new System.Collections.Generic.List<string>();
                if (Get("masterBound") > 0) states.Add("玩家受限");
                if (Get("masterConfined") > 0) states.Add("玩家禁足");
                var actor = (frame.Region ?? UnmappedRegion).People.FirstOrDefault(p => p.IsTarget && p.Index != Get("master"));
                if (actor is not null)
                {
                    string name = actor.Name ?? "对方";
                    if (Get("targetBound") > 0) states.Add(name + "受限");
                    if (Get("targetConfined") > 0) states.Add(name + "禁足");
                    if (Get("held") > 0) states.Add(name + "抱住了你");
                    if (Get("forced") > 0 || Get("masterMode") == 2 && Get("controlMode") == 3)
                        states.Add($"{name}主导 · 玩家行动受限");
                    else if (Get("counter") > 0) states.Add($"你与{name} · 互动中");
                    if (Get("targetFollow") > 0) states.Add(name + "同行");
                    if (ObservedHypnosis(frame) is { Active: > 0 } hypnosis && hypnosis.Person.Id == actor.Id)
                        states.Add(name + " · 催眠效果：反发抑制");
                }
                _interaction = string.Join("   ·   ", states);
            }
        }

        private static (RegionPerson Person, long Active)? ObservedHypnosis(NativeFrame frame)
        {
            if (frame.Region is not { Status: "observed" } region ||
                NativeStatus.ReadNumber(frame, "target") is not long target ||
                region.People.Where(p => p.IsTarget && p.Index == target && p.Number is not null).Take(2).ToArray()
                    is not [var person] ||
                (NativeStatus.ReadNumber(frame, "targetNo") is long number && person.Number != number) ||
                frame.World?.Values.FirstOrDefault(v => v.Key == "targetHypnosisSuppression" && v.Available)
                    is not { Variable: "TALENT", Indices: [var index, 298] } || index != target ||
                NativeStatus.ReadNumber(frame, "targetHypnosisSuppression") is not long active)
                return null;
            return (person, active);
        }

        internal object HudSnapshot() => new {
            location = _locNameLabel.Text, weather = _weather.Text, clock = _clock.Text, day = _day.Text,
            values = _vitalText.Select(label => label.Text).ToArray(), interaction = _interaction,
            opacity = (_locPanel.GetThemeStylebox("panel") as StyleBoxFlat)?.BgColor.A,
            clear = !_left.Visible || !_locPanel.GetGlobalRect().Intersects(_left.GetGlobalRect())
        };

        private void BuildStatusTools()
        {
            _playerKey = KeyButton(this, "玩家", 211, 1024, 66, 36, () => OpenProfile(null, true));
            _actorKey = KeyButton(this, "人物", 281, 1024, 66, 36, () => OpenProfile(_focusPerson));
            _noticeKey = KeyButton(this, "消息", 351, 1024, 66, 36, () => {
                if (_notice.Visible) { _notice.Hide(); FocusWait(); }
                else if (_confirm.Visible) ReadNotice(!_readingNotice);
                else OpenNoticeArchive();
            });
            _allActions = KeyButton(this, "行动", 421, 1024, 104, 36, () => {
                if (AtlasMenu(_frame)) OpenAtlas();
                else if (PaperMenu)
                {
                    FoldActions(!_folded);
                    if (!_folded) _directory.GrabFocus();
                }
                else OpenList(false);
            });
            _allActions.Name = "BetaAllActions";
            _artKey = KeyButton(this, "美术", 421, 1024, 66, 36, () => {
                ToggleIntent(false);
                CancelBetaAdvice();
                _owner.OpenModernArt();
            });
            _audioKey = KeyButton(this, "静音", 1642, 750, 67, 36, () => {
                if (_owner.ReadGameMute() is not { } muted || !_owner.TrySetGameMute(!muted)) return;
                SyncMuteKey();
            });
            BuildModernHud();
            _notice = CreateChrome(this, 570, 150, 780, 240, out var rim);
            _notice.MouseForcePassScrollEvents = false;
            var header = At(_notice, new Control { MouseDefaultCursorShape = CursorShape.Move }, 10, 4, 600, 38);
            AddLabel(header, "◆   当前提示与状态", 12, 0, 254, 38, 19, _accentLabels);
            var fold = KeyButton(_notice, "收起", 684, 6, 76, 32, () => { _notice.Hide(); FocusWait(); }, 17);
            var divider = AddRule(_notice, 18, 44, 744);
            var grip = At(_notice, new Control { Name = "NoticeGrip", MouseDefaultCursorShape = CursorShape.Fdiagsize,
                TooltipText = "拖动调整大小" }, 744, 204, 36, 36);
            AddLabel(grip, "◢", 0, 0, 32, 32, 22, _accentLabels, align: HorizontalAlignment.Center);
            _baseEdit = At(_notice, new Control { Visible = false, MouseFilter = MouseFilterEnum.Ignore }, 20, 48, 360, 34);
            for (int i = 0; i < 2; i++)
            {
                _baseText[i] = AddLabel(_baseEdit, "", i * 184, 0, 176, 24, 17, _inkLabels, true);
                _baseBars[i] = Meter(_baseEdit, i * 184, 25, 176);
            }
            _noticeBody = At(_notice, new RichTextLabel {
                BbcodeEnabled = false, SelectionEnabled = true, ScrollActive = true,
                MouseForcePassScrollEvents = false, AutowrapMode = TextServer.AutowrapMode.WordSmart
            }, 24, 60, 812, 130);
            _noticeBody.FocusMode = FocusModeEnum.All;
            _noticeBody.AddThemeFontOverride("normal_font", _song);
            _noticeBody.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            _noticeBody.AddThemeConstantOverride("line_separation", 4);
            void LayoutNotice()
            {
                var size = _notice.Size;
                rim.Size = size;
                rim.QueueRedraw();
                header.Size = new Vector2(size.X - 114, 38);
                fold.Position = new Vector2(size.X - 94, 6);
                divider.Size = new Vector2(size.X - 36, 1);
                LayoutNoticeBody();
                grip.Position = size - new Vector2(36, 36);
            }
            BindFloating(_notice, header, grip, new Vector2(410, 156), LayoutNotice);
            LayoutNotice();

            _interactionPrompt = At(_reading, new Control { Name = "InteractionPrompt", Visible = false, ClipContents = true,
                MouseForcePassScrollEvents = false }, ActionStart, 18, 489, 258);
            AddRule(_interactionPrompt, 0, 0, 1, 258);
            _confirm = CreateChrome(this, 570, 454, 780, 224, out _);
            _confirm.Name = "BetaNativeConfirmation";
            _systemTitle = AddLabel(_confirm, "本次事件", 24, 8, 732, 34, 19, _accentLabels);
            _rolePromptTitle = AddLabel(_interactionPrompt, "", 16, 8, 440, 34, 19, _accentLabels);
            _rolePromptTitle.GuiInput += PageAnswers;
            _rolePromptBody = At(_interactionPrompt, new RichTextLabel {
                BbcodeEnabled = false, ScrollActive = true, SelectionEnabled = true,
                MouseForcePassScrollEvents = false, AutowrapMode = TextServer.AutowrapMode.WordSmart
            }, 16, 52, 473, 56);
            _rolePromptBody.GetVScrollBar().MouseForcePassScrollEvents = false;
            _rolePromptBody.AddThemeFontOverride("normal_font", _song);
            _rolePromptBody.AddThemeConstantOverride("line_separation", 3);
            _timerLabel = AddLabel(_confirm, "", 490, 8, 154, 34, 18, _accentLabels, true, HorizontalAlignment.Right);
            _timerLabel.Hide();
            AddRule(_confirm, 22, 43, 736);
            _systemBody = At(_confirm, new RichTextLabel {
                BbcodeEnabled = false, SelectionEnabled = false, ScrollActive = true,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            }, 24, 52, 732, 110);
            _confirmBody.Name = "EventBody";
            _confirmBody.ClipContents = true;
            _systemBody.Draw += () => {
                LayoutSkillBars();
                if (_question is null && _displayWait is { } pending &&
                    ReferenceEquals(pending.Frame, _noticeFrame) && _systemBody.GetParsedText() == _segmentText)
                    _drawnDisplay = pending.Frame;
            };
            _confirmBody.MouseForcePassScrollEvents = false;
            _confirmBody.AddThemeFontOverride("normal_font", _song);
            _confirmBody.AddThemeConstantOverride("line_separation", 3);
            var scroll = _confirmBody.GetVScrollBar();
            scroll.Name = "EventScroll";
            scroll.CustomMinimumSize = new Vector2(18, 0);
            _notice.VisibilityChanged += () => {
                if (!_notice.Visible && _readingNotice && _question is null) _confirm.Show();
            };
            scroll.MouseForcePassScrollEvents = false;
            void HoldPosition(InputEvent input)
            {
                if (!_readingNotice) return;
                if (input is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true } or InputEventScreenDrag)
                {
                    _noticeFollow = false;
                    _latestNotice.Show();
                    PauseDisplay();
                }
            }
            _confirmBody.GuiInput += HoldPosition;
            scroll.GuiInput += HoldPosition;
            scroll.Scrolling += () => {
                if (_readingNotice && _confirmBody.GetSelectedText().Length == 0 &&
                    scroll.Value + scroll.Page >= scroll.MaxValue - 1) FollowNotice();
            };
            _latestNotice = KeyButton(_confirm, "回到最新", 260, 7, 166, 32, FollowNotice);
            _resumeNotice = KeyButton(_confirm, "继续播报", 432, 7, 102, 32, ResumeDisplay);
            _pastNotice = KeyButton(_confirm, "之前的消息", 540, 7, 114, 32, OpenNoticeArchive);
            _closeNotice = KeyButton(_confirm, "返回游戏", 660, 7, 98, 32, () => ReadNotice(false));
            _latestNotice.Hide(); _resumeNotice.Hide(); _pastNotice.Hide(); _closeNotice.Hide();
            _answers = At(_confirm, new Control { ClipContents = true,
                MouseForcePassScrollEvents = false }, 24, 170, 732, 44);
            _answers.GuiInput += PageAnswers;
            _confirmTitle.GuiInput += PageAnswers;
            GetViewport().SizeChanged += CancelAnswerPress;
            GetWindow().FocusExited += CancelAnswerPress;
            GetWindow().FocusExited += () => {
                if (_buttonIntent is { } queued) CancelPresentedGesture(queued.Id);
            };
            _confirm.Hide();
            BuildAiPlanStrip();
        }

        // Frozen N01 ASK_M prints every offered answer from one instruction.
        // The number of answers and their values belong to the current wait.
        internal static bool IsAskMenu(NativeFrame frame) =>
            frame is { FunctionName: "ASK_M", SourceFile: "N01-215.ir39", SourceLine: 74,
                InputType: "IntValue", RequestId: >= 0, DecisionId.Length: > 0, Choices.Length: > 0 } &&
            frame.Choices.All(c => c.Source is { Function: "ASK_M", File: "N01-215.ir39", Line: 64 }) &&
            NativeRegion.Resolve(frame.Choices[0].Source)?.Revision ==
                "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";

        private (Guid Id, NativeFrame Frame, int Index)? _buttonIntent;

        // A native-ui receipt is useful only for the exact local intent that
        // created it. Do not loosen the external-only gate for playback or AI.
        private bool CardReceiptBinds(NativeInputReceipt receipt, NativeFrame before, NativeFrame next) =>
            ReceiptBinds(receipt, before, next) && !ReferenceEquals(_buttonIntent?.Frame, before) ||
            _buttonIntent is { } sent && ReferenceEquals(sent.Frame, before) &&
            receipt.Origin == "native-ui" && receipt.IntentId == sent.Id &&
            receipt.Value == (sent.Index < 0 ? "" : before.Choices[sent.Index].Value) &&
            ReceiptAtWait(receipt, before, next);

        private static bool CardTargetAllowed(NativeFrame frame, int index)
        {
            var choice = frame.Choices[index];
            // Empty renderer text is intentionally ineligible for text transport.
            // A witnessed button keeps the original native click path instead.
            if (frame.ButtonSurface is null || !string.IsNullOrWhiteSpace(choice.Label))
                return ScrollOptionAllowed(frame, choice);
            return (!DedicatedMenu(frame) || GraphicMenu(frame)) && choice.Source is { File.Length: > 0, Line: > 0 } &&
                frame.Choices.Count(c => c.Value == choice.Value) == 1 && ScrollChoiceAllowed(frame, choice.Value);
        }

        internal void RefreshAnswerIcon(NativeFrame frame, int index)
        {
            if (!ReferenceEquals(frame, _question) || !ReferenceEquals(frame, _owner._shown) ||
                _submittedChoice is not null || (uint)index >= (uint)frame.Choices.Length ||
                (uint)index >= (uint)_owner._answerIcons.Length || _owner._answerIcons[index] is not { } normal) return;
            // Focus can change before the grid scrolls to the target's row.
            var key = _answerKeys[index];
            key.Icon = !key.Disabled && (key.HasFocus() || key.IsHovered()) &&
                _owner._answerFocus[index] is { } focus ? focus : normal;
        }

        internal void ShowReadyIcon(NativeFrame frame, int index, Texture2D icon) =>
            ShowReadyIcons(frame, [(index, icon)]);

        internal void ShowReadyIcons(NativeFrame frame, List<(int Index, Texture2D Icon)> ready)
        {
            if (!ReferenceEquals(frame, _question) || _submittedChoice is not null) return;
            bool currentPage = false, changed = false;
            foreach (var (index, icon) in ready)
            {
                if ((uint)index >= (uint)frame.Choices.Length) continue;
                var key = _answerKeys[index];
                bool wasDisabled = key.Disabled;
                key.Disabled = frame.Choices.Count(c => c.Value == frame.Choices[index].Value) != 1 ||
                    !CardTargetAllowed(frame, index);
                key.Icon = icon;
                changed |= wasDisabled != key.Disabled;
                if (!_confirmButtons.Includes(index)) continue;
                RefreshAnswerIcon(frame, index);
                currentPage = true;
            }
            // A sprite's height is reserved in advance. Loading an unrelated
            // image must never cancel a press or disturb the current page.
            if (currentPage) UpdateAnswerText(frame, keepPosition: true);
            if (!changed || !ReferenceEquals(_owner._choiceBinding, frame)) return;
            _owner._hotkeys.RefreshChoices(ShortcutValues(frame), _answerStart);
            if (_owner._hotkeys.Digits.Length > 0)
                _owner._shortcuts.RefreshPreview();
        }

        private void DispatchCardTarget(NativeFrame frame, int index, NativeInputAccess held, int vk)
        {
            if (frame.ButtonSurface is not { } surface || !ReferenceEquals(frame, _question) ||
                !IsNativeConfirmation(frame) || AnswerAccess(frame) != held || !CardTargetAllowed(frame, index)) return;
            var choice = frame.Choices[index];
            if (vk < 0) return;
            // A keyboard activation must never become a mouse event, macro,
            // system command or a truncated one-character answer.
            if (vk == 0 && (surface.Pointer || choice.Value.StartsWith('@') || choice.Value.Contains('(') ||
                choice.Value.Contains('\\') || choice.Value.Contains('\n') || choice.Value.Contains('\r') ||
                choice.Value.Length > 1 && NextBridge.Latest?.ValueEntry is { OneInput: true }))
            {
                _confirmTitle.Text = "请使用鼠标点选";
                return;
            }
            if (_owner.DispatchButton(frame, held, index, vk) is not Guid queued)
            {
                _confirmTitle.Text = "当前操作已变化，请重新选择";
                return;
            }
            _buttonIntent = (queued, frame, index);
            _owner._submittedRevision = frame.Revision;
            LockSubmittedChoice(frame, choice.Value, null, choice);
        }

        // Called only for the first append from the precise preceding wait.
        // Travel supplies a validated tile/value rather than a command object.
        internal bool MatchesAskEcho(NativeFrame before, NativeFrame next, string text, bool startChoice)
        {
            if (_submittedChoice is not { } sent || !ReferenceEquals(sent.Frame, before) ||
                before.SessionId != next.SessionId || before.LoadEpoch != next.LoadEpoch ||
                before.ContentEpoch != next.ContentEpoch && !(startChoice && next.ContentEpoch == before.ContentEpoch + 1) ||
                next.Receipt is not { Outcome: "handled", Progress: "next-wait" } receipt ||
                !CardReceiptBinds(receipt, before, next) || receipt.Value != sent.Value ||
                sent.Value != text.Trim() || sent.Value.Length == 0 || !sent.Value.All(char.IsAsciiDigit)) return false;
            if (startChoice)
                return sent.Command is { Value: "100" } selected &&
                    before.Choices.Any(c => ReferenceEquals(c, selected));
            if (sent.Command is { } command)
                return command.Value == sent.Value && command.Source is { File.Length: > 0, Line: > 0 } &&
                    before.Choices.Any(c => ReferenceEquals(c, command));
            if (ReferenceEquals(_question, before) && _answerRow.Visible && before.Choices.IsEmpty &&
                before.InputType is "IntValue" or "StrValue") return true;
            return AtlasMenu(before) && before.Choices.Any(c => c.Value == sent.Value &&
                c.Source is { File.Length: > 0, Line: > 0 });
        }

        private static string QuestionCaption(NativeFrame frame, NativeChoice choice, out bool active, out bool strippedKey)
        {
            string title = AskChoiceCaption(frame, choice, ChoiceCaption(frame, choice, out strippedKey), out active);
            if (!IsAskMenu(frame) || choice.Value.Length == 0 || !choice.Value.All(char.IsAsciiDigit) ||
                frame.Choices.Count(c => c.Value == choice.Value) != 1) return title;
            string label = choice.Label.Trim();
            int bracket = label.IndexOf('[');
            if (bracket <= 0 || label[..bracket].Trim() != choice.Value || !label.EndsWith(']') ||
                label.IndexOf(']') != label.Length - 1 || label.LastIndexOf('[') != bracket) return title;
            string body = label[(bracket + 1)..^1].Trim();
            if (body.Length == 0) return title;
            strippedKey = true;
            return body;
        }

        // Only an identified dedicated surface keeps its own entries. In
        // particular, no question helper name, caption or answer count is
        // required to own a card. Unattributed choices get a standalone card.
        private static bool DedicatedMenu(NativeFrame f) =>
            f.AtBuiltInTitle || AtlasMenu(f) ||
            f.FunctionName is "COM400" or "SKIP_MOVE" or "SYSTEM_TITLE" or "SHOW_ALLITEM" or "SHOW_USERCOM" or "SHOW_SHOP" or
                "TARGET_CHANGE" or "SCHEDULE" or "OPTION" or "OPTION_画像表示詳細設定" or "OPTION_DLC" or
                "OPTION_COMMAND_FILTER" or "OPTION_COUNTER_FILTER" or "SETUP_USERCOM_FILTER" or
                "CUSTOM_MENU" or "CUSTOM_TERMINAL" ||
            f.Choices.Any(c => c.Source is { Function: "SHOW_USERCOM" or "SHOW_SHOP" or "TARGET_CHANGE",
                File.Length: > 0, Line: > 0 });

        // Only exceptional same-source menu targets unrepresentable by their text list.
        // Never steal map pins, inventory transitions or training shortcuts.
        private static bool GraphicMenu(NativeFrame frame) =>
            frame is { AtBuiltInTitle: false, FunctionName: "SYSTEM_TITLE" or "SCHEDULE" or "OPTION" or
                "OPTION_画像表示詳細設定", ButtonSurface.Targets.IsEmpty: false } && frame.Choices.All(c =>
                    c.Source is { } source && source.Function == frame.FunctionName && source.File == frame.SourceFile);

        // Journal frames intentionally lack live editor flags. Never borrow
        // permission from a similar prompt or an old button generation.
        private static NativeValueEntry? AnswerEntry(NativeFrame frame)
        {
            if (frame is not { TrialScrollInput: true, Ended: false, Error: null, AtBuiltInTitle: false,
                InputActor.Kind: "player", RequestId: >= 0, DecisionId.Length: > 0,
                InputType: "IntValue" or "StrValue" or "AnyValue", Choices.IsDefault: false } ||
                AtlasMenu(frame) || NextBridge.SurfaceFor(frame) is not { ValueEntry: { } entry } live ||
                !SameBetaWait(frame, live) || frame.ButtonGeneration != live.ButtonGeneration ||
                frame.InputType != live.InputType) return null;
            if (frame.Choices.IsEmpty)
                return frame.ButtonSurface is not null && DedicatedMenu(frame) ? null : entry;
            if (entry.SystemInput || DedicatedMenu(frame) || frame.FunctionName is "ASK_YN" or "ASK_M" or "ASK_CHOICES" ||
                frame.FunctionName.Length == 0 || frame.SourceFile.Length == 0 || frame.SourceLine <= 0 ||
                frame.Choices.Any(c => c.Source is not { File.Length: > 0, Function.Length: > 0, Line: > 0 }))
                return null;
            // This is the console's value request, including ordinary INPUT.
            // The script, not the UI, decides whether the typed value succeeds.
            return entry;
        }

        private static bool FreeAnswer(NativeFrame frame) => AnswerEntry(frame) is not null;

        internal static bool IsNativeConfirmation(NativeFrame frame) =>
            FreeAnswer(frame) || frame is { TrialScrollInput: true, Ended: false, Error: null,
                InputActor.Kind: "player", RequestId: >= 0, DecisionId.Length: > 0,
                InputType: "IntButton" or "StrButton" or "IntValue" or "StrValue" or "AnyValue",
                Choices: { IsDefaultOrEmpty: false } } && (!DedicatedMenu(frame) || GraphicMenu(frame));

        private void PageAnswers(InputEvent input)
        {
            if (_question is null || _question.Choices.IsEmpty || !_owner.ScrollReady() || OutsideDialog || ScrollModal) return;
            int delta = input switch {
                InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } => -1,
                InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } => 1,
                InputEventKey { Pressed: true, Keycode: Key.Left } => -1,
                InputEventKey { Pressed: true, Keycode: Key.Right } => 1,
                _ => 0
            };
            if (delta == 0) return;
            _answers.AcceptEvent();
            if (input is InputEventKey && GetViewport().GuiGetFocusOwner() is Button key &&
                key.HasMeta("native_index") && _answers.IsAncestorOf(key))
            {
                int next = key.GetMeta("native_index").AsInt32() + delta;
                while ((uint)next < (uint)_question.Choices.Length && _answerKeys[next].Disabled) next += delta;
                if ((uint)next < (uint)_question.Choices.Length) _answerKeys[next].GrabFocus();
                return;
            }
            TurnAnswers(delta);
        }

        private void TurnAnswers(int delta)
        {
            int next = _answerStart + delta * _answerCapacity;
            if (_question is null || (uint)next >= (uint)_question.Choices.Length) return;
            // Only an explicit group change abandons the old preview.
            // Focus-driven layout (including a numeric jump) retains its digits.
            _owner.CancelShortcut();
            _confirmTitle.GrabFocus();
            LayoutAnswers(next);
        }

        private void FitQuestion()
        {
            if (_interactionPrompt.Visible) return;
            // Keep the bottom edge stable and grow long prompts upwards into
            // the gap between the HUD and the reading tools.
            float minimum = Math.Max(110, 4 * _systemBody.GetThemeFontSize("normal_font_size"));
            float fixedHeight = 76 + _answers.Size.Y;
            float bottom = Math.Min(738, 454 + minimum + fixedHeight);
            float height = Math.Clamp(_systemBody.GetContentHeight() + 6, minimum, bottom - fixedHeight - 88);
            _systemBody.Size = new Vector2(732, height);
            _answers.Position = new Vector2(24, height + 60);
            _confirm.Size = new Vector2(780, height + fixedHeight);
            _confirm.Position = new Vector2(570, bottom - _confirm.Size.Y);
        }

        private int PromptFont => Math.Clamp(_type - 4, 16, 32);
        private int AnswerFont => Math.Max(19, PromptFont);

        private void ArrangeAnswerGrid(NativeFrame frame, AnswerPage page, bool editor)
        {
            // Every source keeps its native focus target and permission. Shape
            // captions only when their page is reached, once per layout.
            int font = AnswerFont;
            int total = frame.Choices.Length, columns = Math.Min(total, _answerColumns);
            int rows = (Math.Min(_answerCapacity, total) + columns - 1) / columns;
            int maxHeight = _interactionPrompt.Visible && editor ? 92 : Math.Min(144, 312 / rows - 8);
            int width = (int)_answers.Size.X - 8 * (columns - 1);
            for (int first = page.Start, y = 0; first < page.End; first += columns)
            {
                int end = Math.Min(first + columns, total), height = 44;
                int Cell(int i) => width / columns + (i - first < width % columns ? 1 : 0);
                for (int i = first; i < end; ++i)
                {
                    var key = _answerKeys[i];
                    string label = key.AccessibilityName;
                    int needed = 12 + Mathf.CeilToInt(_sans.GetMultilineStringSize(label,
                        HorizontalAlignment.Center, Cell(i) - 18, font, -1,
                        TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive).Y);
                    if (frame.ButtonSurface?.Targets[i].Sprite is not null) needed = Math.Max(80, needed + 40);
                    key.SetMeta("answer_short", needed > maxHeight);
                    key.Text = needed > maxHeight ? $"选项 {i+1}…" : label;
                    height = Math.Max(height, Math.Min(maxHeight, needed));
                }
                for (int i = first, x = 0; i < end; ++i)
                {
                    _answerKeys[i].Position = new Vector2(x, y);
                    _answerKeys[i].Size = new Vector2(Cell(i), height);
                    x += Cell(i) + 8;
                }
                y += height + 8;
            }
        }

        private void LayoutAnswers(int anchor, bool resizing = false)
        {
            if (_question is not { } frame) return;
            CancelAnswerPress();
            if (!resizing) _revealedAnswer = -1;
            int priorStart = _answerStart;
            _answerAnchor = anchor;
            int start = _answerStart;
            bool turning = priorStart != start;
            var page = _confirmButtons;
            _confirmTitle.Text = _questionHeading;
            if (page.Total > page.Capacity)
            {
                _answerKeys[page.Total].Disabled = start == 0;
                _answerKeys[page.Total + 1].Disabled = page.End == page.Total;
                _confirmTitle.Text += $"　 第 {start+1}–{page.End} 项 / 共 {page.Total} 项";
            }
            bool editor = _answerRow.GetParent() == _answers;
            if (turning)
            {
                var scroll = new Vector2(0, page[start].Position.Y);
                for (int i = 0; i < page.Total; ++i) _answerKeys[i].Position -= scroll;
            }
            if (!page[start].HasMeta("answer_short")) ArrangeAnswerGrid(frame, page, editor);
            if (turning && !resizing)
            {
                StyleActionButtons(page.Where(key => !UsesHudStyle(key)));
                TintModernHud(timedRefresh: true);
            }
            float height = page[page.End - 1].GetRect().End.Y;
            if (editor)
            {
                _answerRow.Position = new Vector2(0, height + 8);
                height += 52;
            }
            _answers.Size = new Vector2(_answers.Size.X, height);
            UpdateAnswerText(frame, keepPosition: turning || resizing);
        }

        private void UpdateAnswerText(NativeFrame frame, bool keepPosition)
        {
            var page = _confirmButtons;
            string body = _questionText;
            for (int i = page.Start; i < page.End; ++i)
            {
                var key = page[i];
                bool abbreviated = key.GetMeta("answer_short").AsBool();
                if (frame.ButtonSurface?.Targets[i].Sprite is not null)
                    key.Text = key.Icon is null ? "图像未就绪" : abbreviated ? $"选项 {i+1}…" : key.AccessibilityName;
                if (abbreviated || key.Disabled)
                    body += $"\n{i+1}. {key.AccessibilityName}" + (key.Disabled ? " · 当前无法确认" : "");
            }
            var bar = _confirmBody.GetVScrollBar();
            double offset = bar.Value;
            _answerBody = body;
            string text = page.Includes(_revealedAnswer) && page[_revealedAnswer].GetMeta("answer_short").AsBool()
                ? page[_revealedAnswer].AccessibilityName + "\n\n" + body : body;
            if (_confirmBody.Text != text) _confirmBody.Text = text;
            FitQuestion();
            if (keepPosition) bar.Value = offset;
            else _confirmBody.ScrollToParagraph(_promptParagraph);
        }

        private Label? _pointerPad;
        private (NativeFrame Frame, NativeInputAccess Access, Vector2 Start, int Button)? _padPress;

        // This region is the original empty-space action, never a fabricated choice.
        // Keep the text editor independent; typing cannot submit pointer metadata.
        private void BindPointerPad(NativeFrame frame, int buttons, int width)
        {
            string hint = (buttons & 1) != 0 ? "鼠标左键、右键或中键" : "鼠标右键或中键";
            if (frame.InputType == "IntValue") hint += " · 使用默认值";
            var pad = At(_answers, new Label { Text = hint, AccessibilityName = hint,
                MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                MouseDefaultCursorShape = CursorShape.PointingHand }, 0, 0, width, 42);
            _pointerPad = pad;
            pad.AddThemeFontOverride("font", _sans);
            pad.AddThemeFontSizeOverride("font_size", 18);
            pad.AddThemeColorOverride("font_color", CurrentLook.Ink);
            _answerRow.Position = new Vector2(0, 48);
            pad.MouseExited += () => { if (_pointerPad == pad) CancelAnswerPress(); };
            pad.GuiInput += input =>
            {
                if (_pointerPad != pad || !ReferenceEquals(frame, _question)) return;
                if (input is InputEventMouseMotion motion && _padPress is { } press &&
                    motion.Position.DistanceTo(press.Start) > 8) CancelAnswerPress();
                if (input is not InputEventMouseButton mouse) return;
                pad.AcceptEvent();
                var held = _padPress;
                CancelAnswerPress();
                int button = MouseVk(mouse.ButtonIndex);
                if ((button & buttons) == 0 || mouse.DoubleClick || _answer.HasImeText() ||
                    !new Rect2(Vector2.Zero, pad.Size).HasPoint(mouse.Position)) return;
                if (mouse.Pressed)
                {
                    _confirmTitle.GrabFocus();
                    if (AnswerAccess(frame) is not { } access) return;
                    _padPress = (frame, access, mouse.Position, button);
                    return;
                }
                if (held is not { } down || !ReferenceEquals(down.Frame, frame) || down.Button != button ||
                    mouse.Position.DistanceTo(down.Start) > 8 || AnswerAccess(frame) != down.Access) return;
                if (_owner.DispatchButton(frame, down.Access, -1, button) is not Guid queued)
                {
                    _confirmTitle.Text = "操作已变化，请重新选择";
                    return;
                }
                _buttonIntent = (queued, frame, -1);
                _owner._submittedRevision = frame.Revision;
                LockSubmittedChoice(frame, "", null, null);
            };
        }

        private void BindConfirmation(NativeFrame frame, string status)
        {
            CancelAnswerPress();
            _pointerPad?.Free();
            _pointerPad = null;
            // The persistent editor owns its submit button across redraws.
            // Only generated choices and page controls are disposable.
            if (_answerKeys.Remove(_sendAnswer)) _buttons.Add(_sendAnswer);
            RetireAnswers(0);
            _question = IsNativeConfirmation(frame) ? frame : null;
            bool interaction = _question is not null && ReferenceEquals(frame, _owner._characterPrompt);
            // One set of controls and one dispatch path. A verified character
            // prompt lives inside the dialogue paper instead of the event log.
            Control host = interaction ? _interactionPrompt : _confirm;
            if (_answers.GetParent() != host)
            {
                // Keep the system document and its thumb mounted while a
                // character owns the sole live answer row.
                foreach (var part in new Control[] { _timerLabel, _answers })
                    part.Reparent(host, false);
            }
            _interactionPrompt.Visible = interaction;
            _confirmBody.Position = new Vector2(interaction ? 16 : 24, 52);
            _timerLabel.Hide();
            _answers.Visible = _question is not null;
            if (_question is null) return;
            _noticeTween?.Kill();
            _confirm.Modulate = Colors.White;
            _confirm.MouseFilter = interaction ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
            _confirmBody.MouseFilter = MouseFilterEnum.Stop;
            _confirmBody.GetVScrollBar().MouseFilter = MouseFilterEnum.Stop;
            _confirmTitle.FocusMode = _confirmBody.FocusMode = FocusModeEnum.All;
            _confirmTitle.MouseFilter = MouseFilterEnum.Stop;
            _confirmTitle.MouseForcePassScrollEvents = false;
            bool free = FreeAnswer(frame);
            _questionHeading = frame.ButtonSurface?.BlankButtons > 0 ? "请使用鼠标或填写答案" :
                !free ? "需要选择" : frame.Choices.IsEmpty ? "请填写答案" : "请选择或填写答案";
            if (_questionResult is { } result && ReferenceEquals(result.Frame, frame))
                _questionHeading += " · " + result.Text;
            _questionResult = null;
            _questionText = !string.IsNullOrWhiteSpace(status) ? status :
                !interaction && !string.IsNullOrWhiteSpace(_owner._scrollText) ? _owner._scrollText :
                free ? AnswerHint(frame) : "请选择。";
            _timerLabel.Visible = frame.TimeoutMs > 0 && NextBridge.Latest is { AuthorShowsTimer: true } live &&
                SameBetaWait(frame, live);
            _confirm.Visible = !interaction || _hasNoticePage;
            if (!frame.Choices.IsEmpty) BindAnswerKeys(frame);
            SizeQuestion(frame, resizing: false);
        }

        private void RetireAnswers(int start)
        {
            // Release the lookup name before replacing the header in this frame.
            if (_answerKeys.Count > start && _answerKeys[^1].Name == "ScrollFindAction")
                _answerKeys[^1].Name = $"RetiredFind{_answerKeys[^1].GetInstanceId()}";
            ClearButtons(_answerKeys, start);
        }

        private void SizeQuestion(NativeFrame frame, bool resizing)
        {
            CancelAnswerPress();
            int font = AnswerFont;
            bool interaction = _interactionPrompt.Visible;
            _confirmBody.AddThemeFontSizeOverride("normal_font_size", PromptFont);
            // Reflow the mounted controls even while the next wait is arriving.
            // Preserve the pointer pad's height and its editor on a font change.
            if (_answerRow.GetParent() == _answers) _sendAnswer.AddThemeFontSizeOverride("font_size", font);
            if (resizing && frame.Choices.IsEmpty) { FitQuestion(); return; }
            int width = interaction ? 473 : 732;
            if (interaction) _answers.Position = new Vector2(16, 108);
            _answers.Size = new Vector2(width, 44);
            // Give short answers a full hit target. A descriptive option receives
            // room for two lines before we paginate, retaining source order.
            int cellWidth = Math.Max(126, 4 * font + 22);
            if (frame.Choices.Any(c => c.Label.Length > 8)) cellWidth = Math.Max(cellWidth, 10 * font + 22);
            _answerColumns = Math.Max(1, (width + 8) / (cellWidth + 8));
            _answerCapacity = _answerColumns * (interaction ? 1 : 3);
            int pagerX = interaction ? 384 : 654;
            bool paged = frame.Choices.Length > _answerCapacity;
            int right = paged ? pagerX - 6 : interaction ? 489 : 756;
            bool search = frame.Choices.Length > _answerColumns && Searchable(frame);
            if (search) right -= 80;
            int searchX = right;
            if (_timerLabel.Visible)
            {
                if (!resizing) _timerLabel.Text = "限时";
                _timerLabel.Position = new Vector2(right - 154, 8);
                right -= 160;
            }
            else if (!interaction && _latestNotice.Visible)
            {
                _latestNotice.Position = new Vector2(right - _latestNotice.Size.X, 7);
                right -= (int)_latestNotice.Size.X + 6;
            }
            _confirmTitle.Size = new Vector2(right - _confirmTitle.Position.X, 34);
            if (frame.Choices.IsEmpty)
            {
                _confirmTitle.Text = _questionHeading;
                _confirmBody.Text = _questionText;
                int buttons = frame.ButtonSurface?.BlankButtons ?? 0;
                if (buttons != 0) BindPointerPad(frame, buttons, width);
                _answers.Size = new Vector2(width, buttons == 0 ? 46 : 94);
                FitQuestion();
                _confirmBody.ScrollToParagraph(_promptParagraph);
                _buttons.Remove(_sendAnswer);
                _answerKeys.Add(_sendAnswer);
                return;
            }
            int count = frame.Choices.Length;
            if (_answerKeys.Count != count + (paged ? 2 : 0) + (search ? 1 : 0))
            {
                RetireAnswers(count);
                Control host = interaction ? _interactionPrompt : _confirm;
                if (paged)
                {
                    KeyButton(host, "‹", pagerX, 8, 44, 34, () => TurnAnswers(-1), 22, _answerKeys).AccessibilityName = "上一组";
                    KeyButton(host, "›", pagerX + 54, 8, 44, 34, () => TurnAnswers(1), 22, _answerKeys).AccessibilityName = "下一组";
                }
                if (search)
                {
                    var find = KeyButton(host, "查找", searchX, 8, 74, 34, _owner.FindAction, 17, _answerKeys);
                    find.Name = "ScrollFindAction";
                    find.TooltipText = "查找当前可选行动（Ctrl+F）";
                }
            }
            // Each page has at most 312 px of rows and a 52 px answer editor.
            // Keep off-page controls in native order, outside the clipped port.
            int currentPage = _answerAnchor / _answerCapacity;
            for (int i = 0; i < count; i++)
            {
                var key = _answerKeys[i];
                if (resizing)
                {
                    key.RemoveMeta("answer_short");
                    key.AddThemeFontSizeOverride("font_size", font);
                }
                int offset = i / _answerCapacity - currentPage;
                if (offset != 0) key.Position = new Vector2(0, offset * (312 + 52));
            }
            LayoutAnswers(_answerAnchor, resizing);
        }

        private void BindAnswerKeys(NativeFrame frame)
        {
            List<int>? abbreviated = null;
            for (int i = 0; i < frame.Choices.Length; i++)
            {
                var choice = frame.Choices[i];
                string label = QuestionCaption(frame, choice, out bool active, out bool strippedKey);
                if (strippedKey) (abbreviated ??= []).Add(i);
                var surface = frame.ButtonSurface;
                Texture2D? icon = surface is null ? null : _owner._answerIcons[i];
                if (surface is not null && string.IsNullOrWhiteSpace(label))
                {
                    label = surface.Targets[i].Caption;
                    if (label.Length == 0)
                        label = surface.Targets[i].Sprite is not null ? $"图形选项 · 第 {i + 1} 项" : $"第 {i + 1} 项 · 未提供名称";
                }
                bool? setting = surface is not null && GraphicMenu(frame)
                    ? OptionSwitch(frame, choice, choice.Label.Trim()) : null;
                if (setting is bool state) label = SwitchState(state) + " · " + label;
                int vk = 0;
                bool unlabeled = string.IsNullOrWhiteSpace(label);
                if (unlabeled) label = "当前无法确认";
                int index = i;
                Button key = null!;
                key = KeyButton(_answers, "", 0, 0, 0, 44, () => {
                    if (_pressedAnswer != key) return;
                    var access = _pressedAccess;
                    CancelAnswerPress();
                    if (key.Disabled || !ReferenceEquals(frame, _question) ||
                        !_confirmButtons.Includes(index) || _confirmButtons[index] != key || !key.IsVisibleInTree() ||
                        !ReferenceEquals(frame.Choices[index], choice) ||
                        access is not { } held || AnswerAccess(frame) != held) return;
                    if (surface is null) _owner.DispatchScroll(frame, choice, answerCard: true);
                    else if (_owner.ProjectCommand(frame, choice, label) is { Dangerous: true } risk)
                    {
                        int button = vk;
                        _owner.ConfirmUi(risk.Caption + "？", "执行后可能丢失当前进度。", risk.Caption,
                            () => DispatchCardTarget(frame, index, held, button));
                    }
                    else DispatchCardTarget(frame, index, held, vk);
                    if (_submittedChoice is { } sent && ReferenceEquals(sent.Frame, frame)) key.Text = "等待回应…";
                }, AnswerFont + 2, _answerKeys);
                key.Disabled = unlabeled || (surface is null ? !TextChoiceAllowed(frame, choice) :
                    frame.Choices.Count(c => c.Value == choice.Value) != 1 || !CardTargetAllowed(frame, index));
                if (surface is not null)
                {
                    key.ButtonMask = MouseButtonMask.Left | MouseButtonMask.Right | MouseButtonMask.Middle;
                    key.MouseExited += () => { if (_pressedAnswer == key && vk != 0) CancelAnswerPress(); };
                    if (surface.Targets[i].Sprite is not null)
                    {
                        _owner._shield.ProtectImage(key);
                        if (icon is null) key.Disabled = true;
                        else key.Icon = icon;
                        key.ExpandIcon = true;
                        key.IconAlignment = HorizontalAlignment.Center;
                        key.VerticalIconAlignment = VerticalAlignment.Top;
                        if (surface.Targets[i].FocusSprite is not null)
                        {
                            void RefreshIcon() => RefreshAnswerIcon(frame, index);
                            key.MouseEntered += RefreshIcon;
                            key.MouseExited += RefreshIcon;
                            key.FocusEntered += RefreshIcon;
                            key.FocusExited += RefreshIcon;
                        }
                    }
                }
                key.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                key.AccessibilityName = key.TooltipText = label;
                key.SetMeta("native_index", i);
                if (setting is bool observed) key.SetMeta("native_checked", observed);
                if (active) key.SetMeta("native_active", true);
                key.SetMeta("native_value", choice.Value);
                bool revealing = false;
                Vector2 down = default;
                void Reveal(bool entering = false)
                {
                    // All answers share one preview. Revisiting a different
                    // abbreviation must replace the text before it can be chosen.
                    bool shortened = key.GetMeta("answer_short").AsBool();
                    var bar = _confirmBody.GetVScrollBar();
                    if (_revealedAnswer == index && !(entering && shortened && bar.Visible && bar.Value > 1))
                        return;
                    if (!shortened && _confirmBody.Text == _answerBody) return;
                    _revealedAnswer = index;
                    _confirmBody.Text = shortened ? key.AccessibilityName + "\n\n" + _answerBody : _answerBody;
                    _confirmBody.ScrollToParagraph(shortened ? 0 : _promptParagraph);
                    revealing = true;
                }
                key.FocusEntered += () => {
                    if (!ReferenceEquals(frame, _question)) return;
                    // One reveal path for native Tab, directional navigation,
                    // source-number preview and the editable answer lookup.
                    if (_confirmButtons.Includes(index)) _answerAnchor = index;
                    else LayoutAnswers(index);
                    Reveal(entering: true);
                    if (_answerPointerDown != MouseButton.Left &&
                        (surface is null || _answerPointerDown is not (MouseButton.Middle or MouseButton.Right)))
                        revealing = false;
                };
                key.ButtonDown += () => {
                    CancelAnswerPress();
                    if (key.Disabled || !ReferenceEquals(frame, _question) || !_confirmButtons.Includes(index)) return;
                    Reveal();
                    if (!revealing && AnswerAccess(frame) is { } held)
                    {
                        _pressedAccess = held;
                        _pressedAnswer = key;
                    }
                    revealing = false;
                };
                key.FocusExited += () => { if (_pressedAnswer == key) CancelAnswerPress(); };
                key.GuiInput += input => {
                    // Use the event's button-local position, not the latest
                    // sampled pointer. A queued out-and-back drag still cancels.
                    if (input is InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true })
                        vk = 0;
                    if (input is InputEventMouseButton mouse && MouseVk(mouse.ButtonIndex) is > 0 and var button &&
                        (surface is not null || mouse.ButtonIndex == MouseButton.Left))
                    {
                        if (mouse.Pressed)
                        {
                            down = mouse.Position;
                            vk = mouse.DoubleClick ? -1 : button;
                        }
                        else if (_pressedAnswer == key && (button != vk || mouse.Canceled ||
                            !new Rect2(Vector2.Zero, key.Size).HasPoint(mouse.Position) ||
                            mouse.Position.DistanceTo(down) > 8)) CancelAnswerPress();
                    }
                    if (input is InputEventMouseMotion motion && _pressedAnswer == key && vk != 0 &&
                        (!new Rect2(Vector2.Zero, key.Size).HasPoint(motion.Position) ||
                            motion.Position.DistanceTo(down) > 8)) CancelAnswerPress();
                    PageAnswers(input);
                };
            }
            if (abbreviated != null)
                RestoreDistinctKeys(abbreviated, frame.Choices.Length,
                    i => (_answerKeys[i].AccessibilityName, frame.Choices[i].Value),
                    (i, title) => _answerKeys[i].AccessibilityName = _answerKeys[i].TooltipText = title);
        }

        private void OpenNoticeArchive()
        {
            PauseDisplay();
            if (_readingNotice) _confirm.Hide();
            _notice.Show();
            _noticeBody.ScrollToLine(0);
            _noticeBody.GrabFocus();
            CancelGesture();
        }

        private void FollowNotice()
        {
            if (_question is not null)
            {
                _confirmBody.ScrollToParagraph(_promptParagraph);
                _confirmTitle.GrabFocus();
            }
            else _confirmBody.GetVScrollBar().Value = _confirmBody.GetVScrollBar().MaxValue;
            _confirmBody.Deselect();
            _noticeFollow = _question is null;
            _latestNotice.Hide();
        }

        private void ReadNotice(bool active)
        {
            if (_question is not null) return;
            var bar = _confirmBody.GetVScrollBar();
            _readingNotice = active;
            _confirmTitle.MouseFilter = _confirm.MouseFilter = _confirmBody.MouseFilter = bar.MouseFilter =
                active ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
            _confirm.MouseForcePassScrollEvents = false;
            _confirmBody.FocusMode = bar.FocusMode = active ? FocusModeEnum.All : FocusModeEnum.None;
            _confirmTitle.FocusMode = FocusModeEnum.None;
            _confirmBody.SelectionEnabled = active;
            _closeNotice.Visible = active;
            _pastNotice.Visible = active && _noticeLog.Count > 0;
            _latestNotice.Visible = active && bar.Value + bar.Page < bar.MaxValue - 1;
            _latestNotice.Text = _latestNotice.AccessibilityName = "回到最新";
            _noticeKey.Text = _noticeKey.AccessibilityName = active ? "收起" : "读本段";
            if (active)
            {
                PauseDisplay();
                _noticeFollow = false;
                _noticeTween?.Kill();
                _noticePhase = "hold";
                _confirm.Modulate = Colors.White;
                _confirmBody.GrabFocus();
            }
            else
            {
                _noticeFollow = true;
                _confirmBody.Deselect();
                _noticeTail = 0;
                if (_noticeKey.HasFocus() || _confirm.IsAncestorOf(GetViewport().GuiGetFocusOwner() ?? this))
                    FocusWait();
            }
            CancelGesture();
        }

        // A local resume button can only unpause an already-reviewed pending
        // step. The actual submission still goes through TickDisplayWait.
        private void ResumeDisplay()
        {
            if (_displayWait is not { } paused || !ReferenceEquals(paused.Frame, _frame) ||
                QuestionBlocksDisplay || _noticeSealed || !GetWindow().HasFocus() || !_owner.ScrollReady() ||
                DisplayControl(_frame) is not { } access || paused.Access is { } old && old != access) return;
            if (_readingNotice) ReadNotice(false);
            _resumeNotice.Hide();
            _displayPaused = false;
            _displayWait = (_frame, access, paused.Review, null);
            FocusWait();
        }

        // A timer may finish without a player receipt. This is display
        // continuity only, never authority to consume or skip a waiting frame.
        private static bool TimedDisplay(NativeFrame f) => f is { TimeoutMs: > 0,
            InputType: "Void" or "EnterKey" or "AnyKey", Choices.IsEmpty: true };

        // Bind a command to its first real report. Once the command has
        // returned, its sample is historical outside this execution root.
        // The document may still continue across that return (below).
        private long? NoticeAction(NativeFrame prior, NativeFrame next, bool redraw, bool question)
        {
            if (DedicatedMenu(next) || next.Region?.Action is not
                { RequestId: >= 0, FollowingRequestId: null, Source.Revision: DicePack } action ||
                _owner._displayEvidenceState is not { } state || !ReferenceEquals(state.State, next) ||
                !question && !SafeDisplayWait(next) && !TimedDisplay(next) ||
                question && _owner._noticeRoot is null ||
                state.Kojo?.CommandRequestId is long command && command != action.RequestId)
                return null;
            bool same = _noticeAction == action.RequestId && prior.Region?.Action is { } previous &&
                previous.RequestId == action.RequestId && previous.Source == action.Source &&
                previous.Function == action.Function && (action.After is null ||
                    _noticeExecution is long root && root == _owner._waitExecution);
            if (redraw) return same ? _noticeAction : null;
            if (TimerSuccessor(prior, next)) return same ? _noticeAction : null;
            if (next.Receipt is not { Outcome: "handled", Progress: "next-wait" } receipt ||
                !CardReceiptBinds(receipt, prior, next)) return null;
            if (same)
                return receipt.Value == "" && (SafeDisplayWait(prior) || TimedDisplay(prior)) ||
                    ReferenceEquals(prior, _question) && _answeredPrompt ? _noticeAction : null;
            if (prior.RequestId != action.RequestId || prior.Region is not { } region ||
                action.Function != "COM" + receipt.Value || action.Function != action.Source.Function ||
                region.Candidates.FirstOrDefault(c => c.Kind == "command" && c.Value == receipt.Value)
                    is not { Unambiguous: true, Source: { Function: "SHOW_USERCOM", Revision: DicePack } source } candidate ||
                candidate.Availability == "gate-denied" || (uint)candidate.ChoiceIndex >= (uint)prior.Choices.Length)
                return null;
            var choice = prior.Choices[candidate.ChoiceIndex];
            return choice.Value == receipt.Value && choice.Label == candidate.Label &&
                choice.Source == new NativeSource(source.File, source.Line, source.Function) ? action.RequestId : null;
        }

        private static bool TimerSuccessor(NativeFrame prior, NativeFrame next) =>
            TimedDisplay(prior) && next.RequestId > prior.RequestId &&
            (prior.Receipt is null ? next.Receipt is null : prior.Receipt.IntentId is Guid last &&
                next.Receipt?.IntentId == last);

        private bool ContinuesNotice(NativeFrame prior, NativeFrame next)
        {
            if (_owner._displayEvidenceState is not { } current || !ReferenceEquals(current.State, next)) return false;
            bool timer = TimerSuccessor(prior, next);
            if (!timer && (next.Receipt is not { } receipt || !CardReceiptBinds(receipt, prior, next))) return false;
            if (DedicatedMenu(next)) return false;
            if (_noticeReview is { } review && ReferenceEquals(review.Frame, prior) &&
                NativeDisplayContinuation.ExpectedSuccessor(review, current, _owner.DisplayInvocation) &&
                (!review.EntersQuestion || IsNativeConfirmation(next))) return true;
            if (_owner._reviewedDisplayStep is { Phase: NativeDisplayContinuation.Report.None } page &&
                ReferenceEquals(page.Previous, prior) &&
                ReferenceEquals(page.Frame, next)) return true;
            bool response = ReferenceEquals(prior, _question) && _answeredPrompt;
            if (!response && !timer && (!(SafeDisplayWait(prior) || TimedDisplay(prior)) ||
                next.Receipt is not { Value: "", Outcome: "handled", Progress: "next-wait" })) return false;

            // This is a visual stream, not a call stack. An acknowledged
            // display page (or a timer) can yield another report in an entirely
            // different callback. Empty refreshes and interposed role reading
            // retain the document too. Never use this to attach a new prompt,
            // carry a command identity, or authorize an input.
            bool display = SafeDisplayWait(next) || TimedDisplay(next);
            if (display && !IsNativeConfirmation(next) &&
                (_owner._scrollText.Length == 0 || _owner._hasRoleReading)) return true;
            if (_noticeRootId is not long from || _owner._noticeRoot is not long to ||
                !_owner._noticeOwned || !display && !IsNativeConfirmation(next)) return false;
            if (_owner.SharedNoticeScope(from, to).HasValue) return true;
            // Completed output of the previous execution can be flushed at
            // the first pause of the next execution. Continue the reading
            // surface only. Never import controls or an action across roots.
            return _noticeExecution is long old && old == _owner._firstNoticeExecution &&
                _owner._waitExecution.HasValue && _owner._returnsWithOutput;
        }

        // These controls have no input authority. Their positions follow the
        // laid-out paragraphs, including wraps, scroll and expanded answers.
        private readonly List<(int Paragraph, NativeSkillBar Data, ProgressBar Meter)> _skillBars = [];
        private Palette? _skillPalette;

        private void ReplaceSkillBars(int first, bool addPage)
        {
            while (_skillBars.Count > 0 && _skillBars[^1].Paragraph >= first)
            {
                _skillBars[^1].Meter.Free();
                _skillBars.RemoveAt(_skillBars.Count - 1);
            }
            if (!addPage || _owner._pageBars.Count == 0) return;
            foreach (var (paragraph, data) in _owner._pageBars)
            {
                var meter = new ProgressBar {
                    MouseFilter = MouseFilterEnum.Ignore, FocusMode = FocusModeEnum.None,
                    ShowPercentage = false, Step = 0, MaxValue = data.Maximum, Value = data.Current,
                    AccessibilityName = data.Caption, Visible = false
                };
                _systemBody.AddChild(meter);
                _skillBars.Add((first + paragraph, data, meter));
                _skillPalette = null;
            }
            _systemBody.QueueRedraw();
        }

        private void LayoutSkillBars()
        {
            if (_skillBars.Count == 0) return;
            var body = _systemBody.GetParsedText();
            int start = _segmentText.Length == 0 ? -1 : body.IndexOf(_segmentText, StringComparison.Ordinal);
            int shift = start <= 0 ? 0 : body[..start].Count(c => c == '\n');
            int font = _systemBody.GetThemeFontSize("normal_font_size");
            var look = CurrentLook;
            foreach (var (paragraph, data, meter) in _skillBars)
            {
                if (start < 0 || paragraph + shift >= _systemBody.GetParagraphCount())
                {
                    meter.Hide();
                    continue;
                }
                if (_skillPalette != look)
                {
                    var track = new Color(look.TrackBg, 1);
                    var fill = WorkbenchSurface.Legible(look.AccentText, track);
                    if (WorkbenchSurface.Contrast(track, Colors.Black) > WorkbenchSurface.Contrast(fill, Colors.Black))
                        (track, fill) = (fill, track);
                    meter.AddThemeStyleboxOverride("background", Box(track, look.ChromeBorder, 1, 5, 0, 0));
                    meter.AddThemeStyleboxOverride("fill", Box(fill, radius: 5, padX: 0, padY: 0));
                }
                float x = _song.GetStringSize(data.Caption, HorizontalAlignment.Left, -1, font).X + 24;
                float y = (float)(_systemBody.GetParagraphOffset(paragraph + shift) -
                    _systemBody.GetVScrollBar().Value) + (_song.GetHeight(font) - 12) / 2;
                float width = _systemBody.Size.X - x - 32;
                meter.Visible = width >= 40 && y + 12 > 0 && y < _systemBody.Size.Y;
                if (!meter.Visible) continue;
                meter.Position = new Vector2(x, y);
                meter.Size = new Vector2(width, 12);
            }
            _skillPalette = look;
        }

        private void TintNoticeBar(Palette look, VScrollBar bar)
        {
            if (!_noticeBarStyled)
            {
                var track = new Color(look.ChromeBg, 1);
                var thumb = Box(WorkbenchSurface.Legible(look.AccentText, track), radius: 4, padX: 8, padY: 8);
                bar.AddThemeStyleboxOverride("scroll", Box(track, look.ChromeBorder, 1, 4, 8, 3));
                bar.AddThemeStyleboxOverride("grabber", thumb);
                bar.AddThemeStyleboxOverride("grabber_highlight", thumb);
                bar.AddThemeStyleboxOverride("grabber_pressed", thumb);
                _noticeBarStyled = true;
            }
        }

        private void RememberNotice(NativeFrame frame, string page, bool toast)
        {
            var before = _noticeFrame;
            var bar = _systemBody.GetVScrollBar();
            TintNoticeBar(CurrentLook, bar);
            bool question = IsNativeConfirmation(frame);
            bool wasQuestion = _question is not null && !_interactionPrompt.Visible;
            bool branch = before is not null && before.SessionId == frame.SessionId &&
                before.LoadEpoch == frame.LoadEpoch && before.ContentEpoch == frame.ContentEpoch;
            _restoredNotice = before is not null && before.SessionId == frame.SessionId &&
                (before.LoadEpoch != frame.LoadEpoch || _restoredNotice && before.RequestId == frame.RequestId);
            if (!branch)
            {
                _segmentId = 0;
                _noticeEnters = _noticeExits = 0;
                _noticeTween?.Kill();
                _noticeLog.Clear();
                _renderedNotice = null;
                _returnToReader = false;
                ReplaceSkillBars(0, false);
                _readingNotice = false;
                _notice.Hide();
                _confirm.Hide();
                _segmentText = _noticePages = "";
                _noticePhase = "hidden";
                _noticeHadQuestion = _noticeAsked = false;
            }
            if (_restoredNotice) page = "";
            bool redraw = branch && before!.RequestId == frame.RequestId &&
                before.SourceFile == frame.SourceFile && before.SourceLine == frame.SourceLine &&
                before.FunctionName == frame.FunctionName;
            var action = branch ? NoticeAction(before!, frame, redraw, question) : null;
            bool sameAction = action.HasValue && action == _noticeAction;
            // A shared event loop can retain the reading stream, but does
            // not authorize attaching a sibling question to that document.
            bool samePromptScope = !question || ReferenceEquals(frame, _owner._characterPrompt) ||
                _previousOwner is long scope && _owner._promptOwner is long prompt &&
                NativeDisplayContinuation.InScope(prompt, scope, _owner.DisplayInvocation) ||
                _noticeReview is { EntersQuestion: true } step && _owner._displayEvidenceState is { } state &&
                    NativeDisplayContinuation.ExpectedSuccessor(step, state, _owner.DisplayInvocation);
            bool continued = branch && samePromptScope && (sameAction || action is null &&
                (redraw || !_noticeSealed && ContinuesNotice(before!, frame)));
            if (_displayWait?.Review is { Phase: not NativeDisplayContinuation.Report.None } report &&
                (report.Phase == NativeDisplayContinuation.Report.Result && action is null ||
                 _playedReport is { } played && played.Session == frame.SessionId && played.Load == frame.LoadEpoch &&
                 played.Content == frame.ContentEpoch && played.Request >= frame.RequestId))
                _displayWait = null;
            bool carry = continued && _hasNoticePage;
            bool interaction = question && ReferenceEquals(frame, _owner._characterPrompt);
            bool present = carry || !interaction && question || toast && page.Length > 0;
            if (!toast && !question) page = "";
            // A character question can be the first wait, before the event
            // has any system text. Its no-autoplay latch still belongs to it.
            if (!continued) _noticeHadQuestion = _noticeAsked = false;
            else if (!question && !redraw && _displayWait?.Review is
                { Phase: NativeDisplayContinuation.Report.StatusBulletin, PauseOrigin: not null } fresh &&
                ReferenceEquals(fresh.Frame, frame))
                _noticeAsked = false; // The answered invocation ended before this verified status execution.
            else if (!question && !redraw && _answeredPrompt && ReferenceEquals(before, _question) &&
                _displayWait?.Review is { Phase: NativeDisplayContinuation.Report.StageEntry } stage &&
                ReferenceEquals(stage.Previous, before) && ReferenceEquals(stage.Frame, frame))
            {
                // This exact answer has settled and the VM has entered a separately
                // reviewed display phase. Keep the original document and scroll.
                _noticeAsked = false;
            }
            if (!carry) _returnToReader = false;
            if (branch && !carry && _liveNotice.Length > 0)
            {
                _noticeLog.Enqueue(_liveNotice);
                _renderedNotice = null;
            }
            _hasNoticePage = present;
            _noticeFrame = frame;
            _noticeAction = action;
            _noticeReview = _owner._reviewedDisplayStep;
            _noticeRootId = _owner._noticeOwned ? _owner._noticeRoot : null;
            _noticeExecution = _owner._waitExecution;
            _previousOwner = _owner._promptOwner;
            _resumeNotice.Visible = _displayPaused && _displayWait.HasValue && !question;

            if (!present && !interaction)
            {
                _liveNotice = toast ? page : "";
                _noticeSealed = true;
                BindConfirmation(frame, "");
                if (!branch || HomeMenu(frame) || BrowsingItems)
                {
                    _noticeTween?.Kill();
                    _confirm.Hide();
                    _noticePhase = "hidden";
                    _readingNotice = false;
                }
                else if (wasQuestion)
                {
                    // Retire only the executable row. Leave the answered text
                    // readable until it reaches the end like any other segment.
                    _confirmTitle.Text = "本次事件";
                    _confirmBody.Text = _segmentText;
                    _confirm.Size = new Vector2(780, _confirmBody.Size.Y + 68);
                    _noticeTail = 0;
                    ReadNotice(false);
                }
                return;
            }
            double offset = carry ? bar.Value : 0;
            bool leavingRole = _interactionPrompt.Visible;
            bool reading = carry && (_readingNotice || _returnToReader);
            if (!carry)
            {
                _noticePages = "";
                _segmentId = _owner._noticeFirst;
                _noticeEnters = _noticeExits = _noticePagesShown = 0;
                _latestNotice.Hide();
                _noticeFollow = true;
                _readingNotice = false;
            }
            else if (!redraw) _noticePages = _segmentText;
            if (question && !interaction && page.Length == 0 && (!carry || !redraw))
                page = !string.IsNullOrWhiteSpace(_owner._scrollText) ? _owner._scrollText :
                    FreeAnswer(frame) ? AnswerHint(frame) : "请选择。";
            string previous = _segmentText;
            _segmentText = _liveNotice = carry && redraw && page.Length == 0 ? previous :
                _noticePages.Length == 0 ? page : page.Length == 0 ? _noticePages : _noticePages + "\n" + page;
            int pageStart = _noticePages.Length == 0 ? 0 : 1 + _noticePages.Count(c => c == '\n');
            if ((!carry || !redraw) && page.Length != 0) ++_noticePagesShown;
            if (!carry || !redraw || page.Length != 0)
                ReplaceSkillBars(pageStart, page.Length > 0 && page == _owner._scrollNotice);
            _promptParagraph = interaction ? 0 : _owner._askParagraph + pageStart;
            _noticeHadQuestion |= question;
            _noticeAsked |= question;
            _noticeSealed = !question && !action.HasValue && !SafeDisplayWait(frame) && !TimedDisplay(frame);
            if (question || QuestionBlocksDisplay)
            {
                _displayWait = null;
                _resumeNotice.Hide();
            }
            if (_displayWait.HasValue)
            {
                _systemBody.QueueRedraw();
                if (reading) PauseDisplay();
            }
            // No re-layout, visibility change, timer reset or scroll jump on
            // an intervening dialogue-only wait. Its ADV text remains independent.
            if (carry && !question && _question is null && previous == _segmentText) return;
            if (!carry || previous != _segmentText) _noticeTail = 0;
            // Story reading can hide the card without ending its document.
            // A real question owns its visibility through BindConfirmation.
            bool suspended = carry && (_noticePhase is "exit" or "hidden");
            if (suspended && !question && previous != _segmentText)
            {
                _noticeTween?.Kill();
                _confirm.Modulate = Colors.White;
                _noticePhase = "hold";
                _confirm.Show();
            }
            if (question && !interaction) _latestNotice.Visible = reading && frame.TimeoutMs <= 0;
            BindConfirmation(frame, interaction ? _owner._characterQuestion : _segmentText);
            if (question && !interaction)
            {
                _readingNotice = false;
                _noticePhase = "hold";
                _closeNotice.Hide(); _pastNotice.Hide();
                _latestNotice.Text = _latestNotice.AccessibilityName =
                    FreeAnswer(frame) ? "需要填写 · 查看问题" : "需要选择 · 查看问题";
                if (_latestNotice.Visible) bar.Value = offset;
                _confirmBody.SelectionEnabled = true;
                _noticeFollow = false;
                return;
            }
            _latestNotice.Position = new Vector2(260, 7);
            _systemTitle.Size = new Vector2(232, 34);
            _systemTitle.Text = "本次事件";
            // Do not enlarge and shrink the viewport around an append:
            // changing the page height can clamp an active reading offset.
            if (!carry || wasQuestion) _systemBody.Size = new Vector2(732, 148);
            if (carry && !wasQuestion && _segmentText.StartsWith(previous, StringComparison.Ordinal))
            {
                if (_segmentText.Length > previous.Length) _systemBody.AddText(_segmentText[previous.Length..]);
            }
            else _systemBody.Text = _segmentText;
            int height = Math.Clamp(_systemBody.GetContentHeight() + 6, 38, 148);
            _systemBody.Size = new Vector2(732, height);
            _confirm.Size = new Vector2(780, height + 68);
            _confirm.Position = new Vector2(570, 454);
            bar.Value = offset;
            if (interaction)
            {
                // A simultaneous system report belongs to the same document
                // and archive. Only the actual role prompt gets the answer row.
                _returnToReader = reading;
                _readingNotice = false;
                _systemBody.MouseFilter = _systemTitle.MouseFilter = bar.MouseFilter = MouseFilterEnum.Ignore;
                _systemBody.FocusMode = _systemTitle.FocusMode = bar.FocusMode = FocusModeEnum.None;
                _systemBody.SelectionEnabled = false;
                _latestNotice.Hide(); _resumeNotice.Hide(); _pastNotice.Hide(); _closeNotice.Hide();
                // A role-only question must not bring the old card back over the speaker.
                if (suspended && previous == _segmentText) _confirm.Hide();
                _noticePhase = _confirm.Visible ? "hold" : "hidden";
                if (present && !carry) ++_noticeEnters;
                return;
            }
            if (leavingRole && carry)
            {
                _returnToReader = false;
                ReadNotice(reading);
                bar.Value = offset;
            }
            else if (!carry || wasQuestion) ReadNotice(false);
            else if (reading && previous != _segmentText)
            {
                _latestNotice.Text = _latestNotice.AccessibilityName = "有新内容 · 回到最新";
                _latestNotice.Show();
            }
            if (carry) return;
            _noticeTween?.Kill();
            _confirm.Modulate = new Color(1, 1, 1, _still ? 1 : 0);
            _confirm.Show();
            ++_noticeEnters;
            _noticePhase = _still ? "hold" : "enter";
            if (!_still)
            {
                _noticeTween = CreateTween();
                _noticeTween.TweenProperty(_confirm, "modulate:a", 1f, .16);
                _noticeTween.TweenCallback(Callable.From(() => { _noticePhase = "hold"; }));
            }
        }

        private void TickNotice(float dt)
        {
            if (_notice.Visible || _question is not null || _noticePhase is "hidden" or "exit" ||
                !_confirm.Visible || !GetWindow().HasFocus() || OutsideDialog || _veil.Visible) return;
            if (_readingNotice && (!_noticeFollow || _confirmBody.GetSelectedText().Length != 0)) return;
            var bar = _confirmBody.GetVScrollBar();
            double end = Math.Max(0, bar.MaxValue - bar.Page);
            if (_noticeFollow && bar.Value < end) bar.Value = _still ? end : Math.Min(end, bar.Value + dt * _autoPace);
            if (_readingNotice) return;
            // AVG reading can take over inside an ongoing action. Retire only
            // the passive card, without sealing the action or advancing the wait.
            bool story = !Menu && ReferenceEquals(_noticeFrame, _frame) &&
                _frame.InputType is "EnterKey" or "AnyKey" && _original.Length > 0;
            if ((!_noticeSealed && !story) || bar.Value + 1 < end || _noticePhase != "hold" ||
                _pressedAnswer is not null)
            {
                _noticeTail = 0;
                return;
            }
            _noticeTail += dt;
            if (_noticeTail < 1.5) return;
            ++_noticeExits;
            _noticePhase = "exit";
            _noticeTween = CreateTween();
            if (!_still) _noticeTween.TweenProperty(_confirm, "modulate:a", 0f, .24);
            _noticeTween.TweenCallback(Callable.From(() => {
                _confirm.Hide();
                _noticePhase = "hidden";
                _noticeKey.Text = _noticeKey.AccessibilityName = "消息";
            }));
        }

        private void LayoutNoticeBody()
        {
            float top = _baseEdit.Visible ? 86 : 52;
            _noticeBody.Position = new Vector2(20, top);
            _noticeBody.Size = _notice.Size - new Vector2(44, top + 34);
        }

        private string BindBaseEdit(NativeFrame frame, string status)
        {
            _baseEdit.Hide();
            if (frame.FunctionName != "CUSTOM_TERMINAL" || !frame.Choices.Any(c => BaseEditLabel(frame, c) is not null))
                return status;
            // CUSTOM_BASE_BUTTON emits two BASE_BAR rows. Both fill and empty
            // use U+2585; only the printed BASE / MAXBASE pair gives a ratio.
            var rows = new List<string>();
            for (var node = _owner._screen.Last; node != null && node.Value.Sequence > _owner._scrollStart; node = node.Previous)
                if (node.Value.Function == "CUSTOM_BASE_BUTTON" && node.Value.Raw.Contains('▅'))
                    rows.Add(ScrollText(node.Value.Raw));
            if (rows.Count != 2 || rows[0] == rows[1]) return status;
            rows.Reverse();
            var lines = status.Split('\n').ToList();
            for (int i = 0; i < rows.Count; ++i)
            {
                var match = System.Text.RegularExpressions.Regex.Match(rows[i],
                    @"^([^\s▅]{1,4})\s*▅{28}\s*\(\s*([0-9]{1,5})\s*/\s*([0-9]{1,5})\s*\)\s*\[－\]\s*\[＋\]$");
                if (!match.Success || !int.TryParse(match.Groups[2].Value, out int value) ||
                    !int.TryParse(match.Groups[3].Value, out int max) || max <= 0 || !lines.Remove(rows[i]))
                    return status;
                _baseText[i].Text = $"{match.Groups[1].Value}   {value} / {max}";
                _baseBars[i].Size = new Vector2(176 * Math.Clamp((float)value / max, 0, 1), 3);
            }
            _baseEdit.Show();
            return string.Join("\n", lines);
        }

        private void SyncStatusTools(NativeFrame frame)
        {
            // Timed travel reuses the theme, but the bound commands and location width can change.
            _tripKey.Position = new Vector2(_locPanel.Size.X + 8, 0);
            _tripKey.Visible = Menu && TripCommands().Any();
            // ApplyEvent already projected the player and target before binding this wait.
            bool home = HomeMenu(frame);
            bool atlas = AtlasMenu(frame);
            _allActions.Text = _allActions.AccessibilityName = !atlas ? PaperMenu ? "行动" : "全部选项" :
                !home ? "打开地图" :
                frame.FunctionName == "SET_MAINHOME" ? "继续选择地区" : "继续选择住处";
            var status = home ? "" : _owner._scrollNotice;
            RememberNotice(frame, status, !atlas && frame.FunctionName != "COM400" &&
                !frame.Choices.Any(c => c.Source?.Function == "SHOW_USERCOM"));
            if (!ReferenceEquals(_buttonIntent?.Frame, frame)) _buttonIntent = null;
            bool confirmation = _question is not null;
            bool timed = frame.TimeoutMs > 0;
            _historyKey.Disabled = _hideTextKey.Disabled = _logKey.Disabled = _settingsKey.Disabled = _artKey.Disabled = timed;
            _mapKey.Disabled = timed && !atlas;
            if (_interactionPrompt.Visible) _hideTextKey.Disabled = true;
            _actorKey.Disabled = timed || _focusPerson is null;
            _agent.Disabled = timed || atlas || confirmation;
            _allActions.Visible = !confirmation && (atlas ? !_veil.Visible : Menu && _options.Count > 0);
            _allActions.Disabled = !atlas && (!Menu || _options.Count == 0);
            _toolsKey.Visible = PaperMenu && _options.Any(o => o.Group == "工具");
            _itemLookup.Visible = _training && _options.Any(ItemText);
            _intent.Position = new Vector2(PaperMenu ? 948 : 1236, 664);
            _showText.Position = new Vector2(PaperMenu ? 1492 : 1580, 932);
            if (PaperMenu) FoldActions(_folded);
            _intentKey.Disabled = timed || confirmation;
            _hudAuthor.Disabled = _hudSettings.Disabled = _hudSystem.Disabled = timed;
            _noticeKey.Visible = !timed && !home && !confirmation;
            if (timed || home || confirmation) _notice.Hide();
            _noticeKey.Text = _readingNotice ? "收起" : _confirm.Visible && !confirmation ? "读本段" : "消息";
            _noticeKey.AccessibilityName = _noticeKey.Text;
            _noticeKey.Disabled = false;
            if (confirmation)
            {
                if (_intent.Visible) ToggleIntent(false);
                _answerToggle.Hide();
                bool mixed = FreeAnswer(frame) && !frame.Choices.IsEmpty;
                _mode.Text = _storyMode = mixed ? "选择或填写" : FreeAnswer(frame) ? "填写答案" : "需要选择";
                _hint.Text = mixed ? "点选答案或填写后提交" : FreeAnswer(frame) ? "填写后点提交" : "在提示卡中选择";
                if (frame.ButtonSurface?.BlankButtons > 0)
                {
                    _mode.Text = _storyMode = "鼠标或填写";
                    _hint.Text = "在提示卡里操作";
                }
                if (_interactionPrompt.Visible) _mode.Text = _storyMode = "人物互动";
            }
            bool hadBaseEdit = _baseEdit.Visible;
            string current = BindBaseEdit(frame, _liveNotice);
            if (hadBaseEdit != _baseEdit.Visible) LayoutNoticeBody();
            // Only a new message or a history mutation requires rebuilding the archive.
            if (_renderedNotice != current)
            {
                string archive = string.Join("\n\n", _noticeLog.Reverse());
                string body = current + (archive.Length == 0 ? "" :
                    (current.Length == 0 ? "" : "\n\n") + "之前的消息\n\n" + archive);
                if (string.IsNullOrWhiteSpace(body)) body = "还没有消息";
                if (_noticeBody.Text != body)
                {
                    var scrollbar = _noticeBody.GetVScrollBar();
                    double offset = _notice.Visible ? scrollbar.Value : 0;
                    _noticeBody.Text = body;
                    scrollbar.Value = offset;
                }
                _renderedNotice = current;
            }
            _playerKey.Disabled = timed || !_owner._playerInfo.Button.Visible;
            _saveKey.Disabled = timed || !HasCheckpointProfile;
        }

        private void SyncMuteKey()
        {
            bool? muted = _owner.ReadGameMute();
            _audioKey.Disabled = muted is null;
            _audioKey.Text = muted switch { true => "静音开", false => "静音关", null => "无声道" };
            _audioKey.AccessibilityName = muted switch { true => "开声", false => "静音", null => "无主声道" };
            if (muted is bool observed) SwitchInk(_audioKey, CurrentLook, observed);
            _audioKey.TooltipText = muted switch { true => "游戏已静音", false => "游戏声音已开启", null => "无主声道" };
            if (_muteMaster?.IsVisibleInTree() != true) return;
            _muteMaster.Disabled = muted is null;
            _muteMaster.Text = _muteMaster.AccessibilityName = muted is bool on ? "静音 · " + SwitchState(on) : "无主声道";
            if (muted is bool active) SwitchInk(_muteMaster, CurrentLook, active);
        }
    }
}
