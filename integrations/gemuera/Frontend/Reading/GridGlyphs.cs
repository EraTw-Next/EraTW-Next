#nullable enable

namespace EraTW.Next.GEmuera;

// The native grid advances per UTF-16 code unit. Draw the complete scalar
// at its first cell, leaving the second cell reserved for the same glyph.
internal static class GridGlyphs
{
    private static readonly string?[] Pairs = new string?[256];

    public static string At(string text, int index, string[] singles)
    {
        char unit = text[index];
        if (!char.IsSurrogate(unit)) return singles[unit] ??= unit.ToString();
        if (index > 0 && char.IsSurrogatePair(text, index - 1)) return string.Empty;
        if (!char.IsSurrogatePair(text, index)) return "\ufffd";

        // Cache only a bounded set of immutable two-unit strings. A collision
        // replaces the entry, never the source text or the host's grid metrics.
        int slot = (unit * 31 + text[index + 1]) & (Pairs.Length - 1);
        string? hit = Pairs[slot];
        if (hit != null && hit[0] == unit && hit[1] == text[index + 1]) return hit;
        return Pairs[slot] = text.Substring(index, 2);
    }
}
