#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

// Main thread only. Changing devices invalidates both media clocks. Also
// sample periodically because the OS can reroute "Default" without renaming it.
internal static class AudioOutput
{
    private static ulong _next;
    private static double _seconds;
    internal static void Register(BackendSettingsBridge bridge, IPresentationMute mute) =>
        bridge.AudioOutput(AudioServer.GetDriverName, AudioServer.GetOutputDeviceList, () => AudioServer.OutputDevice,
            name => { AudioServer.OutputDevice = name; _next = 0; }, mute.ProtectOutput);

    public static double LatencySeconds
    {
        get
        {
            ulong now = Time.GetTicksMsec();
            if (now >= _next)
            {
                _seconds = AudioServer.GetOutputLatency();
                _next = now + 2000;
            }
            return _seconds;
        }
    }
}

/// <summary>Godot owns the texture and generator. The decoder never touches a node.</summary>
internal sealed partial class MediaSurface : TextureRect, IMediaSink
{
    private FfmpegMediaStream? _stream;
    private Image? _image;
    private ImageTexture? _texture;
    private AudioStreamPlayer? _player;
    private AudioStreamGenerator? _generator;
    private AudioStreamGeneratorPlayback? _playback;
    private int _capacity;
    private PcmPlaybackClock _clock;
    private long _submitted;
    private Task _retiring = Task.CompletedTask;
    internal Task DecoderRelease { get; private set; } = Task.CompletedTask;
    private float _gain = 1;
    private bool _muted, _paused;

    public string? Failure { get; private set; }
    public int? DecoderId => _stream?.DecoderId;
    internal int? PcmSkips => _playback?.GetSkips();
    public long FrameIndex { get; private set; } = -1;
    public event Action<string>? Failed;

    public MediaSurface()
    {
        Name = "MediaSurface";
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.KeepAspectCentered;
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        SetProcess(false);
    }

    public void Play(string path)
    {
        Stop();
        Failure = null;
        _stream = new FfmpegMediaStream(path);
        SetProcess(true);
    }

    public void SetGain(float volume, bool muted)
    {
        _gain = float.IsFinite(volume) ? Math.Clamp(volume, 0, 1) : 0;
        _muted = muted;
        if (_player is not null) _player.VolumeLinear = muted ? 0 : _gain;
    }

    internal void SetPaused(bool paused)
    {
        _paused = paused;
        SyncPlayback();
    }

    // Let FFmpeg fill both bounded queues while the first texture is
    // pending. The mixer must not consume the opening before it can be seen.
    private void SyncPlayback()
    {
        if (_player?.Stream != null) _player.StreamPaused = _paused || FrameIndex < 0;
    }

    public override void _Process(double delta) => Pump(delta);

    // ProcessFrame resumes construction before _Process. Service an already
    // playing soundtrack at that boundary, using only actual mixed samples.
    internal void PumpBeforeBuild()
    {
        if (_playback != null && FrameIndex >= 0) Pump(0);
    }

    private void Pump(double delta)
    {
        if (_paused || _stream is not { } stream) return;
        stream.Pump(this, delta);
        if (stream.Failure is not { } error) return;
        Stop();
        Failure = error;
        Failed?.Invoke(error);
    }

    // The first upload owns all Godot wrappers. Update the same RID and Image in steady state.
    void IMediaSink.Present(MediaInfo info, byte[] pixels, long index)
    {
        if (_image == null)
        {
            _image = Image.CreateFromData(info.Width, info.Height, false, Image.Format.Rgba8, pixels);
            Texture = _texture = ImageTexture.CreateFromImage(_image);
        }
        else
        {
            _image.SetData(info.Width, info.Height, false, Image.Format.Rgba8, pixels);
            _texture!.Update(_image);
        }
        bool first = FrameIndex < 0;
        FrameIndex = index;
        if (first) SyncPlayback();
    }

    bool IMediaSink.PushPcm(ReadOnlySpan<byte> pcm)
    {
        if (_playback is null)
        {
            if (_player == null)
            {
                _player = new AudioStreamPlayer { Name = "MediaSound" };
                if (AudioServer.GetBusIndex(PresentationBuses.Media) >= 0) _player.Bus = PresentationBuses.Media;
                AddChild(_player);
            }
            _player.Stream = _generator = new AudioStreamGenerator
                { MixRate = MediaInfo.SampleRate, BufferLength = (float)PcmDelivery.LeadFrames / MediaInfo.SampleRate };
            _player.VolumeLinear = _muted ? 0 : _gain;
            _player.Play();
            SyncPlayback();
            _playback = (AudioStreamGeneratorPlayback)_player.GetStreamPlayback();
            // Godot 4.7's playback keeps a raw generator pointer. Stop schedules
            // one last mix, so the generator must live as long as the playback.
            using var owner = Variant.From(_generator);
            _playback.SetMeta("_next_generator", owner);
            _capacity = _playback.GetFramesAvailable();
        }
        var frames = MemoryMarshal.Cast<byte, Vector2>(pcm);
        if (!_playback.CanPushBuffer(frames.Length) || !_playback.PushBuffer(frames)) return false;
        _submitted += frames.Length;
        return true;
    }

    // The available count is free capacity, not queued PCM. Underruns add no playback time.
    long IMediaSink.PendingOutputFrames => _clock.PendingOutputFrames;

    public long PlayedFrames
    {
        get
        {
            if (_playback is null) return 0;
            long mixed = _submitted - (_capacity - _playback.GetFramesAvailable());
            return _clock.Update(mixed, AudioServer.GetTimeSinceLastMix(), AudioServer.GetTimeToNextMix(), AudioOutput.LatencySeconds);
        }
    }

    // Stop decoding immediately. A short fade may still use the last uploaded
    // texture and already buffered samples until Stop releases the Godot objects.
    public void EndDecoding()
    {
        SetProcess(false);
        if (_stream != null)
        {
            DecoderRelease = _stream.ShutdownAsync();
            TrackRelease(DecoderRelease);
        }
        _stream = null;
    }

    public void Stop()
    {
        EndDecoding();
        Failure = null;
        FrameIndex = -1;
        Texture = null;
        _texture?.Dispose();
        _texture = null;
        _image?.Dispose();
        _image = null;
        if (_player != null)
        {
            _player.Stop();
            _player.Stream = null;
        }
        if (_playback != null)
        {
            TrackRelease(RetireAsync(_playback));
            _playback = null;
        }
        _generator?.Dispose();
        _generator = null;
        _submitted = 0;
        _clock = default;
    }

    private void TrackRelease(Task release)
    {
        if (!release.IsCompletedSuccessfully)
            _retiring = _retiring.IsCompletedSuccessfully ? release : Task.WhenAll(_retiring, release);
    }

    private async Task RetireAsync(AudioStreamGeneratorPlayback playback)
    {
        using (playback)
        {
            // Our wrapper is the last owner once the mixer has retired the playback.
            // Looking it up again by ID would create another managed reference.
            ulong limit = Time.GetTicksMsec() + 1000;
            while (IsInstanceValid(this) && IsInsideTree() && playback.GetReferenceCount() > 1)
            {
                if (Time.GetTicksMsec() >= limit)
                {
                    GD.PushWarning("媒体音轨仍在等待音频设备释放");
                    break;
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
    }

    public Task ShutdownAsync()
    {
        Stop();
        return _retiring;
    }

    public override void _ExitTree() => Stop();
}
