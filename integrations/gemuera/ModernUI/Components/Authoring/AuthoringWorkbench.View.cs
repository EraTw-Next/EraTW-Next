#nullable enable
using System;
using System.Linq;
using System.Text;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class AuthoringWorkbench
{
    internal event Action? RecallRequested;
    private FolioSkin _skin;
    private readonly VBoxContainer _body = new(), _question = new() { Visible = false };
    private readonly Label _title = new() { Text = "作者工作台", ThemeTypeVariation = "FolioTitle" }, _service = new() { Name = "AuthorConnection" },
        _file = new() { Name = "AuthorDocument", ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill },
        _status = new() { Name = "AuthorStatus", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill }, _count = new(),
        _questionTitle = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, ThemeTypeVariation = "FolioSection" },
        _empty = new() { ClipText = true, HorizontalAlignment = HorizontalAlignment.Center },
        _position = new() { Name = "AuthorCaret" }, _encoding = new(),
        _noMatch = new() { Text = "未找到", Visible = false, ThemeTypeVariation = "FolioWarning" },
        _help = new() { Name = "AuthorHelp", Text = "Ctrl+F  查找    Ctrl+S  保存    Tab  切换焦点    Esc  返回" };
    private readonly LineEdit _find = new()
    {
        Name = "AuthorFind", PlaceholderText = "在当前文稿中查找", ClearButtonEnabled = true,
        SizeFlagsHorizontal = SizeFlags.ExpandFill
    };
    private HBoxContainer _searchRow = null!;
    private readonly LineEdit _path = new()
    {
        Name = "AuthorProject", PlaceholderText = "选择或输入作者工程目录", SizeFlagsHorizontal = SizeFlags.ExpandFill
    };
    private readonly LineEdit _filter = new() { Name = "AuthorFilter", PlaceholderText = "筛选文稿…", ClearButtonEnabled = true };
    private readonly Tree _files = new()
    {
        Name = "AuthorFiles", HideRoot = true, ScrollHorizontalEnabled = false, SizeFlagsVertical = SizeFlags.ExpandFill
    };
    private readonly Button _connect = Button("AuthorConnect", "连接工程"),
        _stopRead = Button("AuthorCancelRead", "取消读取"),
        _disconnect = Button("AuthorDisconnect", "断开工程"),
        _close = Button("AuthorClose", "返回游玩"), _browse = Button("AuthorBrowse", "选择目录"),
        _save = Button("AuthorSave", "保存草稿"), _confirm = Button("AuthorConfirm", "确认"),
        _fold = Button("AuthorTools", "收起工具"), _findKey = Button("AuthorFindKey", "查找"),
        _hide = Button("AuthorPrivacy", "隐私"),
        _cancel = Button("AuthorCancel", "取消");
    private readonly CodeEdit _editor = new()
    {
        Name = "AuthorEditor", GuttersDrawLineNumbers = true, HighlightCurrentLine = true,
        IndentAutomatic = false, Editable = false, DeselectOnFocusLossEnabled = false,
        SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 3.3f,
        WrapMode = TextEdit.LineWrappingMode.Boundary
    };
    private readonly ItemList _issues = new() { Name = "AuthorDiagnostics" }, _outline = new() { Name = "AuthorOutline" };
    private readonly TextEdit _preview = ReadOnlyText("AuthorPreview"), _details = ReadOnlyText("AuthorReview");
    private readonly TabContainer _tabs = new() { Name = "AuthorInspector", SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly PanelContainer _library = new() { Name = "AuthorLibrary" };
    private readonly StyleBoxFlat _foundation = new();
    private readonly HBoxContainer _panes = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private Control[] _order = [];

    private static TextEdit ReadOnlyText(string name) => new()
    {
        Name = name, Editable = false, WrapMode = TextEdit.LineWrappingMode.Boundary,
        SizeFlagsVertical = SizeFlags.ExpandFill
    };

    private static Button Button(string name, string caption) => new()
    {
        Name = name, Text = caption, MouseDefaultCursorShape = CursorShape.PointingHand
    };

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
        AddThemeStyleboxOverride("panel", _foundation);
        AddChild(_body);
        _close.TooltipText = "保留工程、草稿与光标   Esc";
        _stopRead.TooltipText = "停止连接或读取，保留当前文稿";
        _disconnect.TooltipText = "断开服务并关闭文稿，未保存时需确认";
        _browse.TooltipText = "切换工程，取消时保留当前工程   Ctrl+O";
        _filter.TooltipText = "按相对路径筛选文稿   Ctrl+Shift+F";
        _filter.TextSubmitted += _ =>
        {
            if (!_filter.Editable || _fieldComposing(_filter) || _leaves.Count == 0) return;
            if (_leaves.Count == 1)
            {
                var match = _leaves.Values.First();
                if (match.GetMetadata(0).AsString() == Document) _editor.GrabFocus();
                else match.Select(0);
            }
            else _files.GrabFocus();
        };
        _hide.Pressed += () => PrivacyRequested?.Invoke();
        Row(_body, _title, _service, Spacer(), _stopRead, _disconnect, _hide, _close);
        Row(_body, _path, _browse, _connect);
        _body.AddChild(_panes);
        _panes.AddChild(_library);
        var shelf = new VBoxContainer();
        shelf.AddThemeConstantOverride("separation", 7);
        _library.AddChild(shelf);
        var label = new Label { Text = "工程文稿", ThemeTypeVariation = "FolioSection" };
        var memo = Button("AuthorRecall", "记忆预览");
        memo.TooltipText = "隔离草稿、角色可见范围与 RiverFix 校准。不会写入文稿或玩家记忆。";
        memo.Pressed += () => RecallRequested?.Invoke();
        Row(shelf, label, Spacer(), _count, memo);
        shelf.AddChild(_filter);
        shelf.AddChild(_empty);
        shelf.AddChild(_files);
        _files.AddThemeConstantOverride("v_separation", 7);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 5);
        _panes.AddChild(right);
        _fold.ToggleMode = true;
        _fold.TooltipText = "诊断、大纲与对白预览   Ctrl+1 / 2 / 3";
        _fold.Toggled += _ => ShowTools();
        _findKey.TooltipText = "查找文稿内容   Ctrl+F";
        _findKey.Pressed += OpenFind;
        Row(right, _file, _encoding, _position, _findKey, _fold, _save);
        var previous = Button("AuthorFindPrevious", "上一个");
        var next = Button("AuthorFindNext", "下一个");
        var done = Button("AuthorFindClose", "完成");
        _searchRow = Row(right, _find, _noMatch, previous, next, done);
        _searchRow.Hide();
        _find.TooltipText = "Enter 查找下一处，Shift+Enter 查找上一处";
        _find.TextChanged += term =>
        {
            _noMatch.Hide();
            _editor.SetSearchText(term);
        };
        _find.KeepEditingOnTextSubmit = true;
        _find.TextSubmitted += _ => FindText(Input.IsKeyPressed(Key.Shift));
        previous.Pressed += () => FindText(true);
        next.Pressed += () => FindText(false);
        done.Pressed += CloseFind;
        right.AddChild(_editor);
        _editor.Resized += () =>
        {
            if (_story == null || !_editor.IsVisibleInTree() || !_editor.HasFocus() && !_editor.HasSelection()) return;
            // Godot counts a partially clipped last line as visible. Keep a
            // search hit readable when the inspector takes back its rows.
            int bottom = _editor.GetPosAtLineColumn(_editor.GetCaretLine(), _editor.GetCaretColumn()).Y;
            if (bottom < _editor.GetLineHeight() || bottom > _editor.Size.Y - 5)
                _editor.CenterViewportToCaret();
        };
        right.AddChild(_tabs);
        _tabs.AddChild(_issues);
        _tabs.AddChild(_outline);
        _issues.Resized += _issues.EnsureCurrentIsVisible;
        _outline.Resized += _outline.EnsureCurrentIsVisible;
        _tabs.AddChild(_preview);
        _tabs.SetTabTitle(2, "对白预览");
        _preview.TooltipText = "仅展示字面对白，不执行条件和调用。";
        _preview.AddThemeConstantOverride("line_spacing", 5);
        var bar = _tabs.GetTabBar();
        bar.SetTabTooltip(0, "查看诊断并定位到行   Ctrl+1");
        bar.SetTabTooltip(1, "按场景跳转   Ctrl+2");
        bar.SetTabTooltip(2, "预览字面对白   Ctrl+3");
        Row(_body, _status, _help);
        AddChild(_question);
        _question.AddThemeConstantOverride("separation", 12);
        _question.AddChild(_questionTitle);
        _question.AddChild(_details);
        Row(_question, Spacer(), _cancel, _confirm);
        foreach (var note in new[] { _help, _position, _encoding, _empty }) note.ThemeTypeVariation = "FolioNote";
        _count.ThemeTypeVariation = "FolioValue";
        _editor.AddThemeFontOverride("font", new SystemFont
            { FontNames = ["Sarasa Mono SC", "Consolas", "Noto Sans Mono CJK SC", "monospace"] });
        _editor.AddThemeConstantOverride("line_spacing", 4);
        _order = [_path, _browse, _connect, memo, _filter, _files, _editor, _findKey, _find, previous, next,
            done, _fold, _save, bar, _issues, _outline, _preview, _hide, _stopRead, _disconnect, _close,
            _details, _cancel, _confirm];
        foreach (var item in _order) item.FocusMode = FocusModeEnum.All;
        Resized += Arrange;
    }

    internal void SetSkin((FolioSkin Skin, Theme Theme) appearance)
    {
        var (skin, theme) = appearance;
        if (_skin == skin && Theme != null) return;
        _skin = skin;
        // The editor scales its default size independently. Share fonts and
        // styles without changing the settings or command sheets on resize.
        Theme = (Theme)theme.Duplicate();
        Color paper = skin.Solid, ink = skin.Ink, gold = skin.Gold;
        Color selected = paper.Lerp(skin.Accent, .38f);
        _foundation.BgColor = paper;
        _library.AddThemeStyleboxOverride("panel", skin.Plate(skin.Raised, skin.Line, 1, 9, 9));
        _service.AddThemeStyleboxOverride("normal", skin.Plate(skin.Raised, skin.Line, 1, 8, 3));
        _preview.AddThemeFontOverride("font", theme.GetFont("font", "FolioTitle"));
        var plate = skin.Plate(paper.Lerp(skin.Shade, .35f), skin.Line, 1, 8, 5);
        foreach (var field in new Control[] { _path, _filter, _find, _editor, _preview, _details })
        {
            field.AddThemeStyleboxOverride("normal", plate);
            field.AddThemeStyleboxOverride("read_only", plate);
            field.AddThemeColorOverride("font_color", ink);
            field.AddThemeColorOverride(field is LineEdit ? "font_uneditable_color" : "font_readonly_color", ink);
            field.AddThemeColorOverride("font_placeholder_color", skin.Muted);
            field.AddThemeColorOverride("caret_color", gold);
            field.AddThemeColorOverride("selection_color", selected);
            field.AddThemeColorOverride("font_selected_color", ink);
        }
        _editor.AddThemeColorOverride("line_number_color", skin.Muted);
        _editor.AddThemeColorOverride("current_line_color", new Color(gold, .09f));
        _editor.AddThemeColorOverride("search_result_color", new Color(gold, .22f));
        _editor.AddThemeColorOverride("search_result_border_color", gold);
        var highlight = skin.Plate(selected, gold, 0, 5, 3);
        var hover = skin.Plate(paper.Lerp(gold, .14f), skin.Line, 0, 5, 3);
        foreach (var list in new Control[] { _files, _issues, _outline })
        {
            list.AddThemeStyleboxOverride("panel", skin.Plate(skin.Raised, skin.Line, 0, 5, 3));
            list.AddThemeStyleboxOverride("selected", highlight);
            list.AddThemeStyleboxOverride("selected_focus", highlight);
            list.AddThemeStyleboxOverride("hovered", hover);
            list.AddThemeStyleboxOverride("hovered_selected", highlight);
            list.AddThemeConstantOverride("v_separation", 7);
            foreach (string role in new[] { "font_color", "font_selected_color", "font_hovered_color", "font_hovered_selected_color" })
                list.AddThemeColorOverride(role, ink);
        }
        _tabs.AddThemeStyleboxOverride("panel", skin.Plate(skin.Raised, skin.Line, 1, 4, 3));
        _tabs.AddThemeStyleboxOverride("tab_selected", skin.Plate(selected, gold, 1));
        _tabs.AddThemeStyleboxOverride("tab_unselected", skin.Plate(paper, Colors.Transparent, 1));
        _tabs.AddThemeStyleboxOverride("tab_hovered", skin.Plate(skin.Raised, skin.Line, 1));
        _tabs.AddThemeColorOverride("font_selected_color", ink);
        _tabs.AddThemeColorOverride("font_unselected_color", skin.Muted);
        _tabs.AddThemeColorOverride("font_hovered_color", gold);
        var focus = skin.Plate(Colors.Transparent, gold, 2, 0, 0);
        foreach (var item in _order)
            if (item is not Godot.Button) item.AddThemeStyleboxOverride("focus", focus);
        foreach (var primary in new[] { _save, _confirm })
            primary.AddThemeStyleboxOverride("normal", skin.Plate(selected, gold, 1));
        if (_analysis != null) ColorIssues(_analysis);
    }

    private void Arrange()
    {
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .82f, 2.5f);
        int Px(float size) => (int)Math.Round(size * scale);
        bool compact = Size.X < 820 || Size.Y < 520;
        if (Theme != null) Theme.DefaultFontSize = Px(16);
        _title.AddThemeFontSizeOverride("font_size", Px(compact ? 20 : 24));
        _questionTitle.AddThemeFontSizeOverride("font_size", Px(23));
        _editor.AddThemeFontSizeOverride("font_size", Px(18));
        _preview.AddThemeFontSizeOverride("font_size", Px(19));
        _help.AddThemeFontSizeOverride("font_size", Px(14));
        _help.Visible = Size.X >= Px(1120);
        _position.TooltipText = "当前行与列";
        _encoding.Visible = !compact;
        _position.Visible = Size.X >= 600;
        // Keep two selectable rows below the tab bar at the smallest window.
        // Taller windows give the remaining space to the manuscript.
        _tabs.CustomMinimumSize = new Vector2(0, Px(compact ? 116 : 148));
        _foundation.ContentMarginLeft = _foundation.ContentMarginRight = compact ? 8 : Px(18);
        _foundation.ContentMarginTop = _foundation.ContentMarginBottom = compact ? 5 : Px(12);
        _body.AddThemeConstantOverride("separation", compact ? 4 : Px(7));
        _panes.AddThemeConstantOverride("separation", compact ? 6 : Px(16));
        _library.CustomMinimumSize = new Vector2(Math.Clamp(Size.X * .2f, 138, Px(300)), 0);
    }

    private void UpdatePosition() => _position.Text = _story == null ? "" :
        $"{_editor.GetCaretLine() + 1} 行  {_editor.GetCaretColumn() + 1} 列";

    private void ShowTools()
    {
        int count = _analysis?.Diagnostics.Length ?? 0;
        _tabs.Visible = _story != null && !_fold.ButtonPressed;
        _fold.Text = _tabs.Visible ? "收起工具" : count > 0 ? $"诊断 {count}" : "展开工具";
    }

    private void OpenFind()
    {
        if (_story == null || AwaitComposition()) return;
        if (_editor.HasSelection() && _editor.GetSelectionFromLine() == _editor.GetSelectionToLine())
            _find.Text = _editor.GetSelectedText();
        _noMatch.Hide();
        _searchRow.Show();
        _editor.SetSearchText(_find.Text);
        _find.GrabFocus();
        _find.SelectAll();
    }

    private void CloseFind()
    {
        _editor.SetSearchText("");
        _searchRow.Hide();
        _editor.GrabFocus();
    }

    private void FindText(bool backwards)
    {
        string term = _find.Text;
        if (term.Length == 0 || _fieldComposing(_find)) return;
        int line = _editor.GetCaretLine(), column = _editor.GetCaretColumn();
        if (_editor.HasSelection())
        {
            line = backwards ? _editor.GetSelectionFromLine() : _editor.GetSelectionToLine();
            column = backwards ? _editor.GetSelectionFromColumn() : _editor.GetSelectionToColumn();
        }
        if (backwards && --column < 0)
        {
            line = line == 0 ? _editor.GetLineCount() - 1 : line - 1;
            column = _editor.GetLine(line).EnumerateRunes().Count();
        }
        var match = _editor.Search(term, backwards ? (uint)TextEdit.SearchFlags.Backwards : 0, line, column);
        _noMatch.Visible = match.X < 0;
        if (match.X < 0) return;
        int end = match.X + term.EnumerateRunes().Count();
        Jump(match.Y + 1, end, focus: false);
        _editor.Select(match.Y, match.X, match.Y, end);
        _find.GrabFocus();
    }

    private void Status(string message, bool error = false)
    {
        _status.TooltipText = message;
        _status.Text = message.Replace('\n', ' ').Replace('\r', ' ');
        _status.ThemeTypeVariation = error ? "FolioWarning" : "FolioNote";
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
        _service.Text = _saving ? "保存中…" : _busy ? "读取中…" : !online ? "未连接" : _project!.Writable ? "可编辑" : "只读";
        _service.ThemeTypeVariation = online ? "FolioValue" : "FolioNote";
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
        _connect.Text = online || _story != null ? "重新连接" : "连接工程";
        _filter.Editable = !_busy && online;
        _editor.Editable = !_busy && _story != null && online && _project!.Writable;
        _save.Text = _conflict ? "核对磁盘" : "保存草稿";
        _save.TooltipText = _conflict ? "读取磁盘版本，保留编辑内容   Ctrl+S" : "核对差异后保存   Ctrl+S";
        _save.Disabled = _conflict ? _busy || !online || _story == null : !_editor.Editable || !_dirty;
        int slash = Document?.LastIndexOf('/') ?? -1;
        string name = slash < 0 ? Document ?? "文稿" : Document![(slash + 1)..] + "    /    " + Document[..slash];
        _file.Text = (_conflict ? "● 待核对    " : _dirty ? "● 未保存    " : "") + name;
        _file.ThemeTypeVariation = _conflict || _dirty ? "FolioWarning" : "Label";
        _fold.Visible = _findKey.Visible = _story != null;
        ShowTools();
        _encoding.Text = _story?.Encoding.ToUpperInvariant() ?? "";
        _file.TooltipText = _story?.Path ?? "";
        DocumentChanged?.Invoke(Document, _dirty || _conflict);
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
        if (workspaceKey && AwaitComposition())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (shortcut && key.Keycode == Key.S) RequestSave();
        else if (shortcut && key.Keycode == Key.F)
        {
            if ((key.ShiftPressed || _story == null) && _filter.Editable)
            {
                _filter.GrabFocus();
                _filter.SelectAll();
            }
            else OpenFind();
        }
        else if (shortcut && key.Keycode == Key.O) Browse();
        else if (shortcut && key.Keycode is Key.Key1 or Key.Key2 or Key.Key3)
        {
            if (_story == null) return;
            _fold.ButtonPressed = false;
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
