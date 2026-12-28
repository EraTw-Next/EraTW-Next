#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal static class FloatingGeometry
{
    public static Vector2 Anchor(WindowMediaLayout layout) => layout.Dock switch
    {
        DockEdge.Left => new(0, layout.Y),
        DockEdge.Right => new(1, layout.Y),
        DockEdge.Top => new(layout.X, 0),
        DockEdge.Bottom => new(layout.X, 1),
        _ => new(layout.X, layout.Y)
    };

    public static LayoutRequest Art(WindowMediaLayout layout)
    {
        var at = Anchor(layout);
        return LayoutRequest.Art(layout.Scale, at.X, at.Y);
    }

    public static LayoutRequest Media(WindowMediaLayout layout)
    {
        var at = Anchor(layout);
        return LayoutRequest.Media(layout.Scale, at.X, at.Y);
    }

    public static Rect2 Place(Rect2 area, LayoutRequest request)
    {
        // Adjacent panels may share a boundary. Keep offsets on the same
        // integral grid as the solver, including fractional DPI and wheel zoom.
        var size = new Vector2(request.Width, request.HeightAt((int)area.Size.X)).Min(area.Size).Floor();
        var at = area.Position + (area.Size - size) * new Vector2(request.X, request.Y);
        return new(at.Round().Clamp(area.Position, area.End - size), size);
    }

    public static WindowMediaLayout Drag(Rect2 area, Rect2 window, Vector2 delta, WindowMediaLayout layout)
    {
        var travel = (area.Size - window.Size).Max(Vector2.Zero);
        var p = (window.Position + delta - area.Position).Clamp(Vector2.Zero, travel);
        const float snap = 16;
        var dock = travel.X > 0 && p.X <= snap ? DockEdge.Left :
            travel.X > 0 && travel.X - p.X <= snap ? DockEdge.Right :
            travel.Y > 0 && p.Y <= snap ? DockEdge.Top :
            travel.Y > 0 && travel.Y - p.Y <= snap ? DockEdge.Bottom : DockEdge.None;
        return layout with
        {
            X = travel.X > 0 ? p.X / travel.X : layout.X,
            Y = travel.Y > 0 ? p.Y / travel.Y : layout.Y,
            Dock = dock
        };
    }
}
