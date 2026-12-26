#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal static class ChoiceVisibility
{
    // Stop at the scrolling content node. Its own offset can still reflect
    // the previous frame, but the nested rows are positioned within it.
    private static bool TryGetTop(ScrollContainer port, Control row, out float top)
    {
        top = row.Position.Y;
        var group = row.GetParentControl();
        while (group?.GetParentControl() is { } parent)
        {
            if (parent == port) return true;
            top += group.Position.Y;
            group = parent;
        }
        return false;
    }

    // A normal row needs its full height. A multi-page caption can instead
    // fill the scroll area. Tolerate subpixel rounding at fractional DPI.
    public static bool Readable(ScrollContainer port, Control row)
    {
        if (!row.IsVisibleInTree()) return false;
        var view = port.GetGlobalRect();
        var bounds = row.GetGlobalRect();
        float height = Mathf.Min(view.Size.Y, bounds.Size.Y);
        if (height <= 1 || view.Intersection(bounds).Size.Y < height - 1) return false;
        // Wheel input updates the scrollbar before the container lays out
        // its list. Both the last draw and the next layout must be readable.
        if (!TryGetTop(port, row, out float top)) return true;
        top -= port.ScrollVertical;
        float page = port.Size.Y;
        return Mathf.Min(top + row.Size.Y, page) - Mathf.Max(top, 0) >= Mathf.Min(row.Size.Y, page) - 1;
    }

    public static bool EnsureReadable(ScrollContainer port, Control row)
    {
        if (Readable(port, row)) return true;
        if (row.IsVisibleInTree()) Reveal(port, row);
        return false;
    }

    public static void Reveal(ScrollContainer port, Control row)
    {
        if (!TryGetTop(port, row, out float y))
        {
            port.EnsureControlVisible(row);
            return;
        }
        int top = Mathf.RoundToInt(y);
        int bottom = Mathf.CeilToInt(y + row.Size.Y - port.Size.Y);
        // Align a clipped short row to the nearest edge. For a tall row,
        // preserve any page already filling the viewport.
        port.ScrollVertical = Mathf.Clamp(port.ScrollVertical, Mathf.Min(top, bottom), Mathf.Max(top, bottom));
    }
}
