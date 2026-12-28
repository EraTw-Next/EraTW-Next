#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal static class UiButtons
{
    // Preserve any project-specific controller mapping. Only fill the
    // missing joypad binding on the modern surface which owns the gesture.
    internal static bool LocalPadAccept(InputEventJoypadButton button)
    {
        if (button.ButtonIndex != JoyButton.A) return false;
        foreach (var binding in InputMap.ActionGetEvents("ui_accept"))
            if (binding is InputEventJoypadButton) return false;
        return true;
    }

    // Only for a locally owned, unmapped A button. The surface can reject
    // an unreadable row on either edge, without carrying a press to another.
    internal static bool ReleasedOn(InputEventJoypadButton pad, Button target,
        ref (Button Owner, int Device)? press, bool ready = true)
    {
        var held = press;
        press = null;
        if (!ready || pad.IsCanceled() || target.Disabled || !target.HasFocus() ||
            !target.IsVisibleInTree() || target.IsQueuedForDeletion()) return false;
        if (!pad.Pressed) return held == (target, pad.Device);
        press = (target, pad.Device);
        return false;
    }

    public static StyleBoxFlat Box(string fill, string stroke, int x = 10, int y = 5, int radius = 7, int width = 1)
    {
        var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(stroke),
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    public static void Style(Button button, bool danger = false)
    {
        button.Flat = false;
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeStyleboxOverride("normal", Box(danger ? "38252b" : "172b35f7", danger ? "a46762" : "45616b"));
        button.AddThemeStyleboxOverride("hover", Box(danger ? "612f35" : "274a53", danger ? "ffaca2" : "8cdac7"));
        button.AddThemeStyleboxOverride("focus", Box("00000000", "ffd68e", width: 2));
        button.AddThemeStyleboxOverride("disabled", Box("18232a", "38454b"));
        var held = Box(danger ? "823937" : "0d363f", "f0bb76");
        var selected = Box("15544f", "89ddbe");
        button.AddThemeStyleboxOverride("pressed", button.ToggleMode ? selected : held);
        button.AddThemeStyleboxOverride("hover_pressed", button.ToggleMode ? Box("21665d", "abf5d6") : held);
        button.AddThemeColorOverride("font_color", new Color(danger ? "ffbeb0" : "e4efed"));
        button.AddThemeColorOverride("font_disabled_color", new Color("9cabb0"));
        foreach (var state in new[] { "hover", "focus", "pressed", "hover_pressed" })
            button.AddThemeColorOverride("font_" + state + "_color", Colors.White);
    }

    // Godot may emit Pressed when a drag returns to its origin. Treat a
    // cancelled press as final until a new pointer, keyboard or pad down.
    internal static void GuardPress(Button b, System.Action begin, System.Action cancel)
    {
        Vector2? origin = null;
        bool cancelled = false;
        b.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } down)
            {
                origin = down.Position;
                cancelled = down.Canceled || down.DoubleClick;
            }
            else if (input is InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true })
            {
                origin = null;
                cancelled = false;
            }
            if (origin is { } start && input is InputEventMouse mouse &&
                (mouse.Position.DistanceTo(start) > 8 || !new Rect2(Vector2.Zero, b.Size).HasPoint(mouse.Position) ||
                 mouse is InputEventMouseButton { Canceled: true } or InputEventMouseButton { ButtonIndex: not MouseButton.Left }))
                cancelled = true;
            if (cancelled) cancel();
        };
        b.MouseExited += () => { if (origin.HasValue) { cancelled = true; cancel(); } };
        b.ButtonDown += () => { if (!cancelled) begin(); };
        b.ButtonUp += cancel;
        b.FocusExited += cancel;
    }

    internal static void Compact(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 14);
        button.AddThemeStyleboxOverride("normal", Box("1c3540", "365460", 2, 2, 4));
        button.AddThemeStyleboxOverride("hover", Box("274a53", "8cdac7", 2, 2, 4));
        button.AddThemeStyleboxOverride("focus", Box("00000000", "ffd68e", 2, 2, 4, 2));
        button.AddThemeStyleboxOverride("pressed", Box("15544f", "89ddbe", 2, 2, 4));
        button.AddThemeStyleboxOverride("hover_pressed", Box("21665d", "abf5d6", 2, 2, 4));
        button.AddThemeStyleboxOverride("disabled", Box("18232a", "38454b", 2, 2, 4));
    }

    public static Button Make(string name, string caption, string hint, bool danger = false)
    {
        var button = new Button { Name = name, Text = caption, TooltipText = hint, AccessibilityName = caption };
        button.AddThemeFontSizeOverride("font_size", 15);
        Style(button, danger);
        return button;
    }

    public static void Availability(Button button, bool enabled, string hint, string reason)
    {
        button.Disabled = !enabled;
        button.TooltipText = button.AccessibilityDescription = enabled ? hint : reason;
        button.MouseDefaultCursorShape = enabled ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
    }
}
