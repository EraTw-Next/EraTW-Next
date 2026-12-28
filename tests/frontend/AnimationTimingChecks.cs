using System.Diagnostics;
using EraTW.Next.GEmuera;
using static Program;

// Five opaque swatches against transparency. The unequal frame durations
// (120, 280, 320, 80, 200 ms) total one second in each encoded format.
internal static class AnimationTimingChecks
{
    public static void Run()
    {
        using var fixtures = new MediaFixtures();
        string source = "color=c=black@0:s=64x48:r=25:d=1,format=rgba," +
            "select='eq(n,0)+eq(n,3)+eq(n,10)+eq(n,18)+eq(n,20)'";
        int i = 0;
        foreach (string color in new[] { "red", "lime", "blue", "white", "yellow" })
            source += $",drawbox=x=0:y=0:w=32:h=48:c={color}@1:t=fill:replace=1:enable='eq(n,{i++})'";
        foreach (string ext in new[] { "gif", "apng", "webp" })
        {
            string[] encoder = ext switch
            {
                "gif" => ["-vf", "split[v][p];[p]palettegen=reserve_transparent=1[pal];[v][pal]paletteuse",
                    "-loop", "1", "-final_delay", "20"],
                "apng" => ["-plays", "2", "-final_delay", "1/5"],
                _ => ["-c:v", "libwebp_anim", "-lossless", "1", "-loop", "1"]
            };
            string path = Path.Combine(fixtures.Root, "swatch." + ext);
            fixtures.Generate(path, ["-f", "lavfi", "-i", source, "-fps_mode", "passthrough", "-threads", "2", .. encoder]);
            using var stream = new FfmpegMediaStream(path);
            var sink = new Swatches();
            int? pid = null;
            long bytes = 0;
            var timer = Stopwatch.StartNew();
            while (sink.Index < 3600)
            {
                if (stream.Failure is { } error) throw new InvalidDataException(error);
                if (timer.Elapsed.TotalSeconds > 15) throw new TimeoutException($"{ext} stalled at {sink.Index}");
                long previous = sink.Index;
                double delta = sink.Step;
                sink.Step = 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                stream.Pump(sink, delta);
                if (previous >= 120) bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                int? current = stream.DecoderId;
                pid ??= current;
                Check(pid == current, "Animation loop restarted the process");
                if (previous == sink.Index) Thread.Yield();
            }
            Check(pid.HasValue && bytes == 0, $"Animation upload allocated {bytes} bytes");
            Console.WriteLine($"  {ext}: loops=60 rgba=3601 timing=60Hz managed={bytes} B");
        }
    }

    private sealed class Swatches : IMediaSink
    {
        public long Index = -1;
        public double Step;
        public long PlayedFrames => 0;
        public bool PushPcm(ReadOnlySpan<byte> pcm) => throw new InvalidOperationException("Unexpected audio");

        public void Present(MediaInfo info, byte[] pixels, long index)
        {
            Check(index == Index + 1 && info.FramesPerSecond == 60, "Missing animation frame");
            Check(pixels[3] == 255 && pixels[63 * 4 + 3] == 0, "Animation lost transparency");
            int rgb = (pixels[0] > 128 ? 4 : 0) | (pixels[1] > 128 ? 2 : 0) | (pixels[2] > 128 ? 1 : 0);
            int expected = (index % 60) switch { < 7 => 4, < 24 => 2, < 43 => 1, < 48 => 7, _ => 6 };
            if (rgb != expected) throw new InvalidDataException($"{info.Format} frame {index}: {rgb} != {expected}");
            Index = index;
            // Advance only after a real upload. The tiny first bias avoids rounding below a frame boundary.
            Step = 1d / 60 + (index == 0 ? 1e-6 : 0);
        }
    }
}
