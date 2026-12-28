#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal static class PlayerHistoryPaging
{
    internal const int DefaultSize = 200;
    internal static readonly int[] Sizes = [100, DefaultSize, 300, 500];

    // end is exclusive. A bookmark before the newest batch includes the entire
    // range from that paragraph to the latest one, preserving continuous scroll.
    internal static int Start(int end, int batch, int bookmark = -1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(end);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batch);
        int first = Math.Max(0, end - batch);
        return bookmark >= 0 ? Math.Min(first, bookmark) : first;
    }
}
