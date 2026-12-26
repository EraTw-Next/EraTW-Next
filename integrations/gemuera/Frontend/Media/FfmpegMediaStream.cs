#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace EraTW.Next.GEmuera;

internal interface IMediaSink
{
    long PlayedFrames { get; }
    bool PushPcm(ReadOnlySpan<byte> pcm);
    void Present(MediaInfo info, byte[] pixels, long index);
}

/// <summary>Single-use playback. The owner pumps and disposes on the UI thread.</summary>
internal sealed class FfmpegMediaStream : IDisposable
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string? _tools;
    private readonly Timer _watch;
    private DecoderProcess? _child;
    private volatile MediaInfo? _info;
    private volatile string? _failure;
    private volatile bool _closed;
    private volatile bool _decoding;
    private MediaBlocks? _video, _audio;
    private long _lastRead = Stopwatch.GetTimestamp();
    private double _time;
    private bool _started;

    public MediaInfo? Info => _info;
    public string? Failure => _failure;
    public int? DecoderId { get { lock (_gate) return _decoding ? _child?.Id : null; } }

    public FfmpegMediaStream(string path, string? toolsDirectory = null)
    {
        _path = path;
        _tools = toolsDirectory;
        _watch = new Timer(CheckProgress, null, 1000, 1000);
        new Thread(Open) { IsBackground = true, Name = "Media / RGBA" }.Start();
    }

    private DecoderProcess? Start(string executable, string[] arguments)
    {
        lock (_gate)
        {
            if (_closed) return null;
            return _child = DecoderProcess.Start(executable, arguments);
        }
    }

    private void Open()
    {
        try
        {
            if (_closed) return;
            if (!Path.IsPathFullyQualified(_path) || !File.Exists(_path) ||
                !Array.Exists(FfmpegTools.Extensions, e => _path.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("找不到支持的本地媒体。");
            var probeTool = FfmpegTools.Resolve("ffprobe", _tools);
            var decoder = FfmpegTools.Resolve("ffmpeg", _tools);
            var probe = Start(probeTool, FfmpegTools.ProbeArguments(_path));
            if (probe is null) return;
            var info = FfmpegTools.Probe(probe);
            lock (_gate)
            {
                if (_closed) return;
                probe.Dispose();
                _child = null;
            }
            var video = new MediaBlocks(2, info.FrameBytes);
            var pcm = info.HasAudio ? new MediaBlocks(48, MediaInfo.SamplesPerBlock * 8) : null;
            var child = Start(decoder, FfmpegTools.DecodeArguments(_path, info));
            if (child is null) return;
            lock (_gate)
            {
                if (_closed) return;
                _video = video;
                _audio = pcm;
                _decoding = true;
                _info = info;
            }
            if (pcm != null)
                new Thread(() => ReadPcm(child, pcm)) { IsBackground = true, Name = "Media / PCM" }.Start();
            while (video.ReadNext(child.Output))
                Volatile.Write(ref _lastRead, Stopwatch.GetTimestamp());
        }
        catch (Exception ex) { Stop(ex.Message); }
    }

    private void ReadPcm(DecoderProcess child, MediaBlocks pcm)
    {
        try { while (pcm.ReadNext(child.Error)) { } }
        catch (Exception ex) { Stop(ex.Message); }
    }

    private void CheckProgress(object? state)
    {
        lock (_gate)
        {
            if (_closed) return;
            if (_decoding && _child!.WaitForExit(0))
                Stop($"FFmpeg 已停止（{_child.ExitCode}）。");
            else if (_video?.Peek() is null && Stopwatch.GetElapsedTime(Volatile.Read(ref _lastRead)).TotalSeconds > 8)
                Stop("媒体探测或解码超时。");
        }
    }

    /// <summary>Use consumed samples, never wall time, when the file has sound.</summary>
    public void Pump(IMediaSink sink, double delta)
    {
        if (_closed || _info is not { } info || _video is not { } video) return;
        if (_audio is { } audio)
        {
            for (int i = 0; i < 16 && audio.Peek() is { } pcm && sink.PushPcm(pcm); i++)
                audio.Release();
            _time = Math.Max(_time, (double)sink.PlayedFrames / MediaInfo.SampleRate);
        }
        else if (_started) _time += Math.Max(delta, 0);
        long wanted = (long)(_time * info.FramesPerSecond);
        if (video.Due(wanted, out long index) is not { } pixels) return;
        try
        {
            sink.Present(info, pixels, index);
            _started = true;
        }
        finally { video.Release(); }
    }

    private void Stop(string? failure)
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            _watch.Dispose();
            _video?.Close();
            _audio?.Close();
            _video = _audio = null;
            _info = null;
            _child?.Dispose();
            _child = null;
            _failure = failure;
        }
    }

    public void Dispose() => Stop(null);
}
