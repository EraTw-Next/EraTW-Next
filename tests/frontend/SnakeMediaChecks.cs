using System;
using System.IO;
using System.Text;
using EraTW.Next.GEmuera;

internal static class SnakeMediaChecks
{
    public static void Run()
    {
        string temp = Directory.CreateTempSubdirectory("eratw-snake-").FullName;
        string root = Path.Combine(temp, "snake");
        try
        {
            if (!SnakeMediaCatalog.Load(root).IsEmpty)
                throw new InvalidOperationException("Missing media directory must be optional.");
            Directory.CreateDirectory(root);
            const string key = "正常位_stand_挿入";
            string clip = Path.Combine(root, key + ".gif");
            WriteGif(clip);
            var catalog = SnakeMediaCatalog.Load(root);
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
            File.Delete(gif);
            Miss(catalog, "alias", "立绘_COM60_1");
            Hit(catalog, key, clip);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static void CheckLocalPaths(string temp)
    {
        string root = Directory.CreateDirectory(Path.Combine(temp, "paths")).FullName;
        string outside = Path.Combine(temp, "outside.gif");
        WriteGif(outside);
        string clip = Path.Combine(root, "clip.GIF");
        WriteGif(clip);
        File.WriteAllText(Path.Combine(root, "unsupported.png"), "not an animation");
        File.WriteAllText(Path.Combine(root, "list.csv"),
            $"jump,../outside.gif\nabsolute,{outside}\nurl,https://example.invalid/file.gif\n" +
            "nested,.\\clip.GIF\n../key,clip.GIF\nbad,unsupported.png\n", Encoding.UTF8);
        var catalog = SnakeMediaCatalog.Load(root);
        Miss(catalog, "jump", "absolute", "url", "../key", "unsupported", "bad");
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
