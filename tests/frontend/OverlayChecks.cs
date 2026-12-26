using EraTW.Next.GEmuera;
using static EraTW.Next.GEmuera.UiLayer;
using static Program;

internal static class OverlayChecks
{
    public static void Run()
    {
        var events = new List<string>();
        IUiOverlayStack<string> ui = new UiInteractionCoordinator<string>(target => events.Add("focus " + target));
        bool Open(UiLayer layer, string focus) => ui.Open(layer, focus, () =>
        {
            events.Add("close " + layer);
            ui.Closed(layer); // A real Hide() may synchronously send VisibilityChanged.
        });
        Check(!ui.Back() && !ui.BlocksFloating, "empty presentation");
        Check(Open(Menu, "draft") && Open(Secondary, "tools") && Open(Search, "reader") &&
            Open(Dropdown, "query") && Open(Confirmation, "option"), "nesting");
        Check(!Open(Settings, "wrong") && !Open(Confirmation, "wrong"), "confirmation replaced");
        foreach (var (layer, focus) in new[] { (Confirmation, "option"), (Dropdown, "query"),
            (Search, "reader"), (Secondary, "tools"), (Menu, "draft") })
        {
            Check(ui.Top == layer && ui.BlocksFloating && ui.Back(), "back " + layer);
            Check(events[^2] == "close " + layer && events[^1] == "focus " + focus, "restore " + focus);
        }
        Check(events.Count == 10 && !ui.Back(), "duplicate close");
        events.Clear();
        Check(Open(History, "input") && Open(Search, "article") && Open(Settings, "query"), "panel switch");
        Check(events.SequenceEqual(["close Search", "close History"]) && ui.Top == Settings,
            "focus bounced to inactive owner");
        Check(!Open(Settings, "wrong") && Open(Palette, "slider") && ui.Back() &&
            events[^1] == "focus input" && ui.Top == null, "peer focus chain");
        events.Clear();
        Check(Open(History, "input") && Open(Search, "article"), "history");
        ui.Closed(History);
        Check(ui.Top == null && events.SequenceEqual(["close Search", "focus input"]),
            "closed parent left stale descendants");
        foreach (var panel in new[] { Menu, Settings, History, Palette })
        {
            Check(Open(panel, "draft") && Open(Confirmation, "reset"), "confirm");
            events.Clear();
            Check(ui.Conceal("cancel") && !ui.Conceal("wrong") && ui.Concealed && ui.BlocksFloating, "conceal");
            Check(ui.Back() && !Open(History, "wrong") && ui.Top == Confirmation && events.Count == 0, "covered mutation");
            Check(ui.Reveal() && !ui.Reveal() && events.SequenceEqual(["focus cancel"]), "reveal");
            Check(ui.Back() && ui.Top == panel && ui.Back() && events[^1] == "focus draft", "covered order");
        }
        Check(ui.Conceal(null) && ui.BlocksFloating && ui.Reveal() && !ui.BlocksFloating, "independent floating");
        Check(new PresentationPreferences { SettingsPage = 17 }.Normalized().SettingsPage == 0, "range");
        var router = new HotkeyFocusRouter();
        foreach (var key in new[] { Hotkey.Privacy, Hotkey.Settings, Hotkey.F11 })
        {
            Check(router.Route(key, HotkeyFocus.Editing, 0) == HotkeyAction.Consume, "single key during editing");
            Check(router.Route(key, HotkeyFocus.Reading, 1, false) == HotkeyAction.Consume, "release after edit");
        }
        Check(router.Route(Hotkey.Settings, HotkeyFocus.Editing, 2, modified: true) == HotkeyAction.Settings,
            "explicit settings chord");
    }
}
