#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal readonly record struct MediaBoundary(Guid Session, long Revision, long Request, long Load, long Content,
    string File, string Function, bool Timed);

internal sealed class SceneMediaEpoch
{
    private string? _clip;
    public long Epoch { get; private set; } = -1;
    public MediaBoundary? Last { get; private set; }

    // The native worker can publish a TWAIT before its display event reaches
    // the UI. A matching alias can preserve an existing stream, never open one.
    public bool ContinuesAnimation(MediaBoundary current, string? clip) =>
        clip != null && _clip == clip && Last is { Timed: true } previous && current.Timed &&
        current.Function == "PRINT_IMAGE_ANIMATION" && current.Function == previous.Function &&
        current.Session == previous.Session && current.Revision > previous.Revision &&
        current.Load == previous.Load && current.Content == previous.Content && current.File == previous.File;

    public bool Observe(MediaBoundary current, string? clip)
    {
        if (Last is { } previous && previous.Session == current.Session)
        {
            if (current.Revision <= previous.Revision) return false;
            bool refresh = previous.Load == current.Load && previous.Content == current.Content &&
                previous.File == current.File && previous.Function == current.Function &&
                current.Request == previous.Request && (clip == null || clip == _clip);
            if (refresh || ContinuesAnimation(current, clip))
            {
                Last = current;
                return false;
            }
        }
        Last = current;
        _clip = clip;
        Epoch++;
        return true;
    }

    public void Invalidate()
    {
        Epoch++;
        _clip = null;
    }
}

internal sealed class SceneMediaSession : IDisposable
{
    private readonly IWindowMediaPlayer _player;
    private readonly SnakeMediaCatalog _catalog;
    private readonly IPresentationSettings _settings;
    private readonly SceneMediaEpoch _gate = new();
    private bool _visible = true;

    public SceneMediaSession(IWindowMediaPlayer player, SnakeMediaCatalog catalog, IPresentationSettings settings)
    {
        _player = player;
        _catalog = catalog;
        _settings = settings;
        player.LayoutChanged += RememberLayout;
        player.MuteChanged += RememberMute;
        settings.Changed += Apply;
        Apply(settings.Current);
    }

    private void RememberLayout(WindowMediaLayout layout) => _settings.Update(_settings.Current with { MediaLayout = layout });
    private void RememberMute(bool muted) => _settings.Update(_settings.Current with { ClipMuted = muted });
    private void Apply(PresentationPreferences value)
    {
        _player.SetLayout(value.MediaLayout);
        _player.SetMuted(value.ClipMuted);
        // Global gain belongs to the media bus. The window owns only its local mute and opacity.
    }

    private string? Resolve(string[]? keys)
    {
        if (keys != null)
            for (int i = keys.Length - 1; i >= 0; i--)
                if (_catalog.TryResolve(keys[i], out string path)) return path;
        return null;
    }

    public bool ContinuesAnimation(MediaBoundary current, string[]? keys) =>
        current.Timed && !_catalog.IsEmpty && _gate.ContinuesAnimation(current, Resolve(keys));

    public void Observe(MediaBoundary current, string[]? keys)
    {
        if (_catalog.IsEmpty) return;
        string? clip = Resolve(keys);
        if (!_gate.Observe(current, clip)) return;
        _player.InvalidateEpoch(_gate.Epoch);
        if (clip != null) _player.Play(clip, _gate.Epoch);
    }

    public void Invalidate()
    {
        _gate.Invalidate();
        _player.InvalidateEpoch(_gate.Epoch);
    }

    public void SetVisible(bool visible)
    {
        if (_visible == visible) return;
        _visible = visible;
        _player.SetVisible(visible);
    }

    public void Dispose()
    {
        _player.LayoutChanged -= RememberLayout;
        _player.MuteChanged -= RememberMute;
        _settings.Changed -= Apply;
        _player.Stop();
    }
}
