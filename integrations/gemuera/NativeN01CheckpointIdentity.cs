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

            var tables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var csv = Path.Combine(root, "CSV");
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(csv) & FileAttributes.ReparsePoint) != 0) return null;
            foreach (string entry in Directory.EnumerateFileSystemEntries(csv))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) return null;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (!Path.GetFileName(entry).Equals("Chara", StringComparison.OrdinalIgnoreCase)) return null;
                    foreach (string character in Directory.EnumerateFileSystemEntries(entry))
                        if (!Add(character)) return null;
                }
                else if (!Add(entry)) return null;
            }
            if (!tables.ContainsKey("GAMEBASE.CSV")) return null;
            if (binary != null)
                return HostHash(tables) == binary.HostAbiAndTablesSha256
                    ? $"{binary.Format}:{binary.PackageSha256}:{binary.HostAbiAndTablesSha256}:{binary.SourceManifestSha256}" : null;
            return JsonSerializer.Serialize(new { digest, tables });

            bool Add(string file)
            {
                if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                    !Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase)) return false;
                using var stream = File.OpenRead(file);
                return tables.TryAdd(Path.GetRelativePath(csv, file).Replace('\\', '/'),
                    Convert.ToHexString(SHA256.HashData(stream)));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static string HostHash(string root)
    {
        string csv = Path.Combine(root, "CSV");
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(csv, "*", new EnumerationOptions
            { RecurseSubdirectories = true, MaxRecursionDepth = 1, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
        {
            string name = Path.GetRelativePath(csv, file).Replace('\\', '/');
            if (!name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ||
                name.Contains('/') && !name.StartsWith("Chara/", StringComparison.OrdinalIgnoreCase))
                throw new PackageException("PACK_CAPABILITY", name);
            using var stream = File.OpenRead(file);
            files.Add(name, Convert.ToHexString(SHA256.HashData(stream)));
        }
        if (!files.ContainsKey("GAMEBASE.CSV")) throw new PackageException("PACK_MISSING", "CSV/GAMEBASE.CSV");
        return HostHash(files);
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
