#nullable enable
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestReadingToolOrderAsync(NativeFrame waiting)
    {
        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        var readingTools = _historyOpen.GetParent<HBoxContainer>();
        var utilities = _inlineToggle.GetParent<HBoxContainer>();
        int first = MediaEnabled ? 1 : 0;
        AssertNative(readingTools.GetParent() == _sceneToolbar && readingTools.GetChildCount() == first + 2 &&
            (!MediaEnabled || readingTools.GetChild(0).Name == "MediaOpen") &&
            readingTools.GetChild(first) == _historyOpen && readingTools.GetChild(first + 1) == _themeOpen &&
            utilities.GetParent() == _sceneToolbar && utilities.GetChildCount() == 3 &&
            utilities.GetChild(0) == _inlineToggle && !_inlineToggle.IsVisibleInTree() &&
            utilities.GetChild(1) == _privacyKey && utilities.GetChild(2) == _systemKey && _authorKey.Visible,
            "Modern reading tools should not expose a native presentation switch.");
        AssertNative(_themeDrawer.FindChild("ReadingSize", true, false) is Button { Text: "大字", ToggleMode: true } &&
            _themeDrawer.FindChild("PaletteReadingLayout", true, false) == _readingSize && _readingSize.Text == "排版",
            "Reading size and layout must be available in Appearance.");
        _historyOpen.GrabFocus();
        AssertNative(_historyOpen.HasFocus(), "History was not focusable on the compact toolbar.");
        async Task Tab()
        {
            using var down = new InputEventKey { Keycode = Key.Tab, Pressed = true };
            using var up = new InputEventKey { Keycode = Key.Tab, Pressed = false };
            GetWindow().PushInput(down, true);
            GetWindow().PushInput(up, true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        await Tab();
        AssertNative(_themeOpen.HasFocus(), "Appearance was not accessible after History.");
        await Tab();
        AssertNative(GetWindow().GuiGetFocusOwner() == utilities.GetChild(1) && readingTools != utilities,
            "Tab did not skip the native-return button while in modern reading.");
        var reading = readingTools.GetGlobalRect();
        var tools = utilities.GetGlobalRect();
        var host = _toolbarShell.GetGlobalRect().Grow(1);
        AssertNative(reading.End.X < tools.Position.X && host.Encloses(reading) && host.Encloses(tools) &&
            NextBridge.Latest?.SessionId == waiting.SessionId && NextBridge.Latest?.RequestId == waiting.RequestId &&
            NextBridge.Latest?.Receipt == waiting.Receipt,
            "Toolbar groups overlapped, escaped their host, or consumed a VM decision.");
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        GD.Print("ERATW_READING_TOOLBAR:PASS order=true compact=true sameVM=true");
    }
}
