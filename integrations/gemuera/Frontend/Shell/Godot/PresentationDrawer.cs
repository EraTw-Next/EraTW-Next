#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>A non-pausing palette. It owns input while visible, never a game request.</summary>
internal sealed partial class PresentationDrawer : CanvasLayer
{
    private readonly ColorRect _scrim = new() { Color = new Color("040c16ab"), MouseForcePassScrollEvents = false };
    private readonly PanelContainer _panel = new() { Name = "SettingsPanel", MouseForcePassScrollEvents = false };
    private readonly List<Control> _order = [];
    private readonly HashSet<Key> _revealKeys = new(7);
    private readonly ScrollContainer _port = new()
    {
        HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true
    };
    private readonly VBoxContainer _body = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    private IPresentationSettings _settings = null!;
    private Control? _previous;
    private HSlider? _drag;
    private event Action<PresentationPreferences>? Sync;
    private double _idle;
    public event Action<bool>? OpenChanged;

    public void Bind(IPresentationSettings settings)
    {
        Layer = 90;
        Name = "PresentationDrawer";
        Visible = false;
        _settings = settings;
        SetProcess(false);
        AddChild(_scrim);
        _scrim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _scrim.AddChild(_panel);
        _scrim.Resized += Arrange;
        _scrim.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
                Close();
        };
        _panel.MouseFilter = Control.MouseFilterEnum.Stop;
        _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.RightWide);
        _panel.AddThemeStyleboxOverride("panel", Box("101e2c", "608686", 1, 0, 24, 20));
        Arrange();
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 18);
        _panel.AddChild(stack);
        var heading = Row(stack);
        heading.AddChild(Text("声音与显示", 24, "fff2d8"));
        var close = Button("SettingsClose", "收起    Esc");
        close.Pressed += Close;
        heading.AddChild(close);
        stack.AddChild(_port);
        _port.Resized += () =>
        {
            if (Visible && GetViewport().GuiGetFocusOwner() is { } owner && _body.IsAncestorOf(owner))
                ChoiceVisibility.Reveal(_port, owner);
        };
        var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        inset.AddThemeConstantOverride("margin_right", 12);
        _port.AddChild(inset);
        inset.AddChild(_body);
        _body.AddThemeConstantOverride("separation", 12);

        Section("混音");
        Slider("Master", "主音量", p => p.MasterVolume, (p, v) => p with { MasterVolume = v });
        Slider("Music", "背景音乐", p => p.BackgroundVolume, (p, v) => p with { BackgroundVolume = v });
        Slider("Media", "视频与浮窗", p => p.MediaVolume, (p, v) => p with { MediaVolume = v });
        Toggle("AutoMute", "切到其他应用时静音", p => p.MuteInBackground, (p, v) => p with { MuteInBackground = v });

        Section("窗口");
        Selector("Scale", "界面缩放", [0, 100, 125, 150, 175, 200], v => v == 0 ? "自动" : v + "%",
            p => p.ScalePercent, (p, v) => p with { ScalePercent = v });
        _body.AddChild(Text("小窗口会自动缩小界面，保留输入区。", 14, "aec3cb"));

        Section("隐私");
        Selector("Privacy", "老板键", [6, 7, 8, 9, 10, 12], v => "F" + v,
            p => p.PrivacyKey, (p, v) => p with { PrivacyKey = v });
        Toggle("Curtain", "隐藏画面时遮住正文", p => p.PrivacyCurtain, (p, v) => p with { PrivacyCurtain = v });
        _body.AddChild(Text("按一次隐藏媒体并静音，再按一次恢复。", 14, "aec3cb"));
        stack.AddChild(Text("F2  设置      F11  全屏      Ctrl + 滚轮  字号", 14, "b3dcd2"));
        _settings.Changed += Refresh;
    }

    private void Arrange() => _panel.OffsetLeft = -Math.Min(462, _scrim.Size.X);

    private static StyleBoxFlat Box(string fill, string border, int width, int radius, int x, int y)
    {
        var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border),
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    private static HBoxContainer Row(Container parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);
        return row;
    }

    private static Label Text(string title, int size = 17, string ink = "eaf0f4")
    {
        var label = new Label { Text = title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(ink));
        return label;
    }

    private void Section(string caption)
    {
        var row = Row(_body);
        var label = Text(caption, 15, "e6c88d");
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        row.AddChild(label);
        row.AddChild(new ColorRect { Color = new Color("324959"), CustomMinimumSize = new Vector2(1, 1),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
    }

    private Button Button(string id, string label)
    {
        var button = new Button { Name = id, Text = label, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        button.AddThemeStyleboxOverride("normal", Box("1c3443", "395463", 1, 6, 12, 7));
        button.AddThemeStyleboxOverride("hover", Box("28505a", "86c9c4", 1, 6, 12, 7));
        button.AddThemeStyleboxOverride("pressed", Box("226763", "a4d6c5", 1, 6, 12, 7));
        button.AddThemeStyleboxOverride("focus", Box("00000000", "edce92", 2, 6, 0, 0));
        button.AddThemeColorOverride("font_color", new Color("eaf0f4"));
        _order.Add(button);
        return button;
    }

    private void Slider(string id, string title, Func<PresentationPreferences, float> get,
        Func<PresentationPreferences, float, PresentationPreferences> set)
    {
        var row = Row(_body);
        var label = Text(title);
        label.CustomMinimumSize = new Vector2(94, 0);
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        row.AddChild(label);
        var slider = new HSlider { Name = id + "Level", AccessibilityName = title,
            MinValue = 0, MaxValue = 100, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(100, 32), Scrollable = false };
        slider.AddThemeStyleboxOverride("slider", Box("334855", "334855", 0, 3, 0, 3));
        slider.AddThemeStyleboxOverride("grabber_area", Box("64aaa1", "64aaa1", 0, 3, 0, 3));
        slider.AddThemeStyleboxOverride("grabber_area_highlight", Box("99e4ce", "99e4ce", 0, 3, 0, 3));
        _order.Add(slider);
        row.AddChild(slider);
        var value = Text("", 16, "a7e9d8");
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.CustomMinimumSize = new Vector2(55, 0);
        value.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        row.AddChild(value);
        slider.ValueChanged += v =>
        {
            if (!ChoiceVisibility.EnsureReadable(_port, slider))
            {
                slider.SetValueNoSignal(Mathf.RoundToInt(get(_settings.Current) * 100));
                InterruptDrag();
                return;
            }
            _settings.Update(set(_settings.Current, (float)(v / 100)), persist: false);
            _idle = 0;
            SetProcess(true);
        };
        slider.DragStarted += () => _drag = slider;
        slider.DragEnded += _ => { _drag = null; Save(); };
        Sync += p =>
        {
            int n = Mathf.RoundToInt(get(p) * 100);
            slider.SetValueNoSignal(n);
            value.Text = n + "%";
        };
    }

    private void Toggle(string id, string title, Func<PresentationPreferences, bool> get,
        Func<PresentationPreferences, bool, PresentationPreferences> set)
    {
        var row = Row(_body);
        row.AddChild(Text(title));
        var button = Button(id, "");
        button.ToggleMode = true;
        button.AccessibilityName = title;
        button.CustomMinimumSize = new Vector2(82, 36);
        row.AddChild(button);
        button.Toggled += enabled =>
        {
            if (ChoiceVisibility.EnsureReadable(_port, button)) _settings.Update(set(_settings.Current, enabled));
            else button.SetPressedNoSignal(get(_settings.Current));
        };
        Sync += p =>
        {
            bool enabled = get(p);
            button.SetPressedNoSignal(enabled);
            button.Text = enabled ? "已开启" : "已关闭";
        };
    }

    private void Selector(string id, string title, int[] values, Func<int, string> format,
        Func<PresentationPreferences, int> get, Func<PresentationPreferences, int, PresentationPreferences> set)
    {
        var row = Row(_body);
        row.AddChild(Text(title));
        var value = Text("");
        value.HorizontalAlignment = HorizontalAlignment.Center;
        value.CustomMinimumSize = new Vector2(64, 0);
        value.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        foreach (int step in new[] { -1, 1 })
        {
            var arrow = Button(id + (step < 0 ? "Prev" : "Next"), step < 0 ? "‹" : "›");
            arrow.CustomMinimumSize = new Vector2(40, 36);
            arrow.AccessibilityName = title + (step < 0 ? " · 上一档" : " · 下一档");
            arrow.Pressed += () =>
            {
                if (!ChoiceVisibility.EnsureReadable(_port, arrow)) return;
                var p = _settings.Current;
                int i = (Array.IndexOf(values, get(p)) + step + values.Length) % values.Length;
                _settings.Update(set(p, values[i]));
            };
            row.AddChild(arrow);
            if (step < 0) row.AddChild(value);
        }
        Sync += p => value.Text = format(get(p));
    }

    private void Refresh(PresentationPreferences next)
    {
        if (Visible) Sync?.Invoke(next);
    }

    internal void InterruptDrag()
    {
        if (_drag is not { } slider) return;
        _drag = null;
        // A curtain may consume the mouse release. Slider drops its native
        // drag on a visibility change without emitting a synthetic click.
        if (slider.IsVisibleInTree())
        {
            bool focused = slider.HasFocus();
            slider.Hide();
            slider.Show();
            if (focused) slider.GrabFocus();
        }
        Save();
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        _previous = GetViewport().GuiGetFocusOwner();
        Visible = true;
        Refresh(_settings.Current);
        OpenChanged?.Invoke(true);
        _order[1].GrabFocus();
    }

    private void Close()
    {
        if (!Visible) return;
        Save();
        Visible = false;
        OpenChanged?.Invoke(false);
        if (IsInstanceValid(_previous) && _previous!.IsVisibleInTree() && _previous.FocusMode != Control.FocusModeEnum.None)
            _previous.GrabFocus();
        _previous = null;
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible) return;
        var viewport = GetViewport();
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right })
        {
            viewport.SetInputAsHandled();
            return;
        }
        var owner = viewport.GuiGetFocusOwner();
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click &&
            _port.GetGlobalRect().HasPoint(click.Position))
        {
            foreach (var target in _order)
            {
                if (!target.GetGlobalRect().HasPoint(click.Position) || !target.IsVisibleInTree()) continue;
                if (!ChoiceVisibility.EnsureReadable(_port, target))
                {
                    target.GrabFocus();
                    viewport.SetInputAsHandled();
                }
                return;
            }
        }
        if (input is not InputEventKey key)
        {
            if (input is InputEventAction or InputEventJoypadButton && input.IsActionPressed("ui_accept") &&
                owner != null && _body.IsAncestorOf(owner) &&
                !ChoiceVisibility.EnsureReadable(_port, owner)) viewport.SetInputAsHandled();
            return;
        }
        // A reveal consumes the entire keystroke, even when the row has
        // scrolled back into view before the next repeat or release.
        if ((!key.Pressed || key.Echo) && _revealKeys.Contains(key.Keycode))
        {
            if (!key.Pressed) _revealKeys.Remove(key.Keycode);
            viewport.SetInputAsHandled();
            return;
        }
        if (key.Pressed && !key.Echo) _revealKeys.Remove(key.Keycode);
        if (key.Keycode == Key.Escape)
        {
            viewport.SetInputAsHandled();
            if (key.Pressed && !key.Echo) Close();
            return;
        }
        if (key.Keycode is Key.Tab or Key.Up or Key.Down || owner is not HSlider && key.Keycode is Key.Left or Key.Right)
        {
            viewport.SetInputAsHandled();
            if (!key.Pressed) return;
            int step = key.ShiftPressed || key.Keycode is Key.Up or Key.Left ? -1 : 1;
            _order[(_order.IndexOf(owner!) + step + _order.Count) % _order.Count].GrabFocus();
            return;
        }
        // A button already pressed while visible still needs its native
        // release. Its signal checks visibility again before applying.
        if (owner == null || !IsAncestorOf(owner) || key.Echo && owner is BaseButton ||
            key.Keycode is not (Key.Enter or Key.KpEnter or Key.Space or Key.Left or Key.Right or Key.Home or Key.End))
            viewport.SetInputAsHandled();
        else if (key.Pressed && _body.IsAncestorOf(owner) && !ChoiceVisibility.EnsureReadable(_port, owner))
        {
            _revealKeys.Add(key.Keycode);
            viewport.SetInputAsHandled();
        }
    }

    private void Save()
    {
        SetProcess(false);
        _settings.Flush();
    }

    public override void _Process(double delta)
    {
        _idle += delta;
        if (_idle >= .25) Save();
    }

    public override void _ExitTree()
    {
        if (_settings == null) return;
        _settings.Changed -= Refresh;
        Save();
    }
}
