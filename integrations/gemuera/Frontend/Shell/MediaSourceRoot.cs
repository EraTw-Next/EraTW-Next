#nullable enable
using System;
using System.IO;

namespace EraTW.Next.GEmuera;

internal static class MediaSourceRoot
{
    private const string Reference = "eraTW4.981-261127-SHISHASOSEI-ref";

    // Only accept explicit roots and the named neighbouring developer checkout.
    // Never enumerate game folders or execute the source package.
    public static string? Find(string project, string? selected = null)
    {
        foreach (string? candidate in new[] { Environment.GetEnvironmentVariable("ERATW_MEDIA_ROOT"),
            Environment.GetEnvironmentVariable("PA_SOURCE"), selected })
            if (BadAppleSource.IsLocal(candidate) && (Directory.Exists(Path.Combine(candidate!, "bad")) ||
                File.Exists(Path.Combine(candidate!, "resources.pak")) ||
                candidate!.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)))
                return candidate;
        for (var parent = new DirectoryInfo(project); parent != null; parent = parent.Parent)
        {
            string root = Path.Combine(parent.FullName, "ERATW-NEXT", Reference);
            if (Directory.Exists(root)) return root;
        }
        return null;
    }
}
