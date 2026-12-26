#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class FloatingArtWindow : Control
{
    private readonly ScrollContainer _scroll = new() { MouseForcePassScrollEvents = false };
    private readonly Button _shrink, _grow;
    private WindowMediaLayout _layout = WindowMediaLayout.Default;
    private Rect2? _safe;
    private Rect2 _area;
    private bool _presented;
    private (Vector2 Anchor, WindowMediaLayout Initial)? _grab;

    public Label Content { get; } = new()
    {
        AutowrapMode = TextServer.AutowrapMode.Off, AccessibilityName = "等宽字符画",
        MouseFilter = MouseFilterEnum.Ignore
    };
    public Button Dismiss { get; }
    public event Action<WindowMediaLayout>? LayoutChanged;

    public FloatingArtWindow()
    {
        Name = "CharacterArtPopup";
        ZIndex = 30;
        Visible = false;
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        Theme = new Theme { DefaultFont = new SystemFont
            { FontNames = ["Noto Sans CJK SC", "Microsoft YaHei UI", "PingFang SC", "sans-serif"] } };

        var panel = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        var ink = new StyleBoxFlat { BgColor = new Color("0f1923"), BorderColor = new Color("ac8656") };
        ink.SetBorderWidthAll(1);
        ink.SetCornerRadiusAll(8);
        panel.AddThemeStyleboxOverride("panel", ink);
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var header = new Panel { MouseDefaultCursorShape = CursorShape.Move,
            TooltipText = "拖动标题停靠 · 滚轮缩放窗口" };
        header.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("172128"),
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7 });
        AddChild(header);
        header.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        header.OffsetLeft = header.OffsetTop = 1;
        header.OffsetRight = -1;
        header.OffsetBottom = 36;
        header.GuiInput += OnTitleInput;
        var title = new Label
        {
            Text = "字符画", Position = new Vector2(12, 0), Size = new Vector2(56, 35),
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", new Color("e4bc7d"));
        header.AddChild(title);
        _shrink = ActionButton("Shrink", "−", "缩小字符画窗口", 30);
        _grow = ActionButton("Grow", "+", "放大字符画窗口", 30);
        _shrink.Pressed += () => Zoom(-.1f);
        _grow.Pressed += () => Zoom(.1f);
        Dismiss = ActionButton("Close", "关闭", "关闭字符画，不推进剧情", 56);

        AddChild(_scroll);
        _scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _scroll.OffsetLeft = 9;
        _scroll.OffsetTop = 42;
        _scroll.OffsetRight = _scroll.OffsetBottom = -9;
        _scroll.FocusMode = _scroll.GetHScrollBar().FocusMode = _scroll.GetVScrollBar().FocusMode = FocusModeEnum.None;
        var mono = new SystemFont {
            FontNames = ["Sarasa Mono SC", "Noto Sans Mono CJK SC", "Consolas", "MS Gothic", "monospace"] };
        // Character art needs contiguous rows. CJK fallback fonts can have
        // much taller metrics at the same point size. Fit a standard 17-row
        // page in the 369 px body and keep long pages scrollable.
        int pixels = 16;
        while (pixels > 12 && Math.Ceiling(mono.GetHeight(pixels)) * 17 > 369) --pixels;
        Content.AddThemeFontOverride("font", mono);
        Content.AddThemeFontSizeOverride("font_size", pixels);
        Content.AddThemeConstantOverride("line_spacing", 0);
        Content.AddThemeColorOverride("font_color", new Color("f5e6cc"));
        _scroll.AddChild(Content);
        VisibilityChanged += () => { if (!IsVisibleInTree()) CancelDrag(); };
    }

    private Button ActionButton(string name, string text, string tip, int width)
    {
        var button = new Button
        {
            Name = name, Text = text, TooltipText = tip, AccessibilityName = tip,
            FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand
        };
        UiButtons.Compact(button);
        button.Size = new(width, 28);
        button.AddThemeColorOverride("font_color", new Color("f5e6cc"));
        button.AddThemeColorOverride("font_hover_color", new Color("ffd489"));
        button.AddThemeColorOverride("font_pressed_color", new Color("e9b563"));
        AddChild(button);
        return button;
    }

    public override void _EnterTree()
    {
        if (GetParentControl() is { } parent) parent.Resized += Reflow;
        new FloatingDraftFocus().Bind(this);
        Reflow();
    }

    public override void _ExitTree()
    {
        if (GetParentControl() is { } parent) parent.Resized -= Reflow;
        _grab = null;
    }

    public void ResetScroll() => _scroll.ScrollHorizontal = _scroll.ScrollVertical = 0;

    public void SetPresented(bool visible)
    {
        if (_presented == visible) return;
        _presented = visible;
        Reflow();
    }

    public void SetLayout(WindowMediaLayout layout)
    {
        _layout = layout.Normalized();
        Reflow();
    }

    public void SetSafeArea(Rect2 area)
    {
        if (_safe == area) return;
        _safe = area;
        Reflow();
    }

    private void Reflow()
    {
        if (!IsInsideTree()) return;
        var bounds = new Rect2(Vector2.Zero, GetParentAreaSize());
        _area = _safe?.Intersection(bounds) ?? bounds;
        if (!_presented || _area.Size.X < LayoutRequest.ArtMinWidth || _area.Size.Y < LayoutRequest.ArtMinHeight)
        {
            Hide();
            return;
        }
        var rect = FloatingGeometry.Place(_area, FloatingGeometry.Art(_layout));
        Position = rect.Position;
        Size = rect.Size;
        Modulate = new Color(1, 1, 1, _layout.Opacity);
        _shrink.Position = new Vector2(Size.X - 124, 4);
        _grow.Position = new Vector2(Size.X - 94, 4);
        Dismiss.Position = new Vector2(Size.X - 64, 4);
        Show();
    }

    private void Zoom(float delta)
    {
        var previous = _layout;
        SetLayout(_layout with { Scale = _layout.Scale + delta });
        if (previous != _layout) LayoutChanged?.Invoke(_layout);
    }

    internal void CancelDrag()
    {
        if (_grab is not { } active) return;
        _grab = null;
        SetLayout(active.Initial);
    }

    private void OnTitleInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            if (click.Pressed) _grab = (click.Position, _layout);
            else if (_grab is { } drag)
            {
                _grab = null;
                if (drag.Initial != _layout) LayoutChanged?.Invoke(_layout);
            }
        }
        else if (input is InputEventMouseMotion motion && _grab is { } active)
        {
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0) CancelDrag();
            else SetLayout(FloatingGeometry.Drag(_area, GetRect(), motion.Position - active.Anchor, _layout));
        }
        else if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? .1f : -.1f);
        else return;
        AcceptEvent();
    }
}
