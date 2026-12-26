#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private Func<SettingsReading>? _read;
    private Func<SettingsReading, bool>? _write;
    private Action<RichTextLabel, SettingsReading>? _paint;
    private event Action<SettingsReading>? ReadingChanged;
    private readonly RichTextLabel _sample = new()
    {
        Name = "ReadingPreview", Text = "风过疏竹，\n一灯照卷。", ScrollActive = false, FitContent = true,
        MouseFilter = Control.MouseFilterEnum.Ignore, BbcodeEnabled = false
    };

    internal void BindReading(Func<SettingsReading> read, Func<SettingsReading, bool> write,
        Action<RichTextLabel, SettingsReading> paint) => (_read, _write, _paint) = (read, write, paint);

    private void ShowReading()
    {
        if (_read == null) return;
        var current = _read();
        ReadingChanged?.Invoke(current);
        _paint?.Invoke(_sample, current);
        RefreshInspector();
    }

    private bool ApplyReading(SettingsReading next)
    {
        bool saved = _write?.Invoke(next) == true;
        ShowReading();
        return saved;
    }

    private static int Cycle(int[] values, int current, int step) =>
        values[(Array.IndexOf(values, current) + step + values.Length) % values.Length];

    private void BuildAppearance()
    {
        BuildThemeGallery();
        var reading = Card(0, "正文排版");
        void Reading(string id, string title, string note, Func<SettingsReading, string> value,
            Func<SettingsReading, int, SettingsReading> change)
        {
            var badge = Selector(reading, id, title, note, step =>
            {
                if (_read == null) return;
                var before = _read();
                var next = change(before, step);
                bool saved = before == next || ApplyReading(next);
                Status(saved ? $"{title}  {value(next)}" : Unsaved);
            });
            ReadingChanged += s => badge.Text = value(s);
        }
        Reading("ReadingPoints", "正文字号", "预览与正文同步变化", s => s.Points + " px",
            (s, n) => s with { Points = s.StepSize(n) });
        Reading("ReadingSpacing", "行距", "每行下方的额外留白", s => s.Spacing + " px",
            (s, n) => s with { Spacing = Cycle([0, 4, 8], s.Spacing, n) });
        Reading("ReadingTheme", "正文纸色", "独立于绘卷主题，可单独调整阅读对比度",
            s => s.Theme switch { 1 => "暖纸", 2 => "高对比", 3 => "深色", _ => "跟随界面" },
            (s, n) => s with { Theme = (s.Theme + n + 4) % 4 });
        Reading("ReadingGutter", "页边距", "正文左右两侧留白", s => s.Gutter + " px",
            (s, n) => s with { Gutter = Cycle([4, 12, 24], s.Gutter, n) });
        _readingCard = reading;
        reading.AddChild(_sample);

        var ui = Card(0, "界面显示");
        Slider(ui, "PanelOpacity", "面板不透明度", "调整设置底色，保留文字亮度", 70, p => p.PanelOpacity,
            (p, v) => p with { PanelOpacity = v });
        Preference(ui, "Scale", "界面缩放", "自动跟随屏幕 DPI，小窗优先适配", [0, 100, 125, 150, 175, 200],
            n => n == 0 ? "自动" : n + "%", p => p.ScalePercent, (p, v) => p with { ScalePercent = v });
    }

    private void Preference(Container card, string id, string title, string note, int[] choices, Func<int, string> display,
        Func<PresentationPreferences, int> get, Func<PresentationPreferences, int, PresentationPreferences> set)
    {
        var value = Selector(card, id, title, note, step =>
        {
            var prefs = _settings.Current;
            int next = Cycle(choices, get(prefs), step);
            _settings.Update(set(prefs, next));
            Status(title + "  " + display(next));
        });
        Sync += p => value.Text = display(get(p));
    }
}
