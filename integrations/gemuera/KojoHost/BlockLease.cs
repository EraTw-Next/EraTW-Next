#nullable enable
using System;
using System.Buffers.Binary;
using System.Threading;

namespace EraTW.Next.GEmuera;

public sealed class BlockLease : IDisposable
{
    internal sealed class Page(uint id, ushort kind, byte[] data)
    {
        internal readonly uint Id = id;
        internal readonly ushort Kind = kind;
        internal readonly byte[] Bytes = data;
        internal uint Count;
        internal int Pins;
        internal System.Collections.Generic.LinkedListNode<Page> Idle = null!;

        internal void Validate()
        {
            Idle = new(this);
            if (Kind == 4)
            {
                if ((Bytes.Length % 32) != 0) throw new PackageException("PACK_ROUTE");
                Count = (uint)Bytes.Length / 32;
                return;
            }
            if (Bytes.Length < 12) throw new PackageException("PACK_BOUNDS");
            Count = BinaryPrimitives.ReadUInt32LittleEndian(Bytes);
            if (Count == 0 || Count > (Bytes.Length - 8) / 4) throw new PackageException("PACK_BOUNDS");
            int size = Bytes.Length - 8 - (int)Count * 4;
            int last = Offset(0);
            if (last != 0) throw new PackageException("PACK_DECODE");
            for (int i = 1; i <= Count; ++i)
            {
                int end = Offset(i);
                if (end <= last || end > size) throw new PackageException("PACK_BOUNDS");
                last = end;
            }
            if (last != size) throw new PackageException("PACK_DECODE");
        }

        private int Offset(int n) => BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(4 + n * 4));
        internal ReadOnlySpan<byte> Record(uint n)
        {
            if (n == 0 || n > Count) throw new PackageException("PACK_BOUNDS");
            if (Kind == 4) return Bytes.AsSpan(((int)n - 1) * 32, 32);
            int begin = Offset((int)n - 1);
            return Bytes.AsSpan(8 + (int)Count * 4 + begin, Offset((int)n) - begin);
        }
    }

    private PackageReader? owner;
    internal readonly Page Data;
    internal BlockLease(PackageReader reader, Page page) { owner = reader; Data = page; }
    public uint Block => Data.Id;
    public uint Count => Data.Count;
    public ReadOnlySpan<byte> Record(uint number) => owner != null ? Data.Record(number) : throw new ObjectDisposedException(nameof(BlockLease));
    public void Dispose() => Interlocked.Exchange(ref owner, null)?.Release(Data);
}
