#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using EraTW.Next.GEmuera;
using Loader = MinorShift.Emuera.GameProc.ErbLoader;

public partial class NextWorkbench
{
    private BootTitleMediaShell _boot = null!;
    private (Guid Session, long Revision)? _title;
    private string _profile = "snake";
    private bool _openingBinary;
    private bool _packageMounted;
    private string? _hostStage;
    private bool BootOwnsInput => _boot is { Phase: BootPhase.Booting or BootPhase.TitleOverlay or BootPhase.Failed };

    private void BeginPresentation()
    {
        GetTree().AutoAcceptQuit = false;
        GetTree().QuitOnGoBack = false;
        SetProcess(false);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _mute = new PresentationMute();
        LoadReadingPreferences();
        string profile = PlayerSettingPath("next-frontend.json");
        var settings = new PresentationSettings(ProjectSettings.GlobalizePath(profile),
            LoadOpeningPreferences(), sessionOnly: SessionOnlyPreference(profile));
        settings.SaveFailed += error => GD.PushWarning("显示偏好仅应用到本次会话 · " + error);
        _preferences = settings;
        InstallModernSlots();
        var mixer = new PresentationMixer { Name = "PresentationMixer" };
        AddChild(mixer);
        mixer.Bind(settings, _mute);
        _boot = new BootTitleMediaShell();
        AddChild(_boot);
        _boot.HintChanged += show => _preferences.Update(_preferences.Current with { ShowBootHint = show });
        _boot.Chosen += ChooseTitle;
        _boot.ExitRequested += AskToExit;
        _boot.DiagnosticsRequested += ShowDiagnostics;
        _boot.Skipped += SyncPanelInput;
        InstallDisplayControls();
        InstallShortcuts();
        BuildMapNavigation();
        var arg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--game-root=", StringComparison.Ordinal));
        string requested = arg == null ? ProjectSettings.GlobalizePath("res://Next/fixture") : arg["--game-root=".Length..];
        // Resolve the explicit game directory against the same working directory
        // as the host. Standalone media overrides still require absolute paths.
        string? selected = arg == null ? null : requested;
        if (selected != null && !Path.IsPathRooted(selected))
        {
            try { selected = Path.GetFullPath(requested); }
            catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException
                or NotSupportedException) { /* Directory recovery handles the invalid request. */ }
        }
        BeginClip(selected);
        _ = PrepareWorkbenchAsync(requested, arg != null);
    }

    private string? _referenceMedia;
    private string _bootSource = "自动查找";
    private void BeginClip(string? selected)
    {
        var prefs = _preferences.Current;
        var choice = BootMedia.Choose(System.Environment.GetEnvironmentVariable("ERATW_BOOT_MEDIA"), prefs.BootVideo);
        _bootSource = choice.Source;
        var clip = choice.Clip;
        if (clip != null && (clip.StartsWith("res://", StringComparison.Ordinal) ||
            clip.StartsWith("user://", StringComparison.Ordinal))) clip = ProjectSettings.GlobalizePath(clip);
        _referenceMedia = MediaSourceRoot.Find(ProjectSettings.GlobalizePath("res://"), selected);
        var opening = BootMedia.Resolve(clip, ProjectSettings.GlobalizePath("user://media"),
            ProjectSettings.GlobalizePath("res://assets/boot"));
        // ETWKJ001 schedules its own character animation from the title route.
        _boot.Begin(opening.Clip, 1f, prefs.ShowBootHint, Loader.BinarySelected ? null : _referenceMedia, opening.Rejected);
    }

    private async Task<bool> LoadingStep(string label)
    {
        _boot.Progress(label);
        return await YieldBootFrame();
    }

    private long _buildSlice;
    private List<(string Part, double Ms, int Skips)>? _buildSamples;
    private long _sampleStart;

    private void ReportBuildSamples()
    {
        if (_buildSamples is not { } samples) return;
        GD.Print("ERATW_BOOT_SLICES part:ms:skips " + string.Join(" ", samples.Select(part =>
            FormattableString.Invariant($"{part.Part}:{part.Ms:F1}:{part.Skips}"))));
        _buildSamples = null;
    }

    private async Task<bool> YieldBootFrame(bool budgeted = false, string? probe = null)
    {
        if (_closing || !IsInsideTree()) return false;
        // Return to the tree between costly construction steps without
        // flashing a new status label.
        if (_testBuildTheme && probe == "scene") SelectThemeDuringBuild();
        bool testClose = probe != null && probe == _closeDuringBuild;
        if (_traceProjection && _sampleStart != 0)
        {
            // Sample synchronous construction only. Flush once after startup
            // to keep console I/O out of the individual frame budgets.
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            (_buildSamples ??= new()).Add((probe ?? "build",
                System.Diagnostics.Stopwatch.GetElapsedTime(_sampleStart, now).TotalMilliseconds, _boot.PcmSkips ?? -1));
            _sampleStart = now;
        }
        if (!testClose && budgeted && System.Diagnostics.Stopwatch.GetElapsedTime(_buildSlice).TotalMilliseconds < 24)
            return true;
        if (testClose) Callable.From(() => Notification((int)NotificationWMCloseRequest)).CallDeferred();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (testClose && _closing && _nativeMain == null) GD.Print($"ERATW_BOOT_CLOSE:PASS stage={probe}");
        _sampleStart = _buildSlice = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_closing || !IsInsideTree()) return false;
        _boot.PumpBeforeBuild();
        return true;
    }

    private async Task PrepareWorkbenchAsync(string path, bool explicitRoot, Label? retry = null)
    {
        try
        {
            if (_closing) return;
            if (retry == null && (!await LoadingStep("正在准备游戏目录") || !await LoadingStep("正在检查启动配置"))) return;
            if (Loader.BinarySelected && !await OpenPackageAsync(path)) return;
            if (!TryConfigureGameDirectory(path, out var reason))
            {
                if (retry == null) ShowStartupRecovery(reason);
                else retry.Text = "这个目录也未通过原生验证。请选择实际的游戏根目录，而不是其中的 ERB 或 CSV 子目录。";
                return;
            }
            if (_startupRecovery is { } recovery)
            {
                _startupRecovery = null;
                _startupPicker = null;
                recovery.Hide();
                recovery.QueueFree();
                BeginClip(_gameRoot);
            }
            if (await LoadingStep("正在准备舞台")) await StartWorkbenchAsync(explicitRoot);
        }
        catch (Exception error)
        {
            if (_closing) return;
            GD.PushError(error.ToString());
            if (Loader.BinarySelected)
            {
                ShowStartupRecovery("host_startup", "启动失败 · " + error.Message);
                return;
            }
            _boot.ShowFailure("启动失败 · " + error.Message);
            if (DisplayServer.GetName() == "headless") await ExitPlayerAsync(1);
        }
    }

    // Release the profile only after the native worker has stopped. Its factory
    // captures this exact package and must never be used by a later session.
    private void ClosePackage()
    {
        if (!_packageMounted) return;
        EmueraThread.instance.NextBindKojoProfile(null);
        Loader.CloseBinary();
        _packageMounted = false;
    }

    private async Task<bool> OpenPackageAsync(string path)
    {
        _openingBinary = true;
        try
        {
            _boot.Progress("正在校验本地游戏包");
            // No session exists yet. The original loader performs its checks on
            // a worker. The Godot thread retains ownership of binding and teardown.
            var mount = await Task.Run(() => Loader.OpenBinary(Path.GetFullPath(path), CompatDispatch.NativeSites()));
            if (_closing) { Loader.CloseBinary(); return false; }
            EmueraThread.instance.NextBindKojoProfile(mount);
            _packageMounted = true;
            return true;
        }
        catch (Exception e)
        {
            Loader.CloseBinary();
            if (!_closing) ShowStartupRecovery($"{(e is PackageException ? "" : "PACK_DECODE ")}file={System.Environment.GetEnvironmentVariable("ERATW_N01_PACK")} phase=startup cause={e.Message}");
            return false;
        }
        finally
        {
            _openingBinary = false;
        }
    }

    private void UpdateLoadingStatus()
    {
        if (_boot.Phase != BootPhase.Booting) return;
        string? stage = _nativeMain.NextStartupStatus;
        if (_hostStage == stage) return;
        _hostStage = stage;
        if (stage is "Unable to start game." or "Unable to resolve compatibility profile.")
        {
            if (Loader.BinarySelected) ShowStartupRecovery("host_startup", "原生宿主无法启动 · " + stage);
            else _boot.ShowFailure("原生宿主无法启动 · " + stage);
        }
        else _boot.Progress(stage switch {
            "Loading config..." => "正在读取本地配置",
            "Creating interface..." => "正在准备交互界面",
            "Starting game..." => "正在启动游戏",
            _ => "正在等待首屏"
        });
    }

    private void SyncTitle()
    {
        if (_transitioning || _closing || _failureExitCode != 0) return;
        var frame = NextBridge.Latest;
        if (_presentationFailure != null || frame is { Ended: true } or { Error: not null })
        {
            if (_boot.Phase != BootPhase.Failed)
            {
                _title = null;
                string? reason = _presentationFailure?.Message ?? frame?.Error;
                if (Loader.BinarySelected && reason != null) _failureExitCode = 1;
                _scroll?.SuspendAi();
                _boot.ShowFailure(string.IsNullOrWhiteSpace(reason) ? "本次游玩已结束" : "无法继续 · " + reason,
                    sessionAvailable: _diagnostics != null && _nativeMain != null);
            }
            return;
        }
        if (TitleDemo.Visible is { } demo)
        {
            _title = null;
            if (demo.Failed) ShowStartupRecovery("title_media", demo.Text);
            else _boot.ShowScriptGrid(demo.Number, demo.Rows);
            return;
        }
        if (_boot.ShowingScriptGrid) EndTitle();
        if (frame == null || frame.RequestId < 0) { UpdateLoadingStatus(); return; }
        if (_shown is not { } shown || shown.SessionId != frame.SessionId || shown.Revision != frame.Revision) return;
        if (!(frame.AtBuiltInTitle || frame.AtScriptedTitle && frame.TrialTextInputComplete) || frame.TimeoutMs > 0 ||
            _submittedRevision == frame.Revision)
        {
            EndTitle();
            return;
        }
        if (_title == (frame.SessionId, frame.Revision)) return;
        if (!_playerCanSubmit) { EndTitle(); return; }
        TitleOption[] menu;
        if (NativeDecision.BuiltInTitleInput(shown, false) is { } start &&
            NativeDecision.BuiltInTitleInput(shown, true) is { } load)
            menu = [new("开始新游戏", start), new("读取存档", load)];
        else if (shown.Choices.Length > 0 && shown.Choices.All(c => !string.IsNullOrWhiteSpace(c.Label)))
            menu = shown.Choices.Select(c => new TitleOption(ProjectCommand(shown, c).Caption, c.Value)).ToArray();
        else { EndTitle(); return; }
        _title = (frame.SessionId, frame.Revision);
        _boot.ShowTitle(menu, frame.Revision);
        SyncPanelInput();
    }

    private void ChooseTitle(long revision, string value)
    {
        if (_privacy || SheetOpen || AuthorOpen || DrawerOpen || _boot.Phase != BootPhase.TitleOverlay || _shown is not { } current ||
            _title != (current.SessionId, revision) || current.Revision != revision ||
            !NextBridge.CanSubmitPlayer(current)) return;
        // The background can be the native canvas solely due to decorative art.
        // Only a complete, freshly bound title has an alternative input owner.
        void Dispatch()
        {
            if (QueuePlayerChoice(current, value)) EndTitle();
        }
        var risk = current.Choices.Where(c => c.Value == value).Select(c => ProjectCommand(current, c))
            .FirstOrDefault(c => c.Dangerous);
        if (risk.Dangerous)
            ConfirmUi(risk.Caption + "？", "请确认是否执行所选操作。", risk.Caption, Dispatch);
        else Dispatch();
    }

    private void EndTitle()
    {
        if (_title == null && _boot.Phase == BootPhase.InGame && !_boot.ShowingScriptGrid) return;
        _title = null;
        _boot.Leave();
        SyncPanelInput();
        // The first prompt may already be mounted while the title still
        // owns input. Give it focus only after the handoff to a live wait.
        FocusCurrentWait();
    }
}
