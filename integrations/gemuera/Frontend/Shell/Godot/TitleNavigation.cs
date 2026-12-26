#nullable enable
using System;
using Godot;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

/// <summary>Buttons are a view of one native menu. Never infer a value from a position or caption.</summary>
internal sealed partial class TitleNavigation : Control
{
    private readonly Label _word = new(), _edition = new();
    private readonly ColorRect _line = new();
    private readonly ScrollContainer _port = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        FollowFocus = true };
    private readonly VBoxContainer _list = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<Button> _buttons = new();
    private long _revision = -1;
    private Button? _held;
    private int _selected;
    private bool _suspended;
    public event Action<long, string>? Chosen;

    public TitleNavigation()
    {
        Name = "TitleNavigation";
        AddChild(_word);
        _word.Text = "EraTW";
        _word.AddThemeFontOverride("font", new SystemFont { FontNames = ["Georgia", "Cambria", "serif"] });
        _word.AddThemeColorOverride("font_color", new Color("fff9e9"));
        _word.AddThemeColorOverride("font_shadow_color", new Color("000000db"));
        _word.AddThemeConstantOverride("shadow_offset_y", 3);
        _word.AddThemeColorOverride("font_outline_color", new Color("0c1321ce"));
        _word.AddThemeConstantOverride("outline_size", 2);
        _edition.Text = "N  E  X  T";
        _edition.AddThemeColorOverride("font_color", new Color("efca92"));
        _edition.AddThemeColorOverride("font_outline_color", new Color("070e17"));
        _edition.AddThemeConstantOverride("outline_size", 3);
        _line.Color = new Color("dbad74");
        AddChild(_edition);
        AddChild(_line);
        AddChild(_port);
        _port.AddChild(_list);
        Resized += Arrange;
    }

    public void Bind(TitleOption[] menu, long revision)
    {
        if (_revision == revision && Visible) return;
        _revision = revision;
        _selected = 0;
        _held = null;
        foreach (var old in _buttons) { _list.RemoveChild(old); old.QueueFree(); }
        _buttons.Clear();
        foreach (var option in menu)
        {
            var button = new Button { Text = option.Label, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseDefaultCursorShape = CursorShape.PointingHand };
            button.AddThemeColorOverride("font_color", new Color("fff9ed"));
            button.AddThemeColorOverride("font_hover_color", Colors.White);
            button.AddThemeColorOverride("font_pressed_color", Colors.White);
            button.AddThemeColorOverride("font_focus_color", Colors.White);
            button.AddThemeStyleboxOverride("normal", Ink("101a27e8", "b09c764a"));
            button.AddThemeStyleboxOverride("hover", Ink("303c4afa", "ffe3af"));
            button.AddThemeStyleboxOverride("pressed", Ink("67342d", "ffc790"));
            button.AddThemeStyleboxOverride("focus", Ink("00000000", "f9ca85"));
            int index = _buttons.Count;
            button.FocusEntered += () => _selected = index;
            button.FocusExited += () => { if (_held == button) _held = null; };
            button.ButtonDown += () => _held = !_suspended && ChoiceVisibility.EnsureReadable(_port, button)
                ? button : null;
            button.Pressed += () =>
            {
                if (_held != button || !IsVisibleInTree() || _revision != revision) return;
                _held = null;
                if (!_suspended && ChoiceVisibility.EnsureReadable(_port, button))
                    Chosen?.Invoke(revision, option.Value);
            };
            button.ButtonUp += () => _held = null;
            _buttons.Add(button);
            _list.AddChild(button);
        }
        Show();
        Arrange();
        _port.ScrollVertical = 0;
        RestoreFocus();
    }

    internal void Suspend(bool suspended)
    {
        _suspended = suspended;
        _held = null;
        if (!suspended) RestoreFocus();
    }

    private void RestoreFocus()
    {
        if (!_suspended && IsVisibleInTree() && _buttons.Count != 0) _buttons[_selected].GrabFocus();
    }

    // Keep keyboard and controller navigation within the displayed native menu.
    // Only its own focused button can receive the original ui_accept pair.
    internal bool Capture(InputEvent input)
    {
        if (_suspended || !IsVisibleInTree() || _buttons.Count == 0) return true;
        var current = _buttons[_selected];
        if (!current.HasFocus())
        {
            RestoreFocus();
            return true;
        }
        if (input.IsAction("ui_accept", true)) return input.IsEcho();
        bool previous = input.IsActionPressed("ui_focus_prev", true) ||
            input.IsActionPressed("ui_up", true) || input.IsActionPressed("ui_left", true);
        if (previous || input.IsActionPressed("ui_focus_next", true) ||
            input.IsActionPressed("ui_down", true) || input.IsActionPressed("ui_right", true))
        {
            _held = null;
            _buttons[(_selected + (previous ? -1 : 1) + _buttons.Count) % _buttons.Count].GrabFocus();
        }
        return true;
    }

    public void Reset()
    {
        _held = null;
        _revision = -1;
        Hide();
    }

    public void Arrange()
    {
        if (Size.X < 1 || Size.Y < 1) return;
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .65f, 3);
        float x = Math.Min(Size.X * .094f, 150 * scale);
        bool compact = Size.Y < 390 || Size.X < 480;
        int type = (int)(Math.Max(16, 22 * scale));
        int word = (int)((compact ? 52 : 84) * scale);
        int edition = (int)Math.Max(12, 16 * scale);
        float width = Math.Min(Size.X - 2 * x, Math.Max(230, 314 * scale));
        float top = compact ? 10 : Math.Max(24, Size.Y * .23f);
        float y = top + word * 1.34f;
        _word.Position = new Vector2(x - 3, top);
        _word.AddThemeFontSizeOverride("font_size", word);
        _edition.AddThemeFontSizeOverride("font_size", edition);
        _edition.Position = new Vector2(x + 1, y);
        _line.Position = new Vector2(x + edition * 6.8f, y + edition * .72f);
        _line.Size = new Vector2(Math.Max(12, width - edition * 6.8f), Math.Max(1, scale));
        y += edition * (compact ? 1.9f : 3.5f);
        _port.Position = new Vector2(x, y);
        _port.Size = new Vector2(width, Math.Max(42, Size.Y - y - Math.Max(58, 74 * scale)));
        _list.AddThemeConstantOverride("separation", (int)Math.Max(5, 10 * scale));
        foreach (var button in _buttons)
        {
            button.CustomMinimumSize = new Vector2(0, Math.Max(38, 52 * scale));
            button.AddThemeFontSizeOverride("font_size", type);
        }
    }

    private static StyleBoxFlat Ink(string color, string edge)
    {
        var panel = new StyleBoxFlat { BgColor = new Color(color), BorderColor = new Color(edge),
            ContentMarginLeft = 18, ContentMarginRight = 14, ContentMarginTop = 6, ContentMarginBottom = 6 };
        panel.SetBorderWidthAll(1);
        panel.SetCornerRadiusAll(5);
        return panel;
    }
}
