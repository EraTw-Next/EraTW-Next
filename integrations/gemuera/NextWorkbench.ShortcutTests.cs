#nullable enable
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private void SendShortcut(Key code, bool down, bool ctrl = false, bool alt = false, bool echo = false)
    {
        using var key = new InputEventKey { Pressed = down, Keycode = code, CtrlPressed = ctrl, AltPressed = alt,
            Unicode = code is >= Key.Key0 and <= Key.Key9 ? (uint)code : 0, Echo = echo };
        GetViewport().PushInput(key, true);
    }

    private void TapShortcut(Key code, bool ctrl = false)
    {
        SendShortcut(code, true, ctrl);
        SendShortcut(code, false, ctrl);
    }

    private async Task WaitForLayout(int frames = 3)
    {
        for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task TestInterruptedPressAsync(NativeFrame frame)
    {
        var baseline = _preferences.Current;
        string draft = _input.Text;
        for (int repeat = 0; repeat < 10; repeat++)
        foreach (Key overlay in new[] { Key.F2, Key.F10, Key.F8 })
        {
            _preferences.Update(baseline with { PrivacyKey = overlay == Key.F8 ? 8 : 10,
                PrivacyCurtain = overlay == Key.F8 }, persist: false);
            foreach (Key code in new[] { Key.Enter, Key.KpEnter, Key.None })
            {
                _actionHeading.GrabFocus();
                TapShortcut(Key.Key1);
                await WaitForLayout(2);
                var target = _choiceButtons[0];
                var hit = target.GetGlobalRect().Intersection(_choiceScroll.GetGlobalRect()).GetCenter();
                void Activate(bool down)
                {
                    if (code != Key.None) { SendShortcut(code, down); return; }
                    using var mouse = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down,
                        Position = hit, GlobalPosition = hit, ButtonMask = down ? MouseButtonMask.Left : 0 };
                    GetViewport().PushInput(mouse, true);
                }
                Activate(true);
                AssertNative(_pressedChoices[0] != null, $"No active press at {code}/{overlay}");
                TapShortcut(overlay);
                Activate(false);
                TapShortcut(overlay);
                await WaitForLayout(2);
                var state = target.GetDrawMode();
                AssertNative(target.HasFocus() && !_privacy && !DrawerOpen &&
                    state is not (BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed) &&
                    _pressedChoices.All(p => p == null) && _input.Text == draft &&
                    NextBridge.Latest is { } end && end.SameInput(frame) && end.Receipt == frame.Receipt,
                    $"Stale press at {code}/{overlay} draw={state} focus={target.HasFocus()} pending={_pressedChoices[0] != null}");
                TapShortcut(Key.Escape);
            }
        }
        _preferences.Update(baseline);
        GD.Print("ERATW_INTERRUPTED:PASS keyboard=60 mouse=30 stale=0 sameWait=true");
    }

    private async Task TestChoiceFocusChangesAsync(NativeFrame wait)
    {
        void ShiftTab()
        {
            foreach (bool pressed in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = Key.Tab, ShiftPressed = true, Pressed = pressed };
                GetViewport().PushInput(key, true);
            }
        }

        var original = GetWindow().Size;
        // Keep an overflow on both pages even where a wide grid can otherwise
        // contain all fourteen rows of the final page.
        foreach (var size in new[] { new Vector2I(original.X, Math.Min(540, original.Y)), new Vector2I(640, 360) })
        {
            GetWindow().Size = size;
            await WaitForLayout(6);
            for (int cycle = 0; cycle < 10; cycle++)
            {
                _actionHeading.GrabFocus();
                TapShortcut(Key.Key1);
                if (cycle % 2 != 0) TapShortcut(Key.Key7);
                await WaitForLayout();
                AssertNative(_choiceOffset == cycle % 2 * ChoicePageSize, "Unexpected preview page");
                var point = _choiceScroll.GetGlobalRect().GetCenter();
                for (int i = 0; i < 21; i++)
                {
                    foreach (bool down in new[] { true, false })
                    {
                        using var wheel = new InputEventMouseButton { Position = point, GlobalPosition = point,
                            ButtonIndex = MouseButton.WheelDown, Pressed = down, Factor = 1 };
                        GetViewport().PushInput(wheel, true);
                    }
                    await WaitForLayout(1);
                }
                var target = _choiceButtons[0];
                AssertNative(target.HasFocus() && !target.GetGlobalRect().Intersects(_choiceScroll.GetGlobalRect()),
                    $"Expected a preview outside the viewport {size}, columns={_choices.Columns}, " +
                    $"row={target.GetGlobalRect()} view={_choiceScroll.GetGlobalRect()} focus={FocusOwner?.Name}");
                SendShortcut(Key.Enter, true);
                SendShortcut(Key.Enter, true, echo: true);
                SendShortcut(Key.Enter, false);
                await WaitForLayout();
                AssertNative(target.HasFocus() && _choiceScroll.GetGlobalRect().Grow(1).Encloses(target.GetGlobalRect()) &&
                    NextBridge.Latest?.SameInput(wait) == true && _submittedRevision != wait.Revision &&
                    _pressedChoices.All(p => p == null), "Accepted an invisible choice");
                // Keep the press down while the list moves out from under it.
                var held = cycle % 2 == 0 ? Key.Enter : Key.KpEnter;
                SendShortcut(held, true);
                AssertNative(_pressedChoices[0] != null, "Expected a live press before scrolling");
                _choiceScroll.ScrollVertical = (int)_choiceScroll.GetVScrollBar().MaxValue;
                await WaitForLayout();
                AssertNative(!target.GetGlobalRect().Intersects(_choiceScroll.GetGlobalRect()), "Still in view");
                SendShortcut(held, false);
                await WaitForLayout();
                AssertNative(NextBridge.Latest?.SameInput(wait) == true && _submittedRevision != wait.Revision &&
                    _pressedChoices.All(p => p == null), "Confirmed a choice that scrolled away during the press");
                _choiceScroll.ScrollVertical = (int)_choiceScroll.GetVScrollBar().MaxValue;
                await WaitForLayout();
                TapShortcut(Key.Space);
                await WaitForLayout();
                AssertNative(NextBridge.Latest?.SameInput(wait) == true && _submittedRevision != wait.Revision &&
                    _pressedChoices.All(p => p == null), "Space accepted an invisible choice");
                TapShortcut(Key.Escape);
            }
        }
        GetWindow().Size = original;
        await WaitForLayout(6);
        foreach (var code in new[] { Key.Key1, Key.Down })
        for (int cycle = 0; cycle < 10; cycle++)
        {
            _actionHeading.GrabFocus();
            await ReleaseInDialogAsync(code, wait);
            PhysicalClick(_transcript);
            await WaitForLayout(2);
            TapShortcut(code);
            AssertNative(_choiceButtons[0].HasFocus() && _hotkeys.PreviewIndex == 0 &&
                NextBridge.Latest?.SameInput(wait) == true, $"Lost first {code} after dialog {cycle}");
            TapShortcut(Key.Escape);
        }
        for (int i = 0; i < 12; ++i)
        {
            _actionHeading.GrabFocus();
            TapShortcut(Key.Key1);
            AssertNative(_choiceButtons[0].HasFocus(), "Need a fresh preview of choice 1");
            TapShortcut(Key.Tab);
            await WaitForLayout(1);
            AssertNative(_choiceButtons[1].HasFocus() && _hotkeys.Digits.Length == 0 && _hotkeys.PreviewIndex < 0,
                "Tab left the previous shortcut active");
            TapShortcut(Key.Key1);
            AssertNative(_choiceButtons[0].HasFocus() && _hotkeys.Digits == "1", "Stale prefix produced choice 11");
            TapShortcut(Key.Key0);
            ShiftTab();
            AssertNative(_choiceButtons[8].HasFocus() && _hotkeys.Digits.Length == 0, "Reverse Tab retained 10");
            TapShortcut(Key.Key1);
            _choiceButtons[1].GrabFocus();
            SendShortcut(Key.Enter, true);
            AssertNative(_pressedChoices[1]?.Value == wait.Choices[1].Value &&
                _pressedChoices[0] == null, "Focus changed but the new button could not accept Enter");
            TapShortcut(Key.F2);
            SendShortcut(Key.Enter, false);
            TapShortcut(Key.F2);
            await WaitForLayout(2);
            AssertNative(_pressedChoices.All(p => p == null) && NextBridge.Latest is { } latest &&
                latest.SameInput(wait) && latest.Receipt == wait.Receipt, "Interrupted confirmation changed wait");
        }
        GD.Print("ERATW_CHOICE_FOCUS:PASS tab=12 reverse=12 direct=12 hiddenChecks=20 heldScroll=20 space=20 hiddenSubmit=0 stalePrefixes=0 sameWait=true");
    }

    private async Task TestShortcutsAsync(NativeFrame current)
    {
        void Right(bool down)
        {
            Vector2 p = _transcript.GetGlobalRect().GetCenter();
            using var click = new InputEventMouseButton { Position = p, GlobalPosition = p, Pressed = down,
                ButtonIndex = MouseButton.Right, ButtonMask = down ? MouseButtonMask.Right : 0 };
            GetViewport().PushInput(click, true);
        }

        for (int i = 0; i < 20; i++)
        {
            string target = "FRONTEND_HOLD_" + i;
            current = i == 0 ? await Act(current, "draft", target) :
                await AdvanceReadingTestAsync(current, target, i % 2 == 1 ? Key.Enter : Key.KpEnter);
            await WaitForPresentationAsync(current);
            await WaitForLayout();
            if (NativeSurfaceActive && !MustKeepNativeVisible()) SetSurfaceMode(SurfaceMode.Reading);
            _transcript.GrabFocus();
            var start = NextBridge.Latest!;
            AssertNative(start.RequestId >= 0 && start.InputType is "AnyKey" or "EnterKey" && start.SameInput(current),
                $"Not a wait {i}: {start.InputType}/{start.RequestId}");
            if (i == 0)
            {
                await TestReadingInterruptionsAsync(start);
                SendShortcut(Key.Ctrl, true, true);
                TapShortcut(Key.C, true);
                await ToSignal(GetTree().CreateTimer(.22), SceneTreeTimer.SignalName.Timeout);
                AssertNative(!Accelerating, "Ctrl+C accelerated");
                SendShortcut(Key.Ctrl, false);
            }
            if (i % 2 == 0)
            {
                await ReleaseInDialogAsync(Key.Ctrl, start);
                _transcript.GrabFocus();
                SendShortcut(Key.Ctrl, true, true);
            }
            else Right(true);
            var clock = Stopwatch.StartNew();
            while (!Accelerating && clock.Elapsed.TotalSeconds < .6) await WaitForLayout(1);
            AssertNative(Accelerating, $"No hold at {i}, mode={_surfaceMode} focus={GetViewport().GuiGetFocusOwner()?.Name}");
            await WaitForLayout();
            if (i % 2 == 0)
            {
                var saved = _preferences.Current;
                foreach (Key code in new[] { Key.F10, Key.F8 })
                {
                    if (code == Key.F8)
                    {
                        _preferences.Update(saved with { PrivacyKey = 8 }, persist: false);
                        SendShortcut(Key.Ctrl, true, true);
                        clock.Restart();
                        while (!Accelerating && clock.Elapsed.TotalSeconds < .6) await WaitForLayout(1);
                        AssertNative(Accelerating, "No hold for remapped shortcut");
                    }
                    TapShortcut(code, ctrl: true);
                    AssertNative(_privacy && !Accelerating && AudioServer.IsBusMute(0), "Ctrl acceleration suppressed privacy");
                    SendShortcut(Key.Ctrl, false);
                    TapShortcut(code);
                }
                _preferences.Update(saved, persist: false);
            }
            else Right(false);
            await WaitForLayout();
            AssertNative(!Accelerating && NextBridge.Latest is { } end && end.SameInput(start) &&
                end.Receipt == start.Receipt && _submittedRevision != start.Revision && _input.Text.Length == 0,
                $"A presentation gesture advanced wait {i}");
        }
        GD.Print("ERATW_HOLDS:PASS realWaits=20 ctrl=10 right=10 unintended=0 copy=true");
        current = await AdvanceReadingTestAsync(current, "FRONTEND_HOLD_20", Key.KpEnter);
        current = await AdvanceReadingTestAsync(current, "FRONTEND_HOLD_21", Key.None);
        current = await AdvanceReadingTestAsync(current, "FRONTEND_HOLD_22", Key.None);
        GD.Print("ERATW_READING_ADVANCE:PASS enter=10 keypad=10 click=2 doubleSubmit=0");
        var graphic = await Act(current, "", "FRONTEND_GRAPHIC");
        await WaitForPresentationAsync(graphic);
        var timer = Stopwatch.StartNew();
        while (!_mediaWindow!.IsPlaying && timer.Elapsed.TotalSeconds < 5) await WaitForLayout(1);
        AssertNative(NativeSurfaceActive && graphic.Choices.Length == 30 && _mediaWindow.Visible &&
            !_mediaWindow.GetGlobalRect().Intersects(_native.GetGlobalRect()), "Decorative media covered the native owner");
        GD.Print("ERATW_IMAGE_MENU:PASS originalOwner=true choices=30 protected=true");
        var dense = await Act(graphic, "1", "FRONTEND_DENSE");
        await WaitForPresentationAsync(dense);
        if (NativeSurfaceActive && !MustKeepNativeVisible()) SetSurfaceMode(SurfaceMode.Reading);
        await WaitForLayout(6);
        AssertNative(!NativeSurfaceActive && dense.Choices.Length == 30 && _choiceScroll.IsVisibleInTree(),
            $"Missing choices: {dense.Choices.Length} mode={_surfaceMode} requires={dense.RequiresLegacy} " +
            $"type={dense.InputType} keys={dense.SceneMediaKeys?.Length}");
        await TestLayoutDialogAsync(dense);
        await TestDrawerVisibilityAsync(dense);
        await TestReadingHeightAsync(dense);
        await TestInterruptedPressAsync(dense);
        await TestChoiceFocusChangesAsync(dense);
        // Exercise both clipped edges at a height where the fourth slot can
        // physically scroll to either boundary, even with the responsive grid.
        var beforeEdges = GetWindow().Size;
        GetWindow().Size = new Vector2I(1280, 500);
        await WaitForLayout(6);
        await TestChoiceEdgesAsync(dense);
        GetWindow().Size = beforeEdges;
        await WaitForLayout(6);
        await TestChoiceWrappingAsync(dense);
        GD.Print("ERATW_KEY_RELEASE:PASS digit=10 arrow=10 ctrl=10 sameWait=true");
        await TestFloatingAsync(dense);
        _actionHeading.GrabFocus();
        var before = NextBridge.Latest!;
        void Preview(int index)
        {
            AssertNative(_hotkeys.PreviewIndex == index && NextBridge.Latest?.SameInput(before) == true &&
                _choiceButtons[index - _choiceOffset].HasFocus() && _input.Text.Length == 0,
                $"Preview {index} was {_hotkeys.PreviewIndex}, page={_choiceOffset}, focus={GetViewport().GuiGetFocusOwner()?.Name}");
        }
        TapShortcut(Key.Key1); Preview(0);
        TapShortcut(Key.Key0); Preview(9);
        TapShortcut(Key.Backspace); Preview(0);
        TapShortcut(Key.Key1); Preview(10);
        for (int i = 11; i < 30; i++) { TapShortcut(_choices.Columns > 1 ? Key.Right : Key.Down); Preview(i); }
        TapShortcut(Key.Key9); TapShortcut(Key.Key9); TapShortcut(Key.Enter);
        AssertNative(_hotkeys.PreviewIndex == -1 && NextBridge.Latest?.SameInput(before) == true, "invalid prefix submitted");
        TapShortcut(Key.Escape);
        TapShortcut(Key.Key1); TapShortcut(Key.Kp1); Preview(10);
        TapShortcut(Key.Backspace); TapShortcut(Key.Key0); Preview(9);
        TapShortcut(Key.Tab);
        await WaitForLayout();
        AssertNative(_choiceButtons[10].HasFocus() && _hotkeys.Digits.Length == 0,
            "Explicit focus should supersede the numeric prefix");
        SendShortcut(Key.Enter, true);
        AssertNative(_pressedChoices[10]?.Value == "11",
            $"Tab confirmation failed at {_choiceButtons[10].GetGlobalRect()} view={_choiceScroll.GetGlobalRect()} " +
            $"focus={GetViewport().GuiGetFocusOwner()?.Name} preview={_hotkeys.PreviewIndex} offset={_choiceOffset}");
        SendShortcut(Key.Enter, true, echo: true);
        SendShortcut(Key.Enter, false);
        var after = await WaitFor(f => f.RequestId >= 0 && f.RequestId != dense.RequestId &&
            Transcript(f).Contains("FRONTEND_CHOSEN_11"));
        await WaitForPresentationAsync(after);
        await WaitForLayout(4);
        AssertNative(NextBridge.Latest?.SameInput(after) == true, "Enter leaked into the next wait");
        GD.Print("ERATW_DENSE:PASS choices=30 digits=1/10/11 preview=true pages=2 rejected=99 confirm=11 once=true");
    }
}
