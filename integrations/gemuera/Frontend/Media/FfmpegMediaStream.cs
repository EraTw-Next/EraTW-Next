#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal interface IMediaSink
{
    long PlayedFrames { get; }
    long PendingOutputFrames => 0;
    bool PushPcm(ReadOnlySpan<byte> pcm);
    void Present(MediaInfo info, byte[] pixels, long index);
}

/// <summary>Single-use playback. The owner pumps and disposes on the UI thread.</summary>
internal sealed class FfmpegMediaStream : IDisposable
{
    private readonly string _path;
    private readonly string? _tools;
    private DecoderRun _run;
    private Task _previous = Task.CompletedTask;

    public FfmpegMediaStream(string path, string? toolsDirectory = null)
    {
        _path = path;
        _tools = toolsDirectory;
        _run = new DecoderRun(path, toolsDirectory, false);
    }

    public MediaInfo? Info => _run.Info;
    public string? Failure => _run.Failure;
    public int? DecoderId => _run.DecoderId;
    public bool RecoveredVideoOnly { get; private set; }

    public void Pump(IMediaSink sink, double delta)
    {
        _run.Pump(sink, delta);
        if (!_run.MissingAudio || RecoveredVideoOnly) return;
        // A decoder with a missing audio stream can block both pipes. Its
        // readers and watchdog belong to that attempt alone. Detach before
        // retrying once, before any texture or PCM reached the surface.
        RecoveredVideoOnly = true;
        _previous = _run.ShutdownAsync();
        _run = new DecoderRun(_path, _tools, true);
    }

    public void Dispose() => _run.Dispose();

    public Task ShutdownAsync()
    {
        var current = _run.ShutdownAsync();
        return _previous.IsCompletedSuccessfully ? current : Task.WhenAll(_previous, current);
    }
}

// Count accepted blocks, never guessed device progress. A slow video reader
// can recover from a short stall without the audio clock running away.
internal struct PcmDelivery
{
    internal const int LeadFrames = MediaInfo.SampleRate / 5;
    private long _sent;
    private long _presented;

    internal readonly bool Drained(long played, long pending) => played + pending >= _sent;

    internal void Presented(long index) => _presented = index;

    internal bool TryPush(IMediaSink sink, MediaInfo info, ReadOnlySpan<byte> pcm)
    {
        long end = _sent + pcm.Length / 8;
        if (!info.HasAudioTail)
        {
            double period = MediaInfo.SampleRate / info.FramesPerSecond;
            // At low frame rates the clock must still reach the next video
            // frame, including a whole block straddling its timestamp.
            double lead = Math.Max(LeadFrames, period + MediaInfo.SamplesPerBlock);
            // Already mixed but inaudible samples cannot advance PlayedFrames
            // yet. Counting them against the lead can deadlock a slow device.
            if (end - sink.PendingOutputFrames > _presented * period + lead) return false;
        }
        if (!sink.PushPcm(pcm)) return false;
        _sent = end;
        return true;
    }
}

internal sealed class DecoderRun : IDisposable
{
    private readonly bool _videoOnly;
    private readonly Func<string, string[], DecoderProcess> _launch;
    private readonly Action<DecoderProcess> _retire;
    private Task _retiring = Task.CompletedTask;
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Completion => _finished.Task;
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
    private double _time, _starvedSeconds;
    private PcmDelivery _delivery;
    private bool _started, _audioStarted;
    private long _waitingForPcm, _lastAudio;
    public bool MissingAudio { get; private set; }

    public MediaInfo? Info => _info;
    public string? Failure => _failure;
    public int? DecoderId { get { lock (_gate) return _decoding ? _child?.Id : null; } }

    public DecoderRun(string path, string? toolsDirectory, bool videoOnly,
        Func<string, string[], DecoderProcess>? launch = null, Action<DecoderProcess>? retire = null)
    {
        _launch = launch ?? DecoderProcess.Start;
        _retire = retire ?? (process => process.Dispose());
        _path = path;
        _tools = toolsDirectory;
        _videoOnly = videoOnly;
        _watch = new Timer(CheckProgress, null, 1000, 1000);
        new Thread(Open) { IsBackground = true, Name = "Media / RGBA" }.Start();
    }

    private DecoderProcess? Start(string executable, string[] arguments)
    {
        // Startup includes a Linux identity handshake. Never hold the UI's
        // cancellation gate while waiting for a newly scheduled process.
        if (_closed) return null;
        var child = _launch(executable, arguments);
        lock (_gate)
        {
            if (!_closed) return _child = child;
        }
        child.Dispose();
        return null;
    }

    private void Open()
    {
        Thread? audioReader = null;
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
            if (_videoOnly) info = info with { HasAudio = false };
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
            {
                var worker = new Thread(() => ReadPcm(child, pcm)) { IsBackground = true, Name = "Media / PCM" };
                worker.Start();
                audioReader = worker;
            }
            while (video.ReadNext(child.Output))
                Volatile.Write(ref _lastRead, Stopwatch.GetTimestamp());
        }
        catch (Exception ex) { Stop(ex.Message); }
        finally
        {
            // Only the background video worker joins the pipe reader. A late
            // launch rejected by Start has also released its child by now.
            audioReader?.Join();
            Task retiring;
            lock (_gate) retiring = _retiring;
            try
            {
                retiring.GetAwaiter().GetResult();
                _finished.TrySetResult();
            }
            catch (Exception error) { _finished.TrySetException(error); }
        }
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
            else if (_video?.Peek() is null)
            {
                double idle = Stopwatch.GetElapsedTime(Volatile.Read(ref _lastRead)).TotalSeconds;
                // Only tolerate a known gap after a real frame while PCM
                // keeps flowing. No extra grace for startup or a frozen pipe.
                long audio = Volatile.Read(ref _lastAudio);
                double gap = audio != 0 && Stopwatch.GetElapsedTime(audio).TotalSeconds < 8
                    ? _info?.AudioTailSeconds ?? 0 : 0;
                if (idle > 8 + gap) Stop("媒体探测或解码超时。");
            }
        }
    }

    /// <summary>Use consumed samples once a real audio clock is available.</summary>
    private int FeedPcm(IMediaSink sink, MediaInfo info, MediaBlocks audio, int budget)
    {
        while (budget > 0 && audio.Peek() is { } pcm && _delivery.TryPush(sink, info, pcm))
        {
            _audioStarted = true;
            _starvedSeconds = 0;
            if (_started && info.HasAudioTail)
                Volatile.Write(ref _lastAudio, Stopwatch.GetTimestamp());
            audio.Release();
            budget--;
        }
        return budget;
    }

    public void Pump(IMediaSink sink, double delta)
    {
        if (_closed || _info is not { } info || _video is not { } video) return;
        // Refill the whole permitted lead after a costly frame. TryPush still
        // limits every block against the last picture and actual audio clock.
        int budget = (PcmDelivery.LeadFrames + MediaInfo.SamplesPerBlock - 1) / MediaInfo.SamplesPerBlock;
        if (_audio is { } audio)
        {
            budget = FeedPcm(sink, info, audio, budget);
            if (!_audioStarted)
            {
                // PCM blocked by the device is valid. Only retry if video is
                // ready and no audio block (including silence) ever arrived.
                if (audio.Peek() != null || video.Peek() == null) _waitingForPcm = 0;
                else if (_waitingForPcm == 0) _waitingForPcm = Stopwatch.GetTimestamp();
                else if (Stopwatch.GetElapsedTime(_waitingForPcm).TotalMilliseconds >= 500)
                    MissingAudio = true;
                return;
            }
            long played = sink.PlayedFrames;
            _time = Math.Max(_time, (double)played / MediaInfo.SampleRate);
            // A blocked PCM pipe can leave future video frames queued forever.
            // Count only active pumps after all accepted samples reached the mixer.
            if (audio.Peek() == null && video.Peek() != null && _delivery.Drained(played, sink.PendingOutputFrames))
                _starvedSeconds += Math.Clamp(delta, 0, .25);
            else _starvedSeconds = 0;
        }
        else if (_started) _time += Math.Max(delta, 0);
        long wanted = (long)(_time * info.FramesPerSecond);
        if (video.Due(wanted, out long index) is not { } pixels)
        {
            if (_starvedSeconds >= 8) Stop("音频解码超时。");
            return;
        }
        _starvedSeconds = 0;
        try
        {
            sink.Present(info, pixels, index);
            _delivery.Presented(index);
            _started = true;
        }
        finally { video.Release(); }
        // Catch-up advances the lead limit. Use the remaining budget now,
        // before the next UI tick, without crediting any unplayed samples.
        if (index > 0 && budget > 0 && !info.HasAudioTail && _audio is { } ready)
            FeedPcm(sink, info, ready, budget);
    }

    private void Stop(string? failure, bool synchronous = false)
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
            var child = _child;
            _child = null;
            _failure = failure;
            if (child == null) return;
            // Detach immediately. Platform process waits run off the presentation
            // thread and remain part of Completion even if both readers exit first.
            if (synchronous) _retire(child);
            else _retiring = Task.Run(() => _retire(child));
        }
    }

    internal Task ShutdownAsync()
    {
        Stop(null);
        return Completion;
    }

    public void Dispose() => Stop(null, synchronous: true);
}
