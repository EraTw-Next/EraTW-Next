#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal static class DisplayScale
{
    public static float Resolve(int width, int height, int dpi, int userPercent)
    {
        float desired = userPercent > 0 ? userPercent / 100f : dpi > 0 ? dpi / 96f : 1;
        // Retain the narrow reading layout without clipping its input and close actions.
        float room = Math.Min(width / 640f, height / 360f);
        return Math.Clamp(Math.Min(Math.Clamp(desired, 1, 3), room), .5f, 3);
    }
}
