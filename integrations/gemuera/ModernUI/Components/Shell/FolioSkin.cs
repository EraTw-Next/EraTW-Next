#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Snapshot of a scroll theme. Panels share these colors without reading or writing game state.</summary>
internal readonly record struct FolioSkin(string Id, string Name, Color Paper, Color Ink, Color Muted,
    Color Accent, Color Gold, Color Line, Color Shade, int Radius, int Pattern)
{
    internal Color Solid => new(Paper, 1);
    internal Color Warning => new Color("ffb2a1").Lerp(Ink, .12f);
    internal Color Raised => Solid.Lerp(Gold, .048f);
    internal StyleBoxFlat Plate(Color fill, Color stroke, int width = 1, int x = 10, int y = 5)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = stroke,
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(Radius);
        return box;
    }

    internal Theme Create(Font body, Font heading)
    {
        var t = new Theme { DefaultFont = body };
        var s = this;
        void LabelStyle(string kind, Color color, Font font)
        {
            if (kind != "Label") t.SetTypeVariation(kind, "Label");
            t.SetColor("font_color", kind, color);
            t.SetFont("font", kind, font);
        }
        LabelStyle("Label", Ink, body);
        LabelStyle("FolioTitle", Ink, heading);
        LabelStyle("FolioSection", Gold, heading);
        LabelStyle("FolioNote", Muted, body);
        LabelStyle("FolioValue", Gold, body);
        LabelStyle("FolioWarning", Warning, body);
        void Buttons(string type, bool tab = false, bool danger = false, bool quiet = false)
        {
            if (type != "Button") t.SetTypeVariation(type, "Button");
            var tone = danger ? s.Warning : s.Gold;
            var accent = danger ? new Color("bf4337") : s.Accent;
            var text = danger ? s.Warning : s.Ink;
            int x = tab ? 15 : 9;
            var outline = tab || quiet ? Colors.Transparent : new Color(tone, .27f);
            var baseFill = tab || quiet ? Colors.Transparent : new Color(tone, .042f);
            t.SetStylebox("normal", type, s.Plate(baseFill, outline, 1, x));
            t.SetStylebox("hover", type, s.Plate(new Color(tone, .115f), new Color(tone, .64f), 1, x));
            var pressed = s.Plate(s.Solid.Lerp(accent, .38f), new Color(tone, .69f), 1, x);
            if (tab) pressed.BorderWidthLeft = 4;
            t.SetStylebox("pressed", type, pressed);
            t.SetStylebox("hover_pressed", type, s.Plate(s.Solid.Lerp(accent, .48f), tone, 1, x));
            var focus = s.Plate(Colors.Transparent, tone, 2, x);
            focus.DrawCenter = false;
            t.SetStylebox("focus", type, focus);
            t.SetStylebox("disabled", type, s.Plate(new Color(s.Shade, .24f), new Color(s.Line, .15f), 1, x));
            t.SetColor("font_color", type, text);
            t.SetColor("font_disabled_color", type, s.Muted);
            t.SetColor("font_hover_color", type, tone);
            foreach (var state in new[] { "focus", "pressed", "hover_pressed" })
                t.SetColor("font_" + state + "_color", type, text);
            t.SetFont("font", type, tab ? heading : body);
        }
        Buttons("Button");
        Buttons("FolioTab", tab: true);
        Buttons("FolioDanger", danger: true);
        Buttons("FolioQuiet", quiet: true);
        t.SetStylebox("slider", "HSlider", Plate(new Color(Gold, .21f), Colors.Transparent, 0, 0, 2));
        t.SetStylebox("grabber_area", "HSlider", Plate(Gold, Colors.Transparent, 0, 0, 2));
        t.SetStylebox("grabber_area_highlight", "HSlider", Plate(Ink, Colors.Transparent, 0, 0, 2));
        t.SetStylebox("focus", "HSlider", Plate(Colors.Transparent, Gold, 2, 0, 0));
        t.SetStylebox("scroll", "VScrollBar", Plate(new Color(Gold, .085f), Colors.Transparent, 0, 4, 0));
        t.SetStylebox("grabber", "VScrollBar", Plate(new Color(Gold, .63f), Colors.Transparent, 0, 4, 12));
        foreach (var state in new[] { "grabber_highlight", "grabber_pressed" })
            t.SetStylebox(state, "VScrollBar", Plate(Gold, Colors.Transparent, 0, 4, 12));
        t.SetStylebox("panel", "FolioSample", Plate(new Color(Shade, .45f), Line, 1, 14, 12));
        t.SetTypeVariation("FolioSample", "PanelContainer");
        t.SetColor("font_color", "LineEdit", Ink);
        t.SetColor("font_placeholder_color", "LineEdit", Muted);
        t.SetColor("caret_color", "LineEdit", Gold);
        t.SetStylebox("normal", "LineEdit", Plate(Shade, Line, 1));
        t.SetStylebox("focus", "LineEdit", Plate(Colors.Transparent, Gold, 2));
        return t;
    }

    internal static Font Body() => new SystemFont
    {
        FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "sans-serif"], AllowSystemFallback = true
    };
    internal static Font Heading() => new SystemFont
    {
        FontNames = ["STZhongsong", "Noto Serif CJK SC", "SimSun", "serif"], AllowSystemFallback = true
    };
}
