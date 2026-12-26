#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Scale fonts and canvas geometry at the window's native render resolution.
/// The original renderer and fixed canvas retain their own coordinate systems.</summary>
internal sealed partial class WindowScaling : Node
{
    private Window _window = null!;
    private IPresentationSettings? _settings;
    private int _percent;
    private float _original, _originalSampling;
    private bool _legacy, _headless;
    private double _elapsed;

    public void Bind(IPresentationSettings settings)
    {
        _window = GetWindow();
        // The initial selector already stretches its authored canvas. Wait
        // for the workbench to switch to native pixels before applying DPI.
        _legacy = _window.ContentScaleMode != Window.ContentScaleModeEnum.Disabled;
        _original = _window.ContentScaleFactor;
        _originalSampling = _window.OversamplingOverride;
        _headless = DisplayServer.GetName() == "headless";
        _settings = settings;
        _window.SizeChanged += Refresh;
        _window.DpiChanged += Refresh;
        settings.Changed += OnChanged;
        _percent = settings.Current.ScalePercent;
        Refresh();
    }

    public void UseNativeCoordinates(bool active)
    {
        _legacy = active;
        Refresh();
    }

    private void OnChanged(PresentationPreferences next)
    {
        if (_percent == next.ScalePercent) return;
        _percent = next.ScalePercent;
        Refresh();
    }

    public override void _Process(double delta)
    {
        // Windows can move between monitors without a resize or a Godot DPI signal.
        _elapsed += delta;
        if (_elapsed < .5) return;
        _elapsed = 0;
        Refresh();
    }

    private void Refresh()
    {
        SetProcess(!_legacy && !_headless && _percent == 0);
        var size = _window.Size;
        if (size.X <= 0 || size.Y <= 0) return;
        int dpi = _legacy || _headless || _percent != 0 ? 96 : DisplayServer.ScreenGetDpi(_window.CurrentScreen);
        float factor = _legacy || (_headless && _percent == 0) ? _original :
            DisplayScale.Resolve(size.X, size.Y, dpi, _percent);
        if (!Mathf.IsEqualApprox(_window.ContentScaleFactor, factor)) _window.ContentScaleFactor = factor;
        // Disabled canvas stretching still changes logical coordinates. Request
        // native-size glyphs explicitly, with a bounded set of caches on resize.
        float sampling = _legacy || factor <= 1 ? _originalSampling : Mathf.Ceil(factor * 4) / 4;
        if (!Mathf.IsEqualApprox(_window.OversamplingOverride, sampling)) _window.OversamplingOverride = sampling;
    }

    public override void _ExitTree()
    {
        if (_settings == null) return;
        _settings.Changed -= OnChanged;
        _settings = null;
        _window.SizeChanged -= Refresh;
        _window.DpiChanged -= Refresh;
        _window.ContentScaleFactor = _original;
        _window.OversamplingOverride = _originalSampling;
    }
}
