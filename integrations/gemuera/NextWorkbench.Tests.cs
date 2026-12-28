#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task<NativeFrame> WaitFor(Func<NativeFrame, bool> condition)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var frame = NextBridge.Latest;
            if (frame?.Error is not null) throw new InvalidOperationException(frame.Error);
            if (frame is not null && condition(frame)) return frame;
            if (timeout.Elapsed.TotalSeconds > 30)
                throw new TimeoutException("Native boundary timed out. Last=" + JsonSerializer.Serialize(frame));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private static string Transcript(NativeFrame frame) => string.Join("\n", frame.Lines);
    private static void AssertNative(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private async Task<NativeFrame> Act(NativeFrame frame, string value, string expected)
    {
        AssertNative(NextBridge.Submit(frame.SessionId, frame.RequestId, frame.Revision, value), "Native command not queued.");
        return await WaitFor(f => f.SessionId == frame.SessionId &&
            f.RequestId != frame.RequestId && Transcript(f).Contains(expected));
    }

    private async Task WaitForPresentationAsync(NativeFrame target)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (_shown?.SessionId != target.SessionId || _shown.Revision < target.Revision)
        {
            if (_presentationFailure is not null) throw new InvalidOperationException("UI event consumer failed.", _presentationFailure);
            if (clock.Elapsed.TotalSeconds > 10) throw new TimeoutException("UI did not consume native events.");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private static List<NativeEvent> ReadEvents(PresentationJournal journal, long first = 0)
    {
        var events = new List<NativeEvent>();
        while (first < journal.Count)
        {
            var page = journal.ReadPage(first, 37);
            AssertNative(page.Count > 0, "Journal stopped before its advertised count.");
            events.AddRange(page);
            first += page.Count;
        }
        return events;
    }

    private async Task<NativeFrame> TestJournalAndRestartAsync(NativeFrame frame, string welcome)
    {
        await EmueraThread.AssertNextStopDoesNotHoldLifecycleGateAsync();
        var beforeRevocation = frame;
        Guid revokedIntent = EmueraThread.instance.AssertNextQueuedRevocation(
            frame, RequestAgentPermit, DispatchAgentChoice, RevokePlanPermit);
        frame = await WaitFor(f => f.Receipt?.IntentId == revokedIntent);
        AssertNative(frame.Receipt is { Outcome: "stale-before-consumption", Progress: "rejected-or-failed" } &&
            frame.RequestId == beforeRevocation.RequestId &&
            JsonSerializer.Serialize(frame.World) == JsonSerializer.Serialize(beforeRevocation.World),
            "Queued revoked intent reached game rules or lost its rejection receipt.");
        var archive = NextBridge.Journal ?? throw new InvalidOperationException("No native journal.");
        long from = archive.Count;
        var submitted = frame;
        EmueraThread.instance.Input("60", true);
        frame = await WaitFor(f => f.RequestId != submitted.RequestId && f.Lines.Any(l => l.Contains("NEXT_TRANSIENT_DONE")));
        AssertNative(frame.Receipt is { Origin: "native-ui", IntentId: not null, Progress: "next-wait" } &&
            frame.Receipt.RequestId == submitted.RequestId && frame.Receipt.Revision == submitted.Revision &&
            frame.Receipt.FollowingRequestId == frame.RequestId,
            "Native UI input lost its original identity or authoritative following wait.");
        var waiting = frame;
        await WaitForPresentationAsync(waiting);
        AssertNative(!DispatchPresented(waiting with { ButtonGeneration = waiting.ButtonGeneration - 1 }, "60", _ => true),
            "A stale generation reached command transport.");
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(NextBridge.Latest?.RequestId == waiting.RequestId && NextBridge.Latest?.Receipt == waiting.Receipt,
            "A stale native button advanced the following WAIT.");
        // A CURRENT native button can still advance WAIT; no blanket ban on
        // button input or special waits is used to fix the old-generation case.
        AssertNative(Submit(waiting, ""), "A live wait was rejected.");
        frame = await WaitFor(f => f.RequestId != waiting.RequestId && Transcript(f).Contains("NEXT_TRANSIENT_CONTINUED"));
        AssertNative(!Transcript(frame).Contains("NEXT_TRANSIENT_A") &&
            !Transcript(frame).Contains("NEXT_TRANSIENT_B"), "CLEARLINE did not execute natively.");
        var transient = ReadEvents(archive, from);
        int a = transient.FindIndex(e => e.Kind == "append" && e.Text.Contains("NEXT_TRANSIENT_A"));
        int b = transient.FindIndex(e => e.Kind == "append" && e.Text.Contains("NEXT_TRANSIENT_B"));
        int remove = transient.FindIndex(e => e.Kind == "remove" && e.Count == 2);
        AssertNative(a >= 0 && b > a && remove > b, "Intermediate native output was lost/reordered.");
        AssertNative(transient[a].Source?.File.Contains("MAIN.ERB", StringComparison.OrdinalIgnoreCase) == true,
            "Native source location is missing.");
        await TestDeveloperHistoryAsync(() => TestScrollHistoryViewsAsync(archive, transient[a].Sequence - 1, frame));

        from = archive.Count;
        frame = await Act(frame, "70", "NEXT_BURST_DONE");
        var burst = ReadEvents(archive, from).Where(e => e.Kind == "append" &&
            e.Text.StartsWith("NEXT_BURST_", StringComparison.Ordinal) && e.Text != "NEXT_BURST_DONE").ToArray();
        AssertNative(burst.Length == 1024, $"Slow reader lost burst records: {burst.Length}");
        for (int i = 0; i < burst.Length; i++)
            AssertNative(burst[i].Text == $"NEXT_BURST_{i}", "Burst output order changed.");
        await TestDeveloperHistoryAsync(() => TestScrollLatestHistoryPageAsync(archive, frame));

        frame = await Act(frame, "10", "NEXT_STATE:10:");
        await WaitForPresentationAsync(frame);
        AssertNative(_screen.Select(line => line.Raw).SequenceEqual(frame.Lines),
            "The actual projected screen does not match the native screen after burst/clear.");
        var old = frame;
        AssertNative(await StopAsync(), "Actual native stop failed.");
        AssertNative(!EmueraThread.instance.IsSessionActive, "Stopped worker still alive.");
        AssertNative(!NextBridge.Submit(old.SessionId, old.RequestId, old.Revision, "10"), "Stopped input accepted.");
        await WaitForLayout(5);
        var recovery = UiControl<Button>(_boot, "BootDiagnostics");
        AssertNative(_boot.Phase == BootPhase.Failed && W1InView(recovery) &&
            !recovery.GetGlobalRect().Intersects(UiControl<Button>(_boot, "BootSettings").GetGlobalRect()),
            "Stopped session did not offer diagnostics.");
        void RecoveryPad(JoyButton button)
        {
            foreach (bool down in new[] { true, false })
            {
                using var pad = new InputEventJoypadButton { ButtonIndex = button, Pressed = down };
                GetViewport().PushInput(pad, true);
            }
        }
        RecoveryPad(JoyButton.DpadRight);
        AssertNative(recovery.HasFocus(), "Controller could not reach session recovery.");
        RecoveryPad(JoyButton.A);
        await WaitForLayout();
        AssertNative(_diagnosticSheet.Visible && _overlays.Top == UiLayer.Diagnostic &&
            !EmueraThread.instance.IsSessionActive, "Controller did not open stopped-session diagnostics.");
        await CancelFromController();
        AssertNative(!SheetOpen && recovery.HasFocus() && !EmueraThread.instance.IsSessionActive,
            "Controller return lost the recovery button or restarted the session.");
        GD.Print("ERATW_PAD_RECOVERY:PASS focus=true return=true stopped=true");
        recovery.ReleaseFocus();
        TapShortcut(Key.Tab);
        AssertNative(recovery.HasFocus(), "Keyboard could not reach session recovery.");
        PushEnter();
        await WaitForLayout();
        AssertNative(_diagnosticSheet.Visible && _overlays.Top == UiLayer.Diagnostic, "Recovery entry did not open the session diagnostics.");
        TapShortcut(Key.F2);
        await WaitForLayout();
        AssertNative(DrawerOpen && !_diagnosticSheet.Visible, "Settings did not replace diagnostics.");
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(recovery.HasFocus(), "Settings lost the recovery entry.");
        PushEnter();
        await WaitForLayout();
        AssertNative(_state.IsVisibleInTree() && !_restart.Disabled && _stop.Disabled &&
            UiControl<Button>(_diagnosticSheet, "SheetBack").HasFocus() && !EmueraThread.instance.IsSessionActive,
            $"Session recovery failed: state={_state.IsVisibleInTree()} restart={_restart.Disabled} stop={_stop.Disabled} focus={FocusOwner?.Name} top={_overlays.Top} live={EmueraThread.instance.IsSessionActive} shown={_shown?.Ended} latest={NextBridge.Latest?.Ended}.");
        await CancelFromController();
        AssertNative(!SheetOpen && recovery.HasFocus(), "Recovery did not return to the failed session.");
        AssertNative(await RestartAsync(), "Actual native restart failed.");
        frame = await WaitFor(f => f.SessionId != old.SessionId && f.InputType == "IntValue" &&
            Transcript(f).Contains(welcome));
        TraceTransition("observed");
        AssertNative(Transcript(frame).Contains("NEXT_STATE:0:初始称呼"), "World state leaked across restart.");
        AssertNative(!NextBridge.Submit(old.SessionId, old.RequestId, old.Revision, "10"), "Prior-generation input accepted.");
        AssertNative(ReadEvents(archive).Any(e => e.Text.Contains("NEXT_TRANSIENT_A")),
            "Previous session history became unreadable after restart.");

        old = frame;
        AssertNative(await RestartAsync(), "Restart while waiting for input failed.");
        frame = await WaitFor(f => f.SessionId != old.SessionId && f.InputType == "IntValue" &&
            Transcript(f).Contains(welcome));
        TraceTransition("observed");
        AssertNative(Transcript(frame).Contains("NEXT_STATE:0:初始称呼"), "Repeated restart changed initial state.");
        GD.Print("ERATW_NATIVE_JOURNAL:PASS " + JsonSerializer.Serialize(new
        {
            intermediate = 2, burst = burst.Length, nativeRestarts = 2,
            archiveEvents = archive.Count, archiveIndexEntries = archive.IndexEntries,
            scope = "real display mutations, history UI, real native stop/restart and stale inputs; not complete AVG graphics"
        }));
        return frame;
    }

    private async Task ResizeReadingFixtureAsync(Vector2I size)
    {
        GetWindow().Size = size;
        for (int i = 0; i < 4; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(GetWindow().Size == size && GetViewportRect().Size == (Vector2)size,
            $"Host did not follow the physical window: window={GetWindow().Size} viewport={GetViewportRect()}.");
    }

    private void AssertPendingScroll(NativeFrame frame)
    {
        AssertNative(NextBridge.Latest is { } live && KeyOf(live) == KeyOf(frame) &&
            live.Receipt == frame.Receipt && _shown is { } seen && KeyOf(seen) == KeyOf(frame),
            $"Presentation operation replaced the wait: expected={KeyOf(frame)}, live={NextBridge.Latest?.RequestId}.");
    }

    private void PushEnter() => TapShortcut(Key.Enter);

    private async Task<NativeFrame> TestAutomaticNativeAsync(NativeFrame frame)
    {
        AssertModernTree();
        var blocked = await Act(frame, "83", "NEXT_PRIMITIVE_WAIT");
        await WaitForPresentationAsync(blocked);
        bool fallback = blocked.Primitive is null;
        AssertNative(blocked.InputType == "PrimitiveMouseKey" && blocked.RequiresLegacy &&
            NextBridge.Latest is { } owned && owned.SessionId == blocked.SessionId &&
            owned.RequestId == blocked.RequestId && owned.Receipt == blocked.Receipt,
            "The primitive wait did not retain its authoritative input identity.");
        AssertNative(!fallback && _primitivePanel.IsVisibleInTree() &&
            _primitiveArea.HasFocus() && !_scroll!.IsVisibleInTree() && ReferenceEquals(_boardFrame, _shown),
            "A witnessed primitive request did not give exclusive focus to the modern board.");
        _historyWindow.Show();
        AssertNative(PrimitiveBlocked(), "Opening history did not suspend primitive input.");
        _historyWindow.Hide();
        AssertNative(!PrimitiveBlocked(), "Closing history did not restore eligible primitive input.");
        AssertPendingScroll(blocked);
        _primitiveArea.GrabFocus();
        TapShortcut(Key.A);
        var resumed = await WaitFor(f => f.SessionId == frame.SessionId &&
            f.InputType == "IntValue" && Transcript(f).Contains("NEXT_PRIMITIVE_DONE"));
        await WaitForPresentationAsync(resumed);
        AssertModernTree();
        AssertNative(!_primitivePanel.IsVisibleInTree() && _scroll!.IsVisibleInTree() &&
            resumed.Receipt is { Outcome: "handled" } receipt && receipt.RequestId == blocked.RequestId &&
            NextBridge.Latest?.RequestId == resumed.RequestId && NextBridge.Latest?.Receipt == resumed.Receipt,
            "Primitive completion did not restore the scroll or consumed another decision.");
        GD.Print("ERATW_INLINE_AUTO:PASS primitiveRequest=true historySuspends=true sameVM=true route=modernBoard");
        return resumed;
    }

    private void AssertExplorationBackdrops()
    {
        if (_worldAtlas is null || _worldRoster is null) return;
        var atlas = _worldAtlas.FindChild("AtlasSceneImage", true, false) as TextureRect;
        var people = _worldRoster.FindChild("PeopleSceneImage", true, false) as TextureRect;
        AssertNative(atlas is not null && people is not null && atlas.MouseFilter == MouseFilterEnum.Ignore &&
            ReferenceEquals(atlas.Texture, _localBackdrop.Texture) &&
            ReferenceEquals(people.Texture, _localBackdrop.Texture ?? _panoramicFallback),
            "Exploration views did not share the observed scene texture or clear stale art.");
    }

    private async Task AssertBackdropAsync(NativeFrame frame, Color? expected)
    {
        if (!OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--next-background-map="))) return;
        var image = _scroll!.FixtureSky;
        await WaitForPresentationAsync(frame);
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            if (expected is null && image.Texture is null && _localBackdrop.Texture is null) { AssertExplorationBackdrops(); return; }
            if (expected is not null && image.Texture is { } texture && ReferenceEquals(_localBackdrop.Texture, texture) &&
                image.IsVisibleInTree() && !texture.GetSize().IsEqualApprox(Vector2.Zero))
            {
                using var pixels = texture.GetImage();
                if (pixels is not null && pixels.GetPixel(0, 0).IsEqualApprox(expected.Value))
                {
                    AssertExplorationBackdrops();
                    return;
                }
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        } while (timeout.Elapsed.TotalSeconds < 4);
        throw new InvalidOperationException("Stage background did not match the current native observation.");
    }

    // Run through the actual workbench and interpreter, not the two study scenes.
    private async Task<NativeFrame> TestWorldNavigationAsync(NativeFrame frame)
    {
        Button Named(string name) => FindChild(name, true, false) as Button
            ?? throw new InvalidOperationException("Workbench navigation missing: " + name);
        void Activate(Button button)
        {
            AssertNative(button.IsVisibleInTree() && !button.Disabled, button.Name + " is not reachable.");
            button.GrabFocus();
            foreach (var down in new[] { true, false })
                GetWindow().PushInput(new InputEventKey { Keycode = Key.Enter, Pressed = down }, true);
        }
        Control Page(string name) => FindChild(name, true, false) as Control
            ?? throw new InvalidOperationException("Workbench page missing: " + name);
        var journal = NextBridge.Journal;
        GoToWorld(WorldPage.Atlas, true);
        await WaitForLayout();
        AssertExplorationBackdrops();
        AssertNative(Page("WorldAtlas").IsVisibleInTree() && !_scroll!.IsVisibleInTree() && _worldShell.IsVisibleInTree(),
            "Map did not replace reading inside the workbench.");
        var detail = Page("WorldAtlas").FindChild("ExitDetail", true, false) as Label;
        Activate(Named("List_river_7"));
        AssertNative(detail?.Text.Contains("当前只查看", StringComparison.Ordinal) == true,
            "First candidate lost its detail.");
        Activate(Named("List_river_bank"));
        AssertNative(detail?.Text.Contains("岸边小路通行未确认", StringComparison.Ordinal) == true,
            "Same destination collapsed two different exit candidates.");
        Activate(Named("Map_river_7"));
        AssertNative(Named("List_river_7").HasFocus() &&
            detail?.Text.Contains("岸边小路通行未确认", StringComparison.Ordinal) == true,
            "A multi-route map marker selected a route instead of exposing the list.");
        var beforeUnresolved = NextBridge.Latest;
        var atlas = Page("WorldAtlas");
        AssertNative(atlas.FindChild("UnresolvedExit_3", true, false) is Label { FocusMode: FocusModeEnum.None } unresolved &&
            unresolved.IsVisibleInTree() && unresolved.GetChildCount() == 0 &&
            unresolved.GetParent().GetChildren().OfType<Button>().Count() == 3,
            "A route without identity must be visible as information, not as a fourth selectable action.");
        var priorDetail = detail?.Text;
        Activate(Named("Map_ridge_4"));
        AssertNative(Named("List_ridge_4").HasFocus() && detail?.Text == priorDetail,
            "A shared pin must focus the identifiable route without selecting the unresolved route.");
        Activate(Named("List_ridge_4"));
        AssertNative(detail?.Text.Contains("无原生通行观测", StringComparison.Ordinal) == true &&
            NextBridge.Latest is { } afterUnresolved && afterUnresolved.RequestId == beforeUnresolved?.RequestId &&
            afterUnresolved.SessionId == beforeUnresolved?.SessionId && afterUnresolved.Receipt == beforeUnresolved?.Receipt,
            "The identifiable route did not remain reachable for preview, or its preview submitted a native input.");
        Activate(Named("WorldPeople"));
        AssertNative(Page("WorldPeopleView").IsVisibleInTree(), "People page did not open from the map.");
        var roster = (NextPeoplePanel)Page("WorldPeopleView");
        Activate(roster.Entry("keeper"));
        AssertNative(roster.InspectedId == "keeper", "Keyboard did not inspect the expected person.");
        var stage = Page("WorldPeopleView").FindChild("PortraitStage", true, false) as NextPortraitStage;
        AssertNative(stage is { Visible: true, MouseFilter: MouseFilterEnum.Ignore },
            "Original layered portrait did not enter the existing people page.");
        AssertNative(stage?.CompositionBounds == new Rect2(0, -12, 296, 495),
            "Signed offsets or the atlas destination size were lost.");
        AssertNative(stage!.FrameAt(2, 499) == 0 && stage.FrameAt(2, 500) == 1 &&
            stage.FrameAt(2, 1050) == 0, "Exported frame cadence was lost.");
        var stageLayout = Page("WorldPeopleView").FindChild("PeopleStageComposition", true, false) as BoxContainer;
        var dossier = Page("WorldPeopleView").FindChild("PeopleDossier", true, false) as Control;
        var artwork = Page("WorldPeopleView").FindChild("PeopleSceneImage", true, false) as Control;
        AssertNative(stageLayout is not null && dossier is not null && artwork is not null,
            "Character stage is still the narrow artwork strip.");
        foreach (var (width, height, stacked, minimum) in new[]
            { (1280, 720, false, 278), (720, 600, true, 166) })
        {
            GetWindow().Size = new Vector2I(width, height);
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var sceneBox = artwork!.GetGlobalRect();
            var dossierBox = dossier!.GetGlobalRect();
            AssertNative(stageLayout!.Vertical == stacked && sceneBox.Size.Y >= minimum &&
                (stacked ? sceneBox.End.Y <= dossierBox.Position.Y : sceneBox.End.X <= dossierBox.Position.X) &&
                sceneBox.Encloses(stage!.GetGlobalRect()) && roster.InspectedId == "keeper",
                $"The portrait and dossier did not keep distinct readable areas at {width}: {sceneBox} / {dossierBox}.");
        }
        GetWindow().Size = new Vector2I(1280, 720);
        Activate(roster.Entry("traveller"));
        AssertNative(stage is { Visible: false }, "Unbound person inherited the previous portrait.");
        Activate(roster.Entry("keeper"));
        AssertNative(stage is { Visible: true }, "Returning to the bound person did not restore the portrait.");
        AssertNative(Page("WorldPeopleView").IsVisibleInTree() &&
            roster.InspectedId == "keeper", "The modern people page did not retain its inspected person.");
        Activate(Named("WorldBack"));
        AssertNative(Page("WorldAtlas").IsVisibleInTree() && Named("WorldPeople").HasFocus(),
            "Return from people did not restore the map and focus.");
        AssertNative(Page("WorldAtlas").IsVisibleInTree(),
            "The modern atlas was not available.");
        Activate(Named("WorldBack"));
        AssertNative(_scroll!.IsVisibleInTree() && !_worldShell.IsVisibleInTree(), "Returning to reading hid the story.");
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var current = NextBridge.Latest;
        AssertNative(current?.SessionId == frame.SessionId && current.RequestId == frame.RequestId &&
            current.Receipt == frame.Receipt && ReferenceEquals(journal, NextBridge.Journal),
            "Read-only navigation consumed or replaced the native request.");
        // The actual primitive request and its exclusive owner are exercised
        // independently by TestAutomaticNativeAsync, without forcing full native view.
        GD.Print("ERATW_WORKBENCH_NAV:PASS sameVM=true modern=true readOnly=true focus=true sameDestination=true portrait=true actorComposition=true");
        return current!;
    }

    private async Task SelfTestAsync()
    {
        try
        {
            const string prefix = "--expected-welcome=";
            string welcome = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix))?[prefix.Length..]
                ?? "NEXT_READY";
            var frame = await WaitFor(f => f.InputType == "IntValue" && Transcript(f).Contains(welcome));
            await WaitForPresentationAsync(frame);
            await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
            AssertModernTree();
            TestWaitClock();
            AssertPendingScroll(frame);
            // Offline projection contracts use synthetic frames. Never mount
            // an add-on, change the real menu or publish a player command.
            ModContractTests.RunBinding();
            AssertNative(NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
                "Projecting mod hints changed the live player wait.");
            GD.Print("ERATW_MOD_BINDING:PASS projection=true sameWait=true mounted=false");
            await AssertBackdropAsync(frame, new Color("#c0382c"));
            await WaitForPresentationAsync(frame);
            await TestResourceWorkingSetAsync(frame);
            frame = await TestNativeResourceLoopAsync(frame);
            frame = await TestWorldNavigationAsync(frame);
            await TestScrollBackdropAsync(frame, portrait: false);
            await TestScrollAppearanceAsync(frame);
            await TestScrollHistoryAsync(frame);
            await UiWait(() => ReferenceEquals(_stream, NextBridge.Journal), "Presentation has the wrong journal.");
            frame = await TestJournalAndRestartAsync(frame, welcome);
            AssertNative(Transcript(frame).Contains("NEXT_LEGACY_SEMANTICS_OK"), "Legacy semantics fixture did not execute.");
            AssertNative(Transcript(frame).Contains("NEXT_RESOURCE_SEMANTICS_OK"), "Resource fixture did not execute.");
            AssertNative(MinorShift.Emuera.Content.AppContents.GetSprite("NEXT_ANIMATION") is
                MinorShift.Emuera.Content.SpriteAnime { totaltime: 40 },
                "Duplicate animation frames polluted the retained first resource.");
            AssertNative(frame.World is not null && frame.World.Values.Any(v => v.Key == "master" && v.Available),
                "Native world observation missing at safe point.");
            if (OS.GetCmdlineUserArgs().Contains("--next-author-focus-test"))
            {
                await WaitForPresentationAsync(frame);
                await TestAuthorFocusAsync(frame);
            }
            frame = await TestActionPagingAsync(frame);
            frame = await TestWrappedActionAsync(frame);
            var nextMenu = await TestScrollRefreshAsync(frame);
            // Reload the fixture so the existing checks retain their independent initial state.
            AssertNative(await RestartAsync(), "Reading-scene fixture restart failed.");
            frame = await WaitFor(f => f.InputType == "IntValue" && Transcript(f).Contains(welcome) &&
                f.SessionId != nextMenu.SessionId);
            TraceTransition("observed");
            var initial = frame;
            await AssertBackdropAsync(frame, new Color("#c0382c"));
            using var lateA = _backdropProfile is { } profile
                ? await System.Threading.Tasks.Task.Run(() => new BackdropWorkingSet(0, 0).Read(
                    new(_backdropGeneration, System.IO.Path.Combine(profile.Folder, "a.png")),
                    new System.Collections.Generic.HashSet<string>(), default))
                : null;
            frame = await Act(frame, "10", "NEXT_STATE:10:");
            await AssertBackdropAsync(frame, new Color("#245ca0"));
            await TestScrollBackdropAsync(frame, portrait: true);
            if (lateA is not null)
            {
                AssertNative(lateA.Image is not null && lateA.Digest is not null, "Stale result test has no actual A pixels.");
                var current = _localBackdrop.Texture;
                ApplyBackdropResult(lateA);
                AssertNative(ReferenceEquals(current, _localBackdrop.Texture), "Late A replaced current B.");
                AssertExplorationBackdrops();
            }
            AssertNative(!NextBridge.Submit(initial.SessionId, initial.RequestId, initial.Revision, "10"),
                "Stale request accepted after the interpreter advanced.");
            var beforeInvalid = frame;
            var revision = frame.Revision;
            AssertNative(NextBridge.Submit(frame.SessionId, frame.RequestId, frame.Revision, "not-integer"), "Not queued.");
            frame = await WaitFor(f => f.Revision > revision);
            AssertNative(frame.RequestId == beforeInvalid.RequestId && frame.InputType == "IntValue", "Invalid input advanced.");
            AssertNative(!NextBridge.Submit(beforeInvalid.SessionId, beforeInvalid.RequestId, beforeInvalid.Revision, "10"),
                "Stale revision of the same request was accepted.");
            AssertNative(frame.Receipt is { Outcome: "handled" } && frame.Receipt.Revision == beforeInvalid.Revision,
                "Native consumption receipt is missing.");
            frame = await Act(frame, "20", "NEXT_NAME");
            AssertNative(frame.InputType == "StrValue", "INPUTS is not a string wait.");
            frame = await Act(frame, "访客🙂", "NEXT_NAMED:访客🙂");
            frame = await Act(frame, "30", "NEXT_SAVED:");
            frame = await Act(frame, "10", "NEXT_STATE:20:");
            await AssertBackdropAsync(frame, null);
            if (lateA is not null)
            {
                ApplyBackdropResult(lateA);
                await CheckScrollFallbackAsync(frame);
                AssertNative(_localBackdrop.Texture is null && _scroll!.FixtureSky.Texture is null &&
                    _backdropNotice.Text == "默认背景" && _stageStatus.TooltipText.Contains("未配置", StringComparison.Ordinal),
                    "A stale read replaced the unmapped fallback.");
                frame = await Act(frame, "10", "NEXT_STATE:30:");
                await AssertBackdropAsync(frame, null);
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (_backdropNotice.Text != "背景载入失败" && timeout.Elapsed.TotalSeconds < 4)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(_backdropNotice.Text == "背景载入失败" &&
                    _stageStatus.TooltipText.Contains("缺失", StringComparison.Ordinal) &&
                    _backdropNotice.AccessibilityName == _stageStatus.TooltipText &&
                    _localBackdrop.Texture is null && frame.SessionId == initial.SessionId,
                    "Missing file did not leave usable same-session fallback.");
                await CheckScrollFallbackAsync(frame);
                GD.Print("ERATW_SCROLL_FALLBACK:PASS compact=true ordinary=true caption=true sameVM=true");
                GD.Print("ERATW_LOCAL_BACKDROP:PASS twoImages=true staleIgnored=true unmappedFallback=true missingFallback=true sharedExploration=true");
            }
            frame = await Act(frame, "40", "NEXT_LOADED:10:访客🙂");
            AssertNative(Transcript(frame).Contains("NEXT_STATE:10:访客🙂"), "Native saved world was not restored.");
            frame = await TestTimedCueAsync(frame);
            frame = await Act(frame, "50", "NEXT_TIMEOUT");
            frame = await WaitFor(f => Transcript(f).Contains("NEXT_TIMED:99") && f.InputType == "IntValue");
            frame = await TestScrollInputContextAsync(frame);
            frame = await TestAutomaticNativeAsync(frame);
            AssertNative(_scroll!.IsVisibleInTree(), "The player did not return to modern projection.");
            AssertNative(NextBridge.Submit(frame.SessionId, frame.RequestId, frame.Revision, "90"), "Final command not queued.");
            var finished = await WaitFor(f => Transcript(f).Contains("NEXT_FINISHED:10:访客🙂"));
            await WaitForPresentationAsync(finished);
            AssertModernTree();
            var timings = _projectionSamples.OrderBy(x => x).ToArray();
            AssertNative(timings.Length > 0, "No actual UI consumption was measured.");
            GD.Print("ERATW_NATIVE_SMOKE:PASS " + JsonSerializer.Serialize(new
            {
                elapsedMs = _elapsed.Elapsed.TotalMilliseconds, renderedFrames = _renderedFrames,
                maximumProjectionMs = _maximumProjectionMs,
                maximumWorkerReadMs = Math.Max(_maximumReadMs, _reader?.MaximumReadMs ?? 0),
                maximumApplyMs = _maximumApplyMs, maximumRenderMs = _maximumRenderMs,
                projectionSampleCount = timings.Length,
                projectionP50Ms = timings[timings.Length / 2],
                projectionP95Ms = timings[(int)Math.Ceiling(timings.Length * .95) - 1],
                projectionP99Ms = timings[(int)Math.Ceiling(timings.Length * .99) - 1],
                expectedWelcome = welcome,
                scope = "real pinned gEmuera, native save/load/timers, ordered journal, history and native restart"
            }));
            await CloseAsync(0);
        }
        catch (Exception error)
        {
            GD.PushError("ERATW_NATIVE_SMOKE:FAIL " + error);
            await CloseAsync(1);
        }
    }
}
