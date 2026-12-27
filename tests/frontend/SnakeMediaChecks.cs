using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using EraTW.Next.GEmuera;

internal static class SnakeMediaChecks
{
    public static void Run()
    {
        using (var clip = SnakePrepared.FromPack(".gif", [1, 2, 3], default))
        {
            var decoder = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = clip.ReleaseAfterAsync(decoder.Task);
            if (release.IsCompleted || !File.Exists(clip.PlaybackPath))
                throw new InvalidOperationException("Temporary clip removed during decoder shutdown.");
            decoder.SetResult();
            if (!release.Wait(5000) || File.Exists(clip.PlaybackPath) ||
                Directory.Exists(Path.GetDirectoryName(clip.PlaybackPath)))
                throw new InvalidOperationException("Temporary clip survived decoder shutdown.");
        }
        string temp = Directory.CreateTempSubdirectory("eratw-snake-").FullName;
        string root = Path.Combine(temp, "snake");
        try
        {
            if (SnakeMediaCatalog.ChooseRoot("  ", root) != (root, "默认目录") ||
                SnakeMediaCatalog.ChooseRoot(temp, root) != (temp, "环境指定") ||
                SnakeMediaCatalog.ChooseRoot("relative", root) != ("relative", "环境指定 · 请使用本地绝对路径"))
                throw new InvalidOperationException("Scene source did not describe the selected local path.");
            var absent = SnakeMediaCatalog.Load(root);
            if (!absent.IsEmpty || absent.SourceDetail != "目录不存在或不可访问 · 未找到可用素材")
                throw new InvalidOperationException("Missing media directory must be optional.");
            Directory.CreateDirectory(root);
            const string key = "正常位_stand_挿入";
            string clip = Path.Combine(root, key + ".gif");
            WriteGif(clip);
            var catalog = SnakeMediaCatalog.Load(root);
            if (catalog.SourceDetail.Length != 0) throw new InvalidOperationException("Usable scene directory reported unavailable.");
            Hit(catalog, key, clip);
            for (int i = 0; i <= 3; i++) Hit(catalog, key + "_" + i, clip);
            Miss(catalog, key + "_0_1", key + "_a", key + "_", "COM60", "60", "../" + key,
                "PRINT_ANIME " + key, "", " ", "missing");

            string examples = Directory.CreateDirectory(Path.Combine(root, "resources", "动图示例")).FullName;
            string gif = Path.Combine(examples, "老吴2.gif");
            WriteGif(gif);
            File.WriteAllText(Path.Combine(examples, "list.csv"),
                ";comment,老吴2.gif\n老吴2,老吴2.gif\n 立绘_COM60_1 , 老吴2.gif \n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "aliases.csv"),
                "alias,resources\\动图示例\\老吴2.gif\nalias2,resources/动图示例/老吴2.gif\n" +
                "missing,absent.gif\nbroken\n", Encoding.UTF8);
            catalog = SnakeMediaCatalog.Load(root);
            foreach (string name in new[] { "老吴2", "立绘_COM60_1", "立绘_COM60_1_0", "alias", "alias2" })
                Hit(catalog, name, gif);
            Miss(catalog, "missing", ";comment", "broken", "立绘_COM60_2");
            string exact = Path.Combine(root, "立绘_COM60.gif");
            WriteGif(exact);
            catalog = SnakeMediaCatalog.Load(root);
            Hit(catalog, "立绘_COM60_1", gif);
            Hit(catalog, "立绘_COM60_2", exact);
            CheckAtlas(temp, key);
            CheckLocalPaths(temp);
            CheckPack(temp, gif);
            CheckFrameKeys(temp);
            File.Delete(gif);
            Miss(catalog, "alias", "立绘_COM60_1");
            Hit(catalog, key, clip);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static void CheckFrameKeys(string temp)
    {
        string root = Directory.CreateDirectory(Path.Combine(temp, "frames")).FullName;
        string sheet = Path.Combine(root, "dice.webp");
        string table = Path.Combine(root, "list.csv");
        // Header only. The Godot checks exercise decoding and texture updates.
        File.WriteAllBytes(sheet, Convert.FromHexString(
            "524946461600000057454250565038580A000000000000008403001C0200"));
        File.WriteAllText(table,
            "SAI_0,dice.webp,540,360,180,180\nSAI_1,dice.webp,180,0,180,180\n" +
            "SECOND_0,dice.webp,0,0,180,180\nSECOND_1,dice.webp,360,0,180,180\n" +
            "whole,dice.webp\nSAI,dice.webp,0,0,180,180\n" +
            "clock_00,dice.webp,0,0,180,180\nclock_05,dice.webp,180,0,180,180\n" +
            "broken_0,dice.webp,-1,0,180,180\nbroken_1,dice.webp,0,0,0,180\n");
        var loose = SnakeMediaCatalog.Load(root);
        string pak = Path.Combine(temp, "frames.pak");
        ZipFile.CreateFromDirectory(root, pak);
        foreach (var catalog in new[] { loose, SnakeMediaCatalog.Load(pak) })
        {
            var first = catalog.Resolve("SAI_0", allowAtlas: true);
            var second = catalog.Resolve("sai_1", allowAtlas: true);
            var other = catalog.Resolve("SECOND_1", allowAtlas: true);
            if (first?.Frame is not { X: 540, Y: 360, Width: 180, Height: 180, Index: 0 } ||
                second?.Frame is not { X: 180, Y: 0, Index: 1 } || other?.Frame is null ||
                first.Identity != second.Identity || first.Identity == other.Identity)
                throw new InvalidOperationException("Atlas frame coordinates and sequence identity.");
            if (catalog.Resolve("SAI_0", allowAtlas: false) != null)
                throw new InvalidOperationException("An untimed still is not an animation.");
            foreach (string key in new[] { "whole", "dice", "SAI", "SAI_2", "clock_00", "broken_0", "broken_1" })
                if (catalog.Resolve(key, allowAtlas: true) != null)
                    throw new InvalidOperationException("Unexpected sheet or invalid crop for " + key);
            using var opened = first.Open(default);
            if (opened.PlaybackPath != null || opened.Sheet == null ||
                !opened.Sheet.SequenceEqual(File.ReadAllBytes(sheet)))
                throw new InvalidOperationException("A sheet must stay in memory.");
        }
        File.WriteAllBytes(sheet, Convert.FromHexString(
            "524946461600000057454250565038580A00000000000000FFFFFF1C0200"));
        try
        {
            using var large = loose.Resolve("SAI_0", true)!.Open(default);
            throw new InvalidOperationException("An oversized atlas reached the image decoder.");
        }
        catch (InvalidDataException) { }
        string replacement = Path.Combine(root, "SAI.gif");
        WriteGif(replacement);
        if (SnakeMediaCatalog.Load(root, pak, default).Resolve("SAI_1", allowAtlas: true)?.File != replacement)
            throw new InvalidOperationException("A loose sequence replacement must take precedence.");
    }

    private static void CheckPack(string temp, string gif)
    {
        string directory = Directory.CreateDirectory(Path.Combine(temp, "pack")).FullName;
        string pak = Path.Combine(directory, "resources.pak");
        using (var zip = ZipFile.Open(pak, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(gif, "resources/动图示例/clip.gif");
            zip.CreateEntryFromFile(gif, "resources/动图示例/still.webp");
            zip.CreateEntryFromFile(gif, "../escape.gif");
            zip.CreateEntryFromFile(gif, "resources/绝对/../hidden.gif");
            using var csv = new StreamWriter(zip.CreateEntry("resources/动图示例/list.csv").Open());
            csv.WriteLine("registered,./clip.gif");
            csv.WriteLine("escape,../../../../escape.gif");
            csv.WriteLine("remote,https://bad/clip.gif");
        }
        var catalog = SnakeMediaCatalog.Load(pak);
        if (catalog.IsEmpty || SnakeMediaCatalog.Load(directory).IsEmpty)
            throw new InvalidOperationException("No media in directly selected or nested resources.pak.");
        var clip = catalog.Resolve("registered_1");
        if (clip?.File != pak || clip.Entry != "resources/动图示例/clip.gif" || clip != catalog.Resolve("clip"))
            throw new InvalidOperationException("A packed filename, key and numeric alias must agree.");
        foreach (var name in new[] { "remote", "escape", "hidden", "../clip" })
            if (catalog.Resolve(name) != null)
                throw new InvalidOperationException("Unsafe archive key " + name);
        string decoded;
        using (var prepared = clip.Open(default))
        {
            decoded = prepared.PlaybackPath ?? throw new InvalidOperationException("No packed clip for FFmpeg.");
            if (Path.GetFileName(decoded) == "clip.gif" || Path.GetExtension(decoded) != ".gif" ||
                Path.GetDirectoryName(decoded) == directory ||
                !File.ReadAllBytes(decoded).SequenceEqual(File.ReadAllBytes(gif)) ||
                Directory.GetFileSystemEntries(Path.GetDirectoryName(decoded)!).Length != 1)
                throw new InvalidOperationException("Extract exactly one anonymous clip, outside the game tree.");
            using var unlocked = File.Open(pak, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        if (File.Exists(decoded) || Directory.Exists(Path.GetDirectoryName(decoded)))
            throw new InvalidOperationException("A retired archive clip survived its lease.");
        using (var still = catalog.Resolve("still")?.Open(default))
            if (still?.PlaybackPath != null) throw new InvalidOperationException("Nonanimated WebP reached the decoder.");
        string replacement = Path.Combine(directory, "registered.gif");
        WriteGif(replacement);
        Hit(SnakeMediaCatalog.Load(directory), "registered_1", replacement);
        Hit(SnakeMediaCatalog.Load(directory, pak, default), "registered", replacement);
        var fallback = SnakeMediaCatalog.Load(Path.Combine(temp, "absent"), pak, default);
        if (fallback.Resolve("registered") != clip || fallback.SourceDetail != "目录不存在或不可访问 · 已使用备用资源包")
            throw new InvalidOperationException("A missing loose directory suppressed the pack.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            SnakeMediaCatalog.Load(pak, cancelled.Token);
            throw new InvalidOperationException("Archive indexing ignored cancellation.");
        }
        catch (OperationCanceledException) { }
        try
        {
            using var stale = clip.Open(cancelled.Token);
            throw new InvalidOperationException("A cancelled load prepared a packed file.");
        }
        catch (OperationCanceledException) { }
        File.WriteAllText(pak, "not a ZIP");
        if (!SnakeMediaCatalog.Load(pak).IsEmpty)
            throw new InvalidOperationException("A broken pack should be optional.");
        Hit(SnakeMediaCatalog.Load(directory), "registered_1", replacement);
        File.Delete(pak);
        if (catalog.Resolve("registered") != null) throw new InvalidOperationException("Dangling archive key.");
    }

    private static void CheckLocalPaths(string temp)
    {
        string root = Directory.CreateDirectory(Path.Combine(temp, "paths")).FullName;
        string outside = Path.Combine(temp, "outside.gif");
        WriteGif(outside);
        string clip = Path.Combine(root, "clip.GIF");
        WriteGif(clip);
        File.WriteAllText(Path.Combine(root, "unsupported.png"), "not an animation");
        File.WriteAllText(Path.Combine(root, "still.webp"), "not an animation");
        File.WriteAllText(Path.Combine(root, "list.csv"),
            $"jump,../outside.gif\nabsolute,{outside}\nurl,https://example.invalid/file.gif\n" +
            "nested,.\\clip.GIF\n../key,clip.GIF\nbad,unsupported.png\n", Encoding.UTF8);
        var catalog = SnakeMediaCatalog.Load(root);
        Miss(catalog, "jump", "absolute", "url", "../key", "unsupported", "bad", "still");
        Hit(catalog, "nested", clip);
        string relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), root);
        if (!Path.IsPathRooted(relative) && !SnakeMediaCatalog.Load(relative).IsEmpty)
            throw new InvalidOperationException("A relative root must not implicitly use the working directory.");
    }

    private static void CheckAtlas(string temp, string key)
    {
        string root = Path.Combine(temp, "atlas");
        string misc = Directory.CreateDirectory(Path.Combine(root, "resources", "MISC")).FullName;
        File.WriteAllText(Path.Combine(misc, "standingmissionary.webp"), "not a playable animation");
        File.WriteAllText(Path.Combine(misc, "list.csv"),
            $"{key},standingmissionary.webp,360,0,180,180\n" +
            $"{key}_0,./standingmissionary.webp,0,0,180,180\n" +
            "other,standingmissionary.webp\n", Encoding.UTF8);
        var catalog = SnakeMediaCatalog.Load(root);
        Miss(catalog, key, key + "_0", "standingmissionary", "other");
        if (!catalog.IsEmpty) throw new InvalidOperationException("An atlas must never become a clip.");
        string clip = Path.Combine(misc, key + ".gif");
        WriteGif(clip);
        string unrelated = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        WriteGif(Path.Combine(unrelated, key + ".gif"));
        catalog = SnakeMediaCatalog.Load(root);
        Hit(catalog, key, clip);
        Hit(catalog, key + "_0", clip);
        Miss(catalog, "standingmissionary", "other");
    }

    private static void Hit(SnakeMediaCatalog catalog, string key, string expected)
    {
        if (catalog.IsEmpty || !catalog.TryResolve(key, out string path) || path != expected)
            throw new InvalidOperationException($"Expected {key} to resolve to {expected}.");
    }

    private static void Miss(SnakeMediaCatalog catalog, params string[] keys)
    {
        foreach (string key in keys)
            if (catalog.TryResolve(key, out string path) || path != string.Empty)
                throw new InvalidOperationException($"Unexpected media for {key}.");
    }

    private static void WriteGif(string path)
    {
        // Two 1x1 frames, black then white. No game data or external assets.
        File.WriteAllBytes(path, Convert.FromHexString(
            "47494638396101000100800000000000FFFFFF" +
            "21F904000A0000002C0000000001000100000202440100" +
            "21F904000A0000002C00000000010001000002024C01003B"));
    }
}
