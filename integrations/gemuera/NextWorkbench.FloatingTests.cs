#nullable enable
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task CheckDenseButtonsAsync(NativeFrame wait)
    {
        var old = GetWindow().Size;
        int clicks = 0;
        var small = new Vector2I(640, 360);
        var samples = new[] { (old, 18), (small, 18), (small, 30), (small, 36) };
        if (CapturePath != null)
            samples = [.. samples, (new Vector2I(640, 492), 18), (new Vector2I(920, 360), 36)];
        foreach (var (size, type) in samples)
        {
            GetWindow().Size = size;
            SaveReadingLayout(type, 8, 24, 1);
            await WaitForLayout(6);
            _actionHeading.GrabFocus();
            for (int step = 0; step < 60; ++step)
            {
                int i = step < 30 ? step : 59 - step;
                // Traverse every cell in reading order and stop on the last choice.
                TapShortcut(_choices.Columns > 1 ? step <= 30 ? Key.Right : Key.Left : step <= 30 ? Key.Down : Key.Up);
                await WaitForLayout(3);
                var button = _choiceButtons[i - _choiceOffset];
                var row = button.GetGlobalRect();
                var area = _choiceScroll.GetGlobalRect();
                AssertNative(button.HasFocus() && area.Grow(1).Encloses(row),
                    $"Choice {i + 1} clipped at {type}px {Size}, row={row} view={area}");
                Vector2 p = row.GetCenter();
                using var motion = new InputEventMouseMotion { Position = p, GlobalPosition = p };
                GetViewport().PushInput(motion, true);
                using var down = new InputEventMouseButton { Position = p, GlobalPosition = p, Pressed = true,
                    ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left };
                GetViewport().PushInput(down, true);
                AssertNative(_pressedChoices[i - _choiceOffset]?.Value == wait.Choices[i].Value,
                    $"Window intercepted choice {i + 1}");
                ++clicks;
                using var away = new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left };
                GetViewport().PushInput(away, true);
                using var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left };
                GetViewport().PushInput(up, true);
                AssertNative(_pressedChoices[i - _choiceOffset] == null && NextBridge.Latest?.SameInput(wait) == true,
                    "A cancelled click left a stale intent");
            }
            TapShortcut(Key.Key2);
            TapShortcut(Key.Key7);
            await WaitForLayout(3);
            var cross = _choiceButtons[26 - _choiceOffset];
            AssertNative(_choiceOffset > 0 && cross.HasFocus() &&
                _choiceScroll.GetGlobalRect().Grow(1).Encloses(cross.GetGlobalRect()) &&
                NextBridge.Latest?.SameInput(wait) == true, $"Numeric preview clipped {type}px at {Size}");
            PhysicalClick(_previousChoices);
            await WaitForLayout();
            AssertNative(_choiceOffset == 0, "Failed to return to the first page");
        }
        SaveReadingLayout(18, 4, 12, 0);
        GetWindow().Size = old;
        _input.GrabFocus();
        await WaitForLayout(6);
        GD.Print($"ERATW_DENSE_HITS:PASS buttons={clicks} clipped=0 leaked=0");
    }

    private async Task TestFloatingAsync(NativeFrame dense)
    {
        var clip = _mediaWindow!;
        var art = _artPanel!;
        var prefs = _preferences.Current;
        const string sample = "     . .   .\n   /      \\\n   |  夜  |\n    \\____/";
        AssertNative(_artPopup.Show(101, "F002", 1, sample), "Neutral art page rejected");
        art.Content.Text = _artPopup.Text;
        // A printed sprite delegates the entire menu to the native canvas (covered above).
        // Exercise the same real clip through the window API on this plain-text decision.
        string path = System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ERATW_SCENE_MEDIA")!, "NEXT_STATIC.gif");
        AssertNative(clip.Play(path, clip.Epoch), $"Window refused current epoch {clip.Epoch}");
        _input.GrabFocus();
        var timer = Stopwatch.StartNew();
        while (!clip.IsPlaying && timer.Elapsed.TotalSeconds < 4) await WaitForLayout(1);
        await WaitForLayout();
        void CheckWindows()
        {
            AssertNative(art.Visible && clip.Visible && !art.GetGlobalRect().Intersects(clip.GetGlobalRect()) &&
                _input.HasFocus(), $"Floating panels at {Size}: {art.Visible} {art.GetRect()} / {clip.IsPlaying} {clip.Visible} {clip.GetRect()}");
            foreach (var panel in new Control[] { art, clip })
            foreach (var control in new Control[] { _input, _send, _pager, _choiceScroll, _sceneToolbar })
                AssertNative(!control.IsVisibleInTree() || !panel.GetGlobalRect().Intersects(control.GetGlobalRect()),
                    $"{panel.Name} over {control.Name}: {panel.GetGlobalRect()} / {control.GetGlobalRect()}");
        }
        CheckWindows();
        await TestDisplayAsync(dense, true);
        await CheckDenseButtonsAsync(dense);
        CheckWindows();
        _preferences.Update(prefs with { PrivacyKey = 8, PrivacyCurtain = true });
        bool muted = AudioServer.IsBusMute(0);
        TapShortcut(Key.F10);
        AssertNative(!_privacy, "Old shortcut remained active");
        for (int i = 0; i < 10; i++)
        {
            TapShortcut(Key.F8);
            AssertNative(!_privacy && _input.HasFocus(), "Unmodified remapped key escaped editor");
            TapShortcut(Key.F8, ctrl: true);
            await WaitForLayout(2);
            AssertNative(_privacy && _shield.Solid && AudioServer.IsBusMute(0) && !art.Visible && !clip.Visible,
                "Curtain failed to cover host");
            TapShortcut(Key.Key1);
            TapShortcut(Key.Enter);
            TapShortcut(Key.F8);
            await WaitForLayout(2);
            CheckWindows();
            AssertNative(!_privacy && !_shield.Solid && AudioServer.IsBusMute(0) == muted && _input.Text.Length == 0 &&
                NextBridge.Latest?.SameInput(dense) == true, "Curtain leaked input or retained mute");
        }
        _preferences.Update(prefs);
        // Leave the pressed item without releasing on it. The next key must still own confirmation.
        var target = _choiceButtons[0];
        Vector2 at = target.GetGlobalRect().Intersection(_choiceScroll.GetGlobalRect()).GetCenter();
        void Motion(Vector2 point, MouseButtonMask mask = 0)
        {
            using var move = new InputEventMouseMotion { Position = point, GlobalPosition = point, ButtonMask = mask };
            GetViewport().PushInput(move, true);
        }
        Motion(at);
        var hover = (StyleBoxFlat)target.GetThemeStylebox("hover");
        var pressed = (StyleBoxFlat)target.GetThemeStylebox("pressed");
        AssertNative(target.GetDrawMode() == BaseButton.DrawMode.Hover && hover.BorderWidthLeft > 0 &&
            pressed.BorderWidthLeft > hover.BorderWidthLeft && pressed.BgColor != hover.BgColor,
            $"Missing hover feedback at {at} mode={target.GetDrawMode()}");
        using (var down = new InputEventMouseButton { Position = at, GlobalPosition = at, Pressed = true,
            ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left }) GetViewport().PushInput(down, true);
        AssertNative(target.GetDrawMode() is BaseButton.DrawMode.HoverPressed or BaseButton.DrawMode.Pressed,
            "Choice did not show its pressed state");
        Motion(Vector2.Zero, MouseButtonMask.Left);
        using (var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left }) GetViewport().PushInput(up, true);
        await WaitForLayout();
        AssertNative(NextBridge.Latest?.SameInput(dense) == true, "A drag away confirmed the choice");
        _input.GrabFocus();
        _input.Text = "暂存";
        _input.CaretColumn = 1;
        AssertNative(FocusFloating() && clip.IsAncestorOf(FocusOwner!), "Missing media keyboard target.");
        clip.GetNode<Button>("Mute").GrabFocus();
        clip.GetNode<MediaSurface>("MediaSurface").Play(path + ".missing.gif");
        await UiWait(() => !clip.IsPlaying, "Media failure did not stop playback.");
        AssertNative(!clip.Visible && _input.HasFocus() && _input.Text == "暂存" && _input.CaretColumn == 1 &&
            NextBridge.Latest?.SameInput(dense) == true, "Playback failure lost draft focus, caret or wait.");
        _input.Clear();
        _artPopup.Close(101, "test");
        art.Content.Text = "";
        await WaitForLayout();
        GD.Print("ERATW_FLOATING:PASS dense=30 realGif=true neutralArt=true remap=F8 curtain=10 overlap=0");
    }
}
