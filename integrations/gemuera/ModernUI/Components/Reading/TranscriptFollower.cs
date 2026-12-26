#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Keep the top visible paragraph and its pixel offset through a bounded reflow.</summary>
internal sealed partial class TranscriptFollower : Button
{
    private readonly ReadingFeed _feed = new();
    public RichTextLabel Passage { private get; init; } = null!;
    private VScrollBar _bar = null!;
    private ReadingPage? _page;
    private bool _placing;
    private int _settle;
    private double _queuedPages;
    public bool Following => _feed.Following;
    public int Unread => _feed.Unread;
    public bool Restoring => _settle != 0;
    internal string? CurrentText => _page?.SearchText;

    public override void _Ready()
    {
        Name = "ReturnToLatest";
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TooltipText = "回到最新内容并继续跟随";
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddThemeFontSizeOverride("font_size", 14);
        Text = "回到底部  ↓";
        foreach (string state in new[] { "normal", "hover", "pressed" })
        {
            var skin = new StyleBoxFlat {
                BgColor = new Color(state switch { "hover" => "33505a", "pressed" => "422820", _ => "132730" }),
                BorderColor = new Color("dfbd87"), ContentMarginLeft = 13, ContentMarginRight = 13,
                ContentMarginTop = 1, ContentMarginBottom = 1
            };
            skin.SetCornerRadiusAll(18);
            skin.SetBorderWidthAll(1);
            AddThemeStyleboxOverride(state, skin);
            AddThemeColorOverride(state == "normal" ? "font_color" : $"font_{state}_color", new Color("fff5d9"));
        }
        Hide();
        SetProcess(false);
    }

    // The reading rail changes parents when switching between art-first and native layouts.
    public override void _EnterTree()
    {
        Passage.ScrollFollowing = false;
        _bar = Passage.GetVScrollBar();
        _bar.ValueChanged += OnScroll;
        Passage.Resized += RestoreAfterLayout;
        Passage.VisibilityChanged += ResumeLayout;
        Passage.GuiInput += ObserveNavigation;
        _bar.GuiInput += ObserveNavigation;
        Pressed += ReturnToLatest;
        RestoreAfterLayout();
    }

    public void Appended() => _feed.Appended(1);

    public void Reset()
    {
        _page = null;
        _queuedPages = 0;
        _feed.Follow();
        _settle = 0;
        Hide();
        SetProcess(false);
    }

    public void Present(ReadingPage page)
    {
        bool changed = _page?.Text != page.Text;
        bool moved = _page != null && !_feed.Following && !_page.Keys.AsSpan().SequenceEqual(page.Keys);
        _page = page;
        if (changed || moved) RestoreAfterLayout();
        if (changed) Passage.Text = page.Text;
        UpdateBadge();
    }

    public void RestoreAfterLayout()
    {
        if (_page == null) return;
        // The threaded layout's Finished signal may precede the first draw.
        _settle = 2;
        ResumeLayout();
    }

    private void ResumeLayout() => SetProcess(Restoring && Passage.IsVisibleInTree());

    private void ObserveNavigation(InputEvent input)
    {
        if (input is not (InputEventMouseButton {
                Pressed: true, CtrlPressed: false, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } or
                InputEventKey { Pressed: true, Keycode: Key.Up or Key.Down or Key.Pageup or Key.Pagedown or Key.Home or Key.End } or
                InputEventMouseMotion { ButtonMask: MouseButtonMask.Left })) return;
        // A deliberate scroll during the settling frame takes precedence over the pending correction.
        // A threaded reflow temporarily reports Page == MaxValue. Retain the
        // movement until the actual scroll range has been published.
        double movement = input switch
        {
            InputEventMouseButton wheel => (wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1)
                * (wheel.Factor > 0 ? wheel.Factor : 1) / 8d,
            InputEventKey key => key.Keycode switch {
                Key.Home => -100000, Key.End => 100000, Key.Pageup => -1, Key.Pagedown => 1,
                Key.Up => -.1, _ => .1
            },
            _ => 0
        };
        if (!Restoring)
        {
            // A taller view can clamp the previous anchor to the end. The
            // next deliberate downward scroll then emits no ValueChanged.
            if (movement > 0 && !_feed.Following && _bar.Value + _bar.Page >= _bar.MaxValue - 1)
                OnScroll(_bar.Value);
            return;
        }
        if (movement != 0) _queuedPages += movement;
        else if (Passage.IsFinished())
        {
            _settle = 0;
            SetProcess(false);
            OnScroll(_bar.Value);
        }
    }

    public void ToggleFollowing()
    {
        if (!_feed.Following) { ReturnToLatest(); return; }
        if (_page == null || _page.Keys.Length == 0 || !Passage.IsFinished()) return;
        PinAt(_bar.Value);
        UpdateBadge();
    }

    private void ReturnToLatest()
    {
        _feed.Follow();
        _queuedPages = 0;
        Hide();
        RestoreAfterLayout();
    }

    private void OnScroll(double y)
    {
        if (_placing || Restoring || _page == null || _page.Keys.Length == 0 || !Passage.IsFinished()) return;
        if (y + _bar.Page >= _bar.MaxValue - 1) _feed.Follow();
        else PinAt(y);
        UpdateBadge();
    }

    private void PinAt(double y)
    {
        if (_page == null) return;
        int left = 0, right = Math.Min(_page.Keys.Length, Passage.GetParagraphCount());
        while (left + 1 < right)
        {
            int middle = left + (right - left) / 2;
            if (Passage.GetParagraphOffset(middle) <= y) left = middle;
            else right = middle;
        }
        _feed.MoveTo(_page.Keys[left], y - Passage.GetParagraphOffset(left));
    }

    public override void _Process(double delta)
    {
        if (_page == null || !Passage.IsFinished() || !Passage.IsVisibleInTree()) return;
        _placing = true;
        if (_feed.Following) _bar.Value = _bar.MaxValue;
        else
        {
            var (paragraph, offset) = _feed.Resolve(_page);
            _bar.Value = paragraph < Passage.GetParagraphCount() ? Passage.GetParagraphOffset(paragraph) + offset : 0;
        }
        _placing = false;
        if (--_settle > 0) return;
        SetProcess(false);
        if (_queuedPages != 0)
        {
            double next = _bar.Value + _bar.Page * _queuedPages;
            _queuedPages = 0;
            _bar.Value = next;
            OnScroll(_bar.Value);
        }
        if (_bar.Page + 1 >= _bar.MaxValue) { _feed.Follow(); Hide(); }
    }

    private void UpdateBadge()
    {
        Visible = !_feed.Following;
        if (!Visible) return;
        Text = _feed.Unread == 0 ? "回到底部  ↓" : $"{_feed.Unread} 条新消息  ↓";
    }

    public override void _ExitTree()
    {
        _bar.ValueChanged -= OnScroll;
        Passage.Resized -= RestoreAfterLayout;
        Passage.VisibilityChanged -= ResumeLayout;
        Passage.GuiInput -= ObserveNavigation;
        _bar.GuiInput -= ObserveNavigation;
        Pressed -= ReturnToLatest;
    }
}
