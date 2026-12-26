#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal readonly record struct SheetAction(string Id, string Caption, string Hint, Action Execute,
    bool Danger = false, string? Disabled = null);

/// <summary>Presentation-only transient sheet shared by system, command groups and confirmations.</summary>
internal sealed partial class CommandSheet : CanvasLayer
{
    private readonly ColorRect _veil = new() { Color = new Color("040b12a8"), MouseForcePassScrollEvents = false };
    private readonly PanelContainer _panel = new() { MouseForcePassScrollEvents = false };
    private readonly Label _name = new(), _detail = new();
    private readonly GridContainer _rows = new();
    private readonly ScrollContainer _port = new() { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly List<Button> _keys = [];
    private readonly LineEdit _search = new() { Name = "CommandSearch", Visible = false, ClearButtonEnabled = true,
        PlaceholderText = "搜索动作、分组或原始编号", AccessibilityName = "查找当前行动" };
    private readonly Label _empty = new() { Text = "没有匹配的行动，请更换关键词", Visible = false };
    private readonly Button _back = new() { Name = "SheetBack", Text = "返回    Esc", TooltipText = "返回上一级",
        MouseDefaultCursorShape = Control.CursorShape.PointingHand };
    private readonly HBoxContainer _footer = new();
    private Button? _action;
    private bool _confirmed;
    public event Action? BackRequested;

    public CommandSheet()
    {
        Visible = false;
        AddChild(_veil);
        _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _veil.AddChild(_panel);
        _veil.Resized += Arrange;
        // A wrapped detail can have a one-character width before the first
        // container sort. Re-centre with the measured height after that sort.
        _panel.MinimumSizeChanged += () => Callable.From(Arrange).CallDeferred();
        _veil.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
                BackRequested?.Invoke();
        };
        _panel.MouseFilter = Control.MouseFilterEnum.Stop;
        _name.ThemeTypeVariation = "FolioTitle";
        _detail.ThemeTypeVariation = "FolioNote";
        var body = new VBoxContainer();
        _panel.AddChild(body);
        body.AddThemeConstantOverride("separation", 12);
        _name.AddThemeFontSizeOverride("font_size", 24);
        _detail.AddThemeFontSizeOverride("font_size", 15);
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _port.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _rows.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _rows.AddThemeConstantOverride("h_separation", 10);
        _rows.AddThemeConstantOverride("v_separation", 9);
        body.AddChild(_name);
        body.AddChild(_detail);
        body.AddChild(_search);
        body.AddChild(_empty);
        _search.TextChanged += FilterActions;
        body.AddChild(_port);
        _port.AddChild(_rows);
        body.AddChild(_footer);
        _footer.AddChild(_back);
        _footer.AddSpacer(false);
        _back.Pressed += () => BackRequested?.Invoke();
        _back.CustomMinimumSize = new(104,39);
    }

    private string? _themeId;
    internal void SetSkin(FolioSkin skin)
    {
        if (_themeId == skin.Id) return;
        _themeId = skin.Id;
        _veil.Color = new Color(skin.Shade, .76f);
        _panel.Theme = skin.Create(FolioSkin.Body(), FolioSkin.Heading());
        _panel.AddThemeStyleboxOverride("panel", skin.Plate(skin.Solid, skin.Gold, 1, 24, 19));
    }

    public void Present(string title, string hint, bool confirm, params SheetAction[] actions)
    {
        foreach (var old in _keys)
            if (old != _back) { old.GetParent().RemoveChild(old); old.QueueFree(); }
        _keys.Clear();
        _confirmed = confirm;
        _search.Hide();
        _search.Text = "";
        _empty.Hide();
        _port.Visible = !confirm;
        _name.Text = title;
        _detail.Text = hint;
        _back.Text = confirm ? "取消    Esc" : "返回    Esc";
        _back.AccessibilityName = confirm ? "取消" : "返回";
        _rows.Columns = 2;
        _action = null;
        foreach (var item in actions)
        {
            var b = new Button { Name = item.Id, Text = item.Caption, AccessibilityName = item.Caption,
                ThemeTypeVariation = item.Danger ? "FolioDanger" : "" };
            b.CustomMinimumSize = new(106, 41);
            b.Alignment = confirm ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            b.SizeFlagsHorizontal = confirm ? Control.SizeFlags.ShrinkEnd : Control.SizeFlags.ExpandFill;
            b.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            UiButtons.Availability(b, item.Disabled == null, item.Hint, item.Disabled ?? "");
            Vector2? origin = null;
            bool cancelled = false;
            b.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } down)
                {
                    origin = down.Position;
                    cancelled = down.Canceled || down.DoubleClick;
                }
                else if (input is InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true })
                {
                    origin = null;
                    cancelled = false;
                }
                if (origin is { } start && input is InputEventMouse mouse &&
                    (mouse.Position.DistanceTo(start) > 8 || !new Rect2(Vector2.Zero, b.Size).HasPoint(mouse.Position) ||
                     mouse is InputEventMouseButton { Canceled: true } or InputEventMouseButton { ButtonIndex: not MouseButton.Left }))
                    cancelled = true;
                if (cancelled && _action == b) _action = null;
            };
            b.MouseExited += () => { if (origin.HasValue && _action == b) _action = null; };
            b.ButtonDown += () => _action = !cancelled && (confirm || ChoiceVisibility.EnsureReadable(_port, b)) ? b : null;
            b.Pressed += () =>
            {
                if (!Visible || b.Disabled || _action != b || !b.IsVisibleInTree()) return;
                _action = null;
                if (confirm || ChoiceVisibility.EnsureReadable(_port, b)) item.Execute();
            };
            b.ButtonUp += () => _action = null;
            b.FocusExited += () => _action = null;
            if (confirm) _footer.AddChild(b);
            else _rows.AddChild(b);
            _keys.Add(b);
        }
        _keys.Add(_back);
        _port.ScrollVertical = 0;
        Show();
        Arrange();
        (confirm ? _back : _keys.First(k => !k.Disabled)).GrabFocus();
    }

    public void Search(string title, params SheetAction[] actions)
    {
        Present(title, "选择即执行，按 Esc 返回。", false, actions);
        _search.Show();
        _search.GrabFocus();
    }

    private void FilterActions(string query)
    {
        _action = null;
        foreach (var b in _keys)
            if (b != _back) b.Visible = b.TooltipText.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
        _empty.Visible = !_keys.Any(k => k != _back && k.Visible);
        _port.ScrollVertical = 0;
    }

    public void Suspend(bool hidden)
    {
        _action = null;
        _veil.Visible = !hidden;
    }

    private void Arrange()
    {
        if (!Visible || _veil.Size.X < 1) return;
        var view = _veil.Size;
        int rows = _keys.Count / 2;
        var size = new Vector2(Math.Min(_confirmed ? 475 : 580, view.X - 32),
            Math.Min(_confirmed ? 196 : Math.Clamp(rows * 51 + 167,255,580), view.Y - 30));
        _panel.Size = size;
        _panel.Position = ((view - _panel.Size) * .5f).Floor();
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible || !_veil.Visible || input is not InputEventKey key) return;
        var view = GetViewport();
        if (_search.HasFocus() && _search.HasImeText()) return;
        if (_search.HasFocus() && key.Keycode is not (Key.Tab or Key.Down or Key.Up or Key.Enter or Key.KpEnter)) return;
        if (_search.HasFocus() && key.Keycode is Key.Enter or Key.KpEnter)
        {
            view.SetInputAsHandled();
            if (key.Pressed && !key.Echo)
                _keys.FirstOrDefault(k => k != _back && k.Visible && !k.Disabled)?.GrabFocus();
            return;
        }
        if (key.Keycode is Key.Enter or Key.KpEnter or Key.Space && !key.Echo &&
            view.GuiGetFocusOwner() is Button b && _keys.Contains(b))
        {
            if (!key.Pressed || b == _back || _confirmed || ChoiceVisibility.EnsureReadable(_port, b)) return;
        }
        view.SetInputAsHandled();
        if (!key.Pressed || key.Keycode is not (Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right)) return;
        var active = _keys.Where(x => x.Visible && !x.Disabled).Cast<Control>().ToList();
        if (_search.Visible) active.Insert(0, _search);
        int index = active.IndexOf(view.GuiGetFocusOwner());
        int step = key.ShiftPressed || key.Keycode is Key.Up or Key.Left ? -1 : 1;
        active[(index + active.Count + step) % active.Count].GrabFocus();
    }
}
