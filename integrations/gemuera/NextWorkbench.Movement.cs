#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed record ExitIntent(PresentationWaitKey Wait, RegionPosition Origin, RegionCandidate Candidate,
        bool Rejected = false)
    {
        public string Decision => Wait.Decision!;
    }
    private sealed record ExitSubmission(Guid Session, long Request, long Revision, string Decision,
        RegionPosition Origin, RegionCandidate Candidate, string? ObservedPlace);
    private ExitSubmission? _recentExitSubmission;
    private MapView? _lastObservedMap;
    private Guid _observedSession;
    private ExitIntent? _exitIntent;
    private (Button Button, ExitIntent Route, long? Epoch)? _routePress;
    private string? _submittedExit;
    private Button _depart = null!, _cancelDeparture = null!;
    private Label _departureStatus = null!;

    private void BindRoutePress(Button button, Action activate)
    {
        UiButtons.GuardPress(button,
            () => _routePress = _exitIntent is { } route
                ? (button, route, button == _depart ? PlayerGestureEpoch(_shown, timedRoute: true) : null) : null,
            () => _routePress = null);
        button.Pressed += () =>
        {
            var press = _routePress;
            _routePress = null;
            if (press is { } held && held.Button == button && _exitIntent is { } current &&
                held.Route.Origin == current.Origin && held.Route.Candidate == current.Candidate &&
                (held.Route.Wait == current.Wait || held.Route.Wait.SameDecision(current.Wait)) &&
                (button == _cancelDeparture || held.Epoch is long epoch && PlayerGestureEpoch(_shown, timedRoute: true) == epoch))
                activate();
        };
    }

    private void BuildMovementControls(VBoxContainer host)
    {
        var bar = _explorationActions = new HBoxContainer();
        _departureStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        bar.AddChild(_departureStatus);
        _cancelDeparture = new Button { Name = "CancelWorldExit", Text = "取消选路", Visible = false,
            TooltipText = "只取消当前选路，留在地图（Esc）。" };
        BindRoutePress(_cancelDeparture, () => CancelObservedExit());
        bar.AddChild(_cancelDeparture);
        _depart = new Button { Name = "ConfirmWorldExit", Text = "确认出发", Disabled = true, Visible = false };
        BindRoutePress(_depart, ConfirmObservedExit);
        bar.AddChild(_depart);
        BuildTargetAction(bar);
        host.AddChild(bar);
        BuildConversationObservation(host);
    }

    private void ResetMovementWorld()
    {
        _routePress = null;
        _exitIntent = null;
        _submittedExit = null;
        _recentExitSubmission = null;
        _shownTargetIntent = _submittedTarget = null;
        _recentTargetSelection = null;
        _shownConversation = _submittedConversation = null;
        _recentConversationSubmission = null;
        _conversationBookmark = null;
        _lastObservedMap = null;
        _observedSession = Guid.Empty;
    }

    private static string NativeNumber(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "未确认";

    private static string ObservedTravelPlace(RegionPosition? position) =>
        position is { Name: { } name } && !string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl)
            ? name : position?.Room is { } room ? $"地点 {NativeNumber(room)}" : "未确认";

    private static RegionAction? ObservedCurrentArrival(NativeRegionFrame? region) =>
        region is { Status: "observed", Current: { Area: { } area, Room: { } room },
            Movement: { Function: "SKIP_MOVE", Progress: "arrived", After.Position: {
                Area: { } arrivedArea, Room: { } arrivedRoom } } arrival } &&
        arrivedArea == area && arrivedRoom == room && arrival.Destination == room ? arrival : null;

    private static string ObservedWorldStatus(NativeRegionFrame? region, WorldPage page) =>
        region is not { Status: "observed" } ? page == WorldPage.Atlas
            ? "尚未取得地图与出口资料；可返回游戏。" : "尚未取得可见人物与状态；可返回游戏。"
        : region.Movement?.Progress switch
        {
            "in-progress" => "途中 · 尚未确认到达。",
            "arrived" when ObservedCurrentArrival(region) is not null =>
                $"最近一次行程已到达：{ObservedTravelPlace(region.Current)}。",
            "interrupted-or-diverted" when page == WorldPage.Atlas =>
                $"上一次行程已中断或改道。当前位置：{ObservedTravelPlace(region.Current)}。可返回游戏重新选择路线。",
            "interrupted-or-diverted" => "行程已中断或改道，请查看当前位置。",
            _ => page == WorldPage.Atlas && region.Candidates.All(c => c.Kind != "exit")
                ? "这里只查看当前位置。要选择路线，请返回游戏使用「移动」。"
                : "查看不消耗行动。"
        };

    private void ObserveMovementWorld(NativeFrame frame)
    {
        AdvanceConversationHistory(frame);
        ObserveTargetSelection(frame);
        if (_exitIntent is { } old)
        {
            if (!MatchesExit(old, frame)) ClearExitInspection();
            else if (old.Wait != KeyOf(frame)) _exitIntent = old with { Wait = KeyOf(frame) };
        }
        if (frame.DecisionId != _submittedExit) _submittedExit = null;
        // A local map's timed redraw still belongs to the current inspection.
        // A timed question outside that map must take the player back to the scroll.
        if (Exploring && !_originalWorld && frame is { TimeoutMs: > 0, Ended: false,
            Error: null, RequestId: >= 0 } && MountedScroll(frame) &&
            frame is not { FunctionName: "COM400", InputType: "IntValue" or "StrValue",
                Region: { Status: "observed", MapMode: "LOCAL", Current: { Area: not null, Room: not null } } } &&
            (frame.TrialScrollInput || frame.InputType == "Void"))
        {
            _worldSubmission = null;
            _explorationReturn = null;
            GoToWorld(WorldPage.Reading, focus: false);
            return;
        }
        if (_worldSubmission is { } pending)
        {
            var before = pending.Frame;
            if (frame.Ended || !Exploring || frame.SessionId != before.SessionId ||
                frame.LoadEpoch != before.LoadEpoch || frame.ContentEpoch != before.ContentEpoch)
                _worldSubmission = null;
            else if (frame.RequestId >= 0 && frame.InputType != "Void" && frame.Revision > before.Revision &&
                (frame.RequestId != before.RequestId || frame.Receipt is { IntentId: not null, Origin: "external" } ack &&
                    ack.SessionId == before.SessionId && ack.RequestId == before.RequestId &&
                    ack.Revision == before.Revision && ack.DecisionId == before.DecisionId && ack.Value == pending.Value))
            {
                _worldSubmission = null;
                if (!IsObservedExitExpired(frame) && !IsObservedConversationExpired(frame))
                {
                    GoToWorld(WorldPage.Reading, true);
                    return;
                }
            }
        }
        if (!Exploring || _originalWorld) return;
        PresentObservedWorld(frame);
        RefreshWorldFallback();
        _worldStatus.Text = WorldPageStatus(frame);
        UpdateDepartureControl();
        UpdateTargetAction();
    }

    // Local page navigation must project the same receipt as a native redraw.
    private string WorldPageStatus(NativeFrame frame) =>
        IsObservedExitExpired(frame) ? "出发未受理，请查看当前路线。"
            : IsObservedConversationExpired(frame) ? "互动未受理，请查看当前人物。"
            : _worldSubmission is not null ? _worldPage == WorldPage.Atlas
                ? EncounterRouteNotice(frame) ?? "正在处理出发请求…"
                : "正在处理互动…"
            : TargetSelectionNotice() ?? ObservedWorldStatus(frame.Region, _worldPage);

    // Presentation is recomputed from this wait. Never carry a route or an
    // expired receipt into a newly observed location.
    private string? ObservedWorldNotice(NativeFrame frame) =>
        frame.Region?.Movement?.Progress == "in-progress"
            ? EncounterRouteNotice(frame) ?? "途中 · 请完成当前选择"
            : IsObservedExitExpired(frame) ? "出发未开始，请重新选择路线。"
            : IsObservedConversationExpired(frame) ? "对话未开始，可返回人物页。"
            : TimedNativeMapNotice(frame);

    private static string? TimedNativeMapNotice(NativeFrame frame)
    {
        if (frame is not { Ended: false, RequestId: >= 0, TimeoutMs: > 0, FunctionName: "COM400",
            Region: { Status: "observed", MapMode: "LOCAL", Current: { Area: not null, Room: { } room } current } region })
            return null;
        int observed = 0;
        bool hasSharedValue = false;
        foreach (var candidate in region.Candidates)
        {
            if (candidate.Kind != "exit") continue;
            observed++;
            hasSharedValue |= !candidate.Unambiguous;
        }
        if (observed == 0) return null;
        var place = ObservedTravelPlace(current);
        if (!SafeTravelLabel(place)) place = $"地点 {NativeNumber(room)}";
        var guidance = hasSharedValue ? "部分路线无法在地图区分，请在场景中选择。" : "请在场景中选择。";
        // A row count is not a count of passable routes or distinct places.
        return $"限时选择路线 · 当前位置：{place}\n当前有 {observed} 个出口选项。{guidance}";
    }

    private static bool MatchesExitReceipt(ExitSubmission sent, NativeInputReceipt receipt) =>
        receipt is { Origin: "external", IntentId: not null } &&
        receipt.SessionId == sent.Session && receipt.RequestId == sent.Request &&
        receipt.Revision == sent.Revision && receipt.DecisionId == sent.Decision &&
        receipt.Value == sent.Candidate.Value;

    private static bool SafeTravelLabel(string value) => value.Length is > 0 and <= 64 &&
        !value.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029' ||
            char.GetUnicodeCategory(character) == UnicodeCategory.Format);

    // N01 prints the marker in DRAW_* while GETMAP records its cell in another unit.
    private static bool MatchesExitSource(NativeRegionFrame region, RegionCandidate exit, RegionTile tile) =>
        !string.IsNullOrEmpty(tile.Source.Revision) && tile.Source.Revision == exit.Source.Revision &&
        (tile.Source.File == exit.Source.File ||
         region is { Status: "observed", ProfileId: "n01-tw-a-4910", MapMode: "LOCAL" } &&
         region.Current?.Area == tile.Area && exit.Kind == "exit" && tile.Source.Function == "GETMAP" &&
         exit.Source.Function is "DRAW_MAP" or "DRAW_COLOREDMAP" &&
         tile.Row >= 0 && tile.Column >= 0 &&
         region.Tiles.Count(t => t.Row == tile.Row && t.Column == tile.Column) == 1 &&
         region.Tiles.Count(t => t.Value == tile.Value) == 1 &&
         region.Candidates.Count(c => c.Value == tile.Value) == 1);

    private static string? ObservedExitPlace(NativeRegionFrame region, RegionCandidate candidate)
    {
        if (!candidate.Unambiguous || candidate.Area is not { } area || candidate.Room is not { } room ||
            string.IsNullOrEmpty(candidate.Source.Revision))
            return null;
        var tiles = region.Tiles.Where(tile => tile.Area == area && tile.Room == room &&
            tile.Value == candidate.Value && MatchesExitSource(region, candidate, tile)).Take(2).ToArray();
        return tiles is [{ Name: { } name }] && SafeTravelLabel(name.Trim()) ? name.Trim() : null;
    }

    private string? EncounterRouteNotice(NativeFrame frame)
    {
        if (_recentExitSubmission is not { } sent || frame.Ended || frame.SessionId != sent.Session ||
            frame.Region is not { Status: "observed", Movement: {
                Function: "SKIP_MOVE", Progress: "in-progress", After: null,
                Before.Position: { Area: { } area, Room: { } room } origin, Destination: { } destination } moving } ||
            frame.Receipt is not { Outcome: "handled" } receipt || !MatchesExitReceipt(sent, receipt) ||
            moving.RequestId != sent.Request || area != sent.Origin.Area || room != sent.Origin.Room ||
            sent.Candidate.Area != area || sent.Candidate.Room != destination)
            return null;

        string from = ObservedTravelPlace(origin);
        string route = sent.Candidate.Label.Trim();
        if (!SafeTravelLabel(from) || !SafeTravelLabel(route)) return null;
        // Place and original option are different observations. Keep exact
        // author wording without passing it off as a place or arrival.
        string placeLine = sent.ObservedPlace is { } place ? $"   拟到：{place}" : "";
        string routeLine = sent.ObservedPlace == route ? "" : $"\n已选路线：{route}";
        return $"途中 · 尚未确认到达\n出发：{from}{placeLine}{routeLine}\n按当前提示继续。";
    }

    private bool IsObservedExitExpired(NativeFrame frame)
    {
        if (_recentExitSubmission is not { } sent || frame.Ended || frame.SessionId != sent.Session)
            return false;
        // Only a refusal for this exact workbench submission can explain
        // why nothing began. Nothing here resends it or changes position.
        return frame.Receipt is { Outcome: "stale-before-consumption", Progress: "rejected-or-failed" } refusal &&
            MatchesExitReceipt(sent, refusal);
    }

    private bool _previewOriginalW1Portrait;

    private string? OriginalW1PortraitActor(NativeFrame frame, NativeRegionFrame observed)
    {
        if (!_previewOriginalW1Portrait || frame.Ended || observed.ProfileId != "original-neutral-W1")
            return null;
        // This is the explicit asset binding authored for the original W1 fixture.
        // Require exactly one currently visible instance; TARGET and speech are
        // not identity and the exported layers do not describe game wardrobe.
        var actors = observed.People.Where(p => p.Number == 1).Take(2).ToArray();
        return actors is [var actor] ? actor.Id : null;
    }

    private void PresentObservedWorld(NativeFrame frame, ProjectionTrace? trace = null)
    {
        if (frame.Region is not { Status: "observed", Current: { } position } observed)
        {
            if (_worldAtlas is not null) { WorldPages.RemoveChild(_worldAtlas); _worldAtlas.QueueFree(); _worldAtlas = null; }
            if (_worldRoster is not null) { WorldPages.RemoveChild(_worldRoster); _worldRoster.QueueFree(); _worldRoster = null; }
            ResetMovementWorld();
            return;
        }

        var nativeTiles = observed.MapMode == "LOCAL" ? observed.Tiles : System.Collections.Immutable.ImmutableArray<RegionTile>.Empty;
        Vector2? Marker(long? area, long? room, string? value)
        {
            if (area is null || room is null || nativeTiles.IsDefaultOrEmpty) return null;
            // Compare original integer cells before rounding to screen coordinates.
            RegionTile? match = null;
            foreach (var tile in nativeTiles)
            {
                if (tile.Area != area || tile.Room != room || value != null && tile.Value != value) continue;
                if (match != null && (match.Column != tile.Column || match.Row != tile.Row)) return null;
                match = tile;
            }
            return match == null ? null : new Vector2(match.Column, match.Row);
        }

        NativeAtlasPlot? plot = null;
        if (!nativeTiles.IsDefaultOrEmpty)
        {
            var seen = new HashSet<MapLandmark>();
            var landmarks = new List<MapLandmark>(nativeTiles.Length);
            Rect2 bounds = default;
            foreach (var tile in nativeTiles)
            {
                var landmark = new MapLandmark(new(NativeNumber(tile.Area), tile.Room),
                    new(tile.Column, tile.Row), tile.Name);
                if (!seen.Add(landmark)) continue;
                bounds = landmarks.Count == 0 ? new Rect2(landmark.Cell, Vector2.Zero) : bounds.Expand(landmark.Cell);
                landmarks.Add(landmark);
            }
            plot = new(bounds, landmarks);
        }

        var exits = observed.Candidates.Where(c => c.Kind == "exit").Select(c => new MapExit(
            c.Area is { } area && c.Room is { } room ? new MapPlace(NativeNumber(area), room) : null,
            DisplayObservedOption(c.Label, c.Value) ?? ObservedExitPlace(observed, c) ??
                (c.Area is not null && c.Room is not null ? "地图标记对应路线" : "未取得路线名称"),
            Marker(c.Area, c.Room, c.Value),
            c.Availability == "gate-denied" ? ExitAccess.Blocked : ExitAccess.Unknown,
            c.Availability == "gate-denied" ? "此路线未满足通行条件。" :
                c.Availability == "gate-accepted-at-sample" ? "可尝试此路线，是否通行及耗费以实际结果为准。" :
                "这条路线的通行条件和耗费尚未确认。",
            HasObservedExitChoice(frame, c) ? $"native_{c.ChoiceIndex}" : null)).ToArray();
        var roster = new VisibleRoster(observed.People.Select(p =>
        {
            if (_worldPage != WorldPage.People)
                return new SeenPerson(p.Id, p.Name ?? $"人物 {p.Index}", null, null);
            var states = p.Fields.Where(f => f.Variable == "BASE" && f.Value is not null && f.Indices.Length == 2 &&
                (f.Indices[1] == 0 || f.Indices[1] == 1)).Select(f =>
                    $"{(f.Indices[1] == 0 ? "体力" : "精神")}：{Convert.ToString(f.Value, CultureInfo.InvariantCulture)}");
            var detail = string.Join(" · ", states);
            // Native LOOK_AT/SHOW_EQUIP_2 remain in the reading journal.
            // Their return-time target is not the identity at buffer append.
            return new SeenPerson(p.Id, p.Name ?? $"人物 {p.Index}", null,
                detail.Length == 0 ? null : detail, ProjectObservedRelationships(p));
        }));
        // The atlas shares the roster's visibility filter, not its target.
        var named = observed.People.Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var links = roster.People.Where(p => named.Contains(p.Id)).Take(2)
            .Select(p => new AtlasPersonLink(p.Id, roster.NamesakePrefix(p.Id) + p.Name)).ToArray();
        var view = new MapView(observed.MapTitle ?? $"区域 {NativeNumber(position.Area)}",
            position.Name ?? (position.Room is null ? "未确认" : $"地点 {NativeNumber(position.Room)}"),
            $"第 {NativeNumber(position.Day)} 日 · 时刻读数 {NativeNumber(position.Time)}",
            $"已显示人物：{observed.People.Length}", exits,
            Marker(position.Area, position.Room, null), NativeGeometry: true, Plot: plot,
            Current: position.Area is { } currentArea && position.Room is { } currentRoom
                ? new MapPlace(NativeNumber(currentArea), currentRoom) : null,
            PeopleLinks: links, OtherPeople: roster.People.Count - links.Length);
        trace?.Mark("model");
        if (_worldAtlas is null || _observedSession != frame.SessionId || _lastObservedMap is not { } last ||
            last.Region != view.Region || last.Location != view.Location || last.Current != view.Current ||
            last.Origin != view.Origin ||
            !NativeAtlasPlot.Same(last.Plot, view.Plot) || !last.Exits.SequenceEqual(exits))
        {
            if (_worldAtlas is { } oldAtlas)
            {
                // A rebuilt list can reuse the same choice index for a
                // different route. Hand keyboard focus to stable map chrome,
                // never to an uninspected replacement row.
                if (_worldPage == WorldPage.Atlas &&
                    oldAtlas.IsVisibleInTree() && _worldHeading.IsVisibleInTree() &&
                    GetViewport().GuiGetFocusOwner() is { } owner && oldAtlas.IsAncestorOf(owner))
                    _worldHeading.GrabFocus();
                WorldPages.RemoveChild(oldAtlas);
                oldAtlas.QueueFree();
            }
            trace?.Mark("retire");
            _worldAtlas = new NextRegionMap { Name = "WorldAtlas", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill, Visible = _worldPage == WorldPage.Atlas };
            WorldPages.AddChild(_worldAtlas);
            trace?.Mark("mount");
            _worldAtlas.SetAccent(ChosenAccent);
            _worldAtlas.Build(view, trace == null ? null : trace.Part);
            trace?.Mark("build");
            _worldAtlas.CandidateSelected += SelectObservedExit;
            var atlas = _worldAtlas;
            atlas.PersonFocusWithdrawn += () => _worldHeading.GrabFocus();
            atlas.PersonRequested += (id, entry) => OpenAtlasPerson(atlas, id, entry);
            atlas.ReturnToGameRequested += entry =>
            {
                if (!ReferenceEquals(atlas, _worldAtlas) || _worldPage != WorldPage.Atlas ||
                    !entry.IsVisibleInTree() || entry.Disabled ||
                    _shown is not { Ended: false, RequestId: >= 0,
                        Region: { Status: "observed", Current: not null } } shown ||
                    NextBridge.Latest is not { Ended: false, Error: null } live || !SameRouteWait(KeyOf(shown), live))
                    return;
                GoToWorld(WorldPage.Reading, true);
            };
            _observedSession = frame.SessionId;
        }
        else
        {
            // Clock and roster-only updates do not rebuild interactive atlas
            // nodes. ObserveMovementWorld still clears any expired decision.
            _worldAtlas.UpdateObservedContext(view);
        }
        _lastObservedMap = view;
        if (_worldPage != WorldPage.People)
        {
            _worldRoster?.SyncIdentities(frame.SessionId, roster);
            ShareExplorationBackdrop(_localBackdrop.Texture);
            return;
        }
        if (_worldRoster is null)
        {
            _worldRoster = new NextPeoplePanel { Name = "WorldPeopleView", PortraitAssets = _originalPortraitAssets,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill, Visible = _worldPage == WorldPage.People };
            WorldPages.AddChild(_worldRoster);
            _worldRoster.Build();
            _worldRoster.SetAccent(ChosenAccent);
            _worldRoster.SetReducedMotion(ReduceMotion);
            _worldRoster.InspectionChanged += UpdateTargetAction;
            BuildOtherNativeOptions(_worldRoster);
        }
        var target = observed.People.Where(p => p.IsTarget).Take(2).ToArray() is [var uniqueTarget]
            ? uniqueTarget.Id : null;
        _worldRoster.Present(frame.SessionId, roster, target, OriginalW1PortraitActor(frame, observed));
        ShareExplorationBackdrop(_localBackdrop.Texture);
    }

    private static PersonRelationships? ProjectObservedRelationships(RegionPerson person)
    {
        // Consume only H04's explicitly sourced fields for this inspected
        // person. No symmetry, scale, guessed defaults, or target fallback.
        long? Observed(long slot, string unit)
        {
            var values = person.Fields.Where(f => f.Variable == "CFLAG" && f.Unit == unit &&
                f.Indices.Length == 2 && f.Indices[0] == person.Index && f.Indices[1] == slot &&
                f.Unknown is null && !string.IsNullOrEmpty(f.Source.Revision) &&
                (f.Source.Function == "INFO_TARGET_SITUATION" || slot == 2 && f.Source.Function == "TARGET_CHANGE"))
                .Take(2).ToArray();
            return values is [{ Value: var value }] ? value switch
            {
                long number => number,
                JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetInt64(out long number) => number,
                _ => null
            } : null;
        }
        var affection = Observed(2, "native-affection-unit");
        var trust = Observed(4, "native-trust-unit");
        return affection is null && trust is null ? null : new(affection, trust);
    }

    private static bool HasObservedExitChoice(NativeFrame frame, RegionCandidate candidate)
    {
        if (candidate is not { Kind: "exit", Unambiguous: true, ChoiceIndex: >= 0 } ||
            candidate.ChoiceIndex >= frame.Choices.Length || frame.DecisionId is not { } decision ||
            !NativeDecision.Allows(frame, decision, candidate.Value) ||
            frame.Choices.Count(c => c.Value == candidate.Value) != 1 ||
            ((candidate.Area is null || candidate.Room is null) && DisplayObservedOption(candidate.Label, candidate.Value) is null))
            return false;
        var choice = frame.Choices[candidate.ChoiceIndex];
        return choice.Value == candidate.Value && choice.Label == candidate.Label &&
            NativeRegion.Resolve(choice.Source) == candidate.Source;
    }

    // The journal and the owner can observe the same timed redraw in either
    // order. Never carry an inspection across a load or content replacement.
    private static bool SameRouteWait(PresentationWaitKey before, NativeFrame live)
    {
        var now = KeyOf(live);
        return before == now || live is { FunctionName: "COM400", TimeoutMs: > 0 } &&
            before.SameDecision(now) && now.Request > before.Request && now.Revision > before.Revision;
    }

    private static bool MatchesExit(ExitIntent intent, NativeFrame frame) =>
        frame is { Ended: false, Error: null, RequestId: >= 0,
            Region: { Status: "observed", Current: { } current } region } &&
        SameRouteWait(intent.Wait, frame) && current.Area == intent.Origin.Area &&
        current.Room == intent.Origin.Room && region.Candidates.Contains(intent.Candidate) &&
        HasObservedExitChoice(frame, intent.Candidate);

    private void SelectObservedExit(string? id)
    {
        _routePress = null;
        _exitIntent = null;
        if (_shown is { DecisionId: not null, Region: { Status: "observed", Current: { } place } data } frame &&
            data.Candidates.FirstOrDefault(c => $"native_{c.ChoiceIndex}" == id && c.Kind == "exit") is { } candidate &&
            HasObservedExitChoice(frame, candidate) &&
            candidate.Availability is "not-evaluated" or "gate-accepted-at-sample")
            _exitIntent = new(KeyOf(frame), place, candidate);
        UpdateDepartureControl();
    }

    private bool CancelObservedExit()
    {
        if (_originalWorld || _worldPage != WorldPage.Atlas || _exitIntent is not { } inspected ||
            ReadingHistory || EditingPalette || _transitioning || _closing)
            return false;

        ClearExitInspection();
        UpdateDepartureControl();
        // A timer redraw can preserve the same decision; a changed menu may
        // reuse a list index, so do not restore focus by index alone.
        if (NextBridge.Latest is { } live && MatchesExit(inspected, live) &&
            _worldAtlas?.FocusExitRow($"native_{inspected.Candidate.ChoiceIndex}") == true)
            return true;
        _worldHeading.GrabFocus();
        return true;
    }

    private void ClearExitInspection()
    {
        _routePress = null;
        _exitIntent = null;
        if (!_originalWorld) _worldAtlas?.ClearSelection();
    }

    private void UpdateDepartureControl()
    {
        bool selected = !_originalWorld && _worldPage == WorldPage.Atlas && _exitIntent is not null;
        // The toolbar is outside the atlas subtree. A withdrawn route can
        // remove its focused controls even when no map rows were rebuilt.
        if (!selected && !_privacy && _worldPage == WorldPage.Atlas &&
            (_depart.HasFocus() || _cancelDeparture.HasFocus()) && _worldHeading.IsVisibleInTree())
            _worldHeading.GrabFocus();
        _departureStatus.Visible = selected;
        _cancelDeparture.Visible = selected;
        _depart.Visible = selected;
        _depart.Disabled = !selected || _exitIntent?.Decision == _submittedExit;
        if (selected)
        {
            var candidate = _exitIntent!.Candidate;
            var location = candidate.Area is null || candidate.Room is null ? " · 未标到地图" : "";
            string label = DisplayObservedOption(candidate.Label, candidate.Value) ?? "地图标记对应路线";
            _departureStatus.Text = $"{label}{location} · 通行与消耗以实际结果为准";
            _depart.Text = _exitIntent.Rejected ? "未送达，再次确认" : "确认出发";
        }
    }

    private void ConfirmObservedExit()
    {
        if (PresentationOwnsInput || _worldSubmission is not null || _worldPage != WorldPage.Atlas ||
            _exitIntent is not { } intent || _submittedExit == intent.Decision ||
            ReadingHistory || EditingPalette || _transitioning || _closing) return;

        var latest = NextBridge.Latest;
        if (latest is not { Region: { } data } || !MatchesExit(intent, latest))
        {
            ClearExitInspection();
            UpdateDepartureControl();
            _worldStatus.Text = "未能出发，请重新查看当前路线。";
            _worldHeading.GrabFocus();
            return;
        }

        if (!DispatchChoice(latest, intent.Decision, intent.Candidate.Value))
        {
            // A rejected enqueue never authorizes replay on a timed refresh.
            if (NextBridge.Latest is { } live && MatchesExit(intent, live))
                _exitIntent = intent with { Wait = KeyOf(live), Rejected = true };
            else
                ClearExitInspection();
            UpdateDepartureControl();
            if (_exitIntent is not null) _depart.GrabFocus();
            else _worldStatus.Text = "未能出发，请重新查看当前路线。";
            return;
        }

        // Queueing is transport only. Preserve the native wait and use
        // observations, not the requested destination, for later display.
        _submittedExit = intent.Decision;
        _recentExitSubmission = new(latest.SessionId, latest.RequestId, latest.Revision,
            intent.Decision, intent.Origin, intent.Candidate, ObservedExitPlace(data, intent.Candidate));
        ClearExitInspection();
        _worldSubmission = (latest, intent.Candidate.Value);
        _submittedRevision = latest.Revision;
        UpdateDepartureControl();
        _worldStatus.Text = "正在处理出发请求…";
        _worldHeading.GrabFocus();
    }
}
