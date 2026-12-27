#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench : Control
{
    private Control _hostArea = null!;
    private EmueraMain _nativeMain = null!;
    private PanelContainer _modern = null!;
    private RichTextLabel _transcript = null!;
    private Label _state = null!, _page = null!, _source = null!;
    private GridContainer _choices = null!;
    private LineEdit _input = null!;
    private Button _send = null!, _restart = null!, _stop = null!, _newGame = null!, _legacyLoad = null!;
    private NativeFrame? _shown;
    private LocalRoutes? _localRoutes;
    private NativeControl? _control;
    private bool _controlFailureShown, _playerCanSubmit;
    private PresentationJournal? _stream;
    private PresentationCursor? _reader;
    private Exception? _presentationFailure;
    private readonly Button[] _choiceButtons = new Button[ChoicePageSize];
    // Keep only the reviewed display identity, not full interpreter trace or TARGET.
    private readonly record struct ScreenLine(string Raw, string? RolePreview, long Sequence, StageVoice? Voice,
        string? MenuPreview, string? Function = null);
    private readonly LinkedList<ScreenLine> _screen = new();
    private bool _showLiveRoles, _startWithLiveRoles;
    private long _cursor, _submittedRevision = -1;
    private string _gameRoot = "";
    private bool _test;
    private readonly Dictionary<long, StageTextRole> _screenRoles = new();
    private bool _fixedCanvasPreview;
    private static readonly Vector2I ModernCanvasSize = new(1920, 1080);
    private readonly System.Diagnostics.Stopwatch _elapsed = new();
    private int _renderedFrames, _choiceOffset;
    private const int ChoicePageSize = 16;
    private double _maximumProjectionMs, _maximumReadMs, _maximumApplyMs, _maximumRenderMs;
    private readonly bool _traceProjection = System.Environment.GetEnvironmentVariable("ERATW_TRACE_PROJECTION") == "1";
    private (PresentationWaitKey Wait, long Start, long BoundAt)? _pendingClockSample;
    private readonly List<double> _projectionSamples = new();

    public override void _Ready()
    {
        _test = OS.GetCmdlineUserArgs().Contains("--next-self-test");
        _fixedCanvasPreview = true;
        _previewOriginalW1Portrait = OS.GetCmdlineUserArgs().Contains("--next-w1-original-portrait");
        _showLiveRoles = _startWithLiveRoles = OS.GetCmdlineUserArgs().Contains("--next-h07-live-preview");
        ConfigureBuildProbes();
        BeginPresentation();
    }

    private async Task StartWorkbenchAsync(bool explicitGameRoot)
    {
        ProjectionTrace? startup = _traceProjection ? new ProjectionTrace() : null;
        int startSkips = _traceProjection ? _boot.PcmSkips ?? -1 : -1;
        var watchArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--next-watch="));
        if (watchArg is not null)
        {
            string path = watchArg["--next-watch=".Length..];
            try { NativeObservation.Configure(path); }
            catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException or System.Text.Json.JsonException)
            {
                ShowStartupRecovery("invalid_observation_profile", $"请修正观察配置 {path} 后重新启动：{failure.Message}");
                return;
            }
        }
        const string routePrefix = "--next-route-map=";
        var routeArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(routePrefix, StringComparison.Ordinal));
        if (routeArg is not null)
        {
            try { _localRoutes = LocalRoutes.Load(routeArg[routePrefix.Length..]); }
            catch (Exception routeError) when (routeError is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
            { GD.PushWarning("Local route map not loaded: " + routeError.Message); }
        }
        const string tracePrefix = "--next-trace-function=";
        NativeCallTrace.Configure(OS.GetCmdlineUserArgs()
            .Where(a => a.StartsWith(tracePrefix, StringComparison.Ordinal)).Select(a => a[tracePrefix.Length..]));
        const string regionPrefix = "--next-region=";
        var regionArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(regionPrefix, StringComparison.Ordinal));
        NativeRegion.Configure(regionArg?[regionPrefix.Length..], _gameRoot);
        NextBridge.HistoryDirectory = ProjectSettings.GlobalizePath("user://next/history");
        const string n01CheckpointPrefix = "--next-n01-checkpoint-root=";
        if (!_test && explicitGameRoot && OS.GetCmdlineUserArgs().FirstOrDefault(
                arg => arg.StartsWith(n01CheckpointPrefix, StringComparison.Ordinal)) is { } n01CheckpointArg)
        {
            string checkpoints = n01CheckpointArg[n01CheckpointPrefix.Length..];
            EmueraThread.instance.NextConfigureN01Checkpoints(_gameRoot, checkpoints);
            // Mounted launcher opt-in only. Never redirect the VM profile or the save vault.
            if (System.Environment.GetEnvironmentVariable("ERATW_N01_HISTORY") is { Length: > 0 } history &&
                Path.IsPathFullyQualified(history) && Directory.Exists(history) &&
                Path.GetFileName(history) is { Length: 64 } key && key.All(Uri.IsHexDigit) &&
                new DirectoryInfo(history) is { LinkTarget: null, Parent: { Name: "history", LinkTarget: null } parent } &&
                parent.Parent?.FullName == Directory.GetParent(checkpoints)?.FullName)
                NextBridge.HistoryDirectory = history;
        }
        else if (!_test && OS.GetCmdlineUserArgs().Contains("--next-fixture-checkpoints"))
            EmueraThread.instance.NextConfigureFixtureCheckpoints(
                ProjectSettings.GlobalizePath("res://"), _gameRoot,
                ProjectSettings.GlobalizePath("user://next/original-fixture-checkpoints"));
        else if (!_test && explicitGameRoot && OS.GetCmdlineUserArgs().Contains("--next-content-checkpoints"))
            EmueraThread.instance.NextConfigureContentCheckpoints(_gameRoot,
                ProjectSettings.GlobalizePath("user://next/local-content-checkpoints"));
        NextBridge.Enabled = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var layout = new VBoxContainer();
        layout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(layout);
        ConfigureAppearance();
        ConfigureOfflineReview();
        const string mediaPrefix = "--next-media=";
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(mediaPrefix, StringComparison.Ordinal)) is { } mediaArg)
            ConfigureMedia(mediaArg[mediaPrefix.Length..]);
        else if (Directory.Exists(GensokyoArtRoot)) ConfigureMedia(GensokyoArtRoot);
        layout.Visible = false;
        startup?.Mark("configure");
        BuildSceneToolbar(layout);
        startup?.Mark("toolbar");
        if (!await YieldBootFrame(budgeted: true)) return;
        startup?.Mark("yieldToolbarBuild");
        if (!await BuildCheckpointPanelAsync(_sceneToolbar)) return;
        startup?.Mark("slots");
        if (!await YieldBootFrame(budgeted: true)) return;
        startup?.Mark("yieldSlotsBuild");
        BuildInfoPanels(_sceneToolbar);
        BuildRoutePanel(_sceneToolbar);
        _newGame = new Button { Text = "开始新游戏", Visible = false };
        _legacyLoad = new Button { Text = "读取原生档", Visible = false };
        _newGame.Pressed += () => SubmitTitle(false);
        _legacyLoad.Pressed += () => SubmitTitle(true);
        _sceneToolbar.AddChild(_newGame);
        _sceneToolbar.AddChild(_legacyLoad);
        BuildStage(layout);
        startup?.Mark("stage");
        int stageSkips = _traceProjection ? _boot.PcmSkips ?? -1 : -1;
        if (!await LoadingStep("正在准备阅读界面")) return;

        startup?.Mark("yieldStage");
        _hostArea = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
        layout.AddChild(_hostArea);
        if (!await BuildReadingSceneAsync(_hostArea)) return;
        BindReadingClicks();
        BuildPortrait(_readingColumn);
        if (!await YieldBootFrame(budgeted: true, probe: "portrait")) return;
        if (MediaEnabled) AttachMedia();
        const string backgroundArg = "--next-background-map=";
        ConfigureBackdrop(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(backgroundArg, StringComparison.Ordinal))
            ?[backgroundArg.Length..]);
        startup?.Mark("reading");
        BuildWorldNavigation(_hostArea,
            _test || (!explicitGameRoot && OS.GetCmdlineUserArgs().Contains("--next-w1-original")));
        startup?.Mark("navigation");
        if (!await YieldBootFrame(budgeted: true)) return;
        startup?.Mark("yieldNavigationBuild");
        BuildHistory();
        if (!await YieldBootFrame(budgeted: true, probe: "history")) return;
        BuildReadingSize();
        _historyWindow.VisibilityChanged += HistoryVisibilityChanged;
        ApplyModernCanvas();
        startup?.Mark("history");
        if (!await YieldBootFrame(budgeted: true)) return;
        startup?.Mark("yieldHistoryBuild");
        if (!await BuildScrollViewAsync()) return;
        startup?.Mark("scroll");
        if (!await YieldBootFrame(budgeted: true)) return;
        startup?.Mark("yieldScrollBuild");
        // Style the hidden save grid before the first live title binding.
        // Refresh still reapplies it if the player changes theme during boot.
        _scroll!.StyleGallery();
        if (!await YieldBootFrame(budgeted: true, probe: "gallery")) return;
        BuildCharacterArt();
        BuildReadingContextBar();
        if (!await YieldBootFrame(budgeted: true, probe: "art")) return;
        BuildSceneMedia();
        if (!await YieldBootFrame(budgeted: true, probe: "movie")) return;
        BuildPrimitiveInput();
        ProtectOverlays();
        MoveChild(_boot, -1);
        MoveChild(_drawer, -1);
        MoveChild(_shortcuts, -1);
        startup?.Mark("overlays");
        int scrollSkips = _traceProjection ? _boot.PcmSkips ?? -1 : -1;
        if (!await LoadingStep("正在连接原生宿主")) return;
        startup?.Mark("yieldScroll");
        GetTree().AutoAcceptQuit = false;
        var controlArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--next-control="));
        try
        {
            if (controlArg is not null)
                _control = new NativeControl(controlArg["--next-control=".Length..], operation =>
                {
                    var completion = new System.Threading.Tasks.TaskCompletionSource<bool>(
                        System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
                    Callable.From((Action)(async () =>
                    {
                        try
                        {
                            if (operation == "close")
                            {
                                completion.SetResult(true);
                                _ = CloseAsync(0);
                            }
                            else completion.SetResult(await TransitionAsync(operation == "restart"));
                        }
                        catch (Exception failure) { completion.SetException(failure); }
                    })).CallDeferred();
                    return completion.Task;
                }, OS.GetCmdlineUserArgs().Contains("--next-trial-acceptance") ? RunTrialAcceptance : null);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Net.Sockets.SocketException)
        {
            GD.PushWarning("Local control could not start: " + failure.Message);
            ShowStartupRecovery("local_control_unavailable",
                "本地控制服务未启动。请检查控制文件是否已被占用、目录写入权限和角色配置，再重新启动。");
            return;
        }
        StartSessionServices();
        startup?.Mark("services");
        startup?.Report(0, "BOOT_BUILD");
        ReportBuildSamples();
        if (_traceProjection)
            GD.Print($"ERATW_BOOT_PCM start={startSkips} stage={stageSkips} scroll={scrollSkips} services={_boot.PcmSkips ?? -1}");
        SetProcess(true);
        SetProcessInput(true);
        SetProcessUnhandledKeyInput(true);
        ApplyRequestedWindowSize();
        if (OS.GetCmdlineUserArgs().Contains("--next-w1-gpu-baseline"))
            _ = PrintGraphicsBaselineAsync();
        _elapsed.Start();
        if (OS.GetCmdlineUserArgs().Contains("--next-modern-entry-test")) _ = CheckModernEntryAsync();
        else if (OS.GetCmdlineUserArgs().Contains("--next-frontend-test")) _ = TestFrontendAsync();
        else if (OS.GetCmdlineUserArgs().Contains("--next-fixed-canvas-test")) _ = TestFixedCanvasAsync();
        else if (OS.GetCmdlineUserArgs().Contains("--next-map-input-test")) _ = TestMapInputAsync();
        else if (_test) _ = SelfTestAsync();
        else if (OS.GetCmdlineUserArgs().Contains("--next-w1-world-fallback-test")) _ = TestW1WorldFallbackAsync();
        else if (OS.GetCmdlineUserArgs().Contains("--next-w1-movement-test")) _ = TestMovementWorkbenchAsync();
        else if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--next-w1-reload-test=")) is { } reloadArg)
            _ = TestColdRestoreWorkbenchAsync(reloadArg["--next-w1-reload-test=".Length..]);
    }

    public override void _ExitTree()
    {
        ReleaseFloatingWindows();
        if (MediaEnabled) DisposeMedia();
        _mute?.Dispose();
        _reviewCancel?.Cancel();
        _control?.Dispose(); _control = null;
        _reader?.Dispose();
        PrintW3Measurement();
    }

    // A native timer may be attached after publication. Follow only this exact
    // binding, and do not attribute a new wait's deadline to the previous one.
    private void TracePendingClock(long frameEntry, long? entryRemaining)
    {
        if (_pendingClockSample is not { } sample) return;
        long? remaining = null;
        var measuredAt = System.Diagnostics.Stopwatch.GetTimestamp();
        if (NextBridge.Latest is { } live && KeyOf(live) == sample.Wait)
        {
            remaining = NextBridge.RemainingMs(live);
            if (remaining == null) return;
            if (NextBridge.TimerAttachment(live) is { } timer)
            {
                long window = Math.Max(0, timer.Deadline - timer.AttachedAt);
                GD.Print($"ERATW_TIMED_ATTACHMENT revision={sample.Wait.Revision} relativeMs={timer.AttachedAt - sample.BoundAt} availableMs={window}");
            }
        }
        _pendingClockSample = null;
        double elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(sample.Start, measuredAt).TotalMilliseconds;
        double entryAge = System.Diagnostics.Stopwatch.GetElapsedTime(sample.Start, frameEntry).TotalMilliseconds;
        GD.Print(FormattableString.Invariant($"ERATW_TIMED_FOLLOWUP revision={sample.Wait.Revision} remaining={remaining ?? -1} elapsed={elapsed:F1} entryAge={entryAge:F1} entryRemaining={entryRemaining ?? -1}"));
    }

    public override void _Process(double delta)
    {
        // A later poll at zero may already have expired before _Process
        // started. Observe that boundary before touching any display controls.
        long frameEntry = _traceProjection ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        long? entryRemaining = _traceProjection && _pendingClockSample is { } pendingClock &&
            NextBridge.Latest is { } clockFrame && KeyOf(clockFrame) == pendingClock.Wait
            ? NextBridge.RemainingMs(clockFrame) : null;
        RenderCharacterArt();
        if (_pendingDiagnostics && !_privacy && !_closing && _overlays.Top != UiLayer.Confirmation)
            ShowDiagnostics();
        bool canSubmit = NextBridge.CanSubmitPlayer(_shown);
        if (canSubmit != _playerCanSubmit)
        {
            _playerCanSubmit = canSubmit;
            if (_shown is not null) { RenderChoices(); RenderInput(); }
        }
        RenderCheckpointPanel();
        if (!_controlFailureShown && _control?.Failure is { } controlFailure)
        {
            _controlFailureShown = true;
            GD.PushError("Local native control stopped: " + controlFailure);
        }
        var journal = NextBridge.Journal;
        if (journal is null)
        {
            UpdateLoadingStatus();
            _timedInputNotice.Hide();
            return;
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        bool worked = false;
        NativeFrame? timedBinding = null, titleBinding = null;
        int? skipsBeforeTitle = null;
        long? beforeBinding = null;
        ProjectionTrace? timing = null, stateTiming = null;
        NativeFrame? tracedState = null;
        double journalMs = 0, scrollMs = 0, panelsMs = 0;
        double eventsMs = 0, screenMs = 0;
        var activeAtStart = _traceProjection && _shown is { TimeoutMs: > 0 } ? _shown : null;
        long? clockAtStart = activeAtStart is null ? null : NextBridge.RemainingMs(activeAtStart);
        try
        {
            if (!ReferenceEquals(journal, _stream))
            {
                if (_reader is not null)
                {
                    _maximumReadMs = Math.Max(_maximumReadMs, _reader.MaximumReadMs);
                    _reader.Dispose();
                }
                _stream = journal;
                FinishOfflineReview();
                _reviewRoot = null;
                _reader = new PresentationCursor(journal, _reviewTools is null ? null : ObserveReviewRoot);
                _presentationFailure = null;
                _terminalReported = false;
                if (Exploring) GoToWorld(WorldPage.Reading, true);
                _cursor = 0; _shown = null; _waitPress = null;
                _screenRoles.Clear();
                if (MediaEnabled) RefreshMedia(null);
                _showLiveRoles = _startWithLiveRoles;
                SyncLiveRoleToggle();
                ResetMovementWorld();
                UpdateExplorationReturn();
                PresentReadingPlace(null);
                ObserveBackdrop(null);
                _tail.Reset();
                _screen.Clear(); _choiceOffset = 0; _submittedRevision = -1;
                _speakingWait = null; _speakingThrough = 0;
                AddHistorySession(journal);
            }
            if (_presentationFailure is not null) return;
            bool dirty = false;
            bool fast = Accelerating;
            for (int i = 0; i < (fast ? 96 : 32) && _reader!.TryTake(out var entry); i++)
            {
                long applyStart = System.Diagnostics.Stopwatch.GetTimestamp();
                entry = ProjectInputSurface(entry);
                ObserveStageEvent(entry);
                ProjectionTrace? sample = null;
                if (_traceProjection && entry.State is { TimeoutMs: > 0 } timedState)
                {
                    tracedState = timedState;
                    sample = stateTiming = new ProjectionTrace();
                }
                ApplyEvent(entry, sample);
                ObserveScrollPrint(entry);
                _maximumApplyMs = Math.Max(_maximumApplyMs,
                    System.Diagnostics.Stopwatch.GetElapsedTime(applyStart).TotalMilliseconds);
                _cursor = _reader.Position;
                if (entry.State is { } applied) TrialInteractionTiming.Mark(applied, TrialInteractionTiming.Stage.JournalApplied);
                dirty = worked = true;
                if (fast && entry.State is { RequestId: >= 0 }) { CancelShortcut(); break; }
                if (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds >= (fast ? 4 : 2)) break;
            }
            if (_traceProjection) eventsMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (dirty)
            {
                long renderStart = System.Diagnostics.Stopwatch.GetTimestamp();
                RenderScreen();
                _ = ObserveBackdropAsync(_shown);
                ObservePortrait(_shown);
                _maximumRenderMs = Math.Max(_maximumRenderMs,
                    System.Diagnostics.Stopwatch.GetElapsedTime(renderStart).TotalMilliseconds);
            }
            if (_traceProjection) screenMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            PumpBackdrop();
            PumpOfflineReview();
            if (_traceProjection)
            {
                journalMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (_shown is { TimeoutMs: > 0 } timed && !ReferenceEquals(timed, _boundScroll))
                {
                    timedBinding = timed;
                    beforeBinding = NextBridge.RemainingMs(timed);
                }
                // The journal omits the live-only scripted title flag.
                else if (_shown is { } title && !ReferenceEquals(title, _boundScroll) &&
                    NextBridge.Latest is { } liveTitle && (liveTitle.AtBuiltInTitle || liveTitle.AtScriptedTitle) &&
                    liveTitle.SameInput(title))
                {
                    titleBinding = title;
                    skipsBeforeTitle = _boot?.PcmSkips;
                }
            }
            if (timedBinding != null || titleBinding != null) timing = new ProjectionTrace();
            if (!SyncPrimitiveInput()) SyncScrollView(timing);
            timing?.Mark("finish");
            if (_traceProjection) scrollMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            UpdateMapNavigation();
            if (_searchWait != null && !_privacy && !ReferenceEquals(_searchWait, _shown) && _overlays.Top == UiLayer.Search &&
                (_shown == null || !KeyOf(_searchWait).SameDecision(KeyOf(_shown))))
                _overlays.Back();
            TickReadingActions(delta);
            TickNpcPlan(_shown);
            RenderStage();
            TickSceneMusic();
            // Disk failures have an independent terminal path, even if no event could be written.
            if (NextBridge.Latest is { Ended: true, Error: not null } terminal)
            {
                _state.Text = terminal.Error;
                if (!_terminalReported) { _terminalReported = true; ShowDiagnostics(); }
                _send.Disabled = true; _input.Editable = false;
            }
        }
        catch (Exception error)
        {
            // A corrupt stream is stopped once, not retried and logged every frame.
            // A new session gets a new cursor; the broken history is not deleted.
            ClearStage();
            _presentationFailure = error;
            _state.Text = "演出记录错误（未静默跳过）：" + error.Message;
            ShowDiagnostics();
            GD.PushError(error.ToString());
            _ = StopAsync();
        }
        finally
        {
            if (_traceProjection) panelsMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            SyncTitle();
            ObserveSceneMedia();
            RenderTimedInputNotice();
            PlaceFloatingWindows();
            double elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            // A short frame can still bind late if the journal was already behind.
            // A missing clock sample is not an expiry or a renewed input interval.
            if (_traceProjection) TracePendingClock(frameEntry, entryRemaining);
            if (timedBinding != null && ReferenceEquals(timedBinding, _boundScroll))
            {
                long? remaining = NextBridge.RemainingMs(timedBinding);
                if (remaining == null)
                    _pendingClockSample = (KeyOf(timedBinding), System.Diagnostics.Stopwatch.GetTimestamp(),
                        System.Environment.TickCount64);
                GD.Print(FormattableString.Invariant($"ERATW_TIMED_BIND revision={timedBinding.Revision} timeout={timedBinding.TimeoutMs} before={beforeBinding ?? -1} after={remaining ?? -1} scroll={scrollMs - journalMs:F1} frame={elapsed:F1}"));
                timing?.Report(timedBinding.Revision);
                if (ReferenceEquals(tracedState, timedBinding)) stateTiming?.Report(timedBinding.Revision, "WAIT_STATE");
            }
            if (titleBinding != null && ReferenceEquals(titleBinding, _boundScroll))
            {
                timing?.Report(titleBinding.Revision, "TITLE_BIND");
                GD.Print($"ERATW_TITLE_PCM revision={titleBinding.Revision} skipsBefore={skipsBeforeTitle ?? -1} skipsAfter={_boot?.PcmSkips ?? -1}");
            }
            // Opt-in timing only. Never include command values, text or asset paths.
            if (_traceProjection && elapsed >= 40 && scrollMs >= journalMs && journalMs > 0)
            {
                // Sample only the wait present on entry. A replacement has its own clock.
                long? clockAtEnd = activeAtStart is null ? null : NextBridge.RemainingMs(activeAtStart);
                bool retained = activeAtStart != null && NextBridge.Latest is { } latest &&
                    KeyOf(activeAtStart) == KeyOf(latest);
                GD.Print(FormattableString.Invariant($"ERATW_SLOW_PROJECTION ms={elapsed:F1} journal={journalMs:F1} scroll={scrollMs - journalMs:F1} panels={panelsMs - scrollMs:F1} finish={elapsed - panelsMs:F1} worked={worked} timeout={_shown?.TimeoutMs ?? 0} revision={_shown?.Revision ?? -1} events={eventsMs:F1} screen={screenMs - eventsMs:F1} pump={journalMs - screenMs:F1} entry={activeAtStart?.Revision ?? -1} retained={retained} before={clockAtStart ?? -1} after={clockAtEnd ?? -1}"));
            }
            _maximumProjectionMs = Math.Max(_maximumProjectionMs, elapsed);
            ObserveW3Frame(elapsed, worked);
            if (_test && worked) _projectionSamples.Add(elapsed);
        }
    }

    private void ApplyEvent(NativeEvent entry, ProjectionTrace? trace)
    {
        ObserveReadingHistory(entry);
        switch (entry.Kind)
        {
            case "trace-enter":
            case "trace-return": break;
            case "begin":
            case "clear":
                _tail.Reset();
                _screen.Clear(); _screenRoles.Clear();
                break;
            case "append":
                _tail.Appended();
                // Keep the reviewed alternative ready for a display-only toggle.
                StageVoice? voice = null;
                var preview = entry.KojoSpans is not null ? RenderVerifiedKojoLine(entry, out voice) : entry.Text;
                _screen.AddLast(new ScreenLine(entry.Text, ReferenceEquals(preview, entry.Text) ? null : preview,
                    entry.Sequence, voice, ModernMenuText(entry), entry.Source?.Function));
                break;
            case "remove":
            case "trim":
                for (int i = 0; i < entry.Count; i++)
                {
                    if (_screen.Count == 0) throw new InvalidDataException("Display mutation underflow.");
                    var removed = entry.Kind == "remove" ? _screen.Last! : _screen.First!;
                    _screenRoles.Remove(removed.Value.Sequence);
                    _screen.Remove(removed);
                }
                break;
            case "background":
                uint argb = uint.Parse(entry.Text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                _legacySceneColor = new Color(((argb >> 16) & 255) / 255f,
                    ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, 1f);
                PaintStageAccent();
                break;
            case "state":
                var frame = entry.State ?? throw new InvalidDataException("Missing input state.");
                bool loaded = _shown is { } beforeLoad && beforeLoad.SessionId == frame.SessionId &&
                    beforeLoad.LoadEpoch != frame.LoadEpoch;
                // Typed text belongs to the exact native prompt, not merely
                // the visible field or a later request that looks the same.
                if (_input.Text.Length > 0 && (_shown is not { Ended: false } previous ||
                    frame.Ended || previous.SessionId != frame.SessionId || previous.RequestId != frame.RequestId ||
                    previous.InputType != frame.InputType || previous.ContentEpoch != frame.ContentEpoch || previous.LoadEpoch != frame.LoadEpoch))
                    _input.Text = "";
                if (!SameVisibleDecision(_shown, frame))
                {
                    if (_worldPage == WorldPage.Atlas && !_originalWorld) ClearExitInspection();
                    _choiceOffset = 0;
                    _choiceScroll.ScrollVertical = 0;
                    if (_choiceButtons.Any(button => button.HasFocus())) _actionHeading.GrabFocus();
                }
                if (!SameVisibleDecision(_shown, frame)) CancelShortcut();
                if (_waitPress is { } press && !press.Wait.SameInput(frame)) _waitPress = null;
                // Atlas rows can outlive the native decision even when no
                // route is selected yet. Keep presses only on equivalent polls.
                if (!_originalWorld && _worldAtlas != null && _shown is { } priorMap &&
                    !SameRouteWait(KeyOf(priorMap), frame)) _worldAtlas.CancelInspectionPress();
                _shown = frame;
                if (loaded)
                {
                    _tail.Reset();
                    // A successful native LOAD changes the observed branch,
                    // even when the same host and character IDs are retained.
                    // Retire only local navigation/inspection, never VM state.
                    ResetMovementWorld();
                    _worldRoster?.ResetInspection();
                    _worldSession = Guid.Empty;
                    _atlasBrowseReturn = null;
                    _explorationReturn = null;
                    _worldSubmission = null;
                    Array.Clear(_pressedChoices);
                }
                _playerCanSubmit = NextBridge.CanSubmitPlayer(frame);
                RenderInfo(frame);
                trace?.Mark("info");
                if (IsNativeOpening(frame) && Exploring)
                {
                    GoToWorld(WorldPage.Reading, false);
                    _transcript.GrabFocus();
                }
                RefreshExploreEntry();
                ObserveSpeakingWait(frame);
                SyncLiveRoleToggle();
                trace?.Mark("role");
                ObserveMovementWorld(frame);
                trace?.Mark("world");
                UpdateExplorationReturn();
                PresentReadingPlace(frame);
                trace?.Mark("place");
                ObserveBackdrop(frame);
                ObserveStageBoundary(frame);
                if (MediaEnabled) RefreshMedia(frame);
                trace?.Mark("media");
                _state.Text = $"{frame.EngineState} · {frame.InputType} · 请求 {frame.RequestId}";
                _source.Text = $"{frame.FunctionName} · {frame.SourceFile}:{frame.SourceLine}";
                RenderChoices();
                trace?.Mark("choices");
                RenderInput();
                trace?.Mark("input");
                if (frame.Error is not null) GD.PushError(frame.Error);
                _renderedFrames++;
                break;
            default: throw new InvalidDataException("Unknown private presentation operation: " + entry.Kind);
        }
    }

    private static string? ModernMenuText(NativeEvent entry)
    {
        if (entry.MenuBreaks is not { IsDefaultOrEmpty: false } breaks) return null;
        var text = new StringBuilder();
        int start = 0;
        foreach (int end in breaks)
        {
            if (end <= start || end >= entry.Text.Length ||
                (char.IsHighSurrogate(entry.Text[end - 1]) && char.IsLowSurrogate(entry.Text[end])))
                return null;
            text.Append(entry.Text, start, end - start).Append(" · ");
            start = end;
        }
        return text.Append(entry.Text, start, entry.Text.Length - start).ToString();
    }

    private TranscriptFollower _tail = null!;

    private void RenderScreen()
    {
        if (_shown is { Ended: false, Error: null } f && MountedScroll(f))
        {
            _tail.Reset();
            _transcript.Text = _scrollText;
            SyncInlinePlaceStrip();
            return;
        }
        // Bound visible layout work, not source/history retention.
        var lines = new List<ReadingLine>(DrawerHistoryRows);
        bool showRoles = _showLiveRoles && LiveRolesAvailable;
        int echoed = PresentedEcho();
        var last = _screen.Last;
        for (int i = 0; i < echoed; ++i) last = last?.Previous;
        if (showRoles && last is { } newest && LiveSpeakerName(newest.Value) is { } speaker)
            lines.Add(new(newest.Value.Sequence, $"〔角色发言 · {speaker}〕\n{newest.Value.Raw}"));
        for (var node = lines.Count > 0 ? last?.Previous : last;
            node is not null && lines.Count < DrawerHistoryRows; node = node.Previous)
        {
            var line = node.Value;
            var text = (showRoles ? line.RolePreview : null) ?? line.MenuPreview ?? line.Raw;
            if (_screenRoles.TryGetValue(line.Sequence, out var role))
                text = role == StageTextRole.Dialogue ? "〔对话〕" + text : "〔剧情〕" + text;
            lines.Add(new(line.Sequence, text));
        }
        lines.Reverse();
        _tail.Present(ReadingPage.From(lines, _screen.Count - echoed > lines.Count));
        SyncInlinePlaceStrip();
    }

    private void RenderInput()
    {
        UpdateStoryKeyCue();
        bool waiting = _playerCanSubmit && !MediaPanelOpen && !EditingPalette && !ReadingHistory && !Exploring && _presentationFailure is null && !_transitioning && !_closing && _shown is { RequestId: >= 0, Ended: false } frame &&
            frame.InputType != "Void" && _submittedRevision != frame.Revision;
        string? type = _shown?.InputType;
        string kind = type switch
        {
            "StrValue" => "文字",
            "IntValue" => "编号",
            "AnyValue" => "文字或编号",
            _ => ""
        };
        bool continuing = type is "EnterKey" or "AnyKey";
        _input.Editable = waiting && kind.Length > 0;
        _input.AccessibilityName = "输入" + kind;
        _send.Disabled = !waiting || type is "PrimitiveMouseKey" or "IntButton" or "StrButton";
        _input.Visible = _input.Editable;
        _readingInputKind.Visible = _input.Visible;
        _readingInputKind.Text = kind;
        _send.Visible = _input.Visible || (waiting && continuing);
        _send.Text = continuing ? "继续" : "提交";
        _send.AccessibilityName = continuing ? "继续演出" : "提交" + kind;
        SyncReadingActions();
        _restart.Disabled = _transitioning || _shown is null;
        _stop.Disabled = _transitioning || _shown is null || _shown.Ended;
        _newGame.Visible = waiting && NativeDecision.BuiltInTitleInput(_shown, false) is not null;
        _legacyLoad.Visible = _newGame.Visible;
        RenderRoutePanel();
    }

    private void RenderChoices()
    {
        var frame = _shown;
        bool canChoose = !MediaPanelOpen && !EditingPalette && !ReadingHistory && !Exploring && !_transitioning && !_closing &&
            _presentationFailure is null && frame is { Ended: false, RequestId: >= 0 } &&
            _submittedRevision != frame.Revision;
        int count = frame?.Choices.Length ?? 0;
        var switchContext = frame is null ? default : ScrollView.ReadChoiceSwitchContext(frame);
        // A redraw of the same decision may revise the number of visible choices.
        _choiceOffset = Math.Min(_choiceOffset, Math.Max(0, (count - 1) / ChoicePageSize * ChoicePageSize));
        for (int i = 0; i < _choiceButtons.Length; i++)
        {
            var button = _choiceButtons[i];
            int index = _choiceOffset + i;
            bool present = frame is not null && index < frame.Choices.Length;
            button.Visible = present;
            var caption = _choiceLabels[i];
            if (!present)
            {
                _visibleChoices[i] = null;
                caption.RemoveThemeColorOverride("font_color");
                continue;
            }
            var choice = frame!.Choices[index];
            var (state, title) = ScrollView.ProjectChoiceSwitch(frame, index, choice.Label, switchContext);
            (state, title) = ScrollView.ProjectTimeStop(frame, choice, state, title);
            var command = ProjectCommand(frame, choice, title);
            _visibleChoices[i] = new ChoiceIntent(frame, choice.Value, command);
            if (i == 0) _actionTitle = command.Section;
            title = command.Caption;
            if (state == true) caption.AddThemeColorOverride("font_color", CurrentPalette.Accent);
            else caption.RemoveThemeColorOverride("font_color");
            if (caption.Text != title)
            {
                caption.Text = title;
                button.AccessibilityName = title;
                MeasureChoice(i);
            }
            UiButtons.Availability(button, canChoose, title + "   ·   " + choice.Value, "当前选择已锁定，请等待交互就绪");
        }
        // The native pane already presents this decision. Keep its companion
        // prose and guidance, not a second disabled copy of its action controls.
        bool showChoices = count > 0;
        _choiceScroll.Visible = showChoices;
        ReflowCompactStage();
        _actionHeading.Visible = showChoices;
        UpdateChoiceReadHint();
        _pager.Visible = showChoices && count > ChoicePageSize;
        _previousChoices.Disabled = !canChoose || _choiceOffset == 0;
        _nextChoices.Disabled = !canChoose || _choiceOffset + ChoicePageSize >= count;
        _page.Text = count == 0 ? "" :
            $"{_choiceOffset + 1}–{Math.Min(_choiceOffset + ChoicePageSize, count)} / {count}";
    }

    private bool SceneInputAvailable(NativeFrame frame) =>
        !OtherPanelOwnsInput && !MediaPanelOpen && !_checkpointPanel.Visible && !EditingPalette &&
        !ReadingHistory && !Exploring && _presentationFailure is null && !_transitioning && !_closing &&
        frame.Revision != _submittedRevision;

    private bool Submit(NativeFrame frame, string value) =>
        !MapNavigationOpen && SceneInputAvailable(frame) && QueuePlayerChoice(frame, value);

    private bool QueuePlayerChoice(NativeFrame frame, string value)
    {
        bool queued = DispatchWait(frame, value);
        if (queued)
        {
            _waitPress = null;
            _submittedRevision = frame.Revision;
            RenderChoices(); RenderInput();
        }
        return queued;
    }

    private void SubmitTitle(bool load)
    {
        if (_shown is { } frame && NativeDecision.BuiltInTitleInput(frame, load) is { } original)
            Submit(frame, original);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (PresentationOwnsInput) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, AltPressed: false, CtrlPressed: false,
            MetaPressed: false, Keycode: Key.Enter or Key.KpEnter } &&
            GetViewport().GuiGetFocusOwner() is not (BaseButton or LineEdit) && TryContinueReading())
            GetViewport().SetInputAsHandled();
    }

    private bool TryContinueReading() =>
        _scroll is not { Visible: true } && !_checkpointPanel.Visible &&
        !_playerInfo.Dialog.Visible && !_targetInfo.Dialog.Visible &&
        _modern.IsVisibleInTree() && !_send.Disabled &&
        _shown is { InputType: "EnterKey" or "AnyKey", Choices.Length: 0 } frame &&
        Submit(frame, "");

    private void SendText()
    {
        if (_shown is not { } frame) return;
        string value = frame.InputType is "EnterKey" or "AnyKey" ? "" : _input.Text;
        var danger = frame.Choices.Where(c => c.Value == value).Select(c => ProjectCommand(frame, c))
            .FirstOrDefault(c => c.Dangerous);
        if (danger.Dangerous)
            ConfirmUi(danger.Caption + "？", "确认后执行输入的操作。", danger.Caption, () => Submit(frame, value));
        else Submit(frame, value);
    }
}
