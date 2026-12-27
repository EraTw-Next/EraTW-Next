#nullable enable
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestSettingsControllerAsync(NativeFrame waiting)
    {
        async Task Cancel()
        {
            foreach (bool down in new[] { true, false })
            {
                using var input = new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = down };
                GetViewport().PushInput(input, true);
            }
            await WaitForLayout(3);
        }

        var original = _preferences.Current;
        var directory = UiControl<Button>(_drawer, "SettingsDirectory");
        directory.GrabFocus();
        PushEnter();
        await WaitForLayout(3);
        AssertNative(directory.ButtonPressed, "Controller test did not open settings directory");
        TogglePrivacy(true);
        await Cancel();
        AssertNative(_privacy && directory.ButtonPressed, "Concealed cancel dismissed the directory");
        TogglePrivacy(false);
        await WaitForLayout(2);
        await Cancel();
        AssertNative(!directory.ButtonPressed && _overlays.Top == UiLayer.Settings &&
            FocusOwner is { } focus && _drawer.IsAncestorOf(focus), "Controller skipped directory return");

        var reset = UiControl<Button>(_drawer, "SettingsReset");
        reset.GrabFocus();
        PushEnter();
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Confirmation, "Missing reset review for controller");
        TogglePrivacy(true);
        await Cancel();
        AssertNative(_privacy && _overlays.Top == UiLayer.Confirmation, "Concealed cancel dismissed review");
        TogglePrivacy(false);
        await WaitForLayout(2);
        await Cancel();
        AssertNative(_overlays.Top == UiLayer.Settings && reset.HasFocus() && _preferences.Current == original,
            "Controller changed settings or lost reset focus");
        await Cancel();
        AssertNative(!DrawerOpen && !SheetOpen && NextBridge.Latest?.SameInput(waiting) == true &&
            NextBridge.Latest?.Receipt == waiting.Receipt && _preferences.Current == original,
            "Controller settings return consumed a wait or applied reset");
        GD.Print("ERATW_CONTROLLER_SETTINGS:PASS directory=true reset=true privacy=true sameWait=true");
    }

    private async Task TestControllerPanelReturnAsync(NativeFrame waiting)
    {
        async Task CancelFromController()
        {
            using var down = new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true };
            using var up = new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false };
            GetWindow().PushInput(down, true);
            GetWindow().PushInput(up, true);
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        _historyOpen.GrabFocus();
        PushEnter();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(ReadingHistory, "History did not open before the controller check.");
        await CancelFromController();
        AssertNative(!ReadingHistory && _historyOpen.HasFocus(),
            "Mapped controller cancel did not close History and restore its opener.");
        _themeOpen.GrabFocus();
        PushEnter();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(EditingPalette, "Appearance did not open before the controller check.");
        var previous = _appliedPalette;
        (previous == WarmPaper ? _themeNight : _themePaper).GrabFocus();
        PushEnter();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(CurrentPalette != previous, "The neutral test did not preview an alternate theme.");
        await CancelFromController();
        AssertNative(!EditingPalette && _themeOpen.HasFocus() && CurrentPalette == previous &&
            NextBridge.Latest?.SessionId == waiting.SessionId && NextBridge.Latest?.RequestId == waiting.RequestId &&
            NextBridge.Latest?.Receipt == waiting.Receipt,
            "Controller cancel applied the appearance draft, lost opener focus, or consumed native input.");
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        GD.Print("ERATW_CONTROLLER_RETURN:PASS history=true appearance=true sameVM=true");
    }
}
