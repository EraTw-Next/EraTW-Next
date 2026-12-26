#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Collect visible interaction bounds in the floating layer's local coordinates.</summary>
internal sealed class WindowAvoidance
{
    private readonly ILayoutSafeAreaCoordinator _layout;
    private LayoutRect[] _blocked = new LayoutRect[24];
    private Transform2D _toLocal;
    private LayoutRect _viewport;
    private int _count;

    public WindowAvoidance(ILayoutSafeAreaCoordinator layout) => _layout = layout;

    public void Begin(Control root)
    {
        _count = 0;
        _toLocal = root.GetGlobalTransform().AffineInverse();
        var size = root.Size.Floor();
        _viewport = new(0, 0, (int)size.X, (int)size.Y);
    }

    public void Protect(Control? control)
    {
        if (control == null || !control.IsVisibleInTree() || control.Size.X <= 0 || control.Size.Y <= 0) return;
        var r = (_toLocal * control.GetGlobalRect()).Grow(5);
        var p = r.Position.Floor();
        var size = r.End.Ceil() - p;
        if (_count == _blocked.Length) Array.Resize(ref _blocked, _count * 2);
        _blocked[_count++] = new((int)p.X, (int)p.Y, (int)size.X, (int)size.Y);
    }

    public SafeAreas Solve(WindowMediaLayout? art, WindowMediaLayout? media)
    {
        LayoutRequest? a = null, m = null;
        if (art is { } page)
        {
            var pos = FloatingGeometry.Anchor(page);
            a = new(Mathf.CeilToInt(640 * page.Scale), Mathf.CeilToInt(420 * page.Scale), pos.X, pos.Y);
        }
        if (media is { } clip)
        {
            var pos = FloatingGeometry.Anchor(clip);
            float w = 380 * clip.Scale;
            m = new(Mathf.CeilToInt(w), Mathf.CeilToInt(w * .5625f + 40), pos.X, pos.Y);
        }
        return _layout.Solve(_viewport, _blocked.AsSpan(0, _count), a, m);
    }

    public static Rect2 Bounds(LayoutRect area) => new(area.X, area.Y, area.Width, area.Height);
}
