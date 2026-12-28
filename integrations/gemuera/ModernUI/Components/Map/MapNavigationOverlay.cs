#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Transient map. Each action belongs to one presentation, including across timed redraws.</summary>
internal sealed partial class MapNavigationOverlay : Control
{
    private static readonly Color Gold = new("f4d49b"), Mist = new("b2c9bf"), White = new("fff4dc");
    private static readonly Color Jade = new("a8edd1"), Border = new("507368"), Paper = new("122827");
    internal IMapNavigationPresenter Presenter { private get; init; } = null!;
    private readonly Panel _paper = new() { Name = "MapPanel" };
    private readonly Label _heading, _location, _selected, _detail, _seal, _summary;
    private readonly LineEdit _search = new() { Name = "MapSearch", PlaceholderText = "搜索地点或人物    Ctrl + F",
        ClearButtonEnabled = true, ExpandToTextLength = false };
    private readonly Button _close, _people, _pinned, _switch, _favorite;
    private readonly ScrollContainer _scroll = new() { Name = "MapViewport", FollowFocus = true,
        MouseForcePassScrollEvents = false };
    private readonly Control _board = new() { Name = "MapBoard", MouseFilter = MouseFilterEnum.Pass };
    private readonly Dictionary<Button, MapNode> _cards = new();
    private readonly List<(Label Label, int Start)> _groups = [];
    private readonly Dictionary<Button, MapNode> _tools = new();
    private bool _commandsOnly;
    private bool ActionFocused => _cards.Keys.Concat(_tools.Keys).Any(b => b.HasFocus());
    private MapNavigationPage _page = new(MapMode.List, [], []);
    private MapNode? _preview;
    private bool _list;
    private bool _small;
    private int _generation;
    private (Key Key, string Query)? _searchPress;
    // A standalone map can report local selections. A host-bound map must
    // see uninterrupted player control before it reports a destination.
    internal Func<long?>? GestureEpoch { private get; init; }
    private (Button Key, long? Epoch)? _armedDestination;

    internal void CancelGesture()
    {
        _searchPress = null;
        _armedDestination = null;
    }

    internal void FocusClose()
    {
        if (_close.IsVisibleInTree() && VisibilityLayer != 0) _close.GrabFocus();
    }

    internal void Suspend(bool concealed)
    {
        CancelGesture();
        // The visibility layer masks the picture only. Hide the interactive
        // subtree too so a covered editor cannot retain keyboard input.
        _paper.Visible = !concealed;
    }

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
        AddChild(new ColorRect { Name = "MapShade", Color = new Color("071717bb"), MouseFilter = MouseFilterEnum.Ignore });
        GetChild<Control>(0).SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_paper);
        _paper.AddThemeStyleboxOverride("panel", Box(Paper, new("ad9466"), 6));
        _paper.Draw += DrawScrollFrame;
        _seal = Caption(_paper, "MapSeal", 19, White);
        _seal.Text = "行";
        _seal.HorizontalAlignment = HorizontalAlignment.Center;
        _summary = Caption(_paper, "MapSummary", 14, Mist);
        _summary.HorizontalAlignment = HorizontalAlignment.Right;
        _heading = Caption(_paper, "MapHeading", 23, Gold);
        _location = Caption(_paper, "MapLocation", 15, Mist);
        _close = Tool(_paper, "MapClose", "收起", () => CloseRequested?.Invoke());
        _close.TooltipText = "收起地图   Esc";
        _paper.AddChild(_search);
        _search.AddThemeFontSizeOverride("font_size", 16);
        _search.AddThemeColorOverride("font_color", White);
        _search.AddThemeColorOverride("font_placeholder_color", Mist);
        _search.AddThemeStyleboxOverride("normal", Box(new("0a1c1d"), Border));
        _search.AddThemeStyleboxOverride("focus", Box(new("132e2e"), Jade));
        _search.TextChanged += _ => Refresh();
        _search.FocusExited += () => _searchPress = null;
        _search.TextSubmitted += _ => FocusSearchResult();
        _people = Tool(_paper, "MapPeople", "有人", Refresh, true);
        _people.TooltipText = "只看已显示人物的地点";
        _pinned = Tool(_paper, "MapPinned", "收藏", Refresh, true);
        _pinned.TooltipText = "只看已收藏的地点";
        _switch = Tool(_paper, "MapView", "列表", () => { _list = !_list; Refresh(); });
        _paper.AddChild(_scroll);
        _scroll.AddChild(_board);
        // Returning to the original offset cannot revive an earlier press.
        _scroll.GetVScrollBar().ValueChanged += _ => _armedDestination = null;
        _scroll.GetHScrollBar().ValueChanged += _ => _armedDestination = null;
        _scroll.Resized += () => _armedDestination = null;
        _board.Draw += DrawBoard;
        _selected = Caption(_paper, "MapSelection", 18, Jade);
        _detail = Caption(_paper, "MapDetail", 15, Mist);
        _favorite = Tool(_paper, "MapFavorite", "收藏", ToggleFavorite);
        _favorite.TooltipText = "收藏的地点在列表中置顶    F";
        Resized += LayoutControls;
    }

    private static StyleBoxFlat Box(Color background, Color edge, int radius = 4)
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
        button.AddThemeStyleboxOverride("normal", Box(new("1c3936"), Border));
        button.AddThemeStyleboxOverride("hover", Box(new("27524a"), Jade));
        button.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, Gold));
        button.AddThemeStyleboxOverride("pressed", Box(new("6c3430"), Gold));
        button.AddThemeStyleboxOverride("disabled", Box(new("192d2c"), Border));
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
        if (!retainView)
        {
            var first = _cards.Keys.Concat(_tools.Keys).FirstOrDefault(b => !b.Disabled);
            (first ?? _close).GrabFocus();
        }
    }

    internal void ReportRefusal()
    {
        _detail.Text = _detail.TooltipText = "未能提交，请核对当前可选地点后再试。";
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
        CancelGesture();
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
        MapNode? previous = focus != null && (_cards.TryGetValue(focus, out var item) ||
            _tools.TryGetValue(focus, out item)) ? item : null;
        ClearBoard();
        // COM604 may include the current location as context. It is never
        // a destination and must not disable search over the offered commands.
        int toolCount = data.Nodes.Count(n => n.Access == MapAccess.Tool);
        _commandsOnly = toolCount > 0 && data.Nodes.All(n => n.Access is MapAccess.Tool or MapAccess.Current);
        _search.PlaceholderText = _commandsOnly ? "搜索出行指令    Ctrl + F" : "搜索地点或人物    Ctrl + F";
        UiButtons.Availability(_people, !_commandsOnly, "只看已显示人物的地点", "当前只有出行指令");
        UiButtons.Availability(_pinned, !_commandsOnly, "只看已收藏的地点", "当前只有出行指令");
        _page = Presenter.Present(data, new(_search.Text, !_commandsOnly && _people.ButtonPressed,
            !_commandsOnly && _pinned.ButtonPressed));
        if (_commandsOnly) _page = _page with { Mode = MapMode.List, Connections = [] };
        UiButtons.Availability(_switch, _page.Mode != MapMode.List, "切换空间图与分组列表", "当前资料仅适合分组列表");
        if (_switch.Disabled) _list = false;
        if (_list) _page = _page with { Mode = MapMode.List, Connections = [] };
        string view = _page.Mode switch
        {
            MapMode.Local => $"直通 {_page.Nodes.Count(n => n.Direct)} 处",
            MapMode.Regions => "跨区行程",
            _ => "分组列表"
        };
        _summary.Text = $"{view}    ·    可选 {_page.Nodes.Count(n => n.CanChoose)} / {_page.Nodes.Length}";
        _location.Text = data.Location + (_switch.Disabled ? "    ·    暂无完整方位，按地点列出" : "");
        _switch.Text = _list ? "地图" : "列表";
        if (_page.Mode == MapMode.List)
        {
            foreach (var group in _page.Nodes.GroupBy(n => Presenter.IsFavorite(n) ? "已收藏" : n.Access switch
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
        var tools = data.Nodes.Where(n => n.Access == MapAccess.Tool &&
            (!_commandsOnly || n.Name.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        if (_commandsOnly)
        {
            _summary.Text = $"原菜单    ·    可选 {tools.Count(n => n.CanChoose)} / {toolCount}";
            _location.Text = data.Location;
            Group(tools.Length > 0 ? "可用出行指令" : "未找到指令，请更换关键词");
        }
        else if (_cards.Count == 0) Group("未找到地点，请更换关键词或取消筛选");
        foreach (var node in tools)
        {
            var button = ActionKey("MapTool_" + node.ChoiceIndex, node.Name, data, node);
            button.ClipText = true;
            button.AccessibilityName = node.Name;
            if (node.CanChoose)
            {
                button.SetMeta("native_index", node.ChoiceIndex!.Value);
                button.SetMeta("native_value", node.Value!);
            }
            button.TooltipText = node.CanChoose ? node.Name : node.Name + " · 没有唯一的可用操作";
            _tools.Add(button, node);
            TrackPreview(button, node);
        }
        LayoutControls();
        var chosen = _cards.FirstOrDefault(p => p.Value.Id == _preview?.Id);
        if (chosen.Key == null) chosen = _cards.FirstOrDefault();
        Preview(chosen.Value);
        if (previous != null)
        {
            // A slot can be reused for a different command on a timed redraw.
            // Restore only a unique matching action, never the earlier press.
            var matches = _cards.Concat(_tools).Where(p => !p.Key.Disabled && p.Value.Id == previous.Id &&
                p.Value.Access == previous.Access && p.Value.Value == previous.Value && p.Value.Name == previous.Name)
                .Take(2).ToArray();
            (matches.Length == 1 ? matches[0].Key : _close).GrabFocus();
        }
        if (_page.Mode == MapMode.Local && previous == null && !ActionFocused)
        {
            int generation = _generation;
            var here = _cards.FirstOrDefault(p => p.Value.Access == MapAccess.Current).Key;
            if (here != null) Callable.From(() => {
                if (generation == _generation && IsVisibleInTree() && !ActionFocused)
                    _scroll.EnsureControlVisible(here);
            }).CallDeferred();
        }
    }

    private void Group(string name)
    {
        var label = Caption(_board, "MapGroup_" + _groups.Count, 15, Gold);
        label.Text = name;
        _groups.Add((label, _cards.Count));
    }

    private void FocusSearchResult()
    {
        var results = _commandsOnly ? _tools : _cards;
        string query = _search.Text.Trim();
        if (query.Length > 0)
        {
            var exact = results.Where(p => string.Equals(p.Value.Name, query, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            // An exact place wins. Only then look for a person, counting
            // distinct visible destinations before considering favorites.
            bool byPerson = !_commandsOnly && exact.Length == 0;
            if (byPerson)
                exact = results.Where(p => p.Value.People?.Contains(query, StringComparer.OrdinalIgnoreCase) == true)
                    .Take(2).ToArray();
            if (exact.Length > 1)
            {
                Preview(null);
                _selected.Text = byPerson ? "多处有同名人物" : _commandsOnly ? "有多条同名指令" : "有多个同名地点";
                _detail.Text = _detail.TooltipText = "请在列表中核对后选择";
                return;
            }
            if (exact.Length == 1)
            {
                var (button, node) = exact[0];
                if (!button.Disabled) button.GrabFocus();
                else
                {
                    // Disabled cards cannot trigger FollowFocus. Reveal the match
                    // without giving a different route keyboard authorization.
                    Preview(node);
                    _scroll.EnsureControlVisible(button);
                    if (!MapReadable(button))
                    {
                        int generation = _generation;
                        Callable.From(() => {
                            if (generation == _generation && IsVisibleInTree() && _search.HasFocus() &&
                                ReferenceEquals(_preview, node))
                                _scroll.EnsureControlVisible(button);
                        }).CallDeferred();
                    }
                }
                return;
            }
        }
        results.Keys.FirstOrDefault(b => !b.Disabled)?.GrabFocus();
    }

    private void ToggleFavorite()
    {
        if (_preview?.CanFavorite != true) return;
        Presenter.ToggleFavorite(_preview);
        Refresh();
    }

    private static string People(MapNode node) => node.People is { Length: > 0 } people
        ? string.Join("、", people) : "";

    private static string Cost(MapNode node) => node.Access == MapAccess.Current ? "此处" :
        node.Cost == null ? "耗时未显示" : "单程 " + node.Cost;

    // The viewport may scroll on both axes. Reject a release if the last draw
    // or the pending scrollbar offset has already clipped the action.
    private bool MapReadable(Button key)
    {
        if (!ChoiceVisibility.Readable(_scroll, key)) return false;
        var rect = key.GetGlobalRect();
        var view = _scroll.GetGlobalRect();
        var vertical = _scroll.GetVScrollBar();
        var horizontal = _scroll.GetHScrollBar();
        float right = vertical.Visible ? vertical.GetGlobalRect().Position.X : view.End.X;
        float bottom = horizontal.Visible ? horizontal.GetGlobalRect().Position.Y : view.End.Y;
        float x = key.Position.X - _scroll.ScrollHorizontal;
        float y = key.Position.Y - _scroll.ScrollVertical;
        return rect.Position.X >= view.Position.X - 1 && rect.End.X <= right + 1 &&
            rect.End.Y <= bottom + 1 && x >= -1 && y >= -1 &&
            x + key.Size.X <= _scroll.Size.X - (vertical.Visible ? vertical.Size.X : 0) + 1 &&
            y + key.Size.Y <= _scroll.Size.Y - (horizontal.Visible ? horizontal.Size.Y : 0) + 1;
    }

    private Button ActionKey(string key, string caption, MapNavigationData data, MapNode node)
    {
        Button button = null!;
        button = Tool(_board, key, caption, () =>
        {
            if (_armedDestination is not { } held || held.Key != button) return;
            _armedDestination = null;
            if (button.HasFocus() && ReferenceEquals(data, Data) && GestureEpoch?.Invoke() == held.Epoch &&
                ReferenceEquals(node, _preview) &&
                MapReadable(button))
                Navigate?.Invoke(data, node);
        });
        button.Disabled = !node.CanChoose;
        UiButtons.GuardPress(button, () =>
        {
            _armedDestination = null;
            if (button.Disabled || !ReferenceEquals(data, Data)) return;
            if (!MapReadable(button))
            {
                _scroll.EnsureControlVisible(button);
                return;
            }
            button.GrabFocus();
            var epoch = GestureEpoch?.Invoke();
            if (GestureEpoch == null || epoch.HasValue) _armedDestination = (button, epoch);
        }, () => { if (_armedDestination?.Key == button) _armedDestination = null; });
        return button;
    }

    private void AddCard(MapNavigationData data, MapNode node)
    {
        bool current = node.Access == MapAccess.Current;
        bool pinned = Presenter.IsFavorite(node);
        var key = node.CanChoose ? "MapDestination_" + node.ChoiceIndex : "MapPlace_" + _cards.Count;
        var button = ActionKey(key, "", data, node);
        button.MouseDefaultCursorShape = button.Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        button.MouseForcePassScrollEvents = true;
        var face = Box(current ? new("225448") : node.CanChoose ? new("1c403d") : new("172f2e"),
            current ? Jade : pinned ? Gold : Border, 5);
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
        status.Text = current || node.Cost == null ? node.Status :
            node.CanChoose && _page.Mode == MapMode.Regions ? Cost(node) : node.Status + "  ·  " + Cost(node);
        var people = Caption(button, "PeopleBadge", 14, Gold);
        if (node.People is { Length: > 0 } names)
            people.Text = "● " + names[0] + (names.Length > 1 ? $"  +{names.Length - 1}" : "");
        else people.Hide();
        button.TooltipText = node.Name + " · " + status.Text + (people.Visible ? "\n" + People(node) : "");
        button.AccessibilityName = button.TooltipText;
        _cards.Add(button, node);
        TrackPreview(button, node);
    }

    private void TrackPreview(Button button, MapNode node)
    {
        bool Active(Button b) => _cards.ContainsKey(b) || _tools.ContainsKey(b);
        button.GuiInput += input =>
        {
            // Only real pointer motion changes modality. A layout pass, wheel or
            // keyboard reveal under a stationary pointer cannot retarget Enter.
            if (input is not InputEventMouseMotion motion || motion.Relative.IsZeroApprox() ||
                !Active(button) || !MapReadable(button)) return;
            if (!button.Disabled && !_search.HasFocus()) button.GrabFocus();
            else if (GetViewport().GuiGetFocusOwner() is Button prior && Active(prior))
                prior.ReleaseFocus();
            Preview(node);
        };
        button.FocusEntered += () => { if (Active(button)) Preview(node); };
        button.FocusExited += () => {
            if (Active(button) && ReferenceEquals(_preview, node)) Preview(node, false);
        };
    }

    private void Preview(MapNode? node, bool keyboard = true)
    {
        _preview = node;
        _favorite.Disabled = node?.CanFavorite != true;
        _favorite.Text = node != null && Presenter.IsFavorite(node) ? "取消收藏" : "收藏地点";
        _selected.Text = node == null ? _tools.Count > 0 ? "出行指令" : _commandsOnly ? "没有匹配的指令" : "没有匹配的地点" :
            node.Name + "   ·   " + node.Status;
        _detail.Text = node is { SharedName: true, Access: MapAccess.Unknown }
            ? "同名路线，无法唯一确认目的地" : node?.Access == MapAccess.Tool ?
            (!node.CanChoose ? "没有唯一的可用操作" : keyboard && GetViewport().GuiGetFocusOwner() is Button tool &&
                _tools.ContainsKey(tool) ? "Enter 执行指令" : "点击执行指令") :
            node == null ? _tools.Count > 0 ? "请选择当前可用的指令" : "请更换搜索词或筛选条件" :
            (node.Access == MapAccess.Current ? "当前位置" : Cost(node)) +
            (node.People is { Length: > 0 } ? "    在场  " + People(node) : "") +
            (keyboard && node.CanChoose && GetViewport().GuiGetFocusOwner() is Button focus &&
                _cards.TryGetValue(focus, out var active) && ReferenceEquals(active, node)
                ? "    Enter 前往" : node.CanChoose ? "    点击地点前往" : "");
        _detail.TooltipText = _detail.Text;
        _board.QueueRedraw();
    }

    public override void _Input(InputEvent input)
    {
        if (!_paper.IsVisibleInTree() || VisibilityLayer == 0) return;
        var focus = GetViewport().GuiGetFocusOwner();
        // Previewing a blocked card disarms travel and releases its old focus.
        // Give controller navigation a safe origin without choosing a route.
        if (focus == null && input is InputEventJoypadButton { Pressed: true } &&
            (input.IsActionPressed("ui_up") || input.IsActionPressed("ui_down") ||
             input.IsActionPressed("ui_left") || input.IsActionPressed("ui_right")))
        {
            GetViewport().SetInputAsHandled();
            CancelGesture();
            FocusClose();
            return;
        }
        if (input is not InputEventKey key) return;
        if (focus == _search && _search.HasImeText()) { _searchPress = null; return; }
        // Moving focus on key-down can deliver repeats to a travel button.
        // A new filter, board or focus owner cancels the held search.
        if (focus == _search && key.Keycode is Key.Enter or Key.KpEnter)
        {
            GetViewport().SetInputAsHandled();
            if (key.Echo) return;
            var held = _searchPress;
            _searchPress = null;
            if (key.AltPressed || key.MetaPressed || key.CtrlPressed || key.ShiftPressed) return;
            if (key.Pressed) _searchPress = (key.Keycode, _search.Text);
            else if (held == (key.Keycode, _search.Text)) FocusSearchResult();
            return;
        }
        if (!key.Pressed || key.Echo || key.AltPressed || key.MetaPressed) return;
        if (key.Keycode == Key.Escape) CloseRequested?.Invoke();
        else if (key.Keycode == Key.F && key.CtrlPressed)
        {
            _search.GrabFocus();
            _search.SelectAll();
        }
        else if (key.Keycode == Key.F && focus != _search) ToggleFavorite();
        else if (key.Keycode == Key.Tab)
        {
            var order = new List<Control> { _search, _people, _pinned, _switch };
            order.AddRange(_cards.Keys);
            order.AddRange(_tools.Keys);
            order.Add(_favorite);
            order.Add(_close);
            order.RemoveAll(c => c is Button { Disabled: true });
            int index = focus == null ? -1 : order.IndexOf(focus);
            if (index < 0 && key.ShiftPressed) index = 0;
            order[(index + (key.ShiftPressed ? -1 : 1) + order.Count) % order.Count].GrabFocus();
        }
        else return;
        GetViewport().SetInputAsHandled();
    }
}
