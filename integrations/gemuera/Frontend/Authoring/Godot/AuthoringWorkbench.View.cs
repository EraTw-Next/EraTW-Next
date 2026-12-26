#nullable enable
using System;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class AuthoringWorkbench
{
    private static readonly Color Mint = new("92ddc9"), Gold = new("efc780"), Rose = new("ff9f99"),
        Ivory = new("edf2e9"), Soft = new("a5c1c7");
    private readonly VBoxContainer _body = new(), _question = new() { Visible = false };
    private readonly Label _title = new() { Text = "口上工作台" }, _service = new() { Name = "AuthorConnection" },
        _file = new() { Name = "AuthorDocument", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill },
        _status = new() { Name = "AuthorStatus", ClipText = true }, _count = new(),
        _questionTitle = new() { ClipText = true };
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
    private readonly StyleBoxFlat _foundation = Box("0b1923", "0b1923", 0);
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
        button.AddThemeStyleboxOverride("normal", Box(primary ? "e8c588" : "193342", primary ? "edcc91" : "355666", 5, 12, 5));
        button.AddThemeStyleboxOverride("hover", Box(primary ? "f6dda9" : "234958", "86c6ba", 5, 12, 5));
        button.AddThemeStyleboxOverride("pressed", Box(primary ? "b5dbce" : "315469", "89ccb8", 5, 12, 5));
        button.AddThemeStyleboxOverride("disabled", Box("172936", "233e49", 5, 12, 5));
        foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(key, primary ? new Color("182531") : Ivory);
        button.AddThemeColorOverride("font_disabled_color", new Color("809aa1"));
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

    private void BuildView()
    {
        Theme = new Theme { DefaultFont = new SystemFont
            { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "sans-serif"] } };
        AddThemeStyleboxOverride("panel", _foundation);
        AddChild(_body);
        _title.AddThemeColorOverride("font_color", Gold);
        _file.AddThemeColorOverride("font_color", Ivory);
        _close.TooltipText = "返回游玩   Esc";
        _save.TooltipText = "核对差异后保存   Ctrl+S";
        _filter.TooltipText = "按相对路径筛选文稿   Ctrl+F";
        Row(_body, _title, _service, Spacer(), _close);
        Row(_body, _path, _browse, _connect);
        _body.AddChild(_panes);
        _panes.AddChild(_library);
        _library.AddThemeStyleboxOverride("panel", Box("102532", "213f4e", 7, 8, 8));
        var shelf = new VBoxContainer();
        _library.AddChild(shelf);
        var label = new Label { Text = "工程文稿" };
        _count.AddThemeColorOverride("font_color", Mint);
        Row(shelf, label, Spacer(), _count);
        shelf.AddChild(_filter);
        shelf.AddChild(_files);
        _files.AddThemeStyleboxOverride("panel", Box("102532", "102532", 3));
        _files.AddThemeStyleboxOverride("selected", Box("28545c", "28545c", 3));
        _files.AddThemeStyleboxOverride("selected_focus", Box("295769", "52978c", 3));
        _files.AddThemeConstantOverride("v_separation", 9);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _panes.AddChild(right);
        Row(right, _file, _save);
        right.AddChild(_editor);
        right.AddChild(_tabs);
        _tabs.AddChild(_issues);
        _tabs.AddChild(_outline);
        _tabs.AddChild(_preview);
        _tabs.SetTabTitle(2, "对白预览");
        _preview.PlaceholderText = "当前文稿没有字面对白。";
        _preview.TooltipText = "静态预览仅展示字面对白，不执行条件和调用。";
        _tabs.AddThemeStyleboxOverride("panel", Box("112630", "274350", 4, 3, 3));
        var bar = _tabs.GetTabBar();
        bar.AddThemeStyleboxOverride("tab_selected", Box("224957", "467168", 4, 12, 5));
        bar.AddThemeStyleboxOverride("tab_unselected", Box("10232e", "10232e", 4, 12, 5));
        bar.AddThemeColorOverride("font_selected_color", Mint);
        _body.AddChild(_status);
        AddChild(_question);
        _questionTitle.AddThemeColorOverride("font_color", Gold);
        _question.AddChild(_questionTitle);
        _question.AddChild(_details);
        Row(_question, Spacer(), _cancel, _confirm);
        foreach (var field in new Control[] { _path, _filter, _editor, _preview, _details })
        {
            var style = Box("0c1e2b", "294855", 5, 8, 5);
            field.AddThemeStyleboxOverride("normal", style);
            field.AddThemeStyleboxOverride("read_only", style);
            field.AddThemeColorOverride("font_color", Ivory);
            field.AddThemeColorOverride("font_readonly_color", Soft);
            field.AddThemeColorOverride("font_placeholder_color", Soft);
        }
        foreach (var list in new[] { _issues, _outline })
        {
            list.AddThemeStyleboxOverride("panel", Box("112630", "112630", 3, 5, 3));
            list.AddThemeConstantOverride("v_separation", 7);
            list.AddThemeColorOverride("font_color", Ivory);
        }
        _editor.AddThemeFontOverride("font", new SystemFont
            { FontNames = ["Sarasa Mono SC", "SimHei", "Noto Sans Mono CJK SC", "monospace"] });
        _editor.AddThemeConstantOverride("line_spacing", 4);
        _editor.AddThemeColorOverride("line_number_color", new Color("799eab"));
        _editor.AddThemeColorOverride("current_line_color", new Color("1c3a47"));
        _editor.AddThemeColorOverride("caret_color", Mint);
        _order = [_path, _browse, _connect, _filter, _files, _editor, _save, bar,
            _issues, _outline, _preview, _close, _details, _cancel, _confirm];
        foreach (var item in _order) item.FocusMode = FocusModeEnum.All;
        Resized += Arrange;
    }

    private void Arrange()
    {
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .82f, 2.5f);
        int Px(float size) => (int)Math.Round(size * scale);
        bool compact = Size.X < 820 || Size.Y < 520;
        Theme.DefaultFontSize = Px(16);
        _title.AddThemeFontSizeOverride("font_size", Px(24));
        _questionTitle.AddThemeFontSizeOverride("font_size", Px(21));
        _editor.AddThemeFontSizeOverride("font_size", Px(18));
        _foundation.ContentMarginLeft = _foundation.ContentMarginRight = compact ? 8 : Px(24);
        _foundation.ContentMarginTop = _foundation.ContentMarginBottom = compact ? 5 : Px(17);
        _body.AddThemeConstantOverride("separation", compact ? 4 : Px(11));
        _panes.AddThemeConstantOverride("separation", compact ? 6 : Px(16));
        _library.CustomMinimumSize = new Vector2(Math.Clamp(Size.X * .235f, 138, Px(325)), 0);
    }

    private void Status(string message, bool error = false)
    {
        _status.TooltipText = message;
        _status.Text = message.Replace('\n', ' ').Replace('\r', ' ');
        _status.AddThemeColorOverride("font_color", error ? Rose : Soft);
    }

    private void Error(Exception error)
    {
        string reason = error.Message;
        Status(reason, true);
        if (_story == null) _editor.PlaceholderText = reason;
    }

    private void Refresh()
    {
        bool online = _project != null && _host.Connected;
        _service.Text = _busy ? "处理中…" : !online ? "未连接" : _project!.Writable ? "已连接" : "已连接 · 只读";
        _service.AddThemeColorOverride("font_color", online ? Mint : Soft);
        _path.Editable = !_busy;
        _connect.Disabled = _browse.Disabled = _busy;
        _connect.Text = online ? "重新连接" : "启动并连接";
        _filter.Editable = !_busy && online;
        _editor.Editable = !_busy && _story != null && online && _project!.Writable;
        _save.Disabled = !_editor.Editable || !_dirty;
        _file.Text = _story == null ? "选择 .story 文稿" :
            (_dirty ? "●  " : "") + _story.Path + "    " + _story.Encoding.ToUpperInvariant();
        _file.TooltipText = _story?.Path ?? "";
    }

    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree() || _picker is { Visible: true } ||
            input is not InputEventKey { Pressed: true, Echo: false, AltPressed: false } key) return;
        if ((!_question.Visible && (key.CtrlPressed || key.MetaPressed)) && key.Keycode == Key.S)
            RequestSave();
        else if (!_question.Visible && key.CtrlPressed && key.Keycode == Key.F)
            _filter.GrabFocus();
        else if (key.Keycode is Key.Tab or Key.F6)
        {
            var focus = _order.Where(item => item.IsVisibleInTree() && item is not Button { Disabled: true }).ToArray();
            if (focus.Length == 0) return;
            int i = Array.IndexOf(focus, GetViewport().GuiGetFocusOwner());
            focus[(i + (key.ShiftPressed ? -1 : 1) + focus.Length) % focus.Length].GrabFocus();
        }
        else return;
        GetViewport().SetInputAsHandled();
    }
}
