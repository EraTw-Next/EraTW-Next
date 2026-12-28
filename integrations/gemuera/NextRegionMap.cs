#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

// Private presentation data, not route rules or a public transport contract.
internal readonly record struct MapPlace(string Region, long LocalId);
internal enum ExitAccess { Available, Blocked, Unknown }
internal sealed record MapExit(MapPlace? Destination, string Name, Vector2? Marker, ExitAccess Access, string Detail, string? CandidateId);
internal sealed record MapLandmark(MapPlace Place, Vector2 Cell, string? Name);
internal sealed record NativeAtlasPlot(Rect2 CellBounds, IReadOnlyList<MapLandmark> Landmarks)
{
    internal static bool Same(NativeAtlasPlot? first, NativeAtlasPlot? second) =>
        first is null ? second is null : second is not null &&
        first.CellBounds == second.CellBounds && first.Landmarks.SequenceEqual(second.Landmarks);
}
internal sealed record AtlasPersonLink(string Id, string Label);
internal sealed record MapView(string Region, string Location, string Time, string People, IReadOnlyList<MapExit> Exits,
    Vector2? Origin = null, bool NativeGeometry = false, NativeAtlasPlot? Plot = null, MapPlace? Current = null,
    IReadOnlyList<AtlasPersonLink>? PeopleLinks = null, int OtherPeople = 0);

public partial class NextRegionMap : VBoxContainer
{
    private static readonly Color Ink = new("#111f23"), PanelInk = new("#18282e"), Grid = new("#293a3d");
    private static readonly Color Paper = new("#f1e5ca"), Mist = new("#abbfbc"), Copper = new("#e6b87c");
    private static readonly Color Teal = new("#80b9a9"), Muted = new("#809195"), Blocked = new("#d59689");
    private Vector2? _origin;
    private Label? _currentLocation;
    private Label _currentContext = null!, _peoplePreview = null!;
    private HBoxContainer _peopleEntries = null!;
    private readonly Dictionary<string, Button> _peopleButtons = new(StringComparer.Ordinal);
    private NativeAtlasPlot? _plot;
    private Button? _focusView, _originalRouteMenu;
    private Label? _atlasLegend, _selectedLandmark;
    private PanelContainer? _landmarkPaper;
    private bool _nearby;
    private static readonly Vector2 NativeMarkerMinimum = new(42, 41);
    private readonly HashSet<MapPlace> _crowded = new();
    private readonly record struct ProjectedMarker(MapPlace Place, Button Button, Rect2 Bounds, bool InView);
    private readonly Dictionary<MapPlace, int> _mapNumbers = new();
    private Color _focusTint = WorkbenchSurface.WorldAccent;

    private WorkbenchSurface.ButtonSkin? _mapSkin;
    private readonly Dictionary<Color, StyleBoxFlat> _routeStyles = new();

    private void PaintRoute(Button button, Color tone)
    {
        if (!_routeStyles.TryGetValue(tone, out var style))
            _routeStyles.Add(tone, style = Surface(Ink, tone, 9));
        if (!ReferenceEquals(button.GetThemeStylebox("normal"), style))
            button.AddThemeStyleboxOverride("normal", style);
    }

    internal void SetAccent(Color? custom)
    {
        var next = custom ?? Copper;
        if (_focusTint == next) return;
        _focusTint = next;
        _mapSkin = null;
        if (_chartInk is null) return;
        if (_focusView is not null) PaintMapStates(_focusView);
        if (_originalRouteMenu is not null) PaintMapStates(_originalRouteMenu);
        foreach (var button in _markers.Values) PaintMapStates(button);
        foreach (var button in _candidateRows.Values) PaintMapStates(button);
        foreach (var button in _peopleButtons.Values) PaintMapStates(button);
        UpdateSelectionStyles();
    }

    private void PaintMapStates(Button button) =>
        (_mapSkin ??= new WorkbenchSurface.ButtonSkin(Ink, Paper, Mist, _focusTint, Grid, 9, 9)).Apply(button);

    private bool _nativeGeometry;
    private readonly Dictionary<MapPlace, Button> _markers = new();
    private readonly Dictionary<string, Button> _candidateRows = new(StringComparer.Ordinal);
    private sealed class Destination(MapPlace key, Vector2 marker)
    {
        internal readonly MapPlace Key = key;
        internal readonly Vector2 Marker = marker;
        internal readonly List<MapExit> Routes = [];
        internal bool Ambiguous;
    }
    private Destination[] _destinations = [];
    private MapExit? _selection;
    private IReadOnlyList<MapExit> _visibleExits = Array.Empty<MapExit>();
    private BoxContainer _layout = null!;
    private Control _chart = null!, _chartInk = null!;
    private TextureRect _chartBackdrop = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _rows = null!;
    private Label _detail = null!;
    internal MapPlace? Selection => _selection?.Destination;
    internal bool IsStacked => _layout.Vertical;
    internal event Action<string?>? CandidateSelected;
    internal event Action<Button>? ReturnToGameRequested;
    internal event Action<string, Button>? PersonRequested;
    internal event Action? PersonFocusWithdrawn;
    private bool NoObservedExitOptions => _nativeGeometry && _visibleExits.Count == 0;

    private static Destination[] ProjectDestinations(MapView view)
    {
        var byPlace = new Dictionary<MapPlace, Destination>();
        var ordered = new List<Destination>();
        foreach (var exit in view.Exits)
        {
            if (exit.Destination is not { } key || exit.Marker is not { } cell ||
                view.NativeGeometry && cell == view.Origin) continue;
            if (!byPlace.TryGetValue(key, out var place))
            {
                place = new Destination(key, cell);
                byPlace.Add(key, place);
                ordered.Add(place);
            }
            else if (place.Marker != cell) place.Ambiguous = true;
            if (!view.NativeGeometry) place.Routes.Add(exit);
        }
        if (!view.NativeGeometry) return ordered.ToArray();

        // Reject conflicting locations before checking shared cells. A place
        // with no reliable position must not hide another place's valid pin.
        var byCell = new Dictionary<Vector2, Destination>();
        foreach (var place in ordered)
        {
            if (place.Ambiguous) continue;
            if (!byCell.TryAdd(place.Marker, place))
                byCell[place.Marker].Ambiguous = place.Ambiguous = true;
        }
        ordered.RemoveAll(place => place.Ambiguous);
        // Coordinates locate a destination, not a particular route. Keep
        // unplotted alternatives in their original order for list navigation.
        foreach (var exit in view.Exits)
            if (exit.Destination is { } key && byPlace.TryGetValue(key, out var place) && !place.Ambiguous)
                place.Routes.Add(exit);
        return ordered.ToArray();
    }

    internal void Build(MapView view, Action<string>? mark = null)
    {
        _visibleExits = view.Exits;
        _origin = view.NativeGeometry ? view.Origin : new Vector2(.30f, .67f);
        _nativeGeometry = view.NativeGeometry;
        _plot = view.Plot;
        _destinations = ProjectDestinations(view);
        if (view.NativeGeometry)
            for (int i = 0; i < _destinations.Length; i++) _mapNumbers.Add(_destinations[i].Key, i + 1);
        mark?.Invoke("destinations");
        AddThemeConstantOverride("separation", 12);
        AddChild(Caption("地域图志   /   REGION ATLAS", Copper, 15));
        AddChild(Caption(view.Region, Paper, 37));
        _currentContext = Caption("", Mist, 17);
        _currentContext.Name = "AtlasCurrentContext";
        AddChild(_currentContext);
        _peoplePreview = Caption("", Mist, 16);
        _peoplePreview.Name = "AtlasPeoplePreview";
        _peoplePreview.ClipText = true;
        _peoplePreview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _peoplePreview.MaxLinesVisible = 1;
        _peoplePreview.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_peoplePreview);
        _peopleEntries = new HBoxContainer { Name = "AtlasPeopleEntries" };
        _peopleEntries.AddThemeConstantOverride("separation", 8);
        AddChild(_peopleEntries);
        UpdateObservedContext(view);
        mark?.Invoke("context");
        _layout = new BoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _layout.AddThemeConstantOverride("separation", 16);
        AddChild(_layout);

        _chart = new Control { Name = "RouteChart", ClipContents = true, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 220) };
        _layout.AddChild(_chart);
        _chart.Draw += () => _chart.DrawRect(new Rect2(Vector2.Zero, _chart.Size), Ink);
        _chartBackdrop = new TextureRect { Name = "AtlasSceneImage", Visible = false, MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(1, 1, 1, .18f) };
        _chartBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _chart.AddChild(_chartBackdrop);
        _chartInk = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _chartInk.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _chartInk.Draw += DrawChart;
        _chart.AddChild(_chartInk);
        _chart.Resized += PlaceMarkers;
        if (view.NativeGeometry && _origin is not null)
        {
            _currentLocation = Caption("当前位置", Paper, 15);
            _currentLocation.Name = "NativeCurrentLocation";
            _currentLocation.MouseFilter = MouseFilterEnum.Ignore;
            _chart.AddChild(_currentLocation);
        }


        var side = new PanelContainer { CustomMinimumSize = new Vector2(284, 0) };
        side.AddThemeStyleboxOverride("panel", Surface(PanelInk, Grid, 16));
        _layout.AddChild(side);
        var rail = new VBoxContainer();
        rail.AddThemeConstantOverride("separation", 10);
        side.AddChild(rail);
        rail.AddChild(Caption("离开此地", Paper, 22));
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        rail.AddChild(_scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 5);
        _scroll.AddChild(_rows);
        // A responsive layout can clip a focused row without moving focus.
        // Re-align on resize only, so normal wheel browsing remains free.
        void RevealFocusedExit()
        {
            if (_scroll.IsInsideTree() && _scroll.GetViewport().GuiGetFocusOwner() is Button focused &&
                focused.GetParent() == _rows) ChoiceVisibility.Reveal(_scroll, focused);
        }
        _scroll.Resized += RevealFocusedExit;
        // At Resized the bar can still clamp against the old page size.
        // Changed observes the new range, not a wheel-induced value change.
        _scroll.GetVScrollBar().Changed += RevealFocusedExit;
        _scroll.GetVScrollBar().ValueChanged += _ =>
        {
            if (_inspectionPress?.GetParent() == _rows) CancelInspectionPress();
        };
        mark?.Invoke("layout");
        // Action identity is independent of geometry. Rows for missing or
        // repeated IDs remain visible, but they cannot be selected as actions.
        var unique = view.Exits.Where(exit => !string.IsNullOrWhiteSpace(exit.CandidateId))
            .GroupBy(exit => exit.CandidateId!, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        bool unresolved = view.NativeGeometry &&
            view.Exits.Any(exit => exit.CandidateId is not { } id || !unique.Contains(id));
        if (NoObservedExitOptions)
        {
            _scroll.Hide();
            var explanation = Caption("当前没有已确认的出口列表。可返回游戏查看当前行动。", Mist, 16);
            explanation.Name = "AtlasNoObservedExits";
            explanation.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            rail.AddChild(explanation);
        }
        if (NoObservedExitOptions || unresolved)
        {
            var entry = _originalRouteMenu = new Button
            {
                Name = unresolved ? "AtlasResolveOriginalMenu" : "AtlasOpenOriginalMenu",
                Text = "返回当前游戏",
                SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
                TooltipText = "返回当前游戏，不发送选择。"
            };
            PaintMapStates(entry);
            entry.Pressed += () => ReturnToGameRequested?.Invoke(entry);
            rail.AddChild(entry);
            if (unresolved) rail.MoveChild(entry, _scroll.GetIndex());
        }
        mark?.Invoke("identity");
        for (int i = 0; i < view.Exits.Count; i++)
        {
            var exit = view.Exits[i];
            if (exit.CandidateId is not { } id || !unique.Contains(id))
            {
                var uncertain = Caption($"{exit.Name}  ·  当前无法确认", Mist, 16);
                uncertain.Name = $"UnresolvedExit_{i}";
                uncertain.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _rows.AddChild(uncertain);
                continue;
            }
            string prefix = exit.Destination is { } destination && _mapNumbers.TryGetValue(destination, out int number)
                ? $"{number:D2}  " : "";
            string unplaced = view.NativeGeometry && exit.Marker is null ? "  ·  未标到地图" : "";
            var row = Entry($"List_{id}", $"{prefix}{Title(exit.Access)}  ·  {exit.Name}{unplaced}", exit);
            BindInspection(row, () => Select(exit), _scroll);
            _rows.AddChild(row);
            _candidateRows.Add(id, row);
        }

        mark?.Invoke("rows");
        foreach (var place in _destinations)
        {
            var first = place.Routes[0];
            var count = place.Routes.Count;
            var marker = Entry($"Map_{place.Key.Region}_{place.Key.LocalId}",
                view.NativeGeometry ? $"{_mapNumbers[place.Key]:D2}" :
                count == 1 ? first.Name : $"{first.Name}  ·  {count} 条路线", first);
            if (view.NativeGeometry)
            {
                marker.CustomMinimumSize = NativeMarkerMinimum;
                marker.Alignment = HorizontalAlignment.Center;
                marker.TooltipText = count == 1 ? first.Name : $"{first.Name} · 有多条路线，请查看列表";
            }
            marker.AccessibilityName = count == 1 ? marker.AccessibilityName : $"{first.Name}，{count} 条路线，查看列表";
            BindInspection(marker, () =>
            {
                var known = place.Routes.Where(exit => exit.CandidateId is { } id && unique.Contains(id)).ToArray();
                if (count == 1 && known.Length == 1) Select(known[0]);
                else if (known.Length > 0) _candidateRows[known[0].CandidateId!].GrabFocus();
                else _detail.Text = "这里没有可确认的路线。";
            });
            _chart.AddChild(marker);
            _markers.Add(place.Key, marker);
        }

        mark?.Invoke("markers");
        if (view.NativeGeometry)
        {
            _landmarkPaper = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            _landmarkPaper.AddThemeStyleboxOverride("panel", Surface(Ink, Copper, 5));
            _selectedLandmark = Caption("", Paper, 15);
            _selectedLandmark.Name = "SelectedAtlasLandmark";
            _selectedLandmark.MouseFilter = MouseFilterEnum.Ignore;
            _landmarkPaper.AddChild(_selectedLandmark);
            _chart.AddChild(_landmarkPaper);

            var viewTools = new HBoxContainer();
            viewTools.AddThemeConstantOverride("separation", 12);
            AddChild(viewTools);
            _atlasLegend = Caption(AtlasLegend(), Mist, 14);
            _atlasLegend.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _atlasLegend.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            viewTools.AddChild(_atlasLegend);
            if (_plot is not null && _origin is not null)
            {
                _focusView = new Button
                {
                    Name = "AtlasFocus", Text = "查看附近", ToggleMode = true,
                    TooltipText = "只改变地图视图；不会改变出口或推进游戏。",
                };
                PaintMapStates(_focusView);
                _focusView.Toggled += nearby =>
                {
                    _nearby = nearby;
                    _focusView.Text = nearby ? "返回全图" : "查看附近";
                    _atlasLegend.Text = AtlasLegend();
                    PlaceMarkers();
                };
                viewTools.AddChild(_focusView);
            }
        }
        _detail = Caption("选择路线可查看出口信息，不会移动。", Mist, 16);
        _detail.Name = "ExitDetail";
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.Visible = !NoObservedExitOptions;
        AddChild(_detail);
        Resized += Reflow;
        mark?.Invoke("legend");
        Reflow();
        mark?.Invoke("reflow");
    }

    internal void UpdateObservedContext(MapView view)
    {
        var text = $"当前位置 · {view.Location}     {view.Time}     {view.People}";
        if (_currentContext.Text != text) _currentContext.Text = text;
        var links = view.PeopleLinks ?? [];
        var caption = view.OtherPeople > 0 ? $"人物速览 · 另 {view.OtherPeople} 位见人物页" : "人物速览 · 仅查看";
        if (_peoplePreview.Text != caption) _peoplePreview.Text = caption;
        foreach (var id in _peopleButtons.Keys.Where(id => !links.Any(link => link.Id == id)).ToArray())
        {
            var old = _peopleButtons[id];
            if (_inspectionPress == old) CancelInspectionPress();
            if (old.HasFocus()) PersonFocusWithdrawn?.Invoke();
            _peopleButtons.Remove(id);
            _peopleEntries.RemoveChild(old);
            old.QueueFree();
        }
        _peoplePreview.Visible = _peopleEntries.Visible = links.Count > 0;
        for (int i = 0; i < links.Count; ++i)
        {
            var link = links[i];
            if (!_peopleButtons.TryGetValue(link.Id, out var button))
            {
                button = new Button { ClipText = true, Alignment = HorizontalAlignment.Left,
                    TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill };
                PaintMapStates(button);
                BindInspection(button, () =>
                {
                    if (_peopleButtons.GetValueOrDefault(link.Id) == button && button.IsVisibleInTree())
                        PersonRequested?.Invoke(link.Id, button);
                });
                _peopleButtons.Add(link.Id, button);
                _peopleEntries.AddChild(button);
            }
            if (_inspectionPress == button && (button.GetIndex() != i || button.Text != link.Label))
                CancelInspectionPress();
            if (button.GetIndex() != i) _peopleEntries.MoveChild(button, i);
            if (button.Text != link.Label)
            {
                button.Text = link.Label;
                button.AccessibilityName = "查看 " + link.Label;
                button.TooltipText = $"查看 {link.Label}（不切换互动目标）";
            }
        }
    }

    private string AtlasLegend() => _plot is null
        ? (NoObservedExitOptions ? "目前只知道当前位置，地图细节暂无。" : "地图未标出这些地点，可查看路线列表。") :
        _crowded.Count > 0 ? "部分地点过密 · 请从出口清单选择" :
        _nearby ? "当前位置附近 · 所有出口仍在清单" : "地点示意图，不代表路线或距离";

    private static Label Caption(string text, Color color, int size)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    internal static StyleBoxFlat Surface(Color color, Color edge, int pad)
    {
        var box = new StyleBoxFlat { BgColor = color, BorderColor = edge,
            ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad, ContentMarginBottom = pad };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(8);
        return box;
    }

    private Button Entry(string name, string label, MapExit exit)
    {
        var button = new Button { Name = name, Text = label, AccessibilityName = $"{exit.Name}，{Title(exit.Access)}",
            Alignment = HorizontalAlignment.Left };
        button.BeginBulkThemeOverride();
        try
        {
            PaintMapStates(button);
            PaintRoute(button, Tone(exit.Access));
        }
        finally { button.EndBulkThemeOverride(); }
        return button;
    }

    internal void SetObservedBackdrop(Texture2D? image, float opacity)
    {
        if (!ReferenceEquals(_chartBackdrop.Texture, image))
        {
            _chartBackdrop.Texture = image;
            _chartBackdrop.Visible = image is not null;
        }
        _chartBackdrop.SelfModulate = new Color(1, 1, 1, opacity);
    }

    internal bool FocusExitRow(string id)
    {
        if (!_candidateRows.TryGetValue(id, out var row) || !row.IsVisibleInTree() || row.Disabled)
            return false;
        row.GrabFocus();
        return row.HasFocus();
    }

    private Button? _inspectionPress;
    internal void CancelInspectionPress() => _inspectionPress = null;

    private void BindInspection(Button button, Action inspect, ScrollContainer? port = null)
    {
        void Cancel() { if (_inspectionPress == button) CancelInspectionPress(); }
        // Before first layout there is no scroll range. Once the list can
        // scroll, focusing a clipped row and choosing it are separate actions.
        bool CanInspect() => port == null || !port.GetVScrollBar().Visible ||
            ChoiceVisibility.EnsureReadable(port, button);
        UiButtons.GuardPress(button, () => _inspectionPress = CanInspect() ? button : null, Cancel);
        button.VisibilityChanged += Cancel;
        button.Pressed += () =>
        {
            if (_inspectionPress != button) return;
            CancelInspectionPress();
            if (CanInspect()) inspect();
        };
    }

    internal void ClearSelection()
    {
        CancelInspectionPress();
        _selection = null;
        UpdateSelectionStyles();
        _detail.Text = "选择路线可查看出口信息，不会移动。";
    }

    private void Select(MapExit exit)
    {
        _selection = exit;
        UpdateSelectionStyles();
        _detail.Text = $"{exit.Name}   ·   {Title(exit.Access)}   /   {exit.Detail}";
        CandidateSelected?.Invoke(exit.CandidateId);
    }

    private void UpdateSelectionStyles()
    {
        foreach (var place in _destinations)
            PaintRoute(_markers[place.Key], place.Key == Selection ? Copper : Tone(RouteTone(place.Routes)));
        foreach (var item in _visibleExits)
            if (item.CandidateId is { } id && _candidateRows.TryGetValue(id, out var row))
                PaintRoute(row, id == _selection?.CandidateId ? Copper : Tone(item.Access));
        PlaceSelectedLandmark();
        _chartInk.QueueRedraw();
    }

    private void Reflow()
    {
        _layout.Vertical = Size.X < 760;
        bool compactUncharted = _layout.Vertical && NoObservedExitOptions && _plot is null;
        // The only useful action precedes scenery on a narrow, empty map.
        // Live atlas layouts still keep the plotted chart first.
        int chartIndex = compactUncharted ? 1 : 0;
        if (_chart.GetIndex() != chartIndex) _layout.MoveChild(_chart, chartIndex);
        _chart.CustomMinimumSize = new Vector2(0, _layout.Vertical
            ? (compactUncharted ? 104 : 144) : 220);
        _scroll.CustomMinimumSize = new Vector2(0, _layout.Vertical ? 96 : 0);
        PlaceMarkers();
    }

    private Vector2 ChartPoint(Vector2 coordinate)
    {
        var size = _chart.Size;
        if (_plot is not { } plot) return coordinate * size;
        var bounds = plot.CellBounds;
        // The nearby view clips off-screen markers instead of fitting every
        // label. Overview gutters would waste space between adjacent exits.
        var padding = _nearby ? 2 * NativeMarkerMinimum : new Vector2(148, 76);
        var drawable = new Vector2(Math.Max(1, size.X - padding.X), Math.Max(1, size.Y - padding.Y));
        float scale = Math.Min(drawable.X / Math.Max(1, bounds.Size.X),
            drawable.Y / Math.Max(1, bounds.Size.Y));
        if (_nearby && _origin is { } origin)
            return size * .5f + (coordinate - origin) * (scale * 2);
        return size * .5f + (coordinate - bounds.GetCenter()) * scale;
    }

    private void PlaceMarkers()
    {
        var placements = new ProjectedMarker[_destinations.Length];
        var viewport = new Rect2(Vector2.Zero, _chart.Size);
        // Keep the authored centers. Fit nearby number pins to their closest cell
        // spacing; if even a readable pin overlaps, keep the list-only fallback.
        var centers = new Vector2[_destinations.Length];
        for (int i = 0; i < centers.Length; ++i) centers[i] = ChartPoint(_destinations[i].Marker);
        for (int i = 0; i < placements.Length; i++)
        {
            var place = _destinations[i];
            var button = _markers[place.Key];
            button.Size = button.GetCombinedMinimumSize();
            float factor = 1f;
            if (_nearby && _nativeGeometry && centers.Length <= 256)
                for (int j = 0; j < centers.Length; ++j)
                {
                    if (i == j) continue;
                    var gap = (centers[i] - centers[j]).Abs();
                    float fit = Math.Max((gap.X - 2) / button.Size.X, (gap.Y - 2) / button.Size.Y);
                    factor = Math.Min(factor, Math.Max(.7f, fit));
                }
            button.Scale = Vector2.One * factor;
            var hitSize = button.Size * factor;
            var projected = centers[i] - hitSize / 2;
            var bounds = new Rect2(_nearby ? projected : ClipToChart(projected, hitSize), hitSize);
            placements[i] = new(place.Key, button, bounds, !_nearby || viewport.Encloses(bounds));
        }

        _crowded.Clear();
        if (_nativeGeometry)
        {
            // Use actual screen-space hit bounds. Different native cells can
            // project to the same pixels; z-order must never choose an exit.
            const int maximumInteractiveMarkers = 256;
            var byLeft = placements.Where(marker => marker.InView).OrderBy(marker => marker.Bounds.Position.X).ToArray();
            if (byLeft.Length > maximumInteractiveMarkers)
            {
                foreach (var marker in byLeft) _crowded.Add(marker.Place);
            }
            else
            {
                for (int i = 0; i < byLeft.Length; i++)
                {
                    for (int j = i + 1; j < byLeft.Length &&
                        byLeft[j].Bounds.Position.X < byLeft[i].Bounds.End.X; j++)
                    {
                        if (!byLeft[i].Bounds.Intersects(byLeft[j].Bounds)) continue;
                        _crowded.Add(byLeft[i].Place);
                        _crowded.Add(byLeft[j].Place);
                    }
                }
            }
        }
        foreach (var marker in placements)
        {
            bool crowded = _crowded.Contains(marker.Place);
            bool visible = marker.InView && !crowded;
            if (!visible && marker.Button.HasFocus())
            {
                var row = crowded ? _visibleExits.Where(exit => exit.Destination == marker.Place)
                    .Select(exit => exit.CandidateId is { } id ? _candidateRows.GetValueOrDefault(id) : null)
                    .FirstOrDefault(candidate => candidate is not null) : null;
                (row ?? _focusView)?.GrabFocus();
            }
            marker.Button.FocusMode = visible ? FocusModeEnum.All : FocusModeEnum.None;
            marker.Button.Visible = visible;
            marker.Button.Position = marker.Bounds.Position;
        }
        if (_atlasLegend is { } legend) legend.Text = AtlasLegend();
        if (_currentLocation is { } current && _origin is { } origin)
        {
            current.Size = current.GetCombinedMinimumSize();
            current.Position = ClipToChart(ChartPoint(origin) + new Vector2(-current.Size.X * .5f, -34), current.Size);
        }
        PlaceSelectedLandmark();
        _chartInk.QueueRedraw();
    }

    private void PlaceSelectedLandmark()
    {
        if (_landmarkPaper is not { } paper || _selectedLandmark is not { } label) return;
        if (_plot is not { } plot || _selection is not { Destination: { } place, Marker: { } cell } ||
            !_markers.TryGetValue(place, out var marker) || !marker.Visible ||
            plot.Landmarks.Where(observed => observed.Place == place && observed.Cell == cell)
                .Take(2).ToArray() is not [{ Name: { } source }])
        {
            paper.Hide();
            return;
        }
        var name = source.Trim();
        if (name.Length is 0 or > 36 || name.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029' ||
            char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
        {
            paper.Hide();
            return;
        }
        label.Text = name;
        var size = paper.GetCombinedMinimumSize();
        var pin = new Rect2(marker.Position, marker.Size * marker.Scale);
        const float gap = 5;
        var center = pin.GetCenter();
        Vector2[] positions =
        [
            new(center.X - size.X / 2, pin.End.Y + gap),
            new(center.X - size.X / 2, pin.Position.Y - size.Y - gap),
            new(pin.End.X + gap, center.Y - size.Y / 2),
            new(pin.Position.X - size.X - gap, center.Y - size.Y / 2),
        ];
        var chartBounds = new Rect2(Vector2.Zero, _chart.Size).Grow(-5);
        foreach (var position in positions)
        {
            var bounds = new Rect2(position, size);
            if (!chartBounds.Encloses(bounds) ||
                (_currentLocation is { Visible: true } current && bounds.Intersects(current.GetRect().Grow(3))) ||
                _markers.Values.Any(other => other.Visible && bounds.Intersects(new Rect2(other.Position, other.Size * other.Scale).Grow(3))))
                continue;
            paper.Position = position;
            paper.Size = size;
            paper.Show();
            return;
        }
        paper.Hide(); // Never let an annotation win over usable markers.
    }

    private Vector2 ClipToChart(Vector2 location, Vector2 content) => location.Clamp(new(8, 8),
        new Vector2(Math.Max(8, _chart.Size.X - content.X - 8), Math.Max(8, _chart.Size.Y - content.Y - 8)));

    private void DrawChart()
    {
        // A current backdrop is still useful, but no coordinates means
        // there is no chart to draw in this empty-route state.
        if (NoObservedExitOptions && _plot is null) return;
        var size = _chart.Size;
        for (int i = 1; i < 12; i++)
        {
            var x = i * size.X / 12;
            _chartInk.DrawLine(new Vector2(x, 0), new Vector2(x, size.Y), Grid);
        }
        for (int i = 1; i < 8; i++)
        {
            var y = i * size.Y / 8;
            _chartInk.DrawLine(new Vector2(0, y), new Vector2(size.X, y), Grid);
        }
        if (_nativeGeometry)
        {
            // The producer provided original map cells, not terrain or
            // connected edges. Draw non-action landmarks without inventing them.
            if (_plot is { } plot)
                foreach (var landmark in plot.Landmarks)
                    if (landmark.Cell != _origin && (_crowded.Contains(landmark.Place) ||
                        !_destinations.Any(group => group.Marker == landmark.Cell)))
                        _chartInk.DrawCircle(ChartPoint(landmark.Cell), 4,
                            landmark.Place == Selection ? Copper : Mist, false, 1, true);
            if (_origin is { } here)
            {
                _chartInk.DrawCircle(ChartPoint(here), 14, Copper, false, 2, true);
                _chartInk.DrawCircle(ChartPoint(here), 5, Copper);
            }
            return;
        }
        for (int band = 0; band < 6; band++)
        {
            var points = new Vector2[36];
            for (int i = 0; i < points.Length; i++)
            {
                float x = i / (points.Length - 1f);
                var y = .16f + band * .047f + .05f * Mathf.Sin(x * 6 - band * .27f) +
                    .025f * Mathf.Cos(x * 14 + band * .42f);
                points[i] = new Vector2(x, y) * size;
            }
            _chartInk.DrawPolyline(points, new Color("#36545a"), 1, true);
        }
        if (_origin is not { } origin) return;
        // H04 observes marker coordinates, not route polylines.
        foreach (var place in _destinations)
        {
            var end = place.Marker * size;
            var start = origin * size;
            var bend = new Vector2(end.X * .6f + start.X * .4f, start.Y);
            var access = place.Key == Selection ? _selection!.Access : RouteTone(place.Routes);
            var color = place.Key == Selection ? Copper : Tone(access);
            if (access == ExitAccess.Available)
                _chartInk.DrawPolyline([start, bend, end], color, 2, true);
            else
            {
                _chartInk.DrawDashedLine(start, bend, color, 2, 6);
                _chartInk.DrawDashedLine(bend, end, color, 2, 6);
            }
        }
        _chartInk.DrawCircle(origin * size, 17, Copper, false, 2, true);
        _chartInk.DrawCircle(origin * size, 6, Copper, true, -1, true);
        _chartInk.DrawString(GetThemeDefaultFont(), origin * size + new Vector2(-20, 39), "此处",
            HorizontalAlignment.Left, -1, 16, Paper);
    }

    private static ExitAccess RouteTone(IEnumerable<MapExit> exits) =>
        exits.Any(exit => exit.Access == ExitAccess.Available) ? ExitAccess.Available :
        exits.Any(exit => exit.Access == ExitAccess.Unknown) ? ExitAccess.Unknown : ExitAccess.Blocked;

    private static string Title(ExitAccess access) => access switch
    {
        ExitAccess.Available => "可通行", ExitAccess.Blocked => "不可通行", _ => "未确认"
    };
    private static Color Tone(ExitAccess access) => access switch
    {
        ExitAccess.Available => Teal, ExitAccess.Blocked => Blocked, _ => Muted
    };
}
