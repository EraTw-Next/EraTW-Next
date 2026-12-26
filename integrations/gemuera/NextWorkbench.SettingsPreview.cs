#nullable enable
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private static string DrawerAppearancePath()
    {
        string path = PlayerSettingPath("next-appearance.json");
        return ProjectSettings.GlobalizePath(path.StartsWith("user://", System.StringComparison.Ordinal)
            ? "user://next/appearance.json" : path);
    }

    private void BindSettingsPreview()
    {
        _drawer.BindReading(ReadDrawerLayout, ApplyDrawerLayout, PaintDrawerLayout);
        BindBackendSettings();
        var art = _preferences.Current.ArtLayout;
        void SyncArt(PresentationPreferences next)
        {
            if (art == next.ArtLayout) return;
            art = next.ArtLayout;
            _artPanel?.SetLayout(art);
        }
        _preferences.Changed += SyncArt;
        TreeExiting += () => _preferences.Changed -= SyncArt;
    }

    private SettingsReading ReadDrawerLayout()
    {
        if (_scroll is { } scroll)
            return new(scroll.DrawerSize, _readingSpacing, _readingGutter, _readingLayoutTheme, true);
        if (_readingDialog != null)
            return new(_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme);
        // The launcher's settings can open before the transcript and its pickers exist.
        using var prefs = new ConfigFile();
        prefs.Load(PlayerSettingPath("next-reading.cfg"));
        return new(ReadLayoutValue(prefs, "points", ReadingSizes, _readingPoints),
            ReadLayoutValue(prefs, "spacing", ReadingSpacings, _readingSpacing),
            ReadLayoutValue(prefs, "gutter", ReadingGutters, _readingGutter),
            ReadLayoutValue(prefs, "theme", ReadingThemes, _readingLayoutTheme));
    }

    private void ApplyDrawerLayout(SettingsReading next)
    {
        if (next.Scroll && _scroll != null) _scroll.DrawerSize = next.Points;
        if (_readingDialog == null)
        {
            (_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme) =
                (next.Scroll ? _readingPoints : next.Points, next.Spacing, next.Gutter, next.Theme);
            using var prefs = new ConfigFile();
            string path = PlayerSettingPath("next-reading.cfg");
            prefs.Load(path);
            WriteReadingValues(prefs);
            if (prefs.Save(path) != Error.Ok) GD.PushWarning("阅读设置未能保存，仅本次有效。");
            return;
        }
        // Mounted scroll owns its own 16–42 range. Never write those sizes into next-reading.cfg.
        SaveReadingLayout(next.Scroll ? _readingPoints : next.Points, next.Spacing, next.Gutter, next.Theme);
    }

    private void PaintDrawerLayout(RichTextLabel sample, SettingsReading reading)
    {
        var source = reading.Scroll ? _scroll?.Passage : _transcript;
        if (source != null) sample.AddThemeFontOverride("normal_font", source.GetThemeFont("normal_font"));
        SetReadingText(sample, reading.Points, reading.Spacing);
        var paper = reading.Scroll && _scroll != null ? _scroll.DrawerPaper : CurrentPalette.Rail;
        var ink = reading.Scroll && _scroll != null ? _scroll.ReadingInk : CurrentPalette.Text;
        ReadingPaper.Apply(sample, reading.Theme, reading.Gutter, ink);
        if (reading.Theme == 0 && sample.GetThemeStylebox("normal") is StyleBoxFlat style)
            style.BgColor = paper;
    }

    private sealed partial class ScrollView
    {
        internal Color DrawerPaper => CurrentLook.ChromeBg;
        internal int DrawerSize
        {
            get => _type;
            set { if (_type != value) ChangeSize(value - _type); }
        }
    }
}
