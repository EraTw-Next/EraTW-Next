using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using EraTW.Next.GEmuera;
using static Program;

// A valid header and first audio packets do not guarantee a complete soundtrack.
internal static class AudioDamageChecks
{
    public static void Run()
    {
        using var fixtures = new MediaFixtures();
        CheckTrack(fixtures, false);
        CheckTrack(fixtures, true);
    }

    private static void CheckTrack(MediaFixtures fixtures, bool all)
    {
        string path = Path.Combine(fixtures.Root, all ? "silent.mp4" : "damaged.mp4");
        string seconds = all ? "4" : "1";
        fixtures.Generate(path, "-f", "lavfi", "-i", $"testsrc2=size=160x96:rate=30:duration={seconds}",
            "-f", "lavfi", "-i", $"sine=frequency=660:sample_rate=48000:duration={seconds}",
            "-threads", "2", "-c:v", "libx264", "-c:a", "aac");
        byte[] bytes = File.ReadAllBytes(path);
        using (var probe = DecoderProcess.Start(FfmpegTools.Resolve("ffprobe", null), "-v", "quiet",
            "-select_streams", "a:0", "-show_entries", "packet=pts_time,pos,size", "-of", "json", path))
        {
            using var doc = JsonDocument.Parse(probe.Output);
            Check(probe.WaitForExit(2000) && probe.ExitCode == 0, "Audio packet inventory");
            foreach (var packet in doc.RootElement.GetProperty("packets").EnumerateArray())
            {
                if (!all && double.Parse(packet.GetProperty("pts_time").GetString()!, CultureInfo.InvariantCulture) < .25) continue;
                int pos = int.Parse(packet.GetProperty("pos").GetString()!, CultureInfo.InvariantCulture);
                int count = int.Parse(packet.GetProperty("size").GetString()!, CultureInfo.InvariantCulture);
                bytes.AsSpan(pos, count).Clear();
            }
        }
        File.WriteAllBytes(path, bytes);

        using var stream = new FfmpegMediaStream(path);
        var sink = new DamagedSink();
        var timer = Stopwatch.StartNew();
        int polls = 0;
        while (sink.Index < (all ? 300 : 90))
        {
            if (stream.Failure is string error) throw new InvalidDataException(error);
            Check(timer.Elapsed.TotalSeconds < 8, $"Audio damage froze video at {sink.Index}, PCM={sink.Sent}");
            var before = (sink.PlayedFrames, sink.Sent, sink.Index);
            sink.PlayedFrames = Math.Min(sink.Sent, sink.PlayedFrames + 480);
            stream.Pump(sink, .01);
            // This sink owns a simulated 10 ms clock. A Sleep(2) per tick on
            // Windows can take 15.6 ms, exceeding 8 s even with a full buffer.
            if (before != (sink.PlayedFrames, sink.Sent, sink.Index)) { polls = 0; continue; }
            if ((++polls & 255) == 0) Thread.Sleep(1);
            else Thread.Yield();
        }
        if (all)
        {
            Check(sink.Tones == 0 && (stream.RecoveredVideoOnly || sink.Silent == 3 * 24000),
                "Unexpected sound after corrupt AAC");
            Console.WriteLine($"  Unreadable AAC: videoOnly={stream.RecoveredVideoOnly} last={sink.Index}");
            return;
        }
        Check(!stream.RecoveredVideoOnly && sink.Tones == 7 && sink.Silent == 3 * 24000,
            $"Lost valid audio or silence after damage, tones={sink.Tones}, silent={sink.Silent}");
        Console.WriteLine($"  Damaged AAC: loops=3 validStarts=3 silentTail={sink.Silent} last={sink.Index}");
    }

    private sealed class DamagedSink : IMediaSink
    {
        public long PlayedFrames { get; set; }
        public int Sent, Tones, Silent;
        public long Index = -1;

        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (Sent - PlayedFrames + pcm.Length / 8 > 5760) return false;
            var data = MemoryMarshal.Cast<byte, float>(pcm);
            for (int i = 0; i < data.Length; i += 2, Sent++)
            {
                if (Sent >= 3 * MediaInfo.SampleRate) continue;
                int sample = Sent % MediaInfo.SampleRate;
                if (sample < 9600 && Math.Abs(data[i]) > .001f) Tones |= 1 << (Sent / MediaInfo.SampleRate);
                if (sample is >= 19200 and < 43200 && data[i] == 0 && data[i + 1] == 0) Silent++;
            }
            return true;
        }

        public void Present(MediaInfo info, byte[] pixels, long index) => Index = index;
    }
}
