#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

public sealed class PackageException : IOException
{
    public string Code { get; }
    public PackageException(string code, string detail = "", Exception? cause = null)
        : base($"{code} {detail}" + (cause == null ? "" : $" cause={cause.Message}"), cause) => Code = code;
}

public sealed record PackageIdentity(long FileBytes, string PackageSha256, string HeaderSha256,
    string DirSha256, string HostAbiAndTablesSha256, string SourceManifestSha256, string ContentRevision)
{
    public string Format => "ETWKJ001";
}

public sealed class PackageReader : IDisposable
{
    private readonly FileStream file;
    private readonly Dictionary<uint, BlockLease.Page> cache = new();
    private readonly object gate = new();
    private readonly int capacity;
    private readonly LinkedList<BlockLease.Page> idle = new();
    private bool disposed;
    private byte[] descriptors = [], dependencies = [];
    internal readonly List<uint> Boot = [], Catalog = [];
    internal ulong Caps { get; private set; }
    internal uint Blocks => (uint)descriptors.Length / 64;
    public PackageIndex Index { get; private set; } = null!;
    public PackageIdentity Identity { get; private set; } = null!;
    public long BytesRead { get; private set; }
    public long DecodedBytes { get; private set; }
    public long CachedBytes { get; private set; }
    public int PinnedPages { get; private set; }
    public long Evictions { get; private set; }
    public event Action<uint,long,int>? ReadObserved;
    public string FileName => file.Name;
    internal Func<Binding, string, Signature, bool>? Authorize { get; private set; }
    internal Func<Binding, string, LegacyItem, bool>? ApproveItem { get; private set; }
    private static uint U(ReadOnlySpan<byte> x) => BinaryPrimitives.ReadUInt32LittleEndian(x);
    private static ushort H(ReadOnlySpan<byte> x) => BinaryPrimitives.ReadUInt16LittleEndian(x);
    private static ulong L(ReadOnlySpan<byte> x) => BinaryPrimitives.ReadUInt64LittleEndian(x);
    internal static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);
    internal static void Check(bool ok, string code = "PACK_DECODE")
    {
        if (!ok) throw new PackageException(code);
    }
    private static void Digest(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> expected) =>
        Check(SHA256.HashData(bytes).AsSpan().SequenceEqual(expected), "PACK_DIGEST");

    private PackageReader(string path, int capacity)
    {
        this.capacity = capacity;
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
    }

    // No grants are inferred from the file. Without an authority only a program
    // with no host bindings is admissible. The launcher also pins the ABI digest.
    public static PackageReader Import(string path, string? trustedHostSha256 = null,
        Func<Binding, string, Signature, bool>? authorize = null, int cacheBytes = 8 << 20,
        Func<Binding, string, LegacyItem, bool>? approveItem = null) =>
        Open(path, null, trustedHostSha256, authorize, cacheBytes, approveItem);

    // Only a previously admitted version from the host's private store may use this path.
    internal static PackageReader OpenCold(string path, PackageIdentity trusted, string host,
        Func<Binding, string, Signature, bool>? authorize = null, int cacheBytes = 8 << 20,
        Func<Binding, string, LegacyItem, bool>? approveItem = null) =>
        Open(path, trusted, host, authorize, cacheBytes, approveItem);

    private static PackageReader Open(string path, PackageIdentity? prior, string? host,
        Func<Binding, string, Signature, bool>? authorize, int capacity, Func<Binding, string, LegacyItem, bool>? approveItem)
    {
        PackageReader? r = null;
        try
        {
            Check(capacity >= 0, "PACK_BOUNDS");
            r = new(path, capacity) { Authorize = authorize, ApproveItem = approveItem };
            r.Directory(prior, host);
            if (prior == null)
            {
                using var admission = new PackageSession(r);
                var manifest = admission.VerifyAll();
                r.Identity = r.Identity with { SourceManifestSha256 = manifest };
            }
            r.Trim();
            return r;
        }
        catch (Exception e)
        {
            r?.Dispose();
            string code = e switch
            {
                PackageException p => p.Code,
                FileNotFoundException or DirectoryNotFoundException => "PACK_MISSING",
                OverflowException or EndOfStreamException or ArgumentOutOfRangeException => "PACK_BOUNDS",
                CoreException { Code: "CAPABILITY_DENIED" } => "PACK_CAPABILITY",
                _ => "PACK_DECODE"
            };
            throw new PackageException(code, $"file={path} phase={(prior == null ? "import" : "cold")}", e);
        }
    }

    private byte[] Read(long offset, int size, uint id = 0)
    {
        Check(offset >= 0 && size >= 0 && size <= file.Length - offset, "PACK_BOUNDS");
        var bytes = new byte[size];
        int done = 0;
        while (done < size)
        {
            int n = RandomAccess.Read(file.SafeFileHandle, bytes.AsSpan(done), offset + done);
            if (n == 0) throw new PackageException("PACK_BOUNDS", $"block={id} offset={offset + done}");
            BytesRead += n;
            ReadObserved?.Invoke(id, offset + done, n);
            done += n;
        }
        return bytes;
    }

    private void Directory(PackageIdentity? prior, string? trustedHost)
    {
        long length = file.Length;
        Check(length is >= 128 and <= 171000000, "PACK_BOUNDS");
        var h = Read(0, 128);
        Check(h.AsSpan(0, 8).SequenceEqual("ETWKJ001"u8) && H(h.AsSpan(8)) == 1 && H(h.AsSpan(10)) == 0, "PACK_VERSION");
        Caps = L(h.AsSpan(48));
        Check((Caps & ~63UL) == 0 && (Caps & 33) == 33, "PACK_CAPABILITY");
        Check(U(h.AsSpan(12)) == 0 && L(h.AsSpan(120)) == 0);
        Check(L(h.AsSpan(16)) == (ulong)length && L(h.AsSpan(24)) == 128 && L(h.AsSpan(32)) == 320 &&
            U(h.AsSpan(40)) == 5 && U(h.AsSpan(44)) > 0, "PACK_BOUNDS");
        var header = Hex(SHA256.HashData(h));
        var host = Hex(h.AsSpan(88, 32));
        var directory = Hex(h.AsSpan(56, 32));
        if (trustedHost != null) Check(host == trustedHost, "PACK_CAPABILITY");
        if (prior != null) Check(prior.FileBytes == length && prior.HeaderSha256 == header &&
            prior.DirSha256 == directory && prior.HostAbiAndTablesSha256 == host, "PACK_DIGEST");
        var dir = Read(128, 320);
        Digest(dir, h.AsSpan(56, 32));
        using var hash = prior == null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        hash?.AppendData(h); hash?.AppendData(dir);
        long cursor = 448;
        int[] stride = [64, 4, 4, 32, 8];
        var sections = new byte[5][];
        for (int i = 0; i < 5; ++i)
        {
            var s = dir.AsSpan(i * 64, 64);
            Check(H(s) == i + 1 && H(s[2..]) == 0 && U(s[28..]) == 0);
            Check(L(s[8..]) == (ulong)cursor && U(s[24..]) == stride[i] &&
                L(s[16..]) == (ulong)U(s[4..]) * (uint)stride[i], "PACK_BOUNDS");
            int size = checked((int)L(s[16..]));
            var data = sections[i] = Read(cursor, size);
            Digest(data, s[32..]);
            hash?.AppendData(data);
            cursor += size;
        }
        descriptors = sections[0]; dependencies = sections[1];
        Check(Blocks == U(h.AsSpan(44)), "PACK_BOUNDS");
        for (uint i = 1; i <= Blocks; ++i)
        {
            var d = Descriptor(i);
            uint stored = U(d[16..]), decoded = U(d[20..]);
            Check(U(d) == i && H(d[4..]) is >= 1 and <= 7 && d[6] <= 1 && d[7] == 0);
            Check(L(d[8..]) == (ulong)cursor && stored is >= 1 and <= 262144 && decoded is >= 1 and <= 262144 &&
                (d[6] == 0 ? stored == decoded : stored < decoded), "PACK_BOUNDS");
            if (d[6] == 1) Check((Caps & 4) != 0, "PACK_CAPABILITY");
            if (Kind(i) == 2) Check((Caps & 2) != 0, "PACK_CAPABILITY");
            uint start = U(d[24..]), count = U(d[28..]), last = 0;
            Check((ulong)start + count <= (ulong)dependencies.Length / 4, "PACK_BOUNDS");
            for (uint j = 0; j < count; ++j)
            {
                uint id = U(dependencies.AsSpan((int)(start + j) * 4));
                Check(id > last && id <= Blocks && id != i);
                last = id;
            }
            if (hash != null)
            {
                var raw = Read(cursor, (int)stored, i);
                if (!SHA256.HashData(raw).AsSpan().SequenceEqual(d[32..]))
                    throw new PackageException("PACK_DIGEST", $"block={i} offset={cursor}");
                hash.AppendData(raw);
            }
            cursor += stored;
        }
        Check(cursor == length, "PACK_BOUNDS");
        var unique = new HashSet<uint>();
        for (int i = 0; i < sections[2].Length; i += 4)
        {
            uint id = U(sections[2].AsSpan(i));
            Check(id != 0 && id <= Blocks && unique.Add(id));
            Boot.Add(id);
        }
        Check(Boot.Count != 0);
        unique.Clear();
        ushort previous = 0;
        for (int i = 0; i < sections[4].Length; i += 8)
        {
            var row = sections[4].AsSpan(i, 8);
            ushort kind = H(row);
            uint id = U(row[4..]);
            Check(kind is >= 1 and <= 3 && kind >= previous && H(row[2..]) == 0 && Kind(id) == kind + 4 && unique.Add(id));
            Catalog.Add(id); previous = kind;
        }
        Check(CountKind(5) + CountKind(6) + CountKind(7) == Catalog.Count);
        Index = new(this, sections[3]);
        string digest = prior?.PackageSha256 ?? Hex(hash!.GetHashAndReset());
        Identity = prior ?? new(length, digest, header, directory, host, "", digest);
    }

    private ReadOnlySpan<byte> Descriptor(uint id)
    {
        Check(id != 0 && id <= Blocks, "PACK_BOUNDS");
        return descriptors.AsSpan(((int)id - 1) * 64, 64);
    }
    public ushort Kind(uint id) => H(Descriptor(id)[4..]);
    internal long Offset(uint id) => (long)L(Descriptor(id)[8..]);
    internal int CountKind(ushort kind)
    {
        int n = 0;
        for (uint i = 1; i <= Blocks; ++i) if (Kind(i) == kind) ++n;
        return n;
    }
    internal void EnqueueDependencies(uint id, Queue<uint> pending)
    {
        var d = Descriptor(id);
        int begin = (int)U(d[24..]), count = (int)U(d[28..]);
        for (int i = 0; i < count; ++i) pending.Enqueue(U(dependencies.AsSpan((begin + i) * 4)));
    }

    // Use a single-byte source so ZLibStream cannot hide an
    // additional stream or trailing bytes in its internal read-ahead buffer.
    private sealed class ExactInput(byte[] data) : MemoryStream(data, false)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);
    }
    private BlockLease.Page Decode(uint id)
    {
        var d = Descriptor(id);
        var data = Read(Offset(id), (int)U(d[16..]), id);
        Digest(data, d[32..]);
        if (d[6] == 1)
        {
            Check(data.Length >= 6 && (data[1] & 32) == 0);
            using var input = new ExactInput(data);
            using var z = new ZLibStream(input, CompressionMode.Decompress);
            var bytes = new byte[(int)U(d[20..])];
            z.ReadExactly(bytes);
            Check(z.ReadByte() == -1 && input.Position == data.Length);
            uint a = 1, b = 0;
            foreach (byte x in bytes) { a = (a + x) % 65521; b = (b + a) % 65521; }
            Check(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(data.Length - 4)) == ((b << 16) | a));
            data = bytes;
        }
        var page = new BlockLease.Page(id, Kind(id), data);
        page.Validate();
        DecodedBytes += data.Length;
        return page;
    }

    public BlockLease Acquire(uint id) => new(this, Pin(id));
    internal BlockLease.Page Pin(uint id)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!cache.TryGetValue(id, out var page))
            {
                long offset = Offset(id);
                try { page = Decode(id); }
                catch (Exception e) when (e is IOException or InvalidDataException)
                {
                    throw new PackageException((e as PackageException)?.Code ?? "PACK_DECODE",
                        $"file={FileName} block={id} offset={offset}", e);
                }
                cache.Add(id, page);
                CachedBytes += page.Bytes.Length;
            }
            if (page.Idle.List != null) idle.Remove(page.Idle);
            if (page.Pins++ == 0) ++PinnedPages;
            Evict(capacity);
            return page;
        }
    }
    internal void Release(BlockLease.Page page)
    {
        lock (gate)
        {
            if (--page.Pins == 0) { --PinnedPages; idle.AddLast(page.Idle); }
            Evict(disposed ? 0 : capacity);
        }
    }
    private void Evict(long limit)
    {
        while (CachedBytes > limit && idle.First is { } node)
        {
            var victim = node.Value;
            idle.RemoveFirst();
            cache.Remove(victim.Id);
            CachedBytes -= victim.Bytes.Length;
            ++Evictions;
        }
    }
    public void Trim() { lock (gate) Evict(0); }
    public PackageSession OpenSession() => new(this);
    public void Dispose()
    {
        lock (gate) { disposed = true; Evict(0); file.Dispose(); }
    }
}
