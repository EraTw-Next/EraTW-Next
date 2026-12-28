#nullable enable
using System;
using System.IO;

namespace EraTW.Next.GEmuera;

internal enum BootPhase { Booting, TitleOverlay, InGame, Failed }
internal readonly record struct TitleOption(string Label, string Value);

internal sealed class BootFlow
{
    private bool _bypassed;
    public BootPhase Phase { get; private set; } = BootPhase.Booting;

    public void Begin()
    {
        Phase = BootPhase.Booting;
        _bypassed = false;
    }

    // True only for a fresh title visit. Boot -> title reuses the same decoder.
    public bool ShowTitle()
    {
        if (_bypassed || Phase == BootPhase.Failed) return false;
        bool replay = Phase == BootPhase.InGame;
        Phase = BootPhase.TitleOverlay;
        return replay;
    }

    public void Leave()
    {
        Phase = BootPhase.InGame;
        _bypassed = false;
    }

    public void Skip()
    {
        Phase = BootPhase.InGame;
        _bypassed = true;
    }

    public void Fail() => Phase = BootPhase.Failed;
}

internal static class BootMedia
{
    internal static (string? Clip, string Source) Choose(string? environment, string? user) =>
        !string.IsNullOrWhiteSpace(environment) ? (environment, "环境指定") :
        !string.IsNullOrWhiteSpace(user) ? (user, "用户指定") : (null, "自动查找");

    internal static (string? Clip, bool Rejected) Resolve(string? configured, string user, string resources)
    {
        var clip = Find(configured, user, resources);
        return (clip, clip == null && !string.IsNullOrWhiteSpace(configured));
    }

    public static string? Find(string? configured, string user, string resources)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.IsPathFullyQualified(configured) && Array.Exists(FfmpegTools.Extensions,
                e => configured.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ? configured : null;
        foreach (string root in new[] { user, resources })
            foreach (string extension in FfmpegTools.Extensions)
            {
                string file = Path.Combine(root, "bad_apple" + extension);
                if (File.Exists(file)) return file;
            }
        return null;
    }
}
