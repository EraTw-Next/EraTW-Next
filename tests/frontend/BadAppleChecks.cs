using System.IO.Compression;
using System.Text;
using EraTW.Next.GEmuera;
using static Program;

internal static class BadAppleChecks
{
    public static void Run()
    {
        Timing();
        Assets();
        BackgroundReads();
    }

    private static void Timing()
    {
        var clock = new BadAppleClock();
        const double duration = 9664512d / 44100;
        Check(clock.Audio(0, duration, -.05) == 1, "starting latency must not wrap");
        Check(clock.Audio(1.45, duration, -.03) == 43 &&
              clock.Audio(1.48, duration, -.03) == 44, "first transition follows heard audio");
        Check(clock.Audio(1.46, duration, -.03) == 44, "mix jitter must not rewind");
        Check(clock.Audio(217.1, duration, 0) == 6514, "33ms is not a sample clock");
        Check(clock.Audio(219.12, duration, 0) == 6572, "hold the last frame for the audio tail");
        Check(clock.Audio(.01, duration, -.05) == 6572 && clock.Audio(.10, duration, -.05) == 2,
            "the loop must wait for the delayed mix");
        Check(BadAppleClock.Silent(0) == 1 && BadAppleClock.Silent(1.47) == 45 &&
              BadAppleClock.Silent(6572d / 30 + .04) == 2, "silent loop uses elapsed time");
    }

    private static string Grid(char cell, string separator = "\r\n") =>
        string.Join(separator, Enumerable.Repeat(new string(cell, 150), 45));

    private static void BackgroundReads()
    {
        using var fixture = new MediaFixtures();
        var path = Path.Combine(fixture.Root, "resources.pak");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var sound = zip.CreateEntry("sound/bad-apple-audio.mp3").Open()) sound.Write("ID3"u8);
            foreach (int frame in Enumerable.Range(1, 20).Append(6572))
            {
                using var output = zip.CreateEntry($"bad/bad_apple{frame}.txt").Open();
                output.Write(Encoding.ASCII.GetBytes(Grid((char)('A' + frame % 24))));
            }
        }
        var reader = new BadAppleReader(fixture.Root);
        try
        {
            bool first = true;
            foreach (int frame in new[] { 1, 2, 7, 8, 9, 16, 18, 6572, 1, 18, 1 })
            {
                string[]? rows = null;
                Check(SpinWait.SpinUntil(() => (rows = reader.Poll(frame)) != null || reader.Failure != null, 5000)
                      && rows?[0][0] == 'A' + frame % 24, "late prefetch, skip or wrap presented a stale frame");
                Check((reader.TakeAudio() != null) == first, "one audio stream per visit");
                first = false;
            }
            Check(SpinWait.SpinUntil(() => reader.Poll(21) == null && reader.Failure != null, 5000),
                "missing frame did not report a failure");
        }
        finally { reader.StopAsync().GetAwaiter().GetResult(); }
        Check(reader.Poll(1) == null, "stopped worker published a frame");
        for (int i = 0; i < 5; i++)
            new BadAppleReader(path).StopAsync().GetAwaiter().GetResult();
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    private static void Assets()
    {
        using var fixture = new MediaFixtures();
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "bad")).FullName;
        var blank = Grid(' ');
        string file = Path.Combine(folder, "bad_apple1.txt");
        File.WriteAllText(file, blank, Encoding.ASCII);
        using (var source = new BadAppleSource(fixture.Root))
        {
            string[] rows = source.ReadFrame(1);
            Check(rows.Length == 45 && rows.All(row => row == new string(' ', 150)),
                "full-space frames and trailing spaces carry timing and geometry");
            Check(source.ReadAudio() is null, "silent source");
        }
        string archive = Path.Combine(fixture.Root, "resources.pak");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            void Add(string name, string data)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(Encoding.ASCII.GetBytes(data));
            }
            Add("resources/bad/bad_apple1.txt", Grid('@', "\n"));
            Add("bad/bad_apple6572.txt", Grid('#'));
            Add("sound/bad-apple-audio.MP3", "ID3");
            Add("bad/bad_apple2.txt", blank[1..]);
            Add("bad/bad_apple3.txt", new string(' ', 100_000));
        }
        using (var source = new BadAppleSource(fixture.Root))
            Check(source.ReadFrame(1)[0][0] == ' ', "loose frames take precedence");
        using (var source = new BadAppleSource(archive))
        {
            Check(source.ReadFrame(1)[44][149] == '@' && source.ReadFrame(6572)[0][0] == '#',
                "archive selection must use the numeric name");
            Check(source.ReadAudio()?.AsSpan().SequenceEqual("ID3"u8) == true, "packed sound");
            foreach (int id in new[] { 2, 3 })
            {
                try { source.ReadFrame(id); throw new Exception("malformed frame accepted"); }
                catch (InvalidDataException) { }
            }
        }
        Check(Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories).Length == 2,
            "archive entries must remain in memory");
    }
}
