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
        var compatibility = _viewToggle.GetParent<HBoxContainer>();
        int first = MediaEnabled ? 1 : 0;
        AssertNative(readingTools.GetParent() == _sceneToolbar && readingTools.GetChildCount() == first + 2 &&
            (!MediaEnabled || readingTools.GetChild(0).Name == "MediaOpen") &&
            readingTools.GetChild(first) == _historyOpen && readingTools.GetChild(first + 1) == _themeOpen &&
            compatibility.GetParent() == _sceneToolbar && compatibility.GetChildCount() == 3 &&
            compatibility.GetChild(0) == _inlineToggle && compatibility.GetChild(1) == _viewToggle &&
            compatibility.GetChild(2) is Button { Text: "诊断" },
            "Reading and compatibility tools do not match the modern toolbar.");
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
        AssertNative(_themeOpen.HasFocus(), "Appearance was not grouped before the compatibility switches.");
        await Tab();
        AssertNative(_inlineToggle.HasFocus(), "Inline native was no longer accessible after the reading tools.");
        await Tab();
        AssertNative(_viewToggle.HasFocus(), "Full native was no longer accessible from the compatibility group.");
        await Tab();
        AssertNative(GetWindow().GuiGetFocusOwner() == compatibility.GetChild(2) && readingTools != compatibility,
            "Diagnostics and focused compatibility controls were not separated from reading controls.");
        var reading = readingTools.GetGlobalRect();
        var compat = compatibility.GetGlobalRect();
        var host = _toolbarShell.GetGlobalRect().Grow(1);
        AssertNative(reading.End.X < compat.Position.X && host.Encloses(reading) && host.Encloses(compat) &&
            NextBridge.Latest?.SessionId == waiting.SessionId && NextBridge.Latest?.RequestId == waiting.RequestId &&
            NextBridge.Latest?.Receipt == waiting.Receipt,
            "Toolbar groups overlapped, escaped their host, or consumed a VM decision.");
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        GD.Print("ERATW_READING_TOOLBAR:PASS order=true compact=true sameVM=true");
    }
}
