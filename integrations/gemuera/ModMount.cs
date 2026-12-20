#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace EraTW.Next.GEmuera;

// One read-only snapshot. The launcher supplies the two roots; no package supplies a root or trust bit.
internal sealed class ModMount
{
    internal ImmutableArray<ModManifest> Ordered { get; }
    internal ImmutableArray<ModDiagnostic> Diagnostics { get; }
    private readonly Dictionary<ModManifest, string> images = new();
    private readonly Dictionary<ModManifest, ModDataTable> tables = new();
    private readonly Dictionary<ModManifest, string> bindings = new();
    internal string TableBinding(ModManifest mod) => bindings[mod];
    internal ModDataTable? Table(ModManifest mod) => tables.GetValueOrDefault(mod);
    internal string? ImagePath(ModManifest mod) => images.GetValueOrDefault(mod);

    internal static ModMount Load(Func<string, bool> inspectImage) => new(
        Environment.GetEnvironmentVariable("ERATW_N01_MOD_OFFICIAL"),
        Environment.GetEnvironmentVariable("ERATW_N01_MOD_COMMUNITY"), inspectImage);

    internal ModMount(string? official, string? community, Func<string, bool> inspectImage)
    {
        var issues = new List<ModDiagnostic>();
        var candidates = new List<ModManifest>();
        string? Root(string? raw, string leaf)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                // Do not even probe UNC, device, mapped network or alternate stream names.
                if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(raw) || !char.IsAsciiLetter(raw[0]) ||
                    raw[1] != ':' || raw.AsSpan(2).Contains(':') ||
                    new DriveInfo(raw[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))
                    throw new InvalidDataException();
                string path = Path.TrimEndingDirectorySeparator(raw.Replace('/', '\\'));
                if (path != Path.GetFullPath(path) || !path.EndsWith("\\mods\\" + leaf, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                string parent = path[..3];
                foreach (string part in path[3..].Split('\\'))
                {
                    if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.Contains('~'))
                        throw new InvalidDataException();
                    parent = Path.Combine(parent, part);
                    CheckNode(parent, directory: true);
                }
                return path;
            }
            catch (Exception e) when (e is DirectoryNotFoundException or FileNotFoundException) { return null; }
            catch (Exception e) when (LocalFailure(e))
            {
                issues.Add(new(leaf, "root", "模组目录不可用、非本机或含链接。"));
                return null;
            }
        }

        void Collect(string root, bool trusted)
        {
            string scope = trusted ? "official" : "community";
            string[] folders;
            try
            {
                folders = Directory.EnumerateFileSystemEntries(root).Take(129).OrderBy(s => s, StringComparer.Ordinal).ToArray();
                if (folders.Length > 128) throw new InvalidDataException(); // Never accept a truncated ID set.
            }
            catch (Exception e) when (LocalFailure(e))
            {
                issues.Add(new(scope, "scan", "目录不可读或超过 128 项。"));
                return;
            }
            foreach (string folder in folders)
            {
                string source = scope + "/" + Path.GetFileName(folder);
                try
                {
                    CheckNode(folder, directory: true);
                    string file = Path.Combine(folder, "manifest.json");
                    CheckNode(file, directory: false);
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (stream.Length is < 1 or > 32768) throw new InvalidDataException("清单须为 1–32768 字节。");
                    var bytes = new byte[stream.Length];
                    stream.ReadExactly(bytes);
                    string json = new UTF8Encoding(false, true).GetString(bytes);
                    var mod = ModManifest.Parse(json[0] == '\uFEFF' ? json[1..] : json, trusted);
                    source = mod.Id;
                    string? picture = Payload(folder, mod.TablePath ?? mod.ResourcePath);
                    if (mod.TablePath is not null && picture is not null)
                    {
                        using var data = new FileStream(picture, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (data.Length is < 1 or > 262144) throw new InvalidDataException("Invalid table length");
                        byte[] payload = new byte[data.Length];
                        data.ReadExactly(payload);
                        var table = ModDataTable.Parse(Path.GetExtension(picture), payload);
                        if (mod.Id == ModMagic.Id)
                        {
                            if (!ModMagic.ValidTable(table)) throw new InvalidDataException("独立魔法表的字段或取值不合法。");
                            bindings.Add(mod, mod.Version + ":1:" + Convert.ToHexString(SHA256.HashData(payload)));
                        }
                        tables.Add(mod, table);
                    }
                    else if (picture is not null)
                    {
                        if (!inspectImage(picture)) throw new InvalidDataException("背景不是受支持的静态图片。");
                        images.Add(mod, picture);
                    }
                    candidates.Add(mod);
                }
                catch (Exception e) when (LocalFailure(e))
                {
                    issues.Add(new(source, "package", e is InvalidDataException ? e.Message : "文件不可读或清单不是 UTF-8。"));
                }
            }
        }

        string? first = Root(official, "official"), second = Root(community, "community");
        if (first is not null && second is not null &&
            (first.StartsWith(second + "\\", StringComparison.OrdinalIgnoreCase) ||
             second.StartsWith(first + "\\", StringComparison.OrdinalIgnoreCase)))
            issues.Add(new("mods", "overlap", "官方和社区目录不能嵌套。"));
        else
        {
            if (first is not null) Collect(first, true);
            if (second is not null) Collect(second, false);
        }
        var registry = ModRegistry.Resolve(candidates);
        Ordered = registry.Ordered;
        Diagnostics = issues.Concat(registry.Diagnostics).ToImmutableArray();
        foreach (var rejected in images.Keys.Except(Ordered).ToArray()) images.Remove(rejected);
        foreach (var rejected in tables.Keys.Except(Ordered).ToArray()) tables.Remove(rejected);
    }

    // Walk only the declared chain, parent first. Never descend through an unclassified directory.
    private static string? Payload(string folder, string? relative)
    {
        string[] parts = relative?.Split('/') ?? [];
        for (int i = 0; ; i++)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                string name = Path.GetFileName(entry);
                if (i == 0 && name == "manifest.json") continue;
                if (i == parts.Length || name != parts[i]) throw new InvalidDataException("包含未声明的文件或目录。");
            }
            if (parts.Length == 0) return null;
            folder = Path.Combine(folder, parts[i]);
            bool last = i == parts.Length - 1;
            CheckNode(folder, directory: !last);
            if (last) return folder;
        }
    }

    private static void CheckNode(string path, bool directory)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Offline)) != 0 ||
            attributes.HasFlag(FileAttributes.Directory) != directory)
            throw new InvalidDataException("拒绝链接、离线文件或类型不符的目录项。");
    }

    private static bool LocalFailure(Exception e) => e is IOException or InvalidDataException or ArgumentException or
        UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException;
}
