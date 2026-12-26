using EraTW.Next.GEmuera;
using static Program;

internal static class AudioClockChecks
{
    public static void Run()
    {
        // Mix 4096 samples at 44.1 kHz per callback. Frame delivery is polled
        // at 120 Hz, but the actual PCM clock runs at 48 kHz.
        foreach (double latency in new[] { 0, .025, .13 })
        {
            const double interval = 4096d / 44100;
            var clock = new PcmPlaybackClock();
            long prev = 0, step = 0;
            int presented = 0;
            for (int i = 0; i < 12 * 120; i++)
            {
                double time = i / 120d;
                double from = time % interval;
                long mixed = (long)Math.Round((time - from + interval) * MediaInfo.SampleRate);
                long played = clock.Update(mixed, from, interval - from, latency);
                long target = (long)Math.Round(Math.Max(0, time - Math.Max(0, latency - interval)) * MediaInfo.SampleRate);
                Check(played >= prev && played <= mixed && Math.Abs(target - played) <= 1,
                    $"Clock jumped at {time}: {prev} -> {played} of {mixed}");
                long frame = played / 1600;
                if (frame != step) presented++;
                step = frame;
                prev = played;
            }
            Check(presented >= 357 && presented == step, "Mix blocks skipped video frames");
        }
        var paused = new PcmPlaybackClock();
        Check(paused.Update(0, .04, .02, 0) == 0 && paused.Update(4800, .08, .02, 0) == 3840 &&
              paused.Update(4800, 0, .1, 0) == 3840 && paused.Update(4800, .12, -.02, 0) == 4800 &&
              paused.Update(4800, .25, -.15, .1) == 4800, "Clock ran backward or outpaced a stalled device");
    }
}
