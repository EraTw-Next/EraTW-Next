#nullable enable
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // Geometry/ownership probe only. No N01 identity, fake input authority, or command submission.
    // Called in ui_probe after Escape from the real neutral OTHERREGIONS wait.
    private async Task TestMountedMapAsync(NativeFrame cross)
    {
        AssertNative(_scroll == null && _boundScroll == null && !_overlays.BlocksFloating &&
            !MapNavigationOpen && cross.FunctionName == "OTHERREGIONS" &&
            !cross.TrialScrollInput && NextBridge.Latest!.SameInput(cross),
            "The isolated scroll probe needs a neutral, unconsumed OTHERREGIONS input.");
        var shown = _shown;
        var receipt = NextBridge.Latest!.Receipt;
        var focus = FocusOwner;
        var ui = new ScrollView { Name = "NeutralTravelScroll", Visible = false };
        AddChild(ui);
        try
        {
            // Refresh uses the owner's typography helper. Borrow its UI reference only
            // during synchronous painting, never across a frame or input dispatch.
            void Paint(NativeFrame frame, bool ready)
            {
                _scroll = ui;
                try
                {
                    ui.Present(frame, true, "", "");
                    BindTravelSurface(ui, frame, ready);
                }
                finally { _scroll = null; }
            }
            ui.Build(this, null);
            ui.Scale = Vector2.One * Math.Min(Size.X / 1920f, Size.Y / 1080f);
            var local = NeutralMapFrame();
            local = local with { Region = local.Region! with { ProfileId = "neutral-scroll-probe" } };
            Paint(local, true);
            ui.Show();
            ui.FocusWait();
            AssertNative(!ui.AtlasPanel.Visible && !_overlays.BlocksFloating &&
                UiControl<Button>(ui, "BetaAllActions").IsVisibleInTree(),
                "COM400 acquired a competing legacy atlas or lost the map entry.");

            Paint(cross, true);
            AssertNative(!ui.AtlasPanel.Visible && !_overlays.BlocksFloating && OpenMapNavigation(ui),
                "OTHERREGIONS acquired a competing legacy atlas.");
            await WaitForLayout(3);
            AssertNative(_overlays.Top == UiLayer.Map && !ui.AtlasPanel.Visible &&
                UiControl<Button>(_mapNavigation, "MapDestination_0").HasFocus(),
                "The cross-region panel did not own the first destination.");
            TapShortcut(Key.Escape);
            await WaitForLayout(5);
            AssertNative(!MapNavigationOpen && !_overlays.BlocksFloating && !ui.AtlasPanel.Visible &&
                ui.HasFocus(), "Escape left a layer, reopened the map or failed to return focus.");

            // Explicitly exercise the ready=false production fallback. Do not send an atlas choice.
            Paint(local, false);
            await WaitForLayout(3);
            AssertNative(_overlays.Top == UiLayer.Menu && ui.AtlasPanel.IsVisibleInTree() &&
                !MapNavigationOpen && FocusOwner is { } key && ui.AtlasPanel.IsAncestorOf(key),
                "The read-only atlas fallback lost focus or was overlaid by a second map.");
            TapShortcut(Key.Escape);
            await WaitForLayout(5);
            AssertNative(!ui.AtlasPanel.Visible && !MapNavigationOpen && !_overlays.BlocksFloating &&
                ReferenceEquals(_shown, shown) && NextBridge.Latest!.SameInput(cross) &&
                NextBridge.Latest.Receipt == receipt && _submittedRevision != cross.Revision,
                "Projection consumed a live wait or reopened a dismissed atlas.");
            GD.Print("ERATW_SCROLL_MAP_PROJECTION:PASS neutral=true mountedN01=false " +
                "realScrollView=true preferred=COM400,OTHERREGIONS fallback=true focus=true " +
                "reopened=false sameWait=true");
        }
        finally
        {
            if (MapNavigationOpen) CloseMapNavigation();
            if (_overlays.Top == UiLayer.Menu) ui.CloseOverlay();
            ui.Hide();
            ui.QueueFree();
            if (focus != null) ReturnFocus(focus);
        }
    }
}
