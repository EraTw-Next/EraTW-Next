#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MinorShift.Emuera;
using MinorShift.Emuera.GameProc;

namespace EraTW.Next.GEmuera;

internal static class NativeN01CheckpointIdentity
{
    // The N01 loader validates the pack bytes against the launcher digest before
    // registering this synthetic title. Do not bind based on an option alone.
    internal static bool Loaded() =>
        ErbLoader.N01Selected &&
        GlobalStatic.LabelDictionary?.GetNonEventLabel("SYSTEM_TITLE")?.Position?.Filename is { } file &&
        (ErbLoader.BinaryIdentity is { } identity ? file == identity.PackageSha256 + ".etw" :
            file.StartsWith("N01-", StringComparison.Ordinal) && file.EndsWith(".ir39", StringComparison.Ordinal));

    internal static string? Read(string root, string slots)
    {
        var pack = Environment.GetEnvironmentVariable("ERATW_N01_PACK");
        var digest = Environment.GetEnvironmentVariable("ERATW_N01_SHA256");
        if (pack is null || digest is not { Length: 64 } ||
            digest.Any(c => !(c is >= '0' and <= '9' or >= 'a' and <= 'f')) ||
            !Path.IsPathFullyQualified(pack) || !Path.IsPathFullyQualified(slots)) return null;
        try
        {
            // The verified mount uses one disposable directory for game, pack
            // and Godot profiles. Checkpoints must outlive it, outside that tree.
            var binary = ErbLoader.BinaryIdentity;
            if (binary != null && (digest != binary.PackageSha256 || !Path.GetExtension(pack).Equals(".etw", StringComparison.OrdinalIgnoreCase))) return null;
            var session = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(binary == null ? pack : root)))!;
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))) is not { } parent ||
                !Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)).Equals(session,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                Contains(session, slots) || Contains(slots, session)) return null;
            for (DirectoryInfo? dir = new(Path.GetFullPath(slots)); dir is not null; dir = dir.Parent)
                if (dir.Attributes != (FileAttributes)(-1) && (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    return null;

            var tables = TableDigests(root, binary != null);
            if (binary != null)
                return HostHash(tables) == binary.HostAbiAndTablesSha256
                    ? $"{binary.Format}:{binary.PackageSha256}:{binary.HostAbiAndTablesSha256}:{binary.SourceManifestSha256}" : null;
            return JsonSerializer.Serialize(new { digest, tables });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static string HostHash(string root) => HostHash(TableDigests(root, true));

    // Admission and checkpoint recovery must bind the same tables. The binary
    // mount includes the CSV aliases consumed before parsing Chara rows.
    private static SortedDictionary<string, string> TableDigests(string root, bool binary)
    {
        var tables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var csv = Path.Combine(root, "CSV");
        if (((File.GetAttributes(root) | File.GetAttributes(csv)) & FileAttributes.ReparsePoint) != 0)
            throw new PackageException("PACK_CAPABILITY", "CSV");
        bool chara = false;
        foreach (string entry in Directory.EnumerateFileSystemEntries(csv))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new PackageException("PACK_CAPABILITY", Path.GetFileName(entry));
            if ((attributes & FileAttributes.Directory) == 0)
            {
                Add(entry, binary);
                continue;
            }
            if (chara || !Path.GetFileName(entry).Equals("Chara", StringComparison.OrdinalIgnoreCase))
                throw new PackageException("PACK_CAPABILITY", Path.GetFileName(entry));
            chara = true;
            foreach (string character in Directory.EnumerateFileSystemEntries(entry))
                Add(character, false);
        }
        if (!tables.ContainsKey("GAMEBASE.CSV")) throw new PackageException("PACK_MISSING", "CSV/GAMEBASE.CSV");
        foreach (string name in tables.Keys)
            if (name.EndsWith(".als", StringComparison.OrdinalIgnoreCase) && !tables.ContainsKey(Path.ChangeExtension(name, ".csv")))
                throw new PackageException("PACK_MISSING", "CSV/" + Path.ChangeExtension(name, ".csv"));
        return tables;

        void Add(string file, bool allowAlias)
        {
            if (Path.GetFileName(file).IndexOfAny([':', '\\']) >= 0)
                throw new PackageException("PACK_CAPABILITY", "CSV");
            string name = Path.GetRelativePath(csv, file).Replace('\\', '/');
            bool alias = allowAlias && name.EndsWith(".als", StringComparison.OrdinalIgnoreCase) &&
                name.All(char.IsAscii) && Path.GetFileNameWithoutExtension(name).ToUpperInvariant() is
                    "ABL" or "EXP" or "TALENT" or "PALAM" or "MARK" or "BASE" or "EQUIP" or "TEQUIP" or
                    "FLAG" or "TFLAG" or "CFLAG" or "TCVAR" or "SOURCE" or "EX" or "STAIN" or "CSTR" or
                    "ITEM" or "TRAIN" or "DAY" or "TIME";
            if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                !alias && !Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase))
                throw new PackageException("PACK_CAPABILITY", name);
            using var stream = File.OpenRead(file);
            if (!tables.TryAdd(name, Convert.ToHexString(SHA256.HashData(stream))))
                throw new PackageException("PACK_CAPABILITY", name);
        }
    }

    // Match binary_pack.host_digest using trusted host constants and actual staged CSV bytes.
    private static string HostHash(SortedDictionary<string, string> tables)
    {
        var items = new List<(byte[] Key, byte[] Hash)>();
        void Add(string name, byte[] hash) => items.Add((System.Text.Encoding.UTF8.GetBytes(name), hash));
        Add("abi/core", SHA256.HashData("ETWKJ001:1.0;Say,Branch,Pool,Interact,Effect,Return,Call;Void,I64,Text,Bool,Read,Local,Operator,Pure,CoreCall;op=1..23;depth=64"u8));
        Add("abi/routes", SHA256.HashData("domain,actorNO,author,eventClass,eventKey,variant;u32le;public=ffffffff"u8));
        Add("abi/bindings", ErbLoader.BinaryGrantDigest ?? throw new PackageException("PACK_CAPABILITY", "missing trusted grants"));
        foreach (var (name, hex) in tables) Add("CSV/" + name, Convert.FromHexString(hex));
        items.Sort((x, y) => x.Key.AsSpan().SequenceCompareTo(y.Key));
        using var output = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> size = stackalloc byte[4];
        foreach (var (key, hash) in items)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, key.Length);
            output.AppendData(size); output.AppendData(key); output.AppendData(hash);
        }
        return Convert.ToHexStringLower(output.GetHashAndReset());
    }

    private static bool Contains(string folder, string path)
    {
        string relative = Path.GetRelativePath(folder, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
