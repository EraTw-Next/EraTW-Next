#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // Geometry/ownership probe only. No N01 identity, fake input authority, or command submission.
    // Called in ui_probe after Escape from the real neutral OTHERREGIONS wait.
    private async Task TestMountedMapAsync(NativeFrame cross)
    {
        var ui = _scroll!;
        var shown = _shown!;
        AssertNative(ScrollReady() && ReferenceEquals(_boundScroll, shown) && shown.SameInput(cross) &&
            !_overlays.BlocksFloating && !MapNavigationOpen && cross.FunctionName == "OTHERREGIONS" &&
            NextBridge.Latest!.SameInput(cross), "Expected a live, unconsumed OTHERREGIONS scroll.");
        var receipt = NextBridge.Latest!.Receipt;
        var travel = UiControl<Button>(ui, "BetaAllActions");
        var local = NeutralMapFrame();
        local = local with { Region = local.Region! with { ProfileId = "neutral-scroll-probe" } };
        AssertNative(PreferMapPanel(local, true) && PreferMapPanel(shown, TravelReady(shown)) &&
            !ui.AtlasPanel.Visible && travel.IsVisibleInTree() && travel.HasFocus(),
            "The navigation projection lost its visible scroll entry.");
        PhysicalClick(travel);
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Map && !ui.AtlasPanel.Visible &&
            UiControl<Button>(_mapNavigation, "MapDestination_0").HasFocus(),
            "The cross-region panel did not own the first destination.");
        TapShortcut(Key.Escape);
        await WaitForLayout(5);
        AssertNative(!MapNavigationOpen && !_overlays.BlocksFloating && !ui.AtlasPanel.Visible &&
            travel.HasFocus(), "Escape left a layer, reopened the map or failed to return focus.");

        // Render the read-only fallback against the same bound scroll and live wait.
        BindTravelSurface(ui, shown, false);
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Menu && ui.AtlasPanel.IsVisibleInTree() &&
            !MapNavigationOpen && FocusOwner is { } key && ui.AtlasPanel.IsAncestorOf(key) &&
            !ui.AtlasPanel.FindChildren("*", "Button", true, false).OfType<Button>()
                .Any(b => b.IsVisibleInTree() && !b.Disabled && b.HasMeta("native_value")),
            "The read-only atlas lost focus or exposed a travel command.");
        TapShortcut(Key.Escape);
        await WaitForLayout(5);
        AssertNative(!ui.AtlasPanel.Visible && !MapNavigationOpen && !_overlays.BlocksFloating &&
            travel.HasFocus() && ReferenceEquals(_shown, shown) && ReferenceEquals(_boundScroll, shown) &&
            NextBridge.Latest!.SameInput(cross) && NextBridge.Latest.Receipt == receipt &&
            _submittedRevision != cross.Revision,
            "Projection consumed a live wait or reopened a dismissed atlas.");
        GD.Print("ERATW_SCROLL_MAP_PROJECTION:PASS neutral=true mountedN01=false " +
            "realScrollView=true preferred=COM400,OTHERREGIONS fallback=true focus=true " +
            "reopened=false sameWait=true");
    }
}
