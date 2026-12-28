#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace EraTW.Next.GEmuera;

// Index registrations and entry names. Media bytes are requested only for the presented key.
internal sealed class SnakeMediaCatalog : ISceneMediaCatalog
{
    private readonly Dictionary<string, SnakeMedia> _clips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SnakeMedia> _frames = new(StringComparer.OrdinalIgnoreCase);
    private SnakeMediaCatalog? _fallback;
    public string SourceDetail { get; private set; } = "";

    private SnakeMediaCatalog() { }
    public bool IsEmpty => _clips.Count == 0 && _frames.Count == 0 && (_fallback?.IsEmpty ?? true);

    internal static (string Root, string Source) ChooseRoot(string? configured, string standard) =>
        string.IsNullOrWhiteSpace(configured) ? (standard, "默认目录") :
        (configured, LocalPath(configured) ? "环境指定" : "环境指定 · 请使用本地绝对路径");

    public static SnakeMediaCatalog Load(string mediaRoot, CancellationToken token = default) =>
        Load(mediaRoot, null, token);

    public static SnakeMediaCatalog Load(string mediaRoot, string? fallbackPak, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var catalog = new SnakeMediaCatalog();
        if (LocalPath(mediaRoot))
        {
            try
            {
                var root = new DirectoryInfo(mediaRoot);
                if (root.Exists && !HasLink(root))
                {
                    var index = new Index();
                    index.Directory(root.FullName, token);
                    index.Register(catalog, token);
                    string localPack = Path.Combine(root.FullName, "resources.pak");
                    if (!string.Equals(localPack, fallbackPak, OperatingSystem.IsWindows()
                            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                        catalog._fallback = FromPack(localPack, token);
                }
                else if (IsPack(mediaRoot))
                {
                    var selected = FromPack(mediaRoot, token);
                    if (selected.IsEmpty) selected.SourceDetail = "资源包不可用或没有可用素材";
                    return selected;
                }
                else catalog.SourceDetail = root.Exists ? "目录不可用" : "目录不存在或不可访问";
            }
            catch (Exception e) when (Unavailable(e))
            {
                // An incomplete index might omit the crop records that identify atlas files.
                catalog = new SnakeMediaCatalog { SourceDetail = "目录读取失败" };
            }
        }
        bool empty = catalog.IsEmpty;
        if (fallbackPak != null && LocalPath(fallbackPak) && IsPack(fallbackPak))
            (catalog._fallback ?? catalog)._fallback = FromPack(fallbackPak, token);
        if (empty)
        {
            string result = catalog.IsEmpty ? "未找到可用素材" : "已使用备用资源包";
            catalog.SourceDetail = catalog.SourceDetail.Length == 0 ? result : catalog.SourceDetail + " · " + result;
        }
        return catalog;
    }

    private static bool IsPack(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".pak" or ".zip";

    private static bool LocalPath(string path) => !string.IsNullOrWhiteSpace(path) &&
        Path.IsPathFullyQualified(path) && !path.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal);

    internal static bool Unavailable(Exception e) =>
        e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool HasLink(DirectoryInfo? directory)
    {
        for (; directory != null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    internal static bool Available(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0 && !HasLink(file.Directory);
        }
        catch (Exception e) when (Unavailable(e)) { return false; }
    }

    private static SnakeMediaCatalog FromPack(string path, CancellationToken token)
    {
        var catalog = new SnakeMediaCatalog();
        if (!Available(path)) return catalog;
        try
        {
            using var archive = ZipFile.OpenRead(path);
            var index = new Index();
            index.Pack(path, archive, token);
            index.Register(catalog, token);
        }
        catch (Exception e) when (Unavailable(e)) { return new SnakeMediaCatalog(); }
        return catalog;
    }

    // Use one relative namespace for loose and packed registrations. A table never supplies
    // a filesystem path, a ZIP extraction target, or a decoder argument.
    private sealed class Index
    {
        private static readonly StringComparer Paths = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        private readonly Dictionary<string, SnakeMedia> _files = new(Paths);
        private readonly List<(string Key, string File)> _aliases = new();
        private readonly List<(string Key, string File, SnakeFrame Frame)> _crops = new();
        private readonly HashSet<string> _atlases = new(Paths);
        private readonly HashSet<string> _sidecars = new(Paths);

        public void Directory(string root, CancellationToken token)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device
            };
            var entries = new List<string>();
            foreach (string file in System.IO.Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();
                entries.Add(file);
            }
            entries.Sort(StringComparer.Ordinal);
            foreach (string file in entries)
            {
                token.ThrowIfCancellationRequested();
                string name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (IsClip(name)) _files.TryAdd(name, new SnakeMedia(file));
                else if (name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = File.OpenText(file);
                    ReadTable(name, reader, token);
                }
            }
        }

        public void Pack(string path, ZipArchive archive, CancellationToken token)
        {
            long tableBudget = 16 * 1024 * 1024;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                string name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith('/') || name.Contains(':') || name.Contains('\0') ||
                    name.Split('/').Any(part => part is "." or ".." or "")) continue;
                if (IsClip(name)) _files.TryAdd(name, new SnakeMedia(path, entry.FullName));
                else if (name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    if (entry.Length > 4 * 1024 * 1024 || (tableBudget -= entry.Length) < 0)
                        throw new InvalidDataException("媒体索引过大。");
                    using var reader = new StreamReader(entry.Open());
                    ReadTable(name, reader, token);
                }
            }
        }

        private static bool IsClip(string name) =>
            Path.GetExtension(name).ToLowerInvariant() is ".gif" or ".mp4" or ".webm" or ".webp" or ".apng";

        private void ReadTable(string csv, TextReader reader, CancellationToken token)
        {
            string folder = csv[..(csv.LastIndexOf('/') + 1)];
            while (reader.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                string[] fields = line.Split(',', 3, StringSplitOptions.TrimEntries);
                if (fields.Length < 2 || fields[0].Length == 0 || fields[0][0] is ';' or '#' ||
                    fields[0].AsSpan().ContainsAny('/', '\\', ':')) continue;
                string relative = fields[1].Replace('\\', '/');
                if (relative.StartsWith('/') || relative.Contains(':') || relative.Contains('\0')) continue;
                var parts = new List<string>();
                foreach (string part in (folder + relative).Split('/'))
                {
                    if (part is "" or ".") continue;
                    if (part != "..") parts.Add(part);
                    else if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                    else { parts.Clear(); break; }
                }
                if (parts.Count == 0) continue;
                string file = string.Join('/', parts);
                if (fields.Length == 3 && fields[2].Length > 0)
                {
                    _atlases.Add(file);
                    _sidecars.Add(folder + fields[0]);
                    if (file.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) &&
                        Frame(fields[0], fields[2]) is { } frame)
                        _crops.Add((fields[0], file, frame));
                }
                else _aliases.Add((fields[0], file));
            }
        }

        private static SnakeFrame? Frame(string key, string rectangle)
        {
            int split = key.LastIndexOf('_');
            if (split <= 0 || (key.Length > split + 2 && key[split + 1] == '0') ||
                !int.TryParse(key.AsSpan(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                return null;
            var fields = rectangle.Split(',', 5, StringSplitOptions.TrimEntries);
            if (fields.Length != 4 || !int.TryParse(fields[0], out int x) || !int.TryParse(fields[1], out int y) ||
                !int.TryParse(fields[2], out int width) || !int.TryParse(fields[3], out int height) ||
                x < 0 || y < 0 || width <= 0 || height <= 0 || x > 8192 - width || y > 8192 - height)
                return null;
            return new SnakeFrame(key[..split], index, x, y, width, height);
        }

        public void Register(SnakeMediaCatalog catalog, CancellationToken token)
        {
            // The renderer chooses the frame, including reverse walks and skipped waits.
            // Only a consistent numbered series may supply a timed atlas frame.
            foreach (var group in _crops.GroupBy(r => (r.File, r.Frame.Sequence, r.Frame.Width, r.Frame.Height)))
            {
                token.ThrowIfCancellationRequested();
                if (group.Count() < 2 || !_files.TryGetValue(group.Key.File, out var sheet) ||
                    !group.Select(r => r.Frame.Index).Order().SequenceEqual(Enumerable.Range(0, group.Count())))
                    continue;
                foreach (var row in group)
                    catalog._frames.TryAdd(row.Key, sheet with { Frame = row.Frame });
            }
            // A sheet must not play uncropped, even via an alias or a matching filename.
            foreach (string sheet in _atlases) _files.Remove(sheet);
            foreach (var (name, clip) in _files.ToArray())
            {
                token.ThrowIfCancellationRequested();
                if (clip.Entry != null || !name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) continue;
                using var image = File.OpenRead(clip.File);
                if (!SnakeMedia.AnimatedWebp(image)) _files.Remove(name);
            }
            foreach (var (key, file) in _aliases)
            {
                token.ThrowIfCancellationRequested();
                if (_files.TryGetValue(file, out var clip)) catalog._clips.TryAdd(key, clip);
            }
            // Prefer a replacement beside the registering CSV over an unrelated same-named file.
            foreach (var (name, clip) in _files.OrderByDescending(f => _sidecars.Contains(Path.ChangeExtension(f.Key, null))))
                catalog._clips.TryAdd(Path.GetFileNameWithoutExtension(name), clip);
        }
    }

    public SnakeMedia? Resolve(string sprite, bool allowAtlas = false)
    {
        if (string.IsNullOrWhiteSpace(sprite)) return null;
        int split = sprite.LastIndexOf('_');
        if ((_clips.TryGetValue(sprite, out var clip)
            || (split > 0 && split + 1 < sprite.Length
                && !sprite.AsSpan(split + 1).ContainsAnyExceptInRange('0', '9')
                && _clips.TryGetValue(sprite[..split], out clip))) && Available(clip.File))
            return clip;
        if (allowAtlas && _frames.TryGetValue(sprite, out var frame) && Available(frame.File)) return frame;
        return _fallback?.Resolve(sprite, allowAtlas);
    }

    public bool TryResolve(string sprite, out string path)
    {
        path = Resolve(sprite) is { Entry: null } media ? media.File : string.Empty;
        return path.Length != 0;
    }
}
