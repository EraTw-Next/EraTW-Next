#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal static class ChoiceVisibility
{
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
        if (row.GetParentControl()?.GetParentControl() != port) return true;
        float top = row.Position.Y - port.ScrollVertical;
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
        if (row.GetParentControl()?.GetParentControl() != port)
        {
            port.EnsureControlVisible(row);
            return;
        }
        int top = Mathf.RoundToInt(row.Position.Y);
        int bottom = Mathf.CeilToInt(row.Position.Y + row.Size.Y - port.Size.Y);
        // Align a clipped short row to the nearest edge. For a tall row,
        // preserve any page already filling the viewport.
        port.ScrollVertical = Mathf.Clamp(port.ScrollVertical, Mathf.Min(top, bottom), Mathf.Max(top, bottom));
    }
}
