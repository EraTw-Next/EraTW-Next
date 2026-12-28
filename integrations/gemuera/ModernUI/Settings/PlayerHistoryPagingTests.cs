#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal static class PlayerHistoryPagingTests
{
    internal static void Run()
    {
        static void Check(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Unexpected interval in player history.");
        }

        foreach (int batch in PlayerHistoryPaging.Sizes)
        {
            foreach (int total in new[] { 0, 1, batch - 1, batch, batch + 1, 2 * batch, 3 * batch + 17 })
            {
                var seen = new bool[total];
                int end = total;
                do
                {
                    int first = PlayerHistoryPaging.Start(end, batch);
                    Check(first >= 0 && end - first == Math.Min(end, batch));
                    for (int i = first; i < end; ++i)
                    {
                        Check(!seen[i]);
                        seen[i] = true;
                    }
                    end = first;
                } while (end > 0);
                Check(Array.TrueForAll(seen, value => value));
                Check(PlayerHistoryPaging.Start(total, batch, 0) == 0);
                Check(PlayerHistoryPaging.Start(total, batch, total) == Math.Max(0, total - batch));
            }
            Check(PlayerHistoryPaging.Start(3 * batch, batch, 7) == 7);
            Check(PlayerHistoryPaging.Start(3 * batch, batch, 3 * batch - 1) == 2 * batch);
            Check(PlayerHistoryPaging.Start(int.MaxValue, batch) == int.MaxValue - batch);
        }
    }
}
