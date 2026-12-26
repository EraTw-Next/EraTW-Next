using System.Diagnostics;
using System.Runtime.InteropServices;
using EraTW.Next.GEmuera;
using static Program;

// A 15-second timestamp hole forces a burst of silence at the next packet.
// Its backpressure must not stall video when the soundtrack resumes.
internal static class AudioGapChecks
{
    public static void Run()
    {
        using var fixtures = new MediaFixtures();
        Parallel.ForEach(new[] { "mp4", "webm" }, ext =>
        {
            string file = Path.Combine(fixtures.Root, "gap." + ext);
            string[] codec = ext == "mp4" ? ["-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac"] :
                ["-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "7", "-c:a", "libopus"];
            fixtures.Generate(file, ["-f", "lavfi", "-i", "testsrc2=s=256x144:r=24:d=20",
                "-f", "lavfi", "-i", "sine=frequency=600:sample_rate=48000:duration=20",
                "-af", "aselect='lt(t,2)+gte(t,17)'", "-threads", "2", "-g", "24", .. codec]);
            using var stream = new FfmpegMediaStream(file);
            var sink = new GapSink();
            var timer = Stopwatch.StartNew();
            while (sink.PlayedFrames < 20 * MediaInfo.SampleRate)
            {
                if (stream.Failure is string error) throw new InvalidDataException(error);
                Check(timer.Elapsed.TotalSeconds < 25, $"No progress at {ext} {sink.Index}");
                stream.Pump(sink, 0);
                sink.Advance();
                Thread.Sleep(5);
            }
            Check(!stream.RecoveredVideoOnly && sink.Before && sink.After &&
                sink.SilentFrames == 710400 && sink.Index >= 476 && sink.WorstLag < 6,
                $"{ext}: silent={sink.SilentFrames} last={sink.Index} lag={sink.WorstLag}");
            Console.WriteLine($"  {ext} silent={sink.SilentFrames} recovered=true maxLag={sink.WorstLag} frames");
        });
    }

    private sealed class GapSink : IMediaSink
    {
        private long _received;
        public long PlayedFrames { get; private set; }
        public long Index = -1, WorstLag, SilentFrames;
        public bool Before, After;

        public void Advance()
        {
            if (PlayedFrames >= MediaInfo.SampleRate)
                WorstLag = Math.Max(WorstLag, PlayedFrames / (MediaInfo.SampleRate / 24) - Index);
            PlayedFrames = Math.Min(_received, PlayedFrames + 960);
        }

        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (_received - PlayedFrames + pcm.Length / 8 > 5760) return false;
            var data = MemoryMarshal.Cast<byte, float>(pcm);
            for (int i = 0; i < data.Length; i += 2, _received++)
            {
                // Stay 100 ms clear of the encoded edges.
                if (_received is >= 100800 and < 811200 && data[i] == 0 && data[i + 1] == 0) SilentFrames++;
                if (Math.Abs(data[i]) < .001f) continue;
                if (_received < 100800) Before = true;
                if (_received >= 811200) After = true;
            }
            return true;
        }

        public void Present(MediaInfo info, byte[] pixels, long index) => Index = index;
    }
}
