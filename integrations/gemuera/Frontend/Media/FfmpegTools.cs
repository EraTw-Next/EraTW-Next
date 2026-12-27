#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

internal sealed record MediaInfo(int Width, int Height, double FramesPerSecond, bool HasAudio, string Format,
    double AudioTailSeconds = 0, int LoopSamples = 0)
{
    internal const int SampleRate = 48000;
    internal const int SamplesPerBlock = 512;
    internal int FrameBytes => checked(Width * Height * 4);
    internal bool HasAudioTail => HasAudio && AudioTailSeconds > .25;
}

internal static class FfmpegTools
{
    internal static readonly string[] Extensions = [".mp4", ".webm", ".gif", ".webp", ".apng"];

    internal static string Resolve(string tool, string? directory)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        bool denied = false;
        foreach (string folder in Directories(directory ?? Environment.GetEnvironmentVariable("ERATW_FFMPEG_DIR")))
        {
            string file = Path.Combine(folder.Trim('"'), name);
            if (!Path.IsPathFullyQualified(file) || !File.Exists(file)) continue;
            // X_OK checks the current user and noexec mounts without launching
            // untrusted files. Keep looking through PATH for a usable tool.
            if (!OperatingSystem.IsLinux() || LinuxDecoderSupervisor.CanExecute(file)) return file;
            denied = true;
        }
        if (denied) throw new UnauthorizedAccessException($"{name} 没有执行权限。");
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
        "format=format_name:stream=codec_type,codec_name,width,height,sample_aspect_ratio,avg_frame_rate," +
        "r_frame_rate,start_time,duration,nb_frames,nb_read_packets:stream_tags=DURATION" +
        ":stream_disposition=attached_pic:stream_side_data=rotation", "-of", "json",
        // WebM usually lacks nb_frames. Never walk an unbounded movie at startup.
        .. (file.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) && new FileInfo(file).Length <= 8 * 1024 * 1024
            ? new[] { "-count_packets" } : Array.Empty<string>()),
        "-i", file
    ];

    private static async System.Threading.Tasks.Task DrainProbeDiagnostics(Stream diagnostics)
    {
        try { await diagnostics.CopyToAsync(Stream.Null, 16384).ConfigureAwait(false); }
        // The owner closes both pipes on cancellation or invalid probe output.
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }

    internal static MediaInfo Probe(DecoderProcess probe)
    {
        // Wrappers may emit diagnostics even in quiet mode. Drain concurrently
        // only during probing. The decoder uses the same channel for PCM.
        _ = DrainProbeDiagnostics(probe.Error);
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
        var video = streams.FirstOrDefault(s => s.GetProperty("codec_type").GetString() == "video" &&
            !(s.TryGetProperty("disposition", out var flags) && flags.TryGetProperty("attached_pic", out var cover)
                && cover.GetInt32() == 1));
        if (video.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("文件中没有可播放的视频轨。");
        var sound = streams.FirstOrDefault(s => s.GetProperty("codec_type").GetString() == "audio");
        bool audio = sound.ValueKind == JsonValueKind.Object;
        double tail = audio && StreamEnd(sound) is double a && StreamEnd(video) is double v
            ? Math.Max(0, a - v) : 0;
        int w = video.GetProperty("width").GetInt32(), h = video.GetProperty("height").GetInt32();
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192 || (long)w * h > 4096 * 2160)
            throw new InvalidDataException($"不支持的画面尺寸 {w}×{h}。");
        (w, h) = DisplaySize(video, w, h);
        string format = doc.RootElement.GetProperty("format").GetProperty("format_name").GetString()!;
        double fps = Rate("avg_frame_rate");
        if (fps <= 0) fps = Rate("r_frame_rate");
        // The fps filter resamples by PTS. A finer grid preserves variable animation delays.
        if (format is "gif" or "apng" or "webp_anim") fps = 60;
        int loop = audio && fps is >= 1 and <= 60 && fps == Rate("r_frame_rate")
            ? LoopSamples(video, sound, fps) : 0;
        return new MediaInfo(w, h, Math.Clamp(fps > 0 ? fps : 30, 1, 60), audio, format, tail, loop);

        double Rate(string field)
        {
            if (!video.TryGetProperty(field, out var value) || value.GetString()?.Split('/') is not [var n, var d])
                return 0;
            return int.TryParse(n, out int top) && int.TryParse(d, out int bottom) && bottom > 0
                ? (double)top / bottom : 0;
        }
    }

    // Only repeat a complete, aligned short soundtrack with an integral
    // number of samples. Other tracks keep their original PTS and gaps.
    private static int LoopSamples(JsonElement video, JsonElement sound, double fps)
    {
        static bool StartsAtZero(JsonElement stream) =>
            stream.TryGetProperty("start_time", out var start) &&
            double.TryParse(start.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t == 0;

        static int PacketCount(JsonElement stream) =>
            (stream.TryGetProperty("nb_frames", out var n) || stream.TryGetProperty("nb_read_packets", out n)) &&
            int.TryParse(n.GetString(), out int count) ? count : 0;

        int frames = PacketCount(video);
        if (!StartsAtZero(video) || !StartsAtZero(sound) || PacketCount(sound) <= 0 ||
            StreamEnd(video) is not double end || end is <= 0 or > 4 ||
            StreamEnd(sound) is not double audioEnd || !sound.TryGetProperty("codec_name", out var codec) ||
            codec.GetString() is not ("aac" or "opus") ||
            audioEnd < end - .001 || audioEnd > end + (codec.GetString() == "opus" ? .01 : .001) ||
            frames < 2 || Math.Abs(frames / fps - end) > .001)
            return 0;
        double samples = frames / fps * MediaInfo.SampleRate;
        return Math.Abs(Math.Round(samples) - samples) < .001 ? (int)Math.Round(samples) : 0;
    }

    private static double? StreamEnd(JsonElement stream)
    {
        static bool Seconds(string? text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

        if (stream.TryGetProperty("duration", out var duration) && Seconds(duration.GetString(), out double length)
            && length > 0)
            return length + (stream.TryGetProperty("start_time", out var start) &&
                Seconds(start.GetString(), out double offset) ? offset : 0);
        // Matroska/WebM usually reports the track end as HH:MM:SS.nnnnnnnnn.
        if (stream.TryGetProperty("tags", out var tags) && tags.TryGetProperty("DURATION", out var tag)
            && tag.GetString()?.Split(':') is [var h, var m, var s] && int.TryParse(h, out int hours) && hours >= 0
            && int.TryParse(m, out int minutes) && minutes is >= 0 and < 60
            && Seconds(s, out double seconds) && seconds is >= 0 and < 60)
            return hours * 3600d + minutes * 60 + seconds;
        return null;
    }

    // ImageTexture has square pixels and no container metadata. Match the
    // display matrix applied by FFmpeg and bound even extreme pixel ratios.
    private static (int, int) DisplaySize(JsonElement video, int w, int h)
    {
        if (video.TryGetProperty("sample_aspect_ratio", out var sar) &&
            sar.GetString()?.Split(':') is [var a, var b] &&
            int.TryParse(a, out int x) && int.TryParse(b, out int y) && x > 0 && y > 0 && x != y)
        {
            double width = w * (double)x / y;
            double shrink = Math.Min(1, Math.Min(8192 / width, Math.Sqrt(4096d * 2160 / (width * h))));
            w = Math.Max(1, (int)Math.Round(width * shrink));
            h = Math.Max(1, (int)Math.Round(h * shrink));
            if ((long)w * h > 4096 * 2160) w = 4096 * 2160 / h;
        }
        if (video.TryGetProperty("side_data_list", out var entries))
            foreach (var entry in entries.EnumerateArray())
                if (entry.TryGetProperty("rotation", out var degrees) && degrees.TryGetInt32(out int angle) &&
                    Math.Abs(angle % 180) == 90) return (h, w);
        return (w, h);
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
        // One process, two pipes. Normal playback follows the original timestamps.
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
        // Keep the pipe geometry fixed even if a stream changes dimensions.
        args.AddRange(["-i", file]);
        bool shortLoop = info.HasAudio && info.LoopSamples > 0;
        // Seeking AAC/Opus repeatedly reintroduces codec padding. Decode one
        // unlooped audio pass (at most four seconds of stereo f32), leaving the
        // video input free to seek without backpressure from unused audio.
        // Let a partially decoded short track flush its valid prefix and
        // padding at EOF even if most of the AAC/Opus packets failed.
        if (shortLoop) args.AddRange(["-max_error_rate", "1", "-protocol_whitelist", "file,pipe",
            "-threads", "1", "-i", file]);
        // Sparse audio can leave the next PCM packet many seconds beyond
        // the two-frame video queue. Give audio an independent demux cursor
        // in the same process so neither pipe can starve the other's clock.
        else if (info.HasAudio)
            args.AddRange(["-protocol_whitelist", "file,pipe", "-threads", "1", "-stream_loop", "-1", "-i", file]);
        args.AddRange(["-map", "0:V:0", "-an", "-vf"]);
        string geometry = $"scale={info.Width}:{info.Height},setsar=1";
        // The fps filter needs a lookahead frame, which can arrive many
        // seconds later for a cover or short video with a long soundtrack.
        // Output-side CFR can emit the very last frame before filling the gap.
        if (info.HasAudioTail)
            args.AddRange([geometry, "-r", rate, "-fps_mode", "cfr"]);
        else
        {
            string reset = "";
            if (shortLoop)
            {
                int count = (int)Math.Round(info.LoopSamples * info.FramesPerSecond / MediaInfo.SampleRate);
                // Remove seek padding at the loop boundary only. Preserve frame
                // spacing inside the loop before resampling onto the output grid.
                reset = $"setpts='if(eq(mod(N,{count}),0),N/({rate}*TB),PREV_OUTPTS+PTS-PREV_INPTS)',";
            }
            args.Add($"{reset}fps={rate}:start_time=0,{geometry}");
        }
        args.AddRange(["-pix_fmt", "rgba", "-threads", "1", "-f", "rawvideo", "pipe:1"]);
        if (info.HasAudio)
        {
            string audio = shortLoop
                ? $"aresample=48000:ochl=stereo:osf=flt:async=1:first_pts=0,atrim=end_sample={info.LoopSamples}," +
                    // A damaged tail can decode fewer samples than the container declared.
                    // Give aloop a complete period so it cannot starve the video pipe.
                    // Fully synthetic silence has no input PTS. Stamp the
                    // resampled PCM timeline, including its original gaps.
                    $"apad=whole_len={info.LoopSamples},asetpts=N/SR/TB,aloop=loop=-1:size={info.LoopSamples}"
                : "aresample=48000:async=1500:first_pts=0";
            // Reserve bounded packet space for silence emitted in a burst when
            // the next audio packet follows a long hole in the timestamps.
            args.AddRange(["-map", "1:a:0", "-vn", "-af", audio,
                "-ar", "48000", "-ac", "2", "-thread_queue_size", "192", "-f", "f32le", "pipe:2"]);
            // Keep input 0's full loop duration. Dropping its audio altogether
            // would restart the picture as soon as the shorter video ends.
            // The null muxer discards these compressed packets without I/O.
            if (info.HasAudioTail)
                args.AddRange(["-map", "0:a:0", "-vn", "-c:a", "copy", "-f", "null", "-"]);
            // Conversely the PCM cursor needs the picture's timeline when
            // the sound ends first. A header-only WebM audio stream has no
            // timestamps to seek at all until a real packet is mapped.
            else if (!shortLoop)
                args.AddRange(["-map", "1:V:0", "-an", "-c:v", "copy", "-f", "null", "-"]);
        }
        return args.ToArray();
    }
}
