using System.Diagnostics;
using EraTW.Next.GEmuera;

internal sealed class MediaFixtures : IDisposable
{
    public readonly string Root = Directory.CreateTempSubdirectory("EraTW media 测试 ").FullName;
    public string Clip(string extension, string name = "sample", int rate = 12)
    {
        string file = Path.Combine(Root, name + "." + extension);
        if (File.Exists(file)) return file;
        var args = new List<string>();
        void Add(params string[] options) => args.AddRange(options);
        Add("-f", "lavfi", "-i",
            name switch {
                "bright" => "color=white:size=384x216:duration=1:rate=12",
                "dark" => "color=black:size=384x216:duration=1:rate=12",
                _ => $"testsrc2=size=96x64:rate={rate}:duration=1"
            });
        if ((extension is "mp4" or "webm") && name is not ("bright" or "dark"))
            Add("-f", "lavfi", "-i", "sine=frequency=660:duration=1:sample_rate=48000", "-shortest");
        if (extension == "webp") Add("-c:v", "libwebp_anim", "-loop", name == "finite" ? "1" : "0");
        Generate(file, args.ToArray());
        return file;
    }

    public void Generate(string file, params string[] args)
    {
        var start = new ProcessStartInfo(FfmpegTools.Resolve("ffmpeg", null)) {
            UseShellExecute = false, CreateNoWindow = true
        };
        foreach (string option in new[] { "-nostdin", "-hide_banner", "-v", "error" }.Concat(args))
            start.ArgumentList.Add(option);
        start.ArgumentList.Add(file);
        using var process = Process.Start(start)!;
        if (!process.WaitForExit(15000)) { process.Kill(true); throw new TimeoutException(file); }
        Program.Check(process.ExitCode == 0 && new FileInfo(file).Length > 0, $"generate {file}");
    }

    public void Dispose() => Directory.Delete(Root, true);
}
