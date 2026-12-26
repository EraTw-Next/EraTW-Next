#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>One focus scope, one scroll port and five persistent pages. The host owns Back and focus return.</summary>
internal sealed partial class PresentationDrawer : CanvasLayer
{
    private readonly ColorRect _scrim = new() { Color = new Color("020d13ba"), MouseForcePassScrollEvents = false };
    private readonly PanelContainer _panel = new() { Name = "SettingsPanel", MouseFilter = Control.MouseFilterEnum.Stop,
        MouseForcePassScrollEvents = false };
    private readonly StyleBoxFlat _paper = Box("0b1e27", "517b7c", 1, 12, 24, 20);
    private readonly ScrollContainer _port = new()
    {
        Name = "SettingsPort", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FollowFocus = true
    };
    private readonly VBoxContainer[] _pages = new VBoxContainer[SettingsPages.Titles.Length];
    private readonly Button[] _tabs = new Button[SettingsPages.Titles.Length];
    private readonly Label _status = Text("", 15, "a5e6d7");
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
        heading.AddChild(title);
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
            Fit += small =>
            {
                tab.Text = small ? caption : $"{index + 1:00}    {caption}";
                tab.CustomMinimumSize = small ? new(134, 36) : new(206, 56);
            };
            _pages[i] = Column(pages);
            _pages[i].Visible = false;
        }
        BuildPages();
        Rule(stack);
        var footer = Row(stack);
        _reset = ActionButton(footer, "SettingsReset", "恢复本页默认", RequestReset);
        UiButtons.Style(_reset, danger: true);
        _reset.TooltipText = "仅恢复当前分类，执行前会再次确认";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        footer.AddChild(_status);
        var keys = Text("", 14, "bfd5d8");
        keys.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        footer.AddChild(keys);
        Fit += small =>
        {
            title.AddThemeFontSizeOverride("font_size", small ? 22 : 29);
            _paper.ContentMarginLeft = _paper.ContentMarginRight = small ? 12 : 26;
            _paper.ContentMarginTop = _paper.ContentMarginBottom = small ? 10 : 20;
            stack.AddThemeConstantOverride("separation", small ? 6 : 14);
            nav.AddThemeConstantOverride("separation", small ? 5 : 11);
            body.AddThemeConstantOverride("separation", small ? 9 : 20);
            inset.AddThemeConstantOverride("margin_right", small ? 5 : 12);
            _reset.CustomMinimumSize = new(small ? 134 : 206, small ? 34 : 40);
            keys.Text = small ? "Tab 切换焦点" : "Tab 切换焦点      左右键调节      Esc 返回";
        };
        _scrim.Resized += Arrange;
        _port.Resized += RevealFocus;
        _scrim.GuiInput += OnBackdrop;
        _settings.Changed += Refresh;
        CurrentPage = settings.Current.SettingsPage;
        Arrange();
    }

    private void Arrange()
    {
        var room = _scrim.Size;
        bool small = room.X < 930 || room.Y < 580;
        if (_compact != small) { _compact = small; Fit?.Invoke(small); }
        float inset = small ? 16 : 48;
        _panel.Size = new(Mathf.Min(room.X - inset, Mathf.Clamp(room.X * .8f, 940, 1200)),
            Mathf.Min(room.Y - inset, Mathf.Clamp(room.Y * .84f, 652, 888)));
        _panel.Position = ((room - _panel.Size) * .5f).Floor();
        if (Visible && CurrentPage == 4) ReadDisplay();
    }

    private void Refresh(PresentationPreferences prefs)
    {
        if (!Visible) return;
        _paper.BgColor = new Color("0b1e27", prefs.PanelOpacity / 100f);
        Sync?.Invoke(prefs);
    }

    public void SelectPage(int page)
    {
        if ((uint)page >= _pages.Length) return;
        InterruptDrag();
        CurrentPage = page;
        for (int i = 0; i < _pages.Length; ++i)
        {
            _pages[i].Visible = page == i;
            _tabs[i].SetPressedNoSignal(page == i);
        }
        RefreshBackend();
        _port.ScrollVertical = 0;
        if (_settings.Current.SettingsPage != page)
            _settings.Update(_settings.Current with { SettingsPage = page });
        _status.Text = page < 3 ? "调整后自动保存" : page == 3 ? "输入时保留编辑快捷键" : "全局设置与只读状态";
        if (!Visible || !_scrim.Visible) return;
        _tabs[page].GrabFocus();
        if (page == 0) ShowReading();
        if (page == 4) CheckDisplay();
    }

    public void Toggle()
    {
        if (Visible) { Dismiss(); return; }
        if (!_scrim.Visible) return;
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
        _resume = null;
        Visible = false;
        OpenChanged?.Invoke(false);
    }

    public void Suspend(bool hidden)
    {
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
        if (BackRequested != null) BackRequested.Invoke();
        else Dismiss();
    }

    private void Save()
    {
        SetProcess(false);
        _settings.Flush();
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
        Save();
    }
}
