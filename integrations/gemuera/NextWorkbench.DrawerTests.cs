#nullable enable
using Godot;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private async Task TestDrawerInterruptionsAsync(NativeFrame reading)
    {
        var original = _preferences.Current;
        string draft = _input.Text;
        _preferences.Update(original with { PrivacyKey = 10, PrivacyCurtain = true });
        TapShortcut(Key.F2);
        await WaitForLayout();
        foreach (string name in new[] { "MasterLevel", "MusicLevel", "MediaLevel" })
        {
            var slider = (HSlider)_drawer.FindChild(name, true, false)!;
            for (int i = 0; i < 10; ++i)
            {
                slider.GrabFocus();
                await WaitForLayout(1);
                var point = slider.GetGlobalRect().GetCenter();
                point.X += (i % 2 == 0 ? 0 : -.1f) * slider.Size.X;
                void Click(bool down)
                {
                    using var click = new InputEventMouseButton { Position = point, GlobalPosition = point,
                        ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 };
                    GetViewport().PushInput(click, true);
                }
                double old = slider.Value;
                Click(true);
                double chosen = slider.Value;
                AssertNative(chosen != old && slider.HasFocus(), $"No slider press on {name} at {i}");
                TapShortcut(Key.F10);
                AssertNative(_shortcuts.Covered, "Curtain did not take input");
                Click(false);
                TapShortcut(Key.F10);
                await WaitForLayout(1);
                point.X += slider.Size.X * .25f;
                using var motion = new InputEventMouseMotion { Position = point, GlobalPosition = point };
                GetViewport().PushInput(motion, true);
                AssertNative(slider.Value == chosen && slider.HasFocus() && !_privacy,
                    $"Stale {name} drag {chosen} -> {slider.Value}");
            }
        }
        foreach (string name in new[] { "AutoMute", "Curtain" })
        for (int i = 0; i < 10; i++)
        {
            _preferences.Update(_preferences.Current with { PrivacyCurtain = true });
            var toggle = (Button)_drawer.FindChild(name, true, false)!;
            var prior = _preferences.Current;
            toggle.GrabFocus();
            bool before = toggle.ButtonPressed;
            SendShortcut(Key.Enter, true);
            TapShortcut(Key.F10);
            AssertNative(_shortcuts.Covered, "Curtain did not interrupt the toggle");
            SendShortcut(Key.Enter, false);
            TapShortcut(Key.F10);
            await WaitForLayout(2);
            bool depressed = toggle.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;
            AssertNative(depressed == before && toggle.ButtonPressed == before && toggle.HasFocus() &&
                _preferences.Current == prior, $"Interrupted {name} changed appearance or state");
            TapShortcut(Key.Enter);
            AssertNative(toggle.ButtonPressed != before, "Next toggle press was lost");
        }
        await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
        var disk = new PresentationSettings(ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json")));
        AssertNative(disk.Current == _preferences.Current && NextBridge.Latest?.SameInput(reading) == true &&
            NextBridge.Latest.Receipt == reading.Receipt && draft == _input.Text, "Stale preference, draft or receipt");
        TapShortcut(Key.F2);
        _preferences.Update(original);
        await WaitForLayout(2);
        GD.Print("ERATW_DRAWER_PRESS:PASS slider=30 toggle=20 stale=0 sameWait=true persisted=true");
    }

    private async Task TestDrawerAsync(NativeFrame reading)
    {
        await TestDrawerInterruptionsAsync(reading);
        var original = _preferences.Current;
        string draft = _input.Text;
        for (int i = 0; i < 5; ++i)
        {
            AssertNative(_input.HasFocus() && draft.Length != 0, "Drawer test requires a draft");
            SendShortcut(Key.F2, true);
            SendShortcut(Key.F2, true, echo: true);
            SendShortcut(Key.F2, false);
            await WaitForLayout();
            AssertNative(DrawerOpen && _drawer.FindChild("MasterLevel", true, false) is HSlider { } master && master.HasFocus(),
                $"F2 did not open on Master at {i}, focus={GetWindow().GuiGetFocusOwner()?.Name}");
            TapShortcut(Key.Key1);
            for (int j = 0; j < 4; j++)
            {
                Key code = j < 2 ? Key.F10 : Key.F8;
                _preferences.Update(_preferences.Current with { PrivacyKey = j < 2 ? 10 : 8 });
                TapShortcut(code, ctrl: true);
                AssertNative(_privacy && AudioServer.IsBusMute(0), "Privacy key unavailable in settings");
                var curtain = (Button)_drawer.FindChild("Curtain", true, false)!;
                curtain.GrabFocus();
                TapShortcut(Key.Enter);
                await WaitForLayout(1);
                AssertNative(_privacy && _preferences.Current.PrivacyCurtain && _shield.Solid && _shortcuts.Covered,
                    "Enabling the curtain during privacy did not cover the next draw");
                TapShortcut(code, ctrl: true);
                AssertNative(_privacy && _shield.Solid, "Modified shortcut uncovered a solid curtain");
                TapShortcut(code);
                _preferences.Update(_preferences.Current with { PrivacyCurtain = original.PrivacyCurtain,
                    PrivacyKey = original.PrivacyKey });
            }
            for (int t = 0; t < 14; t++)
            {
                TapShortcut(Key.Tab);
                AssertNative(_drawer.IsAncestorOf(GetWindow().GuiGetFocusOwner()), "Tab escaped the drawer");
            }
            if (i == 0)
            {
                var slider = (HSlider)_drawer.FindChild("MasterLevel", true, false)!;
                slider.GrabFocus();
                double level = slider.Value;
                TapShortcut(Key.Left);
                await WaitForLayout();
                AssertNative(slider.Value < level && Mathf.IsEqualApprox(_preferences.Current.MasterVolume, .99f),
                    $"Volume arrow did not operate the focused slider {level} -> {slider.Value}");
            }
            TapShortcut(i % 2 == 0 ? Key.Escape : Key.F2);
            await WaitForLayout();
            AssertNative(!DrawerOpen && _input.HasFocus() && _input.Text == draft &&
                NextBridge.Latest?.SameInput(reading) == true && NextBridge.Latest.Receipt == reading.Receipt,
                $"Settings changed focus, draft or wait at {i}");
            var loaded = new PresentationSettings(ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json")));
            AssertNative(Mathf.IsEqualApprox(loaded.Current.MasterVolume, .99f), "Final slider position was not saved");
        }
        _preferences.Update(original);
        GD.Print("ERATW_DRAWER:PASS cycles=5 curtainDuringPrivacy=20 tab=true persisted=true draft=true sameWait=true");
    }
}
