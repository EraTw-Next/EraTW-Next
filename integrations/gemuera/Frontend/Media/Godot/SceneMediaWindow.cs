#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>UI-thread overlay. Each epoch admits one open, including an unsuccessful one.</summary>
internal sealed partial class SceneMediaWindow : Control, IWindowMediaPlayer
{
    private readonly MediaSurface _surface = new();
    private bool _claimed, _enabled = true, _muted;
    private float _volume = 1;
    private Rect2? _safe;
    private Rect2 _area;
    private Vector2? _grab;
    private readonly Button _opacity, _mute, _close;
    private bool _fits;
    private WindowMediaLayout _layout = WindowMediaLayout.Default;

    public long Epoch { get; private set; } = -1;
    public bool IsPlaying { get; private set; }
    public event Action<WindowMediaLayout>? LayoutChanged;
    public event Action<bool>? MuteChanged;
    public event Action<string>? PlaybackFailed;

    public SceneMediaWindow()
    {
        Name = "SceneMediaWindow";
        Visible = false;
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
        var paper = new StyleBoxFlat { BgColor = new Color("172128"), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8 };
        header.AddThemeStyleboxOverride("panel", paper);
        AddChild(header);
        header.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        header.OffsetBottom = 36;
        var title = new Label
        {
            Text = "映像", Position = new Vector2(14, 0), Size = new Vector2(44, 36),
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", new Color("e4bc7d"));
        AddChild(title);
        var frame = new Panel { Name = "Frame", MouseFilter = MouseFilterEnum.Ignore };
        var ink = new StyleBoxFlat { DrawCenter = false, BorderColor = new Color("ac8656") };
        ink.SetBorderWidthAll(1);
        ink.SetCornerRadiusAll(8);
        frame.AddThemeStyleboxOverride("panel", ink);
        AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_surface);
        _surface.Position = new Vector2(5, 36);
        _opacity = ActionButton("Opacity", "透明", "循环调整画面透明度", () =>
            ChangeLayout(_layout with { Opacity = _layout.Opacity switch
                { > .8f => .7f, > .55f => .45f, _ => 1f } }));
        _mute = ActionButton("Mute", "静音", "切换媒体声音", () =>
        {
            SetMuted(!_muted);
            MuteChanged?.Invoke(_muted);
        });
        _close = ActionButton("Close", "关闭", "停止播放并关闭浮窗", Stop);
        VisibilityChanged += SyncAudio;
        _surface.Failed += error =>
        {
            Stop();
            PlaybackFailed?.Invoke(error);
        };
    }

    private Button ActionButton(string name, string text, string tip, Action action)
    {
        var button = new Button
        {
            Name = name, Text = text, TooltipText = tip, Flat = true, FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand, Size = new Vector2(56, 28)
        };
        button.AddThemeFontSizeOverride("font_size", 14);
        button.AddThemeColorOverride("font_color", new Color("f5e6cc"));
        button.AddThemeColorOverride("font_hover_color", new Color("ffd489"));
        button.AddThemeColorOverride("font_pressed_color", new Color("e9b563"));
        button.Pressed += action;
        AddChild(button);
        return button;
    }

    public override void _EnterTree()
    {
        if (GetParentControl() is { } parent) parent.Resized += Reflow;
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
        _surface.Play(path);
        SetProcess(true);
        return true;
    }

    public override void _Process(double delta)
    {
        if (_surface.FrameIndex < 0) return;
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
    }

    void IWindowMediaPlayer.SetVisible(bool visible)
    {
        _enabled = visible;
        Refresh();
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
        _mute.Text = muted ? "有声" : "静音";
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
        if (!shown) _grab = null;
        _surface.SetGain(_volume, _muted || !shown);
    }

    public System.Threading.Tasks.Task ShutdownAsync()
    {
        Stop();
        return _surface.ShutdownAsync();
    }

    public void SetSafeArea(Rect2 area)
    {
        _safe = area;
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
        _area = _safe?.Intersection(bounds) ?? bounds;
        var area = _area;
        _fits = area.Size.X >= 244 && area.Size.Y >= 144;
        if (_fits)
        {
            float width = Math.Min(380 * _layout.Scale, area.Size.X);
            Size = new Vector2(width, Math.Min(width * .5625f + 40, area.Size.Y));
            var offset = new Vector2(_layout.X, _layout.Y);
            switch (_layout.Dock)
            {
                case DockEdge.Left: offset.X = 0; break;
                case DockEdge.Right: offset.X = 1; break;
                case DockEdge.Top: offset.Y = 0; break;
                case DockEdge.Bottom: offset.Y = 1; break;
            }
            Position = area.Position + (area.Size - Size) * offset;
            _surface.Size = Size - new Vector2(10, 41);
            _surface.Modulate = new Color(1, 1, 1, _layout.Opacity);
            _opacity.Position = new Vector2(width - 184, 4);
            _mute.Position = new Vector2(width - 124, 4);
            _close.Position = new Vector2(width - 64, 4);
        }
        Refresh();
    }

    private void ChangeLayout(WindowMediaLayout layout)
    {
        SetLayout(layout);
        LayoutChanged?.Invoke(_layout);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left)
            {
                if (button.Pressed) _grab = button.Position;
                else if (_grab != null)
                {
                    _grab = null;
                    LayoutChanged?.Invoke(_layout);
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
            var travel = _area.Size - Size;
            var p = (Position + motion.Position - anchor - _area.Position).Clamp(Vector2.Zero, travel);
            const float snap = 16;
            var dock = p.X <= snap ? DockEdge.Left : travel.X - p.X <= snap ? DockEdge.Right :
                p.Y <= snap ? DockEdge.Top : travel.Y - p.Y <= snap ? DockEdge.Bottom : DockEdge.None;
            SetLayout(_layout with
            {
                X = travel.X > 0 ? p.X / travel.X : _layout.X,
                Y = travel.Y > 0 ? p.Y / travel.Y : _layout.Y,
                Dock = dock
            });
            AcceptEvent();
        }
    }
}
