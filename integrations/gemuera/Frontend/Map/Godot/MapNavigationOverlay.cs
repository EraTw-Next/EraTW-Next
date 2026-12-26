#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Transient map. Each action belongs to one presentation, including across timed redraws.</summary>
internal sealed partial class MapNavigationOverlay : Control
{
    private static readonly Color Gold = new("f2c77e"), Mist = new("aac7c9"), White = new("f3f2df");
    private static readonly Color Jade = new("99e4c9"), Border = new("355364"), Paper = new("122532");
    private readonly IMapNavigationPresenter _presenter = new MapNavigationPresenter();
    private readonly Panel _paper = new() { Name = "MapPanel" };
    private readonly Label _heading, _location, _selected, _detail;
    private readonly LineEdit _search = new() { Name = "MapSearch", PlaceholderText = "搜索地点或人物",
        ClearButtonEnabled = true, ExpandToTextLength = false };
    private readonly Button _close, _people, _pinned, _switch, _favorite;
    private readonly ScrollContainer _scroll = new() { Name = "MapViewport", FollowFocus = true,
        MouseForcePassScrollEvents = false };
    private readonly Control _board = new() { Name = "MapBoard", MouseFilter = MouseFilterEnum.Pass };
    private readonly Dictionary<Button, MapNode> _cards = new();
    private readonly List<(Label Label, int Start)> _groups = [];
    private readonly List<Button> _tools = [];
    private MapNavigationPage _page = new(MapMode.List, [], []);
    private MapNode? _preview;
    private bool _list;
    private bool _small;
    private int _generation;

    internal MapNavigationData? Data { get; private set; }
    internal event Action<MapNavigationData, MapNode>? Navigate;
    internal event Action? CloseRequested;

    public MapNavigationOverlay()
    {
        Name = "MapNavigationOverlay";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        Theme = new Theme { DefaultFont = new SystemFont
            { FontNames = ["Noto Sans CJK SC", "Microsoft YaHei UI", "PingFang SC", "sans-serif"] } };
        AddChild(new ColorRect { Name = "MapShade", Color = new Color("051018db"), MouseFilter = MouseFilterEnum.Ignore });
        GetChild<Control>(0).SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_paper);
        _paper.AddThemeStyleboxOverride("panel", Box(Paper, new("608285"), 16));
        _heading = Caption(_paper, "MapHeading", 23, Gold);
        _location = Caption(_paper, "MapLocation", 15, Mist);
        _close = Tool(_paper, "MapClose", "收起", () => CloseRequested?.Invoke());
        _close.TooltipText = "收起地图   Esc";
        _paper.AddChild(_search);
        _search.AddThemeFontSizeOverride("font_size", 16);
        _search.AddThemeColorOverride("font_color", White);
        _search.AddThemeColorOverride("font_placeholder_color", Mist);
        _search.AddThemeStyleboxOverride("normal", Box(new("0b1b26"), Border));
        _search.AddThemeStyleboxOverride("focus", Box(new("102934"), Jade));
        _search.TextChanged += _ => Refresh();
        _search.TextSubmitted += _ => _cards.Keys.FirstOrDefault(b => !b.Disabled)?.GrabFocus();
        _people = Tool(_paper, "MapPeople", "有人", Refresh, true);
        _people.TooltipText = "只看已显示人物的地点";
        _pinned = Tool(_paper, "MapPinned", "收藏", Refresh, true);
        _pinned.TooltipText = "只看已收藏的地点";
        _switch = Tool(_paper, "MapView", "列表", () => { _list = !_list; Refresh(); });
        _paper.AddChild(_scroll);
        _scroll.AddChild(_board);
        _board.Draw += DrawBoard;
        _selected = Caption(_paper, "MapSelection", 18, Jade);
        _detail = Caption(_paper, "MapDetail", 15, Mist);
        _favorite = Tool(_paper, "MapFavorite", "收藏", ToggleFavorite);
        _favorite.TooltipText = "收藏的地点在列表中置顶    F";
        Resized += LayoutControls;
    }

    private static StyleBoxFlat Box(Color background, Color edge, int radius = 8)
    {
        var box = new StyleBoxFlat { BgColor = background, BorderColor = edge };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(1);
        box.SetContentMarginAll(5);
        return box;
    }

    private static Label Caption(Control parent, string name, int size, Color color)
    {
        var text = new Label { Name = name, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeFontSizeOverride("font_size", size);
        text.AddThemeColorOverride("font_color", color);
        parent.AddChild(text);
        return text;
    }

    private static Button Tool(Control parent, string name, string text, Action action, bool toggle = false)
    {
        var button = new Button { Name = name, Text = text, ToggleMode = toggle, FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand };
        button.AddThemeFontSizeOverride("font_size", 15);
        button.AddThemeColorOverride("font_color", White);
        button.AddThemeColorOverride("font_hover_color", Jade);
        button.AddThemeColorOverride("font_pressed_color", Gold);
        button.AddThemeColorOverride("font_disabled_color", Mist);
        button.AddThemeStyleboxOverride("normal", Box(new("1c3745"), Border));
        button.AddThemeStyleboxOverride("hover", Box(new("244852"), Jade));
        button.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, Gold));
        button.AddThemeStyleboxOverride("pressed", Box(new("1f4b4b"), Gold));
        button.AddThemeStyleboxOverride("disabled", Box(new("152936"), Border));
        parent.AddChild(button);
        button.Pressed += () => { if (button.IsVisibleInTree() && !button.Disabled) action(); };
        return button;
    }

    internal void Bind(MapNavigationData data, bool retainView = false)
    {
        if (!retainView)
        {
            _search.Text = "";
            _people.SetPressedNoSignal(false);
            _pinned.SetPressedNoSignal(false);
            _preview = null;
            _list = false;
        }
        Data = data;
        _heading.Text = data.Title;
        _location.Text = data.Location;
        Show();
        Refresh();
        if (!retainView) _close.GrabFocus();
    }

    internal void Dismiss()
    {
        Hide();
        Data = null;
        _preview = null;
        ClearBoard();
    }

    private void ClearBoard()
    {
        _generation++;
        _cards.Clear();
        _groups.Clear();
        _tools.Clear();
        foreach (var child in _board.GetChildren())
        {
            _board.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void Refresh()
    {
        if (Data is not { } data) return;
        var focus = GetViewport().GuiGetFocusOwner() as Button;
        string? previous = focus != null && _cards.TryGetValue(focus, out var item) ? item.Id : null;
        ClearBoard();
        _page = _presenter.Present(data, new(_search.Text, _people.ButtonPressed, _pinned.ButtonPressed));
        _switch.Disabled = _page.Mode == MapMode.List;
        if (_list) _page = _page with { Mode = MapMode.List, Connections = [] };
        _switch.Text = _list ? "地图" : "列表";
        if (_page.Mode == MapMode.List)
        {
            foreach (var group in _page.Nodes.GroupBy(n => _presenter.IsFavorite(n) ? "已收藏" : n.Access switch
            {
                MapAccess.Current => "当前位置",
                MapAccess.Offered => "可选地点",
                MapAccess.Denied => "禁止通行",
                _ => "未确认"
            }))
            {
                Group(group.Key);
                foreach (var node in group) AddCard(data, node);
            }
        }
        else foreach (var node in _page.Nodes) AddCard(data, node);
        if (_cards.Count == 0) Group("没有匹配的地点");
        foreach (var node in data.Nodes.Where(n => n.Access == MapAccess.Tool))
        {
            var button = Tool(_board, "MapTool_" + node.ChoiceIndex, node.Name,
                () => Navigate?.Invoke(data, node));
            button.Disabled = !node.CanChoose;
            button.ClipText = true;
            button.TooltipText = node.Name;
            _tools.Add(button);
        }
        LayoutControls();
        var chosen = _cards.FirstOrDefault(p => p.Value.Id == _preview?.Id);
        if (chosen.Key == null) chosen = _cards.FirstOrDefault();
        Preview(chosen.Value);
        if (previous != null)
            (_cards.FirstOrDefault(p => p.Value.Id == previous && !p.Key.Disabled).Key ?? _close).GrabFocus();
        if (_page.Mode == MapMode.Local && previous == null)
        {
            int generation = _generation;
            var here = _cards.FirstOrDefault(p => p.Value.Access == MapAccess.Current).Key;
            if (here != null) Callable.From(() => {
                if (generation == _generation && IsVisibleInTree()) _scroll.EnsureControlVisible(here);
            }).CallDeferred();
        }
    }

    private void Group(string name)
    {
        var label = Caption(_board, "MapGroup_" + _groups.Count, 15, Gold);
        label.Text = name;
        _groups.Add((label, _cards.Count));
    }

    private void ToggleFavorite()
    {
        if (_preview == null) return;
        _presenter.ToggleFavorite(_preview);
        Refresh();
    }

    private static string People(MapNode node) => node.People is { Length: > 0 } people
        ? string.Join("、", people) : "";

    private static string Cost(MapNode node) => node.Access == MapAccess.Current ? "此处" :
        node.Cost == null ? "耗时未显示" : "单程 " + node.Cost;

    private void AddCard(MapNavigationData data, MapNode node)
    {
        bool current = node.Access == MapAccess.Current;
        bool pinned = _presenter.IsFavorite(node);
        var key = node.CanChoose ? "MapDestination_" + node.ChoiceIndex : "MapPlace_" + _cards.Count;
        var button = Tool(_board, key, "", () => Navigate?.Invoke(data, node));
        button.Disabled = !node.CanChoose;
        button.MouseDefaultCursorShape = button.Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        button.MouseForcePassScrollEvents = true;
        var face = Box(current ? new("194542") : node.CanChoose ? new("1c3949") : new("172b36"),
            current ? Jade : pinned ? Gold : Border, 10);
        button.AddThemeStyleboxOverride(button.Disabled ? "disabled" : "normal", face);
        if (node.CanChoose)
        {
            button.SetMeta("native_index", node.ChoiceIndex!.Value);
            button.SetMeta("native_value", node.Value!);
        }
        var title = Caption(button, "PlaceName", 17, current ? Jade : node.CanChoose ? White : Mist);
        title.Text = (pinned ? "★ " : "") + node.Name;
        var status = Caption(button, "PlaceStatus", 14,
            node.Access == MapAccess.Denied ? new("e7a694") : current || node.Connected ? Jade : Mist);
        status.Text = current ? node.Status : _page.Mode == MapMode.Regions ? Cost(node) :
            node.Status + "  ·  " + Cost(node);
        var people = Caption(button, "PeopleBadge", 14, Gold);
        if (node.People is { Length: > 0 } names)
            people.Text = "● " + names[0] + (names.Length > 1 ? $"  +{names.Length - 1}" : "");
        else people.Hide();
        button.TooltipText = node.Name + " · " + status.Text + (people.Visible ? "\n" + People(node) : "");
        button.AccessibilityName = button.TooltipText;
        _cards.Add(button, node);
        button.MouseEntered += () => { if (_cards.ContainsKey(button)) Preview(node); };
        button.FocusEntered += () => { if (_cards.ContainsKey(button)) Preview(node); };
    }

    private void Preview(MapNode? node)
    {
        _preview = node;
        _favorite.Disabled = node == null;
        _favorite.Text = node != null && _presenter.IsFavorite(node) ? "取消收藏" : "收藏地点";
        _selected.Text = node == null ? "没有匹配的地点" : node.Name + "   ·   " + node.Status;
        _detail.Text = node == null ? "请更换搜索词或筛选条件" :
            (node.Access == MapAccess.Current ? "当前位置" : Cost(node)) +
            (node.People is { Length: > 0 } ? "    在场  " + People(node) : "") +
            (node.CanChoose ? "    点击地点或按 Enter 选择" : "");
        _detail.TooltipText = _detail.Text;
        _board.QueueRedraw();
    }

    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree() || VisibilityLayer == 0 ||
            input is not InputEventKey { Pressed: true, Echo: false, AltPressed: false, MetaPressed: false } key) return;
        var focus = GetViewport().GuiGetFocusOwner();
        if (key.Keycode == Key.F && key.CtrlPressed)
        {
            _search.GrabFocus();
            _search.SelectAll();
        }
        else if (key.Keycode == Key.F && focus != _search) ToggleFavorite();
        else if (key.Keycode == Key.Tab)
        {
            var order = new List<Control> { _search, _people, _pinned, _switch };
            order.AddRange(_cards.Keys);
            order.AddRange(_tools);
            order.Add(_favorite);
            order.Add(_close);
            order.RemoveAll(c => c is Button { Disabled: true });
            int index = order.IndexOf(focus);
            order[(index + (key.ShiftPressed ? -1 : 1) + order.Count) % order.Count].GrabFocus();
        }
        else return;
        GetViewport().SetInputAsHandled();
    }
}
