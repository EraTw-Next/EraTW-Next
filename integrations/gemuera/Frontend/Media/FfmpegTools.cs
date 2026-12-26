#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

internal sealed record MediaInfo(int Width, int Height, double FramesPerSecond, bool HasAudio, string Format)
{
    internal const int SampleRate = 48000;
    internal const int SamplesPerBlock = 512;
    internal int FrameBytes => checked(Width * Height * 4);
}

internal static class FfmpegTools
{
    internal static readonly string[] Extensions = [".mp4", ".webm", ".gif", ".webp", ".apng"];

    internal static string Resolve(string tool, string? directory)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        foreach (string folder in Directories(directory ?? Environment.GetEnvironmentVariable("ERATW_FFMPEG_DIR")))
        {
            string file = Path.Combine(folder.Trim('"'), name);
            if (Path.IsPathFullyQualified(file) && File.Exists(file)) return file;
        }
        throw new FileNotFoundException($"找不到 {name}，请设置 ERATW_FFMPEG_DIR 或 PATH。");
    }

    private static IEnumerable<string> Directories(string? directory)
    {
        if (!string.IsNullOrWhiteSpace(directory))
        {
            yield return Path.GetFullPath(directory);
            yield break;
        }
        yield return Path.Combine(AppContext.BaseDirectory, "ffmpeg");
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (entry.Length != 0) yield return entry;
        if (!OperatingSystem.IsWindows()) yield break;
        string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Packages");
        if (!Directory.Exists(packages)) yield break;
        foreach (var package in Directory.EnumerateDirectories(packages, "Gyan.FFmpeg_*"))
            foreach (var release in Directory.EnumerateDirectories(package, "ffmpeg-*").OrderDescending())
                yield return Path.Combine(release, "bin");
    }

    internal static string[] ProbeArguments(string file) =>
    [
        "-v", "quiet", "-protocol_whitelist", "file,pipe", "-show_entries",
        "format=format_name:stream=codec_type,width,height,avg_frame_rate,r_frame_rate", "-of", "json", "-i", file
    ];

    internal static MediaInfo Probe(DecoderProcess probe)
    {
        // Read before waiting: even valid containers may have many streams and fill the pipe.
        var bytes = new byte[65536];
        int used = 0;
        while (used < bytes.Length)
        {
            int read = probe.Output.Read(bytes, used, bytes.Length - used);
            if (read == 0) break;
            used += read;
        }
        if (used == bytes.Length || !probe.WaitForExit(2000) || probe.ExitCode != 0)
            throw new InvalidDataException("无法探测媒体或文件已损坏。");
        using var doc = JsonDocument.Parse(bytes.AsMemory(0, used));
        var streams = doc.RootElement.GetProperty("streams").EnumerateArray();
        var video = streams.First(s => s.GetProperty("codec_type").GetString() == "video");
        bool audio = streams.Any(s => s.GetProperty("codec_type").GetString() == "audio");
        int w = video.GetProperty("width").GetInt32(), h = video.GetProperty("height").GetInt32();
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192 || (long)w * h > 4096 * 2160)
            throw new InvalidDataException($"不支持的画面尺寸 {w}×{h}。");
        string format = doc.RootElement.GetProperty("format").GetProperty("format_name").GetString()!;
        double fps = Rate("avg_frame_rate");
        if (fps <= 0) fps = Rate("r_frame_rate");
        // The fps filter resamples by PTS. A finer grid preserves variable animation delays.
        if (format is "gif" or "apng" or "webp_anim") fps = 60;
        return new MediaInfo(w, h, Math.Clamp(fps > 0 ? fps : 30, 1, 60), audio, format);

        double Rate(string field)
        {
            if (!video.TryGetProperty(field, out var value) || value.GetString()?.Split('/') is not [var n, var d])
                return 0;
            return int.TryParse(n, out int top) && int.TryParse(d, out int bottom) && bottom > 0
                ? (double)top / bottom : 0;
        }
    }

    // FFmpeg 9's webp_anim stalls when -stream_loop seeks past a finite ANIM.
    // Give the demuxer a seekable view with loop count zero. ANIM has a 6-byte
    // payload, so two high bytes of its little-endian length are guaranteed zero.
    // No temporary copy, writable asset, or frame cache is needed.
    private static string LoopingWebP(string file)
    {
        using var source = File.OpenRead(file);
        source.Position = 12; // RIFF size and WEBP tag
        Span<byte> header = stackalloc byte[8];
        while (source.Position + 8 <= source.Length)
        {
            source.ReadExactly(header);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (header[..4].SequenceEqual("ANIM"u8) && size == 6)
            {
                long loop = source.Position + 4;
                source.Position = loop;
                source.ReadExactly(header[..2]);
                if (BinaryPrimitives.ReadUInt16LittleEndian(header) == 0) return file;
                if (file.Contains('|')) throw new InvalidDataException("WebP 路径不能包含竖线。");
                return $"concat:subfile,,end,{loop},,:{file}|subfile,,start,{loop-7},end,{loop-5},,:{file}|" +
                    $"subfile,,start,{loop+2},,:{file}";
            }
            source.Position += size + (size & 1);
        }
        throw new InvalidDataException("缺少 WebP 动画头。");
    }

    internal static string[] DecodeArguments(string file, MediaInfo info)
    {
        // Both outputs share a demux timeline, including codec padding and stream offsets.
        // fd 2 is binary PCM, so never mix diagnostic text into that pipe.
        bool webp = info.Format == "webp_anim";
        var args = new List<string> { "-nostdin", "-hide_banner", "-v", "quiet", "-nostats",
            "-protocol_whitelist", webp ? "file,concat,subfile" : "file,pipe", "-threads", "2", "-stream_loop", "-1" };
        if (webp)
        {
            file = LoopingWebP(file);
            args.AddRange(["-f", "webp_anim", "-ignore_loop", "0"]);
        }
        string rate = info.FramesPerSecond.ToString("0.########", CultureInfo.InvariantCulture);
        args.AddRange(["-noautorotate", "-i", file, "-map", "0:v:0", "-an", "-vf", $"fps={rate}:start_time=0",
            "-pix_fmt", "rgba", "-threads", "1", "-f", "rawvideo", "pipe:1"]);
        if (info.HasAudio)
            args.AddRange(["-map", "0:a:0", "-vn", "-af", "aresample=48000:async=1:first_pts=0",
                "-ar", "48000", "-ac", "2", "-f", "f32le", "pipe:2"]);
        return args.ToArray();
    }
}
