#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // The local graph is an explicit neutral projection. The subsequent cross-region
    // click uses the live OTHERREGIONS wait, its real index and the original button value.
    private async Task TestMapUiAsync(string directory)
    {
        AssertNative(CapturePath == directory && _shown is { FunctionName: "UI_VISIT", Choices.Length: 8 },
            "Map test needs the neutral visit wait.");
        var before = _shown!;
        var local = NeutralMapFrame();
        var projection = ProjectMap(local)!;
        AssertNative(PreferMapPanel(local, true) && !PreferMapPanel(local, false) &&
            !PreferMapPanel(local with { FunctionName = "SKIP_MOVE" }, true) &&
            !PreferMapPanel(local with { FunctionName = "SET_MAINHOME" }, true) &&
            ProjectMap(local with { FunctionName = "SHOW_USERCOM" }) is null,
            "Chart fallback swallowed an unrelated or unbound action.");
        AssertNative(projection.Mode == MapMode.Local && projection.Nodes.Count(n => n.CanChoose) == 3 &&
            projection.Nodes.Count(n => n.Access == MapAccess.Denied && !n.CanChoose) == 1 &&
            projection.Nodes.Single(n => n.Access == MapAccess.Current).People?.Length == 2,
            "A local marker, denial, or visible actor was lost.");
        var openRegions = ScrollAnswerButtons(before)[0];
        openRegions.GrabFocus();
        AssertNative(OpenPanel(UiLayer.Map, CloseMapNavigation, openRegions), "Map overlay declined.");
        _mapFrame = before;
        _mapNavigation.Bind(projection);
        UpdateMapInput();
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            await UiShot($"map-local-{size.X}", UiLeaves(_mapNavigation));
        }
        await UiResize(UiSizes[0]);
        var people = (Button)_mapNavigation.FindChild("MapPeople", true, false);
        PhysicalClick(people);
        await WaitForLayout(3);
        AssertNative(people.ButtonPressed && UiLeaves(_mapNavigation).OfType<Label>().Any(l =>
            l.Name == "PeopleBadge" && l.Text.Contains("阿南")) &&
            !UiLeaves(_mapNavigation).Any(c => c.Name.ToString().StartsWith("MapDestination_")),
            "Presence filter kept empty destinations.");
        PhysicalClick(people);
        await WaitForLayout(3);
        var mod = ProjectMap(local with { Region = local.Region! with { ProfileId = "neutral-mod" } })!;
        AssertNative(mod.Mode == MapMode.List, "Custom map was treated as a standard geometry.");
        _mapNavigation.Bind(mod);
        await WaitForLayout(4);
        await UiShot("map-custom-list", UiLeaves(_mapNavigation));
        await TestMapFocusAsync(projection);
        PhysicalClick((Button)_mapNavigation.FindChild("MapClose", true, false));
        await WaitForLayout(3);
        AssertNative(!MapNavigationOpen && ReferenceEquals(_shown, before) && _submittedRevision != before.Revision,
            "Map preview consumed an unrelated wait.");
        AssertNative(openRegions.HasFocus() && ScrollReady(), "Preview did not return to the live scroll choice.");
        PhysicalClick(openRegions);
        var cross = await WaitFor(f => f.FunctionName == "OTHERREGIONS" && f.Choices.Length == 6);
        await WaitForPresentationAsync(cross);
        await WaitForLayout(4);
        GD.Print($"ERATW_MAP_TRACE mode=scroll active={MapNavigationOpen} locked={PresentationOwnsInput} title={cross.AtScriptedTitle} projected={ProjectMap(_shown!)?.Nodes.Length} input={cross.InputType} region={cross.Region?.Status} decision={cross.DecisionId != null} can={_playerCanSubmit} match={CurrentCommandWait() == KeyOf(cross)} top={_overlays.Top} source={cross.SourceFile} / {_shown!.Choices[0].Source} / {_shown.Choices[0].Label}");
        AssertNative(MapNavigationOpen, "No live cross-region projection.");
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            await UiShot($"map-regions-{size.X}", UiLeaves(_mapNavigation));
        }
        await UiResize(UiSizes[0]);
        var destination = (Button)_mapNavigation.FindChild("MapDestination_0", true, false);
        AssertNative(!destination.Disabled && destination.GetMeta("native_value").AsString() == "23" &&
            destination.GetNode<Label>("PlaceName").Text == "松林渡口" &&
            destination.GetNode<Label>("PlaceStatus").Text.Contains("18 分"), "Wrong original destination.");
        AssertNative(PreferMapPanel(cross, true) && destination.HasFocus(), "Map did not focus first enabled region");
        TapShortcut(Key.Escape);
        await WaitForLayout(5);
        AssertNative(!MapNavigationOpen && !_overlays.BlocksFloating && NextBridge.Latest!.SameInput(cross),
            "Dismissed map reopened, left an atlas behind or consumed its wait");
        var travel = UiControl<Button>(_scroll!, "BetaAllActions");
        AssertNative(travel.IsVisibleInTree() && travel.HasFocus(), "Map did not restore the scroll map shortcut");
        await TestMountedMapAsync(cross);
        await WaitForLayout(2);
        PhysicalClick(travel);
        await WaitForLayout(5);
        destination = UiControl<Button>(_mapNavigation, "MapDestination_0");
        PhysicalClick(destination);
        var arrived = await WaitFor(f => f.FunctionName == "OTHERREGIONS" &&
            f.RequestId != cross.RequestId && f.InputType is "EnterKey" or "AnyKey");
        await WaitForPresentationAsync(arrived);
        AssertNative(!MapNavigationOpen && Transcript(arrived).Contains("已选择 23"),
            "One cross-region click did not submit the original value.");
        GD.Print("ERATW_MAP:PASS projectedLocal=5 people=2 denied=1 customList=true liveOtherRegions=23");
    }

    private async Task TestMapFocusAsync(MapNavigationData original)
    {
        // Record a navigation signal on a projected (never submitted) wait.
        int count = 0;
        MapNode? chosen = null;
        void Observe(MapNavigationData _, MapNode node) { count++; chosen = node; }
        _mapNavigation.Navigate += Observe;
        try
        {
            _mapNavigation.Bind(original);
            await WaitForLayout(4);
            var first = UiControl<Button>(_mapNavigation, "MapDestination_0");
            var next = UiControl<Button>(_mapNavigation, "MapDestination_1");
            AssertNative(first.HasFocus(), "Map has no actionable default");
            TapShortcut(Key.Enter);
            await WaitForLayout(3);
            AssertNative(count == 1 && chosen?.Value == "22", "Enter did not choose the previewed first node");
            var pos = next.GetGlobalRect().GetCenter() * GetWindow().ContentScaleFactor;
            using var move = new InputEventMouseMotion { Position = pos, GlobalPosition = pos, Relative = Vector2.Right };
            GetViewport().PushInput(move, false);
            await WaitForLayout(2);
            AssertNative(next.HasFocus() && UiControl<Label>(_mapNavigation, "MapSelection").Text.StartsWith("山岚亭"),
                "Pointer preview did not transfer the keyboard target");
            TapShortcut(Key.Enter);
            await WaitForLayout(3);
            AssertNative(count == 2 && chosen?.Value == "65", "Mouse to keyboard submitted a hidden target");
            var rows = Enumerable.Range(0, 40).Select(i =>
                new MapNode("sample" + i, "候选地点 " + i, MapAccess.Offered, i, i.ToString())).ToArray();
            _mapNavigation.Bind(original with { Mode = MapMode.List, Nodes = rows });
            await WaitForLayout(4);
            first = UiControl<Button>(_mapNavigation, "MapDestination_0");
            var port = UiControl<ScrollContainer>(_mapNavigation, "MapViewport");
            first.EmitSignal(BaseButton.SignalName.ButtonDown);
            port.ScrollVertical = 440;
            await WaitForLayout(3);
            AssertNative(!ChoiceVisibility.Readable(port, first), "Map scroll fixture still fully visible");
            first.EmitSignal(BaseButton.SignalName.Pressed);
            AssertNative(count == 2, "Offscreen map release was accepted");
            GD.Print("ERATW_MAP_INPUT:PASS initial=22 hoverEnter=65 clipped=0");
        }
        finally { _mapNavigation.Navigate -= Observe; }
    }

    private static NativeFrame NeutralMapFrame()
    {
        var source = new NativeSource("test.erb", 10, "DRAW_MAP");
        var drawn = new RegionSource("test.erb", 10, "DRAW_MAP", "test");
        var cell = drawn with { Function = "GETMAP" };
        var gate = drawn with { Function = "CAN_MOVE" };
        var region = new NativeRegionFrame("observed", "n01-tw-a-4910", null,
            new(1, 153, "林间驿站", 1, 510), [],
            [new(1,153,"林间驿站",4,6,"53",cell), new(1,122,"渡口",4,0,"22",cell),
             new(1,165,"山岚亭",0,6,"65",cell), new(1,143,"石桥",4,12,"43",cell),
             new(1,199,"林场",8,6,"99",cell)],
            [new(1,153,122,null,"CAN_MOVE",3,gate), new(1,153,165,null,"CAN_MOVE",1,gate),
             new(1,153,143,null,"CAN_MOVE",3,gate),
             new(1,153,199,1,"MAP_CAN_MOVE",0,gate with { Function="MAP_CAN_MOVE" })],
            [new("a",0,"22","22","exit",1,122,null,true,"not-evaluated",drawn,null),
             new("b",1,"65","65","exit",1,165,null,true,"not-evaluated",drawn,null),
             new("c",2,"43","43","exit",1,143,null,true,"gate-accepted-at-sample",drawn,null),
             new("d",3,"99","99","exit",1,199,null,true,"gate-denied",drawn,null)],
            [new("p1",1,1,"阿南",true,[]), new("p2",2,2,"小路",false,[])], [], null, null)
            { MapMode="LOCAL", MapTitle="青岚乡" };
        return new NativeFrame(Guid.NewGuid(), 1, 1, "StrValue", 0, "test", [],
            [new("22","22"){ Source=source }, new("65","65"){ Source=source },
             new("43","43"){ Source=source }, new("99","99"){ Source=source }],
            false, "test.erb", 23, "COM400", DecisionId:"test") { Region=region };
    }
}
