#nullable enable
using Godot;
using EraTW.Next.GEmuera;
using System;
using System.Linq;

public partial class NextWorkbench
{
    private string? _closeDuringBuild;
    private bool _testBuildTheme;
    private int _selectedBuildTheme = -1;
    private void ConfigureBuildProbes()
    {
        const string prefix = "--next-close-during-build=";
        var args = OS.GetCmdlineUserArgs();
        if (DisplayServer.GetName() != "headless" || !args.Contains("--next-modern-entry-test")) return;
        _closeDuringBuild = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
        _testBuildTheme = args.Contains("--next-check-boot-theme");
    }

    private void SelectThemeDuringBuild()
    {
        var bridge = new BackendSettingsBridge();
        RegisterReadingControls(bridge);
        var item = bridge.Items.Single(x => x.Id == "ScrollTheme");
        _selectedBuildTheme = ScrollView.DrawerTheme(null) == 0 ? 1 : 0;
        AssertNative(_scroll == null && bridge.Select(item, _selectedBuildTheme) &&
            ScrollView.DrawerTheme(null) == _selectedBuildTheme, "Launch theme change failed during build.");
    }

    private static bool ForbiddenSurface(Node node) => node is EmueraContent or FirstWindow or NextNativeSurface;

    private void AssertModernTree()
    {
        var nodes = GetTree().Root.FindChildren("*", "", true, false);
        Node? offender = null;
        int scrolls = 0;
        foreach (var node in nodes)
        {
            if (ForbiddenSurface(node)) offender ??= node;
            if (node is ScrollView) ++scrolls;
        }
        AssertNative(offender == null && _scroll != null && _modernSlots.Play.IsAncestorOf(_scroll) &&
            scrolls == 1, $"Forbidden or missing surface: {offender?.GetPath()}");
    }

    private async System.Threading.Tasks.Task CheckOverwriteGesturesAsync(NativeFrame frame)
    {
        int commits = 0;
        _saveCheckpoint.GrabFocus();
        var stale = frame with { Revision = frame.Revision - 1 };
        int slot = (int)_checkpointSlot.Value;
        var saveCenter = _saveCheckpoint.GetGlobalRect().GetCenter();
        ReadingPointer(saveCenter, true);
        AssertNative(_checkpointPress?.Button == _saveCheckpoint, "Save did not capture its initial wait");
        _checkpointSlot.Value = slot == 1 ? 2 : 1;
        ReadingPointer(saveCenter, false);
        AssertNative(_checkpointAction == null && !_confirm.Visible, "Held save wrote a different slot");
        _checkpointSlot.Value = slot;
        ReadingPointer(saveCenter, true);
        _checkpointPress = (_saveCheckpoint, stale, slot);
        ReadingPointer(saveCenter, false);
        AssertNative(_checkpointAction == null && !_confirm.Visible && _checkpointPress == null &&
            _checkpointStatus.Text.StartsWith("未保存", StringComparison.Ordinal), "Held save crossed a native redraw");
        ReadingPointer(saveCenter, true);
        foreach (var position in new[] { Vector2.Zero, saveCenter })
        {
            using var drag = new InputEventMouseMotion { Position = position, GlobalPosition = position,
                ButtonMask = MouseButtonMask.Left };
            GetViewport().PushInput(drag, true);
        }
        ReadingPointer(saveCenter, false);
        AssertNative(_checkpointAction == null && !_confirm.Visible && _checkpointPress == null,
            "A drag back onto an empty slot saved without a new press");
        _checkpointStatus.Text = "已保存。";
        ConfirmCheckpoint("手动槽 01", false, false, () =>
        {
            if (CheckpointStillCurrent(stale, _saveCheckpoint, slot, false)) ++commits;
        });
        await WaitForLayout(4);
        AssertNative(_checkpointStatus.Text.Length == 0, "Overwrite retained a previous success.");
        PressW1Button(UiControl<Button>(_confirm, "ConfirmAction"));
        AssertNative(commits == 0 && !_confirm.Visible && _saveCheckpoint.HasFocus() &&
            _checkpointStatus.Text.StartsWith("未保存", StringComparison.Ordinal),
            "Stale overwrite was accepted or did not explain the refusal.");
        ConfirmCheckpoint("手动槽 01", false, false, () => ++commits);
        await WaitForLayout(4);
        var ok = UiControl<Button>(_confirm, "ConfirmAction");
        AssertNative(UiControl<Button>(_confirm, "SheetBack").HasFocus() && W1InView(ok),
            "Overwrite did not start on cancel.");
        var point = ok.GetGlobalRect().GetCenter();
        ReadingPointer(point, true);
        foreach (var position in new[] { Vector2.Zero, point })
        {
            using var drag = new InputEventMouseMotion { Position = position, GlobalPosition = position,
                ButtonMask = MouseButtonMask.Left };
            GetViewport().PushInput(drag, true);
        }
        ReadingPointer(point, false);
        AssertNative(_confirm.Visible && commits == 0, "Returning drag confirmed overwrite.");
        ReadingPointer(point, true);
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(_privacy && !ok.IsVisibleInTree(), "Privacy exposed checkpoint confirmation.");
        TapShortcut(Key.F10);
        await WaitForLayout();
        ReadingPointer(point, false);
        AssertNative(_confirm.Visible && commits == 0, "Interrupted overwrite committed after privacy.");
        await CancelFromController();
        AssertNative(!_confirm.Visible && _checkpointPanel.Visible && _saveCheckpoint.HasFocus() &&
            _overlays.Top == UiLayer.Secondary && commits == 0, "Cancel lost the checkpoint gallery.");
        ConfirmCheckpoint("手动槽 01", false, false, () => ++commits);
        await WaitForLayout();
        PressW1Button(UiControl<Button>(_confirm, "ConfirmAction"));
        AssertNative(commits == 1 && !_confirm.Visible && _saveCheckpoint.HasFocus(),
            "Fresh confirmation did not complete exactly once.");
        ConfirmCheckpoint("手动槽 01", false, false, () => ++commits);
        await WaitForLayout(4);
        TapShortcut(Key.F10);
        _checkpointSlot.Value = -1;
        RenderCheckpointPanel();
        await WaitForLayout();
        AssertNative(_privacy && _saveCheckpoint.Disabled, "Concealed gallery still allowed an empty selection");
        TapShortcut(Key.F10);
        await WaitForLayout();
        await CancelFromController();
        AssertNative(!_confirm.Visible && _checkpointPanel.Visible && _galleryClose.HasFocus() &&
            _overlays.Top == UiLayer.Secondary && commits == 1 && _checkpointAction == null,
            $"Invalidated gallery opener left focus on {FocusOwner?.Name}");
        _checkpointSlot.Value = slot;
        RenderCheckpointPanel();
    }

    private async System.Threading.Tasks.Task CheckCheckpointReturnAsync(NativeFrame frame)
    {
        var system = UiControl<Button>(_scroll!, "ScrollSystem");
        foreach (string method in new[] { "controller", "mouse", "escape" })
        {
            PressW1Button(system);
            await WaitForLayout();
            var saves = UiControl<Button>(_tools, "SystemSaves");
            TapShortcut(Key.Tab);
            TapShortcut(Key.Tab);
            await WaitForLayout(5);
            AssertNative(saves.HasFocus() && W1InView(saves),
                $"Cannot reach saves: focus={FocusOwner?.Name}, disabled={saves.Disabled}, bounds={saves.GetGlobalRect()}.");
            PushEnter();
            await WaitForLayout();
            AssertNative(_checkpointPanel.IsVisibleInTree() && _galleryClose.HasFocus(),
                $"Checkpoint gallery via {method}: focus={FocusOwner?.Name}, top={_overlays.Top}, open={_checkpointPanel.Visible}, visible={_checkpointPanel.IsVisibleInTree()}, close={_galleryClose.IsVisibleInTree()}, profile={HasCheckpointProfile}.");
            if (method == "mouse")
            {
                var normal = _manualSlots[0].GetThemeStylebox("normal");
                var pressed = _manualSlots[0].GetThemeStylebox("pressed");
                AssertNative(normal != pressed && _manualGrid.Theme != null &&
                    _manualSlots.All(tile => tile.GetThemeStylebox("normal") == normal &&
                        tile.GetThemeStylebox("pressed") == pressed && tile.GetThemeStylebox("hover_pressed") == pressed &&
                        tile.GetThemeColor("font_pressed_color") == _galleryHeading.GetThemeColor("font_color")),
                    "Checkpoint pages lost the shared selection style.");
                foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
                {
                    await ResizeReadingFixtureAsync(size);
                    AssertNative(W1InView(_gallerySurface) && W1InView(_galleryClose) && W1InView(_manualSlots[0]) &&
                        W1InView(_manualSlots[19]) && W1InView(_saveCheckpoint) && W1InView(_checkpointSlot),
                        $"Clipped checkpoint controls at {size}: panel={_gallerySurface.GetGlobalRect()}, " +
                        $"last={_manualSlots[19].GetGlobalRect()}, slot={_checkpointSlot.GetGlobalRect()}.");
                }
            }
            if (method == "controller")
            {
                await CheckOverwriteGesturesAsync(frame);
                await CancelFromController();
            }
            else if (method == "escape") TapShortcut(Key.Escape);
            else
            {
                var center = _galleryClose.GetGlobalRect().GetCenter();
                ReadingPointer(center, true);
                ReadingPointer(center, false);
            }
            await WaitForLayout();
            AssertNative(!_checkpointPanel.Visible && _overlays.Top == null && system.HasFocus() &&
                NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
                $"Checkpoint return via {method} lost opener or wait: focus={FocusOwner?.Name}, top={_overlays.Top}.");
        }
        GD.Print("ERATW_CHECKPOINT_RETURN:PASS controller=true mouse=true escape=true sameWait=true");
    }

    private async System.Threading.Tasks.Task CheckModernEntryAsync()
    {
        try
        {
            var frame = await WaitFor(f => f.RequestId >= 0);
            await WaitForPresentationAsync(frame);
            await WaitForLayout(8);
            AssertModernTree();
            AssertNative(_scroll!.IsVisibleInTree() && _scroll.Size == (Vector2)ModernCanvasSize &&
                _nativeMain.GetChildren().All(child => child is not Control) && _shown!.SameInput(frame),
                "Missing modern stage or changed first wait.");
            AssertNative(_nativeMain.GetNodeOrNull<ModernGameAudio>("GameAudio") != null, "Audio transport absent.");
            var current = EraTW.Next.GEmuera.NextBridge.Latest;
            AssertNative(current is { ScrollTargets: true, ValueEntry: not null } &&
                _shown!.TrialScrollInput && _shown.Choices.SequenceEqual(current.Choices) &&
                !System.Text.Json.JsonSerializer.Serialize(current).Contains("ScrollTargets", StringComparison.Ordinal),
                "The live ERB input witness is missing or leaked into the serialized contract.");
            if (_testBuildTheme)
            {
                var layout = ReadDrawerLayout();
                AssertNative(layout.Scroll && ScrollView.DrawerTheme(_scroll) == _selectedBuildTheme &&
                    ApplyDrawerLayout(layout with { Points = layout.Points == 21 ? 22 : 21 }) &&
                    ScrollView.DrawerTheme(null) == _selectedBuildTheme && NextBridge.Latest?.SameInput(frame) == true,
                    "Mount or font edit replaced the theme selected during startup.");
                GD.Print("ERATW_BOOT_THEME:PASS mounted=true persisted=true sameWait=true");
            }
            if (OS.GetCmdlineUserArgs().Contains("--next-content-checkpoints"))
                await CheckCheckpointReturnAsync(frame);
            GD.Print($"ERATW_MODERN_ENTRY:PASS root={SceneFilePath} stage={_scroll.Name} vm={frame.InputType} clip={_boot.OriginalPlaying}");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_MODERN_ENTRY:FAIL " + failure);
            await CloseAsync(1);
        }
    }
}
