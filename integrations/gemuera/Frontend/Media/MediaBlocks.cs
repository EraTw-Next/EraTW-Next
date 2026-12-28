#nullable enable
using System.IO;
using System.Threading;

namespace EraTW.Next.GEmuera;

// One producer and one UI consumer. Neither the blocking read nor the texture upload
// holds the gate. A slot stays owned until the consumer has finished using its bytes.
internal sealed class MediaBlocks(int capacity, int bytes)
{
    private readonly object _gate = new();
    private readonly byte[][] _blocks = Allocate(capacity, bytes);
    private int _head, _count;
    private bool _closed, _uploading;
    private long _produced, _wanted = -1;
    private readonly long[] _timestamps = new long[capacity];

    private static byte[][] Allocate(int capacity, int bytes)
    {
        var blocks = new byte[capacity][];
        for (int i = 0; i < capacity; i++) blocks[i] = new byte[bytes];
        return blocks;
    }

    internal bool ReadNext(Stream input)
    {
        byte[] slot;
        lock (_gate)
        {
            while (!_closed && _count == _blocks.Length) Monitor.Wait(_gate);
            if (_closed) return false;
            slot = _blocks[(_head + _count) % _blocks.Length];
        }
        input.ReadExactly(slot);
        lock (_gate)
        {
            if (_closed) return false;
            // Catch up at pipe speed, retaining the newest due frame even
            // if a burst ends here. The UI may still own the previous bytes.
            long index = _produced++;
            if (index <= _wanted && _count > 0 && !_uploading) Release();
            _timestamps[(_head + _count) % _blocks.Length] = index;
            _count++;
            return true;
        }
    }

    internal byte[]? Peek()
    {
        lock (_gate) return _closed || _count == 0 ? null : _blocks[_head];
    }

    internal byte[]? Due(long wanted, out long index)
    {
        lock (_gate)
        {
            _wanted = wanted;
            while (_count > 1 && _timestamps[(_head + 1) % _blocks.Length] <= wanted)
                Release();
            index = _timestamps[_head];
            if (_closed || _count == 0 || index > wanted) return null;
            _uploading = true;
            return _blocks[_head];
        }
    }

    internal void Release()
    {
        lock (_gate)
        {
            _uploading = false;
            _head = (_head + 1) % _blocks.Length;
            _count--;
            Monitor.Pulse(_gate);
        }
    }

    internal void Close()
    {
        lock (_gate)
        {
            _closed = true;
            Monitor.PulseAll(_gate);
        }
    }
}
