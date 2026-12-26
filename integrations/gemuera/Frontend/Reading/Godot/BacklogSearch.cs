#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

// The original reader stays mounted, so clearing a query restores its page,
// selection and scroll offset without rereading or reconstructing the text.
internal sealed partial class BacklogSearch : HBoxContainer
{
    internal readonly LineEdit Query = new() { Name = "BacklogQuery", ClearButtonEnabled = true,
        AccessibilityName = "搜索历史", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    internal readonly Button Previous = new() { Name = "BacklogPrevious", Text = "上一条", TooltipText = "Shift + Enter" };
    private readonly Button _next = new() { Name = "BacklogNext", Text = "下一条", TooltipText = "Enter" };
    internal readonly Button CopyLine = new() { Name = "BacklogCopy", Text = "复制此行" };
    private readonly Label _count = new();
    internal readonly RichTextLabel Result = new() { Name = "BacklogResult", BbcodeEnabled = false,
        SizeFlagsVertical = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        AccessibilityName = "匹配的原文", AccessibilityDescription = "上下键逐行阅读，Page Up 和 Page Down 翻页，Ctrl+F 返回搜索框",
        FocusMode = FocusModeEnum.All, SelectionEnabled = true, Visible = false };
    private readonly IBacklogViewService _view = new BacklogViewService();
    private RichTextLabel _body = null!;
    private Func<CancellationToken, IEnumerable<string>>? _read;
    private Func<bool> _valid = null!;
    private Action<string> _copy = null!;
    internal int Count => _view.Count;
    internal int MatchNumber => _view.Position;
    internal RichTextLabel VisibleText => Result.Visible ? Result : _body;
    internal Control[] Tabs => [Query, Previous, _next, CopyLine, Result];

    internal void Attach(RichTextLabel body, Func<bool> valid, Action<string> copy)
    {
        _body = body;
        _valid = valid;
        _copy = copy;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(Query);
        AddChild(_count);
        AddChild(Previous);
        AddChild(_next);
        AddChild(CopyLine);
        Query.TextChanged += text => _ = FindAsync(text);
        Previous.Pressed += () => Move(-1);
        _next.Pressed += () => Move(1);
        CopyLine.Pressed += () =>
        {
            if (IsVisibleInTree() && _valid() && _view.Copy(_copy)) CopyLine.Text = "已复制";
        };
        Reset();
    }

    internal void ExitSearch()
    {
        _view.Clear();
        Query.Text = "";
        SetResult(null);
        if (_body.IsVisibleInTree()) _body.GrabFocus();
    }

    internal void Reset()
    {
        _view.Clear();
        _read = null;
        Query.Text = "";
        Result.Text = "";
        Result.Hide();
        _body.Show();
        Hide();
    }

    public override void _ExitTree() => _view.Clear();

    internal void Bind(string scope, Func<CancellationToken, IEnumerable<string>> read)
    {
        Reset();
        _read = read;
        Query.PlaceholderText = scope + " · Ctrl+F";
        Query.TooltipText = scope + "，回车切换匹配项，清空关键词返回原文";
        SetResult(null);
        Show();
    }

    internal bool HandleKey(InputEventKey key)
    {
        if (!IsVisibleInTree()) return false;
        if (key.CtrlPressed && key.Keycode == Key.F)
        {
            Query.GrabFocus();
            Query.SelectAll();
            return true;
        }
        if (Query.HasFocus() && !Query.HasImeText() && key.Keycode is Key.Enter or Key.KpEnter)
        {
            if (!key.Echo) Move(key.ShiftPressed ? -1 : 1);
            return true;
        }
        return false;
    }

    private async Task FindAsync(string query)
    {
        if (_read is null || !IsVisibleInTree() || !_valid()) return;
        if (string.IsNullOrWhiteSpace(query))
        {
            _view.Clear();
            SetResult(null);
            return;
        }
        SetResult("正在查找…");
        try
        {
            if (await _view.SearchAsync(query, _read) && IsInstanceValid(this) && IsVisibleInTree() && _valid())
                SetResult(_view.Current ?? "没有匹配的记录", Count > 0);
        }
        catch (Exception)
        {
            if (IsInstanceValid(this) && IsVisibleInTree() && _valid()) SetResult("暂时无法读取历史，请重新查找");
        }
    }

    private void Move(int step)
    {
        if (!IsVisibleInTree() || !_valid() || Count == 0) return;
        _view.Move(step);
        SetResult(_view.Current, true);
    }

    private void SetResult(string? text, bool matched = false)
    {
        bool active = text is not null;
        _body.Visible = !active;
        Result.Visible = active;
        Previous.Visible = _next.Visible = CopyLine.Visible = active;
        Previous.Disabled = _next.Disabled = !matched || Count < 2;
        CopyLine.Disabled = !matched;
        CopyLine.Text = "复制此行";
        _count.Text = matched ? $"{_view.Position} / {Count}" : "";
        Result.Text = text ?? "";
        if (!active) return;
        RefreshTypography();
        Result.ScrollToLine(0);
    }

    internal void RefreshTypography()
    {
        if (!Result.Visible) return;
        Result.AddThemeFontOverride("normal_font", _body.GetThemeFont("normal_font"));
        Result.AddThemeStyleboxOverride("normal", _body.GetThemeStylebox("normal"));
        Result.AddThemeColorOverride("default_color", _body.GetThemeColor("default_color"));
        Result.AddThemeColorOverride("font_shadow_color", _body.GetThemeColor("font_shadow_color"));
        Result.AddThemeFontSizeOverride("normal_font_size", _body.GetThemeFontSize("normal_font_size"));
        Result.AddThemeConstantOverride("line_separation", _body.GetThemeConstant("line_separation"));
    }
}
