#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Text colors and their actual matte are one choice, independent of stage artwork.</summary>
internal static class ReadingPaper
{
    public static void Apply(RichTextLabel label, int theme, int margin = 0, Color? nativeInk = null)
    {
        if (theme == 0 && nativeInk == null)
        {
            label.RemoveThemeStyleboxOverride("normal");
            label.RemoveThemeColorOverride("default_color");
            label.RemoveThemeColorOverride("font_shadow_color");
            return;
        }
        var (ink, paper, shadow) = theme switch
        {
            1 => (new Color("372618"), new Color("f6ecd7"), Colors.Transparent),
            2 => (Colors.White, Colors.Black, Colors.Black),
            3 => (new Color("e3eae8"), new Color("14222b"), Colors.Black),
            _ => (nativeInk!.Value, Colors.Transparent, new Color("00000085"))
        };
        label.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = paper, ContentMarginLeft = margin, ContentMarginRight = margin,
            ContentMarginTop = 4, ContentMarginBottom = 4
        });
        label.AddThemeColorOverride("default_color", ink);
        label.AddThemeColorOverride("font_shadow_color", shadow);
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
    }
}
