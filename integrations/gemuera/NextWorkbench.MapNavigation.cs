#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        internal Button TravelKey => _allActions;
    }

    // Use the illustrated scroll's actual opener, even on a read-only map.
    private Button _travel => _scroll!.TravelKey;
    private MapNavigationOverlay _mapNavigation = null!;
    private NativeFrame? _mapFrame;
    private bool MapNavigationOpen => _mapNavigation is { Visible: true };

    private void BuildMapNavigation()
    {
        _mapNavigation = new MapNavigationOverlay
        {
            Presenter = _modernSlots.Map,
            GestureEpoch = () => PlayerGestureEpoch(_mapFrame, timedRoute: true)
        };
        _modernSlots.Panels.AddChild(_mapNavigation);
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
            Exploring || ReadingHistory || EditingPalette) return false;
        if (MapNavigationOpen && ReferenceEquals(_mapFrame, frame)) return true;
        if (DisplayMap(frame) is not { } data) return false;
        bool keep = MapNavigationOpen && SameMapWait(_mapFrame, frame);
        if (!MapNavigationOpen && !OpenPanel(UiLayer.Map, CloseMapNavigation, origin, _mapNavigation.FocusClose)) return false;
        if (IsTravelPicker(frame)) _offeredMap = KeyOf(frame);
        // Keep the live button and its press only across an unchanged timed map.
        // The button owns a projection, never a permit. Release still validates
        // the new frame against the bound scroll, live host and current gate.
        bool redraw = keep && _mapFrame is { TimeoutMs: > 0 } previous && frame.TimeoutMs > 0 &&
            _mapNavigation.Data?.CanKeepControls(KeyOf(previous), KeyOf(frame), data) == true;
        _mapFrame = frame;
        if (redraw) return true;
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
        _modernSlots.Overlays.Closed(UiLayer.Map);
        UpdateMapInput();
    }

    private void UpdateMapInput()
    {
        InterruptGesture();
        if (_closing) return;
        SyncPanelInput();
        ObserveSceneMedia();
        PlaceFloatingWindows();
    }

    private static bool SameMapWait(NativeFrame? before, NativeFrame after) =>
        before != null && before.SessionId == after.SessionId && before.LoadEpoch == after.LoadEpoch &&
        before.ContentEpoch == after.ContentEpoch && before.FunctionName == after.FunctionName &&
        before.SourceFile == after.SourceFile && before.Region?.Current?.Room == after.Region?.Current?.Room &&
        before.Region?.Current?.Area == after.Region?.Current?.Area;

    private PresentationWaitKey? _offeredMap;

    private static bool IsTravelPicker(NativeFrame frame) => frame is
        { FunctionName: "COM400" or "COM604" or "OTHERREGIONS", Choices.Length: > 0, InputType: "IntValue" or "StrValue" };

    // An unlocated, ambiguous or closed route remains visible as a read-only entry.
    // Residence and mid-journey decisions keep the illustrated scroll's own controls.
    private bool PreferMapPanel(NativeFrame frame, bool ready) =>
        ready && IsTravelPicker(frame) &&
        // Integer COM400 has neither local string markers nor plain travel
        // tools. Without a source-bound row no automatic action is possible.
        (frame is not { FunctionName: "COM400", TimeoutMs: > 0, InputType: "IntValue" } ||
            AtlasMenu(frame) || frame.Choices.Any(choice => TravelRow(frame, choice) != null)) &&
        DisplayMap(frame) is { Nodes.Length: > 0 } map &&
        // A timed scroll with no mapped action must keep its own buttons in reach.
        // The player can still inspect the read-only map manually.
        (frame.TimeoutMs <= 0 || AtlasMenu(frame) || map.Nodes.Any(node => node.CanChoose));

    // The toolbar, scroll and overlay share one immutable display projection.
    // Release always recomputes ProjectMap and checks the current host permit.
    private NativeFrame? _projectedFrame;
    private MapNavigationData? _projectedMap;
    private MapNavigationData? DisplayMap(NativeFrame frame)
    {
        if (!ReferenceEquals(frame, _shown)) return ProjectMap(frame);
        if (!ReferenceEquals(frame, _projectedFrame))
        {
            _projectedMap = ProjectMap(frame);
            _projectedFrame = frame;
        }
        return _projectedMap;
    }

    private void UpdateMapNavigation()
    {
        if (!ReferenceEquals(_shown, _projectedFrame))
        {
            _projectedFrame = null;
            _projectedMap = null;
        }
        // Present each standard travel decision once. Dismissing the map
        // keeps its underlying list available until the next real wait.
        if (_privacy) return;
        if (!MapNavigationOpen)
        {
            if (_shown is { } pending && IsTravelPicker(pending) &&
                _offeredMap != KeyOf(pending) && !_offeredMap.GetValueOrDefault().SameDecision(KeyOf(pending)) &&
                CurrentCommandWait() == KeyOf(pending) && !_modernSlots.Overlays.BlocksFloating &&
                !PresentationOwnsInput && !Exploring && _playerCanSubmit && !MediaPanelOpen)
            {
                if (_scroll is { Visible: true } && ReferenceEquals(_boundScroll, pending) &&
                    PreferMapPanel(pending, TravelReady(pending)))
                    OpenMapNavigation(AtlasMenu(pending) && CanReturnFocus(_travel) ? _travel : _scroll);
            }
            return;
        }
        if (!_closing && !_transitioning && _presentationFailure == null &&
            _shown is { Ended: false, Error: null } frame && frame.Revision != _submittedRevision)
        {
            if (ReferenceEquals(frame, _mapFrame)) return;
            if (SameMapWait(_mapFrame, frame))
            {
                if (_mapFrame is { TimeoutMs: > 0 } previous && frame.TimeoutMs > 0 &&
                    NextBridge.Latest is { TimeoutMs: > 0, Ended: false, Error: null } live &&
                    SameMapWait(frame, live) && MapNavigationData.AwaitBinding(KeyOf(previous), KeyOf(frame),
                        KeyOf(live), ReferenceEquals(frame, _boundScroll))) return;
                if (OpenMapNavigation()) return;
            }
        }
        CloseMapNavigation();
    }

    private void ChooseMapDestination(MapNavigationData data, MapNode node) =>
        ValidateMapDestination(data, node, null);

    private void ValidateMapDestination(MapNavigationData data, MapNode node, PresentationWaitKey? approval)
    {
        if (_modernSlots.Overlays.Top != UiLayer.Map || !MapNavigationOpen || !ReferenceEquals(_mapNavigation.Data, data) ||
            !node.CanChoose || node.ChoiceIndex is not int index || _mapFrame is not { } frame ||
            !ReferenceEquals(frame, _shown) || CurrentCommandWait() != KeyOf(frame) ||
            (uint)index >= (uint)frame.Choices.Length || frame.Choices[index].Value != node.Value ||
            !data.Nodes.Any(n => ReferenceEquals(n, node))) return;
        if (_privacy || !_playerCanSubmit || Exploring || ReadingHistory || EditingPalette ||
            _scroll is not { Visible: true } scroll || !ReferenceEquals(frame, _boundScroll) ||
            AtlasMenu(frame) && !TravelReady(frame) || ProjectMap(frame) is not { } fresh ||
            !fresh.Nodes.Any(n => n.CanChoose && n.Id == node.Id && n.ChoiceIndex == index && n.Value == node.Value))
            return;
        // Journal copies omit pointer metadata. A text tool must still have
        // the exact live, purely textual target when the gesture ends.
        if (frame.FunctionName is "COM604" or "OTHERREGIONS" &&
            (NextBridge.SurfaceFor(frame) is not { } live || !SameTextTarget(frame, live, index))) return;
        var choice = frame.Choices[index];
        var tile = frame.Region?.Tiles.FirstOrDefault(t => t.Area == frame.Region.Current?.Area &&
            node.Column == t.Column && node.Row == t.Row);
        // A timer can expire during projection. Keep the map open if the
        // authority has already moved on, without replaying the click.
        if (CurrentCommandWait() != KeyOf(frame) || !NextBridge.CanSubmitPlayer(frame) ||
            frame.TimeoutMs > 0 && NextBridge.RemainingMs(frame) is not > 0) return;
        // Keep the map as the input owner through the final WaitKey check.
        // Closing first loses focus and filters if the mailbox refuses.
        if (!SceneInputAvailable(frame) || !ScrollSafe(frame)) return;
        if (approval is { } approved && approved != KeyOf(frame)) return;
        if (approval is null && ConfirmTravelCommand(frame, choice,
            () => ValidateMapDestination(data, node, KeyOf(frame)))) return;
        if (!QueuePlayerChoice(frame, choice.Value))
        {
            _mapNavigation.ReportRefusal();
            return;
        }
        CloseMapNavigation();
        scroll.LockSubmittedChoice(frame, choice.Value, tile, AtlasMenu(frame) ? null : choice);
    }

    private static MapNavigationData? ProjectMap(NativeFrame frame)
    {
        var region = frame.Region is { Status: "observed" } observed ? observed : null;
        var here = region?.Current;
        bool local = frame.FunctionName == "COM400", cross = frame.FunctionName == "OTHERREGIONS";
        bool picker = local || cross || frame.FunctionName == "COM604";
        bool markers = local && frame.InputType == "StrValue" && region is { MapMode: "LOCAL", Current: { Area: not null, Room: not null } };
        string location = here?.Name is { } name && SafeTravelLabel(name) ? name : "未显示";
        string scope = (region?.ProfileId ?? frame.SourceFile) + "/" + here?.Area + "/";
        var nodes = new List<MapNode>();
        var owned = new HashSet<string>(StringComparer.Ordinal);
        var occupants = region == null ? [] : region.People
            .Where(p => p.Index != NativeStatus.ReadNumber(frame, "master") && p.Name is { } n && SafeTravelLabel(n))
            .Select(p => p.Name!).ToArray();
        var rows = frame.Choices.Select((choice, index) =>
            (Choice: choice, Index: index, Title: picker ? TravelRow(frame, choice) : null)).ToArray();

        bool Allowed(NativeChoice choice, RegionTile? tile = null) =>
            (frame.FunctionName is not ("COM604" or "OTHERREGIONS") ||
                (frame.TrialScrollInput || frame.ScrollTargets) && frame.ButtonSurface == null && frame.Primitive == null) &&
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
                if (distinct && tile.Room > 0 && candidates.Length == 0 && linked && tile.Source.Function == "GETMAP" &&
                    tile.Source.Revision.Length > 0 && !frame.Choices.Any(c => c.Value == tile.Value) &&
                    rows.Where(r => r.Title == title && long.TryParse(r.Choice.Value, out long room) &&
                        room == tile.Room).Take(2).ToArray() is [var row] && Direct(row.Choice, title))
                    index = row.Index;
                if (index is int selected) owned.Add(frame.Choices[selected].Value);
                foreach (var markerChoice in candidates) owned.Add(markerChoice.Value);
                var access = current ? MapAccess.Current : denied ? MapAccess.Denied :
                    index.HasValue ? MapAccess.Offered : MapAccess.Unknown;
                string[]? present = current ? occupants : null;
                if (named && region.Tiles.Count(t => t.Value == tile.Value) == 1 && frame.ButtonSurface is { } buttons && buttons.Targets.Where(t =>
                        t.Choice.Value == tile.Value && MapOutput(t.Choice.Source?.Function)).Take(2).ToArray()
                        is [{ Caption.Length: > 0 } tooltip] &&
                    MapNavigationPresenter.Badges(title, tooltip.Caption) is { Length: > 0 } badges)
                    present = badges;
                nodes.Add(new(scope + tile.Room, named ? title : "未命名地点", access, index,
                    index.HasValue ? frame.Choices[index.Value].Value : null, tile.Column, tile.Row,
                    People: present, Connected: linked));
            }
        }

        // A place name alone cannot identify a favorite across two routes.
        // Keep the original number visible without making it input authority.
        var repeated = rows.Where(r => r.Title != null && !owned.Contains(r.Choice.Value))
            .GroupBy(r => MapNavigationPresenter.TravelCaption(r.Title!).Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (choice, index, title) in rows)
        {
            if (owned.Contains(choice.Value)) continue;
            if (!picker)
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
                bool plain = PlainTravelTool(frame, choice);
                bool toolAllowed = plain || markers && choice.Source.File == frame.SourceFile &&
                    (label == "地图切换" || choice.Value is "C" or "Y" or "Z" or "X" &&
                        label.StartsWith("[" + choice.Value + "]", StringComparison.Ordinal)) &&
                    ReferenceEquals(UniqueTravelChoice(frame, frame.FunctionName, choice.Label), choice) && Allowed(choice);
                nodes.Add(new(scope + "custom/" + index, label, markers || plain ? MapAccess.Tool : MapAccess.Unknown,
                    toolAllowed ? index : null, toolAllowed ? choice.Value : null));
                continue;
            }
            var (place, cost) = MapNavigationPresenter.TravelCaption(title);
            bool tool = place is "返回" or "地图切换" or "地圖切換" or "上一页" or "下一页" or "切换目的地显示" ||
                cross && place is "时间停止" or "瞬间移动" or "险道" || markers;
            // A refused or unresolved marker cannot be bypassed through a second text row.
            bool boundRoom = markers && long.TryParse(choice.Value, out long fullRoom) && fullRoom > 0 &&
                region!.Tiles.Any(t => t.Area == here!.Area && t.Room == fullRoom);
            bool canSelect = !boundRoom && Direct(choice, title);
            bool shared = repeated.Contains(place);
            string id = shared ? scope + "shared/" + index : scope + "row/" + place;
            string caption = shared ? MapNavigationPresenter.TravelCaption(choice.Label.Trim()).Name : place;
            nodes.Add(new(id, caption, tool && !boundRoom ? MapAccess.Tool :
                canSelect ? MapAccess.Offered : MapAccess.Unknown, canSelect ? index : null,
                canSelect ? choice.Value : null, Cost: cost, SharedName: shared));
        }
        // A location alone is not an itinerary. Keep the atlas and full roster
        // accessible when the script did not offer any travel controls.
        if (!picker && !nodes.Any(n => n.CanChoose)) return null;
        if (!cross && here != null && nodes.All(n => n.Access != MapAccess.Current))
            nodes.Insert(0, new(scope + here.Room, location, MapAccess.Current, People: occupants));
        if (nodes.Count == 0) return null;
        var mode = cross && nodes.Any(n => n.Cost != null) ? MapMode.Regions :
            markers && region?.ProfileId == "n01-tw-a-4910" ? MapMode.Local : MapMode.List;
        var heading = cross ? "跨区行程" : frame.FunctionName == "COM604" ? "散步路线" : region?.MapTitle is { } map && SafeTravelLabel(map)
            ? map + "   ·   地点导航" : "地点导航";
        return new(heading, "当前位置   " + location, mode, nodes.ToArray());
    }
}
