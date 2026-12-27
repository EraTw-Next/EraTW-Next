#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>UI-thread overlay. Each epoch admits one open, including an unsuccessful one.</summary>
internal sealed partial class SceneMediaWindow : Control, IWindowMediaPlayer<SnakeMedia>
{
    private readonly MediaSurface _surface = new();
    private bool _claimed, _enabled = true, _muted;
    private float _volume = 1;
    // No safe rectangle means no permission to cover the scroll or its controls.
    private Rect2 _safe;
    private Rect2 _area;
    private (Vector2 Anchor, WindowMediaLayout Initial)? _grab;
    private readonly Button _opacity, _mute, _close, _smaller, _larger;
    private readonly Label _title;
    private bool _fits;
    private WindowMediaLayout _layout = WindowMediaLayout.Default;

    public long Epoch { get; private set; } = -1;
    public bool IsPlaying { get; private set; }
    public bool NeedsSpace => _enabled && (IsPlaying || IsProcessing());
    public event Action<WindowMediaLayout>? LayoutChanged;
    public event Action<bool>? MuteChanged;
    public event Action<string>? PlaybackFailed;
    internal event Action? FocusLostOnFailure;

    public SceneMediaWindow()
    {
        Name = "SceneMediaWindow";
        Visible = false;
        ClipContents = true;
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        ProcessPriority = 1; // Check the first texture after the surface pumps this frame.
        SetProcess(false);
        TooltipText = "拖动浮窗，靠近边缘停靠 · 滚轮缩放";
        MouseDefaultCursorShape = CursorShape.Move;
        Theme = new Theme { DefaultFont = new SystemFont
            { FontNames = ["Noto Sans CJK SC", "Microsoft YaHei UI", "PingFang SC", "sans-serif"] } };
        var header = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        var paper = new StyleBoxFlat { BgColor = new Color("161e2c"), BorderColor = new Color("b88557"), BorderWidthTop = 2, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3 };
        header.AddThemeStyleboxOverride("panel", paper);
        AddChild(header);
        header.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        header.OffsetBottom = 36;
        var title = _title = new Label
        {
            Text = "映像", Position = new Vector2(14, 0), Size = new Vector2(44, 36),
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", new Color("e4bc7d"));
        AddChild(title);
        var frame = new Panel { Name = "Frame", MouseFilter = MouseFilterEnum.Ignore };
        var ink = new StyleBoxFlat { BgColor = new Color("13222df0"), BorderColor = new Color("ac8656") };
        ink.DrawCenter = false;
        ink.SetBorderWidthAll(1);
        ink.SetCornerRadiusAll(3);
        frame.AddThemeStyleboxOverride("panel", ink);
        AddChild(frame);
        MoveChild(frame, 0);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_surface);
        _surface.Position = new Vector2(5, 36);
        _smaller = ActionButton("Shrink", "−", "缩小映像", () => Zoom(-.1f), 30);
        _larger = ActionButton("Grow", "+", "放大映像", () => Zoom(.1f), 30);
        _opacity = ActionButton("Opacity", "透明", "循环调整画面透明度", () =>
            ChangeLayout(_layout with { Opacity = _layout.Opacity switch
                { > .8f => .7f, > .55f => .45f, _ => 1f } }));
        _mute = ActionButton("Mute", "片段静音", "仅切换映像的声音，保留其他声音", () =>
        {
            SetMuted(!_muted);
            MuteChanged?.Invoke(_muted);
        });
        _mute.Size = new(68, 28);
        _mute.ToggleMode = true;
        _close = ActionButton("Close", "关闭", "停止播放并关闭浮窗", Stop);
        VisibilityChanged += SyncAudio;
        _surface.Failed += error =>
        {
            // Hiding the controls clears GUI focus synchronously.
            bool focused = IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is { } owner &&
                IsAncestorOf(owner);
            Stop();
            if (focused && GetViewport().GuiGetFocusOwner() == null) FocusLostOnFailure?.Invoke();
            PlaybackFailed?.Invoke(error);
        };
    }

    private void Zoom(float step) => ChangeLayout(_layout with { Scale = _layout.Scale + step });

    private Button ActionButton(string name, string text, string tip, Action action, int width = 42)
    {
        var button = new Button
        {
            Name = name, Text = text, TooltipText = tip, AccessibilityName = tip, FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        UiButtons.Compact(button);
        button.AddThemeStyleboxOverride("normal", UiButtons.Box(
            name == "Close" ? "752939" : "242b39", name == "Close" ? "a65d58" : "645a52", 2, 2, 2));
        button.AddThemeStyleboxOverride("hover", UiButtons.Box("55343b", "d49b67", 2, 2, 2));
        button.Size = new(width, 28);
        button.AddThemeColorOverride("font_color", new Color("f5e6cc"));
        button.AddThemeColorOverride("font_hover_color", new Color("ffd489"));
        button.AddThemeColorOverride("font_pressed_color", new Color("e9b563"));
        button.Pressed += () => { if (IsVisibleInTree() && IsPlaying) action(); };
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
        Stop();
    }

    public bool Play(string path, long epoch)
    {
        if (epoch < 0 || epoch < Epoch) return false;
        InvalidateEpoch(epoch);
        if (_claimed) return false;
        _claimed = true;
        _surface.SetGain(_volume, true);
        _surface.Play(path);
        SetProcess(true);
        return true;
    }

    public override void _Process(double delta)
    {
        if (!PumpSnake() || _surface.FrameIndex < 0) return;
        IsPlaying = true;
        SetProcess(false);
        Refresh();
    }

    public void InvalidateEpoch(long epoch)
    {
        if (epoch <= Epoch) return;
        Stop();
        Epoch = epoch;
        _claimed = false;
    }

    public void Stop()
    {
        _claimed = true;
        SetProcess(false);
        IsPlaying = false;
        Refresh();
        _surface.Stop();
        ReleaseSnake();
    }

    void IWindowMediaPlayer.SetVisible(bool visible)
    {
        _enabled = visible;
        Refresh();
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
        _mute.Text = muted ? "片段有声" : "片段静音";
        _mute.SetPressedNoSignal(muted);
        Refresh();
    }

    public void SetVolume(float volume)
    {
        _volume = float.IsFinite(volume) ? Math.Clamp(volume, 0, 1) : 0;
        Refresh();
    }

    private void Refresh()
    {
        Visible = _enabled && _fits && IsPlaying;
        SyncAudio();
    }

    private void SyncAudio()
    {
        bool shown = IsVisibleInTree();
        if (!shown) CancelDrag();
        _surface.SetGain(_volume, _muted || !shown);
    }

    public System.Threading.Tasks.Task ShutdownAsync()
    {
        Stop();
        return System.Threading.Tasks.Task.WhenAll(_surface.ShutdownAsync(), _releasing);
    }

    public void SetSafeArea(Rect2 area)
    {
        if (_safe == area) return;
        _safe = area;
        if (_grab != null) CancelDrag();
        Reflow();
    }

    public void SetLayout(WindowMediaLayout layout)
    {
        _layout = layout.Normalized();
        Reflow();
    }

    private void Reflow()
    {
        if (!IsInsideTree()) return;
        var bounds = new Rect2(Vector2.Zero, GetParentAreaSize());
        _area = _safe.Intersection(bounds);
        var area = _area;
        _fits = area.Size.X >= LayoutRequest.MediaMinWidth && area.Size.Y >= LayoutRequest.MediaMinHeight;
        if (_fits)
        {
            var rect = FloatingGeometry.Place(area, FloatingGeometry.Media(_layout));
            float width = rect.Size.X;
            Position = rect.Position;
            Size = rect.Size;
            _surface.Size = Size - new Vector2(10, 41);
            _surface.Modulate = new Color(1, 1, 1, _layout.Opacity);
            _title.Visible = width >= 290;
            _smaller.Position = new(width - 230, 4);
            _larger.Position = new(width - 198, 4);
            _opacity.Position = new(width - 166, 4);
            _mute.Position = new(width - 121, 4);
            _close.Position = new(width - 48, 4);
        }
        Refresh();
    }

    private void ChangeLayout(WindowMediaLayout layout)
    {
        SetLayout(layout);
        LayoutChanged?.Invoke(_layout);
    }

    internal void CancelDrag()
    {
        if (_grab is not { } active) return;
        _grab = null;
        SetLayout(active.Initial);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left)
            {
                if (button.Pressed) _grab = (button.Position, _layout);
                else if (_grab is { } drag)
                {
                    _grab = null;
                    if (drag.Initial != _layout) LayoutChanged?.Invoke(_layout);
                }
                AcceptEvent();
            }
            else if (button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                float step = button.ButtonIndex == MouseButton.WheelUp ? .1f : -.1f;
                ChangeLayout(_layout with { Scale = _layout.Scale + step });
                AcceptEvent();
            }
        }
        else if (input is InputEventMouseMotion motion && _grab is { } anchor)
        {
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0) CancelDrag();
            else SetLayout(FloatingGeometry.Drag(_area, GetRect(), motion.Position - anchor.Anchor, _layout));
            AcceptEvent();
        }
    }
}
