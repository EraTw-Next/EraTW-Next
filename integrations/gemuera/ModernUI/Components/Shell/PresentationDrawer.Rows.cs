#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private static StyleBoxFlat Box(string fill, string edge, int width, int radius, int x, int y)
        => UiButtons.Box(fill, edge, x, y, radius, width);

    private static VBoxContainer Column(Container parent)
    {
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 12);
        parent.AddChild(stack);
        return stack;
    }

    private static HBoxContainer Row(Container parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 9);
        parent.AddChild(row);
        return row;
    }

    private static void Rule(Container parent) => parent.AddChild(new ColorRect
    {
        Color = new Color("304d56"), CustomMinimumSize = new(1, 1),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
    });

    private static Label Text(string caption, int size = 17, string ink = "edf6f2")
    {
        var label = new Label { Text = caption, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(ink));
        return label;
    }

    private VBoxContainer Card(int page, string caption, string? id = null)
    {
        var panel = new PanelContainer();
        var style = Box("132c33", "305059", 1, 8, 18, 14);
        panel.AddThemeStyleboxOverride("panel", style);
        _pages[page].AddChild(panel);
        AddSection(page, caption, panel, id);
        var list = Column(panel);
        var heading = Row(list);
        var title = Text(caption, 18, "f1d398");
        heading.AddChild(new ColorRect { Color = new Color("d0aa74"), CustomMinimumSize = new(3, 14),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        heading.AddChild(title);
        Rule(heading);
        Fit += small =>
        {
            style.ContentMarginLeft = style.ContentMarginRight = small ? 10 : 20;
            style.ContentMarginTop = style.ContentMarginBottom = small ? 8 : 16;
            list.AddThemeConstantOverride("separation", small ? 6 : 10);
        };
        return list;
    }

    private HBoxContainer Field(Container card, string title, string note, Func<string?>? lockedReason = null)
    {
        if (card.GetChildCount() > 1) Rule(card);
        var row = Row(card);
        var copy = Column(row);
        copy.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        copy.AddThemeConstantOverride("separation", 1);
        var label = Text(title);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        copy.AddChild(label);
        var description = Text(note, 14, "b7cdd2");
        description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        copy.AddChild(description);
        if (lockedReason != null)
            SyncBackend += _ =>
            {
                if (!card.IsVisibleInTree()) return;
                var reason = lockedReason();
                bool limited = !string.IsNullOrEmpty(reason);
                description.Text = limited ? "受限 · " + reason : note;
                description.AddThemeColorOverride("font_color", new Color(limited ? "dfbd94" : "b7cdd2"));
            };
        Fit += small =>
        {
            label.AddThemeFontSizeOverride("font_size", small ? 16 : 18);
            description.AddThemeFontSizeOverride("font_size", small ? 13 : 15);
        };
        return row;
    }

    private static Label Badge(Container row, string value, int width)
    {
        var panel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new(width, 34) };
        panel.AddThemeStyleboxOverride("panel", Box("0b222b", "34565c", 1, 5, 8, 3));
        row.AddChild(panel);
        var label = Text(value, 16, "a8edda");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        return label;
    }

    private Button ActionButton(Container parent, string id, string caption, Action apply, bool toggle = false)
    {
        var button = new Button { Name = id, Text = caption, ToggleMode = toggle, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        UiButtons.Style(button);
        Fit += small => button.AddThemeFontSizeOverride("font_size", small ? 15 : 17);
        button.Pressed += () =>
        {
            if (ReadyToChange(button)) apply();
            else if (button.ToggleMode) { Refresh(_settings.Current); RefreshBackend(); }
        };
        _order.Add(button);
        parent.AddChild(button);
        return button;
    }

    private void ToggleSetting(Container card, string id, string title, string note, Func<PresentationPreferences, bool> get,
        Func<PresentationPreferences, bool, PresentationPreferences> set)
    {
        var button = ActionButton(Field(card, title, note), id, "", () =>
        {
            var prefs = _settings.Current;
            _settings.Update(set(prefs, !get(prefs)));
            Status(title + (get(_settings.Current) ? "已开启" : "已关闭"));
        }, toggle: true);
        button.AccessibilityName = title;
        button.AccessibilityDescription = button.TooltipText = note;
        button.CustomMinimumSize = new(100, 36);
        Sync += prefs =>
        {
            button.SetPressedNoSignal(get(prefs));
            button.Text = get(prefs) ? "已开启" : "已关闭";
        };
    }

    private Label Selector(Container card, string id, string title, string note, Action<int> adjust,
        Func<string?>? lockedReason = null)
    {
        var row = Field(card, title, note, lockedReason);
        void Arrow(int step)
        {
            var button = ActionButton(row, id + (step < 0 ? "Prev" : "Next"), step < 0 ? "−" : "+", () => adjust(step));
            button.AccessibilityName = title + (step < 0 ? " · 上一档" : " · 下一档");
            button.AccessibilityDescription = button.TooltipText = note;
            button.CustomMinimumSize = new(40, 36);
            _steps.Add(button, adjust);
        }
        Arrow(-1);
        var value = Badge(row, "", 86);
        Arrow(1);
        return value;
    }

    private HBoxContainer Slider(Container card, string id, string title, string note, int minimum,
        Func<PresentationPreferences, int> get, Func<PresentationPreferences, int, PresentationPreferences> set, int maximum = 100)
    {
        var row = Field(card, title, note);
        var slider = new HSlider { Name = id + "Level", AccessibilityName = title,
            MinValue = minimum, MaxValue = maximum, Step = 1, Scrollable = false, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        slider.AccessibilityDescription = slider.TooltipText = note;
        Fit += small => slider.CustomMinimumSize = new(small ? 112 : 196, 36);
        slider.AddThemeStyleboxOverride("slider", Box("45616b", "45616b", 0, 3, 0, 3));
        slider.AddThemeStyleboxOverride("grabber_area", Box("71b7ae", "71b7ae", 0, 3, 0, 3));
        slider.AddThemeStyleboxOverride("grabber_area_highlight", Box("a1ead6", "a1ead6", 0, 3, 0, 3));
        slider.AddThemeStyleboxOverride("focus", Box("00000000", "edce92", 2, 5, 0, 0));
        _order.Add(slider);
        row.AddChild(slider);
        var badge = Badge(row, "", 64);
        slider.ValueChanged += value =>
        {
            if (!ReadyToChange(slider))
            {
                slider.SetValueNoSignal(get(_settings.Current));
                InterruptDrag();
                return;
            }
            _settings.Update(set(_settings.Current, (int)value), persist: false);
            _status.Text = _lastStatus = $"{title}  {badge.Text}";
            _idle = 0;
            SetProcess(true);
        };
        slider.DragStarted += () => _drag = slider;
        slider.DragEnded += _ => { _drag = null; Save(); };
        Sync += prefs =>
        {
            int n = get(prefs);
            slider.SetValueNoSignal(n);
            badge.Text = n + "%";
        };
        return row;
    }
}
