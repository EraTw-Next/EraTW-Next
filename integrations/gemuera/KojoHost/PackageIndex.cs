#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

public readonly record struct PackageKey(uint Domain, uint ActorNo, uint Author, uint EventClass, uint EventKey, uint Variant)
    : IComparable<PackageKey>
{
    internal static PackageKey Read(ReadOnlySpan<byte> s) => new(U(s), U(s[4..]), U(s[8..]), U(s[12..]), U(s[16..]), U(s[20..]));
    private static uint U(ReadOnlySpan<byte> s) => BinaryPrimitives.ReadUInt32LittleEndian(s);
    public int CompareTo(PackageKey other)
    {
        int c = Domain.CompareTo(other.Domain);
        if (c == 0) c = ActorNo.CompareTo(other.ActorNo);
        if (c == 0) c = Author.CompareTo(other.Author);
        if (c == 0) c = EventClass.CompareTo(other.EventClass);
        if (c == 0) c = EventKey.CompareTo(other.EventKey);
        return c != 0 ? c : Variant.CompareTo(other.Variant);
    }
}

public sealed class PackageIndex
{
    private readonly PackageReader reader;
    private readonly (PackageKey Key, uint Page, uint Count)[] roots;
    private static uint U(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
    private static NodeRef Target(ReadOnlySpan<byte> data) => new(U(data[24..]), U(data[28..]));
    internal PackageIndex(PackageReader reader, byte[] data)
    {
        this.reader = reader;
        roots = new (PackageKey, uint, uint)[data.Length / 32];
        var seen = new HashSet<uint>();
        for (int i = 0; i < roots.Length; ++i)
        {
            var row = data.AsSpan(i * 32, 32);
            var key = PackageKey.Read(row);
            var page = Target(row);
            if (i != 0 && roots[i - 1].Key.CompareTo(key) >= 0 || !seen.Add(page.Block) ||
                reader.Kind(page.Block) != 4 || page.Node is 0 or > 8192) throw new PackageException("PACK_ROUTE");
            roots[i] = (key, page.Block, page.Node);
        }
        if (roots.Length == 0 || reader.CountKind(4) != seen.Count) throw new PackageException("PACK_ROUTE");
    }

    internal void Walk(Action<PackageKey, NodeRef> visit)
    {
        for (int i = 0; i < roots.Length; ++i)
        {
            var root = roots[i];
            using var page = reader.Acquire(root.Page);
            PackageKey previous = default;
            if (page.Count != root.Count) throw new PackageException("PACK_ROUTE");
            for (uint j = 1; j <= page.Count; ++j)
            {
                var row = page.Record(j);
                var key = PackageKey.Read(row);
                if ((j == 1 ? key != root.Key : previous.CompareTo(key) >= 0) ||
                    i + 1 < roots.Length && roots[i + 1].Key.CompareTo(key) <= 0) throw new PackageException("PACK_ROUTE");
                visit(key, Target(row));
                previous = key;
            }
        }
    }

    public bool Resolve(in PackageKey key, out NodeRef entry)
    {
        entry = default;
        int lo = 0, hi = roots.Length;
        while (lo < hi)
        {
            int m = lo + (hi - lo) / 2;
            if (roots[m].Key.CompareTo(key) <= 0) lo = m + 1; else hi = m;
        }
        if (lo == 0) return false;
        var root = roots[lo - 1];
        var page = reader.Pin(root.Page);
        try
        {
            if (page.Count != root.Count || PackageKey.Read(page.Record(1)) != root.Key ||
                lo < roots.Length && PackageKey.Read(page.Record(page.Count)).CompareTo(roots[lo].Key) >= 0)
                throw new PackageException("PACK_ROUTE", $"block={root.Page} offset={reader.Offset(root.Page)} event={key}");
            lo = 1; hi = (int)page.Count;
            while (lo <= hi)
            {
                int m = lo + (hi - lo) / 2;
                var row = page.Record((uint)m);
                int order = PackageKey.Read(row).CompareTo(key);
                if (order == 0) { entry = Target(row); return true; }
                if (order < 0) lo = m + 1; else hi = m - 1;
            }
            return false;
        }
        finally { reader.Release(page); }
    }
}
