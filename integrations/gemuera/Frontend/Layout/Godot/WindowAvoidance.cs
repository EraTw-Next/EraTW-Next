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
        LayoutRequest? a = art is { } page ? FloatingGeometry.Art(page) : null;
        LayoutRequest? m = media is { } clip ? FloatingGeometry.Media(clip) : null;
        return _layout.Solve(_viewport, _blocked.AsSpan(0, _count), a, m);
    }

    public static Rect2 Bounds(LayoutRect area) => new(area.X, area.Y, area.Width, area.Height);
}
