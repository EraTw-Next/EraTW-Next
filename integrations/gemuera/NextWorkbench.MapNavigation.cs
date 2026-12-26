#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private MapNavigationOverlay _mapNavigation = null!;
    private NativeFrame? _mapFrame;
    private bool MapNavigationOpen => _mapNavigation is { Visible: true };

    private void BuildMapNavigation()
    {
        var layer = new CanvasLayer { Name = "MapNavigation", Layer = 84 };
        AddChild(layer);
        _mapNavigation = new MapNavigationOverlay();
        layer.AddChild(_mapNavigation);
        _mapNavigation.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _shield.ProtectImage(_mapNavigation);
        _mapNavigation.CloseRequested += CloseMapNavigation;
        _mapNavigation.Navigate += ChooseMapDestination;
    }

    private bool OpenMapNavigation(Control? origin = null)
    {
        if (_mapNavigation == null || _privacy || BootOwnsInput || _closing || _transitioning ||
            _presentationFailure != null || _shown is not { Ended: false, Error: null } frame ||
            frame.AtBuiltInTitle || frame.AtScriptedTitle || HomeMenu(frame) || frame.FunctionName == "SKIP_MOVE" ||
            NativeSurfaceActive || Exploring || MustKeepNativeVisible()) return false;
        if (MapNavigationOpen && ReferenceEquals(_mapFrame, frame)) return true;
        if (ProjectMap(frame) is not { } data) return false;
        bool keep = MapNavigationOpen && SameMapWait(_mapFrame, frame);
        if (!MapNavigationOpen && !OpenPanel(UiLayer.Map, CloseMapNavigation, origin)) return false;
        _mapFrame = frame;
        _mapNavigation.Bind(data, keep);
        _scroll?.PauseForGesture();
        UpdateMapInput();
        return true;
    }

    private void CloseMapNavigation()
    {
        if (!MapNavigationOpen) return;
        _mapNavigation.Dismiss();
        _mapFrame = null;
        _overlays.Closed(UiLayer.Map);
        UpdateMapInput();
    }

    private void UpdateMapInput()
    {
        InterruptGesture();
        if (_nativeMain == null || _closing) return;
        ApplyNativeInputOwner();
        ObserveSceneMedia();
        PlaceFloatingWindows();
    }

    private static bool SameMapWait(NativeFrame? before, NativeFrame after) =>
        before != null && before.SessionId == after.SessionId && before.LoadEpoch == after.LoadEpoch &&
        before.ContentEpoch == after.ContentEpoch && before.FunctionName == after.FunctionName &&
        before.SourceFile == after.SourceFile && before.Region?.Current?.Room == after.Region?.Current?.Room &&
        before.Region?.Current?.Area == after.Region?.Current?.Area;

    private PresentationWaitKey? _offeredMap;

    private void UpdateMapNavigation()
    {
        // Present each standard travel decision once. Dismissing the map
        // keeps its underlying list available until the next real wait.
        if (_privacy) return;
        if (!MapNavigationOpen)
        {
            if (_shown is { FunctionName: "COM400" or "OTHERREGIONS", Choices.Length: > 0 } pending &&
                _offeredMap != KeyOf(pending) && CurrentCommandWait() == KeyOf(pending) &&
                !_overlays.BlocksFloating && !PresentationOwnsInput && !Exploring &&
                _playerCanSubmit && !NativeSurfaceActive && !MediaPanelOpen)
            {
                _offeredMap = KeyOf(pending);
                OpenMapNavigation();
            }
            return;
        }
        if (!_closing && !_transitioning && _presentationFailure == null && !NativeSurfaceActive &&
            _shown is { Ended: false, Error: null } frame && frame.Revision != _submittedRevision)
        {
            if (ReferenceEquals(frame, _mapFrame)) return;
            if (SameMapWait(_mapFrame, frame) && OpenMapNavigation()) return;
        }
        CloseMapNavigation();
    }

    private void ChooseMapDestination(MapNavigationData data, MapNode node)
    {
        if (_overlays.Top != UiLayer.Map || !MapNavigationOpen || !ReferenceEquals(_mapNavigation.Data, data) ||
            !node.CanChoose || node.ChoiceIndex is not int index || _mapFrame is not { } frame ||
            !ReferenceEquals(frame, _shown) || CurrentCommandWait() != KeyOf(frame) ||
            (uint)index >= (uint)frame.Choices.Length || frame.Choices[index].Value != node.Value ||
            !data.Nodes.Any(n => ReferenceEquals(n, node))) return;
        CloseMapNavigation();
        if (_privacy || !_playerCanSubmit || !ReferenceEquals(frame, _shown) || NativeSurfaceActive ||
            Exploring || MustKeepNativeVisible() || ProjectMap(frame) is not { } fresh ||
            !fresh.Nodes.Any(n => n.CanChoose && n.Id == node.Id && n.ChoiceIndex == index && n.Value == node.Value))
            return;
        var choice = frame.Choices[index];
        bool scroll = _scroll is { Visible: true };
        if (scroll && (!ScrollReady() || !ReferenceEquals(frame, _boundScroll) ||
            AtlasMenu(frame) && !TravelReady(frame))) return;
        var tile = frame.Region?.Tiles.FirstOrDefault(t => node.Column == t.Column && node.Row == t.Row);
        DispatchPresented(frame, choice.Value, value => scroll
            ? _scroll!.SubmitChoice(frame, value, tile, AtlasMenu(frame) ? null : choice)
            : Submit(frame, value));
    }

    private static MapNavigationData? ProjectMap(NativeFrame frame)
    {
        var region = frame.Region is { Status: "observed" } observed ? observed : null;
        var here = region?.Current;
        bool local = frame.FunctionName == "COM400", cross = frame.FunctionName == "OTHERREGIONS";
        bool markers = local && region is { MapMode: "LOCAL", Current: { Area: not null, Room: not null } };
        string location = here?.Name is { } name && SafeTravelLabel(name) ? name : "未显示";
        string scope = region?.ProfileId + "/" + here?.Area + "/";
        var nodes = new List<MapNode>();
        var owned = new HashSet<string>(StringComparer.Ordinal);
        var occupants = region == null ? [] : region.People
            .Where(p => p.Index != NativeStatus.ReadNumber(frame, "master") && p.Name is { } n && SafeTravelLabel(n))
            .Select(p => p.Name!).ToArray();
        var rows = frame.Choices.Select((choice, index) =>
            (Choice: choice, Index: index, Title: local || cross ? TravelRow(frame, choice) : null)).ToArray();

        bool Allowed(NativeChoice choice, RegionTile? tile = null) =>
            frame.DecisionId is { } id && NativeDecision.Allows(frame, id, choice.Value) &&
            (frame.Region == null ? frame.Choices.Count(c => c.Value == choice.Value) == 1 :
                TravelAllowed(frame, choice, tile));

        bool Direct(NativeChoice choice, string title) =>
            ReferenceEquals(UniqueTravelChoice(frame, frame.FunctionName, choice.Label), choice) &&
            rows.Count(r => r.Title == title) == 1 && Allowed(choice);

        if (markers && region != null)
        {
            foreach (var tile in region.Tiles.Where(t => t.Area == here!.Area))
            {
                bool current = tile.Room == here!.Room;
                string title = tile.Name?.Trim() ?? "";
                bool named = SafeTravelLabel(title);
                var candidates = region.Candidates.Where(c => c.Kind == "exit" && c.Area == tile.Area &&
                    c.Room == tile.Room).ToArray();
                bool denied = RoomDenied(region, tile) || candidates.Any(c => c.Availability == "gate-denied");
                bool linked = region.Gates.Any(g => g.Kind == "CAN_MOVE" && g.Source.Function == g.Kind &&
                    g.Source.Revision == tile.Source.Revision && g.Area == tile.Area && g.From == here.Room &&
                    g.To == tile.Room && g.Result is 1 or 3);
                bool distinct = named && !current && !denied && tile.Row >= 0 && tile.Column >= 0 &&
                    region.Tiles.Count(t => t.Row == tile.Row && t.Column == tile.Column) == 1 &&
                    region.Tiles.Count(t => t.Value == tile.Value || t.Room == tile.Room) == 1;
                int? index = null;
                if (distinct && candidates is [var marker] && marker.Value == tile.Value &&
                    marker.Availability is "not-evaluated" or "gate-accepted-at-sample" &&
                    (uint)marker.ChoiceIndex < (uint)frame.Choices.Length && MapOutput(marker.Source.Function) &&
                    MatchesExitSource(region, marker, tile))
                {
                    var choice = frame.Choices[marker.ChoiceIndex];
                    if (choice.Label == marker.Label && choice.Value == marker.Value &&
                        choice.Source?.Function == marker.Source.Function &&
                        (marker.Unambiguous && frame.Choices.Count(c => c.Value == choice.Value) == 1 ||
                            !marker.Unambiguous && IsMapShortcut(frame, choice, tile)) && Allowed(choice, tile))
                        index = marker.ChoiceIndex;
                }
                // A full-number shortcut may stand in for a missing cell button only when
                // both the observed direct connection and the named native row agree.
                if (distinct && candidates.Length == 0 && linked && tile.Source.Function == "GETMAP" &&
                    tile.Source.Revision.Length > 0 && !frame.Choices.Any(c => c.Value == tile.Value) &&
                    rows.Where(r => r.Title == title && long.TryParse(r.Choice.Value, out long room) &&
                        room == tile.Room).Take(2).ToArray() is [var row] && Direct(row.Choice, title))
                    index = row.Index;
                if (index is int selected) owned.Add(frame.Choices[selected].Value);
                foreach (var markerChoice in candidates) owned.Add(markerChoice.Value);
                var access = current ? MapAccess.Current : denied ? MapAccess.Denied :
                    index.HasValue ? MapAccess.Offered : MapAccess.Unknown;
                string[]? present = current ? occupants : null;
                if (named && frame.ButtonSurface is { } buttons && buttons.Targets.Where(t =>
                        t.Choice.Value == tile.Value && MapOutput(t.Choice.Source?.Function)).Take(2).ToArray()
                        is [{ Caption.Length: > 0 } tooltip] &&
                    MapNavigationPresenter.Badges(title, tooltip.Caption) is { Length: > 0 } badges)
                    present = badges;
                nodes.Add(new(scope + tile.Room, named ? title : "未命名地点", access, index,
                    index.HasValue ? frame.Choices[index.Value].Value : null, tile.Column, tile.Row,
                    People: present, Connected: linked));
            }
        }

        foreach (var (choice, index, title) in rows)
        {
            if (owned.Contains(choice.Value)) continue;
            if (!local && !cross)
            {
                // These are the same entry buttons as MovementEntry and TripCommands.
                if (choice.Source?.Function == "SHOW_USERCOM" && choice.Value is "400" or "405" or "464" or "604" &&
                    SafeTravelLabel(choice.Label.Trim()) && Allowed(choice) &&
                    ReferenceEquals(UniqueTravelChoice(frame, "SHOW_USERCOM", choice.Label), choice))
                    nodes.Add(new(scope + "menu/" + index, choice.Label.Trim(), MapAccess.Tool, index, choice.Value));
                continue;
            }
            if (title == null)
            {
                if (choice.Source?.Function != frame.FunctionName || !SafeTravelLabel(choice.Label.Trim())) continue;
                string label = choice.Label.Trim();
                bool toolAllowed = markers && choice.Source.File == frame.SourceFile &&
                    (label == "地图切换" || choice.Value is "C" or "Y" or "Z" or "X" &&
                        label.StartsWith("[" + choice.Value + "]", StringComparison.Ordinal)) &&
                    ReferenceEquals(UniqueTravelChoice(frame, frame.FunctionName, choice.Label), choice) && Allowed(choice);
                nodes.Add(new(scope + "custom/" + index, label, markers ? MapAccess.Tool : MapAccess.Unknown,
                    toolAllowed ? index : null, toolAllowed ? choice.Value : null));
                continue;
            }
            var (place, cost) = MapNavigationPresenter.TravelCaption(title);
            bool tool = place is "返回" or "地图切换" or "地圖切換" or "上一页" or "下一页" or "切换目的地显示" ||
                cross && place is "时间停止" or "瞬间移动" or "险道" || markers;
            bool canSelect = Direct(choice, title);
            nodes.Add(new(scope + "row/" + place, place, tool ? MapAccess.Tool :
                canSelect ? MapAccess.Offered : MapAccess.Unknown, canSelect ? index : null,
                canSelect ? choice.Value : null, Cost: cost));
        }
        if (!cross && here != null && nodes.All(n => n.Access != MapAccess.Current))
            nodes.Insert(0, new(scope + here.Room, location, MapAccess.Current, People: occupants));
        if (nodes.Count == 0) return null;
        var mode = cross && nodes.Any(n => n.Cost != null) ? MapMode.Regions :
            markers && region?.ProfileId == "n01-tw-a-4910" ? MapMode.Local : MapMode.List;
        var heading = cross ? "跨区行程" : region?.MapTitle is { } map && SafeTravelLabel(map)
            ? map + "   /   地点导航" : "地点导航";
        return new(heading, "当前位置   " + location, mode, nodes.ToArray());
    }
}
