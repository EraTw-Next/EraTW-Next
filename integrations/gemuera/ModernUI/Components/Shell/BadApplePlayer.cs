#nullable enable
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>One visit to the title's original character animation. All Godot calls stay on the UI thread.</summary>
internal sealed partial class BadApplePlayer : Control
{
    private readonly AudioStreamPlayer _sound = new() { Name = "BadAppleSound" };
    private readonly Stopwatch _silent = new();
    private BadAppleReader? _reader;
    private BadAppleClock _clock;
    private AudioStreamMP3? _track;
    private double _duration;
    private bool _paused;
    private Task _retiring = Task.CompletedTask;
    private string[]? _rows;
    private SystemFont? _font;
    private const int FontSize = 24;
    private float _width, _height, _ascent;

    public int FrameIndex { get; private set; }
    public bool IsReady => FrameIndex > 0;
    public bool Failed => Failure != null;
    public string? Failure { get; private set; }
    public long PlayedFrames => (long)(_clock.Position * 44100);

    public BadApplePlayer()
    {
        Name = "BadApplePlayer";
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        ClipContents = true;
        AddChild(_sound);
        Resized += QueueRedraw;
        Hide();
        SetProcess(false);
    }

    public bool TryStart(string? root, float volume)
    {
        Stop();
        if (!BadAppleSource.IsLocal(root)) return false;
        SetAudio(volume, false);
        _reader = new BadAppleReader(root!);
        SetProcess(true);
        return true;
    }

    public void SetAudio(float volume, bool muted) =>
        _sound.VolumeLinear = muted || !float.IsFinite(volume) ? 0 : Math.Clamp(volume, 0, 1);

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (!IsReady) return;
        if (_track != null) _sound.StreamPaused = paused;
        else if (paused) _silent.Stop();
        else _silent.Start();
    }

    private void BeginClock(byte[]? music)
    {
        if (music != null)
        {
            _track = AudioStreamMP3.LoadFromBuffer(music);
            if (_track != null && (_duration = _track.GetLength()) > 0)
            {
                _track.Loop = true;
                _sound.Stream = _track;
                if (AudioServer.GetBusIndex(PresentationBuses.Media) >= 0) _sound.Bus = PresentationBuses.Media;
                _sound.Play();
                return;
            }
            _track?.Dispose();
            _track = null;
        }
        _silent.Restart();
    }

    public override void _Process(double delta)
    {
        if (_paused || _reader == null) return;
        int next = _track != null
            ? _clock.Audio(_sound.GetPlaybackPosition(), _duration, AudioServer.GetTimeSinceLastMix() - AudioOutput.LatencySeconds)
            : BadAppleClock.Silent(_silent.Elapsed.TotalSeconds);
        if (next == FrameIndex) return;
        if (_reader.Poll(next) is { } lines)
        {
            if (!IsReady) BeginClock(_reader.TakeAudio());
            PresentGrid(next, lines);
        }
        else if (_reader.Failure is { } failure)
        {
            Stop();
            Failure = failure;
        }
    }

    internal void PresentGrid(int number, string[] lines)
    {
        if (ReferenceEquals(_rows, lines)) return;
        FrameIndex = number;
        _rows = lines;
        Show();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_rows == null || Size.X <= 0 || Size.Y <= 0) return;
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        if (_font == null)
        {
            _font = new SystemFont { FontNames = ["SimHei", "Consolas", "DejaVu Sans Mono", "monospace"] };
            _width = _font.GetStringSize(new string('@', BadAppleSource.Columns), fontSize: FontSize).X;
            _height = _font.GetHeight(FontSize);
            _ascent = _font.GetAscent(FontSize);
        }
        // 150 half-width columns and 45 full-height rows form a 5:3 canvas.
        float cell = Math.Min(Size.X / BadAppleSource.Columns, Size.Y / (BadAppleSource.Rows * 2));
        var extent = new Vector2(cell * BadAppleSource.Columns, cell * 2 * BadAppleSource.Rows);
        DrawSetTransform((Size - extent) / 2, 0, new Vector2(extent.X / _width, cell * 2 / _height));
        var ink = new Color("e7e4dc");
        for (int row = 0; row < BadAppleSource.Rows; row++)
            DrawString(_font, new Vector2(0, row * _height + _ascent), _rows[row],
                HorizontalAlignment.Left, -1, FontSize, ink);
    }

    public void Stop()
    {
        SetProcess(false);
        Hide();
        if (_reader != null)
        {
            var stop = _reader.StopAsync();
            _retiring = _retiring.IsCompletedSuccessfully ? stop : Task.WhenAll(_retiring, stop);
            _reader = null;
        }
        _sound.Stop();
        _sound.Stream = null;
        _track?.Dispose();
        _track = null;
        _silent.Reset();
        _paused = false;
        _rows = null;
        _clock = default;
        FrameIndex = 0;
        Failure = null;
    }

    public Task ShutdownAsync()
    {
        Stop();
        return _retiring;
    }

    public override void _ExitTree()
    {
        Stop();
        _font?.Dispose();
        _font = null;
    }
}
