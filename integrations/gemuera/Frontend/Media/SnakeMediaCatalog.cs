#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace EraTW.Next.GEmuera;

// Resolve the renderer's sprite key only. No script evaluation or command inference.
internal sealed class SnakeMediaCatalog : ISceneMediaCatalog
{
    private readonly Dictionary<string, string> _clips = new(StringComparer.OrdinalIgnoreCase);

    private SnakeMediaCatalog() { }

    public bool IsEmpty => _clips.Count == 0;

    public static SnakeMediaCatalog Load(string mediaRoot, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var catalog = new SnakeMediaCatalog();
        if (string.IsNullOrWhiteSpace(mediaRoot) || !Path.IsPathFullyQualified(mediaRoot)
            || mediaRoot.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal)) return catalog;
        try
        {
            var root = new DirectoryInfo(mediaRoot);
            if (root.Exists && !HasLink(root)) catalog.Index(root.FullName, token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // An incomplete index might omit the crop records that identify atlas files.
            return new SnakeMediaCatalog();
        }
        return catalog;
    }

    private static bool HasLink(DirectoryInfo? directory)
    {
        for (; directory != null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    private void Index(string mediaRoot, CancellationToken token)
    {
        var files = new Dictionary<string, string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var aliases = new List<(string Key, string File)>();
        var atlases = new HashSet<string>(files.Comparer);
        var sidecars = new HashSet<string>(files.Comparer);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device
        };
        var entries = new List<string>();
        foreach (string entry in Directory.EnumerateFiles(mediaRoot, "*", options))
        {
            token.ThrowIfCancellationRequested();
            entries.Add(entry);
        }
        entries.Sort(StringComparer.Ordinal);
        foreach (string file in entries)
        {
            token.ThrowIfCancellationRequested();
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".gif" or ".mp4" or ".webm" or ".webp" or ".apng":
                    files.TryAdd(file, file);
                    break;
                case ".csv":
                    ReadTable(file, aliases, atlases, sidecars, token);
                    break;
            }
        }

        // A multi-rectangle WebP sheet must not play as a whole, even by filename.
        foreach (string sheet in atlases) files.Remove(sheet);
        foreach (var (key, file) in aliases)
        {
            token.ThrowIfCancellationRequested();
            if (files.TryGetValue(file, out string? clip)) _clips.TryAdd(key, clip);
        }
        // Prefer a replacement beside the registering CSV over an unrelated same-named file.
        foreach (string file in files.Values.OrderByDescending(path => sidecars.Contains(Path.ChangeExtension(path, null))))
            _clips.TryAdd(Path.GetFileNameWithoutExtension(file), file);
    }

    private static void ReadTable(string csv, List<(string Key, string File)> aliases,
        HashSet<string> atlases, HashSet<string> sidecars, CancellationToken token)
    {
        string directory = Path.GetDirectoryName(csv)!;
        foreach (string line in File.ReadLines(csv))
        {
            token.ThrowIfCancellationRequested();
            string[] fields = line.Split(',', 3, StringSplitOptions.TrimEntries);
            if (fields.Length < 2 || fields[0].Length == 0 || fields[0][0] is ';' or '#') continue;
            string relative = fields[1].Replace('\\', '/');
            if (relative.StartsWith('/') || relative.Contains(':') || relative.Contains('\0')
                || fields[0].AsSpan().ContainsAny('/', '\\', ':')) continue;
            // Lookup only. Never open the CSV-provided path; use the path from the local scan.
            string file = Path.GetFullPath(relative, directory);
            if (fields.Length == 3 && fields[2].Length > 0)
            {
                atlases.Add(file);
                sidecars.Add(Path.Combine(directory, fields[0]));
            }
            else aliases.Add((fields[0], file));
        }
    }

    public bool TryResolve(string sprite, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(sprite)) return false;
        int split = sprite.LastIndexOf('_');
        if (_clips.TryGetValue(sprite, out string? clip)
            || (split > 0 && split + 1 < sprite.Length
                && !sprite.AsSpan(split + 1).ContainsAnyExceptInRange('0', '9')
                && _clips.TryGetValue(sprite[..split], out clip)))
        {
            var local = new FileInfo(clip);
            if (!local.Exists || (local.Attributes & FileAttributes.ReparsePoint) != 0
                || HasLink(local.Directory)) return false;
            path = clip;
            return true;
        }
        return false;
    }
}
