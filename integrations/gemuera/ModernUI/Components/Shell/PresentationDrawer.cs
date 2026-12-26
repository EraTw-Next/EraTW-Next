#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>One focus scope, one scroll port and five persistent pages. The host owns Back and focus return.</summary>
internal sealed partial class PresentationDrawer : CanvasLayer
{
    private readonly ColorRect _scrim = new() { Color = new Color("030e14bd"), MouseForcePassScrollEvents = false };
    private readonly PanelContainer _panel = new() { Name = "SettingsPanel", MouseFilter = Control.MouseFilterEnum.Stop,
        MouseForcePassScrollEvents = false };
    private readonly StyleBoxFlat _paper = Box("0d2026", "658788", 1, 14, 24, 20);
    private readonly ScrollContainer _port = new()
    {
        Name = "SettingsPort", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FollowFocus = true
    };
    private readonly VBoxContainer[] _pages = new VBoxContainer[SettingsPages.Titles.Length];
    private readonly Button[] _tabs = new Button[SettingsPages.Titles.Length];
    private readonly Label _status = Text("", 15, "a5e6d7");
    private readonly Label _keys = Text("", 14, "bfd5d8");
    private IPresentationSettings _settings = null!;
    private Button _reset = null!;
    private Control? _resume;
    private bool _outsidePress;
    private bool? _compact;
    private double _idle;
    private event Action<bool>? Fit;
    private event Action<PresentationPreferences>? Sync;
    public event Action<bool>? OpenChanged;
    public event Action<string, string, string, Action>? ConfirmRequested;
    public event Action? BackRequested;
    public int CurrentPage { get; private set; }

    public void Bind(IPresentationSettings settings)
    {
        Name = "PresentationDrawer";
        Layer = 90;
        Visible = false;
        SetProcess(false);
        _settings = settings;
        AddChild(_scrim);
        _scrim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _scrim.AddChild(_panel);
        _panel.AddThemeStyleboxOverride("panel", _paper);
        _paper.BorderWidthTop = 3;
        _paper.ShadowColor = new Color("00060ac0");
        _paper.ShadowSize = 16;
        _panel.Theme = new Theme { DefaultFont = new SystemFont
        {
            FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "sans-serif"],
            AllowSystemFallback = true
        }};
        var stack = Column(_panel);
        var heading = Row(stack);
        heading.AddChild(new ColorRect { Color = new Color("dfbe83"), CustomMinimumSize = new(3, 24),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var title = Text("偏好设置", 28, "fbefd7");
        title.AddThemeFontOverride("font", new SystemFont
        {
            FontNames = ["STZhongsong", "Noto Serif CJK SC", "SimSun", "serif"], AllowSystemFallback = true
        });
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        heading.AddChild(title);
        heading.AddChild(_chapter);
        ActionButton(heading, "SettingsClose", "返回   Esc", Back);
        Rule(stack);
        var body = Row(stack);
        body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var nav = Column(body);
        var rule = new ColorRect { Color = new Color("35505a"), CustomMinimumSize = new(1, 1) };
        body.AddChild(rule);
        body.AddChild(_port);
        var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _port.AddChild(inset);
        var pages = Column(inset);
        for (int i = 0; i < _tabs.Length; ++i)
        {
            int index = i;
            string caption = SettingsPages.Titles[i];
            var tab = _tabs[i] = ActionButton(nav, $"SettingsPage{i}", caption, () => SelectPage(index), toggle: true);
            tab.AccessibilityName = caption;
            tab.Alignment = HorizontalAlignment.Left;
            tab.TooltipText = $"{caption}   Ctrl + {index + 1}";
            var active = Box("1d4847", "edca8f", 0, 6, 16, 6);
            active.BorderWidthLeft = 4;
            tab.AddThemeStyleboxOverride("pressed", active);
            tab.AddThemeStyleboxOverride("normal", Box("142d34", "325158", 0, 6, 16, 6));
            tab.AddThemeStyleboxOverride("hover", Box("203e47", "568584", 1, 6, 16, 6));
            Fit += small =>
            {
                tab.Text = small ? caption : $"{index + 1:00}     {caption}";
                tab.CustomMinimumSize = small ? new(134, 36) : new(246, 48);
            };
            _pages[i] = Column(pages);
            _pages[i].Visible = false;
        }
        BuildDirectory(heading, pages);
        BuildPages();
        BuildInspector(nav);
        Rule(stack);
        var footer = Row(stack);
        _reset = ActionButton(footer, "SettingsReset", "恢复本页默认", RequestReset);
        UiButtons.Style(_reset, danger: true);
        _reset.TooltipText = "仅恢复当前分类，执行前会再次确认";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        footer.AddChild(_status);
        _keys.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        footer.AddChild(_keys);
        Fit += small =>
        {
            _chapter.AddThemeFontSizeOverride("font_size", small ? 14 : 16);
            title.AddThemeFontSizeOverride("font_size", small ? 22 : 29);
            _paper.ContentMarginLeft = _paper.ContentMarginRight = small ? 12 : 26;
            _paper.ContentMarginTop = _paper.ContentMarginBottom = small ? 10 : 16;
            stack.AddThemeConstantOverride("separation", small ? 6 : 10);
            nav.AddThemeConstantOverride("separation", small ? 5 : 9);
            body.AddThemeConstantOverride("separation", small ? 9 : 20);
            inset.AddThemeConstantOverride("margin_right", small ? 5 : 12);
            _reset.CustomMinimumSize = new(small ? 134 : 246, small ? 34 : 40);
        };
        _scrim.Resized += Arrange;
        _port.Resized += RevealFocus;
        _scrim.GuiInput += OnBackdrop;
        _settings.Changed += Refresh;
        CurrentPage = settings.Current.SettingsPage;
        UseTreeOrder();
        Arrange();
    }

    private void Arrange()
    {
        var room = _scrim.Size;
        bool small = room.X < 930 || room.Y < 580;
        if (_compact != small) { _compact = small; Fit?.Invoke(small); }
        float inset = small ? 16 : 40;
        PlaceInspector(!small && room.Y >= 704);
        _panel.Size = new(Mathf.Min(room.X - inset, Mathf.Clamp(room.X * .86f, 980, 1280)),
            Mathf.Min(room.Y - inset, Mathf.Clamp(room.Y * .86f, 664, 920)));
        _panel.Position = ((room - _panel.Size) * .5f).Floor();
        if (Visible && CurrentPage == 4) ReadDisplay();
    }

    private void Refresh(PresentationPreferences prefs)
    {
        if (!Visible) return;
        _paper.BgColor = new Color("0d2026", prefs.PanelOpacity / 100f);
        Sync?.Invoke(prefs);
        RefreshInspector();
    }

    public void SelectPage(int page)
    {
        if ((uint)page >= _pages.Length) return;
        InterruptDrag();
        ++_positionRequest;
        _lastRow = _returnRow = null;
        _directory.Visible = false;
        UpdateDirectoryButton();
        CurrentPage = page;
        _chapter.Text = "  /  " + SettingsPages.Titles[page];
        for (int i = 0; i < _pages.Length; ++i)
        {
            _pages[i].Visible = page == i;
            _tabs[i].SetPressedNoSignal(page == i);
        }
        RefreshBackend();
        _port.ScrollVertical = 0;
        if (_settings.Current.SettingsPage != page)
            _settings.Update(_settings.Current with { SettingsPage = page });
        Status(PageHint);
        if (!Visible || !_scrim.Visible) return;
        _tabs[page].GrabFocus();
        if (page == 0) ShowReading();
        if (page == 4) CheckDisplay();
    }

    public void Toggle()
    {
        if (Visible) { Dismiss(); return; }
        if (!_scrim.Visible) return;
        _notice?.Hide();
        Visible = true;
        Refresh(_settings.Current);
        OpenChanged?.Invoke(true);
        SelectPage(_settings.Current.SettingsPage);
        FocusPage();
    }

    public void Dismiss()
    {
        if (!Visible) return;
        InterruptDrag();
        Save();
        ++_positionRequest;
        _resume = null;
        Visible = false;
        if (_settings.SavePending && _scrim.Visible) NotifySaveFailure();
        OpenChanged?.Invoke(false);
    }

    public void Suspend(bool hidden)
    {
        if (hidden) _notice?.Hide();
        if (hidden == !_scrim.Visible) return;
        if (hidden)
        {
            var owner = GetViewport().GuiGetFocusOwner();
            _resume = owner != null && _panel.IsAncestorOf(owner) ? owner : null;
            InterruptDrag();
            Save();
        }
        _scrim.Visible = !hidden;
        if (hidden || !Visible) return;
        if (_resume is { } target && target.IsVisibleInTree()) target.GrabFocus();
        else _tabs[CurrentPage].GrabFocus();
        _resume = null;
    }

    private void Back()
    {
        if (CloseDirectory()) return;
        if (BackRequested != null) BackRequested.Invoke();
        else Dismiss();
    }

    private void Save()
    {
        SetProcess(false);
        _settings.Flush();
        if (Visible) Status(_lastStatus);
    }

    public override void _Process(double delta)
    {
        _idle += delta;
        if (_idle >= .25) Save();
    }

    public override void _ExitTree()
    {
        if (_settings == null) return;
        _settings.Changed -= Refresh;
        if (IsInstanceValid(_notice)) _notice!.QueueFree();
        Save();
    }
}
