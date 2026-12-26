#nullable enable
using System;
using System.Globalization;

namespace EraTW.Next.GEmuera;

// Call only for a current, untimed integer-choice wait after NextOwnedWait.
// Legacy input values (including zero) are not v1 option identities.
internal static class W4DPackAdapter
{
    internal const uint FirstId = 0x40000000;

    internal static uint? ButtonId(string text, long fallback, Func<uint, bool> offered)
    {
        long number;
        if (text.Length == 0) number = fallback;
        else if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
            return null;
        if (number < 0 || number >= 2L * FirstId) return null;
        uint id = number < FirstId ? FirstId + (uint)number : (uint)number;
        return offered(id) ? id : null;
    }
}
