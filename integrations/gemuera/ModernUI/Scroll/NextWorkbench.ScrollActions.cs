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
        private static readonly string[] NativeMarks = ["[ON]", "[OFF]", "[√]", "☐", "☑"];
        private readonly List<Button> _categories = [];
        private string _group = "";
        private Label _emptyGroup = null!, _shopEnergy = null!;
        private ColorRect _shopEnergyBar = null!;
        private Tween? _sideFade;
        private Button _allActions = null!, _moveTab = null!;
        private NativeChoice? _moveEntry, _timeEntry, _mindEntry;
        private bool _training, _shop, _folded;
        private bool PaperMenu => _training || _shop;
        private Button _toolsKey = null!, _itemLookup = null!, _intentAction = null!, _changeTarget = null!, _directory = null!;
        private const int ActionStart = 1220;
        private Control _paperActions = null!, _actionKeys = null!, _actorActions = null!, _selfActions = null!;
        private RegionPerson? _partner;
        private Label _menuHeading = null!, _roleTitle = null!, _selfTitle = null!, _noInteraction = null!;
        private ColorRect _sectionLine = null!;
        private readonly List<Button> _catalogue = [];
        internal static string? TrialDecoration(string label) => BetaDecoration(label);

        // Count the real destination, never the catalogue link that merely focuses it.
        internal int BetaMissingChoices
        {
            get
            {
                if (_frame is null) return 0;
                if (_question is not null && _confirm.IsVisibleInTree())
                    return _frame.Choices.Length - _answerKeys.Count(key =>
                        key.HasMeta("native_index") && key.IsVisibleInTree() && !key.Disabled &&
                        key.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count > 0);
                bool Wired(Button key) => !key.Disabled && !key.IsQueuedForDeletion() &&
                    key.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count > 0;
                var primary = BrowsingItems && _nav.Visible ? _categories[0] : _allActions;
                if (!Menu || !Wired(primary) || !primary.IsVisibleInTree()) return _frame.Choices.Length;
                EnsureCatalogue(_frame);
                int covered = 0;
                foreach (var option in _options)
                {
                    int i = option.Index;
                    if ((uint)i >= (uint)_frame.Choices.Length || !ReferenceEquals(_frame.Choices[i], option.Choice) ||
                        !ScrollOptionAllowed(_frame, option.Choice)) continue;
                    bool reachable = !PaperMenu || _paperActions.Visible || _folded;
                    if (ReferenceEquals(option.Choice, _inventoryEdge))
                        reachable &= BrowsingItems ? Wired(primary) : _itemLookup.IsVisibleInTree() && Wired(_itemLookup);
                    else if (ReferenceEquals(option.Choice, _moveEntry))
                        reachable &= _moveTab.Visible && Wired(_moveTab);
                    else if (OnActionPanel(option))
                        reachable &= _rows.Any(key => key.Visible && Wired(key) && key.HasMeta("native_index") &&
                            key.GetMeta("native_index").AsInt32() == PanelIndex(option));
                    else
                        reachable &= i < _catalogue.Count && Wired(_catalogue[i]) &&
                            _catalogue[i].GetParent() == CardHost(option) && _catalogue[i].HasMeta("native_index") &&
                            _catalogue[i].GetMeta("native_index").AsInt32() == i &&
                            _catalogue[i].GetMeta("native_value").AsString() == option.Choice.Value &&
                            (!PaperMenu || (option.Group == "工具" ? _toolsKey.IsVisibleInTree() && Wired(_toolsKey) :
                                _directory.Visible && Wired(_directory)));
                    if (reachable) covered++;
                }
                return _frame.Choices.Length - covered;
            }
        }

        private void SyncSideDimming()
        {
            if (!Menu || (!_left.Visible && !_right.Visible && !_paperActions.Visible)) return;
            float target = (_intent.Visible || _answer.HasFocus()) ? 0.56f : 1f;
            _sideFade?.Kill();
            _sideFade = null;
            void Fade(Control control, bool children = false)
            {
                if (!control.Visible || (children ? control.Modulate : control.SelfModulate).A == target) return;
                if (!_still)
                {
                    _sideFade ??= CreateTween().SetParallel(true);
                    _sideFade.TweenProperty(control, children ? "modulate:a" : "self_modulate:a", target, .18);
                }
                else if (children) control.Modulate = new Color(1, 1, 1, target);
                else control.SelfModulate = new Color(1, 1, 1, target);
            }
            Fade(_left, children: true);
            // Fade the action panel itself, never an ancestor of a status label.
            Fade(_right);
            foreach (var row in _rows)
                if (!row.HasMeta("native_checked") && !row.HasMeta("location_modes") &&
                    (PaperMenu ? _paperActions : _right).IsAncestorOf(row))
                    Fade(row);
        }

        private void BuildSides()
        {
            _left = CreateChrome(this, 16, 76, 196, 486, out _leftDeco, false);
            _left.Name = "BetaPeople";
            _right = CreateChrome(this, 1556, 76, 348, 582, out _rightDeco, false);
            _right.Name = "BetaActions";
            _left.Hide(); _right.Hide();
            _left.AccessibilityName = "在场人物";
            _right.AccessibilityName = "当前可选行动";
            Control ListArea(Control panel, float x, float y, float width, float height)
            {
                panel.MouseForcePassScrollEvents = false;
                var port = At(panel, new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                    FollowFocus = true, MouseForcePassScrollEvents = false }, x, y, width, height);
                Control body = panel == _common ? new GridContainer { Columns = 3 } : new Control();
                body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                port.AddChild(body);
                port.GetVScrollBar().ValueChanged += _ => _actionPress = null;
                return body;
            }
            _sceneList = ListArea(_left, 12, 12, 172, 462);
            _sceneList.GetParent<ScrollContainer>().GetVScrollBar().ValueChanged += _ =>
            {
                _portraitPress = null;
                _sceneNamePress = null;
            };
            // Inside the original 211..1709 reading band. No additional panel, frame or scrim.
            _paperActions = At(_reading, new Control { Name = "PaperActions", Visible = false,
                ClipContents = true, MouseForcePassScrollEvents = false }, ActionStart, 18, 489, 258);
            AddRule(_paperActions, 0, 0, 1, 258);
            _common = At(_paperActions, new Control(), 0, 0, 489, 170);
            BuildDirectory();
            _roleTitle = AddLabel(_common, "", 16, 0, 172, 34, 19, _accentLabels);
            _actorActions = ListArea(_common, 16, 38, 473, 40);
            _noInteraction = AddLabel(_actorActions, "当前没有可用互动", 0, 0, 146, 34, 17, _mutedLabels);
            _sectionLine = AddRule(_common, 16, 83, 473);
            _selfTitle = AddLabel(_common, "自己行动", 16, 88, 142, 34, 19, _accentLabels);
            _shopEnergy = AddLabel(_common, "", 295, 0, 188, 28, 16, _inkLabels);
            _shopEnergyBar = Meter(_common, 295, 29, 184);
            _selfActions = ListArea(_common, 16, 126, 473, 42);
            _emptyGroup = AddLabel(_selfActions, "暂无其他常用行动", 0, 0, 146, 34, 17, _mutedLabels);
            _emptyGroup.CustomMinimumSize = _noInteraction.CustomMinimumSize = new Vector2(146, 34);
            _actionKeys = At(_right, new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 280, 582);
            BuildInventoryTabs();
            _targetList = ListArea(_right, 14, 60, 320, 418);
            _targetList.GetParent<ScrollContainer>().GetVScrollBar().ValueChanged += _ => _sidePress = null;
            _menuHeading = AddLabel(_right, "", 22, 8, 220, 36, 22, _accentLabels);
            _menuHeading.AddThemeFontOverride("font", _bold);
            _optionCount = AddLabel(_right, "", 248, 8, 78, 36, 17, _mutedLabels, true, HorizontalAlignment.Right);
            AddRule(_right, 14, 51, 320);
            _changeTarget = KeyButton(_actionKeys, "切换对象", 12, 486, 120, 36, () => OpenGroup("切换对象"));
            _directory = KeyButton(_actionKeys, "其他指令", 142, 486, 126, 36, () => {
                if (PaperMenu) OpenList(false, _directoryView.Visible ? "行动" : "全部");
                else OpenGroup("其他指令");
            });
            _intentAction = KeyButton(_actionKeys, "意图", 12, 532, 256, 38, () => ToggleIntent(!_intent.Visible));
        }

        private static bool ItemText(Option item) => item.Choice.Source?.Function == "SHOW_USERCOM" &&
            (item.Title.Contains("道具") || item.Title.Contains("物品") ||
             item.Title.Contains("能力") || item.Title.Contains("装备"));

        // SHOW_SHOP returns before the built-in wait. Bind the printed choices, not a guessed caller.
        private static bool ShopPrinter(NativeChoice choice) =>
            choice.Source is { Function: "SHOW_SHOP", File: "N01-415.ir39", Line: > 8 } && IsInventoryPacket(choice);

        internal static bool ShopMenu(NativeFrame frame) =>
            frame is { EngineState: "WaitInput", FunctionName: "" or "SHOW_SHOP", InputType: "IntValue",
                AtBuiltInTitle: false, TimeoutMs: < 0, RequestId: >= 0, DecisionId.Length: > 0 } &&
            frame.Choices.Any(ShopPrinter) && !AtlasMenu(frame);

        private string GroupOf(NativeFrame frame, NativeChoice choice, int index, bool decoration)
        {
            if ((frame.Region ?? UnmappedRegion).Candidates.Any(c => c.Kind == "target" && c.ChoiceIndex == index) ||
                choice.Source?.Function is "TARGET_CHANGE" or "INFO_TARGET_BUTTON") return "切换对象";
            if (decoration) return "其他指令";
            if (_shop)
            {
                if (ReferenceEquals(choice, _inventoryEdge)) return "物品";
                if (ShopPrinter(choice))
                {
                    if (choice.Value == "100") return "日常";
                    if (ReferenceEquals(_owner._scrollWait, frame) && _owner._shopTools.Contains(index)) return "工具";
                }
                return "其他指令";
            }
            if (!_training) return "其他指令";
            if (ReferenceEquals(choice, _moveEntry)) return "移动";
            if (LocationModeKey(frame, choice) is not null)
            {
                int bit = choice.Value == "996" ? 14 : 13;
                if (frame.World?.Values.Any(w => w is { Key: "commandFilterBits", Variable: "FLAG",
                        Indices: [1026], Available: true }) == true &&
                    NativeStatus.ReadNumber(frame, "commandFilterBits") is long mask && (mask & (1L << bit)) != 0)
                    return "其他指令";
                return "工具";
            }
            // Reuse the same observed target, command and gate as the conversation view.
            if (choice.Source?.Function == "SHOW_USERCOM" && choice.Value == "300" &&
                BindObservedConversation(frame, (frame.Region ?? UnmappedRegion).People.FirstOrDefault(p => p.IsTarget)?.Id)
                    is { Choice: var talk } && talk.ChoiceIndex == index && talk.Label == choice.Label)
                return "交流";
            // The common direct actions of the reviewed N01 command table belong near the dialogue.
            // The displayed live choice still owns its original selection; this is placement only.
            if (choice.Source is { Function: "SHOW_USERCOM", File: "N01-1059.ir39", Line: > 0 } source &&
                InteractionMap.TrainingGroup(choice.Value, NativeRegion.Resolve(source)?.Revision,
                    frame.Choices.Count(c => c.Value == choice.Value), _partner is not null) is { } group)
                return group;
            if (ReferenceEquals(choice, _timeEntry) && choice.Source?.Function == "SHOW_USERCOM") return "日常";
            return "其他指令";
        }

        private static NativeChoice? ShortcutChoice(NativeFrame frame, string? value)
        {
            var choices = frame.Choices.Where(c => c.Value == value).Take(3).ToArray();
            if (choices is [var only] && IsTrainingShortcut(only)) return only;
            // Only this documented pair is two renderings of one command.
            return value == "999" && choices.Length == 2 && choices.All(IsTrainingShortcut) &&
                choices.Count(c => c.Source?.Function == "SHOW_USERCOM") == 1
                ? choices.First(c => c.Source?.Function == "SHOW_USERCOM") : null;
        }

        private bool IsTimeEntry(NativeChoice choice) => ReferenceEquals(choice, _timeEntry) ||
            _timeEntry?.Value == "999" && choice.Value == "999" && IsTrainingShortcut(choice);

        private bool OnActionPanel(Option option) => PaperMenu && (option.Group == "日常" ||
            IsTimeEntry(option.Choice) || _partner is not null && (option.Interaction || ReferenceEquals(option.Choice, _mindEntry)));

        private int PanelIndex(Option option) => IsTimeEntry(option.Choice)
            ? _options.First(o => ReferenceEquals(o.Choice, _timeEntry)).Index : option.Index;

        private void FoldActions(bool fold)
        {
            _folded = fold;
            if (!fold && !_reading.Visible) SetReadingVisible(true);
            _paperActions.Visible = !fold;
            _nav.Visible = _training && !fold;
            SyncAnswerBarVisibility();
            _allActions.Text = _allActions.AccessibilityName = fold ? "行动" : "收起行动";
        }

        private static bool IsTrainingShortcut(NativeChoice choice)
        {
            if (choice.Source is not { File.Length: > 0, Line: > 0 } source) return false;
            string label = choice.Label.Trim();
            const string activeHypnosis = "[常識改変中(強度:";
            return (choice.Value, source.Function) switch {
                ("355", "PRINTBUTTON_EX" or "INFO_TIMESTOP") => label == "[時間停止可]",
                ("355", "SHOW_USERCOM") => label == "時間停止[355]",
                ("999", "PRINTBUTTON_EX" or "INFO_TIMESTOP") => label == "[時間停止中]",
                ("999", "SHOW_USERCOM") => label == "時間停止解除[999]",
                ("996", "SHOW_USERCOM") => label is "自動掃除[996]" or "自动扫除[996]",
                ("666", "PRINTBUTTON_EX" or "INFO_TIMESTOP") => label is "[催眠発動可]" or "[常識改変発動可]" ||
                    label.StartsWith(activeHypnosis, StringComparison.Ordinal) && label.EndsWith(")]", StringComparison.Ordinal) &&
                    long.TryParse(label[activeHypnosis.Length..^2], out _),
                _ => false
            };
        }

        // Only the current fields printed by the corresponding binary menu
        // cases are evidence. Keep other modes and nested confirmations intact.
        private static bool? OptionSwitch(NativeFrame frame, NativeChoice choice, string label)
        {
            if (choice.Source is not { File.Length: > 0, Line: > 0 } source) return null;
            if (source.Function == "LOOK_AT" && choice.Value == "817")
                return label switch { "[動畫顯示-ON-]" => true, "[動畫顯示-OFF-]" => false, _ => null };
            if (frame.InputType != "IntValue" || source.Function != frame.FunctionName ||
                source.File != frame.SourceFile || source.Function is not ("OPTION" or "OPTION_画像表示詳細設定" or "SCHEDULE"))
                return null;
            int end = label.IndexOf(']');
            if (end <= 1 || label[0] != '[' || label[1..end].Trim() != choice.Value) return null;
            string row = label[(end + 1)..].Trim();
            if (source.Function == "SCHEDULE")
            {
                if (choice.Value is not ("3" or "4")) return null;
                return row.EndsWith("（現在：ON）", StringComparison.Ordinal) ? true :
                    row.EndsWith("（現在：OFF）", StringComparison.Ordinal) ? false : null;
            }
            if (source.Function == "OPTION_画像表示詳細設定")
                return (choice.Value, row) switch {
                    ("0", "- 画像显示") or ("8", "- 图像边框显示 ON") or ("9", "- 如果角色有巨乳以上的差分画像的话就显示") or
                    ("10", "- 显示追加特效") or ("11", "- 就寝後的自慰画像显示") or ("12", "- 顔絵附加信息有") or
                    ("13", "┬ 挿絵を表示する ON") or ("16", "└挿入中每回合的动画显示：[〇]") => true,
                    ("0", "- 画像不显示") or ("8", "- 图像边框显示 OFF") or ("9", "- 不显示巨乳差分画像") or
                    ("10", "- 不显示追加特效") or ("11", "- 就寝後的自慰画像不显示") or ("12", "- 顔絵附加信息无") or
                    ("13", "- 挿絵を表示する OFF") or ("16", "└挿入中每回合的动画显示：[×]") => false,
                    _ => null
                };

            // OPTION_SETNAME pads the name, then prints the current value.
            int colon = row.LastIndexOf('：');
            if (colon < 2 || !row.StartsWith("- ", StringComparison.Ordinal)) return null;
            (string on, string off) = choice.Value switch {
                "0" => ("会怀孕", "不会怀孕"),
                "2" or "3" or "4" or "9" or "21" or "22" or "26" => ("有", "无"),
                "5" => ("会告白", "不会告白"),
                "6" or "11" => ("会変化", "不会変化"),
                "7" => ("会喪失", "不会喪失"),
                "10" or "19" => ("是", "否"),
                "15" => ("不省略", "省略"),
                "18" => ("显示", "不显示"),
                "27" => ("增加", "不增加"),
                "28" => ("未入手的胖次也会显示", "仅显示入手的胖次"),
                "31" or "32" or "33" or "36" => ("有効", "無効"),
                "35" => ("許可", "禁止"),
                _ => ("", "")
            };
            string status = row[(colon + 1)..].Trim();
            return status.Length == 0 ? null : status == on ? true : status == off ? false : null;
        }

        private static string? LocationModeKey(NativeFrame frame, NativeChoice choice)
        {
            if (choice.Source is not { File.Length: > 0, Line: > 0 } source) return null;
            if (choice.Value is not ("20" or "995" or "996")) return null;
            string label = choice.Label.Trim();
            if (source.Function == "SHOW_USERCOM")
            {
                if (choice.Value == "996" && IsTrainingShortcut(choice)) return "autoCleanModes";
                if (choice.Value == "995" && label == "自動時停移動[995]") return "autoTimeMoveModes";
            }
            // OPTION 20 cycles both bits. SETUP_USERCOM_FILTER 995 only hides the shortcut.
            int colon = label.IndexOf('：');
            if (frame is { FunctionName: "OPTION", InputType: "IntValue" } && choice.Value == "20" &&
                source.Function == "OPTION" && source.File == frame.SourceFile &&
                label.StartsWith("[20] - ", StringComparison.Ordinal) && colon > 7 &&
                label[7..colon].Trim() == "自動時停移動")
                return "autoTimeMoveModes";
            return null;
        }

        private static string LocationModes(NativeFrame frame, string watch) =>
            NativeStatus.ReadNumber(frame, watch) is long flags && flags >= 0
                ? $"家中 {((flags & 2) != 0 ? "开" : "关")} · 外出 {((flags & 1) != 0 ? "开" : "关")}" : "状态未取得";

        // CUSTOM_BASE_BUTTON prints two pairs of otherwise identical +/- buttons.
        private static string? BaseEditLabel(NativeFrame frame, NativeChoice choice)
        {
            if (frame is not { FunctionName: "CUSTOM_TERMINAL", InputType: "IntValue" } ||
                choice.Source is not { Function: "CUSTOM_BASE_BUTTON", File.Length: > 0 } source ||
                source.File != frame.SourceFile) return null;
            return (choice.Value, choice.Label.Trim()) switch {
                ("1000", "[－]") => "减少体力上限", ("1001", "[＋]") => "增加体力上限",
                ("1002", "[－]") => "减少气力上限", ("1003", "[＋]") => "增加气力上限",
                _ => null
            };
        }

        internal static (NativeFrame? ColorFrame, HashSet<string>? Unique, bool Training)
            ReadChoiceSwitchContext(NativeFrame frame)
        {
            // Journal copies deliberately omit render-only data. Read the owner
            // snapshot only for the exact wait and button generation on screen.
            var colorFrame = frame is { InputType: "IntValue", DecisionId: not null } &&
                NextBridge.Latest is { TalentTextRgb: not null } live &&
                live.FunctionName == frame.FunctionName && live.SourceFile == frame.SourceFile &&
                live.SessionId == frame.SessionId && live.RequestId == frame.RequestId &&
                live.Revision == frame.Revision && live.DecisionId == frame.DecisionId &&
                live.LoadEpoch == frame.LoadEpoch && live.ContentEpoch == frame.ContentEpoch &&
                live.ButtonGeneration == frame.ButtonGeneration && live.Choices.Length == frame.Choices.Length
                ? live : null;
            var unique = colorFrame?.Choices.GroupBy(c => c.Value).Where(g => g.Count() == 1)
                .Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            bool training = colorFrame is not null && frame.Choices.Any(c => c.Source?.Function == "SHOW_USERCOM");
            return (colorFrame, unique, training);
        }

        internal static (bool? State, string Title) ProjectChoiceSwitch(NativeFrame frame, int index, string title,
            (NativeFrame? ColorFrame, HashSet<string>? Unique, bool Training) context)
        {
            var choice = frame.Choices[index];
            string label = choice.Label.Trim();
            bool? switched = OptionSwitch(frame, choice, label);
            var (colorFrame, unique, training) = context;
            if (switched is bool current) title = SwitchState(current) + " · " + title;
            if (colorFrame is { TalentTextRgb: { } colors } && colors.TryGetValue(index, out int rgb) &&
                colorFrame.Choices[index] == choice && unique?.Contains(choice.Value) == true &&
                choice.Source is { File.Length: > 0, Line: > 0 } origin)
            {
                if (frame.FunctionName == "CUSTOM_MENU" && origin.Function == "CUSTOM_TALENT_MENU" &&
                    origin.File == frame.SourceFile && rgb is 0x66FFFF or 0x969696)
                {
                    // Ranked values carry 【…】. The script already inverts 童貞.
                    int end = label.IndexOf(']');
                    string trait = label[(end + 1)..].Trim();
                    if (end > 1 && label[0] == '[' && label[1..end].Trim() == choice.Value &&
                        trait.Length > 0 && !trait.Contains('【') && !trait.Contains('】') &&
                        (choice.Value != "0" || trait == "処女") && (choice.Value != "1" || trait == "童貞"))
                    {
                        switched = rgb == 0x66FFFF;
                        title = trait + " · " + SwitchState(switched.Value);
                    }
                }
                else if (frame.FunctionName == "OPTION_DLC" && origin.Function == "DLCOPTIONPRINT" &&
                    rgb is 0x00FF00 or 0x994C00)
                {
                    switched = rgb == 0x00FF00;
                    title = SwitchState(switched.Value) + " · " + ChoiceCaption(frame, choice);
                }
                else if (origin.Function == "PRINTBUTTON_EXC" && int.TryParse(choice.Value, out int id))
                {
                    int open = label.LastIndexOf('[');
                    if (open > 0 && label.EndsWith(']') && label[(open + 1)..^1].Trim() == choice.Value)
                    {
                        if (frame.FunctionName == "OPTION_COMMAND_FILTER" && id is >= 0 and < 600 ||
                            frame.FunctionName == "OPTION_COUNTER_FILTER" && id is >= 0 and < 150)
                        {
                            switched = rgb == 0x777777;
                            title = (switched.Value ? "已过滤 · " : "未过滤 · ") + title;
                        }
                        else if (frame.FunctionName == "SETUP_USERCOM_FILTER" &&
                            id is >= 800 and <= 805 or 809 or 995 or 996)
                        {
                            // Visibility only, never the modes of the command itself.
                            switched = rgb != 0x777777;
                            title = (switched.Value ? "入口显示 · " : "入口隐藏 · ") + title;
                        }
                    }
                }
                else if (training && origin.Function == "PRINTBUTTON_EX" && (choice.Value, label) is
                    ("831", "[Ｖ]") or ("832", "[Ａ]") or ("835", "[奉仕]") or ("836", "[ＳＭ]") or
                    ("837", "[性騷擾]") or ("838", "[自動避孕套装备]") or ("839", "[家務]") or ("840", "[口上]"))
                {
                    switched = rgb != 0x777777;
                    title += " · " + SwitchState(switched.Value);
                }
            }
            return (switched, title);
        }

        internal static (bool? State, string Title) ProjectTimeStop(NativeFrame frame, NativeChoice choice,
            bool? switched, string title)
        {
            if (choice.Value is ("355" or "999") && IsTrainingShortcut(choice) &&
                NativeStatus.ReadNumber(frame, "timeStopped") is long stopped)
            {
                switched = stopped > 0;
                title = "时停" + SwitchState(switched.Value) + " · " + title;
            }
            return (switched, title);
        }

        // Display only. The command lists print a trailing key; menu prompts
        // also print padded leading keys. A residence's [room] is not its key.
        private static string ChoiceCaption(NativeFrame frame, NativeChoice choice) =>
            ChoiceCaption(frame, choice, out _);

        private static string ChoiceCaption(NativeFrame frame, NativeChoice choice, out bool strippedKey)
        {
            strippedKey = false;
            string text = ScrollText(choice.Label);
            // The built-in opening has an explicit contract. Never assign its
            // values to the independent, script-authored SYSTEM_TITLE.
            if (frame.AtBuiltInTitle && (text == choice.Value || text == "[" + choice.Value + "]") &&
                frame.Choices.Count(c => c.Value == choice.Value) == 1)
            {
                if (NativeDecision.BuiltInTitleInput(frame, false) == choice.Value) return "新游戏";
                if (NativeDecision.BuiltInTitleInput(frame, true) == choice.Value) return "读取存档";
            }
            if (choice.Source is not { File.Length: > 0, Line: > 0 } source ||
                !text.Contains('[') || choice.Value.Length == 0 || !choice.Value.All(char.IsAsciiDigit)) return text;
            // A printed key can be repeated at different sites. Strip its decoration
            // on this button only. Never merge, look up or submit by the printed key.
            bool shop = ShopMenu(frame) && IsInventoryPacket(choice);
            if (!shop && frame.Choices.Count(c => c.Value == choice.Value) != 1) return text;

            bool own = source.File == frame.SourceFile && source.Function == frame.FunctionName;
            bool command = shop || source.Function == "SHOW_USERCOM" ||
                source.Function is ("SHOW_SHOP" or "SHOW_ALLITEM") && ReferenceEquals(choice, InventoryEdge(frame));
            bool answer = own && (source.Function is "ASK_YN" or "ASK_CHOICES" or "SKIP_MOVE" ||
                IsAskMenu(frame) || frame.InputType is "IntButton" or "StrButton");
            bool menuKey = own && (IsNativeOpening(frame) ||
                source.Function is "OPTION" or "OPTION_画像表示詳細設定" or "SCHEDULE");
            bool filter = source.Function == "PRINTBUTTON_EXC" &&
                frame.FunctionName is "OPTION_COMMAND_FILTER" or "OPTION_COUNTER_FILTER" or "SETUP_USERCOM_FILTER";
            int end = text.IndexOf(']');
            int start = text.LastIndexOf('[');
            bool prefix = text[0] == '[' && end > 1 && text[1..end].Trim() == choice.Value;
            bool suffix = start > 0 && text.EndsWith(']') && text[(start + 1)..^1].Trim() == choice.Value;
            if (prefix == suffix) return text;
            string name;
            if (suffix && (command || filter || answer || menuKey))
                name = text[..start].TrimEnd();
            else if (prefix && (command || answer || HomeChoice(frame, choice) ||
                menuKey ||
                source.Function == "CUSTOM_TALENT_MENU" && frame.FunctionName == "CUSTOM_MENU" && source.File == frame.SourceFile ||
                source.Function == "DLCOPTIONPRINT" && frame.FunctionName == "OPTION_DLC"))
            {
                name = text[(end + 1)..].TrimStart();
                if (name.Length > 1 && name[0] == '-' && (char.IsWhiteSpace(name[1]) || char.IsLetter(name[1])))
                    name = name[1..].TrimStart();
                else if (source.Function == "引っ越し初期位置設定") return text;
            }
            else return text;
            // Only padding adjacent to the verified key. Never trim a cost, a minus sign or an inner rule.
            if (name.Length >= 3 && name[prefix ? 0 : name.Length - 1] is '-' or '=' or '─' or '━' or '═')
            {
                string body = prefix ? name.TrimStart(name[0]) : name.TrimEnd(name[^1]);
                if (name.Length - body.Length >= 3) name = body.Trim();
            }
            strippedKey = name.Any(char.IsLetter);
            return strippedKey ? name : text;
        }

        private static string AskChoiceCaption(NativeFrame frame, NativeChoice choice, string title, out bool active)
        {
            active = false;
            if (frame is not { FunctionName: "ASK_CHOICES", InputType: "IntValue" } ||
                choice.Source is not { Function: "ASK_CHOICES", File.Length: > 0 } source ||
                source.File != frame.SourceFile) return title;
            // Only the explicit active mark following the HTML_BUTTON key is evidence.
            const string mark = "(有効)";
            string label = choice.Label.Trim();
            int end = label.IndexOf(']');
            if (end <= 1 || label[0] != '[' || label[1..end].Trim() != choice.Value) return title;
            string body = label[(end + 1)..].TrimStart();
            if (!body.StartsWith(mark, StringComparison.Ordinal) || body.Length == mark.Length) return title;
            active = true;
            return "已启用 · " + (title.StartsWith(mark, StringComparison.Ordinal) ? title[mark.Length..].TrimStart() : title);
        }

        // Compare final captions across all pages, including state marks. Only
        // restore keys verified on this button. Never derive a key from its index.
        private static void RestoreDistinctKeys(List<int> abbreviated, int count,
            Func<int, (string Title, string Value)> read, Action<int, string> rename)
        {
            var titles = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (int i = 0; i < count; ++i)
            {
                var (title, value) = read(i);
                if (!titles.TryAdd(title, value) && titles[title] != value) titles[title] = null;
            }
            foreach (int i in abbreviated)
            {
                var (title, value) = read(i);
                if (titles[title] == null) rename(i, $"{title} [{value}]");
            }
        }

        private void BindOptions(NativeFrame frame)
        {
            _options.Clear();
            ClearDirectory();
            _directoryView.Hide();
            _common.Show();
            BindInventory(frame);
            bool atlas = AtlasMenu(frame);
            bool question = IsNativeConfirmation(frame);
            _shop = Menu && ShopMenu(frame);
            _training = !_shop && Menu && !atlas && !question &&
                frame.InputType is "IntValue" or "StrValue" && frame.DecisionId is not null &&
                frame.Choices.Any(c => c.Source is { Function: "SHOW_USERCOM", File.Length: > 0, Line: > 0 });
            _partner = _training && NativeStatus.ReadNumber(frame, "master") is long master &&
                (frame.Region ?? UnmappedRegion).People.Where(p => p.IsTarget).Take(2).ToArray() is [var target] &&
                target.Index != master ? target : null;
            _timeEntry = _training ? ShortcutChoice(frame, NativeStatus.ReadNumber(frame, "timeStopped") switch
                { 0 => "355", 1 => "999", _ => null }) : null;
            _mindEntry = _training ? ShortcutChoice(frame, "666") : null;
            ClearButtons(_catalogue);
            _moveEntry = !atlas && !question ? MovementEntry() : null;
            _moveTab.Disabled = _moveEntry is null;
            _moveTab.TooltipText = _moveEntry is null ? "当前无法移动" : ChoiceCaption(frame, _moveEntry);
            if (!question && (!atlas || HomeMenu(frame)) && !frame.Choices.IsEmpty)
                CollectMenuOptions(frame);
        }

        private void CollectMenuOptions(NativeFrame frame)
        {
            var switchContext = ReadChoiceSwitchContext(frame);
            List<int>? abbreviated = null;
            for (int index = 0; index < frame.Choices.Length; ++index)
            {
                var choice = frame.Choices[index];
                if (HomeMenu(frame) && !ScrollOptionAllowed(frame, choice)) continue;
                string? decoration = BetaDecoration(choice.Label);
                string label = choice.Label.Trim();
                bool strippedKey = false;
                string title = decoration is null ? ChoiceCaption(frame, choice, out strippedKey) : label[..4] + " " + decoration;
                if (strippedKey) (abbreviated ??= []).Add(_options.Count);
                bool active = false;
                bool? switched;
                // These four PRINTBUTTON_EX rows encode the hidden flag in a
                // paired arrow and sign. Other +/- controls can be one-shot actions.
                if (decoration is not null && choice.Source is { Function: "PRINTBUTTON_EX", File.Length: > 0 })
                {
                    string? tag = choice.Value switch {
                        "3000" => "[Palam]", "3001" => "[Status]", "3002" => "[Ex_COM]", "3003" => "[Look]", _ => null
                    };
                    if (tag is not null && label[4..].StartsWith(tag, StringComparison.Ordinal) &&
                        label[..4] is "▼[－]" or "▽[＋]")
                    {
                        active = label[0] == '▼';
                        title = decoration + (active ? " · 已展开" : " · 已收起");
                    }
                }
                if (frame.FunctionName == "ASK_CHOICES")
                    title = AskChoiceCaption(frame, choice, title, out active);
                if (_shop && choice.Source is { } printed && IsInventoryPacket(choice))
                    title = (printed.File, printed.Function, printed.Line, choice.Value, title) switch {
                        ("N01-415.ir39", "SHOW_SHOP", 123, "400", "OPTION") => "设置",
                        ("N01-415.ir39", "SHOW_SHOP", 134, "200", "SAVE") => "保存",
                        ("N01-415.ir39", "SHOW_SHOP", 135, "300", "LOAD") => "读取",
                        ("N01-415.ir39", "SHOW_SHOP", 138, "500", "UPDATE") => "更新",
                        ("N01-415.ir39", "SHOW_SHOP", 141, "501", "单独口上UPDATE") => "单独更新口上",
                        ("N01-1246.ir39", "SHOWKOJOSHOPBUTTON", 1403, "800", "口上切り替え") => "切换口上",
                        _ => title
                    };
                if (_shop && ReferenceEquals(_owner._scrollWait, frame) &&
                    _owner._shopTitles.TryGetValue(index, out string? shopTitle)) title = shopTitle;
                (switched, title) = ProjectChoiceSwitch(frame, index, title, switchContext);
                title = BaseEditLabel(frame, choice) ?? title;
                if (title.Length == 0) title = ScrollText(choice.Value);
                if (title.Length == 0) title = $"选项 {index + 1}";
                // Bring explicit native marks into view even when a long row clips its end.
                foreach (string mark in NativeMarks)
                    if (title.EndsWith(mark, StringComparison.Ordinal))
                    {
                        title = mark + " " + title[..^mark.Length].TrimEnd();
                        break;
                    }
                if (LocationModeKey(frame, choice) is string watch)
                    title += " · " + LocationModes(frame, watch);
                (switched, title) = ProjectTimeStop(frame, choice, switched, title);
                string group = GroupOf(frame, choice, index, decoration is not null);
                var option = new Option(choice, title, group == "交流", index, group, active, switched);
                _options.Add(option);
            }
            if (abbreviated != null)
                RestoreDistinctKeys(abbreviated, _options.Count,
                    i => (_options[i].Title, _options[i].Choice.Value),
                    (i, title) => _options[i] = _options[i] with { Title = title });
            // Embedded categories consult the native cards immediately. Other
            // menus already have live rows and build the catalogue in ShowOptions.
            if (PaperMenu) EnsureCatalogue(frame);
            if (_training)
            {
                // Keep these states while browsing inventory. An empty filter
                // must never issue the real return command just to show zero rows.
                foreach (var tab in _categories.Where(t => t.Text is "交流" or "日常" or "休憩"))
                {
                    bool available = _options.Any(o => InCategory(o, tab.Text) && !_catalogue[o.Index].Disabled);
                    UiButtons.Availability(tab, available, $"查看{tab.Text}指令", $"当前没有可用的{tab.Text}指令");
                }
            }
        }

        private (Button Key, Rect2 Bounds, long Epoch)? _actionPress;

        private void GuardAction(Button key, ScrollContainer? port, NativeFrame frame)
        {
            void Cancel() { if (_actionPress?.Key == key) _actionPress = null; }
            UiButtons.GuardPress(key, () =>
            {
                _actionPress = null;
                if (ReferenceEquals(_frame, frame) && _owner.ScrollReady() && !OutsideDialog && !ScrollModal &&
                    !key.Disabled && key.IsVisibleInTree() && (port is null || ChoiceVisibility.EnsureReadable(port, key)) &&
                    PlayerGestureEpoch() is long epoch)
                    _actionPress = (key, key.GetGlobalRect(), epoch);
            }, Cancel);
            key.VisibilityChanged += Cancel;
        }

        private bool AcceptAction(Button key, ScrollContainer? port, NativeFrame frame)
        {
            if (_actionPress is not { } press || press.Key != key) return false;
            _actionPress = null;
            return ReferenceEquals(_frame, frame) && _owner.ScrollReady() && !OutsideDialog && !ScrollModal &&
                !key.Disabled && key.IsVisibleInTree() && key.HasFocus() && key.GetGlobalRect() == press.Bounds &&
                (port is null || ChoiceVisibility.Readable(port, key)) && PlayerGestureEpoch() == press.Epoch;
        }

        private void EnsureCatalogue(NativeFrame frame)
        {
            if (_catalogue.Count != 0 || AtlasMenu(frame)) return;
            foreach (var option in _options)
            {
                var choice = option.Choice;
                string title = option.Title;
                var card = At(CardHost(option), new Button { Text = title, Visible = false, TooltipText = title,
                    AccessibilityName = title, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseDefaultCursorShape = CursorShape.PointingHand, MouseForcePassScrollEvents = true }, 0, 0, 0, 0);
                card.AddThemeFontOverride("font", _sans);
                bool locate = ReferenceEquals(choice, _moveEntry) || ReferenceEquals(choice, _inventoryEdge) ||
                    IsTimeEntry(choice) && !ReferenceEquals(choice, _timeEntry);
                if (locate)
                {
                    card.Text = card.AccessibilityName = card.TooltipText = "前往" +
                        (ReferenceEquals(choice, _moveEntry) ? "移动" : ReferenceEquals(choice, _inventoryEdge)
                            ? BrowsingItems ? "返回" : "物品" : title);
                    card.Disabled = !ScrollOptionAllowed(frame, choice);
                }
                else BindNativeKey(card, option, frame);
                var port = card.GetParent() == _directoryCards ? _directoryPort : _port;
                GuardAction(card, port, frame);
                card.Pressed += () => {
                    if (!AcceptAction(card, port, frame)) return;
                    if (locate) LocateAction(frame, option);
                    else _owner.DispatchScroll(frame, option.Choice);
                };
                _catalogue.Add(card);
            }
        }

        // Both commands have separate home and away bits. The VM chooses which to flip.
        private void BindLocationText(Button key, NativeFrame frame, string watch)
        {
            key.SetMeta("location_modes", true);
            if (NativeStatus.ReadNumber(frame, watch) is not long modes || modes < 0) return;
            bool card = key.GetParent() == _cards;
            bool move = watch == "autoTimeMoveModes";
            string title = (key.Text.StartsWith('★') ? "★" : "") + (move ? "自动时停移动" : "自动扫除");
            key.Text = "";
            if (card) key.SetMeta("cleaning_card", true);
            key.Draw += () => {
                var p = CurrentLook;
                int size = key.GetThemeFontSize("font_size");
                if (move && !card) size = Math.Min(size, 15);
                float w = key.Size.X, h = key.Size.Y;
                float baseline = _sans.GetAscent(size) - _sans.GetHeight(size) / 2;
                float split = card ? 4 : w * (move ? .48f : .4f);
                key.DrawString(_sans, new Vector2(4, (card ? h / 6 : h / 2) + baseline), title,
                    HorizontalAlignment.Center, card ? w - 8 : split - 4, size, key.Disabled ? p.Muted : p.Ink);

                // Opaque backing separates the two bits from hover and leaves the focus rim visible.
                Color light = new("#F8FAFC"), dark = new("#101820");
                bool darkPanel = WorkbenchSurface.Contrast(Colors.White, p.ChromeBg) >
                    WorkbenchSurface.Contrast(Colors.Black, p.ChromeBg);
                Color off = darkPanel ? dark : light, on = darkPanel ? light : dark;
                float top = card ? h / 3 : 4;
                float width = (w - split - 4) / (card ? 1 : 2), height = (h - top - 4) / (card ? 2 : 1);
                key.DrawRect(new Rect2(split, top, w - split - 4, h - top - 4), off);
                void Mode(string label, bool enabled, int index)
                {
                    float x = split + (card ? 0 : index * width), y = top + (card ? index * height : 0);
                    if (enabled) key.DrawRect(new Rect2(x + 1, y + 1, width - 2, height - 2), on);
                    key.DrawString(_sans, new Vector2(x, y + height / 2 + baseline), label + (enabled ? " 开" : " 关"),
                        HorizontalAlignment.Center, width, size, enabled ? off : on);
                }
                Mode("家中", (modes & 2) != 0, 0);
                Mode("外出", (modes & 1) != 0, 1);
            };
        }

        private void BindNativeKey(Button key, Option option, NativeFrame frame)
        {
            key.SetMeta("native_index", option.Index);
            if (_common.IsAncestorOf(key)) key.FocusEntered += () => _lastCommon = option.Index;
            key.SetMeta("native_value", option.Choice.Value);
            if (option.IsOn is bool state) key.SetMeta("native_checked", state);
            else if (option.Title.StartsWith("[ON]", StringComparison.Ordinal) || option.Title.StartsWith('☑'))
                key.SetMeta("native_checked", true);
            else if (option.Title.StartsWith("[OFF]", StringComparison.Ordinal) || option.Title.StartsWith('☐'))
                key.SetMeta("native_checked", false);
            else if (option.Active || option.Title.StartsWith("[√]", StringComparison.Ordinal))
                key.SetMeta("native_active", true);
            key.Disabled = !ScrollOptionAllowed(frame, option.Choice);
            if (LocationModeKey(frame, option.Choice) is string watch) BindLocationText(key, frame, watch);
        }

        private (Button Key, Option Option, Rect2 Bounds, long Epoch)? _sidePress;

        // An agent can take and return control between two UI frames without
        // changing the decision or the visible choices.
        private long? PlayerGestureEpoch() => NextWorkbench.PlayerGestureEpoch(_frame);
        private readonly List<(Button Key, Option Option)> _timedRows = [];

        private bool SideOption(Option option) =>
            !ReferenceEquals(option.Choice, _inventoryEdge) && option.Group != "切换对象" &&
            !ReferenceEquals(option.Choice, _moveEntry);

        // Only identical rows in the same order may survive. Recheck the live
        // permit even when the source label and value have not changed.
        private bool CanKeepTimedRows()
        {
            if (_timedRows.Count == 0 || _suggestions is { Length: > 0 }) return false;
            int i = 0;
            foreach (var option in _options)
            {
                if (!SideOption(option)) continue;
                if (i == _timedRows.Count) return false;
                var (key, prior) = _timedRows[i++];
                if (prior != option || !IsInstanceValid(key) || key.IsQueuedForDeletion() ||
                    key.GetParent() != _targetList || key.Disabled == ScrollOptionAllowed(_frame, option.Choice) ||
                    LocationModeKey(_frame, option.Choice) != null) return false;
            }
            return i == _timedRows.Count;
        }

        private bool RenewSide(NativeFrame next) =>
            !_owner._privacy && !_owner._transitioning && !OutsideDialog && !ScrollModal &&
            _frame is { FunctionName: "COM400", TimeoutMs: > 0 } prior && next.TimeoutMs == prior.TimeoutMs &&
            SameMapWait(prior, next) && KeyOf(prior).SameDecision(KeyOf(next)) &&
            next.RequestId > prior.RequestId && next.Revision > prior.Revision;

        private void BindTimedSide(Button key, Option option)
        {
            var port = _targetList.GetParent<ScrollContainer>();
            UiButtons.GuardPress(key, () =>
            {
                if (_owner.ScrollReady() && !OutsideDialog && !ScrollModal && !key.Disabled &&
                    ChoiceVisibility.EnsureReadable(port, key) && PlayerGestureEpoch() is long epoch)
                    _sidePress = (key, option, key.GetGlobalRect(), epoch);
            }, () => { if (_sidePress?.Key == key) _sidePress = null; });
            key.VisibilityChanged += () => { if (_sidePress?.Key == key) _sidePress = null; };
        }

        private void SubmitTimedSide(Button key)
        {
            if (_sidePress is not { } held || held.Key != key) return;
            _sidePress = null;
            if (PlayerGestureEpoch() != held.Epoch || key.Disabled || !key.HasFocus() || !key.IsVisibleInTree() ||
                key.GetGlobalRect() != held.Bounds ||
                !ChoiceVisibility.Readable(_targetList.GetParent<ScrollContainer>(), key)) return;
            var live = _options.FirstOrDefault(o => o.Index == held.Option.Index);
            if (live != null && live == held.Option) _owner.DispatchScroll(_frame, live.Choice);
        }

        // A name is a local inspection target. Portrait arrows still bind to a
        // single frame and must not inherit an earlier press.
        private sealed class SceneName(RegionPerson person)
        {
            internal RegionPerson Person = person;
            internal Button Key = null!;
            internal Label Count = null!;
        }
        private readonly List<SceneName> _sceneNames = [];
        private (SceneName Slot, ulong Started, Rect2 Bounds, long Epoch)? _sceneNamePress;

        private SceneName CreateSceneName(RegionPerson actor, string label, int y)
        {
            var slot = new SceneName(actor);
            var port = _sceneList.GetParent<ScrollContainer>();
            var row = slot.Key = KeyButton(_sceneList, label, 0, y, 154, 44, () => {
                if (_sceneNamePress is not { } press || press.Slot != slot) return;
                _sceneNamePress = null;
                if (!_sceneNames.Contains(slot) || !slot.Key.HasFocus() || PlayerGestureEpoch() != press.Epoch ||
                    slot.Key.GetGlobalRect() != press.Bounds || !ChoiceVisibility.Readable(port, slot.Key)) return;
                if (Time.GetTicksMsec() - press.Started >= 460) OpenActorMenu(slot.Person);
                else FocusActor(slot.Person);
            }, 17, _rows);
            void Cancel() { if (_sceneNamePress?.Slot == slot) _sceneNamePress = null; }
            UiButtons.GuardPress(row, () =>
            {
                _sceneNamePress = null;
                if (_owner.ScrollReady() && !OutsideDialog && !ScrollModal && !row.Disabled &&
                    ChoiceVisibility.EnsureReadable(port, row) && PlayerGestureEpoch() is long epoch)
                    _sceneNamePress = (slot, Time.GetTicksMsec(), row.GetGlobalRect(), epoch);
            }, Cancel);
            row.VisibilityChanged += Cancel;
            row.ClipText = true;
            row.TooltipText = label + " · 右键查看档案";
            row.MouseForcePassScrollEvents = true;
            row.GuiInput += e => {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } &&
                    !OutsideDialog && !ScrollModal && _owner.ScrollReady() && _sceneNames.Contains(slot))
                {
                    row.AcceptEvent(); OpenActorMenu(slot.Person);
                }
            };
            slot.Count = AddPortraitCount(row, y + 44);
            _sceneNames.Add(slot);
            return slot;
        }

        private void FillSides(bool renewSide = false, ProjectionTrace? timing = null)
        {
            _sideFade?.Kill();
            _sideFade = null;
            _paperActions.Visible = PaperMenu && !_folded;
            bool standalone = _question is not null || AtlasMenu(_frame);
            if (Menu && !standalone)
            {
                FillMenuSides(renewSide, timing);
                return;
            }

            // A prompt still retires every press and row from the old menu.
            // It needs neither character projection nor a new action grid.
            _sidePress = null;
            _timedRows.Clear();
            RetireSideRows(timing);
            if (!standalone && !_still && (_left.Visible || _right.Visible))
            {
                _sideFade = CreateTween().SetParallel(true);
                foreach (var side in new[] { _left, _right })
                    _sideFade.TweenProperty(side, "modulate:a", .12f, .20);
                _sideFade.Chain().TweenCallback(Callable.From(() => { _left.Hide(); _right.Hide(); }));
            }
            else { _left.Hide(); _right.Hide(); }
        }

        private void RetireSideRows(ProjectionTrace? timing, bool keepNames = false)
        {
            if (keepNames)
                foreach (var slot in _sceneNames) _rows.Remove(slot.Key);
            else { _sceneNamePress = null; _sceneNames.Clear(); }
            _portraitPress = null;
            _portraitRows.Clear();
            ClearButtons(_rows);
            SyncInventoryTabs();
            timing?.Part("clearRows");
        }

        private void FillMenuSides(bool renewSide, ProjectionTrace? timing)
        {
            var focus = IsInsideTree() ? GetViewport().GuiGetFocusOwner() as Button : null;
            int restore = focus is not null && _rows.Contains(focus) && focus.HasMeta("native_index")
                ? focus.GetMeta("native_index").AsInt32() : -1;
            var frame = _frame;
            bool timedSide = !PaperMenu && !BrowsingItems && frame is { FunctionName: "COM400", TimeoutMs: > 0 };
            bool keepRows = renewSide && timedSide && CanKeepTimedRows();
            // Retain only the physical controls. No old permit, frame or command is replayed.
            var held = renewSide && timedSide && !keepRows ? _sidePress : null;
            if (keepRows) _rows.RemoveAll(key => key.GetParent() == _targetList);
            else
            {
                _timedRows.Clear();
                if (held is { } old && !_rows.Remove(old.Key)) held = null;
                if (held == null) _sidePress = null;
            }
            var master = NativeStatus.ReadNumber(frame, "master");
            var people = (frame.Region ?? UnmappedRegion).People.Where(p => p.Index != master).ToArray();
            string ActorLabel(RegionPerson actor) =>
                $"{(actor == _focusPerson ? "◆" : "◇")} {actor.Name ?? "未具名"}　{ProjectObservedRelationships(actor)?.Affection?.ToString() ?? "—"}";
            bool keepNames = renewSide && timedSide && _sceneNames.Count == people.Length &&
                people.Select(p => p.Id).Distinct().Count() == people.Length;
            for (int i = 0; keepNames && i < people.Length; i++)
            {
                var slot = _sceneNames[i];
                var actor = people[i];
                keepNames = !string.IsNullOrEmpty(actor.Id) && slot.Person.Id == actor.Id &&
                    slot.Person.Index == actor.Index && slot.Person.Number == actor.Number &&
                    slot.Person.IsTarget == actor.IsTarget && _rows.Contains(slot.Key) && slot.Key.Text == ActorLabel(actor);
            }
            RetireSideRows(timing, keepNames);
            _left.Modulate = _right.Modulate = Colors.White;
            _left.Visible = people.Length != 0;
            _changeTarget.Visible = true;
            _right.Visible = !PaperMenu && !BrowsingItems && _options.Count > 0;
            Control host = PaperMenu ? _paperActions : _right;
            if (_actionKeys.GetParent() != host) _actionKeys.Reparent(host, false);
            _actionKeys.Size = host.Size;
            bool paired = _partner is not null;
            _roleTitle.Visible = _sectionLine.Visible = _actorActions.GetParent<ScrollContainer>().Visible = paired;
            int footer = _itemLookup.Visible ? 428 : 486;
            _changeTarget.Position = !PaperMenu ? new Vector2(14, footer) : paired ? new Vector2(366, 0) : new Vector2(16, 220);
            _changeTarget.Size = new Vector2(PaperMenu ? 120 : 156, 36);
            _changeTarget.Disabled = !_options.Any(o => o.Group == "切换对象" && ScrollOptionAllowed(frame, o.Choice));
            _directory.Position = PaperMenu ? new Vector2(paired ? 16 : 144, 220) : new Vector2(178, footer);
            _directory.Size = new Vector2(!PaperMenu ? 156 : paired ? 352 : 224, 36);
            bool opening = IsNativeOpening(frame) || frame.AtBuiltInTitle;
            bool settings = frame.FunctionName is "OPTION" or "OPTION_画像表示詳細設定" or "OPTION_DLC" or
                "OPTION_COMMAND_FILTER" or "OPTION_COUNTER_FILTER" or "SETUP_USERCOM_FILTER";
            _menuHeading.Text = opening ? "游戏标题" : settings ? "游戏设置" : "当前选项";
            bool menuOnly = !PaperMenu && (opening || settings) && _changeTarget.Disabled;
            _directory.Visible = _changeTarget.Visible = _intentAction.Visible = !menuOnly;
            _optionCount.Text = _options.Count + " 项";
            int inset = !PaperMenu && _itemLookup.Visible ? 58 : 0;
            _right.Position = new Vector2(1556, 76 + inset);
            _right.Size = new Vector2(348, 582 - inset);
            if (!PaperMenu) _actionKeys.Size = _right.Size;
            _targetList.GetParent<ScrollContainer>().Size = new Vector2(320, (menuOnly ? 510 : 418) - inset);
            if (!PaperMenu) _directory.Text = _directory.AccessibilityName = "其他指令";
            _intentAction.Position = PaperMenu ? new Vector2(376, 220) : new Vector2(14, footer + 46);
            _intentAction.Size = new Vector2(PaperMenu ? 110 : 320, 36);
            int selfTop = paired ? 88 : 0;
            if (PaperMenu)
            {
                SyncDirectoryKeys();
                _roleTitle.Text = _roleTitle.TooltipText = "角色互动 · " + _partner?.Name;
                _selfTitle.Text = _shop ? "起床准备" : "自己行动";
                _selfTitle.Position = new Vector2(16, selfTop);
                _shopEnergy.Hide();
                _shopEnergyBar.GetParent<Control>().Hide();
                if (_shop && NativeStatus.ReadNumber(frame, "energy") is long energy &&
                    NativeStatus.ReadNumber(frame, "energyMax") is long maximum && maximum > 0)
                {
                    _shopEnergy.Text = $"精力  {energy} / {maximum}";
                    _shopEnergyBar.Size = new Vector2(184 * Math.Clamp((float)energy / maximum, 0f, 1f), 3);
                    _shopEnergy.Show();
                    _shopEnergyBar.GetParent<Control>().Show();
                }
                var port = _selfActions.GetParent<ScrollContainer>();
                port.Position = new Vector2(16, selfTop + 38);
                port.Size = new Vector2(473, 130 - selfTop);
                void Shortcut(NativeChoice? choice, string label, int top)
                {
                    var option = _options.FirstOrDefault(o => ReferenceEquals(o.Choice, choice));
                    Button key = null!;
                    key = KeyButton(_common, label, top == 0 && paired ? 190 : 316, top, 166, 34, () => {
                        if (option is not null && AcceptAction(key, null, frame))
                            _owner.DispatchScroll(frame, option.Choice);
                    }, 17, _rows);
                    if (option is not null)
                    {
                        GuardAction(key, null, frame);
                        BindNativeKey(key, option, frame);
                    }
                    else key.Disabled = true;
                    bool insufficient = label == "催眠" && option is null &&
                        NativeStatus.ReadNumber(frame, "timeStopped") == 0 &&
                        NativeStatus.ReadNumber(frame, "hypnosisStrength") == 0 &&
                        NativeStatus.ReadNumber(frame, "tsp") is long points && points < 500;
                    if (key.Disabled) key.Text = label + (insufficient ? " · TSP 不足" : " · 当前不可用");
                    key.AccessibilityName = key.Text;
                    key.TooltipText = option?.Title ?? key.Text;
                }
                if (paired) Shortcut(_mindEntry, "催眠", 0);
                if (_training) Shortcut(_timeEntry, _timeEntry?.Value switch {
                    "355" => "开启时停", "999" => "解除时停", _ => "时停" }, selfTop);
            }
            timing?.Part("sideLayout");
            _left.Size = _leftDeco.Size = new Vector2(196, Math.Min(486, 24 + PersonRowHeight * people.Length));
            _sceneList.GetParent<ScrollContainer>().Size = new Vector2(172, _left.Size.Y - 24);
            int y = 0;
            for (int i = 0; i < people.Length; i++)
            {
                var actor = people[i];
                var slot = keepNames ? _sceneNames[i] : CreateSceneName(actor, ActorLabel(actor), y);
                if (keepNames)
                {
                    slot.Person = actor;
                    _rows.Add(slot.Key);
                }
                AddPortraitRow(actor, slot.Key, slot.Count, y + 44);
                y += PersonRowHeight;
            }
            _sceneList.CustomMinimumSize = new Vector2(0, y);
            timing?.Part("peopleRows");
            y = 0;
            void Row(Control list, Option option, bool suggested)
            {
                // Split only author-supplied cost annotations, never infer a cost from a command ID.
                string title = option.Title;
                if (PaperMenu)
                {
                    var port = list.GetParent<ScrollContainer>();
                    Button action = null!;
                    action = KeyButton(list, (suggested ? "★ " : "") + title, 0, 0, 146, 34, () =>
                    {
                        if (AcceptAction(action, port, frame)) _owner.DispatchScroll(frame, option.Choice);
                    }, 17, _rows);
                    GuardAction(action, port, frame);
                    action.CustomMinimumSize = new Vector2(146, 34);
                    action.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    action.AccessibilityName = action.TooltipText = option.Title;
                    action.MouseForcePassScrollEvents = true;
                    BindNativeKey(action, option, frame);
                    y++;
                    return;
                }
                int cost = title.LastIndexOf("耗时", StringComparison.Ordinal);
                if (cost < 1) cost = title.LastIndexOf("消耗", StringComparison.Ordinal);
                string note = cost > 0 && title[cost..].Any(char.IsDigit) ? title[cost..] : "";
                if (note.Length > 0) title = title[..cost].TrimEnd();
                // Keep long source captions in the scrollable list. A short cost gets
                // its own column; a longer cost wraps with the rest of the caption.
                if (note.Length > 0 && _sans.GetStringSize(note, HorizontalAlignment.Left, -1, 13).X > 78)
                {
                    title = option.Title;
                    note = "";
                }
                string caption = (suggested ? "★ " : "") + title;
                int textWidth = note.Length > 0 ? 192 : 274;
                int height = Math.Max(44, 16 + Mathf.CeilToInt(_sans.GetMultilineStringSize(caption,
                    HorizontalAlignment.Left, textWidth, 17, -1,
                    TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive).Y));
                if (held is { } press && press.Option == option && press.Key.Text == caption &&
                    press.Key.Position == new Vector2(0, y) && press.Key.Size == new Vector2(296, height) &&
                    !press.Key.Disabled && ScrollOptionAllowed(frame, option.Choice))
                {
                    // Rebuilt siblings follow the old node in Godot traversal.
                    // Reinsert it at this row before appending later actions.
                    list.MoveChild(press.Key, list.GetChildCount() - 1);
                    _rows.Add(press.Key);
                    _timedRows.Add((press.Key, option));
                    held = null;
                    y += height + 5;
                    return;
                }
                Button key = null!;
                var sidePort = list.GetParent<ScrollContainer>();
                key = KeyButton(list, caption, 0, y, 296, height, () =>
                {
                    if (timedSide) SubmitTimedSide(key);
                    else if (AcceptAction(key, sidePort, frame)) _owner.DispatchScroll(frame, option.Choice);
                }, 19, _rows);
                if (timedSide)
                {
                    BindTimedSide(key, option);
                    _timedRows.Add((key, option));
                }
                else GuardAction(key, sidePort, frame);
                key.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                key.Alignment = HorizontalAlignment.Left;
                if (note.Length > 0) key.SetMeta("cost_label", true);
                key.AccessibilityName = key.TooltipText = option.Title;
                key.MouseForcePassScrollEvents = true;
                BindNativeKey(key, option, frame);
                if (note.Length > 0)
                    key.Draw += () => key.DrawString(_sans, new Vector2(208, key.Size.Y / 2 + 5), note,
                        HorizontalAlignment.Right, 80, 13, CurrentLook.Muted);
                y += height + 5;
            }
            // Mark suggestions in place so a redraw keeps the same first visible action.
            var suggestions = (_suggestions ?? []).Take(3).ToArray();
            bool Suggested(Option item) => suggestions.Any(o => o.Index == item.Index);
            if (paired)
            {
                foreach (var option in _options.Where(o => o.Interaction))
                    Row(_actorActions, option, Suggested(option));
                _noInteraction.Visible = y == 0 && _mindEntry is null;
                y = 0;
            }
            if (keepRows)
            {
                foreach (var row in _timedRows) _rows.Add(row.Key);
                y = (int)_targetList.CustomMinimumSize.Y;
            }
            else foreach (var option in _options)
            {
                if (ReferenceEquals(option.Choice, _inventoryEdge)) continue;
                if (PaperMenu && (option.Group != "日常" || option.Interaction || IsTimeEntry(option.Choice) || ReferenceEquals(option.Choice, _mindEntry))) continue;
                if (!PaperMenu && !SideOption(option)) continue;
                Row(PaperMenu ? _selfActions : _targetList, option, Suggested(option));
            }
            timing?.Part("actionRows");
            if (_suggestions is { Length: > 0 }) _timedRows.Clear();
            if (held is { } unmatched)
            {
                ClearButtons([unmatched.Key]);
                _sidePress = null;
            }
            _emptyGroup.Visible = PaperMenu && y == 0;
            if (!PaperMenu) _targetList.CustomMinimumSize = new Vector2(0, y);
            if (restore >= 0 && host.IsVisibleInTree() && !_directoryView.Visible)
            {
                var replacement = _rows.FirstOrDefault(b => !b.Disabled && b.HasMeta("native_index") &&
                    b.GetMeta("native_index").AsInt32() == restore);
                (replacement ?? (menuOnly ? _allActions : _directory)).GrabFocus();
            }
            SyncSideDimming();
        }
    }
}
