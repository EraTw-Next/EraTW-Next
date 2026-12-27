#nullable enable
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private void SetFixtureMotion(bool reduced)
    {
        var bridge = new BackendSettingsBridge();
        ScrollView.RegisterDrawerControls(bridge, () => _scroll);
        var motion = bridge.Items.Single(item => item.Id == "ScrollStill");
        AssertNative(_scroll!.W1Still != reduced && bridge.Change(motion, 1) &&
            _scroll.W1Still == reduced && ReduceMotion == reduced, "Motion switch did not update the host");
    }

    private async Task CheckTitleKeysAsync(NativeFrame frame)
    {
        var menu = _boot.GetNode<Control>("TitleNavigation");
        void WithinMenu(string step)
        {
            var focus = GetViewport().GuiGetFocusOwner();
            AssertNative(focus is Button && menu.IsAncestorOf(focus) && focus.IsVisibleInTree(),
                $"Title focus escaped at {step}: {focus?.Name}");
        }
        WithinMenu("bind");
        if (frame.Choices.Length == 24) await TestScrolledTitleAsync(menu, frame);
        foreach (bool reverse in new[] { false, true })
        {
            for (int i = 0; i < 30; ++i)
            {
                var before = GetViewport().GuiGetFocusOwner();
                foreach (bool pressed in new[] { true, false })
                {
                    using var tab = new InputEventKey { Keycode = Key.Tab, ShiftPressed = reverse, Pressed = pressed };
                    GetViewport().PushInput(tab, true);
                }
                WithinMenu($"Tab {reverse}/{i}");
                AssertNative(before != GetViewport().GuiGetFocusOwner(), "Tab did not advance");
            }
        }
        foreach (Key key in new[] { Key.Up, Key.Down, Key.Left, Key.Right })
        {
            TapShortcut(key);
            WithinMenu(key.ToString());
        }
        TapShortcut(Key.F2);
        await WaitForLayout();
        AssertNative(FocusOwner is { } active && _drawer.IsAncestorOf(active) && active.IsVisibleInTree(),
            "Title blocked drawer input");
        // Exercise the same focus loss as an output selector disappearing
        // during review, without needing a physical device on the test host.
        var opener = UiControl<Button>(_drawer, "SettingsReset");
        var tabButton = UiControl<Button>(_drawer, $"SettingsPage{_drawer.CurrentPage}");
        bool applied = false;
        bool disabled = opener.Disabled;
        try
        {
            opener.Disabled = false;
            opener.GrabFocus();
            ConfirmUi("检查设置", "仅检查焦点", "确定", () => applied = true);
            await WaitForLayout();
            AssertNative(_overlays.Top == UiLayer.Confirmation, "Missing settings confirmation.");
            opener.Disabled = true;
            TapShortcut(Key.Escape);
            await WaitForLayout();
            AssertNative(!applied && _overlays.Top == UiLayer.Settings && tabButton.HasFocus() &&
                NextBridge.Latest?.Receipt == frame.Receipt, "Unavailable setting dropped focus or applied a change.");
            TapShortcut(Key.Tab);
            AssertNative(FocusOwner is { } next && next != tabButton && _drawer.IsAncestorOf(next),
                "Tab did not continue inside settings after the opener was disabled.");
        }
        finally { opener.Disabled = disabled; }
        await TestSettingsControllerAsync(frame);
        await WaitForLayout(1);
        WithinMenu("drawer close");
        AssertModernTree();
        AssertNative(!ScrollReady(), "Title left the scroll interactive");
        AssertNative(!Submit(frame, "710") && _submittedRevision != frame.Revision &&
            _boot.Phase == BootPhase.TitleOverlay && NextBridge.Latest?.SameInput(frame) == true,
            "Behind-title action or text was submitted");
        GD.Print("ERATW_TITLE_KEYS:PASS forward=30 reverse=30 arrows=4 drawer=true hiddenSubmit=0");
    }

    private async Task PickFrontendTitle(NativeFrame frame, string label)
    {
        await WaitForPresentationAsync(frame);
        var clock = Stopwatch.StartNew();
        while (_boot.FrameIndex < 1 && _boot.Phase == BootPhase.TitleOverlay && clock.Elapsed.TotalSeconds < 5)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(_boot.Phase == BootPhase.TitleOverlay && _boot.FrameIndex >= 1 && frame.AtScriptedTitle,
            $"No title at {frame.FunctionName} phase={_boot.Phase} scripted={frame.AtScriptedTitle} " +
            $"choices={frame.Choices.Length} scroll={_scroll?.Visible} enabled={_playerCanSubmit} error={_boot.MediaError}");
        AssertModernTree();
        AssertNative(_scroll!.IsVisibleInTree() && _boundScroll?.SameInput(frame) == true &&
            _boot.IsVisibleInTree() && _boot.GetNode<Control>("TitleNavigation").IsVisibleInTree(),
            "The scripted title was not mounted over the live scroll.");
        var bgm = ModernGameAudio.Current!.GetChildren().OfType<AudioStreamPlayer>().SingleOrDefault(p => p.Playing);
        var film = _boot.GetNode<AudioStreamPlayer>("MediaSurface/MediaSound");
        AssertNative(bgm?.Bus == "NextBgm" && film.Playing && film.Bus == "NextMedia",
            $"Invalid native audio routes: BGM={bgm?.Bus} media={film.Bus} playing={film.Playing}");
        // The first decoded frame can precede the end of the title fade.
        // Measure both buses at full gain, within the original startup budget.
        float initialGain = film.VolumeLinear;
        while (film.Playing && film.VolumeLinear < .999f && clock.Elapsed.TotalSeconds < 5)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(film.Playing && film.VolumeLinear >= .999f && _boot.Phase == BootPhase.TitleOverlay &&
            NextBridge.Latest?.SameInput(frame) == true, "Title audio did not finish fading in at the same wait.");
        var playback = (AudioStreamGeneratorPlayback)film.GetStreamPlayback();
        int skips = playback.GetSkips();
        long played = _boot.PlayedFrames;
        int music = AudioServer.GetBusIndex("NextBgm"), media = AudioServer.GetBusIndex("NextMedia");
        using var low = new AudioEffectCapture { BufferLength = 1 };
        using var high = new AudioEffectCapture { BufferLength = 1 };
        int i = AudioServer.GetBusEffectCount(music), j = AudioServer.GetBusEffectCount(media);
        AudioServer.AddBusEffect(music, low);
        AudioServer.AddBusEffect(media, high);
        try
        {
            int rate = (int)AudioServer.GetMixRate(), length = rate / 10;
            clock.Restart();
            while (Math.Min(low.GetFramesAvailable(), high.GetFramesAvailable()) < length && clock.Elapsed.TotalSeconds < 3)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            double Tone(Vector2[] samples, int hz)
            {
                double x = 0, y = 0;
                for (int k = 0; k < samples.Length; k++)
                {
                    double t = Math.Tau * hz * k / rate;
                    x += samples[k].X * Math.Sin(t);
                    y += samples[k].X * Math.Cos(t);
                }
                return 2 * Math.Sqrt(x*x + y*y) / length;
            }
            var a = low.GetBuffer(length);
            var b = high.GetBuffer(length);
            GD.Print($"ERATW_HOST_PCM_WINDOW initial={initialGain:F3} gain={film.VolumeLinear:F3} skips={playback.GetSkips() - skips} played={_boot.PlayedFrames - played} captured={length}");
            GD.Print($"ERATW_HOST_PCM driver={AudioServer.GetDriverName()} bgm={bgm!.Stream.GetType().Name} NextBgm 440/660={Tone(a,440):F5}/{Tone(a,660):F5} NextMedia 440/660={Tone(b,440):F5}/{Tone(b,660):F5}");
            AssertNative(a.Length == length && b.Length == length && Tone(a,440) > .03 && Tone(a,660) < .01 &&
                Tone(b,660) > .03 && Tone(b,440) < .01, "Missing or misrouted host PCM.");
        }
        finally
        {
            AudioServer.RemoveBusEffect(music, i);
            AudioServer.RemoveBusEffect(media, j);
        }
        using var process = Process.GetProcessById(_boot.DecoderId!.Value);
        await CheckTitleKeysAsync(frame);
        var button = _boot.GetNode<Control>("TitleNavigation").FindChildren("*", "Button", true, false)
            .OfType<Button>().Single(b => b.Text.Contains(label, StringComparison.Ordinal));
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Vector2 at = button.GetGlobalRect().GetCenter();
        foreach (bool press in new[] { true, false })
        {
            using var click = new InputEventMouseButton {
                Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = press,
                ButtonMask = press ? MouseButtonMask.Left : 0 };
            GetViewport().PushInput(click, true);
        }
        AssertNative(_boot.DecoderId == null && _boot.Phase == BootPhase.InGame && process.WaitForExit(1000),
            $"Title click {label} was not handed off at {at}/{Size}, {_boot.Phase}.");
    }

    private async Task TestPrivacyRebindAsync(SceneMediaWindow window, NativeFrame scene)
    {
        var original = _preferences.Current;
        var focus = GetViewport().GuiGetFocusOwner();
        for (int i = 0; i < 20; ++i)
        {
            bool hidden = i >= 10, manual = i % 5 == 4;
            _mute.SetManual(manual);
            TapShortcut(Key.F2, ctrl: FocusOwner is LineEdit or TextEdit);
            await WaitForLayout(2);
            if (i == 0)
            {
                _drawer.SelectPage(4);
                await WaitForLayout(3);
                TapShortcut(Key.G, ctrl: true);
                await WaitForLayout(3);
                var link = UiControl<Button>(_drawer, "SettingsJumpLogging");
                link.GrabFocus();
                TapShortcut(Key.Enter);
                TapShortcut(Key.F10);
                await WaitForLayout(3);
                AssertNative(_privacy && _overlays.Concealed, "Directory jump escaped concealment.");
                TapShortcut(Key.F10);
                await WaitForLayout(6);
                var logging = UiControl<Button>(_drawer, "BackendLogging");
                var port = UiControl<ScrollContainer>(_drawer, "SettingsPort");
                AssertNative(!_privacy && logging.HasFocus() && ChoiceVisibility.Readable(port, logging),
                    $"Concealed jump lost its group: {FocusOwner?.Name} at {port.ScrollVertical}.");
                GD.Print("ERATW_DIRECTORY_RESUME:PASS focus=true readable=true");
                foreach (var mode in new[] { "keyboard", "pad", "switch" })
                {
                    _drawer.SelectPage(3);
                    var shortcut = UiControl<Button>(_drawer, "PrivacyShortcut");
                    shortcut.GrabFocus();
                    await WaitForLayout(3);
                    if (mode == "pad")
                    {
                        void Accept(bool down)
                        {
                            using var pad = new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down };
                            GetViewport().PushInput(pad, true);
                        }
                        Accept(true);
                        TapShortcut(Key.F10);
                        TapShortcut(Key.F10);
                        await WaitForLayout(3);
                        Accept(false);
                        AssertNative(_drawer.CurrentPage == 3 && shortcut.HasFocus(),
                            "Concealment revived an interrupted controller shortcut.");
                        Accept(true);
                        Accept(false);
                    }
                    else TapShortcut(Key.Enter);
                    AssertNative(_drawer.CurrentPage == 2, $"Privacy shortcut did not navigate via {mode} at {FocusOwner?.Name}, mapped={InputMap.ActionGetEvents("ui_accept").OfType<InputEventJoypadButton>().Count()}.");
                    if (mode == "switch") _drawer.SelectPage(3);
                    TapShortcut(Key.F10);
                    await WaitForLayout(3);
                    AssertNative(_privacy && _overlays.Concealed, "Privacy shortcut escaped concealment.");
                    TapShortcut(Key.F10);
                    await WaitForLayout(6);
                    var expected = UiControl<Button>(_drawer, mode == "switch" ? "SettingsPage3" : "PrivacyPrev");
                    AssertNative(!_privacy && expected.HasFocus() && _preferences.Current.PrivacyKey == 10 &&
                        (mode == "switch" || ChoiceVisibility.Readable(port, expected)),
                        $"Privacy jump via {mode} resumed at {FocusOwner?.Name} on {_drawer.CurrentPage}.");
                }
                GD.Print("ERATW_PRIVACY_RESUME:PASS keyboard=true pad=true switched=true");
            }
            _drawer.SelectPage(2);
            await WaitForLayout(2);
            var previousKey = (Button)_drawer.FindChild("PrivacyPrev", true, false)!;
            previousKey.GrabFocus();
            await WaitForLayout(2);
            if (i == 0)
            {
                foreach (var (code, ctrl, alt) in new[] { (Key.Left, false, true), (Key.Right, true, false) })
                {
                    SendShortcut(code, true, ctrl, alt);
                    SendShortcut(code, true, ctrl, alt, echo: true);
                    SendShortcut(code, true, echo: true);
                    SendShortcut(code, false);
                    AssertNative(previousKey.HasFocus() && _preferences.Current.PrivacyKey == 10,
                        "A modified arrow or its unmodified repeat rebound the privacy shortcut.");
                }
                TapShortcut(Key.F10);
                AssertNative(_privacy, "Navigation chords disabled the privacy shortcut.");
                SendShortcut(Key.Left, true);
                TapShortcut(Key.F10);
                SendShortcut(Key.Left, true, echo: true);
                AssertNative(!_privacy && previousKey.HasFocus() && _preferences.Current.PrivacyKey == 10,
                    "An arrow held behind the curtain changed the privacy shortcut.");
                SendShortcut(Key.Left, false);
                SendShortcut(Key.Left, true);
                AssertNative(_preferences.Current.PrivacyKey == 9, "A fresh left press did not change the shortcut.");
                SendShortcut(Key.Left, true, echo: true);
                SendShortcut(Key.Left, false);
                AssertNative(_preferences.Current.PrivacyKey == 8, "A held adjustment stopped repeating.");
                TapShortcut(Key.Right);
                TapShortcut(Key.Right);
                AssertNative(_preferences.Current.PrivacyKey == 10, "Could not restore the privacy shortcut.");
            }
            if (!hidden) TapShortcut(Key.F10);
            AssertNative(_privacy != hidden && AudioServer.IsBusMute(0) == (manual || !hidden),
                "Original privacy shortcut failed");
            SendShortcut(Key.F10, true);
            TapShortcut(Key.Enter);
            if (hidden)
            {
                AssertNative(_privacy && _preferences.Current.PrivacyKey == 10, "Concealed drawer was interactive");
                // A late profile refresh may still arrive while the old physical key is held.
                _preferences.Update(_preferences.Current with { PrivacyKey = 9 });
            }
            AssertNative(_privacy == hidden && _preferences.Current.PrivacyKey == 9, "Could not rebind while holding key");
            if (i % 2 == 0) SendShortcut(Key.F10, false);
            TapShortcut(Key.F2);
            await WaitForLayout(2);
            AssertNative(_privacy == hidden && DrawerOpen == hidden && AudioServer.IsBusMute(0) == (manual || hidden),
                "Privacy changed while rebinding");
            SendShortcut(Key.F9, true, ctrl: !hidden && FocusOwner is LineEdit or TextEdit);
            if (i % 2 != 0) SendShortcut(Key.F10, false);
            SendShortcut(Key.F9, true, echo: true);
            SendShortcut(Key.F9, false);
            if (hidden) TapShortcut(Key.F2);
            await WaitForLayout(1);
            AssertNative(_privacy != hidden && window.Visible == hidden && AudioServer.IsBusMute(0) == (manual || !hidden) &&
                NextBridge.Latest?.SameInput(scene) == true, $"First privacy press after live rebind failed at {i}");
            if (!hidden) TapShortcut(Key.F9);
            AssertNative(_mute.Manual == manual && AudioServer.IsBusMute(0) == manual, "Lost independent manual mute");
            _mute.SetManual(false);
            _preferences.Update(original);
            await WaitForLayout(1);
            AssertNative(!_privacy && window.Visible && ReferenceEquals(GetViewport().GuiGetFocusOwner(), focus),
                "Rebind did not restore media or focus");
        }
        GD.Print("ERATW_LIVE_REBIND:PASS firstPress=20 overlap=10 manual=4 sameWait=true");
    }

    private async Task TestTimedClipAsync(SceneMediaWindow window)
    {
        const string animation = "PRINT_IMAGE_ANIMATION";
        var surface = window.GetNode<MediaSurface>("MediaSurface");
        var first = await WaitFor(f => f.FunctionName == animation && f.TimeoutMs > 0);
        await WaitForPresentationAsync(first);
        var clock = Stopwatch.StartNew();
        long epoch = -1, last = -1;
        int visible = 0;
        Process? decoder = null;
        try
        {
            while (NextBridge.Latest?.FunctionName == animation)
            {
                AssertNative(clock.Elapsed.TotalSeconds < 12, "Animation did not finish its TWAITs");
                if (surface.DecoderId is int id)
                {
                    decoder ??= Process.GetProcessById(id);
                    AssertNative(id == decoder.Id, "Animation opened another FFmpeg process");
                }
                if (window.Visible)
                {
                    if (epoch == -1) epoch = window.Epoch;
                    AssertNative(window.Epoch == epoch && surface.FrameIndex >= last, "Animation restarted between aliases");
                    last = surface.FrameIndex;
                    ++visible;
                }
                else AssertNative(visible == 0, "A pending frame erased the running animation");
                await WaitForLayout(1);
            }
            await WaitForLayout(1);
            AssertNative(decoder != null && decoder.WaitForExit(1000) && last >= 60 && visible >= 12 &&
                window.Epoch > epoch, $"Broken animation: last={last} visible={visible} epoch={epoch}/{window.Epoch}");
            var waits = ReadEvents(NextBridge.Journal!).Select(e => e.State)
                .Where(f => f is { FunctionName: animation, TimeoutMs: > 0, RequestId: >= 0 })
                .Select(f => f!.RequestId).Distinct().ToArray();
            AssertNative(waits.Length == 20, $"Expected 20 native animation waits, got {waits.Length}");
            GD.Print($"ERATW_TIMED_MEDIA:PASS waits={waits.Length} pid={decoder!.Id} last={last} renders={visible} oneEpoch=true");
        }
        finally { decoder?.Dispose(); }
    }

    private static PresentationPreferences TestProfile() => new()
    {
        ArtLayout = new(.17f, .65f, .8f, .88f, DockEdge.Left),
        MediaLayout = new(.78f, .12f, 1.13f, .75f, DockEdge.Top),
        PrivacyKey = 8, PrivacyCurtain = true, ClipMuted = true, ShowBootHint = false,
        MasterVolume = .84f, BackgroundVolume = .9f, MediaVolume = .57f,
        MuteInBackground = true, ScalePercent = 125
    };

    private async Task TestFrontendAsync()
    {
        try
        {
            var title = await WaitFor(f => f.RequestId >= 0 && Transcript(f).Contains("FRONTEND_TITLE"));
            var args = OS.GetCmdlineUserArgs();
            if (args.Contains("--next-ui-test"))
            {
                await TestPresentationUiAsync(title);
                await CloseAsync(0);
                return;
            }
            await WaitForPresentationAsync(title);
            AssertModernTree();
            AssertNative(GetTree().CurrentScene == this && GetTree().Root.FindChildren("*", "", true, false)
                .OfType<NextWorkbench>().Single() == this, "Expected one modern host as the current scene");
            GD.Print($"ERATW_MODERN_HOST_ENTRY:PASS scene={SceneFilePath} root={Name} scroll={_scroll!.GetPath()}");
            if (args.Contains("--next-check-scale"))
            {
                AssertNative(_preferences.Current.ScalePercent == 200 && GetWindow().ContentScaleFactor == 2f,
                    $"Lost modern scale {GetWindow().Size} x {GetWindow().ContentScaleFactor}");
                _preferences.Update(new PresentationPreferences());
                await WaitForLayout(6);
                GD.Print("ERATW_MODERN_SCALE:PASS preference=200 restored=true");
            }
            if (args.Contains("--next-check-profile"))
            {
                AssertNative(_scroll.W1Still && ReduceMotion, "Cold motion preference diverged from the host");
                AssertNative(_preferences.Current == TestProfile() &&
                    (_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme) == (24, 8, 24, 3) &&
                    _scroll.DrawerSize == 24 && _scroll.Passage.GetThemeFontSize("normal_font_size") == 24, "Lost cold presentation settings");
                var defaults = new PresentationPreferences();
                _preferences.Update(defaults);
                _artPanel!.SetLayout(defaults.ArtLayout);
                SetFixtureMotion(false);
                _scroll.DrawerSize = 21;
                SaveReadingLayout(18, 4, 12, 0);
                await WaitForLayout(16);
                GD.Print("ERATW_COLD_PROFILE:PASS type=true layout=true privacy=true volume=true focus=true scale=true");
            }
            await PickFrontendTitle(title, "Begin");
            var window = _mediaWindow!;
            await TestTimedClipAsync(window);
            var scene = await WaitFor(f => f.RequestId >= 0 && Transcript(f).Contains("FRONTEND_CUE"));
            if (_shown?.Revision != scene.Revision)
                AssertNative(!window.Visible && !window.IsPlaying, "Audio/video overtook a pending display event.");
            await WaitForPresentationAsync(scene);
            AssertNative(scene.SceneMediaKeys is ["NEXT_STATIC"], "No current renderer sprite key.");
            var clock = Stopwatch.StartNew();
            while (!window.IsPlaying && clock.Elapsed.TotalSeconds < 6)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(window.Visible && window.IsPlaying, $"No media in {Size} at {scene.InputType}.");
            var surface = window.GetNode<MediaSurface>("MediaSurface");
            using var process = Process.GetProcessById(surface.DecoderId!.Value);
            long epoch = window.Epoch;
            var focus = GetWindow().GuiGetFocusOwner();
            for (int i = 0; i < 10; i++)
            {
                if (i % 2 == 0)
                {
                    SendShortcut(Key.Ctrl, true, ctrl: true);
                    TapShortcut(Key.F10, ctrl: true);
                    AssertNative(_privacy && AudioServer.IsBusMute(0) && !window.Visible, "Ctrl+F10 missed active media");
                    TapShortcut(Key.F10, ctrl: true);
                    AssertNative(_privacy && AudioServer.IsBusMute(0), "Modified key exposed private media");
                    SendShortcut(Key.Ctrl, false);
                }
                else TapShortcut(Key.F10);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(window.Visible == (i % 2 == 1) && window.Epoch == epoch &&
                    ReferenceEquals(GetWindow().GuiGetFocusOwner(), focus) && NextBridge.Latest?.SameInput(scene) == true,
                    $"Window shortcut crossed focus or wait at {i}.");
            }
            await TestPrivacyRebindAsync(window, scene);
            var cleared = await AdvanceScrollAsync(scene, "FRONTEND_CLEAR", Key.Enter);
            AssertNative(!window.Visible && !window.IsPlaying && surface.Texture == null && process.WaitForExit(1000)
                && window.Epoch > epoch && cleared.SceneMediaKeys == null, "Stale media after switching prompts.");
            var reading = await AnswerScrollAsync(cleared, "1", "FRONTEND_MARKER");
            await TestModernReadingAsync(reading);
            await TestModernWaitsAsync(reading);
            await TestBoardEndAsync();
            AssertNative(await RestartAsync(), "Restart did not complete.");
            var back = await WaitFor(f => f.SessionId != title.SessionId && f.RequestId >= 0 &&
                Transcript(f).Contains("FRONTEND_TITLE"));
            await PickFrontendTitle(back, "Load");
            var loading = await WaitFor(f => f.SessionId == back.SessionId && f.RequestId >= 0 &&
                f.RequestId != back.RequestId);
            await WaitForPresentationAsync(loading);
            AssertNative(!loading.AtScriptedTitle && _boot.Phase == BootPhase.InGame &&
                !Transcript(loading).Contains("FRONTEND_CUE"), "Load path reopened the title or began a game.");
            AssertModernTree();
            AssertNative(_scroll.IsVisibleInTree() && _boundScroll?.SameInput(loading) == true &&
                loading.Receipt is { Value: "711" } receipt && receipt.RequestId == back.RequestId,
                "Load did not reach the next modern wait via 711");
            if (args.Contains("--next-write-profile"))
            {
                _preferences.Update(TestProfile());
                SetFixtureMotion(true);
                _scroll.DrawerSize = 24;
                SaveReadingLayout(24, 8, 24, 3);
            }
            GD.Print("ERATW_FRONTEND_HOST:PASS menu=710/711 replay=true load=true key=NEXT_STATIC toggles=10 focus=true sameWait=true cleared=true");
            await CloseAsync(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr("ERATW_FRONTEND_HOST:FAIL " + ex);
            await CloseAsync(1);
        }
    }
}
