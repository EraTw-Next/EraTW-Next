#nullable enable
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private static bool HasCheckpointProfile => EmueraThread.instance.NextHasCheckpointProfile;

    private sealed partial class GalleryBackdrop : Control
    {
        internal Control FirstFocus { get; set; } = null!;
        internal Control LastFocus { get; set; } = null!;
        public override void _Input(InputEvent e)
        {
            if (!Visible || !IsVisibleInTree() || e.IsEcho()) return;
            if (IsReadingPanelCancel(e) || e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
            {
                Hide();
                GetViewport().SetInputAsHandled();
                return;
            }
            var viewport = GetViewport();
            var focused = viewport.GuiGetFocusOwner();
            if (focused is not null && !IsAncestorOf(focused)) focused = null;
            if (e is InputEventKey { Keycode: Key.Tab } tab && !tab.CtrlPressed && !tab.AltPressed)
            {
                if (tab.Pressed)
                {
                    var next = tab.ShiftPressed ? focused?.FindPrevValidFocus() : focused?.FindNextValidFocus();
                    if (next is not null && IsAncestorOf(next)) next.GrabFocus();
                    else (tab.ShiftPressed ? LastFocus : FirstFocus).GrabFocus();
                }
                viewport.SetInputAsHandled();
            }
            else if (focused is null && e is InputEventKey or InputEventJoypadButton)
                viewport.SetInputAsHandled();
        }
    }

    private Button _checkpoints = null!, _saveCheckpoint = null!, _readCheckpoint = null!, _readAutomatic = null!, _galleryClose = null!;
    private GalleryBackdrop _checkpointPanel = null!;
    private SpinBox _checkpointSlot = null!;
    private Label _checkpointStatus = null!, _galleryHeading = null!, _galleryTitle = null!, _legacyLabel = null!;
    private Task<bool>? _checkpointAction;
    private bool _checkpointReading, _readingPrevious, _hasPrevious;
    private Button _readPrevious = null!;
    private GridContainer _manualGrid = null!;
    private const int SlotsPerPage = 20;
    private readonly Button[] _manualSlots = new Button[SlotsPerPage];
    private readonly Button[] _galleryPages = new Button[5];
    private int _galleryPage;
    private Panel _gallerySurface = null!;
    private Control _galleryDeco = null!;
    private ColorRect _galleryRule = null!, _galleryFooterRule = null!;
    private (Color Panel, Color Accent, TouhouLocale Locale, int Cut, int Pattern)? _galleryStyleKey;
    private Color _galleryFoil = new("#DFC08366"), _galleryHi = new("#FFF0CE52"), _galleryLo = new("#09040399"), _galleryAccentCol = new("#C93B2B");
    private TouhouLocale _galleryLocale = TouhouLocale.Shrine;
    private int? _pendingSlot;
    private (Button Button, NativeFrame Frame, int Slot)? _checkpointPress;
    private (Guid Session, long Revision)? _savingWait, _savedWait;

    private async Task<bool> BuildCheckpointPanelAsync(HBoxContainer toolbar)
    {
        _checkpoints = new Button { Text = "存读档", Disabled = true, Visible = false };
        toolbar.AddChild(_checkpoints);

        _checkpointPanel = new GalleryBackdrop
        {
            Name = "BetaGallery",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 120
        };
        _checkpointPanel.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_checkpointPanel);

        var dim = new ColorRect { Color = new Color(0, 0, 0, .58f), MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                _checkpointPanel.Hide();
                dim.AcceptEvent();
            }
        };
        _checkpointPanel.AddChild(dim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _checkpointPanel.AddChild(center);

        _gallerySurface = new Panel
        {
            CustomMinimumSize = new Vector2(760, 536),
            MouseFilter = MouseFilterEnum.Stop
        };
        center.AddChild(_gallerySurface);

        _galleryDeco = new Control
        {
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            Size = new Vector2(760, 536)
        };
        _galleryDeco.Draw += () => FactionChrome.DrawOrnament(
            _galleryDeco, _galleryLocale, _galleryFoil, _galleryHi, _galleryLo, _galleryAccentCol, true);
        _gallerySurface.AddChild(_galleryDeco);
        _gallerySurface.Resized += () =>
        {
            _galleryDeco.Size = _gallerySurface.Size;
            _galleryDeco.QueueRedraw();
            if (_gallerySurface.Material is ShaderMaterial mat)
                mat.SetShaderParameter("panel_size", _gallerySurface.Size);
        };

        var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsPreset(LayoutPreset.FullRect);
        // Keep all five columns and the previous-version action visible at
        // 720px. The grid needs 5 × 128 + 4 × 10 = 680px of usable width.
        void FitGallery()
        {
            float width = Math.Clamp(_checkpointPanel.Size.X - 16, 704, 760);
            int margin = Math.Min(28, (int)(width - 680) / 2);
            _gallerySurface.CustomMinimumSize = new Vector2(width, 536);
            pad.AddThemeConstantOverride("margin_left", margin);
            pad.AddThemeConstantOverride("margin_right", margin);
        }
        _checkpointPanel.Resized += FitGallery;
        FitGallery();
        pad.AddThemeConstantOverride("margin_top", 22);
        pad.AddThemeConstantOverride("margin_bottom", 20);
        _gallerySurface.AddChild(pad);

        var controls = new VBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);
        pad.AddChild(controls);

        // 标题栏
        var header = new HBoxContainer();
        controls.AddChild(header);
        _galleryHeading = new Label { Text = "等待点存档" };
        _galleryHeading.AddThemeFontSizeOverride("font_size", 22);
        header.AddChild(_galleryHeading);
        var sep = new Label { Text = "　·　" };
        header.AddChild(sep);
        _galleryTitle = new Label { Text = "手动存档 · 01", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _galleryTitle.AddThemeFontSizeOverride("font_size", 18);
        _galleryTitle.MouseFilter = MouseFilterEnum.Pass;
        header.AddChild(_galleryTitle);
        _galleryClose = new Button
        {
            Text = "关闭",
            CustomMinimumSize = new Vector2(80, 34),
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        _galleryClose.Pressed += () => _checkpointPanel.Hide();
        header.AddChild(_galleryClose);

        _galleryRule = new ColorRect { CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
        controls.AddChild(_galleryRule);

        // 5 页分页导航（00-19 ... 80-99）
        var pageRow = new HBoxContainer();
        pageRow.AddThemeConstantOverride("separation", 8);
        controls.AddChild(pageRow);
        for (int p = 0; p < _galleryPages.Length; p++)
        {
            int page = p;
            var btn = new Button
            {
                Text = $"{page * SlotsPerPage:00}–{(page + 1) * SlotsPerPage - 1:00}",
                ToggleMode = true,
                ButtonPressed = page == 0,
                CustomMinimumSize = new Vector2(106, 32),
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            btn.Pressed += () => {
                if (page != _galleryPage) _checkpointSlot.Value = -1;
                SelectGalleryPage(page);
            };
            _galleryPages[page] = btn;
            pageRow.AddChild(btn);
        }
        // 仅在当前槽有备份时使用分页行右侧空位，不挤占底部主操作。
        _readPrevious = AddCheckpointAction(pageRow, "读取上一版", true, false, previous: true);
        _readPrevious.CustomMinimumSize = new Vector2(106, 32);
        _readPrevious.AddThemeFontSizeOverride("font_size", 14);
        _readPrevious.Visible = false;

        // One grid, rebound to absolute slot numbers when the page changes.
        var grid = _manualGrid = new GridContainer { Columns = 5, SizeFlagsVertical = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);

        controls.AddChild(grid);
        for (int index = 0; index < _manualSlots.Length; index++)
        {
            int cell = index;
            int? heldSlot = null;
            var tile = new Button
            {
                CustomMinimumSize = new Vector2(128, 50),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ToggleMode = true,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            tile.ButtonDown += () => heldSlot = GallerySlot(cell);
            tile.ButtonUp += () => heldSlot = null;
            tile.Pressed += () =>
            {
                int slot = GallerySlot(cell);
                if (heldSlot == null || heldSlot == slot) _checkpointSlot.Value = slot;
                tile.SetPressedNoSignal(slot == (int)_checkpointSlot.Value);
            };
            _manualSlots[index] = tile;
            grid.AddChild(tile);
            if ((index + 1) % 10 == 0 && !await YieldBootFrame(budgeted: true, probe: "slots"))
                return false;
        }
        _checkpointSlot = new SpinBox { Name = "BetaSlot", MinValue = -1, MaxValue = int.MaxValue, Step = 1, Value = 1, CustomMinimumSize = new Vector2(96, 32) };
        _checkpointSlot.ValueChanged += value => {
            _checkpointPress = null;
            if (value < 0) _checkpointSlot.GetLineEdit().Clear();
            RefreshSelectedSlot();
            int page = (int)value / SlotsPerPage;
            if (value >= 0 && page < _galleryPages.Length && page != _galleryPage) SelectGalleryPage(page);
            else for (int i = 0; i < _manualSlots.Length; ++i)
                _manualSlots[i].SetPressedNoSignal(GallerySlot(i) == (int)value);
        };

        _galleryFooterRule = new ColorRect { CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
        controls.AddChild(_galleryFooterRule);

        // 动作按钮 + 99+ 旧档兼容槽号同行排列
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 10);
        controls.AddChild(actions);
        _saveCheckpoint = AddCheckpointAction(actions, "保存到手动槽", false, false);
        _readCheckpoint = AddCheckpointAction(actions, "读取手动槽", true, false);
        _readAutomatic = AddCheckpointAction(actions, "读回滚动档", true, true);
        actions.AddSpacer(false);
        _legacyLabel = new Label { Text = "指定槽号（兼容 99+）" };
        _legacyLabel.AddThemeFontSizeOverride("font_size", 14);
        actions.AddChild(_legacyLabel);
        actions.AddChild(_checkpointSlot);
        _checkpointPanel.FirstFocus = _galleryClose;
        _checkpointPanel.LastFocus = _checkpointSlot.GetLineEdit();

        _checkpointStatus = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(680, 38)
        };
        controls.AddChild(_checkpointStatus);
        return true;
    }

    private void BindCheckpointGallery()
    {
        // The main HUD also needs this shader. Only the visible gallery
        // needs its own material, slot theme and button overrides.
        _ = FactionChrome.ReliefShader;
        _checkpointPanel.VisibilityChanged += () => {
            _checkpointPress = null;
            if (!_checkpointPanel.Visible) _overlays.Closed(UiLayer.Secondary);
            else
            {
                _scroll?.StyleGallery();
                RefreshGalleryPage();
                RefreshSelectedSlot();
                RenderCheckpointPanel();
            }
            if (_scroll is not { Visible: true } ui || _closing || !IsInsideTree()) return;
            ui.CancelGesture();
        };
        _checkpoints.Pressed += OpenCheckpointModal;
    }

    private void SelectGalleryPage(int page)
    {
        bool changed = _galleryPage != page;
        _galleryPage = page;
        for (int p = 0; p < _galleryPages.Length; p++)
            _galleryPages[p].SetPressedNoSignal(p == _galleryPage);
        if (changed && _checkpointPanel.Visible) RefreshGalleryPage();
    }

    private int GallerySlot(int cell) => _galleryPage * SlotsPerPage + cell;

    private void RefreshGalleryPage()
    {
        for (int i = 0; i < _manualSlots.Length; i++) RefreshManualTile(i);
    }

    private void OpenCheckpointModal()
    {
        if (!_checkpointPanel.Visible && !OpenPanel(UiLayer.Secondary, _checkpointPanel.Hide,
            focusFallback: () => _galleryClose.GrabFocus())) return;
        MoveChild(_checkpointPanel, -1);
        _checkpointPanel.Show();
        MoveChild(_shortcuts, -1);
        _galleryClose.GrabFocus();
    }

    private void TintGallery(Color ink, Color muted, Color panel, Color accent, Color border,
        Color bevelHi, Color bevelLo, TouhouLocale locale, int cutProfile, int patternMode, int radius)
    {
        var key = (panel, accent, locale, cutProfile, patternMode);
        if (_galleryStyleKey == key) return;
        _galleryStyleKey = key;
        _galleryFoil = border;
        _galleryHi = bevelHi;
        _galleryLo = bevelLo;
        _galleryAccentCol = accent;
        _galleryLocale = locale;

        var surface = Surface(new Color(panel, 0.96f), 0, 0);
        surface.SetCornerRadiusAll(radius);
        surface.ShadowColor = bevelLo;
        surface.ShadowSize = 14;
        _gallerySurface.AddThemeStyleboxOverride("panel", surface);
        if (_gallerySurface.Material is ShaderMaterial existing)
            FactionChrome.UpdateReliefMaterial(existing, _gallerySurface.Size, new Color(panel, 0.96f),
                border, bevelHi, bevelLo, accent, cutProfile, patternMode);
        else
            _gallerySurface.Material = FactionChrome.CreateReliefMaterial(_gallerySurface.Size, new Color(panel, 0.96f),
                border, bevelHi, bevelLo, accent, cutProfile, patternMode);
        _galleryDeco.QueueRedraw();

        _galleryHeading.AddThemeColorOverride("font_color", ink);
        _galleryTitle.AddThemeColorOverride("font_color", border.Lightened(0.25f));
        _legacyLabel.AddThemeColorOverride("font_color", muted);
        _checkpointStatus.AddThemeColorOverride("font_color", muted);
        _galleryRule.Color = border;
        _galleryFooterRule.Color = new Color(border, 0.55f);

        // 空槽：压凹暗槽；选中槽：浮雕金边凸起卡片
        var recessed = Surface(new Color(bevelLo, 0.52f), 8, 4);
        recessed.SetCornerRadiusAll(radius);
        recessed.BorderWidthTop = 2;
        recessed.BorderWidthLeft = 1;
        recessed.BorderWidthBottom = 1;
        recessed.BorderWidthRight = 1;
        recessed.BorderColor = new Color(border, 0.35f);

        var hovered = Surface(new Color(accent, 0.22f), 8, 4);
        hovered.SetCornerRadiusAll(radius);
        hovered.SetBorderWidthAll(1);
        hovered.BorderColor = bevelHi;

        var raised = Surface(new Color(accent, 0.42f), 8, 4);
        raised.SetCornerRadiusAll(radius);
        raised.BorderWidthTop = 2;
        raised.BorderWidthLeft = 1;
        raised.BorderWidthRight = 1;
        raised.BorderWidthBottom = 2;
        raised.BorderColor = bevelHi;

        // All cells inherit the same style and selection colors.
        var slots = new Theme();
        slots.SetStylebox("normal", "Button", recessed);
        slots.SetStylebox("hover", "Button", hovered);
        slots.SetStylebox("pressed", "Button", raised);
        slots.SetStylebox("hover_pressed", "Button", raised);
        slots.SetColor("font_color", "Button", ink);
        slots.SetColor("font_hover_color", "Button", ink);
        slots.SetColor("font_pressed_color", "Button", ink);
        _manualGrid.Theme = slots;

        foreach (var btn in new[] { _galleryClose, _saveCheckpoint, _readCheckpoint, _readAutomatic, _readPrevious })
        {
            var act = Surface(new Color(accent, 0.24f), 12, 6);
            act.SetCornerRadiusAll(radius);
            act.SetBorderWidthAll(1);
            act.BorderColor = border;
            btn.AddThemeStyleboxOverride("normal", act);
            btn.AddThemeStyleboxOverride("hover", hovered);
            btn.AddThemeStyleboxOverride("pressed", raised);
            btn.AddThemeColorOverride("font_color", ink);
            btn.AddThemeColorOverride("font_hover_color", ink);
            btn.AddThemeColorOverride("font_disabled_color", muted);
        }

        foreach (var pageBtn in _galleryPages)
        {
            pageBtn.AddThemeStyleboxOverride("normal", recessed);
            pageBtn.AddThemeStyleboxOverride("hover", hovered);
            pageBtn.AddThemeStyleboxOverride("pressed", raised);
            pageBtn.AddThemeColorOverride("font_color", muted);
            pageBtn.AddThemeColorOverride("font_hover_color", ink);
            pageBtn.AddThemeColorOverride("font_pressed_color", ink);
        }
    }

    private void RefreshManualTile(int cell)
    {
        int slot = GallerySlot(cell);
        var when = EmueraThread.instance.NextManualTime(slot)?.ToLocalTime();
        var tile = _manualSlots[cell];
        tile.Name = $"BetaSlot{slot:00}";
        tile.Text = when is null ? $"槽位 {slot:00} · 空" : $"槽位 {slot:00} ✓";
        tile.SetPressedNoSignal(slot == (int)_checkpointSlot.Value);
        tile.TooltipText = tile.AccessibilityName = when is null ? $"手动槽 {slot:00} · 空" :
            $"手动槽 {slot:00} · {when:yyyy-MM-dd HH:mm:ss}";
    }

    private void RefreshSelectedSlot()
    {
        int slot = (int)_checkpointSlot.Value;
        if (slot < 0)
        {
            _readPrevious.Visible = _hasPrevious = false;
            _saveCheckpoint.Disabled = _readCheckpoint.Disabled = true;
            _galleryTitle.Text = "请选择本页槽位";
            _galleryTitle.TooltipText = _checkpointStatus.Text = "";
            return;
        }
        var primary = EmueraThread.instance.NextManualTime(slot)?.ToLocalTime();
        var previous = EmueraThread.instance.NextManualTime(slot, true)?.ToLocalTime();
        _readPrevious.Visible = _hasPrevious = previous.HasValue;
        _readPrevious.TooltipText = $"读取手动槽 {slot:00} 上一版 {previous:yyyy-MM-dd HH:mm:ss}，不会替换当前存档。";
        _galleryTitle.Text = primary is null ? $"手动存档 · {slot:00} · 空槽" :
            $"手动存档 · {slot:00} · {primary:yyyy-MM-dd HH:mm}";
        _galleryTitle.TooltipText = (primary is null ? "空槽" : $"当前存档 {primary:yyyy-MM-dd HH:mm:ss}") +
            (_hasPrevious ? $"\n上一版 {previous:yyyy-MM-dd HH:mm:ss}" : "");
    }

    private Button AddCheckpointAction(HBoxContainer parent, string text, bool load, bool automatic, bool previous = false)
    {
        var button = new Button
        {
            Text = text,
            Disabled = true,
            CustomMinimumSize = new Vector2(118, 36),
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        parent.AddChild(button);
        UiButtons.GuardPress(button, () =>
        {
            _checkpointPress = !_privacy && !_confirm.Visible && _checkpointAction == null &&
                _shown is { } current && !button.Disabled && button.IsVisibleInTree()
                ? (button, current, (int)_checkpointSlot.Value) : null;
        }, () => { if (_checkpointPress?.Button == button) _checkpointPress = null; });
        button.Pressed += () =>
        {
            var press = _checkpointPress;
            _checkpointPress = null;
            if (press is not { } held || held.Button != button || _privacy || _confirm.Visible ||
                !button.IsVisibleInTree() || !CheckpointStillCurrent(held.Frame, button, held.Slot, load)) return;
            var frame = held.Frame;
            int slot = held.Slot;
            if (!automatic && (slot < 0 || slot / SlotsPerPage < _galleryPages.Length &&
                slot / SlotsPerPage != _galleryPage)) return;
            DateTime? Stamp() => automatic ? null : EmueraThread.instance.NextManualTime(slot, previous);
            var stamp = Stamp();
            if (load && !automatic && stamp is null)
            {
                _checkpointStatus.Text = $"手动槽 {slot:00} 没有可读取的存档。";
                return;
            }
            void SubmitCheckpoint()
            {
                if (!CheckpointStillCurrent(frame, button, slot, load)) return;
                _savingWait = load ? null : (frame.SessionId, frame.Revision);
                _checkpointReading = load;
                _readingPrevious = previous;
                foreach (var tile in _manualSlots) tile.Disabled = true;
                _pendingSlot = automatic ? null : slot;
                if (load) _scroll?.PlayBetaEffect("clear");
                _checkpointStatus.Text = load ? "正在读取…" : "正在保存…";
                _checkpointAction = EmueraThread.instance.NextRequestCheckpoint(frame, _pendingSlot, load, previous);
            }
            bool unsaved = !frame.AtBuiltInTitle && !IsNativeOpening(frame) &&
                _savedWait != (frame.SessionId, frame.Revision);
            if (!previous && (load ? !unsaved && _scroll?.HasSessionNotes != true : stamp is null))
            {
                SubmitCheckpoint();
                return;
            }
            string target = automatic ? "滚动档" :
                $"手动槽 {slot:00} · {(previous ? "上一版 " : "")}{stamp?.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            ConfirmCheckpoint(target, load, previous, () =>
            {
                if (Stamp() == stamp) SubmitCheckpoint();
                else _checkpointStatus.Text = "存档已变化，请重新选择。";
            });
        };
        return button;
    }

    private bool CheckpointStillCurrent(NativeFrame frame, Button button, int slot, bool load)
    {
        if (_checkpointAction is not null || !_checkpointPanel.Visible) return false;
        if (ReferenceEquals(frame, _shown) && !button.Disabled && slot == (int)_checkpointSlot.Value) return true;
        _checkpointStatus.Text = (load ? "未读取" : "未保存") + "，当前等待或槽位已变化，请重新选择。";
        return false;
    }

    private void ConfirmCheckpoint(string target, bool load, bool previous, Action submit)
    {
        _checkpointStatus.Text = "";
        string detail = previous ? "未保存进度和当前会话记忆将丢失。不会覆盖当前手动档。" :
            load ? "读取将替换当前进度和会话记忆。" : "将用当前进度覆盖此槽位的存档。";
        ConfirmUi(previous ? "读取上一版" : load ? "确认读取" : "确认覆盖",
            target + "\n" + detail, load ? "放弃进度并读取" : "覆盖存档", submit);
    }

    private void RenderCheckpointPanel()
    {
        if (_checkpoints is null) return;
        if (_checkpointAction is { IsCompleted: true } action)
        {
            bool success = action.IsCompletedSuccessfully && action.Result;
            if (success)
                _savedWait = _checkpointReading && NextBridge.Latest is { Receipt: null } restored
                    ? (restored.SessionId, restored.Revision) : _savingWait;
            if (success && _pendingSlot is int slot)
            {
                if (slot / SlotsPerPage == _galleryPage) RefreshManualTile(slot % SlotsPerPage);
                RefreshSelectedSlot();
                if (!_readingPrevious && EmueraThread.instance.LastManualNode is { } node &&
                    EmueraThread.instance.NextManualTime(slot) is { } written)
                    _scroll?.CompleteRecall(slot, _checkpointReading, node, written);
            }
            _checkpointStatus.Text = success
                ? (_readingPrevious ? "已读回上一版，当前手动档未覆盖。" : _checkpointReading ? "已恢复到存档等待点。" : "已保存。")
                : (_checkpointReading ? "未读取：当前等待已变化，或档案缺失、不兼容或损坏。现有档案未覆盖。"
                    : "未保存：当前等待不可保存，或档案无法写入。");
            _checkpointAction = null;
            foreach (var tile in _manualSlots) tile.Disabled = false;
        }
        _checkpoints.Visible = HasCheckpointProfile;
        bool usable = _checkpoints.Visible && !_transitioning && !_closing && _presentationFailure is null &&
            _shown is { RequestId: >= 0, Ended: false } && _playerCanSubmit;
        _checkpoints.Disabled = !usable;
        if (!_checkpointPanel.Visible) return;
        _checkpointSlot.Editable = _checkpointAction is null;
        _readPrevious.Disabled = !usable || !_hasPrevious || _checkpointAction is not null;
        _readAutomatic.Disabled = !usable || _checkpointAction is not null;
        _saveCheckpoint.Disabled = _readCheckpoint.Disabled = _readAutomatic.Disabled || _checkpointSlot.Value < 0;
        foreach (var page in _galleryPages) page.Disabled = _checkpointAction is not null;
    }
}
