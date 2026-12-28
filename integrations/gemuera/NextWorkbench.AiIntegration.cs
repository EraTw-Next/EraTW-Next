#nullable enable
using System;
using System.IO;

public partial class NextWorkbench
{
    // Only call this on PlayerSettingPath results. A rejected mounted path
    // resolves to the disposable user directory for safe session reads.
    private static bool SessionOnlyPreference(string path) =>
        EraTW.Next.GEmuera.PreferenceFile.SessionOnly(path,
            Environment.GetEnvironmentVariable("ERATW_N01_PREFERENCES"),
            Environment.GetEnvironmentVariable("ERATW_N01_PACK"));

    // Mounted play uses disposable APPDATA. The launcher supplies a separate,
    // per-user preference directory; never relocate VM data or history here.
    private static string PlayerSettingPath(string name)
    {
        string? root = Environment.GetEnvironmentVariable("ERATW_N01_PREFERENCES");
        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || !Directory.Exists(root))
            return "user://" + name;
        string path = Path.Combine(root, name);
        try
        {
            return new FileInfo(path).LinkTarget is null ? path : "user://" + name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "user://" + name;
        }
    }
}
