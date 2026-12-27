using EraTW.Next.GEmuera;
using static EraTW.Next.GEmuera.Hotkey;
using static EraTW.Next.GEmuera.HotkeyFocus;
using static Program;

internal static class HotkeyChecks
{
    public static void Run()
    {
        NumericPreview();
        DirectionalPreview();
        HoldToReveal();
        FocusAndGestures();
        Interruptions();
        IHotkeyFocusRouter router = new HotkeyFocusRouter();
        foreach (var scope in new[] { Overlay, Editing, Reading, Choices, Curtain })
        {
            var action = scope is Curtain or Editing ? HotkeyAction.Consume : HotkeyAction.Settings;
            Check(router.Route(Hotkey.Settings, scope, 0) == action, "drawer focus arbitration");
            Check(router.Route(Hotkey.Settings, scope, 1, echo: true) == HotkeyAction.Consume, "F2 repeated");
            Check(router.Route(Hotkey.Settings, scope, 2, pressed: false) == HotkeyAction.Consume, "F2 release leaked");
        }
    }

    private static HotkeyAction Tap(IHotkeyFocusRouter r, Hotkey key, int focusedIndex = -1)
    {
        var action = r.Route(key, Choices, 0, focusedIndex: focusedIndex);
        Check(r.Route(key, Choices, 1, pressed: false) == HotkeyAction.Consume, $"release escaped: {key}");
        return action;
    }

    private static void NumericPreview()
    {
        IHotkeyFocusRouter r = new HotkeyFocusRouter();
        r.BindChoices(["1", "2", "12", ""]);
        Tap(r, D1);
        r.RefreshChoices(["1", "2", "12", "4"], 0);
        Check(r.Digits == "1" && Tap(r, D2) == HotkeyAction.Preview && r.PreviewIndex == 2,
            "An unrelated icon turned 12 into 2");
        r.RefreshChoices(["1", "2", "", "4"], 0);
        Check(r.Digits == "12" && Tap(r, Enter, 1) == HotkeyAction.Consume, "Lost choice confirmed the focused row");
        r.RefreshChoices(["1", "2", "12", "4"], 0);
        Check(Tap(r, Enter) == HotkeyAction.Confirm && r.PreviewIndex == 2, "Restored choice missed the typed value");
        r.BindChoices(["1", "10", "11", "800", "3", "3", "0"]);
        Check(Tap(r, D1) == HotkeyAction.Preview && r.PreviewIndex == 0, "1 submitted early");
        Check(Tap(r, D0) == HotkeyAction.Preview && r.PreviewIndex == 1, "10 submitted early");
        Check(Tap(r, Enter) == HotkeyAction.Confirm && r.PreviewIndex == 1, "10 confirmation");
        r.Reset();
        Tap(r, D1);
        Check(Tap(r, D1) == HotkeyAction.Preview && r.PreviewIndex == 2, "11 preview");
        Check(Tap(r, D9) == HotkeyAction.Preview && r.PreviewIndex == -1 && r.Digits == "119", "invalid suffix");
        Check(Tap(r, KpEnter, 2) == HotkeyAction.Consume && r.Digits == "119", "invalid input fell through");
        Check(Tap(r, Backspace) == HotkeyAction.Preview && r.PreviewIndex == 2, "edit invalid suffix");
        Check(Tap(r, KpEnter) == HotkeyAction.Confirm, "keypad confirmation");
        r.Reset();
        Tap(r, D8);
        Tap(r, D0);
        Check(Tap(r, Enter, 1) == HotkeyAction.Consume, "prefix without exact match");
        Check(Tap(r, D0) == HotkeyAction.Preview && r.PreviewIndex == 3, "sparse number 800");
        Check(Tap(r, Escape) == HotkeyAction.Preview && r.Digits == "" && r.PreviewIndex == -1, "clear");
        Tap(r, D3);
        Check(Tap(r, Enter) == HotkeyAction.Consume, "ambiguous number");
        r.Reset();
        Tap(r, D0);
        Check(r.PreviewIndex == 6, "zero choice");
        r.BindChoices([]);
        Check(r.PreviewIndex == -1 && r.Digits == "", "change of wait left stale digits");
        Check(Tap(r, Enter, 0) == HotkeyAction.Consume, "empty list confirmed");
    }

    private static void DirectionalPreview()
    {
        IHotkeyFocusRouter r = new HotkeyFocusRouter();
        var values = Enumerable.Range(1, 30).Select(i => i.ToString()).ToArray();
        r.BindChoices(values);
        Check(Tap(r, Enter) == HotkeyAction.Consume, "no implicit default");
        Check(Tap(r, Down) == HotkeyAction.Preview && r.PreviewIndex == 0, "first choice");
        Check(Tap(r, Right, 15) == HotkeyAction.Preview && r.PreviewIndex == 16, "forward page");
        Check(Tap(r, Up) == HotkeyAction.Preview && r.PreviewIndex == 15, "backward page");
        r.BindChoices(values, 16);
        Tap(r, Left);
        Check(r.PreviewIndex == 16, "first arrow should start on visible page");
        Tap(r, D3);
        Tap(r, D0);
        Check(r.PreviewIndex == 29, "numeric jump across pages");
        Tap(r, Down);
        Check(r.PreviewIndex == 29 && r.Digits == "", "clamp, leave numeric mode");
        r.Reset();
        Check(Tap(r, Enter, 12) == HotkeyAction.Confirm && r.PreviewIndex == 12, "confirm focused button");
        r.BindChoices(["", "1", "", "4", ""]);
        Tap(r, Down);
        Check(r.PreviewIndex == 1, "unavailable first slot");
        Tap(r, Down);
        Check(r.PreviewIndex == 3, "unavailable middle slot");
        Tap(r, Right);
        Check(r.PreviewIndex == 3, "unavailable last slot");
        Tap(r, Left);
        Check(r.PreviewIndex == 1, "reverse unavailable slot");
        r.BindChoices(["", ""]);
        Tap(r, Down);
        Check(r.PreviewIndex == -1 && Tap(r, Enter, 0) == HotkeyAction.Consume, "disabled list accepted");
    }

    private static void HoldToReveal()
    {
        IHotkeyFocusRouter r = new HotkeyFocusRouter();
        foreach (var key in new[] { Ctrl, RightMouse })
        {
            var handled = key == Ctrl ? HotkeyAction.Pass : HotkeyAction.Consume;
            Check(r.Route(key, Reading, 0) == handled, "press ownership");
            Check(!r.IsAccelerating(179) && r.IsAccelerating(180) && r.IsAccelerating(500), "hold delay");
            for (int wait = 0; wait < 20; wait++)
            {
                r.Reset();
                Check(r.Route(key, Reading, 510, echo: true) == handled &&
                    r.Route(key, Reading, 511) == handled && !r.IsAccelerating(1500) &&
                    r.PreviewIndex == -1 && r.Digits.Length == 0, $"repeat crossed wait {wait}");
            }
            Check(r.Route(key, Reading, 1600, pressed: false) == handled, "release ownership");
            r.Route(key, Reading, 1700);
            Check(r.IsAccelerating(2000), "fresh hold");
            r.Route(key, Reading, 2010, pressed: false);
            Check(!r.IsAccelerating(2020), "release");
        }
        foreach (long when in new long[] { 20, 400 })
        {
            r.Route(Ctrl, Reading, 0);
            Check(r.Route(Chord, Reading, when) == HotkeyAction.Pass && !r.IsAccelerating(600), "Ctrl+C/wheel");
            r.Route(Ctrl, Reading, 620);
            Check(!r.IsAccelerating(900), "cancel must last until release");
            r.Route(Ctrl, Reading, 920, pressed: false);
        }
    }

    private static void Interruptions()
    {
        IHotkeyFocusRouter r = new HotkeyFocusRouter();
        foreach (var key in new[] { Ctrl, RightMouse })
        {
            r.Route(key, Overlay, 0);
            r.Reset();
            r.Route(key, Reading, 100);
            Check(!r.IsAccelerating(500), $"hold from overlay armed after transition: {key}");
            r.Route(key, Reading, 501, pressed: false);
            r.Route(key, Reading, 502);
            Check(r.IsAccelerating(702), $"fresh hold blocked: {key}");
            r.Reset(lostFocus: true);
            Check(!r.IsAccelerating(800), "blur failed to cancel");
            r.Route(key, Reading, 850, echo: true);
            Check(!r.IsAccelerating(1100), "echo after blur armed a new gesture");
            r.Route(key, Reading, 1200);
            Check(r.IsAccelerating(1400), "missed release during blur blocked new press");
            r.Route(key, Reading, 1500, pressed: false);
        }
        r.BindChoices(["1"]);
        r.Route(D1, Editing, 0);
        Check(r.Route(D1, Choices, 1) != HotkeyAction.Preview && r.Digits == "", "editor digit repeated into choices");
        r.Route(D1, Choices, 2, pressed: false);
        Check(Tap(r, D1) == HotkeyAction.Preview, "editor consumed next gesture");
        Check(r.Route(D1, Choices, 3, modified: true) == HotkeyAction.Pass && r.Digits == "1", "Ctrl+digit leaked");
        r.Route(D1, Choices, 4, pressed: false);
        r.Route(Ctrl, Reading, 5);
        Check(r.Route(Privacy, Reading, 200, modified: true) == HotkeyAction.Privacy &&
            !r.IsAccelerating(500), "Ctrl+privacy did not interrupt acceleration");
        r.Route(Privacy, Reading, 501, pressed: false);
        Check(r.Route(Privacy, Curtain, 502, modified: true) == HotkeyAction.Consume, "modified restore");
        r.Route(Privacy, Curtain, 503, pressed: false);
        Check(r.Route(Privacy, Reading, 510, binding: 10) == HotkeyAction.Privacy &&
            r.Route(Privacy, Curtain, 511, binding: 9) == HotkeyAction.Privacy, "overlapping privacy bindings");
        r.Route(Privacy, Reading, 512, pressed: false, binding: 10);
        Check(r.Route(Privacy, Reading, 513, binding: 9) == HotkeyAction.Consume, "other key released new binding");
        r.Route(Privacy, Reading, 514, pressed: false, binding: 9);
    }

    private static void FocusAndGestures()
    {
        IHotkeyFocusRouter r = new HotkeyFocusRouter();
        r.BindChoices(["1"]);
        Tap(r, D1);
        Check(r.Route(Enter, Choices, 0) == HotkeyAction.Confirm, "explicit confirmation");
        r.BindChoices(["2"]);
        Check(r.Route(Enter, Choices, 1, focusedIndex: 0) == HotkeyAction.Consume &&
            r.Route(Enter, Reading, 2, echo: true) == HotkeyAction.Consume &&
            r.Route(Enter, Editing, 3, pressed: false) == HotkeyAction.Consume, "Enter crossed wait");
        foreach (var focus in new[] { Editing, Overlay })
        {
            Tap(r, D2);
            foreach (var key in new[] { D2, Up, Enter, KpEnter, Ctrl, RightMouse })
            {
                Check(r.Route(key, focus, 0) == HotkeyAction.Pass && !r.IsAccelerating(500) &&
                    r.PreviewIndex == -1 && r.Digits == "", $"leak into {focus} from {key}");
                r.Route(key, focus, 501, pressed: false);
            }
            Check(r.Route(Privacy, focus, 0, modified: focus == Editing) == HotkeyAction.Privacy, "deliberate privacy");
            Check(r.Route(Privacy, Curtain, 1, echo: true) == HotkeyAction.Consume &&
                r.Route(Privacy, Curtain, 2) == HotkeyAction.Consume, "privacy bounced");
            r.Route(Privacy, Curtain, 3, pressed: false);
            Check(r.Route(Enter, Curtain, 4) == HotkeyAction.Consume, "curtain leaked");
            r.Route(Enter, Curtain, 5, pressed: false);
        }
        foreach (var key in new[] { F11, Enter, KpEnter })
        for (int i = 0; i < 6; i++)
        {
            Check(r.Route(key, key == F11 ? Reading : Editing, 0, alt: key != F11) == HotkeyAction.Fullscreen, "fullscreen shortcut");
            Check(r.Route(key, Choices, 1, echo: true) == HotkeyAction.Consume &&
                r.Route(key, Choices, 2) == HotkeyAction.Consume &&
                r.Route(key, Choices, 3, pressed: false) == HotkeyAction.Consume, "fullscreen repeated");
        }
    }
}
