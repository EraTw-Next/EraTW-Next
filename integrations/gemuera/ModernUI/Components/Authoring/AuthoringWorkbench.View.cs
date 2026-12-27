#nullable enable
using System;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class AuthoringWorkbench
{
    private static readonly Color Ink = new("382a26"), Soft = new("6e5c50"), Jade = new("286054"),
        Gold = new("85500c"), Rose = new("9c2828"), Paper = new("fffbf1");
    private readonly VBoxContainer _body = new(), _question = new() { Visible = false };
    private readonly Label _title = new() { Text = "作者工作台" }, _service = new() { Name = "AuthorConnection" },
        _file = new() { Name = "AuthorDocument", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill },
        _status = new() { Name = "AuthorStatus", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill }, _count = new(),
        _questionTitle = new() { ClipText = true },
        _seal = new() { Text = "稿", HorizontalAlignment = HorizontalAlignment.Center },
        _empty = new() { ClipText = true, HorizontalAlignment = HorizontalAlignment.Center },
        _position = new() { Name = "AuthorCaret" }, _encoding = new(),
        _help = new() { Name = "AuthorHelp", Text = "Ctrl+F  筛选     Ctrl+S  保存     Tab / Shift+Tab  切换焦点     Esc  返回" };
    private readonly SystemFont _song = new()
        { FontNames = ["Source Han Serif SC", "Noto Serif CJK SC", "SimSun", "serif"] };
    private readonly LineEdit _path = new()
    {
        Name = "AuthorProject", PlaceholderText = "选择或输入作者工程目录", SizeFlagsHorizontal = SizeFlags.ExpandFill
    };
    private readonly LineEdit _filter = new() { Name = "AuthorFilter", PlaceholderText = "筛选文稿", ClearButtonEnabled = true };
    private readonly Tree _files = new()
    {
        Name = "AuthorFiles", HideRoot = true, ScrollHorizontalEnabled = false, SizeFlagsVertical = SizeFlags.ExpandFill
    };
    private readonly Button _connect = Button("AuthorConnect", "启动并连接", true),
        _stopRead = Button("AuthorCancelRead", "取消读取"),
        _disconnect = Button("AuthorDisconnect", "断开工程"),
        _close = Button("AuthorClose", "返回游玩"), _browse = Button("AuthorBrowse", "选择目录"),
        _save = Button("AuthorSave", "保存草稿", true), _confirm = Button("AuthorConfirm", "确认", true),
        _cancel = Button("AuthorCancel", "取消");
    private readonly CodeEdit _editor = new()
    {
        Name = "AuthorEditor", GuttersDrawLineNumbers = true, HighlightCurrentLine = true,
        IndentAutomatic = false, Editable = false,
        SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.65f,
        WrapMode = TextEdit.LineWrappingMode.Boundary
    };
    private readonly ItemList _issues = new() { Name = "AuthorDiagnostics" }, _outline = new() { Name = "AuthorOutline" };
    private readonly TextEdit _preview = ReadOnlyText("AuthorPreview"), _details = ReadOnlyText("AuthorReview");
    private readonly TabContainer _tabs = new() { Name = "AuthorInspector", SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly PanelContainer _library = new() { Name = "AuthorLibrary" };
    private readonly StyleBoxFlat _foundation = Box("f5eddf", "ba9a70", 0);
    private readonly HBoxContainer _panes = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private Control[] _order = [];

    private static TextEdit ReadOnlyText(string name) => new()
    {
        Name = name, Editable = false, WrapMode = TextEdit.LineWrappingMode.Boundary,
        SizeFlagsVertical = SizeFlags.ExpandFill
    };

    private static StyleBoxFlat Box(string fill, string border, int radius, int x = 0, int y = 0)
    {
        var box = new StyleBoxFlat
        {
            BgColor = new Color(fill), BorderColor = new Color(border),
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y
        };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(1);
        return box;
    }

    private static Button Button(string name, string caption, bool primary = false)
    {
        var button = new Button { Name = name, Text = caption, MouseDefaultCursorShape = CursorShape.PointingHand };
        button.AddThemeStyleboxOverride("normal", Box(primary ? "972f2d" : "fcf6eb", primary ? "852a26" : "c5ab85", 3, 12, 5));
        button.AddThemeStyleboxOverride("hover", Box(primary ? "b33c33" : "efe0cb", "aa664c", 3, 12, 5));
        button.AddThemeStyleboxOverride("pressed", Box(primary ? "7a2620" : "e7d4bb", "924034", 3, 12, 5));
        button.AddThemeStyleboxOverride("disabled", Box("ebe3d6", "d5c5ab", 3, 12, 5));
        foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(key, primary ? Paper : Ink);
        button.AddThemeColorOverride("font_disabled_color", new Color("827265"));
        return button;
    }

    private static HBoxContainer Row(Control parent, params Control[] children)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        parent.AddChild(row);
        foreach (var child in children) row.AddChild(child);
        return row;
    }

    private static Control Spacer() => new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };

    private static ColorRect Rule() => new()
    {
        Color = new Color("c7a980"), CustomMinimumSize = new Vector2(0, 1),
        MouseFilter = MouseFilterEnum.Ignore
    };

    private void BuildView()
    {
        Theme = new Theme { DefaultFont = new SystemFont
            { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "sans-serif"] } };
        AddThemeStyleboxOverride("panel", _foundation);
        AddChild(_body);
        foreach (var heading in new[] { _title, _questionTitle, _seal })
            heading.AddThemeFontOverride("font", _song);
        _seal.AddThemeStyleboxOverride("normal", Box("982e27", "82251f", 2, 6, 2));
        _seal.AddThemeColorOverride("font_color", Paper);
        _title.AddThemeColorOverride("font_color", Ink);
        _service.AddThemeStyleboxOverride("normal", Box("ede4d3", "d4bd99", 3, 8, 3));
        _help.AddThemeColorOverride("font_color", Soft);
        _position.AddThemeColorOverride("font_color", Soft);
        _encoding.AddThemeColorOverride("font_color", Soft);
        _close.TooltipText = "切换视图，保留工程、草稿和光标   Esc";
        _stopRead.TooltipText = "停止连接或读取，保留当前文稿";
        _disconnect.TooltipText = "断开本地服务并关闭文稿";
        _browse.TooltipText = "选择其他工程目录，取消时保留当前工程   Ctrl+O";
        _filter.TooltipText = "按相对路径筛选文稿   Ctrl+F";
        Row(_body, _seal, _title, _service, Spacer(), _stopRead, _disconnect, _close);
        _body.AddChild(Rule());
        Row(_body, _path, _browse, _connect);
        _body.AddChild(_panes);

        _panes.AddChild(_library);
        _library.AddThemeStyleboxOverride("panel", Box("efe4d1", "c9b18d", 3, 10, 10));
        var shelf = new VBoxContainer();
        shelf.AddThemeConstantOverride("separation", 8);
        _library.AddChild(shelf);
        var label = new Label { Text = "工程文稿" };
        label.AddThemeColorOverride("font_color", Ink);
        _count.AddThemeColorOverride("font_color", Rose);
        _empty.AddThemeColorOverride("font_color", Soft);
        Row(shelf, label, Spacer(), _count);
        shelf.AddChild(_filter);
        shelf.AddChild(_empty);
        shelf.AddChild(_files);
        _files.AddThemeStyleboxOverride("panel", Box("efe4d1", "efe4d1", 2));
        _files.AddThemeStyleboxOverride("selected", Box("e5ccb0", "e5ccb0", 2));
        _files.AddThemeStyleboxOverride("selected_focus", Box("ead3be", "c39677", 2));
        _files.AddThemeStyleboxOverride("hovered", Box("f8f0e3", "f8f0e3", 2));
        _files.AddThemeConstantOverride("v_separation", 9);
        _files.AddThemeColorOverride("font_color", Ink);
        _files.AddThemeColorOverride("font_selected_color", Rose);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 7);
        _panes.AddChild(right);
        Row(right, _file, _encoding, _position, _save);
        right.AddChild(_editor);
        right.AddChild(_tabs);
        _tabs.AddChild(_issues);
        _tabs.AddChild(_outline);
        _tabs.AddChild(_preview);
        _tabs.SetTabTitle(2, "对白预览");
        _preview.TooltipText = "静态预览仅展示字面对白，不执行条件和调用。";
        _preview.AddThemeFontOverride("font", _song);
        _preview.AddThemeConstantOverride("line_spacing", 6);
        _tabs.AddThemeStyleboxOverride("panel", Box("fffaf0", "cfba9d", 2, 4, 4));
        var bar = _tabs.GetTabBar();
        bar.SetTabTooltip(0, "查看诊断并定位到行   Ctrl+1");
        bar.SetTabTooltip(1, "按场景跳转   Ctrl+2");
        bar.SetTabTooltip(2, "预览字面对白   Ctrl+3");
        bar.AddThemeStyleboxOverride("tab_selected", Box("fffaf0", "bd946f", 2, 10, 4));
        bar.AddThemeStyleboxOverride("tab_unselected", Box("ebdfcb", "d8c7ab", 2, 10, 4));
        bar.AddThemeStyleboxOverride("tab_hovered", Box("f7e6d2", "bb9877", 2, 10, 4));
        bar.AddThemeColorOverride("font_selected_color", Rose);
        bar.AddThemeColorOverride("font_unselected_color", Soft);
        bar.AddThemeColorOverride("font_hovered_color", Ink);
        Row(_body, _status, _help);
        AddChild(_question);
        _question.AddThemeConstantOverride("separation", 12);
        _questionTitle.AddThemeColorOverride("font_color", Rose);
        _question.AddChild(_questionTitle);
        _question.AddChild(Rule());
        _question.AddChild(_details);
        Row(_question, Spacer(), _cancel, _confirm);
        foreach (var field in new Control[] { _path, _filter, _editor, _preview, _details })
        {
            var style = Box("fffbf1", "cfb897", 3, 8, 5);
            field.AddThemeStyleboxOverride("normal", style);
            field.AddThemeStyleboxOverride("read_only", style);
            field.AddThemeColorOverride("font_color", Ink);
            field.AddThemeColorOverride("font_readonly_color", Ink);
            field.AddThemeColorOverride("font_placeholder_color", Soft);
            field.AddThemeColorOverride("caret_color", Rose);
            field.AddThemeColorOverride("selection_color", new Color("a8ceca"));
            field.AddThemeColorOverride("font_selected_color", Ink);
        }
        foreach (var list in new[] { _issues, _outline })
        {
            list.AddThemeStyleboxOverride("panel", Box("fffaf0", "fffaf0", 2, 5, 3));
            list.AddThemeStyleboxOverride("selected", Box("eedec6", "eedec6", 2));
            list.AddThemeStyleboxOverride("selected_focus", Box("ecd7ba", "c8956a", 2));
            list.AddThemeStyleboxOverride("hovered", Box("f3e7d4", "f3e7d4", 2));
            list.AddThemeConstantOverride("v_separation", 7);
            list.AddThemeColorOverride("font_color", Ink);
            list.AddThemeColorOverride("font_selected_color", Ink);
        }
        _editor.AddThemeFontOverride("font", new SystemFont
            { FontNames = ["Sarasa Mono SC", "Consolas", "Noto Sans Mono CJK SC", "monospace"] });
        _editor.AddThemeConstantOverride("line_spacing", 5);
        _editor.AddThemeColorOverride("line_number_color", new Color("866e59"));
        _editor.AddThemeColorOverride("current_line_color", new Color("bb914e23"));
        _order = [_path, _browse, _connect, _filter, _files, _editor, _save, bar,
            _issues, _outline, _preview, _stopRead, _disconnect, _close, _details, _cancel, _confirm];
        var focus = Box("00000000", "27766d", 3);
        focus.SetBorderWidthAll(2);
        foreach (var item in _order)
        {
            item.FocusMode = FocusModeEnum.All;
            item.AddThemeStyleboxOverride("focus", focus);
        }
        Resized += Arrange;
    }

    private void Arrange()
    {
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .82f, 2.5f);
        int Px(float size) => (int)Math.Round(size * scale);
        bool compact = Size.X < 820 || Size.Y < 520;
        Theme.DefaultFontSize = Px(16);
        _title.AddThemeFontSizeOverride("font_size", Px(25));
        _seal.AddThemeFontSizeOverride("font_size", Px(21));
        _questionTitle.AddThemeFontSizeOverride("font_size", Px(23));
        _editor.AddThemeFontSizeOverride("font_size", Px(18));
        _preview.AddThemeFontSizeOverride("font_size", Px(19));
        _help.AddThemeFontSizeOverride("font_size", Px(14));
        _help.Visible = Size.X >= Px(1120);
        _seal.Visible = Size.X >= 560;
        _encoding.Visible = !compact;
        _position.Visible = Size.X >= 740;
        _foundation.ContentMarginLeft = _foundation.ContentMarginRight = compact ? 8 : Px(24);
        _foundation.ContentMarginTop = _foundation.ContentMarginBottom = compact ? 5 : Px(17);
        _body.AddThemeConstantOverride("separation", compact ? 4 : Px(10));
        _panes.AddThemeConstantOverride("separation", compact ? 6 : Px(16));
        _library.CustomMinimumSize = new Vector2(Math.Clamp(Size.X * .235f, 138, Px(325)), 0);
    }

    private void UpdatePosition() => _position.Text = _story == null ? "" :
        $"{_editor.GetCaretLine() + 1} 行  {_editor.GetCaretColumn() + 1} 列";

    private void Status(string message, bool error = false)
    {
        _status.TooltipText = message;
        _status.Text = message.Replace('\n', ' ').Replace('\r', ' ');
        _status.AddThemeColorOverride("font_color", error ? Rose : Soft);
    }

    private void Error(Exception error)
    {
        string reason = error.Message;
        Status("操作失败 · " + reason, true);
        if (_story == null) _editor.PlaceholderText = reason;
    }

    private void Refresh()
    {
        bool online = _project != null && _host.Connected;
        _service.Text = _busy ? "处理中…" : !online ? "未连接" : _project!.Writable ? "已连接" : "已连接 · 只读";
        _service.AddThemeColorOverride("font_color", online ? Jade : Soft);
        _service.TooltipText = online && _project!.Errors.Length > 0 ?
            string.Join("\n", _project.Errors) : _service.Text;
        _path.Editable = !_busy && !online;
        _path.TooltipText = online ? _project!.Root : "选择或输入作者工程目录";
        if (online && _path.Text != _project!.Root) _path.Text = _project.Root;
        bool returnFromRead = !_busy && _stopRead.HasFocus();
        _stopRead.Visible = _busy && !_saving;
        _disconnect.Visible = !_stopRead.Visible && (online || _story != null);
        _disconnect.Disabled = _busy;
        _close.Disabled = _saving;
        _connect.Disabled = _browse.Disabled = _busy;
        _browse.Text = online ? "切换工程" : "选择目录";
        _connect.Text = online || _story != null ? "重新连接" : "启动并连接";
        _filter.Editable = !_busy && online;
        _editor.Editable = !_busy && _story != null && online && _project!.Writable;
        _save.Text = _conflict ? "核对磁盘" : "保存草稿";
        _save.TooltipText = _conflict ? "读取磁盘版本，保留编辑内容   Ctrl+S" : "核对差异后保存   Ctrl+S";
        _save.Disabled = _conflict ? _busy || !online || _story == null : !_editor.Editable || !_dirty;
        _file.Text = _story == null ? "选择 .story 文稿" : (_conflict ? "● 待核对    " : _dirty ? "● 未保存    " : "") + _story.Path;
        _file.AddThemeColorOverride("font_color", _conflict || _dirty ? Rose : Ink);
        _encoding.Text = _story?.Encoding.ToUpperInvariant() ?? "";
        _file.TooltipText = _story?.Path ?? "";
        if (returnFromRead && !_question.Visible && _picker is not { Visible: true })
            FocusWorkspace();
    }

    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree() || _picker is { Visible: true } ||
            input is not InputEventKey { Pressed: true, AltPressed: false } key) return;
        if (key.Echo)
        {
            // The initial Tab can move from the tree to CodeEdit. Repeats of
            // that same gesture must not reach its indentation binding.
            if (key.Keycode == Key.Tab) GetViewport().SetInputAsHandled();
            return;
        }
        bool shortcut = (key.CtrlPressed || key.MetaPressed) && !_question.Visible;
        bool workspaceKey = key.Keycode is Key.Tab or Key.F6 ||
            shortcut && key.Keycode is Key.S or Key.F or Key.O or Key.Key1 or Key.Key2 or Key.Key3;
        // A filter or path composition belongs to that field, never to the manuscript.
        if (workspaceKey && (_filter.HasFocus() && _fieldComposing(_filter) ||
            _path.HasFocus() && _fieldComposing(_path) || AwaitComposition()))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (shortcut && key.Keycode == Key.S) RequestSave();
        else if (shortcut && key.Keycode == Key.F && _filter.Editable)
            _filter.GrabFocus();
        else if (shortcut && key.Keycode == Key.O) Browse();
        else if (shortcut && key.Keycode is Key.Key1 or Key.Key2 or Key.Key3)
        {
            _tabs.CurrentTab = (int)key.Keycode - (int)Key.Key1;
            _tabs.GetCurrentTabControl().GrabFocus();
        }
        else if (key.Keycode is Key.Tab or Key.F6)
        {
            var focus = _order.Where(item => item.IsVisibleInTree() && item is not Button { Disabled: true }
                && (item == _path || item is not LineEdit { Editable: false })).ToArray();
            if (focus.Length == 0) return;
            int i = Array.IndexOf(focus, GetViewport().GuiGetFocusOwner());
            if (i < 0 && key.ShiftPressed) i = 0;
            focus[(i + (key.ShiftPressed ? -1 : 1) + focus.Length) % focus.Length].GrabFocus();
        }
        else return;
        GetViewport().SetInputAsHandled();
    }
}
