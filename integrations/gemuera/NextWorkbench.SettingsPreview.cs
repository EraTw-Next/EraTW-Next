#nullable enable
using System;
using System.Linq;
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

    private static string ScrollPrefs => PlayerSettingPath("next-scroll.cfg");
    private int _scrollPoints = 21;
    private bool _savedScrollAppearance = true;

    // F2 and the opening soundtrack are live before the scroll is mounted.
    // Restore these once so constructing the view cannot undo a live edit.
    private float LoadOpeningPreferences()
    {
        using var prefs = new ConfigFile();
        if (prefs.Load(ScrollPrefs) != Error.Ok) return 1f;
        _scrollPoints = Math.Clamp(prefs.GetValue("appearance", "size", 21).AsInt32(), 16, 42);
        if (prefs.HasSectionKey("sound", "mute")) _mute.SetManual(prefs.GetValue("sound", "mute").AsBool());
        if (!OS.GetCmdlineUserArgs().Contains("--next-scroll") ||
            !prefs.HasSectionKey("sound", "volume")) return 1f;
        return Math.Clamp(prefs.GetValue("sound", "volume").AsInt32(), 0, 100) / 100f;
    }

    private SettingsReading ReadDrawerLayout() =>
        new(_scrollPoints, _readingSpacing, _readingGutter, _readingLayoutTheme, Scroll: true);

    private bool ApplyDrawerLayout(SettingsReading next)
    {
        if (_scroll != null) _scroll.DrawerSize = next.Points;
        else if (_scrollPoints != next.Points || !_savedScrollAppearance)
        {
            _scrollPoints = Math.Clamp(next.Points, 16, 42);
            _savedScrollAppearance = TryUpdatePlayerProfile(ScrollPrefs,
                prefs => prefs.SetValue("appearance", "size", _scrollPoints));
        }
        if (_readingDialog != null)
            return SaveReadingLayout(_readingPoints, next.Spacing, next.Gutter, next.Theme) && _savedScrollAppearance;
        (_readingSpacing, _readingGutter, _readingLayoutTheme) = (next.Spacing, next.Gutter, next.Theme);
        return SaveReadingPreferences() && _savedScrollAppearance;
    }

    private void PaintDrawerLayout(RichTextLabel sample, SettingsReading reading)
    {
        var source = _scroll?.Passage;
        if (source != null) sample.AddThemeFontOverride("normal_font", source.GetThemeFont("normal_font"));
        SetReadingText(sample, reading.Points, reading.Spacing);
        var paper = _scroll?.DrawerPaper ?? CurrentPalette.Rail;
        var ink = _scroll?.ReadingInk ?? CurrentPalette.Text;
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
            set
            {
                if (_type != value) ChangeSize(value - _type);
                else if (!_owner._savedScrollAppearance) ApplyScrollPreferences(_themeIndex);
            }
        }
    }
}
