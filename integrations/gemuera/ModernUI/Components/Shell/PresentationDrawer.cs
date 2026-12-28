#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Five preference pages share a scroll port. The last category expands into the author's workspace.</summary>
internal sealed partial class PresentationDrawer : CanvasLayer
{
    private readonly ColorRect _scrim = new() { MouseForcePassScrollEvents = false };
    private readonly PanelContainer _panel = new() { Name = "SettingsPanel", MouseFilter = Control.MouseFilterEnum.Stop,
        MouseForcePassScrollEvents = false };
    private readonly StyleBoxFlat _paper = new();
    private readonly ScrollContainer _port = new()
    {
        Name = "SettingsPort", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FollowFocus = true
    };
    private readonly VBoxContainer[] _pages = new VBoxContainer[SettingsPages.Titles.Length];
    private readonly Button[] _tabs = new Button[SettingsPages.Titles.Length + 1];
    private readonly Label _status = Text("", 15, "FolioValue");
    private readonly Label _keys = Text("", 14, "FolioNote");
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
    public event Action? AuthorRequested;
    public int CurrentPage { get; private set; }

    internal void Bind(IPresentationSettings settings, FolioSkin[] skins, Func<int> readSkin)
    {
        Name = "PresentationDrawer";
        Layer = 90;
        Visible = false;
        SetProcess(false);
        _settings = settings;
        _skins = skins;
        _readSkin = readSkin;
        AddChild(_scrim);
        _scrim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _scrim.AddChild(_panel);
        _panel.AddThemeStyleboxOverride("panel", _paper);
        _paper.SetBorderWidthAll(1);
        _paper.ShadowSize = 20;
        _panel.Draw += DrawCorners;
        _panel.Resized += _panel.QueueRedraw;
        // Wrapped text can briefly impose the old layout's minimum height.
        // Clamp again when the final font and inspector widths settle.
        _panel.MinimumSizeChanged += () => { if (Visible && _scrim.Visible) FitPanel(); };
        UpdateSkin();
        var stack = Column(_panel);
        var heading = Row(stack);
        AddEmblem(heading);
        var title = Text("偏好设置", 28, "FolioTitle");
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        heading.AddChild(title);
        heading.AddChild(_chapter);
        ActionButton(heading, "SettingsClose", "返回   Esc", Back);
        Rule(stack);
        var body = Row(stack);
        body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var nav = Column(body);
        var rule = new ColorRect { CustomMinimumSize = new(1, 1) };
        _rules.Add(rule);
        body.AddChild(rule);
        body.AddChild(_port);
        var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _port.AddChild(inset);
        var pages = Column(inset);
        for (int i = 0; i < _tabs.Length; ++i)
        {
            int index = i;
            bool author = i == _pages.Length;
            string caption = author ? "作者工作台" : SettingsPages.Titles[i];
            var tab = _tabs[i] = ActionButton(nav, author ? "SettingsAuthor" : $"SettingsPage{i}",
                caption, () => EnterCategory(index), toggle: !author);
            tab.AccessibilityName = caption;
            tab.Alignment = HorizontalAlignment.Left;
            tab.TooltipText = $"{caption}   Ctrl + {index + 1}";
            tab.ThemeTypeVariation = "FolioTab";
            tab.Draw += () => DrawTab(tab, author ? "稿" : "一二三四五"[index].ToString());
            Fit += small =>
            {
                tab.Text = (small ? "" : "　　  ") + tab.Text.TrimStart();
                tab.AddThemeFontSizeOverride("font_size", small ? 15 : 19);
                tab.CustomMinimumSize = small ? new(134, 34) : new(224, 46);
            };
            if (author) continue;
            _pages[i] = Column(pages);
            _pages[i].Visible = false;
        }
        BuildDirectory(heading, pages);
        BuildPages();
        BuildInspector(nav);
        Rule(stack);
        var footer = Row(stack);
        _reset = ActionButton(footer, "SettingsReset", "恢复本页默认", RequestReset);
        _reset.ThemeTypeVariation = "FolioDanger";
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
            nav.AddThemeConstantOverride("separation", small ? 4 : 7);
            body.AddThemeConstantOverride("separation", small ? 9 : 20);
            inset.AddThemeConstantOverride("margin_right", small ? 5 : 12);
            _reset.CustomMinimumSize = new(small ? 134 : 224, small ? 34 : 40);
        };
        // Crossing the compact breakpoint restyles every settings row.
        // Closed or concealed drawers can wait until their next reveal.
        _scrim.Resized += () => { if (Visible && _scrim.Visible) Arrange(); };
        GetWindow().SizeChanged += QueueDisplayRefresh;
        TreeExiting += () => GetWindow().SizeChanged -= QueueDisplayRefresh;
        _port.Resized += RevealFocus;
        _scrim.GuiInput += OnBackdrop;
        _settings.Changed += Refresh;
        CurrentPage = settings.Current.SettingsPage;
        UseTreeOrder();
    }

    private bool _displayPending;

    // A mode notification and a resize can arrive together, or separately
    // when a compositor applies a delayed window size.
    internal async void QueueDisplayRefresh()
    {
        if (_displayPending || !Visible || !_scrim.Visible || CurrentPage is not (0 or 4)) return;
        _displayPending = true;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _displayPending = false;
        if (!IsInstanceValid(this) || !IsInsideTree() || !Visible || !_scrim.Visible) return;
        if (CurrentPage == 0) SyncBackend?.Invoke(0);
        else if (CurrentPage == 4) ReadDisplay();
    }

    private void Arrange()
    {
        var room = _scrim.Size;
        bool small = room.X < 930 || room.Y < 580;
        if (_compact != small) { _compact = small; Fit?.Invoke(small); }
        PlaceInspector(!small && room.Y >= 704);
        FitPanel();
        if (Visible && CurrentPage == 4) ReadDisplay();
    }

    private void FitPanel()
    {
        var room = _scrim.Size;
        float inset = _compact == true ? 16 : 40;
        _panel.Size = new(Mathf.Min(room.X - inset, Mathf.Clamp(room.X * .86f, 980, 1280)),
            Mathf.Min(room.Y - inset, Mathf.Clamp(room.Y * .86f, 664, 920)));
        _panel.Position = ((room - _panel.Size) * .5f).Floor();
    }

    private void Refresh(PresentationPreferences prefs)
    {
        if (!Visible) return;
        UpdateSkin();
        _paper.BgColor = new Color(_skin.Paper, prefs.PanelOpacity / 100f);
        Sync?.Invoke(prefs);
        RefreshInspector();
    }

    public void SelectPage(int page)
    {
        if ((uint)page >= _pages.Length) return;
        if (_buildRows[page] is { } build)
        {
            _buildRows[page] = null;
            build();
            UseTreeOrder();
        }
        InterruptDrag();
        ++_positionRequest;
        _pendingPosition = null;
        _lastRow = _returnRow = null;
        _directory.Visible = false;
        UpdateDirectoryButton();
        CurrentPage = page;
        _chapter.Text = "    ·    " + _skin.Name;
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
        if (page is 1 or 4) CheckDisplay();
    }

    public void Toggle()
    {
        if (Visible) { Dismiss(); return; }
        if (!_scrim.Visible) return;
        _notice?.Hide();
        Arrange();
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
        _pendingPosition = null;
        _resume = null;
        Visible = false;
        if (_settings.SavePending && _scrim.Visible) NotifySaveFailure();
        OpenChanged?.Invoke(false);
    }

    internal void FocusCurrentTab()
    {
        if (_tabs[CurrentPage].IsVisibleInTree()) _tabs[CurrentPage].GrabFocus();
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
        Arrange();
        QueueDisplayRefresh();
        // Output devices can disappear while polling is suspended.
        RefreshAudioPage();
        if (_resume is { } target && IsInstanceValid(target) && !target.IsQueuedForDeletion() &&
            Focusable(target) && target.FocusMode != Control.FocusModeEnum.None) target.GrabFocus();
        else FocusCurrentTab();
        _resume = null;
        if (_pendingPosition is { } pending) PositionAfterLayout(pending.Request);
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
