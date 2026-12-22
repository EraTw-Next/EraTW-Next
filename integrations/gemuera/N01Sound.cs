using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.Sub;

namespace MinorShift.Emuera.GameProc;

internal sealed partial class ErbLoader
{
    // Private launcher capability. Never fall back to ExeDir, the working directory or a search.
    private static string CandidateSoundRoot()
    {
        string root = Environment.GetEnvironmentVariable("ERATW_N01_SOUND_ROOT");
        Require(!string.IsNullOrWhiteSpace(root) && Path.IsPathFullyQualified(root)
                && !root.StartsWith(@"\\") && !root.StartsWith("//"), "local sound root required");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Require(Path.GetFileName(root).Equals("sound", StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0,
                "invalid sound directory");
        return root;
    }

    // SNAKE_PLAYSOUND reads this term once at execution time, not during assembly.
    // Its ResolveSoundPath passes through an absolute name without trying other trees.
    private sealed class CandidateSoundName(IOperandTerm source) : IOperandTerm(EraType.String)
    {
        public override string GetStrValue(ExpressionMediator exm)
        {
            string relative = source.GetStrValue(exm);
            string root = CandidateSoundRoot();
            if (string.IsNullOrWhiteSpace(relative) || relative.Any(char.IsControl)
                || relative.Contains(':') || Path.IsPathRooted(relative))
                throw new CodeEE("N01 sound: relative audio name required");
            string[] parts = relative.Replace('\\', '/').Split('/');
            if (Path.GetExtension(parts[^1]).ToLowerInvariant() is not (".mp3" or ".ogg" or ".wav"))
                throw new CodeEE("N01 sound: unsupported extension");
            string path = root;
            for (int i = 0; i < parts.Length; ++i)
            {
                string part = parts[i];
                if (part.Length == 0 || part.TrimEnd(' ', '.') != part
                    || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
                                     RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new CodeEE("N01 sound: invalid path component");
                path = Path.GetFullPath(Path.Combine(path, part));
                if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new CodeEE("N01 sound: outside sound root");
                // Inspect each parent before following any child on the read-only mount.
                try
                {
                    var attrs = File.GetAttributes(path);
                    if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0
                        || attrs.HasFlag(FileAttributes.Directory) != (i < parts.Length - 1))
                        throw new CodeEE("N01 sound: invalid asset");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new CodeEE("N01 sound: unavailable asset");
                }
            }
            return path;
        }
    }
}
