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
    private Action? _confirmed;
    private FileDialog? _picker;
    private bool _dirty, _busy, _checking, _filling, _saveWanted;
    private int _visit, _version;
    private double _debounce = -1;

    public event Action? CloseRequested;

    public AuthoringWorkbench()
    {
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
        _save.Pressed += RequestSave;
        _close.Pressed += RequestClose;
        _cancel.Pressed += () => FinishQuestion(false);
        _confirm.Pressed += () => FinishQuestion(true);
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

    public void Activate()
    {
        Show();
        SetProcessInput(true);
        SetProcess(true);
        Arrange();
        if (_path.Text.Length == 0) _path.GrabFocus();
        else _connect.GrabFocus();
    }

    public void RequestClose()
    {
        if (_picker is { Visible: true }) { _picker.Hide(); return; }
        if (_question.Visible) { FinishQuestion(false); return; }
        GuardDraft(() =>
        {
            Shutdown();
            CloseRequested?.Invoke();
        });
    }

    public void Shutdown()
    {
        _visit++;
        SetProcess(false);
        SetProcessInput(false);
        Hide();
        _picker?.Hide();
        _host?.Disconnect();
        _confirmed = null;
        _question.Hide();
        _body.Show();
        ResetWorkspace();
    }

    public override void _ExitTree()
    {
        Shutdown();
        _host?.Dispose();
    }

    private void ResetWorkspace()
    {
        _project = null;
        _busy = false;
        _filter.Text = "";
        PopulateTree();
        Display(null);
        Status("选择独立作者工程，再启动本地服务。未标记目录以只读方式打开。");
    }

    private void Browse()
    {
        if (_busy) return;
        if (_picker == null)
        {
            _picker = new FileDialog
            {
                Title = "选择作者工程", FileMode = FileDialog.FileModeEnum.OpenDir,
                Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = false
            };
            _picker.DirSelected += directory => { _path.Text = directory; Connect(); };
            AddChild(_picker);
        }
        _picker.PopupCenteredRatio(.8f);
    }

    private void Connect()
    {
        if (_busy || _question.Visible) return;
        if (string.IsNullOrWhiteSpace(_path.Text)) { Browse(); return; }
        GuardDraft(() => LoadStory(null));
    }

    private void SelectFile()
    {
        if (_project == null || _filling || _busy || _files.GetSelected() is not { } item) return;
        var path = item.GetMetadata(0).AsString();
        if (path.Length == 0 || path == _story?.Path) return;
        GuardDraft(() => LoadStory(path));
    }

    private void PopulateTree()
    {
        _filling = true;
        _files.Clear();
        _leaves.Clear();
        var folders = new Dictionary<string, TreeItem> { [""] = _files.CreateItem() };
        foreach (string path in _project?.Files ?? [])
        {
            if (!path.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase)) continue;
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
                    section.SetCustomColor(0, Mint);
                    section.SetSelectable(0, false);
                }
                parent = section;
            }
            var leaf = _leaves[path] = _files.CreateItem(parent);
            leaf.SetText(0, parts[^1]);
            leaf.SetTooltipText(0, path);
            leaf.SetMetadata(0, path);
        }
        _count.Text = _leaves.Count.ToString();
        _filling = false;
        SelectCurrent();
    }

    private void SelectCurrent()
    {
        if (_story == null || !_leaves.TryGetValue(_story.Path, out var item)) return;
        _filling = true;
        item.Select(0);
        _files.ScrollToItem(item);
        _filling = false;
    }

    private async void LoadStory(string? path, int targetLine = 1)
    {
        int visit = ++_visit;
        _busy = true;
        _checking = _saveWanted = false;
        _debounce = -1;
        try
        {
            if (path == null)
            {
                _project = null;
                _filter.Text = "";
                PopulateTree();
                Display(null);
                Status("正在启动本地编辑服务并读取工程…");
                var project = await _host.ConnectAsync(_path.Text.Trim());
                if (visit != _visit) return;
                _project = project;
                PopulateTree();
                path = project.Files.FirstOrDefault();
                if (path == null)
                {
                    Status("已连接。工程内没有 .story 文稿。");
                    return;
                }
            }
            Refresh();
            Status("正在读取 " + path);
            var story = await _host.OpenAsync(path);
            if (visit != _visit) return;
            Display(story);
            if (targetLine > 1) Jump(targetLine);
            if (_project is { Writable: false })
                Status("只读工程。编辑和保存需要由原作者编辑器创建的独立工程。");
        }
        catch (Exception e)
        {
            if (visit == _visit) { SelectCurrent(); Error(e); }
        }
        finally
        {
            if (visit == _visit) { _busy = false; Refresh(); }
        }
    }

    private void Display(AuthorStory? story)
    {
        _story = story;
        _dirty = _saveWanted = _checking = false;
        _debounce = -1;
        _version++;
        _filling = true;
        _editor.PlaceholderText = story != null ? "" : _project != null ? "工程中没有可显示的 .story 文稿。" :
            "连接本地作者工程后，在这里编辑文稿。\n下方可查看分支诊断、场景结构和对白预览。";
        _editor.Text = story?.Text ?? "";
        _editor.ClearUndoHistory();
        _filling = false;
        SelectCurrent();
        RenderAnalysis(story?.Analysis);
        Refresh();
    }

    private void Edited()
    {
        if (_filling || _story == null || _busy) return;
        _dirty = _editor.Text != _story.Text;
        _version++;
        _saveWanted = false;
        _debounce = _dirty ? .32 : -1;
        RenderAnalysis(_dirty ? null : _story.Analysis);
        if (_dirty) Status("草稿已修改，正在等待检查…");
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _busy || _question.Visible || _project == null) return;
        if (!_host.Connected)
        {
            _project = null;
            _debounce = -1;
            Status("本地服务已退出。请保留草稿后重新连接。", true);
            Refresh();
            return;
        }
        if (_debounce < 0 || _checking) return;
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
            var result = await _host.ReviewAsync(_story, _editor.Text);
            if (visit != _visit || version != _version) return;
            RenderAnalysis(result);
            if (_saveWanted && !_question.Visible) RequestSave();
        }
        catch (Exception e)
        {
            if (visit == _visit && version == _version) Error(e);
        }
        finally { if (visit == _visit) _checking = false; }
    }

    private void RenderAnalysis(AuthorAnalysis? analysis)
    {
        _analysis = analysis;
        _issues.Clear();
        _outline.Clear();
        int lineCount = _editor.GetLineCount();
        foreach (int line in _marked)
            if (line < lineCount) _editor.SetLineBackgroundColor(line, Colors.Transparent);
        _marked.Clear();
        foreach (var issue in analysis?.Diagnostics ?? [])
        {
            bool here = issue.Path == _story?.Path;
            string where = here ? "" : issue.Path + "  ";
            int row = _issues.AddItem($"{where}第 {issue.Line} 行   {issue.Code}    {issue.Hint}");
            _issues.SetItemCustomFgColor(row, issue.Severity == "warning" ? Gold : Rose);
            _issues.SetItemTooltip(row, issue.Message + "\n" + issue.Hint);
            int line = issue.Line - 1;
            if (here && line >= 0 && line < lineCount && _marked.Add(line))
                _editor.SetLineBackgroundColor(line, new Color("ad3d5380"));
        }
        foreach (var scene in analysis?.Scenes ?? [])
            _outline.AddItem($"第 {scene.Line} 行    {scene.Name}");
        _preview.Text = analysis?.Preview ?? "";
        _tabs.SetTabTitle(0, $"诊断  {_issues.ItemCount}");
        _tabs.SetTabTitle(1, $"结构  {_outline.ItemCount}");
        if (analysis == null) return;
        if (_issues.ItemCount == 0)
        {
            _issues.AddItem("当前文稿未发现诊断", null, false);
            Status("语法与符号检查通过。预览仅展示字面对白。");
        }
        else Status($"发现 {_issues.ItemCount} 条诊断，点击条目定位到文稿。", true);
    }

    private void GoToIssue(long index)
    {
        if (_analysis == null || index < 0 || index >= _analysis.Diagnostics.Length || _busy) return;
        var issue = _analysis.Diagnostics[index];
        if (issue.Path == _story?.Path) Jump(issue.Line);
        else if (_project?.Files.Contains(issue.Path) == true)
            GuardDraft(() => LoadStory(issue.Path, issue.Line));
        else Status(issue.Message + "  " + issue.Hint, true);
    }

    private void GoToScene(long index)
    {
        if (_analysis != null && index >= 0 && index < _analysis.Scenes.Length)
            Jump(_analysis.Scenes[index].Line);
    }

    private void Jump(int line)
    {
        _editor.GrabFocus();
        _editor.SetCaretLine(Math.Clamp(line - 1, 0, _editor.GetLineCount() - 1));
        _editor.SetCaretColumn(0);
        _editor.CenterViewportToCaret();
    }

    private void RequestSave()
    {
        if (_busy || !_dirty || _story == null || _project?.Writable != true || _question.Visible) return;
        if (_analysis?.Proposal is not { } proposal)
        {
            _saveWanted = true;
            if (!_checking) _debounce = 0;
            return;
        }
        _saveWanted = false;
        string text = _editor.Text;
        var original = _story;
        string title = _analysis.Diagnostics.Length > 0 ? "仍有诊断，请核对草稿差异" : "核对保存差异";
        Ask(title, _analysis.Diff, "确认保存", () => Save(original, text, proposal));
    }

    private async void Save(AuthorStory original, string text, string proposal)
    {
        int visit = ++_visit;
        _busy = true;
        Refresh();
        Status("正在保存并回读文稿…");
        try
        {
            var saved = await _host.SaveAsync(original, text, proposal);
            if (visit != _visit) return;
            int line = _editor.GetCaretLine(), column = _editor.GetCaretColumn();
            Display(saved);
            _editor.SetCaretLine(line);
            _editor.SetCaretColumn(column);
            Status(saved.Analysis.Diagnostics.Length == 0 ? "草稿已保存并回读。" : "草稿已保存，仍有诊断。");
        }
        catch (Exception e) { if (visit == _visit) Error(e); }
        finally { if (visit == _visit) { _busy = false; Refresh(); } }
    }

    private void GuardDraft(Action action)
    {
        if (_dirty) Ask("文稿尚未保存", "继续将放弃当前文稿的未保存修改。\n\n" + _story?.Path,
            "放弃修改", action);
        else action();
    }

    private void Ask(string heading, string details, string approve, Action action)
    {
        _questionTitle.Text = heading;
        _details.Text = details;
        _details.ScrollVertical = 0;
        _confirm.Text = approve;
        _confirmed = action;
        _body.Hide();
        _question.Show();
        _cancel.GrabFocus();
    }

    private void FinishQuestion(bool approve)
    {
        var action = _confirmed;
        _confirmed = null;
        _question.Hide();
        _body.Show();
        if (approve) action?.Invoke();
        else { SelectCurrent(); _editor.GrabFocus(); }
    }
}
