#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace EraTW.Next.GEmuera;

// Per mounted package; open and authenticate the small page index on first use.
// Each request seeks to and inflates exactly one record; no original ERB at run time.
internal sealed class F002Archive : IDisposable
{
    internal const string Source = "ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb";
    internal const string SourceSha = "468ccdd062de132c80746b8cbc42b881f8204e090ee562dad82c32160379eb85";
    private const string IndexSha = "02C3AD9ED87F1B7B75A14C6BE1C57A509D55F2D5FF025E066C3273CC56D55FAE";
    private const int Count = 174, Row = 60;
    private readonly byte[] table = new byte[Count * Row];
    private readonly (long Position, int Length)[] pages = new (long, int)[Count];
    private readonly FileStream stream;
    internal F002Archive(string path, string packSha)
    {
        stream = File.OpenRead(path);
        try
        {
            using var r = new BinaryReader(stream, Encoding.UTF8, true);
            if (!r.ReadBytes(8).AsSpan().SequenceEqual("F002AA01"u8) ||
                !r.ReadBytes(32).AsSpan().SequenceEqual(Convert.FromHexString(packSha)))
                throw new InvalidDataException("F002 package mismatch");
            stream.ReadExactly(table);
            if (Convert.ToHexString(SHA256.HashData(table)) != IndexSha)
                throw new InvalidDataException("F002 source index mismatch");
            for (int i = 0; i < Count; ++i)
            {
                int n = r.ReadInt32();
                if (n is < 1 or > 16448 || n > stream.Length - stream.Position)
                    throw new InvalidDataException("F002 page boundary");
                pages[i] = (stream.Position, n);
                stream.Position += n;
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("F002 trailing bytes");
        }
        catch { stream.Dispose(); throw; }
    }
    internal (int Page, int Last, string Text) Read(uint first, uint last, ulong begin, ulong end)
    {
        for (int i = 0; i < Count; ++i)
        {
            var r = table.AsSpan(i * Row, Row);
            if (BinaryPrimitives.ReadUInt32LittleEndian(r) != first ||
                BinaryPrimitives.ReadUInt64LittleEndian(r[8..]) != begin ||
                BinaryPrimitives.ReadUInt64LittleEndian(r[16..]) != end) continue;
            int trueLast = BinaryPrimitives.ReadInt32LittleEndian(r[4..]);
            if (last != first && last != trueLast) break;
            stream.Position = pages[i].Position;
            var compressed = new byte[pages[i].Length];
            stream.ReadExactly(compressed);
            using var z = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
            var raw = new byte[BinaryPrimitives.ReadInt32LittleEndian(r[24..])];
            z.ReadExactly(raw);
            if (z.ReadByte() != -1 || !SHA256.HashData(raw).AsSpan().SequenceEqual(r[28..]))
                throw new InvalidDataException($"F002 corrupt page {i + 1}");
            return (i + 1, trueLast, new UTF8Encoding(false, true).GetString(raw));
        }
        throw new InvalidDataException($"F002 unknown executed span {first}:{begin}-{end}");
    }
    public void Dispose() => stream.Dispose();
}

internal sealed class F002CharacterArtAdapter(string path, string packSha) : IDisposable
{
    internal sealed record Frame(ActorBinding Source, int Page, string Text);
    private F002Archive? archive;
    private static long serial;
    private static Frame? published;
    private Frame? owned;
    private object? activation;
    internal static Frame? Visible => Volatile.Read(ref published);

    internal void Show(object frame, string eventKey, uint first, uint last, ulong begin, ulong end)
    {
        var page = (archive ??= new(path, packSha)).Read(first, last, begin, end);
        var binding = new ActorBinding(49, "天空录觉", eventKey, Interlocked.Increment(ref serial),
            F002Archive.Source, (int)first, page.Last, packSha);
        activation = frame;
        Volatile.Write(ref published, owned = new(binding, page.Page, page.Text));
    }
    internal void End(object frame)
    {
        if (ReferenceEquals(activation, frame)) Clear();
    }
    internal void Clear()
    {
        activation = null;
        if (owned is not null) Interlocked.CompareExchange(ref published, null, owned);
        owned = null;
    }
    internal static void Skip(Frame frame) => Interlocked.CompareExchange(ref published, null, frame);
    public void Dispose() { Clear(); archive?.Dispose(); archive = null; }
}
