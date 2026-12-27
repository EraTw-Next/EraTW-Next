#nullable enable
using System;
using System.Threading.Tasks;
using System.Linq;
using System.IO;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private void AssertScrollFit(Vector2I size)
    {
        AssertModernTree();
        var view = _scroll!;
        var play = _modernSlots.Play;
        Vector2 design = new(1920, 1080);
        float scale = Math.Min(size.X / design.X, size.Y / design.Y);
        Vector2 expected = ((Vector2)size - design * scale) / 2;
        AssertNative(GetWindow().Size == size && GetViewportRect().Size == (Vector2)size &&
            play.Size == (Vector2)size && play.GetGlobalTransform().Scale.IsEqualApprox(Vector2.One) &&
            GetWindow().GetStretchTransform().Scale.IsEqualApprox(Vector2.One),
            $"Host or viewport was stretched: window={GetWindow().Size} root={GetViewportRect()} play={play.Size}.");
        var bounds = view.GetGlobalRect();
        AssertNative(view.Size == design && view.GetGlobalTransform().Scale.IsEqualApprox(Vector2.One * scale) &&
            bounds.Size.IsEqualApprox(design * scale) && bounds.Position.DistanceTo(expected) <= .72f &&
            play.GetGlobalRect().Grow(.6f).Encloses(bounds) && bounds.Grow(.6f).Encloses(view.Passage.GetGlobalRect()),
            $"Scroll transform or centering changed: area={size} design={view.Size} stage={bounds} expected={expected}.");
    }

    private void CheckSilentStageBed()
    {
        // Exercise the loaded streams through the real reconciler. Dummy can
        // verify player identity and gain, not the physical signal.
        var frame = _shown!;
        var source = new NativeSource("stage.ERB", 1, "CHECK");
        var anchor = new StageAnchor(frame.SessionId, 2, frame.DecisionId!, [new(1, source, "test")]);
        var segment = StageSegment.Bind(
            [new(frame.SessionId, 1, "append", "test", 0, source), new(frame.SessionId, 2, "state", "", 0, State: frame)],
            anchor, [new(StageTrack.Music, 0, 600, 1, "track.ogg"),
                     new(StageTrack.Ambience, 0, 600, 1, "track.ogg"),
                     new(StageTrack.Voice, 100, 200, 1, "track.ogg"),
                     new(StageTrack.Voice, 400, 100, 1, "track.ogg")]);
        AssertNative(segment != null && _stagePlaying.Count == 0 && _stageMix.Duck == 0, "Invalid duck fixture");
        void Sample(int ms) => ReconcileStageAudio(segment!.Project(ms, _stageAvailable,
            _stageMix with { Device = true }, false, false, null));
        try
        {
            Sample(150);
            var music = _stagePlaying[StageTrack.Music].Player;
            var ambience = _stagePlaying[StageTrack.Ambience].Player;
            AssertNative(music.VolumeLinear == 0 && ambience.VolumeLinear == 0 &&
                _stagePlaying[StageTrack.Voice].Player.VolumeLinear > 0, "Zero duck leaked a background track");
            Sample(310);
            AssertNative(_stagePlaying[StageTrack.Music].Player == music && _stagePlaying[StageTrack.Ambience].Player == ambience &&
                music.VolumeLinear == 1 && ambience.VolumeLinear == 1 && !_stagePlaying.ContainsKey(StageTrack.Voice),
                "Voice completion did not restore the same background players");
            Sample(410);
            AssertNative(music.VolumeLinear == 0 && ambience.VolumeLinear == 0, "Running tracks ignored zero duck");
        }
        finally { foreach (var track in _stagePlaying.Keys.ToArray()) StopStageTrack(track); }
    }

    private void TestStageSettings()
    {
        string path = ProjectSettings.GlobalizePath(StageVolumePath);
        string root = Path.GetDirectoryName(_gameRoot)!;
        AssertNative(OperatingSystem.IsLinux() && path.StartsWith(Path.Combine(root, "data") + "/", StringComparison.Ordinal)
            && !File.Exists(path), "Expected disposable stage preferences.");
        var bridge = new BackendSettingsBridge();
        RegisterStageControls(bridge);
        BackendSetting Find(string id) => bridge.Items.Single(item => item.Id == id);
        var voice = Find("Stagevoice");
        var mute = Find("StageMute");
        var duck = Find("StageDuck");
        bool master = AudioServer.IsBusMute(0);
        AssertNative(voice.Editable && Find("Stagemusic").Editable && !Find("Stageeffect").Editable &&
            !Find("Stageambience").Editable && !bridge.Change(Find("Stageeffect"), -1),
            "Missing audio was advertised as an editable track.");
        AssertNative(bridge.Change(mute, 1) && _stageMuted && voice.Value == "100%" &&
            AudioServer.IsBusMute(0) == master && bridge.Change(mute, 1) && !_stageMuted &&
            bridge.Change(duck, 1) && _stageMix.Duck == .4f && bridge.Change(duck, 0) && _stageMix.Duck == .35f,
            "Session mix controls diverged from stage state.");
        AssertNative(bridge.Select(duck, 0), "Zero duck was unavailable");
        CheckSilentStageBed();
        AssertNative(bridge.Change(duck, 0) && _stageMix.Duck == .35f, "Duck default was not restored");
        // Use a real loaded stream without starting the audio device.
        var scene = _sceneMusic;
        var originalMusic = (MediaSceneKey, _sceneMusicMode, _sceneMusicFile);
        var probe = new AudioStreamPlayer { Stream = _stageAudio["track.ogg"], Bus = PresentationBuses.Music };
        var probeId = probe.GetInstanceId();
        AddChild(probe);
        _sceneMusic = probe;
        try
        {
            TickSceneMusic();
            float baseline = probe.VolumeDb;
            AssertNative(bridge.Select(Find("Stagemusic"), 0) && _stageMix.Music == 0,
                "Stage music was not muted independently.");
            TickSceneMusic();
            AssertNative(baseline > -10 && Mathf.IsEqualApprox(probe.VolumeDb, baseline) &&
                bridge.Change(Find("Stagemusic"), 0), "Stage music suppressed scene music.");
            MediaSceneKey = "0:22";
            _sceneMusicMode = 0;
            var current = _sceneMusicFile = SceneMusicPath(0);
            int reads = 0;
            AudioStreamOggVorbis? Unavailable(string file)
            {
                AssertNative(file.EndsWith("00-lively.ogg", StringComparison.Ordinal), "Wrong scene file.");
                if (++reads == 1) return null;
                throw new IOException("Unreadable candidate");
            }
            for (int attempt = 1; attempt <= 2; ++attempt)
                AssertNative(!ChangeSceneMusic(1, false, true, Unavailable) && reads == attempt &&
                    _sceneMusicMode == 0 && _sceneMusicFile == current && probe.Stream == _stageAudio["track.ogg"] &&
                    IsInstanceValid(probe.Stream), "A missing track disabled the active music selection.");
            // The stage owns its original track. Give the scene a private copy to retire.
            probe.Stream = (AudioStream)_stageAudio["track.ogg"].Duplicate();
            MediaSceneKey = "";
            RefreshSceneMusic(restart: false);
            AssertNative(probe.Stream == null && _sceneMusicFile == null, "Old music leaked into an unknown place.");
        }
        finally
        {
            (MediaSceneKey, _sceneMusicMode, _sceneMusicFile) = originalMusic;
            _sceneMusic = scene;
            probe.Free();
        }
        AssertNative(!IsInstanceIdValid(probeId), "Stage probe survived cleanup.");
        AssertNative(bridge.Change(voice, -1) && _stageMix.Voice == .95f, "Stage gain was not applied.");
        foreach (string file in new[] { path, PlayerSettingPath("next-backend.cfg") })
        {
            using var saved = new ConfigFile();
            AssertNative(saved.Load(file) == Error.Ok && saved.GetValue("stage", "voice").AsInt32() == 95,
                "Stage level did not persist.");
        }
        string copy = path + ".original";
        File.Move(path, copy);
        File.CreateSymbolicLink(path, copy);
        AssertNative(!bridge.Change(voice, -1) && voice.Value == "90%" && _stageMix.Voice == .9f,
            "A refused write was reported as saved or lost the session value.");
        AssertNative(!bridge.Reset(1) && voice.Value == "100%" && !bridge.Reset(1),
            "Repeated reset masked an unsaved stage level.");
        File.Delete(path);
        File.Move(copy, path);
        AssertNative(bridge.Reset(1), "Recovered stage preferences were not writable.");
        foreach (string file in new[] { path, PlayerSettingPath("next-backend.cfg") })
        {
            using var saved = new ConfigFile();
            AssertNative(saved.Load(file) == Error.Ok && saved.GetValue("stage", "voice").AsInt32() == 100,
                "Retry did not persist the restored stage level.");
        }
        string profile = PlayerSettingPath("next-backend.cfg");
        string prior = profile + ".original";
        File.Move(profile, prior);
        File.CreateSymbolicLink(profile, prior);
        AssertNative(!bridge.Change(voice, -1) && voice.Value == "95%" && !bridge.Select(voice, 19),
            "A disposable session copy concealed a rejected mounted profile.");
        using (var old = new ConfigFile())
            AssertNative(old.Load(prior) == Error.Ok && old.GetValue("stage", "voice").AsInt32() == 100,
                "Refused profile redirect changed the original settings.");
        File.Delete(profile);
        File.Move(prior, profile);
        AssertNative(bridge.Select(voice, 19), "A repaired mounted profile rejected a same-value retry.");
        using (var saved = new ConfigFile())
            AssertNative(saved.Load(profile) == Error.Ok && saved.GetValue("stage", "voice").AsInt32() == 95,
                "Recovered mounted profile missed the current stage level.");
        TestMountedReadingPreferences(root);
        TestPausedLogCategories(root);
        RegisterNativeDisplay(bridge);
        var fps = Find("Fps");
        int before = FrameRateHelper.CurrentFrameRate;
        AssertNative(bridge.Change(fps, 1) && FrameRateHelper.CurrentFrameRate != before &&
            Engine.MaxFps == FrameRateHelper.CurrentFrameRate, "Frame rate change missed the real host.");
        string displayPath = ProjectSettings.GlobalizePath("user://settings.cfg");
        int applied = Engine.MaxFps;
        using (var settings = new ConfigFile())
            AssertNative(settings.Load(displayPath) == Error.Ok &&
                settings.GetValue("Display", "FrameRateIndex").AsInt32() == FrameRateHelper.FrameRates.IndexOf(applied),
                "Frame rate was not saved.");
        File.Move(displayPath, displayPath + ".original");
        File.CreateSymbolicLink(displayPath, displayPath + ".original");
        AssertNative(!bridge.Change(fps, -1) && FrameRateHelper.CurrentFrameRate == applied &&
            Engine.MaxFps == applied, "Frame rate followed a redirected preferences file.");
        GD.Print("ERATW_FPS_SETTINGS:PASS applied=true persisted=true redirectRefused=true");
        GD.Print("ERATW_STAGE_SETTINGS:PASS missing=true mute=true duck=true saved=true refused=true");
    }

    private void TestPausedLogCategories(string root)
    {
        string path = ProjectSettings.GlobalizePath("user://config.toml");
        AssertNative(path.StartsWith(Path.Combine(root, "data") + "/", StringComparison.Ordinal) &&
            !File.Exists(path) && new FileInfo(path).LinkTarget == null, "Expected isolated diagnostics profile.");
        const string sample = "[logging]\nenabled = false\ninput = true\n[logging.categories]\ninput = true\nscript = true\n";
        using (var file = new FileStream(path, FileMode.CreateNew, System.IO.FileAccess.Write))
        using (var writer = new StreamWriter(file)) writer.Write(sample);
        AssertNative(GenericUtils.ReloadRuntimeDiagnosticsConfig(out _), "Cannot load paused diagnostics.");
        var bridge = new BackendSettingsBridge();
        RegisterLogging(bridge);
        BackendSetting Find(string id) => bridge.Items.Single(item => item.Id == id);
        string profile = PlayerSettingPath("next-backend.cfg");
        SaveField(profile, "logging", "enabled", "false");
        SaveField(profile, "logging.categories", "input", "true");
        SaveField(profile, "logging.categories", "script", "true");
        foreach (string key in new[] { "input", "script" })
        {
            var item = Find("Log_" + key);
            string before = File.ReadAllText(path);
            AssertNative(item.Editable && item.Value == "已暂停" && !Find("Log_audio").Editable &&
                bridge.Review(item, 1) != null && !bridge.Change(item, 1) && File.ReadAllText(path) == before,
                $"Paused {key} unavailable or changed without consent.");
            string stored = File.ReadAllText(profile);
            using (File.Open(profile + ".lock", FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, FileShare.None))
                AssertNative(!bridge.Change(item, 1, bridge.Review(item, 1)) && item.Editable && item.Value == "已暂停" &&
                    Find("SavedDiagnostics").Value.Contains(key == "input" ? "输入分类" : "脚本分类") &&
                    File.ReadAllText(profile) == stored && File.ReadAllText(path) == before,
                    $"Failed mounted revocation of {key} lost its retry or saved-state warning");
            AssertNative(bridge.Change(item, 1, bridge.Review(item, 1)) &&
                GenericUtils.ReloadRuntimeDiagnosticsConfig(out _) && !item.Editable &&
                !bridge.Change(item, 1) && !GenericUtils.GetRuntimeDiagnosticsConfig().LoggingEnabled,
                $"Failed to revoke paused {key}.");
            var fields = gEmuera.Diagnostics.RuntimeTomlParser.Parse(File.ReadAllText(path)).Sections;
            AssertNative(fields["logging"]["enabled"] == "false" && fields["logging"]["input"] == "true" &&
                fields["logging.categories"]["input"] == "false" &&
                fields["logging.categories"]["script"] == (key == "input" ? "true" : "false"),
                "Revoking a category touched another preference.");
        }
        using var saved = new ConfigFile();
        AssertNative(saved.Load(profile) == Error.Ok, "Could not read mounted log preferences");
        File.Delete(path);
        RestoreBackendProfile(saved);
        var restored = gEmuera.Diagnostics.RuntimeTomlParser.Parse(File.ReadAllText(path)).Sections;
        AssertNative(restored["logging"]["enabled"] == "false" && restored["logging.categories"]["input"] == "false" &&
            restored["logging.categories"]["script"] == "false" && !GenericUtils.GetRuntimeDiagnosticsConfig().LoggingEnabled,
            "Paused categories reappeared after profile restore");
        // A refused persistent write must not keep recording for the rest
        // of this session, or require switching recording on to retry.
        SetLog("enabled", "true");
        SetLog("input", "true", "logging.categories");
        var input = Find("Log_input");
        var master = Find("Logging");
        AssertNative(GenericUtils.GetRuntimeDiagnosticsConfig().Categories.Input, "Active input fixture not recording");
        var persisted = File.ReadAllText(profile);
        using (File.Open(profile + ".lock", FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, FileShare.None))
        {
            AssertNative(!bridge.Change(input, 1, bridge.Review(input, 1)) &&
                !GenericUtils.GetRuntimeDiagnosticsConfig().Categories.Input &&
                File.ReadAllText(profile) == persisted, "Active revocation did not stop input immediately.");
            AssertNative(input.Value == "重试关闭" && input.Editable &&
                Find("SavedDiagnostics").Value.Contains("输入分类") && bridge.Review(input, 1) != null &&
                !bridge.Change(input, 1), "Active input revocation lost the persistent warning or consent.");
            AssertNative(!bridge.Change(master, 1, bridge.Review(master, 1)) &&
                !GenericUtils.GetRuntimeDiagnosticsConfig().LoggingEnabled &&
                master.Value == "重试关闭" && input.Editable && input.Value == "重试关闭",
                "Stopping all logging hid an unsaved category revocation.");
        }
        var stopped = GenericUtils.GetRuntimeDiagnosticsConfig();
        foreach (var item in new[] { input, master })
            AssertNative(bridge.Change(item, 1, bridge.Review(item, 1)) &&
                ReferenceEquals(stopped, GenericUtils.GetRuntimeDiagnosticsConfig()) &&
                (item == master ? item.Value == "已关闭" : !item.Editable && item.Value == "未启用"),
                "Persistent retry reopened logging or reloaded the stopped configuration.");
        AssertNative(!Find("SavedDiagnostics").Value.Contains("输入分类") && saved.Load(profile) == Error.Ok,
            "A successful revocation left a stale warning.");
        File.Delete(path);
        RestoreBackendProfile(saved);
        var cold = gEmuera.Diagnostics.RuntimeTomlParser.Parse(File.ReadAllText(path)).Sections;
        AssertNative(cold["logging"]["enabled"] == "false" && cold["logging.categories"]["input"] == "false",
            "Active logging or its input category returned after cold restore.");
        GD.Print("ERATW_ACTIVE_LOG:PASS stopped=true retry=true cold=true");
        GD.Print("ERATW_PAUSED_LOG:PASS categories=2 consent=true master=false module=true");
    }

    private void TestMountedReadingPreferences(string root)
    {
        string scroll = PlayerSettingPath("next-scroll.cfg");
        string reading = PlayerSettingPath("next-reading.cfg");
        AssertNative(scroll == Path.Combine(root, "next-scroll.cfg") && reading == Path.Combine(root, "next-reading.cfg") &&
            !File.Exists(scroll) && !File.Exists(reading), "Expected disposable reading preferences.");
        string original = scroll + ".original";
        File.WriteAllText(original, "[extra]\nfuture=17\n");
        File.CreateSymbolicLink(scroll, original);
        var launch = new BackendSettingsBridge();
        ScrollView.RegisterDrawerControls(launch, () => null);
        var theme = launch.Items.Single(item => item.Id == "ScrollTheme");
        AssertNative(!launch.Select(theme, 1), "Launch gallery accepted a disposable theme.");
        var baseline = ReadDrawerLayout();
        var edited = baseline with { Points = baseline.Points + 1, Spacing = 8 };
        AssertNative(baseline.Scroll && !ApplyDrawerLayout(edited) && !ApplyDrawerLayout(edited) &&
            ReadDrawerLayout() == edited && File.ReadAllText(original) == "[extra]\nfuture=17\n",
            "Rejected scroll path was overwritten or reported saved on retry.");
        File.Delete(scroll);
        File.Move(original, scroll);
        AssertNative(launch.Select(theme, 1) && ScrollView.DrawerTheme(null) == 1,
            "Launch gallery failed to reload the recovered theme.");
        AssertNative(ApplyDrawerLayout(edited), "Repaired scroll preferences did not retry.");
        using var config = new ConfigFile();
        AssertNative(config.Load(scroll) == Error.Ok && config.GetValue("extra", "future").AsInt32() == 17 &&
            config.GetValue("appearance", "size").AsInt32() == edited.Points,
            "Scroll retry lost the font size or an unrelated field.");
        var before = File.ReadAllText(scroll);
        using (File.Open(scroll + ".lock", FileMode.Open, System.IO.FileAccess.ReadWrite, FileShare.None))
            AssertNative(!ApplyDrawerLayout(baseline) && File.ReadAllText(scroll) == before,
                "Busy profile lock changed the saved scroll.");
        AssertNative(ApplyDrawerLayout(baseline) && !Directory.EnumerateFiles(root, "next-scroll.cfg.*.tmp").Any(),
            "Scroll lock release did not allow clean retry.");
        File.Move(reading, original);
        File.CreateSymbolicLink(reading, original);
        AssertNative(!ApplyDrawerLayout(baseline), "Rejected reading path was reported as saved.");
        File.Delete(reading);
        File.Move(original, reading);
        AssertNative(ApplyDrawerLayout(baseline) && config.Load(reading) == Error.Ok &&
            config.GetValue("reading", "spacing").AsInt32() == baseline.Spacing,
            "Repaired reading preferences failed to persist.");
    }

    private async Task TestMediaPickerAsync(NativeFrame frame)
    {
        var scene = MediaSceneKey;
        var original = _mediaBackdropChoice;
        string sample = Path.Combine(_gameRoot, "picker.png");
        using (var image = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8))
        {
            image.Fill(Colors.DarkGreen);
            AssertNative(image.SavePng(sample) == Error.Ok, "Could not create neutral picker sample");
        }
        MediaSceneKey = "picker-test";
        OpenModernArt();
        await WaitForLayout(3);
        var panel = _mediaPanel!;
        var choose = UiControl<Button>(panel, "MediaChoose");
        var boss = (Key)((long)Key.F1 + _preferences.Current.PrivacyKey - 1);
        void Toggle(Window window)
        {
            foreach (bool pressed in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = boss, Pressed = pressed };
                window.PushInput(key, true);
            }
        }
        async Task<FileDialog> OpenPicker()
        {
            choose.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForLayout(3);
            var picker = panel.GetNode<FileDialog>("MediaPicturePicker");
            AssertNative(picker.Visible && !picker.UseNativeDialog && picker.HasNode("PresentationGuard"),
                "Image selection escaped the guarded window tree");
            return picker;
        }
        var dialog = await OpenPicker();
        Toggle(dialog);
        AssertNative(_privacy && !dialog.Visible, "Privacy left local filenames exposed");
        dialog.EmitSignal(FileDialog.SignalName.FileSelected, sample);
        Toggle(panel);
        await WaitForLayout(3);
        AssertNative(!_privacy && choose.HasFocus() && _mediaBackdropChoice == original &&
            !_mediaPreferences.ContainsKey("scene:picker-test"), "Late selection changed the hidden scene or lost focus");
        dialog = await OpenPicker();
        dialog.CurrentPath = sample;
        await WaitForLayout(3);
        dialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout(3);
        var status = UiControl<Label>(panel, "MediaEditStatus");
        AssertNative(_mediaBackdropChoice?.File == sample && choose.HasFocus(),
            $"Selection saved={_mediaBackdropChoice?.File == sample} focus={panel.GuiGetFocusOwner()?.Name} " +
            $"preferences={_mediaPreferencePath != null} status={status.Text}");
        var path = _mediaPreferencePath!;
        AssertNative(path == Path.Combine(Path.GetDirectoryName(_gameRoot)!, "next-media-v1.json"),
            "Mounted art preferences landed in the disposable session");
        var saved = File.ReadAllBytes(path);
        ReadMediaPreferences();
        AssertNative(_mediaPreferences.TryGetValue("scene:picker-test", out string? selected) && selected == sample,
            "Saved image selection did not reload");
        string link = sample + ".link.png";
        File.CreateSymbolicLink(link, sample);
        dialog = await OpenPicker();
        dialog.EmitSignal(FileDialog.SignalName.FileSelected, link);
        await WaitForLayout();
        AssertNative(status.Text.Contains("图片不可用") && _mediaBackdropChoice?.File == sample &&
            saved.SequenceEqual(File.ReadAllBytes(path)), "Rejected picture replaced a valid choice");
        dialog = await OpenPicker();
        MediaSceneKey = "picker-changed";
        dialog.EmitSignal(FileDialog.SignalName.FileSelected, sample);
        await WaitForLayout();
        var close = UiControl<Button>(panel, "MediaClose");
        AssertNative(choose.Disabled && close.HasFocus() && status.Text.Contains("已变化") &&
            !_mediaPreferences.ContainsKey("scene:picker-changed") && saved.SequenceEqual(File.ReadAllBytes(path)),
            "Open chooser retargeted another scene");
        close.EmitSignal(BaseButton.SignalName.Pressed);
        string prior = path + ".original";
        File.Move(path, prior);
        File.CreateSymbolicLink(path, prior);
        try
        {
            ReadMediaPreferences();
            AssertNative(_mediaPreferencePath == null && !SaveMediaPreference("scene:picker-test", null) &&
                saved.SequenceEqual(File.ReadAllBytes(prior)), "Redirected media profile appeared writable");
        }
        finally
        {
            File.Delete(path);
            File.Move(prior, path);
            ReadMediaPreferences();
        }
        RefreshMedia(frame);
        await WaitForLayout();
        AssertNative(MediaSceneKey == scene && !MediaPanelOpen && ScrollReady(), "Image picker retained game input");
        AssertPendingScroll(frame);
        GD.Print("ERATW_MEDIA_PICKER:PASS guarded=true staleIgnored=true local=true linkRejected=true sameWait=true");
    }

    private async Task TestDirectoryResizeAsync()
    {
        _drawer.SelectPage(4);
        await WaitForLayout(3);
        TapShortcut(Key.G, ctrl: true);
        await WaitForLayout(3);
        UiControl<Button>(_drawer, "SettingsJumpLogging").GrabFocus();
        TapShortcut(Key.Enter);
        await WaitForLayout(6);
        var logging = UiControl<Button>(_drawer, "BackendLogging");
        var port = UiControl<ScrollContainer>(_drawer, "SettingsPort");
        AssertNative(logging.HasFocus() && ChoiceVisibility.Readable(port, logging),
            $"Logging jump missed its row at {port.ScrollVertical}: {FocusOwner?.Name}");
        TapShortcut(Key.G, ctrl: true);
        await WaitForLayout(3);
        TapShortcut(Key.F10);
        await ResizeReadingFixtureAsync(new(720, 600));
        TapShortcut(Key.F10);
        await WaitForLayout(4);
        TapShortcut(Key.Escape);
        await WaitForLayout(6);
        AssertNative(DrawerOpen && logging.HasFocus() && ChoiceVisibility.Readable(port, logging),
            $"Directory return after resize: focus={FocusOwner?.Name} scroll={port.ScrollVertical} viewport={port.GetGlobalRect()} row={logging.GetGlobalRect()}");
        await ResizeReadingFixtureAsync(new(1280, 720));
        GD.Print("ERATW_DIRECTORY_RESIZE:PASS focus=true readable=true");
    }

    private async Task TestFixedCanvasAsync()
    {
        try
        {
            var frame = await WaitFor(f => f.RequestId >= 0);
            await WaitForPresentationAsync(frame);
            AssertModernTree();
            frame = await Act(frame, "60", "NEXT_TRANSIENT_DONE");
            await WaitForPresentationAsync(frame);
            AssertNative(frame.InputType == "EnterKey" && _scroll!.IsVisibleInTree(),
                "Fixture did not reach an ordinary readable wait.");
            var view = _scroll!;
            Rect2? measured = null;
            int type = view.DrawerSize;
            var wordmark = UiControl<Label>(_boot, "TitleWordmark");
            var bootSettings = UiControl<Button>(_boot, "BootSettings");
            var inactive = (wordmark.Position, bootSettings.Position, _historyPanel.CustomMinimumSize);
            foreach (var size in new Vector2I[] { new(1920, 1080), new(1280, 720), new(1280, 800),
                new(3840, 2160), new(1920, 800), new(1280, 720) })
            {
                await ResizeReadingFixtureAsync(size);
                AssertScrollFit(size);
                AssertNative(_boot.Phase == BootPhase.InGame && !ReadingHistory &&
                    inactive == (wordmark.Position, bootSettings.Position, _historyPanel.CustomMinimumSize),
                    $"Resizing during play relaid out hidden title or history at {size}");
                var passage = view.Passage;
                var local = view.GetGlobalTransform().AffineInverse() * passage.GetGlobalRect();
                measured ??= local;
                AssertNative(passage.IsVisibleInTree() && local.HasArea() && measured.Value.IsEqualApprox(local) &&
                    passage.GetThemeFontSize("normal_font_size") == type && type > 0 &&
                    ScrollReady() && _boundScroll?.SameInput(frame) == true,
                    $"Resize changed the logical passage or pending input: local={local} initial={measured}.");
                AssertPendingScroll(frame);
                GD.Print($"ERATW_FIXED_CANVAS:PASS physical={size} logical={view.Size} scale={view.Scale.X} type={type} passage={local}");
            }

            PhysicalClick(view.GetNode<Button>("ModeNavigation/ScrollSettings"));
            await WaitForLayout();
            AssertNative(DrawerOpen && !ScrollReady(), "Physical settings hit missed the scaled scroll.");
            var panel = UiControl<PanelContainer>(_drawer, "SettingsPanel");
            var wide = panel.Size;
            AssertNative(wide.X > 720 && W1InView(panel), $"Wide settings clipped at {panel.GetGlobalRect()}");
            TapShortcut(Key.Escape);
            await ResizeReadingFixtureAsync(new(720, 600));
            AssertNative(!DrawerOpen && panel.Size == wide, "Hidden settings relaid out on a reading resize");
            TapShortcut(Key.F2);
            await WaitForLayout(4);
            AssertNative(DrawerOpen && W1InView(panel) && panel.Size.X < 720, "Reopened settings missed compact layout");
            var compact = panel.Size;
            var settingsFocus = FocusOwner;
            TapShortcut(Key.F10);
            await ResizeReadingFixtureAsync(new(1280, 720));
            AssertNative(_privacy && panel.Size == compact && !panel.IsVisibleInTree(),
                "Concealed settings relaid out during privacy");
            TapShortcut(Key.F10);
            await WaitForLayout(4);
            AssertNative(!_privacy && DrawerOpen && W1InView(panel) && panel.Size == wide &&
                FocusOwner is { } owner && owner == settingsFocus && panel.IsAncestorOf(owner),
                $"Restored settings privacy={_privacy} drawer={DrawerOpen} rect={panel.GetGlobalRect()} wide={wide} visible={W1InView(panel)} focus={FocusOwner?.Name}");
            await TestDirectoryResizeAsync();
            AssertPendingScroll(frame);
            TapShortcut(Key.Escape);
            await WaitForLayout();
            AssertNative(!DrawerOpen && ScrollReady(), "Closing settings did not restore scroll ownership.");
            AssertPendingScroll(frame);
            AssertModernTree();
            if (OS.GetCmdlineUserArgs().Contains("--next-stage-settings-test"))
            {
                var request = System.Text.Json.JsonSerializer.SerializeToElement(new { action = "snapshot" });
                var snapshot = System.Text.Json.JsonSerializer.SerializeToElement(await TrialAcceptanceOnUi(request));
                AssertNative(AudioServer.GetDriverName() == "Dummy" && !snapshot.GetProperty("audio").GetBoolean(),
                    "Headless acceptance reported a physical output driver.");
                GD.Print("ERATW_HEADLESS_AUDIO:PASS driver=Dummy audio=false");
                TestStageSettings();
                await TestMediaPickerAsync(frame);
            }
            AssertPendingScroll(frame);
            var media = _mediaWindow!;
            var notice = UiControl<Label>(view, "BetaMessage");
            string missing = System.IO.Path.Combine(_gameRoot, "missing_scene_probe.mp4");
            AssertNative(media.Play(missing, media.Epoch + 1), "Cannot start missing-media check.");
            await UiWait(() => notice.IsVisibleInTree() && notice.Text.Contains("场景媒体未播放"),
                "Missing scene media failed silently.");
            AssertNative(!media.Visible && !media.IsPlaying && !notice.Text.Contains(missing) &&
                notice.MouseFilter == MouseFilterEnum.Ignore && ScrollReady(), "Media failure exposed a path or blocked input.");
            AssertPendingScroll(frame);
            GD.Print("ERATW_MISSING_SCENE:PASS notice=true sameWait=true input=true");
            PhysicalClick(view.Passage);
            var result = await WaitFor(f => f.SessionId == frame.SessionId && f.RequestId != frame.RequestId &&
                Transcript(f).Contains("NEXT_TRANSIENT_CONTINUED", StringComparison.Ordinal));
            AssertNative(result.Receipt is { Outcome: "handled" } receipt && receipt.RequestId == frame.RequestId,
                "Clicking the scaled passage did not consume the original wait.");
            GD.Print("ERATW_FIXED_CANVAS_MODERN:PASS scroll=true sameWait=true physical=true");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_FIXED_CANVAS:FAIL " + failure);
            await CloseAsync(1);
        }
    }
}
