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

            // A delayed UI coalesces missed paint periods without drifting
            // off the original cadence or consuming the input deadline.
            clock.Clear();
            clock.Schedule(start, 20, 20);
            clock.Bind(frame, start, null, wait);
            AssertNative(clock.Tick(frame, start + 59) == default &&
                clock.RefreshRevision(frame, 1, start + 59) == 1 &&
                clock.Capture(wait.Key, start + 59) == new WaitTime(21, 20, 1),
                "A delayed paint lost the 60 ms boundary.");
            clock.Tick(frame, start + 60);
            long resume = start + 500;
            var last = clock.Capture(wait.Key, start + 79);
            AssertNative(last == new WaitTime(1, 20, 1) && WaitClock.Valid(last!, wait, resume) &&
                !WaitClock.Valid(new WaitTime(0, 20, 1), wait, resume), "Invalid final millisecond capture.");
            clock.Clear();
            clock.Restore(last!, resume);
            var resumed = frame with { Load = frame.Load + 1 };
            clock.Bind(resumed, resume, null, wait);
            AssertNative(clock.RemainingMs(resumed, resume) == 1 &&
                clock.RefreshRevision(resumed, 2, resume) == 0 &&
                clock.RefreshRevision(resumed, 3, resume + 1) == null &&
                clock.Tick(resumed, resume + 1) == wait.Key &&
                clock.RefreshRevision(resumed, 3) == 0, "Restored paint won a timeout tie.");

            clock.Clear();
            clock.Bind(frame, start, null, wait);
            AssertNative(clock.RefreshRevision(frame, 41, start + 79) == 41 &&
                clock.RefreshRevision(frame, 42, start + 80) == null &&
                clock.Tick(frame, start + 80) == wait.Key, "Frame pump painted over timeout.");
            clock.Clear();
            clock.Bind(frame, start, null, wait with { Timing = 2, Deadline = Value.I64(0) });
            AssertNative(clock.RefreshRevision(frame, 43, start + 500) == 43,
                "Untimed frame pump acquired an expiry.");

            // Native publication may precede timer attachment. Once armed,
            // a newer display revision cannot shift the native deadline.
            clock.Clear();
            clock.Bind(frame, start, null, null);
            AssertNative(clock.RemainingMs(frame, start) == null && clock.Attachment(frame) == null, "Unarmed native timer acquired a deadline.");
            clock.Bind(frame, start + 10, start + 80, null);
            var redraw = frame with { Revision = 2 };
            clock.Bind(redraw, start + 79, start + 159, null);
            AssertNative(clock.RemainingMs(redraw, start + 79) == 1 && clock.RemainingMs(redraw, start + 80) == 0,
                "Late timer attachment leaked across the native boundary.");
            AssertNative(clock.Attachment(frame) == null && clock.Attachment(redraw) == (start + 10, start + 80),
                "Redraw lost or reassigned the first timer attachment.");
            var loaded = redraw with { Load = redraw.Load + 1 };
            clock.Bind(loaded, start + 80, start + 160, null);
            AssertNative(clock.RemainingMs(redraw, start + 80) == null && clock.RemainingMs(loaded, start + 80) == 80 &&
                clock.Attachment(redraw) == null && clock.Attachment(loaded) == (start + 80, start + 160),
                "A load inherited a previous wait.");
        }
        Godot.GD.Print("ERATW_WAIT_CLOCK:PASS deadline=80 period=20 lateBind=true reload=true restoredTie=true frameExpiry=true");
    }
}
