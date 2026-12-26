#nullable enable
using Godot;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private async Task TestDrawerAsync(NativeFrame reading)
    {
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
