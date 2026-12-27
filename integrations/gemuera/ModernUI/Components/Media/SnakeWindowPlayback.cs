#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class SceneMediaWindow
{
    private CancellationTokenSource? _opening;
    private Task<SnakeReady>? _source;
    private SnakeReady? _ready;
    private SnakeFrame? _frame;
    private string? _sheetKey;
    private Task _releasing = Task.CompletedTask;

    // The same epoch may replace the desired crop while its one sheet is still loading.
    // A manual close removes the source and keeps the epoch claimed.
    public void Show(SnakeMedia media, long epoch)
    {
        if (media.Entry == null && media.Frame == null)
        {
            Play(media.File, epoch);
            return;
        }
        if (epoch < 0 || epoch < Epoch) return;
        InvalidateEpoch(epoch);
        if (!_claimed)
        {
            _claimed = true;
            _sheetKey = media.Identity;
            _opening = new CancellationTokenSource();
            var token = _opening.Token;
            _source = Task.Run(() => SnakeReady.Load(media, token), token);
        }
        else if (_source == null || media.Frame == null || _sheetKey != media.Identity) return;
        _frame = media.Frame;
        SetProcess(true);
    }

    private bool PumpSnake()
    {
        if (_source == null) return true;
        if (!_source.IsCompleted) return false;
        try
        {
            if (_ready == null)
            {
                _ready = _source.GetAwaiter().GetResult();
                if (_ready.Clip is { PlaybackPath: null })
                {
                    Stop();
                    return false;
                }
                if (_ready.Clip?.PlaybackPath is { } path) _surface.Play(path);
            }
            if (_frame != null)
            {
                _ready.Present(_surface, _frame);
                _frame = null;
            }
            return true;
        }
        catch (Exception e) when (SnakeMediaCatalog.Unavailable(e) || e is OperationCanceledException)
        {
            Stop();
            PlaybackFailed?.Invoke("场景资源无法读取或图集区域无效。");
            return false;
        }
    }

    private void ReleaseSnake()
    {
        _opening?.Cancel();
        _opening?.Dispose();
        _opening = null;
        _frame = null;
        _ready = null;
        _sheetKey = null;
        if (_source is not { } source) return;
        _source = null;
        // Wait for a late ZIP read even if its epoch never reached the presentation thread.
        var decoder = _surface.DecoderRelease;
        var release = Task.Run(async () =>
        {
            try
            {
                if ((await source.ConfigureAwait(false)).Clip is { } clip)
                    await clip.ReleaseAfterAsync(decoder).ConfigureAwait(false);
            }
            catch (Exception e) when (SnakeMediaCatalog.Unavailable(e) || e is OperationCanceledException) { }
        });
        _releasing = _releasing.IsCompleted ? release : Task.WhenAll(_releasing, release);
    }

    private sealed class SnakeReady
    {
        public SnakePrepared? Clip { get; private init; }
        private int _width, _height;
        private byte[]? _sheet, _crop;
        private MediaInfo? _info;

        public static SnakeReady Load(SnakeMedia media, CancellationToken token)
        {
            var opened = media.Open(token);
            if (opened.Sheet is not { } bytes) return new SnakeReady { Clip = opened };

            // Only a worker-local Image is touched here. No nodes, textures or scene state.
            token.ThrowIfCancellationRequested();
            using var image = new Image();
            if (image.LoadWebpFromBuffer(bytes) != Error.Ok) throw new InvalidDataException();
            image.Convert(Image.Format.Rgba8);
            token.ThrowIfCancellationRequested();
            return new SnakeReady
            {
                _width = image.GetWidth(), _height = image.GetHeight(), _sheet = image.GetData()
            };
        }

        public void Present(IMediaSink sink, SnakeFrame frame)
        {
            if (_sheet == null || frame.X < 0 || frame.Y < 0 || frame.Width <= 0 || frame.Height <= 0 ||
                frame.X > _width - frame.Width || frame.Y > _height - frame.Height)
                throw new InvalidDataException();
            _info ??= new MediaInfo(frame.Width, frame.Height, 1, false, "atlas");
            if (_info.Width != frame.Width || _info.Height != frame.Height) throw new InvalidDataException();
            _crop ??= new byte[_info.FrameBytes];
            int stride = 4 * frame.Width;
            for (int row = 0; row < frame.Height; row++)
                Buffer.BlockCopy(_sheet, 4 * ((frame.Y + row) * _width + frame.X), _crop, row * stride, stride);
            sink.Present(_info, _crop, frame.Index);
        }
    }
}
