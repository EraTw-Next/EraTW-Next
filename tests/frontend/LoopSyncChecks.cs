using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using EraTW.Next.GEmuera;
using static Program;

// Compare positions in the decoded streams, independently of the device.
// Each white pulse has a simultaneous louder tone on a continuous carrier.
internal static class LoopSyncChecks
{
    private const int Rate = 30, Step = MediaInfo.SampleRate / Rate;

    public static void Run()
    {
        using var fixtures = new MediaFixtures();
        foreach (string ext in new[] { "mp4", "webm" })
        foreach (int frames in new[] { 30, 6, 120, 240 })
        {
            string duration = (frames / (double)Rate).ToString(CultureInfo.InvariantCulture);
            string file = Path.Combine(fixtures.Root, $"loop-{frames}.{ext}");
            string trigger = frames == 6 ? "between(t,0.09999,0.159)" : "between(mod(t,1),0.29999,0.459)";
            string[] codec = ext == "mp4" ? ["-c:v", "libx264", "-c:a", "aac"] :
                ["-c:v", "libvpx-vp9", "-c:a", "libopus"];
            int hz = frames == 30 && ext == "mp4" ? 44100 : 48000;
            fixtures.Generate(file, ["-f", "lavfi", "-i",
                $"color=black:s=96x64:r={Rate}:d={duration},drawbox=c=white:t=fill:enable='{trigger}'",
                "-f", "lavfi", "-i", $"aevalsrc='if({trigger},0.55,0.1)*sin(2*PI*660*t)':s={hz}:d={duration}",
                "-threads", "2", .. codec]);
            using var stream = new FfmpegMediaStream(file);
            var sink = new PulseSink();
            var timer = Stopwatch.StartNew();
            int? pid = null;
            int polls = 0;
            while (sink.Index < Rate * 60)
            {
                if (stream.Failure is string error) throw new InvalidDataException(error);
                Check(timer.Elapsed.TotalSeconds < 15, $"{ext} {duration}s did not advance at frame {sink.Index}");
                // One sample past each boundary avoids testing double rounding.
                sink.PlayedFrames = Math.Min(sink.Sent, (sink.Index + 1) * Step + 1);
                long before = sink.Index;
                stream.Pump(sink, 0);
                int? decoder = stream.DecoderId;
                pid ??= decoder;
                Check(decoder == pid && !stream.RecoveredVideoOnly, "Unexpected restart");
                if (before != sink.Index) continue;
                if ((++polls & 255) == 0) Thread.Sleep(1);
                else Thread.Yield();
            }
            int count = sink.Flashes.Count;
            Check(count >= 59 && sink.Pulses.Count >= count, $"Missing markers {ext} {count}/{sink.Pulses.Count}");
            double skew = sink.Flashes.Zip(sink.Pulses, (v, a) => Math.Abs(v - a) / 48d).Max();
            Console.WriteLine($"  {duration}s {ext} markers={count}, maxSkew={skew:F2}ms, quiet={sink.Quiet / 48d:F2}ms");
            Check(skew < (frames <= 120 ? 2 : 45) && sink.Quiet < 96,
                $"Loop gained a gap or lost sync in {ext} {duration}s");
        }
    }

    private sealed class PulseSink : IMediaSink
    {
        public long PlayedFrames { get; set; }
        public long Index = -1, Sent;
        public int Quiet;
        public readonly List<long> Flashes = [], Pulses = [];
        private bool _lit;
        private int _silent;

        public void Present(MediaInfo info, byte[] pixels, long index)
        {
            Check(index == Index + 1 && PlayedFrames - index * Step is 0 or 1, "Out-of-order frame");
            bool white = pixels[0] > 128;
            if (!_lit && white) Flashes.Add(index * Step);
            _lit = white;
            Index = index;
        }

        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (Sent - PlayedFrames + pcm.Length / 8 > 5760) return false;
            var samples = MemoryMarshal.Cast<byte, float>(pcm);
            for (int i = 0; i < samples.Length; i += 2)
            {
                float sound = Math.Abs(samples[i]);
                if (sound < .001f) Quiet = Math.Max(Quiet, ++_silent);
                else _silent = 0;
                if (sound > .2f && (Pulses.Count == 0 || Sent + i / 2 - Pulses[^1] > 8000))
                    Pulses.Add(Sent + i / 2);
            }
            Sent += pcm.Length / 8;
            return true;
        }
    }
}
