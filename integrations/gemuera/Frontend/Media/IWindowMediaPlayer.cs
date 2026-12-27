#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal enum DockEdge { None, Left, Right, Top, Bottom }

internal readonly record struct WindowMediaLayout(float X, float Y, float Scale, float Opacity, DockEdge Dock)
{
    public static WindowMediaLayout Default => new(1, .08f, 1, .95f, DockEdge.Right);

    public WindowMediaLayout Normalized() => new(
        float.IsFinite(X) ? Math.Clamp(X, 0, 1) : Default.X,
        float.IsFinite(Y) ? Math.Clamp(Y, 0, 1) : Default.Y,
        float.IsFinite(Scale) ? Math.Clamp(Scale, .65f, 2) : 1,
        float.IsFinite(Opacity) ? Math.Clamp(Opacity, .35f, 1) : Default.Opacity,
        Enum.IsDefined(Dock) ? Dock : DockEdge.Right);
}

internal interface IWindowMediaPlayer
{
    long Epoch { get; }
    bool IsPlaying { get; }
    bool Play(string path, long epoch);
    void Stop();
    void InvalidateEpoch(long epoch);
    void SetVisible(bool visible);
    void SetMuted(bool muted);
    void SetVolume(float volume);
    void SetLayout(WindowMediaLayout layout);
    event Action<WindowMediaLayout>? LayoutChanged;
    event Action<bool>? MuteChanged;
    event Action<string>? PlaybackFailed;
}

// A scene can supply a sprite atlas as well as a single video file.
internal interface IWindowMediaPlayer<in TMedia> : IWindowMediaPlayer
{
    void Show(TMedia media, long epoch);
}
