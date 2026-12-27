using EraTW.Next.GEmuera;
using static Program;

internal static class AudioClockChecks
{
    private sealed class UnboundedSink : IMediaSink
    {
        public long PlayedFrames { get; private set; }
        public bool Blocked;
        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (Blocked) return false;
            PlayedFrames += pcm.Length / 8;
            return true;
        }
        public void Present(MediaInfo info, byte[] pixels, long index) => throw new NotSupportedException();
    }

    private sealed class DelayedSink : IMediaSink
    {
        private PcmPlaybackClock _clock;
        private long _sent;
        public long PlayedFrames { get; private set; }
        public long PendingOutputFrames => _clock.PendingOutputFrames;
        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            _sent += pcm.Length / 8;
            return true;
        }
        public void Mix(double time, double interval, double latency)
        {
            double since = time % interval;
            long mixed = Math.Min(_sent, (long)Math.Round((time - since + interval) * MediaInfo.SampleRate));
            PlayedFrames = _clock.Update(mixed, since, interval - since, latency);
        }
        public void Present(MediaInfo info, byte[] pixels, long index) => throw new NotSupportedException();
    }

    private static void TestDelayedDelivery(double fps, double interval, double latency)
    {
        var sink = new DelayedSink();
        var delivery = new PcmDelivery();
        var pcm = new byte[MediaInfo.SamplesPerBlock * 8];
        var info = new MediaInfo(1, 1, fps, true, "mp4");
        for (int tick = 0; tick < 120 * 6; tick++)
        {
            for (int i = 0; i < 16 && delivery.TryPush(sink, info, pcm); ++i) { }
            sink.Mix(tick / 120d, interval, latency);
            delivery.Presented((long)(sink.PlayedFrames * fps / MediaInfo.SampleRate));
        }
        Check(sink.PlayedFrames > 5 * MediaInfo.SampleRate, $"Clock stalled at {fps} fps, {latency}s latency");
    }

    private static void TestDelivery()
    {
        var pcm = new byte[MediaInfo.SamplesPerBlock * 8];
        foreach (double fps in new[] { 1, 3.5, 24, 59.94 })
        {
            var sink = new UnboundedSink { Blocked = true };
            var delivery = new PcmDelivery();
            var info = new MediaInfo(1, 1, fps, true, "mp4");
            for (int attempt = 0; attempt < 100; ++attempt)
                Check(!delivery.TryPush(sink, info, pcm), "Device refusal counted as accepted PCM");
            sink.Blocked = false;
            double period = MediaInfo.SampleRate / fps;
            for (int index = 0; index < 20; index++)
            {
                delivery.Presented(index);
                for (int i = 0; i < 256 && delivery.TryPush(sink, info, pcm); ++i) { }
                double limit = index * period + Math.Max(9600, period + MediaInfo.SamplesPerBlock);
                Check(sink.PlayedFrames >= (index + 1) * period && sink.PlayedFrames <= limit &&
                    limit - sink.PlayedFrames < MediaInfo.SamplesPerBlock, $"PCM drift at {fps} fps / {index}");
            }
        }
        var tail = new PcmDelivery();
        var device = new UnboundedSink();
        var cover = new MediaInfo(1, 1, 24, true, "mp4", 12);
        for (int i = 0; i < 1000; i++)
            Check(tail.TryPush(device, cover, pcm), "Cover image stalled its soundtrack");
    }

    public static void Run()
    {
        TestDelivery();
        TestDelayedDelivery(1, 4096d / 44100, .13);
        TestDelayedDelivery(24, .01, .25);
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
