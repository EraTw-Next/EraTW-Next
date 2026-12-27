#nullable enable
using System;
using EraTW.Next.GEmuera;
using EraTW.Next.KojoCore;

public partial class NextWorkbench
{
    private static void TestWaitClock()
    {
        var frame = new WaitStamp(Guid.Empty, 2, 3, 7, 1);
        var wait = new PendingWait(new(1, 2, 7, 1), 6, 2, 3, [], Value.I64(80), Value.I64(-1), []);
        foreach (long start in new[] { 0L, (long)uint.MaxValue - 39 })
        {
            var clock = new WaitClock();
            clock.Schedule(start, 20, 20);
            clock.Bind(frame, start, null, wait);
            var shown = frame;
            for (int elapsed = 0; elapsed <= 100; elapsed++)
            {
                long now = start + elapsed;
                var previous = shown;
                shown = shown with { Revision = shown.Revision + 1 };
                clock.Bind(shown, now, null, wait);
                AssertNative(clock.RemainingMs(previous, now) == null && clock.Tick(previous, now) == default &&
                    clock.RefreshRevision(previous, elapsed) == null, "Stale projection observed the new timer.");
                long left = Math.Max(0, 80 - elapsed);
                AssertNative(clock.RemainingMs(shown, now) == left, "Redraw renewed the 80 ms deadline.");
                var due = elapsed < 80 ? default : wait.Key;
                AssertNative(clock.Tick(shown, now) == due && clock.Due(shown, now) == due,
                    "Paint and timeout arbitration changed at " + elapsed);
                AssertNative(clock.RefreshRevision(shown, elapsed) == Math.Min(3, elapsed / 20),
                    "Republishing restarted a paint period or painted over expiry.");
                var saved = clock.Capture(wait.Key, now);
                AssertNative(left > 0 ? saved?.Remaining == left : saved == null, "Captured expired input.");
            }

            // Native publication may precede timer attachment. Once armed,
            // a newer display revision cannot shift the native deadline.
            clock.Clear();
            clock.Bind(frame, start, null, null);
            AssertNative(clock.RemainingMs(frame, start) == null, "Unarmed native timer acquired a deadline.");
            clock.Bind(frame, start + 10, start + 80, null);
            var redraw = frame with { Revision = 2 };
            clock.Bind(redraw, start + 79, start + 159, null);
            AssertNative(clock.RemainingMs(redraw, start + 79) == 1 && clock.RemainingMs(redraw, start + 80) == 0,
                "Late timer attachment leaked across the native boundary.");
            var loaded = redraw with { Load = redraw.Load + 1 };
            clock.Bind(loaded, start + 80, start + 160, null);
            AssertNative(clock.RemainingMs(redraw, start + 80) == null && clock.RemainingMs(loaded, start + 80) == 80,
                "A load inherited a previous wait.");
        }
        Godot.GD.Print("ERATW_WAIT_CLOCK:PASS deadline=80 period=20 lateBind=true reload=true");
    }
}
