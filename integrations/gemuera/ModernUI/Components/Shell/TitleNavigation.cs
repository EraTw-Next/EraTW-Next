#nullable enable
using System;
using Godot;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

/// <summary>Buttons are a view of one native menu. Never infer a value from a position or caption.</summary>
internal sealed partial class TitleNavigation : Control
{
    private readonly Label _word = new(), _edition = new();
    private readonly Label _seal = new() { Name = "TitleSeal", Text = "幻\n想",
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        MouseFilter = MouseFilterEnum.Ignore };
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
    private (Button Key, int Device)? _localAccept;
    private int _selected;
    private bool _suspended;
    public event Action<long, string>? Chosen;

    public TitleNavigation()
    {
        Name = "TitleNavigation";
        Hide();
        AddChild(_word);
        _word.Name = "TitleWordmark";
        AddChild(_seal);
        var lacquer = UiButtons.Box("a82932", "e68d6d", 3, 2, 2);
        _seal.AddThemeStyleboxOverride("normal", lacquer);
        _seal.AddThemeColorOverride("font_color", new Color("fff3da"));
        _seal.AddThemeFontOverride("font", new SystemFont
            { FontNames = ["KaiTi", "STKaiti", "SimSun", "serif"] });
        _seal.AddThemeConstantOverride("line_spacing", 0);
        _word.Text = "EraTW";
        _word.AddThemeFontOverride("font", new SystemFont { FontNames = ["Georgia", "Cambria", "serif"] });
        _word.AddThemeColorOverride("font_color", new Color("fff9e9"));
        _word.AddThemeColorOverride("font_shadow_color", new Color("000000db"));
        _word.AddThemeConstantOverride("shadow_offset_y", 3);
        _word.AddThemeColorOverride("font_outline_color", new Color("0c1321ce"));
        _word.AddThemeConstantOverride("outline_size", 2);
        _edition.Name = "TitleMediaStatus";
        _edition.Text = "N   E   X   T";
        _edition.AddThemeColorOverride("font_color", new Color("efca92"));
        _edition.AddThemeColorOverride("font_outline_color", new Color("070e17"));
        _edition.AddThemeConstantOverride("outline_size", 3);
        _line.Color = new Color("dbad74");
        AddChild(_edition);
        AddChild(_line);
        _line.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_port);
        _port.AddChild(_list);
        AddChild(_tools);
        Link("TitleSettings", "设置", "界面与媒体 · F2", () => SettingsRequested?.Invoke());
        Link("TitleAuthor", "工作台", "编辑本地故事工程", () => AuthorRequested?.Invoke());
        Link("TitleMore", "系统", "保存管理与退出", () => SystemRequested?.Invoke());
        Link("TitleSkip", "跳过", "跳过片头 · Esc", () => SkipRequested?.Invoke());
        // Bind lays out the menu after Show, including resizes during play.
        Resized += () => { if (Visible) Arrange(); };
        // Font fallback and CJK glyph shaping can settle after the first sort.
        // Follow the actual title extent on both enlargement and contraction.
        _word.Resized += PlaceMark;
        _seal.Resized += PlaceMark;
        _edition.Resized += PlaceMark;
    }

    private void Link(string name, string caption, string tip, Action action)
    {
        var button = UiButtons.Make(name, caption, tip);
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.AddThemeStyleboxOverride("normal", UiButtons.Box("101925ee", "766450", 4, 4, 2));
        button.AddThemeStyleboxOverride("hover", UiButtons.Box("5d3038", "d59874", 4, 4, 2));
        button.AddThemeStyleboxOverride("focus", UiButtons.Box("00000000", "efc180", 4, 4, 2, 2));
        button.AddThemeStyleboxOverride("pressed", UiButtons.Box("7e2631", "ffce92", 4, 4, 2));
        button.AddThemeColorOverride("font_color", new Color("f2dcc3"));
        button.FocusEntered += () =>
        {
            int index = _buttons.IndexOf(button);
            if (index >= 0) _selected = index;
        };
        button.Pressed += () => { if (!_suspended && IsVisibleInTree()) action(); };
        button.FocusExited += () => _localAccept = null;
        _links.Add(button);
        _tools.AddChild(button);
    }

    internal void SetClipNotice(string? guidance)
    {
        // Reuse the subtitle row so late failures never cover a live choice.
        _edition.Text = guidance == null ? "N   E   X   T" : "指定视频未播放 · " + guidance;
        if (Visible) Arrange();
    }

    internal void AllowSkip(bool enabled)
    {
        var skip = _links[^1];
        if (skip.Visible == enabled) return;
        skip.Visible = enabled;
        if (!Visible) return;
        if (enabled) _buttons.Add(skip);
        else if (_buttons.Remove(skip) && _selected >= _buttons.Count)
        {
            _selected = 0;
            RestoreFocus();
        }
    }

    public void Bind(TitleOption[] menu, long revision)
    {
        if (_revision == revision && Visible) return;
        _revision = revision;
        _selected = 0;
        _held = null;
        _localAccept = null;
        foreach (var old in _buttons) if (old.GetParent() == _list) { _list.RemoveChild(old); old.QueueFree(); }
        _buttons.Clear();
        foreach (var option in menu)
        {
            var button = new Button { Text = option.Label, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseDefaultCursorShape = CursorShape.PointingHand };
            UiButtons.Style(button);
            button.Name = "TitleChoice" + _buttons.Count;
            bool primary = _buttons.Count == 0;
            button.AddThemeStyleboxOverride("normal", primary
                ? Ink("862b37f7", "cf835f") : Ink("111c2cf5", "92714f"));
            button.AddThemeStyleboxOverride("hover", Ink(primary ? "a83642" : "293447", "f3cb84"));
            button.AddThemeStyleboxOverride("pressed", Ink("591d29", "ffd7a3"));
            button.AddThemeStyleboxOverride("focus", UiButtons.Box("00000000", "ffdb96", 0, 0, 2, 2));
            button.AddThemeColorOverride("font_color", new Color("fff4e0"));
            int index = _buttons.Count;
            button.FocusEntered += () => _selected = index;
            button.FocusExited += () => _localAccept = null;
            UiButtons.GuardPress(button,
                () => _held = !_suspended && ChoiceVisibility.EnsureReadable(_port, button) ? button : null,
                () => { if (_held == button) _held = null; });
            button.Pressed += () =>
            {
                if (_held != button || !IsVisibleInTree() || _revision != revision) return;
                _held = null;
                if (!_suspended && ChoiceVisibility.EnsureReadable(_port, button))
                    Chosen?.Invoke(revision, option.Value);
            };
            _buttons.Add(button);
            _list.AddChild(button);
        }
        _options = _buttons.Count;
        foreach (var link in _links) if (link.Visible) _buttons.Add(link);
        Show();
        Arrange();
        _port.ScrollVertical = 0;
        RestoreFocus();
    }

    internal void Suspend(bool suspended)
    {
        _localAccept = null;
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
        if (input is InputEventJoypadButton pad && UiButtons.LocalPadAccept(pad))
        {
            var held = _localAccept;
            _localAccept = null;
            if (pad.IsCanceled() || current.Disabled || !current.IsVisibleInTree() ||
                _selected < _options && !ChoiceVisibility.EnsureReadable(_port, current)) return true;
            if (pad.Pressed) _localAccept = (current, pad.Device);
            else if (held == (current, pad.Device))
            {
                // Reuse the button's bound revision and value. Tools have
                // their own local handlers and never select a native choice.
                if (_selected < _options) _held = current;
                current.EmitSignal(BaseButton.SignalName.Pressed);
            }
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
        _localAccept = null;
        _revision = -1;
        _selected = 0;
        Hide();
    }

    private void PlaceMark()
    {
        if (Size.X < 1 || Size.Y < 1) return;
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .65f, 3);
        var x = _word.Position.X + 3;
        float width = Math.Min(Size.X - 2 * x, Math.Max(286, 348 * scale));
        _seal.Position = new Vector2(_word.Position.X + _word.Size.X + 12 * scale,
            _word.Position.Y + (_word.Size.Y - _seal.Size.Y) * .5f);
        _seal.Visible = _seal.Position.X + _seal.Size.X <= x + width;
        _line.Position = new Vector2(x + _edition.Size.X + 18 * scale, _edition.Position.Y + _edition.Size.Y * .5f);
        _line.Size = new Vector2(Math.Max(12, x + width - _line.Position.X), Math.Max(1, scale));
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
        _seal.AddThemeFontSizeOverride("font_size", Math.Max(12, word / 5));
        _seal.ResetSize();
        _edition.Position = new Vector2(x + 1, y);
        PlaceMark();
        QueueRedraw();
        y += edition * (compact ? 1.9f : 3.5f);
        _port.Position = new Vector2(x, y);
        float h = Math.Max(38, 52 * scale), gap = Math.Max(5, 10 * scale);
        float toolHeight = Math.Max(34, 41 * scale), divide = compact ? 9 : 23 * scale;
        float available = Math.Max(h, Size.Y - y - toolHeight - divide - (compact ? 12 : 40 * scale));
        // A VBox rounds each row independently. Fractional text and DPI
        // changes must not introduce a one-pixel scrollbar on short menus.
        _list.AddThemeConstantOverride("separation", (int)gap);
        float full = (int)gap * Math.Max(0, _options - 1);
        for (int i = 0; i < _options; i++)
        {
            var button = _buttons[i];
            button.CustomMinimumSize = new Vector2(0, Mathf.Ceil(h));
            button.AddThemeFontSizeOverride("font_size", type);
            full += Mathf.Ceil(button.GetCombinedMinimumSize().Y);
        }
        full = Math.Max(full, Mathf.Ceil(_list.GetCombinedMinimumSize().Y));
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
    }

    public override void _Draw()
    {
        if (_line.Size.X <= 0) return;
        var focus = _line.Position + new Vector2(_line.Size.X, _line.Size.Y / 2);
        float unit = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .65f, 3);
        // Interlocking lozenges finish the gold rule like a scroll clasp.
        for (int i = 0; i < 2; ++i)
        {
            var center = focus - new Vector2(i * 11 * unit, 0);
            var dx = new Vector2(6 * unit, 0);
            var dy = new Vector2(0, 6 * unit);
            DrawLine(center - dx, center - dy, _line.Color, unit, true);
            DrawLine(center - dy, center + dx, _line.Color, unit, true);
            DrawLine(center + dx, center + dy, _line.Color, unit, true);
            DrawLine(center + dy, center - dx, _line.Color, unit, true);
        }
        DrawCircle(focus, 2.7f * unit, new Color("c84943"));
    }

    private static StyleBoxFlat Ink(string color, string edge)
    {
        var panel = new StyleBoxFlat { BgColor = new Color(color), BorderColor = new Color(edge),
            ContentMarginLeft = 18, ContentMarginRight = 14, ContentMarginTop = 6, ContentMarginBottom = 6 };
        panel.SetBorderWidthAll(1);
        panel.SetCornerRadiusAll(2);
        panel.BorderWidthLeft = 4;
        return panel;
    }
}
