#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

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

internal interface ISceneMediaCatalog
{
    bool IsEmpty { get; }
    string SourceDetail => "";
    SnakeMedia? Resolve(string sprite, bool allowAtlas);
}

internal sealed class SceneMediaSession : IDisposable
{
    private readonly IWindowMediaPlayer<SnakeMedia> _player;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task<ISceneMediaCatalog> _scan;
    private readonly IPresentationSettings _settings;
    private readonly SceneMediaEpoch _gate = new();
    private bool _visible = true;

    public SceneMediaSession(IWindowMediaPlayer<SnakeMedia> player, Func<CancellationToken, ISceneMediaCatalog> scan,
        IPresentationSettings settings)
    {
        _player = player;
        var token = _lifetime.Token;
        _scan = Task.Run(() => scan(token), token);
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

    private static SnakeMedia? Resolve(ISceneMediaCatalog catalog, MediaBoundary current, string[]? keys)
    {
        bool allowAtlas = current is { Timed: true, Function: "PRINT_IMAGE_ANIMATION" };
        if (keys != null)
            for (int i = keys.Length - 1; i >= 0; i--)
                if (catalog.Resolve(keys[i], allowAtlas) is { } media) return media;
        return null;
    }

    private ISceneMediaCatalog? Catalog =>
        !_lifetime.IsCancellationRequested && _scan.IsCompletedSuccessfully ? _scan.Result : null;

    internal bool ScanComplete => _scan.IsCompleted;

    internal string DescribeSource(string source)
    {
        if (!_scan.IsCompleted) return source + " · 正在查找素材";
        if (Catalog is not { } catalog) return source + " · 无法读取素材";
        return catalog.SourceDetail.Length == 0 ? source : source + " · " + catalog.SourceDetail;
    }

    public bool Covers(string[] keys, bool atlas)
    {
        if (Catalog is not { IsEmpty: false } catalog || keys.Length == 0) return false;
        foreach (string key in keys)
            if (catalog.Resolve(key, atlas) == null) return false;
        return true;
    }

    public bool ContinuesAnimation(MediaBoundary current, string[]? keys) =>
        current.Timed && Catalog is { IsEmpty: false } catalog &&
        _gate.ContinuesAnimation(current, Resolve(catalog, current, keys)?.Identity);

    // Only the presentation thread can consume the scan. Until it completes,
    // retry against the next visible boundary without caching any old keys.
    public bool Observe(MediaBoundary current, string[]? keys)
    {
        if (Catalog is not { } catalog) return false;
        if (catalog.IsEmpty) return true;
        var clip = Resolve(catalog, current, keys);
        bool advance = clip?.Frame != null && _gate.ContinuesAnimation(current, clip.Identity);
        if (_gate.Observe(current, clip?.Identity)) _player.InvalidateEpoch(_gate.Epoch);
        else if (!advance) return true;
        if (clip != null) _player.Show(clip, _gate.Epoch);
        return true;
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
        if (_lifetime.IsCancellationRequested) return;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _player.LayoutChanged -= RememberLayout;
        _player.MuteChanged -= RememberMute;
        _settings.Changed -= Apply;
        _player.Stop();
    }
}
