#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

/// <summary>Keep one active block and at most one pending block. No I/O in Poll.</summary>
internal sealed class BadAppleReader
{
    private const int BlockSize = 8;
    private sealed class Block(int first)
    {
        public readonly string[]?[] Frames = new string[BlockSize][];
        public string? Failure;
        public int Offset(int frame) => (frame - first + BadAppleClock.Count) % BadAppleClock.Count;
        public int Number(int offset) => (first - 1 + offset) % BadAppleClock.Count + 1;
    }

    private readonly string _root;
    private BadAppleSource? _source;
    private volatile bool _stopped;
    private byte[]? _audio;
    private Block? _current;
    private Task<Block> _pending;
    public string? Failure { get; private set; }

    public BadAppleReader(string root)
    {
        _root = root;
        _pending = Read(1);
    }

    private Task<Block> Read(int first) => Task.Run(() =>
    {
        var block = new Block(first);
        try
        {
            if (_stopped) return block;
            bool opening = _source == null;
            _source ??= new BadAppleSource(_root);
            for (int i = 0; i < BlockSize && !_stopped; i++)
            {
                block.Frames[i] = _source.ReadFrame(block.Number(i));
                if (i == 0 && opening && !_stopped) _audio = _source.ReadAudio();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or NotSupportedException or ArgumentException)
        {
            // Earlier frames in the same block remain playable.
            block.Failure = e.Message;
        }
        return block;
    });

    public byte[]? TakeAudio() => Interlocked.Exchange(ref _audio, null);

    public string[]? Poll(int frame)
    {
        if (_stopped || Failure != null) return null;
        if (_current == null || _current.Offset(frame) >= BlockSize)
        {
            if (!_pending.IsCompleted) return null;
            var ready = _pending.GetAwaiter().GetResult();
            if (ready.Offset(frame) >= BlockSize)
            {
                // The clock can skip a block during a stall. Discard the stale
                // result and seek directly instead of replaying the backlog.
                _pending = Read(frame);
                return null;
            }
            _current = ready;
            if (ready.Failure == null) _pending = Read(ready.Number(BlockSize));
        }
        var result = _current.Frames[_current.Offset(frame)];
        if (result == null) Failure = _current.Failure;
        return result;
    }

    public async Task StopAsync()
    {
        _stopped = true;
        await _pending.ConfigureAwait(false);
        _source?.Dispose();
    }
}
