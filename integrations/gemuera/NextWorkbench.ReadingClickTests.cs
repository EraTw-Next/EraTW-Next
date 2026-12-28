#nullable enable
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private void ReadingPointer(Vector2 point, bool down, MouseButton button = MouseButton.Left,
        bool ctrl = false, bool twice = false)
    {
        using var click = new InputEventMouseButton
        {
            Position = point, GlobalPosition = point, ButtonIndex = button, Pressed = down,
            ButtonMask = down && button == MouseButton.Left ? MouseButtonMask.Left : 0,
            CtrlPressed = ctrl, DoubleClick = twice, Factor = 1
        };
        GetViewport().PushInput(click, true);
    }

    private async Task TestReadingInterruptionsAsync(NativeFrame wait)
    {
        var profile = _preferences.Current;
        void SameWait(string gesture) =>
            AssertNative(NextBridge.Latest is { } next && next.SameInput(wait) && next.Receipt == wait.Receipt &&
                _submittedRevision != wait.Revision, $"Reading interruption submitted {gesture}");
        int cases = 0;
        foreach (string mode in new[] { "privacy", "restore", "solid", "settings", "blur", "right", "wheel",
            "zoom", "drag", "return", "selection", "double" })
        {
            _preferences.Update(profile with { PrivacyCurtain = mode == "solid", PrivacyKey = 10 }, persist: false);
            _transcript.Deselect();
            if (_tail.Visible) PhysicalClick(_tail);
            await WaitForLayout(3);
            _transcript.GrabFocus();
            var p = _transcript.GetGlobalRect().GetCenter();
            if (mode == "selection") _transcript.SelectAll();
            ReadingPointer(p, true, twice: mode == "double");
            await WaitForLayout(1);
            switch (mode)
            {
                case "privacy": TapShortcut(Key.F10); break;
                case "restore": case "solid": case "settings":
                    var key = mode == "settings" ? Key.F2 : Key.F10;
                    TapShortcut(key);
                    await WaitForLayout(2);
                    TapShortcut(key);
                    break;
                case "blur":
                    _shortcuts._Notification((int)NotificationApplicationFocusOut);
                    await WaitForLayout(2);
                    _shortcuts._Notification((int)NotificationApplicationFocusIn);
                    break;
                case "right": case "wheel": case "zoom":
                    var other = mode == "right" ? MouseButton.Right : MouseButton.WheelUp;
                    ReadingPointer(p, true, other, ctrl: mode == "zoom");
                    ReadingPointer(p, false, other, ctrl: mode == "zoom");
                    break;
                case "drag": case "return":
                    Vector2 drag = new(60, 24);
                    void Move(Vector2 by)
                    {
                        p += by;
                        using var motion = new InputEventMouseMotion { Position = p, GlobalPosition = p,
                            Relative = by, ButtonMask = MouseButtonMask.Left };
                        GetViewport().PushInput(motion, true);
                    }
                    Move(drag);
                    if (mode == "return") Move(-drag);
                    break;
            }
            await WaitForLayout(2);
            SameWait(mode + " down");
            ReadingPointer(p, false);
            await WaitForLayout(3);
            SameWait(mode + " up");
            if (_privacy) TapShortcut(Key.F10);
            if (mode == "zoom")
            {
                ReadingPointer(p, true, MouseButton.WheelDown, ctrl: true);
                ReadingPointer(p, false, MouseButton.WheelDown, ctrl: true);
            }
            cases++;
        }
        _preferences.Update(profile, persist: false);
        _transcript.Deselect();
        if (_tail.Visible) PhysicalClick(_tail);
        await WaitForLayout(5);
        SameWait("return to bottom");
        GD.Print($"ERATW_READING_INTERRUPTS:PASS cases={cases} submitted=0 sameWait=true");
    }

    private async Task<NativeFrame> AdvanceReadingTestAsync(NativeFrame previous, string expected, Key key)
    {
        _transcript.Deselect();
        if (_tail.Visible) PhysicalClick(_tail);
        await WaitForLayout(4);
        _transcript.GrabFocus();
        var p = _transcript.GetGlobalRect().GetCenter();
        using var hover = new InputEventMouseMotion { Position = p, GlobalPosition = p };
        GetViewport().PushInput(hover, true);
        ReadingPointer(p, true);
        await WaitForLayout(1);
        AssertNative(NextBridge.Latest?.SameInput(previous) == true, "Reading submitted on button down");
        if (key != Key.None) TapShortcut(key);
        else ReadingPointer(p, false);
        var next = await WaitFor(f => f.SessionId == previous.SessionId && f.RequestId >= 0 &&
            f.RequestId != previous.RequestId && Transcript(f).Contains(expected));
        await WaitForPresentationAsync(next);
        await WaitForLayout(5);
        if (key != Key.None) ReadingPointer(p, false);
        await WaitForLayout(8);
        if (key == Key.None)
            AssertNative(_tail.Following && !_tail.Visible, "A single click left selection autoscroll running");
        AssertNative(NextBridge.Latest is { } live && live.SameInput(next) && next.Receipt?.RequestId == previous.RequestId &&
            live.Receipt == next.Receipt && _submittedRevision != next.Revision, "A release crossed a wait boundary");
        return next;
    }
}
