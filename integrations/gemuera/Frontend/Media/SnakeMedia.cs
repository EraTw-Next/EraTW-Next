#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal sealed record SnakeFrame(string Sequence, int Index, int X, int Y, int Width, int Height);

internal sealed record SnakeMedia(string File, string? Entry = null, SnakeFrame? Frame = null)
{
    public string Identity => Frame == null && Entry == null ? File : File + '\0' + Entry + '\0' + Frame?.Sequence;

    public SnakePrepared Open(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!SnakeMediaCatalog.Available(File)) throw new FileNotFoundException();
        if (Entry == null)
        {
            if (Frame == null) return new SnakePrepared(File);
            using var image = System.IO.File.OpenRead(File);
            return Sheet(ReadBytes(image, image.Length, token));
        }
        using var archive = ZipFile.OpenRead(File);
        var entry = archive.GetEntry(Entry) ?? throw new InvalidDataException("资源项已移除。");
        using var input = entry.Open();
        byte[] bytes = ReadBytes(input, entry.Length, token);
        if (Frame != null) return Sheet(bytes);
        string extension = Path.GetExtension(Entry).ToLowerInvariant();
        if (extension == ".webp" && !AnimatedWebp(new MemoryStream(bytes, writable: false)))
            return new SnakePrepared(null); // A static image is a normal miss, not a decoder failure.
        token.ThrowIfCancellationRequested();
        return SnakePrepared.FromPack(extension, bytes, token);
    }

    // Bound the decompressed size before passing an external sheet to the image loader.
    private static SnakePrepared Sheet(byte[] bytes)
    {
        ReadOnlySpan<byte> header = bytes;
        if (header.Length < 30 || !header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WEBP"u8))
            throw new InvalidDataException();
        var type = header[12..16];
        int width, height;
        if (type.SequenceEqual("VP8X"u8) && (header[20] & 2) == 0)
        {
            width = 1 + (header[24] | header[25] << 8 | header[26] << 16);
            height = 1 + (header[27] | header[28] << 8 | header[29] << 16);
        }
        else if (type.SequenceEqual("VP8L"u8))
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(header[21..]);
            width = 1 + (size & 0x3fff);
            height = 1 + (size >> 14 & 0x3fff);
        }
        else if (type.SequenceEqual("VP8 "u8))
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(header[26..]) & 0x3fff;
            height = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) & 0x3fff;
        }
        else throw new InvalidDataException();
        if (width is <= 0 or > 8192 || height is <= 0 or > 8192 || width * height > 4096 * 2160)
            throw new InvalidDataException();
        return new SnakePrepared(null, sheet: bytes);
    }

    private static byte[] ReadBytes(Stream stream, long length, CancellationToken token)
    {
        if (length is <= 0 or > 64 * 1024 * 1024)
            throw new InvalidDataException("场景资源大小无效。");
        byte[] bytes = GC.AllocateUninitializedArray<byte>((int)length);
        for (int offset = 0; offset < bytes.Length; offset += 65536)
        {
            token.ThrowIfCancellationRequested();
            stream.ReadExactly(bytes.AsSpan(offset, Math.Min(bytes.Length - offset, 65536)));
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("场景资源长度无效。");
        return bytes;
    }

    // A RIFF animation flag alone is insufficient. Some WebPs have just one ANMF.
    internal static bool AnimatedWebp(Stream stream)
    {
        Span<byte> header = stackalloc byte[12];
        if (stream.Length < header.Length) return false;
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WEBP"u8)) return false;
        int frames = 0;
        while (stream.Length - stream.Position >= 8)
        {
            stream.ReadExactly(header[..8]);
            long length = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (length > stream.Length - stream.Position) return false;
            if (header[..4].SequenceEqual("ANMF"u8) && length > 16 && ++frames == 2) return true;
            stream.Position += length + (length & 1);
        }
        return false;
    }
}

// FFmpeg needs a seekable filename for both probing and looping. The filename and
// directory are independent of the archive name and owned by exactly one epoch.
internal sealed class SnakePrepared(string? playbackPath, DirectoryInfo? owned = null, byte[]? sheet = null) : IDisposable
{
    public string? PlaybackPath => playbackPath;
    public byte[]? Sheet => sheet;

    public static SnakePrepared FromPack(string extension, byte[] data, CancellationToken token)
    {
        var folder = Directory.CreateTempSubdirectory("eratw-scene-");
        string path = Path.Combine(folder.FullName, Path.GetRandomFileName() + extension);
        var lease = new SnakePrepared(path, folder);
        try
        {
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            for (int offset = 0; offset < data.Length; offset += 65536)
            {
                token.ThrowIfCancellationRequested();
                output.Write(data.AsSpan(offset, Math.Min(data.Length - offset, 65536)));
            }
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    // A cancelled launch can still register a file handle after the surface
    // stops. Keep this epoch's temporary clip alive until its readers retire.
    internal async Task ReleaseAfterAsync(Task decoder)
    {
        try { await decoder.ConfigureAwait(false); }
        finally { Dispose(); }
    }

    // Disposal runs on a worker. A terminated decoder can briefly retain the file on Windows.
    public void Dispose()
    {
        if (owned == null || playbackPath == null) return;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(playbackPath);
                owned.Delete();
                return;
            }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception e) when (attempt < 10 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(25);
            }
        }
    }
}
