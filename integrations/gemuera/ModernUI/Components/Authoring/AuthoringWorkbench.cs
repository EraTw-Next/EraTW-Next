#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>The tab owns its editor and its local connection, never the game session.</summary>
internal sealed partial class AuthoringWorkbench : PanelContainer
{
    private IAuthoringWorkbenchHost _host = null!;
    private AuthorProject? _project;
    private AuthorStory? _story;
    private AuthorAnalysis? _analysis;
    private readonly Dictionary<string, TreeItem> _leaves = new(StringComparer.Ordinal);
    private readonly HashSet<int> _marked = [];
    private Action? _confirmed, _approvalPress;
    private FileDialog? _picker;
    private bool _dirty, _busy, _checking, _filling, _saveWanted;
    private bool _saving, _conflict;
    private string _observedText = "";
    private int _visit, _version;
    private double _debounce = -1;

    public event Action? CloseRequested;
    internal event Action? PrivacyRequested;
    internal event Action<string?, bool>? DocumentChanged;

    private readonly Func<bool> _composing;
    private readonly Func<LineEdit, bool> _fieldComposing;

    public AuthoringWorkbench() : this(null) { }

    internal AuthoringWorkbench(Func<bool>? composing, Func<LineEdit, bool>? fieldComposing = null)
    {
        _composing = composing ?? _editor.HasImeText;
        _fieldComposing = fieldComposing ?? (field => field.HasImeText());
        Name = "AuthoringWorkbench";
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        BuildView();
        _browse.Pressed += Browse;
        _connect.Pressed += Connect;
        _path.TextSubmitted += _ => Connect();
        _filter.TextChanged += _ => PopulateTree();
        _files.ItemSelected += SelectFile;
        _editor.TextChanged += Edited;
        _editor.LinesEditedFrom += (from, to) =>
        {
            if (from != to && _marked.Count != 0) ClearMarks((int)(to - from));
        };
        _editor.CaretChanged += UpdatePosition;
        _save.Pressed += RequestSave;
        _close.Pressed += RequestClose;
        _disconnect.Pressed += DisconnectProject;
        int? readPress = null;
        UiButtons.GuardPress(_stopRead, () => readPress = _visit, () => readPress = null);
        _stopRead.VisibilityChanged += () => readPress = null;
        _stopRead.Pressed += () =>
        {
            if (readPress == _visit && _stopRead.IsVisibleInTree()) CancelRead();
        };
        _cancel.Pressed += () => FinishQuestion(false);
        UiButtons.GuardPress(_confirm, () => _approvalPress = _confirmed, () => _approvalPress = null);
        _confirm.VisibilityChanged += () => _approvalPress = null;
        _confirm.Pressed += () =>
        {
            if (_approvalPress != null && ReferenceEquals(_approvalPress, _confirmed) &&
                _confirm.IsVisibleInTree() && !_confirm.Disabled) FinishQuestion(true);
        };
        _issues.ItemClicked += (i, _, button) => { if (button == (int)MouseButton.Left) GoToIssue(i); };
        _issues.ItemActivated += GoToIssue;
        _outline.ItemClicked += (i, _, button) => { if (button == (int)MouseButton.Left) GoToScene(i); };
        _outline.ItemActivated += GoToScene;
        SetProcess(false);
    }

    public void Bind(IAuthoringWorkbenchHost host, string? projectPath = null)
    {
        _host = host;
        _path.Text = projectPath ?? System.Environment.GetEnvironmentVariable("ERATW_AUTHOR_PROJECT") ?? "";
        ResetWorkspace();
    }

    // TextChanged can arrive after a save, switch or exit request in the same frame.
    public bool HasDraft => _story != null && (_conflict || _editor.Text != _story.Text || _composing());

    private bool AwaitComposition()
    {
        if (IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is LineEdit field &&
            IsAncestorOf(field) && _fieldComposing(field)) return true;
        if (_story == null || !_composing()) return false;
        _saveWanted = false;
        if (IsVisibleInTree())
        {
            Status("请先完成输入法选字，再继续操作。");
            if (!_editor.HasFocus()) _editor.GrabFocus();
        }
        return true;
    }
    public bool Saving => _saving;
    private string? Document => _story?.Path;

    public void Activate(bool fromTitle = false, bool fromSettings = false, int privacyKey = 10)
    {
        _title.Text = fromSettings ? "设置  /  作者工作台" : "作者工作台";
        _close.Text = fromSettings ? "返回设置" : fromTitle ? "返回标题" : "返回游玩";
        _hide.Text = $"遮屏 · F{privacyKey} 恢复";
        _hide.TooltipText = $"编辑时按 Ctrl+F{privacyKey} 遮屏并静音，单按 F{privacyKey} 恢复";
        Show();
        SetProcessInput(true);
        SetProcess(true);
        Arrange();
        FocusWorkspace();
    }

    internal void FocusWorkspace()
    {
        if (!IsVisibleInTree()) return;
        if (_question.Visible) _cancel.GrabFocus();
        else if (_stopRead.Visible) _stopRead.GrabFocus();
        else if (_story != null) _editor.GrabFocus();
        else if (_path.Text.Length == 0) _path.GrabFocus();
        else _connect.GrabFocus();
    }

    public void RequestClose()
    {
        if (_picker != null) { CancelPicker(); return; }
        if (_question.Visible) { FinishQuestion(false); return; }
        if (_saving || AwaitComposition()) return;
        if (_searchRow.Visible) { CloseFind(); return; }
        if (CloseRequested != null) CloseRequested.Invoke();
        else Suspend();
    }

    public void Suspend()
    {
        Edited();
        _saveWanted = false;
        SetProcess(false);
        SetProcessInput(false);
        CancelPicker();
        Hide();
    }

    public void ConfirmExit(Action exit)
    {
        if (_busy || _question.Visible || _picker is { Visible: true } || AwaitComposition()) return;
        Ask("退出并放弃未保存的文稿？", "取消可继续编辑，按 Ctrl + S 核对后保存。\n\n" +
            _story?.Root + "\n" + _story?.Path, "放弃并退出", exit);
    }

    private void CancelRead()
    {
        if (!_busy || _saving) return;
        // Invalidate replies before disconnecting. A late completion belongs
        // to the old service even if the same project is immediately reopened.
        ++_visit;
        _host.Disconnect();
        _busy = _checking = _saveWanted = false;
        _debounce = -1;
        _project = null;
        if (_story != null) _path.Text = _story.Root;
        PopulateTree();
        RenderAnalysis(null);
        Refresh();
        Status(_story == null ? "已取消读取。" : "已取消读取，保留原文稿。重新连接后可继续编辑。");
        _connect.GrabFocus();
    }

    private void DisconnectProject()
    {
        if (_busy || _question.Visible) return;
        GuardDraft(() =>
        {
            _visit++;
            _host.Disconnect();
            ResetWorkspace();
            _path.GrabFocus();
        });
    }

    public Task ShutdownAsync()
    {
        Shutdown();
        return _host.DrainAsync();
    }

    public void Shutdown()
    {
        _visit++;
        SetProcess(false);
        SetProcessInput(false);
        Hide();
        CancelPicker();
        _host?.Disconnect();
        _confirmed = _approvalPress = null;
        _question.Hide();
        _body.Show();
        ResetWorkspace();
    }

    public override void _ExitTree()
    {
        DocumentChanged = null;
        Shutdown();
        // Normal shutdown already awaited DrainAsync. A forced tree removal
        // must not synchronously wait for a pending save on the Godot thread.
        if (_host != null) _ = DisposeAfterDrainAsync(_host);
    }

    private static async Task DisposeAfterDrainAsync(IAuthoringWorkbenchHost host)
    {
        try { await host.DrainAsync().ConfigureAwait(false); }
        finally { host.Dispose(); }
    }

    private void ResetWorkspace()
    {
        _project = null;
        _saving = _busy = false;
        _filter.Text = "";
        PopulateTree();
        Display(null);
        Status("选择独立作者工程。未标记的目录将以只读方式打开。");
    }

    private void Browse()
    {
        if (_busy || _question.Visible || _picker is { Visible: true } || AwaitComposition()) return;
        // A review can still populate diagnostics, but its save prompt must
        // not compete with the new project selection or its draft guard.
        _saveWanted = false;
        CancelPicker();
        var picker = _picker = new FileDialog
        {
            Title = "选择作者工程", FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = false
        };
        picker.Canceled += () =>
        {
            if (!ReferenceEquals(_picker, picker)) return;
            CancelPicker();
            if (IsVisibleInTree()) _browse.GrabFocus();
        };
        picker.DirSelected += directory =>
        {
            if (!ReferenceEquals(_picker, picker)) return;
            CancelPicker();
            if (_busy || _question.Visible || !IsVisibleInTree()) return;
            // Choosing the same directory keeps the document, caret and undo history.
            if (_story is { } current && SameDirectory(current.Root, directory))
            {
                _path.Text = current.Root;
                if (_host.Connected) _editor.GrabFocus();
                else Connect();
                return;
            }
            GuardDraft(() => { _path.Text = directory; LoadStory(null); });
        };
        AddChild(picker);
        picker.PopupCenteredRatio(.8f);
    }

    internal void CancelPicker()
    {
        // Retire the operation before hiding. A late signal cannot be
        // attributed to the next visit even when the panel is visible again.
        var picker = _picker;
        _picker = null;
        picker?.Hide();
        picker?.QueueFree();
    }

    private static bool SameDirectory(string root, string directory)
    {
        static string Normalize(string path) => System.IO.Path.TrimEndingDirectorySeparator(
            path.Replace(System.IO.Path.AltDirectorySeparatorChar, System.IO.Path.DirectorySeparatorChar));
        return string.Equals(Normalize(root), Normalize(directory),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private void Connect()
    {
        if (_busy || _question.Visible || AwaitComposition()) return;
        Edited();
        if (string.IsNullOrWhiteSpace(_path.Text)) { Browse(); return; }
        if (_story is { } current && SameDirectory(current.Root, _path.Text.Trim()))
        {
            _path.Text = current.Root;
            LoadStory(null, reconnect: current);
            return;
        }
        GuardDraft(() => LoadStory(null));
    }

    private void SelectFile()
    {
        if (_project == null || _filling || _files.GetSelected() is not { } item) return;
        // Tree updates its selection before ItemSelected. A blocked switch
        // must not label an unrelated file as the draft being saved.
        if (_busy || _question.Visible) { SelectCurrent(); return; }
        var path = item.GetMetadata(0).AsString();
        if (path.Length == 0 || path == _story?.Path) return;
        GuardDraft(() => LoadStory(path));
    }

    private void PopulateTree()
    {
        _filling = true;
        _files.Clear();
        _leaves.Clear();
        string filter = _filter.Text.Trim();
        var folders = new Dictionary<string, TreeItem> { [""] = _files.CreateItem() };
        foreach (string path in _project?.Files ?? [])
        {
            if (!path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var parts = path.Split('/');
            string folder = "";
            var parent = folders[""];
            for (int i = 0; i < parts.Length - 1; i++)
            {
                folder += parts[i] + "/";
                if (!folders.TryGetValue(folder, out var section))
                {
                    section = folders[folder] = _files.CreateItem(parent);
                    section.SetText(0, parts[i]);
                    section.SetAutowrapMode(0, TextServer.AutowrapMode.WordSmart);
                    section.SetTooltipText(0, folder);
                    section.SetSelectable(0, false);
                }
                parent = section;
            }
            var leaf = _leaves[path] = _files.CreateItem(parent);
            leaf.SetText(0, parts[^1]);
            leaf.SetAutowrapMode(0, TextServer.AutowrapMode.WordSmart);
            leaf.SetTooltipText(0, path);
            leaf.SetMetadata(0, path);
        }
        _count.Text = _leaves.Count.ToString();
        _empty.Text = _project == null ? "尚未连接工程" :
            _project.Files.Length == 0 ? "暂无 .story 文稿" : "没有匹配的文稿";
        _empty.Visible = _leaves.Count == 0;
        _files.Visible = !_empty.Visible;
        _filling = false;
        SelectCurrent();
    }

    private void SelectCurrent()
    {
        if (_story == null || !_leaves.TryGetValue(_story.Path, out var item))
        {
            // A cancelled switch must not label the filtered sibling as open.
            _files.DeselectAll();
            return;
        }
        _filling = true;
        item.Select(0);
        _files.ScrollToItem(item);
        _filling = false;
    }

    private async void LoadStory(string? path, int targetLine = 1, AuthorStory? reconnect = null)
    {
        bool switching = path == null;
        AuthorProject? candidate = null;
        int visit = ++_visit;
        _busy = true;
        _checking = _saveWanted = false;
        _debounce = -1;
        try
        {
            if (path == null)
            {
                _project = null;
                if (reconnect == null) _filter.Text = "";
                PopulateTree();
                // Connecting retires the previous service. Keep the old editor
                // read-only, including its undo history, until the new file opens.
                RenderAnalysis(null);
                Refresh();
                Status("正在启动本地编辑服务并读取工程…");
                var project = await _host.ConnectAsync(_path.Text.Trim());
                if (visit != _visit) return;
                candidate = project;
                if (reconnect != null && (project.Root != reconnect.Root || !project.Files.Contains(reconnect.Path)))
                    throw new InvalidOperationException("原文稿已不在此工程。编辑内容已保留，可复制到安全位置。");
                path = reconnect?.Path ?? project.Files.FirstOrDefault();
                if (path == null)
                {
                    if (project.Errors.Length > 0 && _story != null)
                        throw new InvalidOperationException(string.Join("\n", project.Errors));
                    _project = project;
                    PopulateTree();
                    Display(null);
                    if (project.Errors.Length > 0) Status(string.Join("\n", project.Errors), true);
                    else Status("已连接。工程内没有 .story 文稿。");
                    return;
                }
            }
            Refresh();
            Status("正在读取 " + path);
            var story = await _host.OpenAsync(path);
            if (visit != _visit) return;
            if (story.Root != (candidate ?? _project)?.Root || story.Path != path)
                throw new InvalidOperationException("打开的文稿与所选工程不一致。");
            if (candidate != null)
            {
                _project = candidate;
                PopulateTree();
            }
            if (reconnect != null)
            {
                // Even a clean buffer may have redo history. A changed disk
                // revision must be reviewed before adopting a new baseline.
                if (story.Revision != reconnect.Revision && story.Text != _editor.Text)
                {
                    MarkConflict();
                    return;
                }
                AcceptBaseline(story);
                if (_dirty)
                    Status(_project!.Writable ? "已恢复草稿，正在重新检查…" : "工程只读。已保留草稿，可复制到安全位置。", !_project.Writable);
            }
            else
            {
                Display(story);
                if (targetLine > 1) Jump(targetLine);
            }
            if (!_dirty && _project is { Writable: false })
                Status("只读工程。要编辑和保存，请打开由作者编辑器创建的独立工程。");
        }
        catch (Exception e)
        {
            if (visit == _visit)
            {
                if (switching && reconnect == null && _story == null && candidate != null && _host.Connected)
                {
                    // A bad first document does not invalidate its siblings.
                    // Only expose the new tree when no earlier editor needs recovery.
                    _project = candidate;
                    PopulateTree();
                    if (IsVisibleInTree()) _files.GrabFocus();
                }
                else if (switching)
                {
                    _host.Disconnect();
                    _project = null;
                    if (_story != null)
                    {
                        _path.Text = _story.Root;
                        Status("切换失败 · 已保留原文稿，可重新连接原工程。 " + e.Message, true);
                        return;
                    }
                }
                else if (_dirty && _analysis == null) _debounce = .32;
                SelectCurrent();
                Error(e);
            }
        }
        finally
        {
            if (visit == _visit)
            {
                _busy = false;
                Refresh();
                if (IsVisibleInTree() && GetViewport().GuiGetFocusOwner() == null) FocusWorkspace();
            }
        }
    }

    private void Display(AuthorStory? story)
    {
        _searchRow.Hide();
        _find.Text = "";
        _editor.SetSearchText("");
        _filling = true;
        _editor.PlaceholderText = story != null ? "" : _project != null ? "工程中没有可显示的 .story 文稿。" :
            "选择工程目录，打开 .story 文稿。\n编辑后将自动检查语法、符号与分支。";
        _editor.Text = story?.Text ?? "";
        _editor.ClearUndoHistory();
        _filling = false;
        AcceptBaseline(story);
        SelectCurrent();
        UpdatePosition();
    }

    // Only switching documents replaces the CodeEdit buffer. Reconnect,
    // save receipts and reviewed conflicts keep selection, undo and scroll.
    private void AcceptBaseline(AuthorStory? story)
    {
        _story = story;
        _observedText = _editor.Text;
        _dirty = story != null && _observedText != story.Text;
        _conflict = _saveWanted = _checking = false;
        _version++;
        _debounce = _dirty && _project is { Writable: true } && _host.Connected ? 0 : -1;
        RenderAnalysis(_dirty ? null : story?.Analysis);
        Refresh();
    }

    private void Edited()
    {
        if (_filling || _story == null || _busy) return;
        string text = _editor.Text;
        if (text == _observedText)
        {
            // Insert and undo can share a frame and still move the line backgrounds.
            if (_marked.Count == 0 && _analysis is { Diagnostics.Length: > 0 }) RenderAnalysis(_analysis);
            return;
        }
        _observedText = text;
        bool wasDirty = _dirty;
        _dirty = text != _story.Text;
        _version++;
        _saveWanted = false;
        _debounce = _dirty && !_conflict ? .32 : -1;
        if (!_dirty && !_conflict) RenderAnalysis(_story.Analysis);
        else if (_analysis != null) RenderAnalysis(null);
        if (_dirty && !_conflict) Status("草稿已修改，正在等待检查…");
        if (_dirty != wasDirty) Refresh();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _busy || _question.Visible || _project == null) return;
        if (!_host.Connected)
        {
            bool reconnect = _files.HasFocus() || _filter.HasFocus() || _save.HasFocus();
            _project = null;
            PopulateTree();
            _debounce = -1;
            _visit++;
            _checking = _saveWanted = false;
            RenderAnalysis(null);
            Status(HasDraft ? "服务已断开。重新连接原工程可恢复当前草稿。" : "服务已断开，请重新连接。", true);
            Refresh();
            if (reconnect) _connect.GrabFocus();
            return;
        }
        // Privacy hides the panel without ending this visit. A completed
        // review may offer its diff only once the workspace is visible again.
        if (_saveWanted && !_checking && _analysis?.Proposal != null)
        {
            RequestSave();
            return;
        }
        if (_conflict || _debounce < 0 || _checking) return;
        _debounce -= delta;
        if (_debounce <= 0) Review();
    }

    private async void Review()
    {
        if (_story == null) return;
        int visit = _visit, version = _version;
        _checking = true;
        _debounce = -1;
        Status("正在检查语法、符号和分支…");
        try
        {
            var result = await _host.ReviewAsync(_story, _observedText);
            if (visit != _visit || version != _version || _observedText != _editor.Text) return;
            RenderAnalysis(result);
            if (_saveWanted && result.Proposal == null)
            {
                _saveWanted = false;
                Status("服务未返回可保存的差异。请检查诊断后重试。", true);
            }
        }
        catch (Exception e)
        {
            if (visit == _visit && version == _version) HandleProposalFailure(e);
        }
        finally { if (visit == _visit) _checking = false; }
    }

    // TextEdit moves line backgrounds with inserted/deleted lines before TextChanged.
    // Clear the old and shifted rows immediately, without scanning an entire long story.
    private void ClearMarks(int shift = 0)
    {
        int count = _editor.GetLineCount();
        foreach (int line in _marked)
        {
            if (line < count) _editor.SetLineBackgroundColor(line, Colors.Transparent);
            int moved = line + shift;
            if (shift != 0 && moved >= 0 && moved < count)
                _editor.SetLineBackgroundColor(moved, Colors.Transparent);
        }
        _marked.Clear();
    }

    private void RenderAnalysis(AuthorAnalysis? analysis)
    {
        _analysis = analysis;
        _issues.Clear();
        _outline.Clear();
        int lineCount = _editor.GetLineCount();
        ClearMarks();
        foreach (var issue in analysis?.Diagnostics ?? [])
        {
            bool here = issue.Path == _story?.Path;
            string where = here ? "" : issue.Path + "  ";
            string severity = issue.Severity == "warning" ? "警告" : "错误";
            string explanation = string.IsNullOrWhiteSpace(issue.Hint) ? issue.Message : issue.Hint;
            int row = _issues.AddItem($"{severity}    {where}第 {issue.Line} 行    {explanation}    ·    {issue.Code}");
            _issues.SetItemTooltip(row, issue.Message + "\n" + issue.Hint);
            int line = issue.Line - 1;
            if (here && line >= 0 && line < lineCount && _marked.Add(line))
                _editor.SetLineBackgroundColor(line, new Color("c3313042"));
        }
        foreach (var scene in analysis?.Scenes ?? [])
            _outline.AddItem($"第 {scene.Line} 行    {scene.Name}");
        _preview.Text = analysis?.Preview ?? "";
        _preview.PlaceholderText = _story == null ? "打开文稿后可预览字面对白。" :
            analysis == null ? "完成检查后将更新预览。" : "当前文稿没有字面对白。";
        _tabs.SetTabTitle(0, $"诊断  {_issues.ItemCount}");
        _tabs.SetTabTitle(1, $"大纲  {_outline.ItemCount}");
        ShowTools();
        if (analysis == null) return;
        ColorIssues(analysis);
        if (_issues.ItemCount == 0)
        {
            _issues.AddItem("当前文稿未发现诊断", null, false);
            Status("文稿检查通过");
        }
        else Status($"发现 {_issues.ItemCount} 条诊断，单击或按 Enter 定位。", true);
    }

    private void ColorIssues(AuthorAnalysis analysis)
    {
        for (int i = 0; i < analysis.Diagnostics.Length; i++)
            _issues.SetItemCustomFgColor(i, analysis.Diagnostics[i].Severity == "warning" ? _skin.Gold : _skin.Warning);
    }

    private void GoToIssue(long index)
    {
        if (_analysis == null || index < 0 || index >= _analysis.Diagnostics.Length || _busy || _question.Visible) return;
        var issue = _analysis.Diagnostics[index];
        if (issue.Path == _story?.Path)
        {
            Jump(issue.Line);
            Status($"第 {issue.Line} 行   {issue.Message}  {issue.Hint}", true);
        }
        else if (_project?.Files.Contains(issue.Path) == true)
            GuardDraft(() => LoadStory(issue.Path, issue.Line));
        else Status(issue.Message + "  " + issue.Hint, true);
    }

    private void GoToScene(long index)
    {
        if (!_busy && !_question.Visible && _analysis != null && index >= 0 && index < _analysis.Scenes.Length)
            Jump(_analysis.Scenes[index].Line);
    }

    private void Jump(int line, int column = 0, bool focus = true)
    {
        _editor.Deselect();
        _editor.RemoveSecondaryCarets();
        if (focus && _editor.IsVisibleInTree()) _editor.GrabFocus();
        _editor.SetCaretLine(Math.Clamp(line - 1, 0, _editor.GetLineCount() - 1));
        _editor.SetCaretColumn(column);
        _editor.CenterViewportToCaret();
    }

    private void HandleProposalFailure(Exception error)
    {
        _saveWanted = false;
        if (error is AuthorRevisionConflictException) MarkConflict();
        else Error(error);
    }

    private void MarkConflict()
    {
        _conflict = true;
        _debounce = -1;
        _saveWanted = false;
        RenderAnalysis(null);
        Error(new AuthorRevisionConflictException());
        Refresh();
    }

    private async void CheckDisk(AuthorStory original)
    {
        int visit = ++_visit;
        _busy = true;
        Refresh();
        Status("正在读取磁盘版本…");
        try
        {
            var disk = await _host.OpenAsync(original.Path);
            if (visit != _visit) return;
            if (disk.Root != original.Root || disk.Path != original.Path)
                throw new InvalidOperationException("工程或文稿路径不一致，已保留草稿。");
            if (!IsVisibleInTree() || AwaitComposition())
            {
                Status("已保留草稿。准备好后按 Ctrl+S 重新核对磁盘版本。");
                return;
            }
            Status("请核对磁盘内容。取消后可按 Ctrl+S 再次核对。");
            Ask("核对磁盘版本   ·   保留当前编辑内容",
                $"仅更新比较基准，不写入文件。\n{disk.Root}\n{disk.Path}\n\n{disk.Text}", "用此版本比较", () =>
            {
                AcceptBaseline(disk);
                bool writable = _project is { Writable: true } && _host.Connected;
                Status(!_dirty ? "编辑内容与磁盘一致。" : writable ? "草稿已保留。按 Ctrl+S 核对新差异后保存。" :
                    "工程只读。草稿已保留，恢复写入权限后请重新连接。");
            });
        }
        catch (Exception e) { if (visit == _visit) Error(e); }
        finally { if (visit == _visit) { _busy = false; Refresh(); } }
    }

    private void RequestSave()
    {
        if (AwaitComposition()) return;
        _saveWanted = false;
        Edited();
        if (_busy || _picker is { Visible: true } || (!_dirty && !_conflict) || _story == null || _project == null || !_host.Connected || _question.Visible ||
            !IsVisibleInTree()) return;
        if (_project.Root != _story.Root || _path.Text != _project.Root)
        {
            Refresh();
            Status("工程路径已变化，已恢复连接目录。请核对文稿后重新保存。", true);
            return;
        }
        if (_conflict) { CheckDisk(_story); return; }
        if (!_project.Writable) return;
        if (_analysis?.Proposal is not { } proposal)
        {
            _saveWanted = true;
            if (!_checking) _debounce = 0;
            return;
        }
        string text = _observedText;
        var original = _story;
        int count = _analysis.Diagnostics.Length;
        string title = count > 0 ? $"保存草稿   ·   仍有 {count} 条诊断" : "保存草稿   ·   核对差异";
        string target = System.IO.Path.Combine(original.Root,
            original.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
        string details = $"写入文稿   {target}\n\n" + _analysis.Diff;
        Ask(title, details, "确认保存", () => Save(original, text, proposal));
    }

    private async void Save(AuthorStory original, string text, string proposal)
    {
        if (_project is not { Writable: true } || !_host.Connected || original != _story ||
            _project.Root != original.Root || text != _editor.Text || _analysis?.Proposal != proposal)
        {
            Status("文稿或连接已变化，请重新检查后保存。", true);
            return;
        }
        int visit = ++_visit;
        _saving = _busy = true;
        Refresh();
        Status("正在保存并回读文稿…");
        try
        {
            var saved = await _host.SaveAsync(original, text, proposal);
            if (visit != _visit) return;
            if (saved.Root != original.Root || saved.Path != original.Path || saved.Text != text)
                throw new AuthorRevisionConflictException();
            AcceptBaseline(saved);
            Status(saved.Analysis.Diagnostics.Length == 0 ? "草稿已保存并回读。" : "草稿已保存，仍有诊断。");
        }
        catch (Exception e) { if (visit == _visit) HandleProposalFailure(e); }
        finally { if (visit == _visit) { _saving = _busy = false; Refresh(); } }
    }

    private void GuardDraft(Action action)
    {
        if (AwaitComposition()) { SelectCurrent(); return; }
        if (HasDraft) Ask("文稿尚未保存", "继续将放弃当前文稿的未保存修改。\n\n" +
            _story?.Root + "\n" + _story?.Path,
            "放弃修改", action);
        else action();
    }

    private void Ask(string heading, string details, string approve, Action action)
    {
        _saveWanted = false;
        _questionTitle.Text = heading;
        _details.Text = details;
        _details.ScrollVertical = 0;
        int lines = _details.GetLineCount();
        for (int line = 0; line < lines; line++)
        {
            string row = _details.GetLine(line);
            var ink = row.StartsWith('+') ? new Color("3eaf7845") :
                row.StartsWith('-') ? new Color("d75b5945") : Colors.Transparent;
            _details.SetLineBackgroundColor(line, ink);
        }
        _confirm.Text = approve;
        _confirmed = action;
        _body.Hide();
        _question.Show();
        if (IsVisibleInTree()) _cancel.GrabFocus();
    }

    private void FinishQuestion(bool approve)
    {
        var action = _confirmed;
        _confirmed = _approvalPress = null;
        _question.Hide();
        _body.Show();
        if (approve) action?.Invoke();
        else SelectCurrent();
        if (IsVisibleInTree() && _story != null) _editor.GrabFocus();
    }
}
