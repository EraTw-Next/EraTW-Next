using System.Diagnostics;
using EraTW.Next.GEmuera;
using static Program;

internal static class DisplayAspectChecks
{
    public static void Run()
    {
        using var fixture = new MediaFixtures();
        string source = Path.Combine(fixture.Root, "widescreen.mp4");
        fixture.Generate(source, "-f", "lavfi", "-i", "color=red:size=96x64:duration=1:rate=12",
            "-vf", "drawbox=x=48:y=0:w=48:h=64:color=blue:t=fill,setsar=2");
        foreach (int angle in new[] { 90, 0, -90, 180 })
        {
            string clip = Path.Combine(fixture.Root, "turn" + angle + ".mp4");
            fixture.Generate(clip, "-display_rotation:v:0", angle.ToString(), "-i", source, "-c", "copy");
            using var stream = new FfmpegMediaStream(clip);
            var sample = new Corners(angle);
            var clock = Stopwatch.StartNew();
            while (sample.Last < 15)
            {
                if (stream.Failure is string failure) throw new InvalidDataException(failure);
                Check(clock.Elapsed.TotalSeconds < 6, $"rotation {angle} stalled");
                stream.Pump(sample, .016);
                Thread.Sleep(2);
            }
        }
    }

    private sealed class Corners(int angle) : IMediaSink
    {
        internal long Last = -1;
        public long PlayedFrames => 0;
        public bool PushPcm(ReadOnlySpan<byte> pcm) => throw new InvalidDataException("Unexpected audio");
        public void Present(MediaInfo info, byte[] pixels, long index)
        {
            (int width, int height) = Math.Abs(angle) == 90 ? (64, 192) : (192, 64);
            Check(info.Width == width && info.Height == height && pixels.Length == width * height * 4,
                $"Rotation {angle}, SAR 2:1 expected {width}x{height}, got {info.Width}x{info.Height}");
            bool redFirst = angle is 0 or -90;
            int first = redFirst ? 0 : 2, last = redFirst ? 2 : 0;
            Check(pixels[first] > 230 && pixels[last] < 20 && pixels[pixels.Length - 4 + last] > 230 &&
                pixels[pixels.Length - 4 + first] < 20 && index > Last, $"Incorrect pixel orientation at {angle}/{index}");
            Last = index;
        }
    }
}
