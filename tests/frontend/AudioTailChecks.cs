using System.Diagnostics;
using EraTW.Next.GEmuera;
using static Program;

// A cover frame or short animation can end long before the soundtrack.
// The last pixel must remain correct through a gap longer than the watchdog.
internal static class AudioTailChecks
{
    public static void Run()
    {
        if (!OperatingSystem.IsWindows())
        {
            CheckTails();
            return;
        }
        // Children inherit this test process's mask. One CPU reliably exposes
        // a late video burst that idle multi-core machines often hide.
        using var self = Process.GetCurrentProcess();
        nint original = self.ProcessorAffinity;
        try
        {
            self.ProcessorAffinity = original & -original;
            CheckTails();
        }
        finally { self.ProcessorAffinity = original; }
    }

    private static void CheckTails()
    {
        using var fixtures = new MediaFixtures();
        Parallel.ForEach(new[] { (1, "mp4"), (12, "mp4"), (12, "webm") }, format =>
        {
            var (fps, extension) = format;
            string file = Path.Combine(fixtures.Root, $"hold{fps}.{extension}");
            string[] codec = extension == "mp4" ? ["-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac"] :
                ["-c:v", "libvpx", "-c:a", "libopus"];
            fixtures.Generate(file, ["-f", "lavfi", "-i", $"color=black:size=96x64:rate={fps}:duration=1",
                "-f", "lavfi", "-i", "sine=frequency=444:sample_rate=48000:duration=18",
                "-vf", $"drawbox=color=white:t=fill:enable='eq(n,{fps - 1})'", "-threads", "2", .. codec]);
            using var stream = new FfmpegMediaStream(file);
            var sink = new Sink();
            var clock = Stopwatch.StartNew();
            int? pid = null;
            bool checkedEnd = false;
            while (sink.PlayedFrames < MediaInfo.SampleRate * 20)
            {
                if (stream.Failure is string failure) throw new InvalidDataException($"{format}: {failure}");
                Check(clock.Elapsed.TotalSeconds < (sink.Index < 0 ? 4 : 40), $"Timed out at {format} {sink.Index}");
                stream.Pump(sink, .01);
                int? current = stream.DecoderId;
                pid ??= current;
                Check(!stream.RecoveredVideoOnly && current == pid, $"Restarted at {format}");
                if (sink.PlayedFrames is >= 48000 * 3 / 2 and <= 48000 * 17)
                {
                    Check(sink.White, $"{format}: held frame {sink.Index} at {sink.PlayedFrames} was not white");
                    checkedEnd = true;
                }
                // Under 1.4x realtime so every case spends > 9 s in the gap.
                sink.PlayedFrames = Math.Min(sink.Sent, sink.PlayedFrames + 640);
                Thread.Sleep(10);
            }
            Check(checkedEnd && sink.Index >= 18 * fps && (fps == 1 || Math.Abs(sink.RestartTime - 18) < .15),
                $"{format}: no second loop, frame={sink.Index}");
            if (fps > 1) Check(sink.FirstWhite >= (fps - 1d) / fps, $"{format}: early white frame");
            string boundary = fps == 1 ? "cover" : $"black at {sink.RestartTime:F3}s";
            Console.WriteLine($"  {format} held white from {sink.FirstWhite:F3}s, " +
                $"next loop={sink.Index} ({boundary}), PCM={sink.PlayedFrames}, one PID");
        });
    }

    private sealed class Sink : IMediaSink
    {
        public long PlayedFrames { get; set; }
        internal long Index = -1, Sent;
        internal bool White;
        internal double FirstWhite = -1, RestartTime = -1;
        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (Sent - PlayedFrames >= 4800) return false;
            Sent += pcm.Length / 8;
            return true;
        }
        public void Present(MediaInfo info, byte[] pixels, long index)
        {
            Check(index > Index && index <= PlayedFrames * info.FramesPerSecond / 48000 + .001,
                $"Frame out of order or ahead of audio at {index}");
            Index = index;
            White = pixels[0] > 230;
            if (White && FirstWhite < 0) FirstWhite = (double)PlayedFrames / MediaInfo.SampleRate;
            if (FirstWhite >= 0 && RestartTime < 0 && pixels[0] < 20)
                RestartTime = (double)PlayedFrames / MediaInfo.SampleRate;
        }
    }
}
