#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestSettingsScreens(NativeFrame title)
    {
        var key = UiControl<Button>(_boot, "TitleSettings");
        key.GrabFocus();
        PhysicalClick(key);
        await WaitForLayout(5);
        AssertNative(DrawerOpen && _overlays.Top == UiLayer.Settings, "Settings did not open from title");
        var port = UiControl<ScrollContainer>(_drawer, "SettingsPort");
        var panel = UiControl<PanelContainer>(_drawer, "SettingsPanel");
        int leaves = 0, pages = 0;
        foreach (var size in new[] { new Vector2I(640,360), new Vector2I(1440,900) }.Concat(UiSizes))
        {
            await UiResize(size);
            if (size.X == 1440)
            {
                _preferences.Update(_preferences.Current with { ScalePercent = 125 });
                await WaitForLayout(5);
            }
            for (int p = 0; p < 5; p++)
            {
                string name = $"settings-{size.X}-{p}";
                var tab = UiControl<Button>(_drawer, "SettingsPage" + p);
                PhysicalClick(tab);
                await WaitForLayout(5);
                AssertNative(_drawer.CurrentPage == p && tab.ButtonPressed && _preferences.Current.SettingsPage == p,
                    $"Page {p} not selected");
                Control[] VisibleRows()
                {
                    var box = port.GetGlobalRect().Grow(.6f);
                    return UiLeaves(_drawer).Concat(_drawer.FindChildren("ReadingPreview", "RichTextLabel", true, false)
                        .OfType<Control>().Where(c => c.IsVisibleInTree()))
                        .Where(c => !port.IsAncestorOf(c) || box.Encloses(c.GetGlobalRect())).ToArray();
                }
                UiGeometry(name + "-shell", panel, port);
                await UiShot(name, VisibleRows());
                foreach (var group in UiLeaves(port).OfType<Button>()
                    .Where(b => b.Name.ToString().StartsWith("SettingsGroup") && !b.ButtonPressed))
                {
                    if (group.Text.StartsWith("收起")) continue;
                    ChoiceVisibility.Reveal(port, group);
                    await WaitForLayout(3);
                    PhysicalClick(group);
                    await WaitForLayout(4);
                }
                var unseen = new HashSet<Control>(UiLeaves(port));
                int part = 0;
                while (unseen.Count != 0)
                {
                    var visible = VisibleRows();
                    UiGeometry(name + "-view" + part, visible);
                    foreach (var c in visible)
                    {
                        AssertNative(panel.GetGlobalRect().Grow(1).Encloses(c.GetGlobalRect()), $"Panel clip {name} {c.Name}");
                        if (!unseen.Remove(c)) continue;
                        leaves++;
                        if (c is Label label)
                            AssertNative(label.GetLineCount() == label.GetVisibleLineCount() &&
                                label.GetCombinedMinimumSize().Y <= label.Size.Y + 1, $"Wrapped label clipped {name} {label.Text}");
                    }
                    if (unseen.Count == 0) break;
                    var next = unseen.OrderBy(c => c.GetGlobalRect().Position.Y).First();
                    // Move the first unseen row to the top. Every row still has
                    // to be completely inside the viewport on a measured frame.
                    port.ScrollVertical += Mathf.FloorToInt(next.GetGlobalRect().Position.Y -
                        port.GetGlobalRect().Position.Y) - 2;
                    await WaitForLayout(3);
                    AssertNative(port.GetGlobalRect().Grow(.6f).Encloses(next.GetGlobalRect()),
                        $"Unreachable row {name} {next.Name} {next.GetGlobalRect()} in {port.GetGlobalRect()}");
                    part++;
                }
                if (p == 4 && size.X == 1280) await UiShot("settings-diagnostics", VisibleRows());
                ++pages;
            }
        }
        await UiResize(UiSizes[0]);
        TapShortcut(Key.Escape);
        await WaitForLayout(3);
        AssertNative(!DrawerOpen && key.HasFocus(), "Settings back lost title focus");
        TapShortcut(Key.F2);
        await WaitForLayout(4);
        AssertNative(_drawer.CurrentPage == 4 && NextBridge.Latest?.SameInput(title) == true, "Settings page not remembered");
        await TestLiveSettings(title, port, panel);
        TapShortcut(Key.Escape);
        await WaitForLayout(4);
        AssertNative(!DrawerOpen && key.HasFocus() && NextBridge.Latest?.SameInput(title) == true &&
            NextBridge.Latest.Receipt == title.Receipt, "Settings changed title decision");
        GD.Print($"ERATW_SETTINGS:PASS pages={pages} revealed={leaves} memory=true reset=true live=true wait=true");
    }

    private async Task TestLiveSettings(NativeFrame title, ScrollContainer port, PanelContainer panel)
    {
        async Task<T> Focus<T>(string id) where T : Control
        {
            var control = UiControl<T>(_drawer, id);
            control.GrabFocus();
            ChoiceVisibility.Reveal(port, control);
            await WaitForLayout(4);
            AssertNative(control.HasFocus() && port.GetGlobalRect().Grow(1).Encloses(control.GetGlobalRect()),
                "Unreachable live control " + id);
            return control;
        }

        _drawer.SelectPage(1);
        await WaitForLayout(4);
        var master = await Focus<HSlider>("MasterLevel");
        float initialGain = AudioServer.GetBusVolumeDb(0);
        PhysicalClick(master);
        await WaitForLayout(4);
        float volume = _preferences.Current.MasterVolume;
        AssertNative(volume is > .4f and < .6f, "Physical master slider did not change");
        await UiWait(() => Math.Abs(AudioServer.GetBusVolumeDb(0) - initialGain - Mathf.LinearToDb(volume)) < .05f,
            "Master slider did not reach the audio mixer");
        _drawer.SelectPage(0);
        await WaitForLayout(4);
        int type = _readingPoints, theme = _readingLayoutTheme, historyRows = DrawerHistoryRows;
        PhysicalClick(await Focus<Button>("ReadingPointsNext"));
        await WaitForLayout(3);
        var preview = UiControl<RichTextLabel>(_drawer, "ReadingPreview");
        AssertNative(_readingPoints > type && _transcript.GetThemeFontSize("normal_font_size") == _readingPoints &&
            preview.GetThemeFontSize("normal_font_size") == _readingPoints, "Reading preview desynchronised");
        PhysicalClick(await Focus<Button>("ReadingThemeNext"));
        await WaitForLayout(4);
        AssertNative(_readingLayoutTheme != theme, "Reading theme did not change");
        PhysicalClick(await Focus<HSlider>("PanelOpacityLevel"));
        await WaitForLayout(3);
        AssertNative(panel.GetThemeStylebox("panel") is StyleBoxFlat plate &&
            Math.Abs(plate.BgColor.A - _preferences.Current.PanelOpacity / 100f) < .01f &&
            _preferences.Current.PanelOpacity is > 70 and < 100, "Panel preview stale");
        PhysicalClick(await Focus<Button>("BackendHistoryRowsNext"));
        await WaitForLayout(3);
        using var profile = new ConfigFile();
        AssertNative(historyRows != DrawerHistoryRows && profile.Load(PlayerSettingPath("next-backend.cfg")) == Error.Ok &&
            profile.GetValue("frontend", "visible_rows").AsInt32() == DrawerHistoryRows, "History setting not persisted");
        var reset = UiControl<Button>(_drawer, "SettingsReset");
        PhysicalClick(reset);
        await WaitForLayout(4);
        AssertNative(_overlays.Top == UiLayer.Confirmation && DrawerOpen && _readingPoints != type, "Premature reset");
        await UiShot("settings-reset", UiLeaves(_confirm));
        TapShortcut(Key.Escape);
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Settings && _readingPoints != type && reset.HasFocus(),
            "Cancel reset lost page or focus");
        PhysicalClick(reset);
        await WaitForLayout(3);
        PhysicalClick(UiControl<Button>(_confirm, "ConfirmAction"));
        await WaitForLayout(6);
        AssertNative(DrawerOpen && !_confirm.Visible && _readingPoints == 18 && _readingLayoutTheme == 0 &&
            DrawerHistoryRows == 200 && _preferences.Current.MasterVolume == volume &&
            NextBridge.Latest?.SameInput(title) == true, "Reset was not scoped to appearance");
    }
}
