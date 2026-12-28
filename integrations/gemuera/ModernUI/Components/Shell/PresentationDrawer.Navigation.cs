#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private readonly GridContainer _directory = new() { Visible = false, Columns = 2 };
    private readonly List<(int Page, PanelContainer Card, Button Link)> _sections = [];
    private readonly Dictionary<Control, Action> _expand = [];
    private Button _index = null!;
    private Control? _lastRow, _returnRow;
    private int _returnScroll;
    private int _positionRequest;
    private (int Request, PanelContainer? Panel, Button? Target)? _pendingPosition;

    internal void SetAuthorDocument(string? path, bool draft)
    {
        var tab = _tabs[^1];
        tab.Text = (_compact == true ? "" : "　　  ") + (draft ? "作者工作台 ●" : "作者工作台");
        tab.AccessibilityDescription = (draft ? "未保存 · " : "") + (path ?? "打开本地故事工程");
        AuthorHint(tab);
    }

    private static void AuthorHint(Button tab) => tab.TooltipText =
        (tab.Disabled ? "请先完成当前操作，再进入作者工作台" : "作者工作台   Ctrl + 6") + "\n" + tab.AccessibilityDescription;

    internal void SetAuthorAvailable(bool available)
    {
        var tab = _tabs[^1];
        if (tab.Disabled == !available) return;
        tab.Disabled = !available;
        AuthorHint(tab);
        if (!available && tab.HasFocus()) FocusCurrentTab();
        UpdateDirectoryButton();
    }

    private void EnterCategory(int index, bool focusPage = false)
    {
        if (index == _pages.Length)
        {
            if (_tabs[^1].Disabled) Status("请先完成当前操作，再进入作者工作台。");
            else AuthorRequested?.Invoke();
            return;
        }
        SelectPage(index);
        if (focusPage) FocusPage();
    }

    private void BuildDirectory(Container heading, Container pages)
    {
        _index = ActionButton(heading, "SettingsDirectory", "", ToggleDirectory, toggle: true);
        heading.MoveChild(_index, heading.GetChildCount() - 2);
        _index.TooltipText = "跳到本页分组  Ctrl + G";
        _directory.AddThemeConstantOverride("h_separation", 9);
        _directory.AddThemeConstantOverride("v_separation", 8);
        pages.AddChild(_directory);
        _port.FocusMode = Control.FocusModeEnum.All;
        GetViewport().GuiFocusChanged += TrackRow;
        TreeExiting += () => GetViewport().GuiFocusChanged -= TrackRow;
        Fit += small =>
        {
            _directory.Columns = small ? 2 : 3;
            UpdateDirectoryButton();
        };
    }

    private void UpdateDirectoryButton()
    {
        _keys.Text = _directory.Visible ? "方向键选择    Enter 定位    Esc 返回" :
            _compact == true ? "Tab 切换焦点" : _tabs[^1].Disabled ? "Ctrl + 1–5 切页    Tab 移动" :
            "Ctrl + 1–5 切页    Ctrl + 6 创作    Tab 移动";
        _index.SetPressedNoSignal(_directory.Visible);
        _index.Text = _directory.Visible ? "返回列表" : _compact == true ? "分组直达" : "分组直达   Ctrl + G";
    }

    private void TrackRow(Control row)
    {
        if (!_directory.Visible && _port.IsAncestorOf(row)) _lastRow = row;
    }

    private void AddSection(int page, string caption, PanelContainer panel, string? id)
    {
        var link = ActionButton(_directory, "SettingsJump" + (id ?? _sections.Count.ToString()), caption,
            () => LeaveDirectory(panel));
        link.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        link.CustomMinimumSize = new(0, 42);
        link.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _sections.Add((page, panel, link));
    }

    private void ToggleDirectory()
    {
        if (CloseDirectory()) return;
        InterruptDrag();
        if (IsProcessing()) Save();
        ++_positionRequest;
        _pendingPosition = null;
        _returnScroll = _port.ScrollVertical;
        _returnRow = _lastRow != null && ChoiceVisibility.Readable(_port, _lastRow) ? _lastRow : null;
        foreach (var (page, card, link) in _sections) link.Visible = page == CurrentPage && card.Visible;
        _directory.Visible = true;
        _pages[CurrentPage].Visible = false;
        _reset.Visible = false;
        _port.ScrollVertical = 0;
        UpdateDirectoryButton();
        Status("选择分组以定位设置");
        _sections.First(entry => entry.Link.Visible).Link.GrabFocus();
    }

    private void NavigateDirectory(Control owner, Key code)
    {
        var visible = _sections.Where(entry => entry.Link.IsVisibleInTree()).Select(entry => entry.Link).ToArray();
        int current = Array.FindIndex(visible, button => button == owner);
        if (current < 0) return;
        int columns = _directory.Columns;
        int next = code switch
        {
            Key.Home => 0,
            Key.End => visible.Length - 1,
            Key.Up => current - columns,
            Key.Down => current + columns,
            Key.Left when current % columns > 0 => current - 1,
            Key.Right when current % columns < columns - 1 => current + 1,
            _ => current
        };
        if (next >= 0 && next < visible.Length) visible[next].GrabFocus();
    }

    public bool CloseDirectory()
    {
        if (!_directory.Visible) return false;
        LeaveDirectory(null);
        return true;
    }

    private void LeaveDirectory(PanelContainer? panel)
    {
        int request = ++_positionRequest;
        _directory.Visible = false;
        _pages[CurrentPage].Visible = true;
        if (panel != null && _expand.TryGetValue(panel, out var expand)) expand();
        RefreshBackend();
        UpdateDirectoryButton();
        Status(PageHint);
        _port.GrabFocus();
        _pendingPosition = (request, panel, null);
        PositionAfterLayout(request);
    }

    private async void PositionAfterLayout(int request)
    {
        // Unfolding a group changes its height and the scrollbar maximum.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this) || !IsInsideTree() || !Visible || !_scrim.Visible ||
            request != _positionRequest || _pendingPosition is not { } pending || pending.Request != request) return;
        _pendingPosition = null;
        if (pending.Target is { } target)
        {
            if (_tabs[CurrentPage].HasFocus() && Focusable(target))
            {
                target.GrabFocus();
                RevealFocus();
            }
            return;
        }
        if (!_port.HasFocus()) return;
        var panel = pending.Panel;
        int top = panel == null ? _returnScroll : ContentY(panel);
        if (panel == null)
        {
            if (_returnRow != null && Focusable(_returnRow)) _returnRow.GrabFocus();
            _port.ScrollVertical = top;
            RevealFocus();
            return;
        }
        var first = _order.FirstOrDefault(c => panel.IsAncestorOf(c) && Focusable(c) &&
            !c.Name.ToString().StartsWith("SettingsGroup", StringComparison.Ordinal));
        if (first == null || ContentY(first) + first.Size.Y > top + _port.Size.Y)
            first = _order.FirstOrDefault(c => panel.IsAncestorOf(c) && Focusable(c));
        if (first != null && ContentY(first) + first.Size.Y <= top + _port.Size.Y) first.GrabFocus();
        _port.ScrollVertical = top;
    }

    // This position is independent of a deferred scroll offset.
    private int ContentY(Control target)
    {
        float y = target.Position.Y;
        for (var p = target.GetParentControl(); p != null && p.GetParentControl() != _port; p = p.GetParentControl())
            y += p.Position.Y;
        return Mathf.RoundToInt(y);
    }

    private static bool Focusable(Control c) => c.IsVisibleInTree() && c is not BaseButton { Disabled: true };

    private void UseTreeOrder()
    {
        var targets = new HashSet<Control>(_order);
        _order.Clear();
        _order.AddRange(_panel.FindChildren("*", "Control", true, false).OfType<Control>().Where(targets.Contains));
    }

    private void PageBy(int step)
    {
        _port.ScrollVertical += step * Mathf.RoundToInt(_port.Size.Y * .8f);
        int landing = _port.ScrollVertical;
        var target = PageTargets(step).FirstOrDefault(c =>
            ContentY(c) >= landing && ContentY(c) + c.Size.Y <= landing + _port.Size.Y);
        // Long runs of read-only data have no action. Anchor focus to the port
        // so that the next Tab starts here instead of jumping to the old row.
        (target ?? _port).GrabFocus();
        _port.ScrollVertical = landing;
    }

    private IEnumerable<Control> PageTargets(int step)
    {
        var rows = _order.Where(c => _port.IsAncestorOf(c) && Focusable(c));
        return step > 0 ? rows : rows.Reverse();
    }
}
