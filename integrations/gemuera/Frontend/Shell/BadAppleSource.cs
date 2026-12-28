#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace EraTW.Next.GEmuera;

/// <summary>Read only the selected text grid or music file. Owned by the background reader.</summary>
internal sealed class BadAppleSource : IDisposable
{
    public const int Columns = 150, Rows = 45;
    private readonly string? _directory;
    private readonly string _archive;
    private ZipArchive? _zip;

    public static bool IsLocal(string? root) => !string.IsNullOrWhiteSpace(root) &&
        Path.IsPathFullyQualified(root) && !root.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal);

    public BadAppleSource(string root)
    {
        if (!IsLocal(root)) throw new ArgumentException("Expected a local media root.");
        string path = Path.GetFullPath(root);
        if (path.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(path))
            _archive = path;
        else
        {
            _directory = path;
            _archive = Path.Combine(path, "resources.pak");
        }
    }

    public string[] ReadFrame(int frame)
    {
        if (frame is < 1 or > BadAppleClock.Count) throw new ArgumentOutOfRangeException(nameof(frame));
        var bytes = Read($"bad/bad_apple{frame}.txt", Rows * (Columns + 2));
        if (bytes == null) throw new FileNotFoundException("Missing character frame.");
        var lines = new string[Rows];
        ReadOnlySpan<byte> data = bytes;
        for (int row = 0; row < Rows; row++)
        {
            if (data.Length < Columns || data[..Columns].ContainsAnyExceptInRange((byte)' ', (byte)'~'))
                throw new InvalidDataException("Invalid character grid.");
            lines[row] = Encoding.ASCII.GetString(data[..Columns]);
            data = data[Columns..];
            if (row == Rows - 1 && data.IsEmpty) break;
            if (data.StartsWith("\r\n"u8)) data = data[2..];
            else if (data.StartsWith("\n"u8)) data = data[1..];
            else throw new InvalidDataException("Incorrect character row length.");
        }
        if (!data.IsEmpty) throw new InvalidDataException("Unexpected extra character rows.");
        return lines;
    }

    public byte[]? ReadAudio()
    {
        try { return Read("sound/bad-apple-audio.mp3", 16 * 1024 * 1024); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null; // Missing or damaged sound must not suppress an otherwise usable grid.
        }
    }

    private byte[]? Read(string relative, int limit)
    {
        if (_directory != null)
        {
            string file = Path.Combine(_directory, relative);
            if (Readable(file))
            {
                using var stream = File.OpenRead(file);
                return ReadBounded(stream, stream.Length, limit);
            }
        }
        if (_zip == null)
        {
            if (!Readable(_archive)) return null;
            _zip = ZipFile.OpenRead(_archive);
        }
        var entry = _zip.GetEntry(relative) ?? _zip.GetEntry("resources/" + relative);
        if (entry == null && relative.EndsWith(".mp3", StringComparison.Ordinal))
            entry = _zip.GetEntry("sound/bad-apple-audio.MP3") ?? _zip.GetEntry("resources/sound/bad-apple-audio.MP3");
        if (entry == null) return null;
        using var packed = entry.Open();
        return ReadBounded(packed, entry.Length, limit);
    }

    private static bool Readable(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        for (var directory = file.Directory; directory != null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    private static byte[] ReadBounded(Stream input, long length, int limit)
    {
        if (length < 1 || length > limit) throw new InvalidDataException("Invalid media size.");
        var data = new byte[(int)length];
        input.ReadExactly(data);
        if (input.ReadByte() >= 0) throw new InvalidDataException("Incorrect media size.");
        return data;
    }

    public void Dispose() => _zip?.Dispose();
}
