#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestW1WorldFallbackAsync()
    {
        try
        {
            var start = await WaitFor(f => f.RequestId >= 0 && f.FunctionName is "SYSTEM_TITLE" or "MENU");
            if (start.FunctionName == "SYSTEM_TITLE")
            {
                await WaitForPresentationAsync(start);
                PressW1Button(W1AuthorChoice(start, "710"));
            }
            var original = await WaitFor(f => f.SessionId == start.SessionId && f.RequestId >= 0 && f.FunctionName == "MENU");
            await WaitForPresentationAsync(original);
            EnsureW1Reading();
            AssertNative(original.Region is not { Status: "observed" }, "Fallback verification accidentally loaded H04.");
            foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
            {
                GetWindow().Size = size;
                await WaitForLayout(4);
                OpenW1Atlas();
                var hint = FindChild("WorldFallbackTitle", true, false) as Label;
                var native = W1Button("WorldFallbackNative");
                AssertNative(hint is not null && hint.IsVisibleInTree() &&
                    hint.Text.Contains("地图和出口", StringComparison.Ordinal) &&
                    GetViewportRect().Grow(1).Encloses(native.GetGlobalRect()) && _worldAtlas is null,
                    "A real game without map projection did not offer an honest fallback.");
                PressW1Button(native);
                AssertNative(W1Reading &&
                    W1ScrollFocus && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.Receipt == original.Receipt,
                    "Returning from missing map projection consumed an original choice.");
                OpenW1Atlas();
                AssertNative(native.IsVisibleInTree() && native.HasFocus() &&
                    NextBridge.Latest?.SessionId == original.SessionId && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
                    "Reopening missing map projection lost its safe return focus or changed the wait.");
                PressW1Button(_worldPeople);
                AssertNative(hint!.Text.Contains("人物", StringComparison.Ordinal) && native.IsVisibleInTree() &&
                    _worldRoster is null && NextBridge.Latest?.SessionId == original.SessionId,
                    "Missing projection was misrepresented as a real empty roster.");
                PressW1Button(native);
                AssertNative(W1Reading &&
                    W1ScrollFocus && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
                    "Returning from missing people projection did not preserve its native wait.");
            }
            await PressW1BoundChoiceAsync(original, "602");
            var after = await WaitFor(f => f.SessionId == original.SessionId && f.FunctionName == "MENU" &&
                f.RequestId != original.RequestId && f.Lines.Any(line => line.Contains("H04_STATE:1:", StringComparison.Ordinal)));
            await WaitForPresentationAsync(after);
            AssertNative(after.Region is not { Status: "observed" } && after.Receipt is { Value: "602", Outcome: "handled" },
                "The projection-free game could not continue using a real native option.");
            GD.Print("ERATW_W1_WORLD_FALLBACK:PASS noSamples=true modernReturn=true sameWait=true nativeOption=true twoSizes=true");
            await CloseAsync(0);
        }
        catch (Exception error)
        {
            GD.PushError("ERATW_W1_WORLD_FALLBACK:FAIL " + error);
            await CloseAsync(1);
        }
    }

    private async Task TestW1AuthoredShopSceneAsync(Guid session, string? capture)
    {
        W1FixtureInput("606"); // The original authored demonstration, not a product shortcut.
        var opened = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.RequestId >= 0 && f.Choices.Any(c => c.Source?.Function == "SHOW_SHOP"));
        await WaitForPresentationAsync(opened);
        var oldSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            EnsureW1Reading();
            AssertNative(W1InView(W1Notice) && W1Notice.Text.Contains("原生商店", StringComparison.Ordinal) &&
                W1Scroll.W1Location.Text == "Lantern room" &&
                W1Scroll.W1VisibleText.Contains("原创摊位 · 河灯陈列", StringComparison.Ordinal) &&
                W1InView(W1BoundButton(opened, "706")) && W1InView(W1BoundButton(opened, "0")) &&
                NextBridge.Latest?.RequestId == opened.RequestId && NextBridge.Latest?.Receipt == opened.Receipt,
                $"The actual authored shop wait did not show its original scene context at {size}.");
        }
        GetWindow().Size = oldSize;
        AssertNative(opened.Choices.Single(c => c.Value == "706").Label == "查看陈列",
            "The authored shop choice changed its label.");
        await PressW1BoundChoiceAsync(opened, "706");
        var viewed = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "EnterKey" && f.Choices.Length == 0 && f.RequestId >= 0 &&
            f.RequestId != opened.RequestId && f.Receipt is { Value: "706", Outcome: "handled" });
        await WaitForPresentationAsync(viewed);
        AssertNative(W1Scroll.W1VisibleText.Contains("河灯隔着纸罩透出暖光。", StringComparison.Ordinal) &&
            viewed.Region?.Current == opened.Region?.Current, "Original inspect text or position changed unexpectedly.");
        AssertNative(W1InView(W1Notice) && W1Notice.Text.Contains("原生商店", StringComparison.Ordinal) &&
            !W1Scroll.Menu && NextBridge.Latest?.RequestId == viewed.RequestId && NextBridge.Latest?.Receipt == viewed.Receipt,
            "The authored no-choice reading wait lost its shop context or offered a choice.");
        await CaptureW1SurfaceAsync(capture, "shop", W1Notice);
        await AdvanceW1ReadingAsync(viewed);
        var second = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "EnterKey" && f.Choices.Length == 0 && f.RequestId >= 0 &&
            f.RequestId != viewed.RequestId && f.Receipt is { Outcome: "handled" } receipt &&
            receipt.RequestId == viewed.RequestId);
        await WaitForPresentationAsync(second);
        AssertNative(W1Scroll.W1VisibleText.Contains("河水轻轻拍岸。", StringComparison.Ordinal) &&
            !W1Notice.Text.Contains("原生商店", StringComparison.Ordinal) && !W1Scroll.Menu,
            "An independent prose wait retained the shop context instead of normal reading.");
        await AdvanceW1ReadingAsync(second);
        var returned = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "IntValue" && f.Choices.Any(c => c.Label == "离开摊位") &&
            f.RequestId >= 0 && f.RequestId != viewed.RequestId);
        await WaitForPresentationAsync(returned);
        AssertNative(W1InView(W1Notice) && W1Notice.Text.Contains("原生商店", StringComparison.Ordinal) &&
            returned.Receipt?.RequestId == second.RequestId,
            "Continuing the original prose did not return to the same authored shop menu.");
        await PressW1BoundChoiceAsync(returned, "0");
        var left = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" && f.RequestId >= 0 &&
            f.Receipt is { Value: "0", Outcome: "handled" });
        await WaitForPresentationAsync(left);
        AssertNative(!W1Notice.Text.Contains("原生商店", StringComparison.Ordinal) &&
            W1Scroll.W1Location.Text == "Lantern room" &&
            NextBridge.Latest?.RequestId == left.RequestId,
            "Leaving the original shop retained its context or switched VM.");
        GD.Print("ERATW_W1_AUTHORED_SHOP:PASS authoredWait=true rawInspect=true rawExit=true sameVM=true twoSizes=true noEconomy=true authorPause=true");
    }

    private sealed partial class ScrollView
    {
        // Read-only access to the actual scroll widgets and their bound choices.
        internal Label W1Location => _locNameLabel;
        internal StyleBox W1NoticeThumb => _systemBody.GetVScrollBar().GetThemeStylebox("grabber");
        internal string W1Archive => _noticeBody.Text;
        internal StyleBox W1CatalogueStyle => _windowPanel.GetThemeStylebox("panel");
        internal int W1CatalogueSize => _catalogue.Count;
        internal string W1CatalogueTrace => string.Join(",", _catalogue.Select(card =>
            $"{card.GetMeta("native_value", "?").AsString()}/{card.IsVisibleInTree()}/{card.Disabled}"));
        internal bool W1CatalogueMatches(NativeFrame frame) =>
            KeyOf(frame) == KeyOf(_frame) && _catalogue.Count == frame.Choices.Length &&
            _catalogue.Select((card, i) => card.IsVisibleInTree() &&
                card.GetMeta("native_value").AsString() == frame.Choices[i].Value &&
                card.Disabled == (frame.Choices[i].Value is "53" or "99")).All(valid => valid);
        internal bool W1TripAvailable => _tripKey.Visible;
        internal StyleBox W1TopStyle => _topPanel.GetThemeStylebox("panel");
        internal TextureRect W1Sky => _sky;
        internal Button W1QuickMotion => _quickMotion;
        internal Button W1Settings => _settingsKey;
        internal Button W1Sound => _audioKey;
        internal Button W1Reveal => _revealText;
        internal bool W1Still => _still;
        internal string W1Theme => BetaThemes[_themeIndex].Id;
        internal Color W1Paper => new(BetaThemes[_themeIndex].ScrimRgb);
        internal Button W1ThemeKey(string id) => _quickSettings.GetChildren().OfType<Button>()
            .Single(b => b.Name.ToString() == id);
        internal Button W1ProfileEntry(bool player) => player ? _playerKey : _actorKey;
        internal bool W1ProfileMatches(RegionPerson person, bool player) => BetaProfileVisible &&
            _profileName.IsVisibleInTree() && _profileName.Text.Length > 0 &&
            (player ? _profilePerson is null && _questKey.IsVisibleInTree() &&
                person.Index == NativeStatus.ReadNumber(_frame, "master") :
                _profilePerson?.Id == person.Id && _profileName.Text == person.Name && !_questKey.IsVisibleInTree());
        internal Button W1InspectProfile => _actorMenu.GetChildren().OfType<Button>().Single(b => b.Text == "查看档案");
        internal bool W1ActorMenu => _actorMenu.IsVisibleInTree() && _actorMenuName.Text == "Gardener" &&
            _sceneNames.Any(slot => ReferenceEquals(slot.Person, _inspected));
        internal Button? W1PortraitArrow => _portraitRows.Values.FirstOrDefault(row =>
            row.Number == "1" && row.Next.IsVisibleInTree() && !row.Next.Disabled)?.Next;
        internal bool W1PortraitHeld => _portraitPress != null;
        internal Button W1ActorRow() => _sceneList.GetChildren().OfType<Button>()
            .Single(row => row.IsVisibleInTree() && !row.Disabled && row.Text.Contains("Gardener", StringComparison.Ordinal));
        internal string W1CurrentMessage => _noticeBody.Text.Split("之前的消息", StringSplitOptions.None)[0];
        internal string W1VisibleText => string.Join("\n", new[] { Passage, _noticeBody, _systemBody, _rolePromptBody }
            .Where(label => label.IsVisibleInTree()).Select(label => label.Text));

        internal string W1ActiveGroup => _group;
        internal Button W1Category(string name) => _categories.Single(tab => tab.Text == name);
        internal string W1CategoryTrace => $"moveNow={MovementEntry()?.Value} bound={_moveEntry?.Value} " +
            $"partner={_partner?.Name} ready={_owner.ScrollReady()} focused={GetWindow().HasFocus()} " +
            $"training={_training} groups={string.Join(",", _options.Select(o => o.Choice.Value + "/" + o.Group))}";
        internal string W1ActiveCategory => _group;

        internal Button? W1Directory => PaperMenu && !_directoryView.Visible ? _directory : null;

        internal Button? W1Control(NativeFrame frame, string value)
        {
            if (!ReferenceEquals(_frame, frame) || frame.Choices.Count(c => c.Value == value) != 1) return null;
            var choice = frame.Choices.Single(c => c.Value == value);
            if (ReferenceEquals(_moveEntry, choice) && _moveTab.IsVisibleInTree() && !_moveTab.Disabled)
                return _moveTab;
            int index = frame.Choices.IndexOf(choice);
            var keys = frame.TimeoutMs > 0 ? _rows.Concat(_catalogue) :
                FindChildren("*", "Button", true, false).OfType<Button>();
            return keys.SingleOrDefault(key =>
                key.IsVisibleInTree() && !key.IsQueuedForDeletion() && !key.Disabled &&
                key.HasMeta("native_index") && key.GetMeta("native_index").AsInt32() == index &&
                key.HasMeta("native_value") && key.GetMeta("native_value").AsString() == value);
        }
    }

    private ScrollView W1Scroll => _scroll ?? throw new InvalidOperationException("The modern scroll was not mounted.");
    private Label W1Notice => W1Scroll.FindChild("ScrollWorldNotice", true, false) as Label
        ?? throw new InvalidOperationException("Missing scroll world notice.");

    private bool W1Reading => _worldPage == WorldPage.Reading && W1Scroll.IsVisibleInTree() &&
        !_worldShell.IsVisibleInTree() && _shown is not null && ReferenceEquals(_shown, _boundScroll);

    private bool W1ScrollFocus => GetViewport().GuiGetFocusOwner() is { } focus &&
        focus.IsVisibleInTree() && (focus == W1Scroll || W1Scroll.IsAncestorOf(focus));

    private void W1Key(Key key)
    {
        foreach (bool held in new[] { true, false })
        {
            using var input = new InputEventKey { Keycode = key, Pressed = held };
            GetWindow().PushInput(input, true);
        }
    }

    private bool W1InView(Control control)
    {
        if (!control.IsVisibleInTree() || !control.Size.IsFinite() || control.Size.X <= 0 || control.Size.Y <= 0)
            return false;
        var bounds = control.GetGlobalRect();
        if (!GetViewportRect().Grow(1).Encloses(bounds)) return false;
        for (var parent = control.GetParentControl(); parent is not null; parent = parent.GetParentControl())
            if ((parent.ClipContents || parent is ScrollContainer) && !parent.GetGlobalRect().Grow(1).Encloses(bounds))
                return false;
        return true;
    }

    private void EnsureW1Reading()
    {
        var before = NextBridge.Latest!;
        if (before.TimeoutMs <= 0) AssertModernTree();
        if (MapNavigationOpen)
        {
            W1Key(Key.Escape);
            AssertNative(!MapNavigationOpen && NextBridge.Latest?.DecisionId == before.DecisionId &&
                NextBridge.Latest?.Receipt == before.Receipt, "Escape from the location picker consumed an input.");
        }
        AssertNative(W1Reading, $"Expected the visible scroll at {before.FunctionName} #{before.RequestId}.");
    }

    private void OpenW1Atlas()
    {
        EnsureW1Reading();
        GoToWorld(WorldPage.Atlas, true);
        AssertNative(_worldPage == WorldPage.Atlas && _worldShell.IsVisibleInTree() &&
            !W1Scroll.IsVisibleInTree(), "Opening exploration did not transfer input away from the scroll.");
    }

    // Ask the real command proxy to reject expired credentials. Reaching the
    // transport delegate is a failure even if the transport itself would refuse.
    private bool W1Refuses(PresentationWaitKey expired, string value)
    {
        var before = NextBridge.Latest!;
        bool reached = false;
        bool sent = _commands.TryDispatch(expired, value, _ => reached = true);
        return !sent && !reached && expired.Decision is { } decision && !NativeDecision.Allows(before, decision, value) &&
            NextBridge.Latest?.DecisionId == before.DecisionId &&
            NextBridge.Latest?.Receipt == before.Receipt;
    }

    // These values are authored as non-advertised CASE branches in world_movement.py.
    // The duplicate 99 exercises the actual VM's denial via typed input only.
    private void W1FixtureInput(string value)
    {
        var shown = _shown!;
        AssertNative(shown.Region?.ProfileId == "original-neutral-W1" &&
            (shown.FunctionName == "MENU" && value is "605" or "606" or "607" or "608" or "609" or "610" or "611" ||
             shown.FunctionName == "COM400" && value == "99" && shown.Region.Candidates.Count(c =>
                 c.Kind == "exit" && c.Value == value && !c.Unambiguous) == 2),
            "Unexpected W1 fixture input.");
        // Advance the VM while the atlas still shows a renamed or withdrawn link.
        bool queued = value is "609" or "610" && _worldPage == WorldPage.Atlas
            ? QueuePlayerChoice(shown, value) : W1Reading && ScrollReady() && Submit(shown, value);
        AssertNative(queued, $"Proxy refused authored W1 case {value} at {shown.FunctionName}, request={shown.RequestId} live={NextBridge.Latest?.RequestId} bound={_boundScroll?.RequestId} visible={W1Reading} ready={ScrollReady()} overlay={_overlays.Top} remaining={NextBridge.RemainingMs(shown)}.");
    }

    private Button W1BoundButton(NativeFrame wait, string value)
    {
        AssertNative(W1Reading && _boundScroll!.SameInput(wait) && ScrollReady(),
            $"The visible scroll is not bound to {wait.FunctionName} #{wait.RequestId}.");
        return W1Scroll.W1Control(_boundScroll!, value) ?? throw new InvalidOperationException(
            $"No unique enabled scroll control for {value} at {wait.FunctionName} #{wait.RequestId}.");
    }

    private void AssertW1Encounter(NativeFrame map, NativeFrame encounter)
    {
        EnsureW1Reading();
        AssertNative(encounter.SessionId == map.SessionId && encounter.Region?.Current?.Room == 53 &&
            encounter.Region?.Movement is { Progress: "in-progress", Destination: 22 },
            "Departure predicted arrival or changed the session.");
        AssertNative(W1Refuses(KeyOf(map), "22"), "The previous map decision accepted a duplicate departure.");
        AssertNative(encounter.DecisionId is { } decision &&
            NativeDecision.Allows(encounter, decision, "1") && NativeDecision.Allows(encounter, decision, "2") &&
            NextBridge.Matches(encounter.SessionId, encounter.RequestId, encounter.Revision),
            "The real encounter did not expose its current Continue and Stop choices.");
        W1BoundButton(encounter, "1");
        W1BoundButton(encounter, "2");
    }

    private async Task PressW1BoundChoiceAsync(NativeFrame wait, string value)
    {
        EnsureW1Reading();
        if (W1Scroll.W1Control(_boundScroll!, value) is null && W1Scroll.W1Directory is { } directory)
        {
            PressW1Button(directory);
            await WaitForLayout(2);
        }
        var button = W1BoundButton(wait, value);
        button.GrabFocus();
        for (var parent = button.GetParentControl(); parent is not null; parent = parent.GetParentControl())
            if (parent is ScrollContainer scroll) scroll.EnsureControlVisible(button);
        // A timed selection is already anchored to a fresh redraw. Never wait
        // across it, repeat an attempted submission or switch to typed input.
        if (wait.TimeoutMs <= 0) await WaitForLayout(2);
        AssertNative(button.HasFocus() && W1InView(button) &&
            ReferenceEquals(W1BoundButton(wait, value), button) && NextBridge.Latest?.SameInput(wait) == true,
            $"Choice {value} was clipped, stale or unbound at {wait.FunctionName}: {button.GetGlobalRect()}.");
        PressW1Button(button);
        if (_confirm.Visible)
        {
            await WaitForLayout(2);
            var confirm = W1Button("ConfirmAction");
            AssertNative(W1InView(confirm) && NextBridge.Latest?.SameInput(wait) == true,
                "Confirmation changed the wait or had no visible confirm action.");
            PressW1Button(confirm);
        }
        AssertNative(_submittedRevision == wait.Revision || NextBridge.Latest?.RequestId != wait.RequestId,
            $"Visible choice {value} did not submit through the scroll at {wait.FunctionName}.");
    }

    private async Task AdvanceW1ReadingAsync(NativeFrame wait)
    {
        EnsureW1Reading();
        var scroll = W1Scroll;
        AssertNative(wait.InputType is "EnterKey" or "AnyKey" && wait.Choices.IsEmpty &&
            _boundScroll!.SameInput(wait) && !scroll.Menu && ScrollReady(),
            "The prose wait was not bound to the scroll.");
        if (scroll.BetaBlocked) W1Key(Key.Escape);
        if (scroll.Passage.VisibleCharacters >= 0) PressW1Button(scroll.W1Reveal);
        await WaitForLayout(2);
        var bar = scroll.Passage.GetVScrollBar();
        if (bar.Visible) bar.Value = bar.MaxValue;
        scroll.GrabFocus();
        AssertNative(!scroll.BetaBlocked && scroll.HasFocus() && NextBridge.Latest?.SameInput(wait) == true,
            "Reading the passage changed the wait or left another input owner.");
        W1Key(Key.Enter);
        AssertNative(_submittedRevision == wait.Revision || NextBridge.Latest?.RequestId != wait.RequestId,
            "Enter on the current scroll did not advance its exact wait.");
    }

    private void LeaveW1WorldForReading()
    {
        var before = NextBridge.Latest!;
        if (_worldPage == WorldPage.People) BackFromWorld();
        if (_worldPage == WorldPage.Atlas) BackFromWorld();
        EnsureW1Reading();
        AssertNative(NextBridge.Latest?.SessionId == before.SessionId &&
            NextBridge.Latest?.DecisionId == before.DecisionId && NextBridge.Latest?.Receipt == before.Receipt,
            "Returning to the scroll consumed a choice.");
    }

    private void ReturnW1ToPeople(NativeFrame wait)
    {
        if (_worldPage != WorldPage.People)
        {
            ReturnW1ToAtlas(wait);
            PressW1Button(_worldPeople);
        }
        AssertNative(_worldPage == WorldPage.People && _worldRoster?.IsVisibleInTree() == true &&
            !W1Scroll.IsVisibleInTree() && NextBridge.Latest?.SessionId == wait.SessionId &&
            NextBridge.Latest?.RequestId == wait.RequestId && NextBridge.Latest?.Receipt == wait.Receipt,
            "Reopening people changed the native wait.");
    }

    private void ReturnW1ToAtlas(NativeFrame wait)
    {
        if (_worldPage == WorldPage.Reading) OpenW1Atlas();
        AssertNative(_worldPage == WorldPage.Atlas && _worldAtlas?.IsVisibleInTree() == true &&
            !W1Scroll.IsVisibleInTree() && NextBridge.Latest?.SessionId == wait.SessionId &&
            NextBridge.Latest?.RequestId == wait.RequestId && NextBridge.Latest?.Receipt == wait.Receipt,
            "Opening the atlas did not preserve the native wait.");
    }

    private async Task TestW1EncounterRouteAsync(NativeFrame encounter)
    {
        var original = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            AssertNative(W1Notice.Text.Contains("出发：Lantern room", StringComparison.Ordinal) &&
                W1Notice.Text.Contains("拟到：Riverside", StringComparison.Ordinal) &&
                (W1DenseAtlas
                    ? W1Notice.Text.Contains("已选路线：沿河绕行，经过芦苇浅滩", StringComparison.Ordinal)
                    : !W1Notice.Text.Contains("已选路线：Riverside", StringComparison.Ordinal)) &&
                W1Notice.Text.Contains("尚未确认到达", StringComparison.Ordinal) &&
                W1Scroll.W1Location.Text == "Lantern room" &&
                NextBridge.Latest?.RequestId == encounter.RequestId && NextBridge.Latest?.Receipt == encounter.Receipt,
                $"The encounter lost source-bound route context or native input at {size}.");
            AssertNative(W1Reading && W1InView(W1Notice) && W1InView(W1Scroll.W1Location) &&
                W1InView(W1BoundButton(encounter, "1")) && W1InView(W1BoundButton(encounter, "2")) &&
                !W1Notice.GetGlobalRect().Intersects(W1BoundButton(encounter, "1").GetGlobalRect()) &&
                !W1Notice.GetGlobalRect().Intersects(W1BoundButton(encounter, "2").GetGlobalRect()),
                $"The scroll obscured the route context or a bound encounter action at {size}.");
        }
        GetWindow().Size = original;
        await WaitForLayout(4);
        var resume = W1BoundButton(encounter, "1");
        TestActionInterruption(resume, encounter, "journey side");
        var list = resume.GetParent<Control>();
        var port = list.GetParent<ScrollContainer>();
        var previousSize = list.CustomMinimumSize;
        var originalProxy = _commands;
        int attempts = 0;
        _commands = new HostCommandProxy(() => { ++attempts; return null; });
        try
        {
            list.CustomMinimumSize = new Vector2(0, port.Size.Y + 180);
            await WaitForLayout(3);
            resume.GrabFocus();
            port.ScrollVertical = 160;
            await WaitForLayout(3);
            AssertNative(resume.HasFocus() && !ChoiceVisibility.Readable(port, resume), "Expected a clipped journey action");
            W1Key(Key.Enter);
            await WaitForLayout(3);
            AssertNative(attempts == 0 && ChoiceVisibility.Readable(port, resume), "Hidden journey action submitted");
            W1Key(Key.Enter);
            AssertNative(attempts == 1 && NextBridge.Latest?.SameInput(encounter) == true &&
                NextBridge.Latest.Receipt == encounter.Receipt, "Revealed journey action did not dispatch once");
        }
        finally
        {
            _commands = originalProxy;
            list.CustomMinimumSize = previousSize;
            port.ScrollVertical = 0;
        }
        await WaitForLayout(3);
        GD.Print("ERATW_W1_ENCOUNTER_ROUTE:PASS origin=true intendedNotArrived=true actualInputSurface=true twoSizes=true separateSource=true");
    }

    private async Task<NativeFrame> TestW1ArrivalContextAsync(NativeFrame arrival)
    {
        LeaveW1WorldForReading();
        await PressW1BoundChoiceAsync(_shown!, "602");
        var across = await WaitFor(f => f.SessionId == arrival.SessionId &&
            f.FunctionName == "MENU" && f.RequestId >= 0 && f.Region?.Current?.Area == 1);
        await WaitForPresentationAsync(across);
        var acrossArt = await RequireW1BackdropAsync(across, 320);
        ReturnW1ToAtlas(across);
        AssertNative(across.Region?.Movement is { Progress: "arrived", After.Position.Area: 0 } prior &&
            prior.RequestId == arrival.Region?.Movement?.RequestId && across.Region.Current?.Room == 22 &&
            _worldAtlas?.IsVisibleInTree() == true && !_worldStatus.Text.Contains("已确认到达", StringComparison.Ordinal) &&
            !_backdropArrival && _backdropRevealStart == 0,
            "A stale arrival was applied to an authored area switch with the same room number.");
        RequireW1SharedBackdrop("AtlasSceneImage", acrossArt);
        LeaveW1WorldForReading();
        await PressW1BoundChoiceAsync(_shown!, "603");
        var back = await WaitFor(f => f.SessionId == arrival.SessionId &&
            f.FunctionName == "MENU" && f.RequestId >= 0 && f.Region?.Current?.Area == 0);
        await WaitForPresentationAsync(back);
        await RequireW1BackdropAsync(back, 256);
        ReturnW1ToAtlas(back);
        AssertNative(back.Region?.Movement?.RequestId == arrival.Region?.Movement?.RequestId &&
            !_backdropArrival && _backdropRevealStart == 0 && _worldAtlas?.IsVisibleInTree() == true &&
            NextBridge.Latest?.RequestId == back.RequestId && NextBridge.Latest?.Receipt == back.Receipt,
            "Returning to the original backdrop replayed an already presented arrival or changed input.");
        GD.Print("ERATW_W1_ARRIVAL_CONTEXT:PASS sameRoomOtherArea=true otherArtImmediate=true noReplay=true sameVM=true");
        return back;
    }

    private async Task TestW1AtlasContextAsync(Guid session)
    {
        W1FixtureInput("605"); // Original dense-atlas clock repro.
        var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.TimeoutMs == 900 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        OpenW1Atlas();
        var atlas = _worldAtlas;
        var zoom = W1Button("AtlasFocus");
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        var row = W1Button($"List_native_{route.ChoiceIndex}");
        var originalStyle = row.GetThemeStylebox("normal");
        var other = map.Region.Candidates.FirstOrDefault(c => c.Value == "23");
        var neighbor = other is null ? null : W1Button($"List_native_{other.ChoiceIndex}");
        var neighborStyle = neighbor?.GetThemeStylebox("normal");
        PressW1Button(zoom);
        PressW1Button(row);
        AssertNative(!ReferenceEquals(originalStyle, row.GetThemeStylebox("normal")) &&
            (neighbor is null || ReferenceEquals(row.GetThemeStylebox("hover"), neighbor.GetThemeStylebox("hover"))),
            "Inspecting a route lost the shared atlas skin or failed to highlight the row.");
        AssertNative(_depart.IsVisibleInTree() && !_depart.Disabled && row.HasFocus() && zoom.ButtonPressed,
            "The original map did not start with an inspected route and nearby view.");
        long? initialTime = map.Region.Current?.Time;
        SendShortcut(Key.Enter, true);
        var tick = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Current?.Time == initialTime + 1);
        await WaitForPresentationAsync(tick);
        var status = FindChild("AtlasCurrentContext", true, false) as Label;
        AssertNative(tick.DecisionId != map.DecisionId && tick.Region!.Current!.Room == map.Region.Current?.Room &&
            W1Refuses(KeyOf(map), route.Value) && !_depart.IsVisibleInTree() && _exitIntent is null &&
            _worldAtlas?.Selection is null,
            "The changed native clock should invalidate the queued-capable exit, not move or replay it.");
        AssertNative(ReferenceEquals(originalStyle, row.GetThemeStylebox("normal")) &&
            ReferenceEquals(neighborStyle, neighbor?.GetThemeStylebox("normal")),
            "Refreshing the clock lost the original route border or restyled another exit.");
        AssertNative(ReferenceEquals(atlas, _worldAtlas) && zoom.ButtonPressed && row.HasFocus() &&
            status is not null && status.Text.Contains($"时刻读数 {initialTime + 1}", StringComparison.Ordinal),
            "Native time refresh rebuilt the map and lost view or focus instead of updating the header.");
        SendShortcut(Key.Enter, false);
        AssertNative(_worldAtlas is { Selection: null } && _exitIntent == null && !_depart.IsVisibleInTree() &&
            row.HasFocus() && NextBridge.Latest?.Receipt == tick.Receipt,
            "Releasing Enter after a clock change reselected an expired route");
        PressW1Button(row);
        AssertNative(_worldAtlas is { Selection: not null } && _exitIntent != null && _depart.IsVisibleInTree() &&
            NextBridge.Latest?.Receipt == tick.Receipt, "New inspection did not select the refreshed route");

        LeaveW1WorldForReading();
        await WaitForFreshW1TimedMapAsync(tick);
        await PressW1BoundChoiceAsync(_shown!, "100");
        var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" && f.RequestId >= 0);
        await WaitForPresentationAsync(back);
        AssertNative(W1Scroll.W1TripAvailable, "Returning from COM400 lost the trip shortcut");
        ReturnW1ToAtlas(back);
        PressW1Button(_worldBack);
        GD.Print("ERATW_W1_ATLAS_CONTEXT:PASS nativeClock=true stayedInPlace=true viewPreserved=true focusPreserved=true oldChoiceCleared=true");
    }

    private async Task TestW1WithdrawnAtlasFocusAsync(Guid session)
    {
        var oldSize = GetWindow().Size;
        foreach (var (size, target) in new[] {
            (new Vector2I(720, 600), "row"), (new Vector2I(1280, 720), "depart"),
            (new Vector2I(720, 600), "cancel") })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            W1FixtureInput("607");
            var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
                f.TimeoutMs == 900 && f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
            await WaitForPresentationAsync(map);
            OpenW1Atlas();
            var atlas = _worldAtlas;
            var candidate = map.Region!.Candidates.Single(c => c.Value == "22");
            var focusRow = W1Button($"List_native_{candidate.ChoiceIndex}");
            PressW1Button(focusRow);
            AssertNative(focusRow.HasFocus() && _depart.IsVisibleInTree() && !_depart.Disabled,
                "The original withdrawal test did not start with an inspected and focused route.");

            var held = target switch { "depart" => _depart, "cancel" => _cancelDeparture, _ => focusRow };
            held.GrabFocus();
            AssertNative(held.HasFocus(), $"Could not focus {target} before withdrawal.");
            var refreshed = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
                f.RequestId > map.RequestId && f.Region is { } region && region.Candidates.All(c => c.Value != "22"));
            await WaitForPresentationAsync(refreshed);
            AssertNative(!ReferenceEquals(atlas, _worldAtlas) && _worldPage == WorldPage.Atlas &&
                _worldAtlas?.IsVisibleInTree() == true && refreshed.DecisionId != map.DecisionId &&
                refreshed.Region!.Current!.Room == map.Region.Current?.Room &&
                refreshed.Region.Current.Time == map.Region.Current?.Time + 1 &&
                refreshed.Receipt == map.Receipt && _exitIntent is null &&
                _worldAtlas?.Selection is null && !_depart.IsVisibleInTree(),
                "The original withdrawal must refresh the map without moving, selecting, or consuming an action.");
            AssertNative(GetWindow().Size == size && _worldHeading.HasFocus(),
                $"A withdrawn atlas {target} left no safe keyboard return at {size}.");

            LeaveW1WorldForReading();
            await WaitForFreshW1TimedMapAsync(refreshed);
            await PressW1BoundChoiceAsync(_shown!, "100");
            var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" &&
                f.RequestId > refreshed.RequestId);
            await WaitForPresentationAsync(back);
            ReturnW1ToAtlas(back);
            PressW1Button(_worldBack);
        }
        GetWindow().Size = oldSize;
        GD.Print("ERATW_W1_ATLAS_WITHDRAW_FOCUS:PASS nativeWithdrawal=true safeHeading=true twoSizes=true noAction=true");
    }

    private async Task TestW1ExpiredExitAsync(Guid session)
    {
        await PressW1BoundChoiceAsync(_shown!, "400");
        var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        AssertNative(!_routesButton.Visible && !_routesDialog.Visible && _routeList.GetChildCount() == 0,
            "The hidden shortcut dialog retained duplicate COM400 actions.");
        OpenW1Atlas();
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        PressW1Button(W1Button($"List_native_{route.ChoiceIndex}"));
        var selected = _exitIntent ?? throw new InvalidOperationException("Missing route inspection.");
        AssertNative(_worldAtlas?.Selection != null, "Departure did not highlight the inspected route");
        void AssertCleared()
        {
            AssertNative(_worldAtlas is { Selection: null } atlas &&
                UiControl<Label>(atlas, "ExitDetail").Text.Contains("选择路线") &&
                !_depart.Visible && !_cancelDeparture.Visible && _exitIntent == null,
                "Submitted departure retained a route highlight or controls");
        }
        int attempts = 0;
        var original = _commands;
        _commands = new HostCommandProxy(() => { ++attempts; return null; });
        NativeFrame ready;
        try
        {
            await WaitForLayout();
            foreach (var button in new[] { _depart, _cancelDeparture })
            {
                var center = button.GetGlobalRect().GetCenter();
                ReadingPointer(center, true);
                AssertNative(_routePress?.Button == button, "Route button missed pointer down.");
                foreach (var point in new[] { Vector2.Zero, center })
                {
                    using var drag = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                        ButtonMask = MouseButtonMask.Left, Relative = point == center ? -center : center };
                    GetViewport().PushInput(drag, true);
                }
                ReadingPointer(center, false);
                ReadingPointer(center, true);
                InterruptGesture();
                ReadingPointer(center, false);
                AssertNative(attempts == 0 && _exitIntent?.Candidate == route && _routePress is null,
                    "A cancelled gesture submitted or cleared the route.");
            }
            PressW1Button(_depart);
            ready = await WaitForFreshW1TimedMapAsync(map);
            AssertNative(attempts == 1 && _exitIntent is { Rejected: true } &&
                _depart.HasFocus() && !_depart.Disabled && _depart.Text.Contains("未送达") &&
                _worldSubmission is null && ready.Receipt == map.Receipt,
                "A rejected departure lost focus, dropped the route or retried without confirmation.");
        }
        finally { _commands = original; }
        AssertNative(MatchesExit(selected, ready) && !MatchesExit(selected, ready with {
            ContentEpoch = ready.ContentEpoch + 1 }) && !MatchesExit(selected, ready with {
            LoadEpoch = ready.LoadEpoch + 1 }) && !MatchesExit(selected, ready with {
            RequestId = selected.Wait.Request }) && !MatchesExit(selected, ready with {
            Revision = selected.Wait.Revision }), "Route binding accepted a partial or cross-epoch refresh.");
        // Replay the actual earlier display state while the owner already holds
        // its next timed request. Only the latter can enter the real mailbox.
        var bound = _shown;
        Guid intent;
        try
        {
            _shown = map;
            _exitIntent = selected;
            intent = EmueraThread.instance.AssertNextObservedChoiceStales(() =>
                PressW1Button(W1Button("ConfirmWorldExit")));
        }
        finally { _shown = bound; }
        AssertCleared();
        var refused = await WaitFor(f => f.Receipt?.IntentId == intent);
        await WaitForPresentationAsync(refused);
        AssertNative(refused.Receipt is { Outcome: "stale-before-consumption", Value: "22" } &&
            refused.Region?.Current == map.Region.Current && refused.Region?.Movement?.Progress != "in-progress",
            "An actual stale native exit changed location or began movement.");
        AssertNative(_worldPage == WorldPage.Atlas && _worldStatus.IsVisibleInTree() &&
            _worldStatus.Text.Contains("出发未受理", StringComparison.Ordinal),
            "The current player surface did not explain the refused departure.");
        AssertCleared();
        var refreshed = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId != refused.RequestId && f.Receipt?.IntentId == intent);
        await WaitForPresentationAsync(refreshed);
        AssertNative(_worldPage == WorldPage.Atlas && _worldStatus.IsVisibleInTree() &&
            _worldStatus.Text.Contains("出发未受理", StringComparison.Ordinal) &&
            refreshed.Receipt?.IntentId == intent && refreshed.Region?.Current == refused.Region?.Current,
            "A timed redraw erased the refusal or retried the route.");
        AssertCleared();
        PressW1Button(_worldPeople);
        PressW1Button(_worldBack);
        AssertNative(_worldPage == WorldPage.Atlas && _worldPeople.HasFocus() &&
            _worldStatus.Text.Contains("出发未受理", StringComparison.Ordinal) &&
            NextBridge.Latest?.Receipt?.IntentId == intent, "Atlas return lost the stale departure receipt.");
        AssertCleared();

        LeaveW1WorldForReading();
        var backWait = await WaitForFreshW1TimedMapAsync(refreshed);
        await PressW1BoundChoiceAsync(backWait, "100");
        var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" &&
            f.RequestId >= 0 && f.Receipt is { Value: "100", Outcome: "handled" });
        await WaitForPresentationAsync(back);
        AssertNative(!W1Notice.Text.Contains("出发未开始", StringComparison.Ordinal),
            "An unrelated native choice carried a stale exit message.");
        ReturnW1ToAtlas(back);
        PressW1Button(W1Button("WorldBack"));
        Godot.GD.Print("ERATW_W1_EXPIRED_EXIT:PASS realReceipt=true noMove=true redrawStable=true explicitBack=true");
    }

    private void TestPendingTimedScroll(Button key, NativeFrame wait)
    {
        // Reproduce the wheel/Enter race in a single input frame: the range
        // already moved, while the last drawn button still looks clickable.
        var port = key.GetParent<Control>().GetParent<ScrollContainer>();
        var bar = port.GetVScrollBar();
        var maximum = bar.MaxValue;
        int offset = port.ScrollVertical;
        var original = _commands;
        int attempts = 0;
        _commands = new HostCommandProxy(() => { ++attempts; return null; });
        try
        {
            key.GrabFocus();
            int top = Mathf.RoundToInt(key.Position.Y);
            bar.MaxValue = Math.Max(maximum, top + 16 + bar.Page);
            port.ScrollVertical = top + 8;
            AssertNative(key.HasFocus() && !ChoiceVisibility.Readable(port, key) &&
                port.GetGlobalRect().HasPoint(key.GetGlobalRect().GetCenter()), "Expected pending COM400 clipping");
            W1Key(Key.Enter);
            AssertNative(attempts == 0 && port.ScrollVertical == top && NextBridge.Latest?.Receipt == wait.Receipt,
                $"Pending COM400 scroll dispatched or failed to reveal: attempts={attempts}, offset={port.ScrollVertical}/{top}");
        }
        finally
        {
            _commands = original;
            bar.MaxValue = maximum;
            port.ScrollVertical = offset;
        }
    }

    // Scope: successful scripted inputs in this original timed fixture.
    // A request merely different from the map-opening request can already
    // be about to expire once navigation and resizing have finished.
    private async Task<NativeFrame> WaitForFreshW1TimedMapAsync(NativeFrame opened)
    {
        long scan = _traceProjection ? Stopwatch.GetTimestamp() : 0;
        if (_checkTravelTree == null) AssertModernTree();
        else _checkTravelTree();
        if (_traceProjection)
            GD.Print(FormattableString.Invariant($"ERATW_W1_TREE_TIMING revision={_shown?.Revision} scan={Stopwatch.GetElapsedTime(scan).TotalMilliseconds:F2}"));
        var anchor = NextBridge.Latest;
        if (anchor is not { Ended: false, Error: null, FunctionName: "COM400", TimeoutMs: > 0 } ||
            !KeyOf(opened).SameDecision(KeyOf(anchor)))
            throw new InvalidOperationException("A timed map action needs the original displayed decision.");
        var key = KeyOf(anchor);
        var ready = await WaitFor(f => f is { Ended: false, FunctionName: "COM400", TimeoutMs: > 0 } &&
            f.RequestId > anchor.RequestId && f.Revision > anchor.Revision && key.SameDecision(KeyOf(f)) &&
            _shown is { } shown && shown.SameInput(f) && CurrentCommandWait() == KeyOf(f) &&
            (Exploring || W1Reading && (!MapNavigationOpen || ReferenceEquals(_mapFrame, shown))) &&
            _playerCanSubmit && NextBridge.CanSubmitPlayer(f) &&
            TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
        return ready;
    }

    private async Task CheckPortraitScrollAsync(NativeFrame frame)
    {
        var root = System.IO.Path.GetDirectoryName(_gameRoot)! + System.IO.Path.DirectorySeparatorChar;
        AssertNative(_mediaPreferencePath is { } path && path.StartsWith(root, StringComparison.Ordinal) &&
            !System.IO.File.Exists(path), "Expected an empty disposable portrait preference.");
        await UiWait(() => W1Scroll.W1PortraitArrow != null, "Portrait variants did not become ready.", 8);
        var arrow = W1Scroll.W1PortraitArrow!;
        var port = arrow.GetParent<Control>().GetParent<ScrollContainer>();
        var bar = port.GetVScrollBar();
        double maximum = bar.MaxValue;
        int offset = port.ScrollVertical, top = Mathf.RoundToInt(arrow.Position.Y);
        arrow.GrabFocus();
        await WaitForLayout();
        try
        {
            bar.MaxValue = Math.Max(maximum, top + 16 + bar.Page);
            foreach (bool returnBeforeRelease in new[] { false, true })
            {
                SendShortcut(Key.Right, true);
                AssertNative(W1Scroll.W1PortraitHeld, "The visible portrait arrow did not arm.");
                port.ScrollVertical = top + 8;
                AssertNative(!ChoiceVisibility.Readable(port, arrow), "Expected a pending clipped portrait.");
                if (returnBeforeRelease) port.ScrollVertical = offset;
                SendShortcut(Key.Right, false);
                AssertNative(!W1Scroll.W1PortraitHeld && !System.IO.File.Exists(_mediaPreferencePath) &&
                    !_mediaPreferences.ContainsKey("actor:1"), "A scrolled portrait press saved a preference.");
                port.ScrollVertical = offset;
            }
        }
        finally { bar.MaxValue = maximum; port.ScrollVertical = offset; }
        await WaitForLayout();
        TapShortcut(Key.Right);
        AssertNative(_mediaPreferences.GetValueOrDefault("actor:1") == _mediaPeople["1"].Variants[1].File &&
            System.IO.File.Exists(_mediaPreferencePath) && NextBridge.Latest?.SameInput(frame) == true &&
            NextBridge.Latest?.Receipt == frame.Receipt, "Visible portrait change did not persist independently.");
        GD.Print("ERATW_W1_PORTRAIT_INPUT:PASS clipped=true returned=true visible=true sameWait=true");
    }

    private async Task TestW1VisibleNamesakesAsync(Guid session)
    {
        W1FixtureInput("608");
        var shared = await WaitFor(f => f.SessionId == session && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.Region is { } region && region.People.Count(p => p.Name == "Gardener") == 2);
        await WaitForPresentationAsync(shared);
        var baseSize = GetWindow().Size;
        GetWindow().Size = new Vector2I(1280, 720);
        await WaitForLayout(6);
        EnsureW1Reading();
        if (OS.GetCmdlineUserArgs().Contains("--next-w1-portrait-controls")) await CheckPortraitScrollAsync(shared);
        var master = NativeStatus.ReadNumber(shared, "master");
        var namesakes = shared.Region!.People.Where(p => p.Name == "Gardener").ToArray();
        AssertNative(namesakes.Length == 2 && namesakes.Count(p => p.Index == master) == 1,
            "The scroll roster test requires both the player and the other Gardener.");
        foreach (var person in namesakes)
        {
            bool player = person.Index == master;
            if (!player)
            {
                var actor = W1Scroll.W1ActorRow();
                AssertNative(W1InView(actor), "The other Gardener has no visible focus action.");
                PressW1Button(actor);
                await WaitForLayout(2);
            }
            var entry = W1Scroll.W1ProfileEntry(player);
            AssertNative(W1InView(entry), "The player and focused actor must each have a visible HUD entry.");
            PressW1Button(entry);
            await WaitForLayout(3);
            AssertNative(W1Scroll.W1ProfileMatches(person, player) && NextBridge.Latest?.SameInput(shared) == true,
                "The HUD opened the wrong namesake profile or consumed an input.");
            W1Key(Key.Escape);
            await WaitForLayout(2);
            AssertNative(!W1Scroll.BetaProfileVisible && entry.HasFocus() && W1Reading &&
                NextBridge.Latest?.SameInput(shared) == true && NextBridge.Latest.Receipt == shared.Receipt,
                "Returning from a profile lost focus or changed the waiting input.");
        }
        GetWindow().Size = baseSize;
        await WaitForLayout(4);
        GD.Print("ERATW_HUD_ROSTER:PASS namesakes=2 return=1 sameWait=true");
        OpenW1Atlas();
        var preview = FindChild("AtlasPeopleEntries", true, false);
        var entries = preview?.GetChildren().OfType<Button>().ToArray() ?? [];
        AssertNative(entries.Length == 2 && entries.All(e => e.IsVisibleInTree()) &&
            entries[0].AccessibilityName != entries[1].AccessibilityName,
            "ATLAS_PERSON_DETAIL_MISSING: two observed namesakes need distinct direct-focus controls.");
        var atlasSize = GetWindow().Size;
        var nativeTarget = shared.Region!.People.SingleOrDefault(p => p.IsTarget)?.Id;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            var visited = new HashSet<string>();
            foreach (var entry in entries)
            {
                int atlasScroll = _worldScroll.ScrollVertical;
                PressW1Button(entry);
                var person = _worldRoster?.InspectedId;
                AssertNative(_worldPage == WorldPage.People && person is not null && visited.Add(person) &&
                    _worldRoster!.Entry(person).HasFocus() && entry.AccessibilityName == "查看 " + _worldRoster.InspectedName &&
                    NextBridge.Latest is { } after && after.SessionId == shared.SessionId &&
                    after.RequestId == shared.RequestId && after.Receipt == shared.Receipt &&
                    after.Region?.People.SingleOrDefault(p => p.IsTarget)?.Id == nativeTarget,
                    "Map person shortcut did not open the matching read-only dossier.");
                PressW1Button(W1Button("WorldBack"));
                await WaitForLayout(4);
                AssertNative(_worldPage == WorldPage.Atlas && entry.HasFocus() &&
                    _worldScroll.ScrollVertical == atlasScroll && NextBridge.Latest?.Receipt == shared.Receipt,
                    "Map person shortcut did not restore its atlas focus and scroll.");
            }
        }
        GetWindow().Size = atlasSize;
        GD.Print("ERATW_W1_ATLAS_PERSON_DETAILS:PASS namesakes=true sameWait=true focusReturn=true twoSizes=true");
        PressW1Button(W1Button("WorldPeople"));
        var people = shared.Region!.People.Where(p => p.Name == "Gardener").ToArray();
        var firstRow = _worldRoster!.Entry(people[0].Id);
        var secondRow = _worldRoster.Entry(people[1].Id);
        var savedSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            AssertNative(GetWindow().Size == size && firstRow.IsVisibleInTree() && secondRow.IsVisibleInTree() &&
                firstRow.AccessibilityName != secondRow.AccessibilityName &&
                firstRow.AccessibilityName.Contains("同名", StringComparison.Ordinal) &&
                secondRow.AccessibilityName.Contains("同名", StringComparison.Ordinal),
                $"Different live roster identities had an indistinguishable namesake label at {size}.");
            foreach (var (person, row) in new[] { (people[0], firstRow), (people[1], secondRow) })
            {
                PressW1Button(row);
                AssertNative(row.HasFocus() && _worldRoster.InspectedId == person.Id &&
                    _worldRoster.InspectedName.Contains("同名", StringComparison.Ordinal) &&
                    row.AccessibilityName == "查看 " + _worldRoster.InspectedName &&
                    NextBridge.Latest?.RequestId == shared.RequestId && NextBridge.Latest?.Receipt == shared.Receipt,
                    "Inspecting a namesake crossed identity, lost focus, or consumed native input.");
            }
        }
        GetWindow().Size = savedSize;

        PressW1Button(W1Button("WorldBack"));
        var renaming = entries.Single(entry => entry.AccessibilityName == firstRow.AccessibilityName);
        renaming.GrabFocus();
        SendShortcut(Key.Enter, true);
        W1FixtureInput("609");
        var separated = await WaitFor(f => f.SessionId == session && f.RequestId > shared.RequestId &&
            f.FunctionName == "MENU" && f.Region?.People.Any(p => p.Id == people[0].Id && p.Name == "Visitor") == true);
        await WaitForPresentationAsync(separated);
        SendShortcut(Key.Enter, false);
        AssertNative(_worldPage == WorldPage.Atlas && renaming.Text == "Visitor" && renaming.HasFocus() &&
            NextBridge.Latest?.Receipt == separated.Receipt, "A held person shortcut followed a renamed entry.");
        PressW1Button(renaming);
        AssertNative(_worldPage == WorldPage.People && _worldRoster.InspectedId == people[0].Id,
            "A fresh press did not open the renamed person.");
        ReturnW1ToPeople(separated);
        AssertNative(_worldPage == WorldPage.People && _worldRoster.Entry(people[0].Id) == firstRow &&
            _worldRoster.Entry(people[1].Id) == secondRow && firstRow.AccessibilityName == "查看 Visitor" &&
            secondRow.AccessibilityName == "查看 Gardener",
            "Old same-name labels survived the authoritative visible-name refresh.");
        PressW1Button(W1Button("WorldBack"));
        var withdrawn = FindChild("AtlasPeopleEntries", true, false)!.GetChildren()
            .OfType<Button>().Single(entry => entry.Text == "Gardener");
        W1FixtureInput("610");
        // Keep the atlas one frame behind the actual original VM. This is a
        // controlled UI delivery order, not a claim about physical timing.
        AssertNative(System.Threading.SpinWait.SpinUntil(() =>
            NextBridge.Latest is { } live && live.SessionId == session && live.RequestId > separated.RequestId &&
                live.FunctionName == "MENU" && live.Region is { } region &&
                region.People.All(person => person.Id != people[1].Id), 4000),
            "The original fixture did not withdraw the observed Gardener.");
        var afterDeparture = NextBridge.Latest!;
        PressW1Button(withdrawn);
        AssertNative(_worldPage == WorldPage.Atlas && NextBridge.Latest?.Receipt == afterDeparture.Receipt,
            "A stale map shortcut opened a departed person or submitted another input.");
        await WaitForPresentationAsync(afterDeparture);
        AssertNative((!GodotObject.IsInstanceValid(withdrawn) || !withdrawn.IsInsideTree()) &&
            (!GodotObject.IsInstanceValid(secondRow) || !secondRow.IsInsideTree()) &&
            _worldRoster.InspectedId != people[1].Id && _worldRoster.ObservedDisplayName(people[1].Id) == null &&
            _worldRoster.ObservedDisplayName(people[0].Id) == "Visitor",
            "The atlas and roster did not apply the same observed departure.");
        LeaveW1WorldForReading();
        W1FixtureInput("611");
        var restored = await WaitFor(f => f.SessionId == session && f.RequestId > afterDeparture.RequestId &&
            f.FunctionName == "MENU" && f.Region?.People.Any(person => person.Id == people[1].Id) == true);
        await WaitForPresentationAsync(restored);
        ReturnW1ToAtlas(restored);
        PressW1Button(_worldBack);
        GD.Print("ERATW_W1_ATLAS_PERSON_WITHDRAWN:PASS authoredDeparture=true staleClickIgnored=true");
        GD.Print("ERATW_W1_NAMESAKES:PASS actualObserved=true twoSizes=true separateIdentity=true noConsumedInput=true clearOnRename=true");
    }

    private async Task ResizeW1TimedAsync(Vector2I size)
    {
        var window = GetWindow();
        var previous = window.Size;
        long revision = _shown!.Revision;
        long start = _traceProjection ? Stopwatch.GetTimestamp() : 0;
        window.Size = size;
        long applied = _traceProjection ? Stopwatch.GetTimestamp() : 0;
        await WaitForLayout(1);
        if (_traceProjection)
        {
            long next = Stopwatch.GetTimestamp();
            GD.Print(FormattableString.Invariant($"ERATW_W1_RESIZE_TIMING revision={revision} page={_worldPage} from={previous.X}x{previous.Y} to={size.X}x{size.Y} setter={Stopwatch.GetElapsedTime(start, applied).TotalMilliseconds:F2} frame={Stopwatch.GetElapsedTime(applied, next).TotalMilliseconds:F2}"));
        }
        await WaitForLayout(3);
    }

    private Action? _checkTravelTree;

    private async Task TestW1TravelRecoveryAsync(NativeFrame first)
    {
        // Check the whole tree on both untimed menus. While the clock runs,
        // observe every addition, including transient forbidden surfaces that
        // could disappear between two full scans. This trip keeps one scroll.
        AssertModernTree();
        var tree = GetTree();
        var scroll = _scroll!;
        string? unexpected = null;
        void Added(Node node)
        {
            if (ForbiddenSurface(node) || node is ScrollView && node != scroll)
                unexpected ??= node.GetType().Name;
        }
        void CheckTree() => AssertNative(unexpected == null && IsInstanceValid(scroll) &&
            scroll == _scroll && scroll.IsInsideTree() && _modernSlots.Play.IsAncestorOf(scroll),
            $"Travel replaced or lost its modern surface: {unexpected}");
        tree.NodeAdded += Added;
        _checkTravelTree = CheckTree;
        try
        {
            await ExerciseW1TravelRecoveryAsync(first);
            CheckTree();
            AssertModernTree();
        }
        finally
        {
            tree.NodeAdded -= Added;
            _checkTravelTree = null;
        }
    }

    private async Task<NativeFrame> CheckW1TimedActorAsync(NativeFrame menu)
    {
        LeaveW1WorldForReading();
        await PressW1BoundChoiceAsync(menu, "400");
        var originalMap = await WaitFor(f => f.SessionId == menu.SessionId && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.People.Any(p => p.IsTarget && p.Name == "Gardener") == true);
        await WaitForPresentationAsync(originalMap);
        OpenW1Atlas();
        var target = originalMap.Region!.People.Single(p => p.IsTarget).Id;
        var link = FindChild("AtlasPeopleEntries", true, false)!.GetChildren().OfType<Button>()
            .Single(button => button.Text == "Gardener");
        link.GrabFocus();
        await WaitForFreshW1TimedMapAsync(originalMap);
        AssertNative(link.HasFocus(), "Timed map refresh moved the focused person shortcut.");
        SendShortcut(Key.Enter, true);
        await WaitForFreshW1TimedMapAsync(originalMap);
        SendShortcut(Key.Enter, false);
        AssertNative(_worldPage == WorldPage.People && _worldRoster?.InspectedId == target &&
            _worldRoster.Entry(target).HasFocus(), "Timed map shortcut did not open the displayed person.");
        await WaitForFreshW1TimedMapAsync(originalMap);
        W1Key(Key.Escape);
        await WaitForLayout(4);
        AssertNative(_worldPage == WorldPage.Atlas && link.HasFocus() &&
            NextBridge.Latest is { } after && SameRouteWait(KeyOf(originalMap), after) &&
            after.Receipt == originalMap.Receipt && after.Region?.People.Single(p => p.IsTarget).Id == target,
            "Timed map inspection lost its entry or changed the native target.");
        // Deliberately let the VM advance before Godot projects its poll.
        var leaving = _shown!;
        AssertNative(System.Threading.SpinWait.SpinUntil(() => NextBridge.Latest is { } next &&
            next.RequestId > leaving.RequestId && SameRouteWait(KeyOf(leaving), next), 4000),
            "Timed atlas did not publish a replacement poll.");
        W1Key(Key.Escape);
        AssertNative(_worldPage == WorldPage.Reading && W1Scroll.IsVisibleInTree() && W1ScrollFocus &&
            !_worldShell.Visible && _boundScroll == null && !ScrollReady(),
            $"Returning between polls lost the inert page: {_worldPage}, focus={FocusOwner?.Name}.");
        await WaitForFreshW1TimedMapAsync(originalMap);
        AssertNative(W1Reading && NextBridge.Latest?.Receipt == originalMap.Receipt,
            "Fresh poll did not rebind the reading page.");
        GD.Print("ERATW_W1_TIMED_ATLAS_PERSON:PASS sameTarget=true sameReceipt=true returnFocus=true");
        var timedActor = W1Scroll.W1ActorRow();
        timedActor.GrabFocus();
        var refreshedActor = await WaitForFreshW1TimedMapAsync(originalMap);
        AssertNative(W1Scroll.W1ActorRow() == timedActor && timedActor.HasFocus() &&
            refreshedActor.Receipt == originalMap.Receipt, "COM400 replaced the focused actor during refresh.");
        var center = timedActor.GetGlobalRect().GetCenter();
        ReadingPointer(center, true);
        foreach (var point in new[] { Vector2.Zero, center })
        {
            using var drag = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                ButtonMask = MouseButtonMask.Left, Relative = point == center ? -center : center };
            GetViewport().PushInput(drag, true);
        }
        var hold = Stopwatch.StartNew();
        do { refreshedActor = await WaitForFreshW1TimedMapAsync(refreshedActor); }
        while (hold.ElapsedMilliseconds < 460);
        ReadingPointer(center, false);
        AssertNative(!W1Scroll.W1ActorMenu && refreshedActor.Receipt == originalMap.Receipt,
            "Dragging off and back revived a cancelled inspection.");
        ReadingPointer(center, true);
        hold.Restart();
        do { refreshedActor = await WaitForFreshW1TimedMapAsync(refreshedActor); }
        while (hold.ElapsedMilliseconds < 460);
        ReadingPointer(center, false);
        AssertNative(W1Scroll.W1ActorMenu, "Holding the same actor through COM400 did not open inspection.");
        refreshedActor = await WaitForFreshW1TimedMapAsync(refreshedActor);
        AssertNative(W1Scroll.W1ActorMenu && refreshedActor.Receipt == originalMap.Receipt,
            "COM400 dismissed the local inspection menu or consumed input.");
        TapShortcut(Key.Escape);
        AssertNative(!W1Scroll.W1ActorMenu && timedActor.HasFocus(), "Inspection did not return focus to the actor.");
        ReadingPointer(center, true, MouseButton.Right);
        ReadingPointer(center, false, MouseButton.Right);
        AssertNative(W1Scroll.W1ActorMenu, "Right click did not open the timed actor menu.");
        PressW1Button(W1Scroll.W1InspectProfile);
        refreshedActor = await WaitForFreshW1TimedMapAsync(refreshedActor);
        AssertNative(W1Scroll.W1ProfileMatches(refreshedActor.Region!.People.Single(p => p.IsTarget), false) &&
            refreshedActor.Receipt == originalMap.Receipt, "Timed refresh dismissed the actor profile.");
        TapShortcut(Key.Escape);
        AssertNative(!W1Scroll.BetaProfileVisible && timedActor.HasFocus(), "Profile did not return to the clicked actor.");
        GD.Print("ERATW_W1_TIMED_ACTOR:PASS sameNode=true dragCancelled=true heldMenu=true profile=true returnFocus=true noSubmission=true");
        await PressW1BoundChoiceAsync(refreshedActor, "100");
        var back = await WaitFor(f => f.SessionId == menu.SessionId && f.FunctionName == "MENU" &&
            f.RequestId > refreshedActor.RequestId);
        await WaitForPresentationAsync(back);
        ReturnW1ToAtlas(back);
        return back;
    }

    private async Task ExerciseW1TravelRecoveryAsync(NativeFrame first)
    {
        await TestW1VisibleNamesakesAsync(first.SessionId);
        // An ambiguous entry is exercised in the original menu, not guessed
        // by the modern atlas. The switch and return never submit a choice.
        OpenW1Atlas();
        var untouched = NextBridge.Latest!;
        var peoplePeek = FindChild("AtlasPeoplePreview", true, false) as Label;
        AssertNative(untouched.Region?.People.Any(p => p.Name == "Gardener") == true &&
            untouched.Region.People.All(p => p.Name != "Unseen keeper"),
            "Original map roster check did not begin in the authored visible company.");
        var priorSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            var header = FindChild("AtlasCurrentContext", true, false) as Label;
            var guide = FindChild("AtlasNoObservedExits", true, false) as Label;
            var sideEntry = FindChild("AtlasOpenOriginalMenu", true, false) as Button;
            AssertNative(untouched.Region?.Candidates.All(c => c.Kind != "exit") == true &&
                guide is not null && sideEntry is not null && guide.IsVisibleInTree() &&
                guide.Text.Contains("没有已确认的出口", StringComparison.Ordinal) &&
                sideEntry.IsVisibleInTree() && !sideEntry.Disabled && sideEntry.Text == "返回当前游戏" &&
                _worldScroll.GetGlobalRect().Grow(1).Encloses(sideEntry.GetGlobalRect()) &&
                !_depart.IsVisibleInTree(), $"Map with an observed position but no exit candidates gave no honest way forward at {size}: " +
                $"side {sideEntry?.GetGlobalRect()}, scroll {_worldScroll.GetGlobalRect()}, guide={guide?.Text}, " +
                $"exitCandidates={untouched.Region?.Candidates.Count(c => c.Kind == "exit")}, depart={_depart.IsVisibleInTree()}.");
            PressW1Button(sideEntry!);
            AssertNative(W1Reading &&
                W1ScrollFocus && NextBridge.Latest?.SessionId == untouched.SessionId &&
                NextBridge.Latest?.RequestId == untouched.RequestId &&
                NextBridge.Latest?.DecisionId == untouched.DecisionId && NextBridge.Latest?.Receipt == untouched.Receipt,
                "Returning from unavailable map exits must leave the same native wait on modern reading.");
            OpenW1Atlas();
            AssertNative(_worldPage == WorldPage.Atlas && _worldHeading.HasFocus() &&
                NextBridge.Latest?.RequestId == untouched.RequestId && NextBridge.Latest?.DecisionId == untouched.DecisionId &&
                NextBridge.Latest?.Receipt == untouched.Receipt,
                "Reopening the atlas lost the same unchanged wait or the modern focus.");
            var links = FindChild("AtlasPeopleEntries", true, false)?.GetChildren().OfType<Button>()
                .Where(link => link.IsVisibleInTree()).Select(link => link.Text).ToArray() ?? [];
            AssertNative(peoplePeek is { MouseFilter: MouseFilterEnum.Ignore, ClipText: true } &&
                peoplePeek.IsVisibleInTree() && links.Contains("Gardener") && links.Contains("Visitor") &&
                !links.Contains("Unseen keeper") &&
                header is not null && peoplePeek.GetGlobalRect().Position.Y >= header.GetGlobalRect().End.Y &&
                _worldScroll.GetGlobalRect().Grow(1).Encloses(peoplePeek.GetGlobalRect()) &&
                NextBridge.Latest?.RequestId == untouched.RequestId && NextBridge.Latest?.Receipt == untouched.Receipt,
                $"Known people did not have a read-only, visible atlas preview at {size}.");
        }
        GetWindow().Size = priorSize;
        PressW1Button(W1Button("WorldPeople"));
        AssertNative(_worldRoster is { Visible: true } && !peoplePeek!.IsVisibleInTree() &&
            NextBridge.Latest?.DecisionId == untouched.DecisionId && NextBridge.Latest?.Receipt == untouched.Receipt,
            "Opening the full original roster kept the map preview or consumed a choice.");
        PressW1Button(W1Button("WorldBack"));
        GD.Print("ERATW_W1_ATLAS_ROSTER:PASS originalNames=true unseenHidden=true twoSizes=true sameWait=true fullRoster=true");
        GD.Print("ERATW_W1_ROUTE_PANEL:PASS observedLocation=true candidatesUnknown=true returnToGame=true noInput=true twoSizes=true");
        LeaveW1WorldForReading();
        var topStyle = W1Scroll.W1TopStyle;
        AssertNative(W1Scroll.W1TripAvailable, "Expected trip shortcut on the native menu");
        await PressW1BoundChoiceAsync(_shown!, "400");
        var originalMap = await WaitFor(f => f.SessionId == first.SessionId &&
            f.FunctionName == "COM400" && f.RequestId >= 0 && f.Region?.Candidates.Count(c => c.Value == "99") == 2);
        await WaitForPresentationAsync(originalMap);
        AssertNative(!ReferenceEquals(_projectedFrame, originalMap) && _travel.Visible,
            "Read-only timed map eagerly projected routes or lost its manual entry.");
        AssertNative(!MapNavigationOpen && DisplayMap(originalMap) is { Nodes.Length: > 0 } initialMap &&
            !initialMap.Nodes.Any(node => node.CanChoose), "Read-only map obscured the timed scroll");
        var numberedMap = originalMap with
        {
            Region = null,
            Choices = [new NativeChoice("[22] - 渡口", "22") { Source = new NativeSource(originalMap.SourceFile, 1, "COM400") }]
        };
        AssertNative(PreferMapPanel(numberedMap, true) && !PreferMapPanel(numberedMap, false),
            "A bound numbered route lost its timed map entry.");
        AssertNative(!W1Scroll.W1TripAvailable, "Timed COM400 retained the previous trip shortcut");
        var noticeThumb = W1Scroll.W1NoticeThumb;
        var worldStyle = W1Notice.GetThemeStylebox("normal");
        string archive = W1Scroll.W1Archive;
        var oldSize = GetWindow().Size;
        var exitCount = originalMap.Region!.Candidates.Count(candidate => candidate.Kind == "exit");
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            await ResizeW1TimedAsync(size);
            await WaitForFreshW1TimedMapAsync(originalMap);
            AssertNative(W1Scroll.W1CatalogueSize == 0, "Timed redraw mounted hidden catalogue cards");
            AssertNative(!MapNavigationOpen, "Timed redraw stole focus for a read-only map");
            EnsureW1Reading();
            AssertNative(W1Scroll.W1NoticeThumb == noticeThumb && W1Notice.GetThemeStylebox("normal") == worldStyle,
                "Timed refresh rebuilt the notice styles");
            AssertNative(W1Scroll.W1Archive == archive, "Timed refresh reordered or lost the notice archive");
            AssertNative(!W1Scroll.W1TripAvailable, "Timed refresh resurrected the trip shortcut");
            AssertNative(W1Scroll.W1TopStyle == topStyle, "Timed travel rebuilt the surrounding theme.");
            AssertNative(W1InView(W1Notice) && W1Scroll.W1Location.Text == "Lantern room" &&
                W1Notice.Text.Contains("当前位置：Lantern room", StringComparison.Ordinal) &&
                W1Notice.Text.Contains($"当前有 {exitCount} 个出口选项", StringComparison.Ordinal) &&
                W1Notice.Text.Contains("部分路线无法在地图区分，请在场景中选择", StringComparison.Ordinal) &&
                NextBridge.Latest?.DecisionId == originalMap.DecisionId && NextBridge.Latest?.Receipt == originalMap.Receipt,
                $"Timed route context or unchanged wait was lost at {size}.");
            AssertNative(W1Reading && W1Scroll.W1Control(_boundScroll!, "100") is { } backKey &&
                W1InView(backKey) && !W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>().Any(button =>
                    button.IsVisibleInTree() && !button.Disabled && button.HasMeta("native_value") &&
                    button.GetMeta("native_value").AsString() == "99"),
                $"The actual Back action was missing or a duplicate route became selectable at {size}.");
        }
        GetWindow().Size = oldSize;
        AssertNative(OpenMapNavigation() && MapNavigationOpen, "Manual map inspection unavailable");
        EnsureW1Reading();
        var allActions = UiControl<Button>(W1Scroll, "BetaAllActions");
        var inspected = await WaitForFreshW1TimedMapAsync(originalMap);
        var catalogueStyle = W1Scroll.W1CatalogueStyle;
        PressW1Button(allActions);
        AssertNative(W1Scroll.W1CatalogueStyle == catalogueStyle, "Timed opening rebuilt catalogue chrome");
        AssertNative(W1Scroll.W1CatalogueMatches(inspected), $"Timed catalogue lost route order or duplicate locks: bound={KeyOf(_boundScroll!) == KeyOf(inspected)} controls={W1Scroll.W1CatalogueTrace} focus={FocusOwner?.Name}");
        var selected = W1Scroll.MiniKeys.Single(card => card.GetMeta("native_value").AsString() == "22");
        selected.GrabFocus();
        SendShortcut(Key.Enter, true);
        var refreshed = await WaitForFreshW1TimedMapAsync(inspected);
        SendShortcut(Key.Enter, false);
        AssertNative(W1Scroll.W1CatalogueStyle == catalogueStyle, "Timed refresh rebuilt catalogue chrome");
        AssertNative(W1Scroll.W1CatalogueMatches(refreshed) && _overlays.Top == UiLayer.Menu &&
            FocusOwner is Button current && current != selected && current.GetMeta("native_value").AsString() == "22" &&
            NextBridge.Latest?.Receipt == originalMap.Receipt, "Timed refresh lost the catalogue or replayed a press");
        W1Key(Key.Escape);
        await WaitForFreshW1TimedMapAsync(refreshed);
        AssertNative(!_overlays.BlocksFloating && W1Scroll.W1CatalogueSize == 0 &&
            NextBridge.Latest?.Receipt == originalMap.Receipt, "Closed catalogue reopened or sent a command");
        GD.Print("ERATW_W1_CATALOGUE:PASS sameDecision=true rebound=true cancelled=true dismissed=true");
        var alreadyRedisplayed = await WaitFor(f => f.SessionId == originalMap.SessionId &&
            f.DecisionId == originalMap.DecisionId && f.RequestId > originalMap.RequestId);
        var readyToDeliver = await WaitForFreshW1TimedMapAsync(originalMap);
        AssertNative(readyToDeliver.RequestId > alreadyRedisplayed.RequestId,
            $"Expected a new native wait after capturing the redisplay; anchor={alreadyRedisplayed.RequestId} returned={readyToDeliver.RequestId}.");
        EnsureW1Reading();
        W1FixtureInput("99");
        GD.Print($"ERATW_W1_TIMED_FIXTURE:PASS anchor={alreadyRedisplayed.RequestId} ready={readyToDeliver.RequestId}");
        GD.Print("ERATW_W1_NATIVE_MAP_PEEK:PASS observedContext=true duplicatesKept=true scopeReadOnly=true twoSizes=true");
        var denied = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.RequestId != originalMap.RequestId && f.Lines.Any(l => l.Contains("H04_DENIED", StringComparison.Ordinal)));
        await WaitForPresentationAsync(denied);
        AssertNative(denied.Region?.Current?.Room == 53 &&
            denied.Region.Movement is null && denied.Region.Gates.Any(g => g.Kind == "MAP_CAN_MOVE" && g.Result == 0),
            "The real gate denial did not preserve the location.");
        EnsureW1Reading();
        AssertNative(W1InView(W1BoundButton(denied, "0")),
            "The denied route did not retain a usable Continue action.");
        AssertNative(!W1Notice.Text.Contains("个出口选项", StringComparison.Ordinal),
            "The native refusal wait retained the previous map menu context.");
        await PressW1BoundChoiceAsync(_shown!, "0");
        var backMenu = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.RequestId != denied.RequestId && f.FunctionName == "COM400");
        await WaitForPresentationAsync(backMenu);
        EnsureW1Reading();
        var backWait = await WaitForFreshW1TimedMapAsync(backMenu);
        var cancelledKey = W1BoundButton(backWait, "100");
        TestPendingTimedScroll(cancelledKey, backWait);
        var downPoint = cancelledKey.GetGlobalRect().GetCenter();
        ReadingPointer(downPoint, true);
        AssertNative(cancelledKey.HasFocus(), "Pointer missed interrupted return");
        InterruptGesture();
        ReadingPointer(downPoint, false);
        AssertNative(_submittedRevision != backWait.Revision && NextBridge.Latest?.Receipt == backWait.Receipt,
            "An interrupted COM400 press submitted on release");
        backWait = await WaitForFreshW1TimedMapAsync(backWait);
        var interrupted = W1BoundButton(backWait, "100");
        var pressedAt = interrupted.GetGlobalRect().GetCenter();
        ReadingPointer(pressedAt, true);
        var observed = NextBridge.Observe();
        var permit = observed?.SameInput(backWait) == true ? RequestAgentPermit(observed, "player") : null;
        AssertNative(permit != null && RevokePlanPermit(permit), "Failed to exercise player authority turnover.");
        var returned = await WaitForFreshW1TimedMapAsync(backWait);
        AssertNative(ReferenceEquals(interrupted, W1BoundButton(returned, "100")) && interrupted.HasFocus(),
            "Authority turnover test did not keep the same physical return.");
        var proxy = _commands;
        int releases = 0;
        _commands = new HostCommandProxy(() => { ++releases; return null; });
        try { ReadingPointer(pressedAt, false); }
        finally { _commands = proxy; }
        AssertNative(releases == 0 && NextBridge.Latest?.Receipt == backWait.Receipt,
            "An interrupted press survived a change of input owner.");
        GD.Print("ERATW_W1_RETURN_AUTHORITY:PASS transferred=true released=true staleDispatches=0");
        backWait = await WaitForFreshW1TimedMapAsync(returned);
        var returnKey = W1BoundButton(backWait, "100");
        static string Neighbor(Control? control) => control is Button key
            ? $"{key.Text}/{key.Disabled}" : control?.GetClass() ?? "none";
        static (string, string) Neighbors(Button button) =>
            (Neighbor(button.FindPrevValidFocus()), Neighbor(button.FindNextValidFocus()));
        var tabOrder = Neighbors(returnKey);
        var oldRiverside = W1BoundButton(backWait, "22");
        var point = returnKey.GetGlobalRect().GetCenter();
        ReadingPointer(point, true);
        AssertNative(returnKey.HasFocus() && W1InView(returnKey), "Pointer missed COM400 return");
        var originalStyle = returnKey.GetThemeStylebox("normal");
        var originalSize = returnKey.Size;
        int themeUpdates = 0;
        void CheckSkin() => ++themeUpdates;
        returnKey.ThemeChanged += CheckSkin;
        var renewed = await WaitForFreshW1TimedMapAsync(backWait);
        returnKey.ThemeChanged -= CheckSkin;
        AssertNative(themeUpdates == 0 && returnKey.GetThemeStylebox("normal") == originalStyle &&
            returnKey.Size == originalSize, $"Held COM400 action changed skin or size: updates={themeUpdates}");
        AssertNative(ReferenceEquals(returnKey, W1BoundButton(renewed, "100")) &&
            renewed.Receipt == backWait.Receipt, "COM400 replaced or submitted a held return");
        var riverside = W1BoundButton(renewed, "22");
        AssertNative(ReferenceEquals(oldRiverside, riverside) && riverside.GetParent() == returnKey.GetParent(),
            "Identical timed choices rebuilt an untouched sibling.");
        var currentOrder = Neighbors(returnKey);
        AssertNative(tabOrder == currentOrder && riverside.GetParent() == returnKey.GetParent() &&
            riverside.GetIndex() < returnKey.GetIndex(),
            $"Renewed COM400 rows changed Tab order {tabOrder} -> {currentOrder}, indices {riverside.GetIndex()}/{returnKey.GetIndex()}");
        ReadingPointer(point, false);
        AssertNative(_submittedRevision == renewed.Revision, "Return did not use the refreshed wait");
        GD.Print("ERATW_W1_HELD_RETURN:PASS interrupted=true rebound=true fresh=true pendingScroll=true");
        var back = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.RequestId != first.RequestId);
        await WaitForPresentationAsync(back);
        AssertNative(W1Scroll.W1TripAvailable, "Returning from COM400 lost the trip shortcut");
        ReturnW1ToAtlas(back);
        AssertNative(_worldAtlas is { Visible: true } &&
            _worldHeading.HasFocus() && NextBridge.Latest?.RequestId == back.RequestId,
            "Returning after denial did not announce the atlas, restore ordinary focus, or preserve native input.");
        PressW1Button(W1Button("WorldBack"));

        await PressW1BoundChoiceAsync(_shown!, "400");
        var map = await WaitFor(f => f.SessionId == first.SessionId && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        var hiddenRoster = _worldRoster;
        long startAtlas = _traceProjection ? Stopwatch.GetTimestamp() : 0;
        OpenW1Atlas();
        AssertNative(ReferenceEquals(hiddenRoster, _worldRoster) && _worldRoster is not { Visible: true },
            "Opening a timed atlas created or displayed a hidden dossier.");
        long openedAtlas = _traceProjection ? Stopwatch.GetTimestamp() : 0;
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        PressW1Button(W1Button($"List_native_{route.ChoiceIndex}"));
        // Observe the next redisplay from this moment, then press just once.
        var confirm = W1Button("ConfirmWorldExit");
        if (_traceProjection)
            GD.Print(FormattableString.Invariant($"ERATW_W1_ROUTE_TIMING revision={map.Revision} open={Stopwatch.GetElapsedTime(startAtlas, openedAtlas).TotalMilliseconds:F2} select={Stopwatch.GetElapsedTime(openedAtlas).TotalMilliseconds:F2}"));
        await WaitForFreshW1TimedMapAsync(map);
        PressW1Button(confirm);
        var encounter = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.Region?.Movement?.Progress == "in-progress");
        await WaitForPresentationAsync(encounter);
        AssertW1Encounter(map, encounter);
        await PressW1BoundChoiceAsync(encounter, "2");
        var stopped = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.Region?.Movement?.Progress == "interrupted-or-diverted");
        await WaitForPresentationAsync(stopped);
        AssertNative(stopped.Region!.Current is { Room: 53, Time: 421 } &&
            stopped.Region.Movement?.Destination == 22, "Stop here should preserve location despite real native time cost.");
        ReturnW1ToAtlas(stopped);
        AssertNative(_worldAtlas is { Visible: true } && !W1Button("ConfirmWorldExit").IsVisibleInTree() &&
            _worldStatus.Text.Contains("当前位置：Lantern room", StringComparison.Ordinal) &&
            _worldStatus.Text.Contains("重新选择路线", StringComparison.Ordinal) &&
            !_worldStatus.Text.Contains("Riverside", StringComparison.Ordinal) &&
            NextBridge.Latest?.RequestId == stopped.RequestId && _worldHeading.HasFocus(),
            "Interrupted atlas did not show the observed place with a safe route back to the original menu.");
        PressW1Button(W1Button("WorldBack"));
        AssertNative(W1Scroll.W1Location.Text == "Lantern room" && NextBridge.Latest?.RequestId == stopped.RequestId,
            "Returning to reading after native interruption predicted arrival or advanced input.");
        Godot.GD.Print("ERATW_W1_TRAVEL_RECOVERY:PASS deniedNative=true interrupted=true actualLocation=true timeObserved=true safeReturn=true sameVM=true");
    }
}
