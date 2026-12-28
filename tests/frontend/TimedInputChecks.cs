using EraTW.Next.GEmuera;
using static Program;

internal static class TimedInputChecks
{
    public static void Run()
    {
        foreach (long start in new long[] { 0, 137, uint.MaxValue - 39L })
        {
            for (int elapsed = 0; elapsed <= 160; ++elapsed)
            {
                long left = TimedInputWindow.Remaining(start, start + 80, unchecked((uint)(start + elapsed)));
                Check(left == Math.Max(0, 80 - elapsed), $"80 ms deadline at {start}+{elapsed}");
                Check(TimedInputWindow.Open(left) == (elapsed < 80), "mailbox admission at deadline");
                Check(TimedInputWindow.Fresh(80, left) == (elapsed <= 40), "probe release window");
            }
        }
        Check(TimedInputWindow.Open(null) && !TimedInputWindow.Open(-1), "unattached or expired timer");
        Check(!TimedInputWindow.Fresh(80, null) && !TimedInputWindow.Fresh(80, 81) &&
            !TimedInputWindow.Fresh(0, 0) && !TimedInputWindow.Fresh(81, 40), "invalid timer sample");

        var key = new PresentationWaitKey(Guid.NewGuid(), 10, 12, 1, 2, 3, "menu");
        var redraw = key with { Request = 11, Revision = 13 };
        foreach (var (live, exact) in new[] { (key, true), (redraw, false) })
        {
            long? remaining = null;
            var gate = new HostCommandProxy(() => HostCommandProxy.Resolve(key, live, exact, remaining));
            int calls = 0;
            bool Send(string value) { ++calls; return true; }
            Check(gate.TryDispatch(live, "81", Send), "Unattached clock was treated as expired");
            remaining = 1;
            Check(gate.TryDispatch(live, "81", Send), "Lost the final positive millisecond");
            remaining = 0;
            Check(!gate.TryDispatch(live, "81", Send) && calls == 2, "Expired key reached transport");
        }
        Check(HostCommandProxy.Resolve(key, redraw with { Load = 2 }, false, 80) == null,
            "A replacement branch inherited the command");
        var current = key;
        var proxy = new HostCommandProxy(() => current);
        int sends = 0;
        bool Enqueue(string value)
        {
            ++sends;
            current = key with { Request = 11, Revision = 13 };
            return current == key;
        }
        Check(!proxy.TryDispatch(key, "81", Enqueue) && sends == 1 &&
            !proxy.TryDispatch(key, "81", Enqueue) && sends == 1,
            "redisplay during enqueue must not retry a raw input");
    }
}
