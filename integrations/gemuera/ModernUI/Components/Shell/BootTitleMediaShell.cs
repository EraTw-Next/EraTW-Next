#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Loading and title share one decoder and audio clock. Only a fresh visit starts a new stream.</summary>
internal sealed partial class BootTitleMediaShell : Control
{
    private readonly BootFlow _flow = new();
    // Pump the first texture before applying this frame's fade and gain.
    private readonly MediaSurface _film = new() { ProcessPriority = -1 };
    private readonly LoadingLandscape _landscape = new();
    private readonly TitleNavigation _menu = new();
    private readonly Button _status = new(), _skip = new(), _settings = new(), _exit = new() { Name = "BootExit", Visible = false };
    private (Button Owner, int Device)? _diagnosticsPad;
    private readonly Button _diagnostics = new() { Name = "BootDiagnostics", Visible = false, Text = "运行诊断" };
    private readonly ColorRect _pulse = new() { Color = new Color("e5b97b"), MouseFilter = MouseFilterEnum.Ignore };
    private readonly ColorRect _shade = new() { MouseFilter = MouseFilterEnum.Ignore };
    private string? _clip, _reference;
    private readonly BadApplePlayer _original = new();
    public bool ClipRejected { get; private set; }
    public bool OriginalPlaying => _original.IsReady;
    internal bool ShowingScriptGrid => _scriptGrid;
    private float _volume, _fade, _opacity;
    private bool _hidden, _muted, _hint, _drawerOpen, _canSkip, _scriptGrid;
    private double _elapsed;
    public BootPhase Phase => _flow.Phase;
    public long FrameIndex => OriginalPlaying ? _original.FrameIndex : _film.FrameIndex;
    internal int? PcmSkips => _film.PcmSkips;
    internal void PumpBeforeBuild() => _film.PumpBeforeBuild();
    public int? DecoderId => _film.DecoderId;
    public long PlayedFrames => OriginalPlaying ? _original.PlayedFrames : _film.PlayedFrames;
    public bool IsFallback => _landscape.Visible;
    public string? MediaError => _original.Failure ?? _film.Failure;
    public event Action<long, string>? Chosen;
    public event Action<bool>? HintChanged;
    public event Action? Skipped;
    public event Action? SettingsRequested, SystemRequested, AuthorRequested, ExitRequested, DiagnosticsRequested;

    public BootTitleMediaShell()
    {
        Name = "BootTitleMediaShell";
        ZIndex = 80;
        ClipContents = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var black = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(black);
        black.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_landscape);
        AddChild(_original);
        _original.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_film);
        _film.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Keep the wordmark legible against a full white frame without dimming
        // the rest of a monochrome clip to the same degree.
        _shade.Material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            void fragment() {
                float veil = mix(.93, .035, smoothstep(.28, .62, UV.x));
                COLOR *= vec4(.027, .053, .095, veil);
            }
            """ } };
        _shade.Name = "TitleInkShield";
        AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_menu);
        _menu.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _menu.Chosen += (revision, value) => Chosen?.Invoke(revision, value);
        _menu.SettingsRequested += () => SettingsRequested?.Invoke();
        _menu.SystemRequested += () => SystemRequested?.Invoke();
        _menu.AuthorRequested += () => AuthorRequested?.Invoke();
        _menu.SkipRequested += Skip;
        _film.Failed += message =>
        {
            _landscape.Show();
            _shade.Hide();
            StartOriginal();
            _menu.SetClipNotice("请检查媒体设置");
            GD.PushWarning("片头视频不可用，已切换片头背景。");
        };
        _status.Name = "LoadingStatus";
        _skip.Name = "SkipOpening";
        _settings.Name = "BootSettings";
        _pulse.Name = "LoadingPulse";
        AddCorner(_status, "隐藏加载提示 · H", ToggleHint);
        AddCorner(_skip, "跳过片头 · Esc", Skip);
        _skip.Text = "跳过   Esc";
        AddCorner(_settings, "声音与显示 · F2", () => SettingsRequested?.Invoke());
        _settings.Text = "设置   F2";
        AddCorner(_diagnostics, "查看宿主请求与会话操作", () =>
        {
            if (!_drawerOpen && !_hidden && Phase == BootPhase.Failed) DiagnosticsRequested?.Invoke();
        });
        _diagnostics.FocusMode = FocusModeEnum.All;
        _diagnostics.FocusExited += () => _diagnosticsPad = null;
        AddCorner(_exit, "退出游戏 · Esc", Back);
        _exit.Text = "退出   Esc";
        AddChild(_pulse);
        Resized += () => { if (Phase != BootPhase.InGame) Arrange(); };
    }

    private void AddCorner(Button button, string tooltip, Action action)
    {
        button.FocusMode = FocusModeEnum.None;
        button.TooltipText = tooltip;
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.ClipText = true;
        button.AddThemeColorOverride("font_color", new Color("fff3da"));
        foreach (string state in new[] { "normal", "hover", "pressed" })
        {
            var box = new StyleBoxFlat { BgColor = new Color(state == "normal" ? "0b1422ee" : "293848f8") };
            box.SetCornerRadiusAll(2);
            button.AddThemeStyleboxOverride(state, box);
        }
        button.Pressed += action;
        AddChild(button);
    }

    public void Begin(string? clip, float volume, bool hint, string? reference = null, bool rejected = false)
    {
        ClipRejected = rejected;
        _clip = clip;
        _reference = reference;
        _volume = volume;
        _hint = hint;
        _flow.Begin();
        StartPlayback();
        Progress("正在准备");
    }

    private void StartPlayback()
    {
        _scriptGrid = false;
        _film.Stop();
        _original.Stop();
        _menu.Reset();
        _menu.SetClipNotice(ClipRejected ? "请检查路径与格式" : null);
        _diagnostics.Hide();
        _exit.Hide();
        _landscape.Show();
        _elapsed = _fade = _opacity = 0;
        Modulate = Colors.White;
        _shade.Hide();
        _canSkip = _skip.Visible = _clip != null || _reference != null;
        _settings.Show();
        _status.TooltipText = "隐藏加载提示 · H";
        Visible = !_hidden;
        MouseFilter = MouseFilterEnum.Stop;
        SetProcess(true);
        _film.SetPaused(_hidden);
        if (_clip != null)
        {
            _film.SetGain(0, _muted || _hidden);
            _film.Play(_clip);
        }
        else StartOriginal();
        Arrange();
    }

    private void StartOriginal()
    {
        if (_fade > 0 || Phase is BootPhase.Failed or BootPhase.InGame) return;
        if (!_original.TryStart(_reference, 0))
        {
            UseLandscape();
            return;
        }
        _original.SetPaused(_hidden);
        UpdateGain();
    }

    private void UseLandscape()
    {
        _canSkip = false;
        _landscape.Show();
        _shade.Hide();
        _skip.Hide();
        _menu.AllowSkip(false);
        Arrange();
    }

    public void Progress(string stage)
    {
        if (Phase != BootPhase.Booting) return;
        _status.Text = stage + "    H";
        _status.Visible = _pulse.Visible = _hint;
    }

    public void ShowTitle(TitleOption[] options, long revision)
    {
        if (_flow.ShowTitle()) StartPlayback();
        if (Phase != BootPhase.TitleOverlay) return;
        _status.Hide();
        _pulse.Hide();
        _shade.Visible = !_landscape.Visible;
        _settings.Hide();
        _skip.Hide();
        _menu.AllowSkip(_canSkip);
        _menu.Bind(options, revision);
    }

    public void ShowFailure(string message, bool sessionAvailable = false)
    {
        _scriptGrid = false;
        _diagnosticsPad = null;
        _flow.Fail();
        _fade = 0;
        _film.Stop();
        _original.Stop();
        UseLandscape();
        _menu.Reset();
        _settings.Show();
        MouseFilter = MouseFilterEnum.Stop;
        _status.Text = message.ReplaceLineEndings(" ");
        _status.TooltipText = message;
        _diagnostics.Visible = sessionAvailable;
        _exit.Show();
        _status.Show();
        _pulse.Hide();
        _skip.Hide();
        Visible = !_hidden;
        Modulate = Colors.White;
        Arrange();
    }

    public void Back()
    {
        if (_hidden || _drawerOpen) return;
        if (Phase == BootPhase.Failed) ExitRequested?.Invoke();
        else Skip();
    }

    public void Skip()
    {
        if (Phase is not (BootPhase.Booting or BootPhase.TitleOverlay)) return;
        if (!_canSkip || _hidden || _drawerOpen) return;
        // Skip only the movie. The current host wait still owns its exact menu and revision.
        _film.Stop();
        _original.Stop();
        UseLandscape();
        Skipped?.Invoke();
    }

    public void Leave()
    {
        if (_scriptGrid)
        {
            _scriptGrid = false;
            _original.Stop();
            Hide();
        }
        var previous = Phase;
        _flow.Leave();
        if (previous != BootPhase.InGame) FadeOut();
    }

    // The binary title owns its 33 ms clock and the exact wait that ends it.
    // Reuse the modern grid renderer without starting a second decoder or
    // intercepting the game's key with the opening movie's skip action.
    internal void ShowScriptGrid(int number, string[] rows)
    {
        if (!_scriptGrid)
        {
            Leave();
            _film.Stop();
            _original.Stop();
            _fade = 0;
            _landscape.Hide();
            _shade.Hide();
            Modulate = Colors.White;
            SetProcess(false);
            _scriptGrid = true;
        }
        _original.PresentGrid(number, rows);
        Visible = !_hidden;
    }

    private void FadeOut()
    {
        _film.EndDecoding();
        _menu.Reset();
        _status.Hide();
        _pulse.Hide();
        _skip.Hide();
        MouseFilter = MouseFilterEnum.Ignore;
        _settings.Hide();
        _diagnostics.Hide();
        _exit.Hide();
        _fade = .1f;
        SetProcess(true);
    }

    public void SetDrawerOpen(bool open)
    {
        if (open) _diagnosticsPad = null;
        _drawerOpen = open;
        _menu.Suspend(open || _hidden);
    }

    public void SetPrivacy(bool hidden)
    {
        if (hidden) _diagnosticsPad = null;
        _hidden = hidden;
        _original.SetPaused(hidden);
        _film.SetPaused(hidden);
        Visible = !hidden && (_scriptGrid || Phase != BootPhase.InGame || _fade > 0);
        _menu.Suspend(_drawerOpen || hidden);
        UpdateGain();
    }

    public void SetAudio(float volume, bool muted)
    {
        _volume = volume;
        _muted = muted;
        UpdateGain();
    }

    private void UpdateGain()
    {
        _original.SetAudio(_volume * _opacity, _muted || _hidden);
        _film.SetGain(_volume * _opacity, _muted || _hidden);
    }

    private void ToggleHint()
    {
        if (Phase != BootPhase.Booting) return;
        _hint = !_hint;
        _status.Visible = _pulse.Visible = _hint;
        HintChanged?.Invoke(_hint);
    }

    public override void _Input(InputEvent input)
    {
        if (_drawerOpen || Phase == BootPhase.InGame) return;
        if (_hidden) { GetViewport().SetInputAsHandled(); return; }
        if (!IsVisibleInTree()) return;
        if (input is InputEventKey { Keycode: Key.F2, AltPressed: false, CtrlPressed: false, MetaPressed: false } settings)
        {
            GetViewport().SetInputAsHandled();
            if (settings.Pressed && !settings.Echo) SettingsRequested?.Invoke();
            return;
        }
        if (input is InputEventKey { AltPressed: false, CtrlPressed: false, MetaPressed: false } key &&
            (key.Keycode == Key.Escape || key.Keycode == Key.H && Phase == BootPhase.Booting))
        {
            GetViewport().SetInputAsHandled();
            if (!key.Pressed || key.Echo) return;
            if (key.Keycode == Key.Escape) Back();
            else ToggleHint();
            return;
        }
        if (Phase == BootPhase.Failed && _diagnostics.Visible)
        {
            if (input is InputEventKey { Keycode: Key.Tab, Pressed: true, Echo: false } or
                InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or
                    JoyButton.DpadLeft or JoyButton.DpadRight } or
                InputEventJoypadMotion { Axis: JoyAxis.LeftX or JoyAxis.LeftY, AxisValue: > .6f or < -.6f })
            {
                _diagnostics.GrabFocus();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (input is InputEventJoypadButton pad && UiButtons.LocalPadAccept(pad))
            {
                GetViewport().SetInputAsHandled();
                if (UiButtons.ReleasedOn(pad, _diagnostics, ref _diagnosticsPad))
                    _diagnostics.EmitSignal(BaseButton.SignalName.Pressed);
                return;
            }
            // Only the recovery control may receive activation on this screen.
            if (_diagnostics.HasFocus() && input.IsAction("ui_accept")) return;
        }
        if (input is InputEventKey or InputEventJoypadButton or InputEventJoypadMotion or InputEventAction &&
            (Phase != BootPhase.TitleOverlay || _menu.Capture(input)))
            GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_fade > 0)
        {
            _fade = Math.Max(0, _fade - (float)delta);
            _opacity = Math.Min(_opacity, _fade * 10);
            Modulate = new Color(1, 1, 1, _fade * 10);
            UpdateGain();
            if (_fade <= 0)
            {
                _film.Stop();
                _original.Stop();
                Hide();
                SetProcess(false);
            }
            return;
        }
        if (_canSkip && _original.Failed && _film.FrameIndex < 0) UseLandscape();
        if (_film.FrameIndex >= 0 || OriginalPlaying)
        {
            if (_landscape.Visible)
            {
                _landscape.Hide();
                _shade.Visible = Phase == BootPhase.TitleOverlay;
            }
            if (_opacity < 1)
            {
                _opacity = Math.Min(1, _opacity + (float)delta * 6);
                UpdateGain();
            }
        }
        if (_pulse.Visible)
            _pulse.Position = _status.Position + new Vector2(
                (_status.Size.X - _pulse.Size.X) * (.5f - .5f * (float)Math.Cos(_elapsed * 3)), _status.Size.Y - 2);
    }

    private void Arrange()
    {
        float scale = Math.Clamp(Math.Min(Size.X / 1280, Size.Y / 720), .8f, 3);
        int font = (int)Math.Max(13, scale * 15);
        float margin = 20 * scale, h = Math.Max(32, scale * 37);
        _settings.AddThemeFontSizeOverride("font_size", font);
        _settings.Size = new Vector2(105 * scale, h);
        _settings.Position = new Vector2(Size.X - margin - _settings.Size.X, margin);
        _diagnostics.AddThemeFontSizeOverride("font_size", font);
        _diagnostics.Size = _settings.Size;
        _diagnostics.Position = _settings.Position - new Vector2(_settings.Size.X + 8, 0);
        _skip.AddThemeFontSizeOverride("font_size", font);
        _status.AddThemeFontSizeOverride("font_size", font);
        _skip.Size = new Vector2(105 * scale, h);
        _skip.Position = new Vector2(Size.X - margin, Size.Y - margin) - _skip.Size;
        _exit.AddThemeFontSizeOverride("font_size", font);
        _exit.Size = _skip.Size;
        _exit.Position = _skip.Position;
        float reserved = _skip.Visible || _exit.Visible ? _skip.Size.X + 8 : 0;
        _status.Size = new Vector2(Math.Max(0, Math.Min(Phase == BootPhase.Failed ? Size.X : 232 * scale,
            Size.X - 2 * margin - reserved)), h);
        _status.Position = new Vector2(Size.X - margin - _status.Size.X - reserved,
            Size.Y - margin - h);
        _pulse.Size = new Vector2(scale * 42, 2);
    }

    public System.Threading.Tasks.Task ShutdownAsync()
    {
        SetProcess(false);
        Hide();
        return System.Threading.Tasks.Task.WhenAll(_original.ShutdownAsync(), _film.ShutdownAsync());
    }

    public override void _ExitTree()
    {
        _film.Stop();
        _original.Stop();
    }
}
