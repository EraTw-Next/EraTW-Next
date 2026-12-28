#nullable enable
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestDrawerVisibilityAsync(NativeFrame wait)
    {
        var original = _preferences.Current;
        var size = GetWindow().Size;
        var draft = _input.Text;
        var profile = original with { MasterVolume = 1, BackgroundVolume = .4f, PrivacyKey = 10,
            PrivacyCurtain = true, ScalePercent = 100 };
        string path = ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json"));
        _preferences.Update(profile);
        GetWindow().Size = new Vector2I(640, 360);
        await WaitForLayout(6);
        _actionHeading.GrabFocus();
        TapShortcut(Key.F2);
        await WaitForLayout();
        var port = UiControl<ScrollContainer>(_drawer, "SettingsPort");
        var view = port.GetGlobalRect();
        bool VisibleRow(Control target) => target.HasFocus() && view.Grow(1).Encloses(target.GetGlobalRect());
        bool Unchanged() => DrawerOpen && _preferences.Current == profile && new PresentationSettings(path).Current == profile &&
            _input.Text == draft && NextBridge.Latest is { } current && current.SameInput(wait) && current.Receipt == wait.Receipt;
        void Wheel(bool down)
        {
            var p = view.GetCenter();
            for (int i = 0; i < 35; i++)
            {
                using var wheel = new InputEventMouseButton { Position = p, GlobalPosition = p, Pressed = true,
                    ButtonIndex = down ? MouseButton.WheelDown : MouseButton.WheelUp, Factor = 1 };
                GetViewport().PushInput(wheel, true);
                wheel.Pressed = false;
                GetViewport().PushInput(wheel, true);
            }
        }

        int blocked = 0, held = 0, clicks = 0;
        foreach (var (name, key, down, changed) in new[]
        {
            ("MasterLevel", Key.Left, true, profile with { MasterVolume = .99f }),
            ("MasterLevel", Key.Home, true, profile with { MasterVolume = 0 }),
            ("MusicLevel", Key.Right, true, profile with { BackgroundVolume = .41f }),
            ("MusicLevel", Key.End, true, profile with { BackgroundVolume = 1 }),
            ("Curtain", Key.Enter, false, profile with { PrivacyCurtain = false }),
            ("Curtain", Key.KpEnter, false, profile with { PrivacyCurtain = false }),
            ("Curtain", Key.Space, false, profile with { PrivacyCurtain = false }),
            ("PrivacyPrev", Key.KpEnter, false, profile with { PrivacyKey = 9 }),
            ("ScaleNext", Key.Space, false, profile with { ScalePercent = 125 })
        })
        {
            int page = name switch { "ScaleNext" => 0, "Curtain" or "PrivacyPrev" => 2, _ => 1 };
            profile = profile with { SettingsPage = page };
            var expected = changed with { SettingsPage = page };
            _drawer.SelectPage(page);
            _preferences.Flush();
            await WaitForLayout(3);
            view = port.GetGlobalRect();
            var target = (Control)_drawer.FindChild(name, true, false)!;
            target.GrabFocus();
            await WaitForLayout();
            AssertNative(VisibleRow(target), $"Unreachable setting {name}");
            foreach (bool immediate in new[] { false, true })
            {
                Wheel(down);
                if (!immediate)
                {
                    await WaitForLayout(2);
                    AssertNative(!view.Intersects(target.GetGlobalRect()) && target.HasFocus(), $"Did not scroll away {name}");
                }
                SendShortcut(key, true);
                await WaitForLayout(2);
                SendShortcut(key, true, echo: true);
                SendShortcut(key, false);
                await WaitForLayout(2);
                _preferences.Flush();
                AssertNative(Unchanged() && VisibleRow(target),
                    $"Hidden {name} changed or not revealed sameFrame={immediate} row={target.GetGlobalRect()} view={view}");
                ++blocked;
                if (target is not Button button) continue;
                SendShortcut(key, true);
                Wheel(down);
                if (!immediate) await WaitForLayout(2);
                if (immediate) SendShortcut(key, true, echo: true);
                SendShortcut(key, false);
                await WaitForLayout(2);
                bool depressed = button.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;
                AssertNative(Unchanged() && VisibleRow(target) && depressed == button.ButtonPressed,
                    $"Held {name} applied or stuck after scroll sameFrame={immediate}");
                ++held;
            }
            if (name == "Curtain")
            {
                TapShortcut(Key.F10);
                AssertNative(_privacy && _shield.Solid && _shortcuts.Covered && Unchanged(),
                    $"Hidden {key} disabled the privacy curtain");
                TapShortcut(Key.F10);
            }
            TapShortcut(key);
            await WaitForLayout(2);
            _preferences.Flush();
            AssertNative(_preferences.Current == expected && new PresentationSettings(path).Current == expected,
                $"Explicit key did not apply {name} exactly once");
            if (name == "Curtain")
            {
                Wheel(false);
                await WaitForLayout(2);
                TapShortcut(key);
                await WaitForLayout(2);
                AssertNative(VisibleRow(target) && _preferences.Current == expected &&
                    new PresentationSettings(path).Current == expected, $"Hidden {key} enabled the curtain");
                TapShortcut(key);
                AssertNative(Unchanged(), $"Visible {key} did not enable the curtain");
            }
            _preferences.Update(profile);
            await WaitForLayout(2);

            var row = target.GetGlobalRect();
            port.ScrollVertical += Mathf.RoundToInt(down ? row.End.Y - view.Position.Y - 4 : row.Position.Y - view.End.Y + 4);
            await WaitForLayout(2);
            var strip = view.Intersection(target.GetGlobalRect());
            AssertNative(strip.Size.Y == 4, $"Expected 4px strip for {name} at {strip}");
            var pos = strip.GetCenter();
            foreach (bool pressed in new[] { true, false })
            {
                using var click = new InputEventMouseButton { Position = pos, GlobalPosition = pos,
                    ButtonIndex = MouseButton.Left, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0 };
                GetViewport().PushInput(click, true);
            }
            await WaitForLayout(2);
            AssertNative(Unchanged() && VisibleRow(target), $"Clicked clipped {name}");
            PhysicalClick(target);
            await WaitForLayout(2);
            AssertNative(_preferences.Current != profile, $"Visible click lost on {name}");
            ++clicks;
            _preferences.Update(profile);
        }
        GetWindow().Size = new Vector2I(1280, 720);
        _preferences.Update(profile with { ScalePercent = 150 });
        var scale = (Button)_drawer.FindChild("ScaleNext", true, false)!;
        scale.GrabFocus();
        await WaitForLayout(5);
        foreach (int percent in new[] { 175, 200 })
        {
            PhysicalClick(scale);
            await WaitForLayout(5);
            AssertNative(_preferences.Current.ScalePercent == percent && scale.HasFocus() &&
                port.GetGlobalRect().Grow(1).Encloses(scale.GetGlobalRect()),
                $"Scale selector clipped at {percent}: {scale.GetGlobalRect()} in {port.GetGlobalRect()}");
        }
        TapShortcut(Key.Escape);
        _preferences.Update(original);
        GetWindow().Size = size;
        await WaitForLayout(6);
        AssertNative(!DrawerOpen && !_privacy && _actionHeading.HasFocus() && _input.Text == draft &&
            _preferences.Current == original && new PresentationSettings(path).Current == original &&
            NextBridge.Latest is { } end && end.SameInput(wait) && end.Receipt == wait.Receipt,
            "Drawer changed focus, draft or input wait");
        GD.Print($"ERATW_DRAWER_VISIBILITY:PASS hidden={blocked} held={held} clippedClicks={clicks} echo=true " +
            "curtain=Enter/KpEnter/Space scale=175/200 persisted=true sameWait=true");
    }
}
