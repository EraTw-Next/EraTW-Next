#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly ReadingPace _pace = new();
    private Button _autoRead = null!, _fastRead = null!, _readingMute = null!, _pin = null!;
    private Button _authorKey = null!, _systemKey = null!, _privacyKey = null!;
    private HBoxContainer _readingActions = null!;
    private BoxContainer _footer = null!;
    private Button _findCommand = null!, _travel = null!;
    private Label _playLabel = null!;

    private void BuildModeStrip(HBoxContainer toolbar)
    {
        _playLabel = new Label { Name = "PlayMode", Text = "EraTW   /   游玩" };
        _playLabel.AddThemeFontSizeOverride("font_size", 16);
        _playLabel.AddThemeColorOverride("font_color", new Color("f1d7a4"));
        toolbar.AddChild(_playLabel);
        _authorKey = UiButtons.Make("AuthorModeKey", "作者工作台", "打开本地故事工程，保留当前会话");
        _authorKey.Pressed += OpenAuthoring;
        toolbar.AddChild(_authorKey);
        toolbar.AddSpacer(false);
    }

    private void BuildUtilities(HBoxContainer utilities)
    {
        _privacyKey = UiButtons.Make("PrivacyKey", "隐私", "老板键 · 隐藏窗口并静音");
        _privacyKey.Pressed += () => TogglePrivacy(false);
        utilities.AddChild(_privacyKey);
        _systemKey = UiButtons.Make("SystemKey", "系统", "存读档管理、运行诊断与退出");
        _systemKey.Pressed += OpenSystemMenu;
        utilities.AddChild(_systemKey);
        foreach (var button in new[] { _worldOpen, _openSettings, _historyOpen, _themeOpen, _inlineToggle })
        {
            button.AddThemeFontSizeOverride("font_size", 15);
            UiButtons.Style(button);
        }
        _toolbarShell.Resized += FitModeStrip;
        FitModeStrip();
    }

    private void FitModeStrip()
    {
        float w = _toolbarShell.Size.X;
        _playLabel.Visible = w >= 960;
        _authorKey.Text = w < 850 ? "工作台" : "作者工作台";
        _sceneToolbar.AddThemeConstantOverride("separation", w < 850 ? 4 : 8);
    }

    private void BuildActionBar(VBoxContainer column)
    {
        _footer = new BoxContainer { Name = "ReadingFooter", Alignment = BoxContainer.AlignmentMode.End };
        _footer.AddThemeConstantOverride("separation", 7);
        column.AddChild(_footer);
        _readingActions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, Name = "ReadingActions",
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _readingActions.AddThemeConstantOverride("separation", 7);
        _footer.AddChild(_readingActions);
        Button Tool(string id, string label, string tip, Action activate, bool toggle = true)
        {
            var key = new Button { Name = id, Text = label, ToggleMode = toggle, TooltipText = tip };
            key.AddThemeFontSizeOverride("font_size", 15);
            UiButtons.Style(key);
            key.Pressed += activate;
            _readingActions.AddChild(key);
            return key;
        }
        _pin = Tool("FollowText", "跟随", "自动滚到底部，再按一次固定当前段落", _tail.ToggleFollowing);
        _readingActions.AddSpacer(false);
        _autoRead = Tool("AutoRead", "自动", "每 2.8 秒继续，选项处停止", () => CyclePace(ReadingSpeed.Auto));
        _fastRead = Tool("FastRead", "快进", "快速阅读，遇到分支立即停止", () => CyclePace(ReadingSpeed.Fast));
        _travel = Tool("Travel", "选地点", "按地点或人物查找目的地", () => OpenMapNavigation(_travel), false);
        _findCommand = Tool("FindCommand", "查找行动", "搜索所有页的动作、类别或编号", FindAction, false);
        Tool("Review", "回顾", "浏览历史与搜索", ShowHistory, false);
        _readingMute = Tool("ReadingMute", "静音", "切换本局声音", ChangeMute);
        UiButtons.Availability(_readingMute, _mute.Manual.HasValue, "切换本局声音", "音频总线未就绪");
    }

    private void CyclePace(ReadingSpeed mode)
    {
        _pace.Mode = _pace.Mode == mode ? ReadingSpeed.Manual : mode;
        SyncReadingActions();
    }

    private bool CanAutoplay => _scroll is not { Visible: true } &&
        _shown is { InputType: "EnterKey" or "AnyKey", Choices.Length: 0, TimeoutMs: <= 0,
            Ended: false, RequestId: >= 0, Error: null, Primitive: null, ButtonSurface: null };

    private void SyncReadingActions()
    {
        if (_readingActions == null) return;
        _footer.Vertical = _input.Visible;
        // A local map with an observed current location always has at least
        // that node. The toolbar need not construct its routes just to show a link.
        _travel.Visible = _shown is { } frame && IsTravelPicker(frame) &&
            (frame is { FunctionName: "COM400", Region: { Status: "observed", Current: not null } } ||
                DisplayMap(frame) is { Nodes.Length: > 0 });
        _findCommand.Visible = !_travel.Visible && _shown is { Choices.Length: >= 7 };
        _autoRead.Visible = _fastRead.Visible = _shown is { Choices.Length: 0 };
        _pin.SetPressedNoSignal(_tail.Following);
        _readingMute.SetPressedNoSignal(_mute.Manual == true);
        _autoRead.SetPressedNoSignal(_pace.Mode == ReadingSpeed.Auto);
        _fastRead.SetPressedNoSignal(_pace.Mode == ReadingSpeed.Fast);
        if (_autoRead.Disabled == CanAutoplay)
        {
            const string blocked = "仅能自动推进无计时、无分支的正文";
            UiButtons.Availability(_autoRead, CanAutoplay, "每 2.8 秒继续，选项处停止", blocked);
            UiButtons.Availability(_fastRead, CanAutoplay, "快速阅读，遇到分支立即停止", blocked);
        }
    }

    private void TickReadingActions(double delta)
    {
        if (_pace.Mode != ReadingSpeed.Manual)
        {
            bool pause = ShortcutBlocked || _overlays.BlocksFloating || _privacy || !_playerCanSubmit ||
                !_tail.Following || _tail.Restoring || _transcript.GetSelectionFrom() >= 0 ||
                !GetWindow().HasFocus() || IsFloatingKey(FocusOwner) || FocusOwner is TextEdit or LineEdit ||
                !_readingActions.IsVisibleInTree();
            if (_pace.Advance(CanAutoplay ? KeyOf(_shown!) : null, Math.Min(delta, .1), pause))
                TryContinueReading();
        }
        if (_pin.ButtonPressed != _tail.Following || _readingMute.ButtonPressed != (_mute.Manual == true) ||
            _autoRead.ButtonPressed != (_pace.Mode == ReadingSpeed.Auto) ||
            _fastRead.ButtonPressed != (_pace.Mode == ReadingSpeed.Fast)) SyncReadingActions();
    }
}
