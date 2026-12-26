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
    private readonly HBoxContainer _tools = new() { Name = "TitleTools" };
    private readonly List<Button> _links = [];
    private int _options;
    public event Action? SettingsRequested, AuthorRequested, SystemRequested, SkipRequested;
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
        AddChild(_tools);
        Link("TitleSettings", "设置", "界面与媒体 · F2", () => SettingsRequested?.Invoke());
        Link("TitleAuthor", "工作台", "编辑本地故事工程", () => AuthorRequested?.Invoke());
        Link("TitleMore", "系统", "保存管理与退出", () => SystemRequested?.Invoke());
        Link("TitleSkip", "跳过", "跳过片头 · Esc", () => SkipRequested?.Invoke());
        Resized += Arrange;
    }

    private void Link(string name, string caption, string tip, Action action)
    {
        var button = UiButtons.Make(name, caption, tip);
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.FocusEntered += () => _selected = _buttons.IndexOf(button);
        button.Pressed += () => { if (!_suspended && IsVisibleInTree()) action(); };
        _links.Add(button);
        _tools.AddChild(button);
    }

    public void Bind(TitleOption[] menu, long revision)
    {
        if (_revision == revision && Visible) return;
        _revision = revision;
        _selected = 0;
        _held = null;
        foreach (var old in _buttons) if (old.GetParent() == _list) { _list.RemoveChild(old); old.QueueFree(); }
        _buttons.Clear();
        foreach (var option in menu)
        {
            var button = new Button { Text = option.Label, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseDefaultCursorShape = CursorShape.PointingHand };
            UiButtons.Style(button);
            button.Name = "TitleChoice" + _buttons.Count;
            button.AddThemeStyleboxOverride("normal", Ink(_buttons.Count == 0 ? "164340fc" : "11212dfa",
                _buttons.Count == 0 ? "629e8c" : "445f69"));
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
        _options = _buttons.Count;
        _buttons.AddRange(_links);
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
        float width = Math.Min(Size.X - 2 * x, Math.Max(286, 348 * scale));
        float top = compact ? 10 : Math.Max(24, Size.Y * .188f);
        float y = top + word * 1.34f;
        _word.Position = new Vector2(x - 3, top);
        _word.AddThemeFontSizeOverride("font_size", word);
        _edition.AddThemeFontSizeOverride("font_size", edition);
        _word.ResetSize();
        _edition.ResetSize();
        _edition.Position = new Vector2(x + 1, y);
        _line.Position = new Vector2(x + edition * 6.8f, y + edition * .72f);
        _line.Size = new Vector2(Math.Max(12, width - edition * 6.8f), Math.Max(1, scale));
        y += edition * (compact ? 1.9f : 3.5f);
        _port.Position = new Vector2(x, y);
        float h = Math.Max(38, 52 * scale), gap = Math.Max(5, 10 * scale);
        float toolHeight = Math.Max(34, 41 * scale), divide = compact ? 9 : 23 * scale;
        float available = Math.Max(h, Size.Y - y - toolHeight - divide - (compact ? 12 : 40 * scale));
        float full = h * _options + gap * Math.Max(0, _options - 1);
        float listHeight = Math.Min(full, available);
        _port.Size = new Vector2(width, listHeight);
        _tools.AddThemeConstantOverride("separation", compact ? 4 : (int)(7 * scale));
        foreach (var link in _links)
        {
            link.AddThemeFontSizeOverride("font_size", (int)Math.Max(13, 16 * scale));
            link.CustomMinimumSize = new Vector2(0, toolHeight);
        }
        _tools.Position = new Vector2(x, y + listHeight + divide);
        _tools.Size = new Vector2(width, toolHeight);
        _list.AddThemeConstantOverride("separation", (int)gap);
        for (int i = 0; i < _options; i++)
        {
            var button = _buttons[i];
            button.CustomMinimumSize = new Vector2(0, h);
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
