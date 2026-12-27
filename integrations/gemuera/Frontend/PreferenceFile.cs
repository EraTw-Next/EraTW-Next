#nullable enable
using System;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

// The temporary file and destination share a filesystem. A failed edit
// must leave the previous profile intact, including fields we do not own.
internal static class PreferenceFile
{
    internal static bool SessionOnly(string path, string? profile, string? pack) =>
        path.StartsWith("user://", StringComparison.Ordinal) &&
        (!string.IsNullOrEmpty(profile) || !string.IsNullOrEmpty(pack));

    // Scene and actor numbers belong to a content package. Never load an
    // unrelated package's local picture just because those numbers coincide.
    internal static string? ArtworkName(string? pack, string? digest)
    {
        if (string.IsNullOrEmpty(pack)) return "next-media-v1.json";
        return digest is { Length: 64 } && digest.All(char.IsAsciiHexDigitLower)
            ? $"next-media-v1-{digest}.json" : null;
    }

    internal static string? Read(string path)
    {
        if (new FileInfo(path).LinkTarget != null) throw new IOException("偏好文件已被重定向。");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    internal static void Publish(string path, string? original, string output)
    {
        // Lock a stable sibling, not the inode we are about to replace.
        // Contention fails immediately instead of blocking the render thread.
        string gate = path + ".lock";
        if (new FileInfo(gate).LinkTarget != null) throw new IOException("偏好锁文件已被重定向。");
        using var lease = new FileStream(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Read(path) != original)
            throw new IOException("偏好文件已由其他窗口更新，本次改动仅在内存中生效。");
        if (original != null && new FileInfo(path).IsReadOnly)
            throw new UnauthorizedAccessException("偏好文件为只读。");

        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (!OperatingSystem.IsWindows() && original != null)
                    File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
                using var writer = new StreamWriter(stream);
                writer.Write(output);
            }
            if (Read(path) != original) throw new IOException("偏好文件已在保存期间发生变化。");
            if (original == null) File.Move(temp, path);
            else File.Replace(temp, path, null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
