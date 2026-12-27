#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        internal async Task TestDraftAudienceAsync()
        {
            var saved = _focusPerson;
            int calls = _aiUsed;
            var wait = NextBridge.Latest!;
            AssertNative(!_aiEnabled && !_aiShare && AiEndpoint() == null, "Draft probe requires an offline fixture.");
            try
            {
                ToggleIntent(true);
                DialogueInput.Text = "本地草稿";
                ToggleIntent(false);
                _aiEnabled = _aiShare = true;
                _focusPerson = _frame.Region!.People.First(p => p.Number != null &&
                    p.Index != NativeStatus.ReadNumber(_frame, "master"));
                ToggleIntent(true);
                AssertNative(DialogueAudience() != null, "Draft probe requires a visible actor.");
                _owner.W1Key(Key.Enter);
                await _owner.WaitForLayout();
                var cancel = UiControl<Button>(_owner._confirm, "SheetBack");
                AssertNative(_owner._overlays.Top == UiLayer.Confirmation && cancel.HasFocus(),
                    "A folded local draft became external speech without review.");
                _owner.TapShortcut(Key.F10);
                await _owner.WaitForLayout();
                AssertNative(_owner._privacy && !cancel.IsVisibleInTree(), "Draft confirmation escaped privacy.");
                _owner.TapShortcut(Key.F10);
                await _owner.WaitForLayout();
                AssertNative(cancel.HasFocus(), "Draft confirmation armed send on reveal.");
                _owner.TapShortcut(Key.Escape);
                await _owner.WaitForLayout();
                AssertNative(DialogueInput.HasFocus() && DialogueInput.Text == "本地草稿" && calls == _aiUsed &&
                    NextBridge.Latest!.SameInput(wait) && NextBridge.Latest.Receipt == wait.Receipt,
                    "Cancelled draft sharing lost text, focus or the original wait.");
                async Task RejectChange(Action change)
                {
                    _owner.W1Key(Key.Enter);
                    await _owner.WaitForLayout();
                    AssertNative(_owner._overlays.Top == UiLayer.Confirmation && cancel.HasFocus(),
                        "A changed audience bypassed the draft review.");
                    change();
                    string expected = DialogueInput.Text;
                    _owner.PhysicalClick(UiControl<Button>(_owner._confirm, "ConfirmAction"));
                    await _owner.WaitForLayout();
                    AssertNative(!_owner._confirm.Visible && DialogueInput.HasFocus() &&
                        DialogueInput.Text == expected && _aiUsed == calls && NextBridge.Latest!.SameInput(wait) &&
                        NextBridge.Latest.Receipt == wait.Receipt, "Stale draft approval was consumed.");
                }
                await RejectChange(() => DialogueInput.Text = "已修改的草稿");
                await RejectChange(() => ++_connectionVersion);
                // A new connection requires confirmation even for the same actor.
                DialogueInput.Clear();
                ToggleIntent(false);
                ToggleIntent(true);
                DialogueInput.Text = "新草稿";
                ToggleIntent(false);
                ++_connectionVersion;
                ToggleIntent(true);
                await RejectChange(() => _focusPerson = null);
                GD.Print("ERATW_W1_DRAFT_AUDIENCE:PASS local=true concealed=true stale=3 calls=0 sameWait=true");
            }
            finally
            {
                _aiEnabled = _aiShare = false;
                _focusPerson = saved;
                DialogueInput.Clear();
                ToggleIntent(false);
            }
        }
    }

    private Button W1Button(string name) => FindChild(name, true, false) as Button
        ?? throw new InvalidOperationException("Missing W1 workbench control: " + name);

    private async Task TestPeopleGestureAsync(Button button)
    {
        await WaitForLayout();
        var initial = NextBridge.Latest!;
        var person = _worldRoster?.InspectedId;
        var original = _commands;
        int attempts = 0;
        _commands = new HostCommandProxy(() => { ++attempts; return null; });
        try
        {
            var center = button.GetGlobalRect().GetCenter();
            ReadingPointer(center, true);
            AssertNative(button.HasFocus() && _peoplePress?.Button == button, $"Pointer missed {button.Name}");
            foreach (var point in new[] { Vector2.Zero, center })
            {
                using var motion = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                    ButtonMask = MouseButtonMask.Left, Relative = point == center ? -center : center };
                GetViewport().PushInput(motion, true);
            }
            ReadingPointer(center, false);
            AssertNative(attempts == 0, $"Drag back dispatched {button.Name}");
            ReadingPointer(center, true);
            InterruptGesture();
            ReadingPointer(center, false);
            AssertNative(attempts == 0, $"Interrupted press dispatched {button.Name}");
            ReadingPointer(center, true);
            var originalTarget = _shownTargetIntent;
            var originalTalk = _shownConversation;
            try
            {
                if (originalTarget != null) _shownTargetIntent = originalTarget with { PersonId = "different" };
                if (originalTalk != null) _shownConversation = originalTalk with { Target = "different" };
                ReadingPointer(center, false);
                AssertNative(attempts == 0 && !button.Disabled && (_shownTargetIntent?.PersonId == "different" ||
                    _shownConversation?.Target == "different"), $"Changed person activated {button.Name}");
            }
            finally { _shownTargetIntent = originalTarget; _shownConversation = originalTalk; }
            ReadingPointer(center, true);
            var shown = _shown!;
            try
            {
                _shown = shown with { Revision = shown.Revision + 1 };
                ReadingPointer(center, false);
            }
            finally { _shown = shown; }
            AssertNative(attempts == 0 && NextBridge.Latest is { } live && live.SameInput(initial) &&
                live.Receipt == initial.Receipt && _worldRoster?.InspectedId == person && !button.Disabled,
                $"Stale press on {button.Name} crossed a wait or changed the inspected person");
        }
        finally { _commands = original; }
    }

    private void PressW1Button(Button button)
    {
        AssertNative(button.IsVisibleInTree() && !button.Disabled && !button.IsQueuedForDeletion(),
            button.Name + " is not available.");
        button.GrabFocus();
        AssertNative(button.HasFocus(), button.Name + " cannot acquire keyboard focus.");
        W1Key(Key.Enter);
    }

    private void TestActionInterruption(Button action, NativeFrame menu, string surface)
    {
        var center = action.GetGlobalRect().GetCenter();
        ReadingPointer(center, true);
        var observed = NextBridge.Observe();
        var permit = observed?.SameInput(menu) == true ? RequestAgentPermit(observed, "player") : null;
        AssertNative(permit != null && RevokePlanPermit(permit) && action.HasFocus(),
            $"Could not transfer and return control while holding {surface}");
        var original = _commands;
        int attempts = 0;
        _commands = new HostCommandProxy(() => { ++attempts; return null; });
        try
        {
            ReadingPointer(center, false);
            AssertNative(attempts == 0 && NextBridge.Latest?.SameInput(menu) == true,
                $"A stale {surface} press crossed a control handoff");
            ReadingPointer(center, true);
            AssertNative(action.HasFocus() && W1InView(action), $"Pointer missed {surface}");
            InterruptGesture();
            ReadingPointer(center, false);
            AssertNative(attempts == 0, $"Interrupted {surface} reached the command proxy");
            ReadingPointer(center, true);
            foreach (var point in new[] { Vector2.Zero, center })
            {
                using var drag = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                    ButtonMask = MouseButtonMask.Left, Relative = point == center ? center : -center };
                GetViewport().PushInput(drag, true);
            }
            ReadingPointer(center, false);
            AssertNative(attempts == 0, $"Returning drag submitted {surface}");
            PressW1Button(action);
            AssertNative(attempts == 1 && NextBridge.Latest?.SameInput(menu) == true &&
                NextBridge.Latest.Receipt == menu.Receipt, $"Fresh {surface} did not dispatch once");
        }
        finally { _commands = original; }
    }

    private async Task TestCommonReturnAsync(NativeFrame menu)
    {
        var first = W1Scroll.W1Control(_boundScroll!, "300") ??
            throw new InvalidOperationException("Missing original Talk action");
        TestActionInterruption(first, menu, "common action");
        if (menu.Choices.Any(c => c.Value == "666" && c.Source?.Function == "INFO_TIMESTOP"))
        {
            var shortcut = W1Scroll.W1Control(_boundScroll!, "666");
            AssertNative(shortcut?.Text == "催眠", "Missing fixed command shortcut");
            TestActionInterruption(shortcut!, menu, "fixed shortcut");
            GD.Print("ERATW_W1_FIXED_SHORTCUT:PASS cancel=true drag=true enterOnce=true sameWait=true");
        }
        var grid = first.GetParent<GridContainer>();
        var port = grid.GetParent<ScrollContainer>();
        var prior = grid.CustomMinimumSize;
        var directory = W1Scroll.W1Directory!;
        try
        {
            // Extend only the scroll range. Keep the original button and command.
            grid.CustomMinimumSize = new Vector2(prior.X, port.Size.Y + 160);
            await WaitForLayout(3);
            first.GrabFocus();
            port.ScrollVertical = 150;
            await WaitForLayout(3);
            int offset = port.ScrollVertical;
            AssertNative(!port.GetGlobalRect().Intersects(first.GetGlobalRect()), "The first action must be clipped");
            PressW1Button(directory);
            await WaitForLayout();
            W1Key(Key.Escape);
            await WaitForLayout(3);
            AssertNative(directory.HasFocus() && W1InView(directory) && port.ScrollVertical == offset,
                $"Directory restored a clipped action: focus={FocusOwner?.Name} scroll={port.ScrollVertical}/{offset}");
            W1Key(Key.Enter);
            await WaitForLayout();
            AssertNative(W1Scroll.W1Directory == null && NextBridge.Latest?.SameInput(menu) == true &&
                NextBridge.Latest.Receipt == menu.Receipt, "Return activated a clipped choice");
            W1Key(Key.Escape);
            await WaitForLayout();
        }
        finally
        {
            port.ScrollVertical = 0;
            grid.CustomMinimumSize = prior;
        }
        await WaitForLayout(3);
    }

    private async Task TestW1LocateTargetAsync(NativeFrame menu)
    {
        var talk = W1Scroll.W1Category("交流");
        var move = W1Scroll.W1Category("移动");
        AssertNative(W1Scroll.W1Category("休憩").Disabled && W1Scroll.W1Category("日常").Disabled &&
            !talk.Disabled && !move.Disabled, $"Unexpected categories: talk={talk.Disabled} move={move.Disabled} {W1Scroll.W1CategoryTrace}");
        TestActionInterruption(move, menu, "movement tab");
        var center = move.GetGlobalRect().GetCenter();
        ReadingPointer(center, true);
        AssertNative(move.HasFocus(), "Move tab did not receive pointer down.");
        foreach (var point in new[] { Vector2.Zero, center })
        {
            using var drag = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                ButtonMask = MouseButtonMask.Left, Relative = point == center ? center : -center };
            GetViewport().PushInput(drag, true);
        }
        ReadingPointer(center, false);
        AssertNative(ScrollReady(), "Returning drag consumed the pending move wait.");
        await WaitForLayout();
        AssertNative(NextBridge.Latest?.SameInput(menu) == true && NextBridge.Latest.Receipt == menu.Receipt,
            "Returning drag submitted the move command.");
        talk.GrabFocus();
        W1Key(Key.Right);
        AssertNative(move.HasFocus(), "Right arrow stopped at an empty category.");
        W1Key(Key.Left);
        AssertNative(talk.HasFocus(), "Left arrow stopped at an empty category.");
        var group = W1Scroll.W1ActiveGroup;
        foreach (var (direction, expected) in new[] { (JoyButton.DpadRight, move), (JoyButton.DpadLeft, talk) })
        {
            foreach (bool down in new[] { true, false })
            {
                using var pad = new InputEventJoypadButton { ButtonIndex = direction, Pressed = down };
                GetViewport().PushInput(pad, true);
            }
            AssertNative(expected.HasFocus() && W1Scroll.W1ActiveGroup == group &&
                NextBridge.Latest?.SameInput(menu) == true && NextBridge.Latest.Receipt == menu.Receipt,
                $"Controller category navigation {direction} changed the active group or lost the wait.");
        }
        PressW1Button(talk);
        await WaitForLayout();
        TestActionInterruption(W1BoundButton(menu, "300"), menu, "directory action");
        TapShortcut(Key.F, ctrl: true);
        await WaitForLayout();
        var query = UiControl<LineEdit>(W1Scroll, "ScrollInput");
        AssertNative(query.HasFocus() && W1InView(query), "Ctrl+F did not focus the scroll lookup.");
        query.Text = "300";
        SendShortcut(Key.Enter, true);
        W1Key(Key.Escape);
        SendShortcut(Key.Enter, false);
        await WaitForLayout();
        AssertNative(!query.IsVisibleInTree() && W1Button("BetaAnswerToggle").HasFocus() &&
            ScrollReady() && NextBridge.Latest!.Receipt == menu.Receipt,
            "Escape failed to cancel a held lookup and restore its toggle.");
        TapShortcut(Key.F, ctrl: true);
        await WaitForLayout();
        AssertNative(query.HasFocus() && query.Text == "300", "Reopened lookup lost the draft.");
        W1Key(Key.Enter);
        await WaitForLayout();
        AssertNative(W1Scroll.W1ActiveCategory == "交流" && FocusOwner is Button hit && W1InView(hit) &&
            hit.HasMeta("native_value") && hit.GetMeta("native_value").AsString() == "300" &&
            NextBridge.Latest?.SameInput(menu) == true && NextBridge.Latest.Receipt == menu.Receipt,
            "Exact lookup left the active category or submitted a command.");
        W1Key(Key.Escape);
        await WaitForLayout();
        query.GrabFocus();
        async Task CheckFocusAsync()
        {
            await WaitForLayout();
            AssertNative(FocusOwner is Button card && W1InView(card) && !card.Disabled &&
                card.HasMeta("native_value") && card.GetMeta("native_value").AsString() == "1001" &&
                _overlays.Top == UiLayer.Menu && NextBridge.Latest?.SameInput(menu) == true &&
                NextBridge.Latest.Receipt == menu.Receipt, "Lookup did not focus the live target without submission.");
            W1Key(Key.Escape);
            await WaitForLayout();
            AssertNative(FocusOwner is Button origin && origin.Text == "切换对象" && W1InView(origin) &&
                NextBridge.Latest?.SameInput(menu) == true && NextBridge.Latest.Receipt == menu.Receipt,
                "Target group lost focus or changed the pending choice.");
        }
        query.Text = "1001";
        SendShortcut(Key.Enter, true);
        query.Text = "Gardener";
        SendShortcut(Key.Enter, false);
        AssertNative(query.HasFocus() && NextBridge.Latest?.SameInput(menu) == true,
            "Changing query during Enter moved focus.");
        SendShortcut(Key.Enter, true);
        SendShortcut(Key.Enter, true, echo: true);
        AssertNative(query.HasFocus(), "Holding Enter focused the result before release.");
        SendShortcut(Key.Enter, false);
        await CheckFocusAsync();
        TapShortcut(Key.F, ctrl: true);
        await WaitForLayout();
        query.Text = "1001";
        PressW1Button(W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.AccessibilityName == "定位选项"));
        await CheckFocusAsync();
        PressW1Button(W1Button("BetaAnswerToggle"));
        await WaitForLayout();
        PressW1Button(W1Scroll.W1Directory!);
        await WaitForLayout();
        var link = W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text.StartsWith("前往切换对象", StringComparison.Ordinal));
        PressW1Button(link);
        await CheckFocusAsync();
        var intent = W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == "意图");
        PressW1Button(intent);
        await WaitForLayout();
        var dialogue = UiControl<LineEdit>(W1Scroll, "DialogueInput");
        AssertNative(dialogue.HasFocus(), "Intent did not focus its editor.");
        dialogue.Text = "300";
        W1Key(Key.Tab);
        W1Key(Key.Tab);
        AssertNative(FocusOwner is Button { Text: "找行动" }, $"Intent Tab reached {FocusOwner?.Name}.");
        W1Key(Key.Enter);
        await WaitForLayout();
        AssertNative(!dialogue.IsVisibleInTree() && dialogue.Text == "300" &&
            W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
                .Any(b => b.IsVisibleInTree() && b.Text.StartsWith("定位 · ")) &&
            NextBridge.Latest!.SameInput(menu) && NextBridge.Latest.Receipt == menu.Receipt,
            "Intent search sent speech or failed to open the offline result.");
        dialogue.Clear();
        W1Key(Key.Escape);
        await WaitForLayout();
        AssertNative(W1Scroll.W1ActiveCategory == "行动" && W1Scroll.W1Directory != null &&
            ScrollReady(), $"Offline search did not return to actions: {W1Scroll.W1ActiveCategory} {FocusOwner?.Name}.");
        GD.Print("ERATW_W1_TARGET_LOOKUP:PASS exact=true enter=true directory=true sameWait=true returnFocus=true");
    }

    private static string? W1CaptureDirectory()
    {
        const string prefix = "--next-w1-capture-dir=";
        return OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal))
            ?[prefix.Length..];
    }

    private async Task CaptureW1SurfaceAsync(string? directory, string scene, Control anchor,
        ScrollContainer? scrolling = null)
    {
        if (directory is null) return;

        // Cases use the original W1 runner, never an arbitrary live game.
        var savedSize = GetWindow().Size;
        int savedScroll = scrolling?.ScrollVertical ?? 0;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            if (scrolling is not null)
            {
                scrolling.EnsureControlVisible(anchor);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var viewport = GetViewportRect();
            AssertModernTree();
            AssertNative(GetWindow().Size == size && viewport.Size == new Vector2(size.X, size.Y) &&
                W1InView(anchor),
                $"Capture {scene}: runtime window, viewport, or expected visible control did not match {size}.");
            using var image = GetViewport().GetTexture()?.GetImage();
            if (image is null || image.IsEmpty() || image.GetSize() != size)
                throw new InvalidOperationException($"Capture {scene}: rendered viewport did not return raw pixels at {size}.");
            byte[] png = image.SavePngToBuffer();
            if (png.Length == 0) throw new IOException("Godot did not encode the rendered viewport.");
            string name = $"{scene}-{size.X}x{size.Y}.png";
            using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, System.IO.FileAccess.Write);
            output.Write(png);
            GD.Print($"ERATW_W1_CAPTURE:PASS file={name} root={GetWindow().Size} viewport={viewport.Size} driver={DisplayServer.GetName()}");
        }
        GetWindow().Size = savedSize;
        await WaitForLayout(4);
        if (scrolling is not null) scrolling.ScrollVertical = savedScroll;
    }

    private static bool W1ObservedBackdrop => OS.GetCmdlineUserArgs().Contains("--next-w1-observed-backdrops");

    private async Task<Texture2D?> RequireW1BackdropAsync(NativeFrame frame, int width)
    {
        if (!W1ObservedBackdrop) return null;
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        var sky = W1Scroll.W1Sky;
        while (sky.Texture?.GetWidth() != width && deadline.Elapsed.TotalSeconds < 3)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(sky.Texture?.GetWidth() == width && (Exploring || W1Scroll.HasBackdrop) &&
            _shown?.RequestId == frame.RequestId && NextBridge.Latest?.RequestId == frame.RequestId &&
            _shown.SessionId == frame.SessionId, "The observed location did not load in the scroll at the current wait.");
        return sky.Texture;
    }

    private async Task TestW1ArrivalRevealAsync(NativeFrame frame, Texture2D? art)
    {
        if (art is null) return;
        var atlas = FindChild("AtlasSceneImage", true, false) as TextureRect;
        var people = FindChild("PeopleSceneImage", true, false) as TextureRect;
        float opacity = W1Scroll.W1Sky.SelfModulate.A;
        AssertNative(opacity > 0 && opacity < 1 && W1Scroll.HasBackdrop &&
            ReferenceEquals(W1Scroll.W1Sky.Texture, art) && ReferenceEquals(atlas?.Texture, art) &&
            ReferenceEquals(people?.Texture, art) && Mathf.IsEqualApprox(atlas!.SelfModulate.A, opacity) &&
            Mathf.IsEqualApprox(people!.SelfModulate.A, opacity),
            $"The actual destination did not reveal one verified texture across three surfaces (alpha {opacity}).");
        var limit = System.Diagnostics.Stopwatch.StartNew();
        while (W1Scroll.W1Sky.SelfModulate.A < 1 && limit.Elapsed.TotalSeconds < 2)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(W1Scroll.W1Sky.SelfModulate.A == 1 && atlas!.SelfModulate.A == 1 &&
            people!.SelfModulate.A == 1 && NextBridge.Latest?.RequestId == frame.RequestId &&
            NextBridge.Latest?.Receipt == frame.Receipt && W1Scroll.W1Location.Text == "Riverside",
            "The reveal did not settle, or delayed the native position or input.");
        GD.Print("ERATW_W1_BACKDROP_REVEAL:PASS sameTexture=true surfaces=3 sameInput=true");
    }

    private void RequireW1SharedBackdrop(string node, Texture2D? expected)
    {
        if (!W1ObservedBackdrop) return;
        var art = FindChild(node, true, false) as TextureRect;
        AssertNative(expected is not null && art is not null &&
            art.IsVisibleInTree() && ReferenceEquals(art.Texture, expected),
            node + " did not keep the same observed texture object as reading.");
    }

    private static bool W1OriginalPortrait => OS.GetCmdlineUserArgs().Contains("--next-w1-original-portrait");

    private void RequireW1Portrait(bool inspected, NativeFrame frame)
    {
        var stage = _worldRoster!.FindChild("PortraitStage", true, false) as NextPortraitStage;
        var context = _worldRoster.FindChild("PeopleInspectionContext", true, false) as Label;
        bool shown = inspected && W1OriginalPortrait;
        AssertNative(stage is not null && stage.IsVisibleInTree() == shown &&
            (!shown || (stage.CompositionBounds == new Rect2(0, -12, 296, 495) &&
                stage.MouseFilter == MouseFilterEnum.Ignore &&
                context?.Text.Contains("原创立绘样例", StringComparison.Ordinal) == true)) &&
            NextBridge.Latest?.SessionId == frame.SessionId && NextBridge.Latest.RequestId == frame.RequestId,
            "Original W1 portrait must belong only to the visibly inspected fixture person without consuming input.");
    }

    private async Task TestW1PortraitLayoutAsync(NativeFrame frame)
    {
        if (!W1OriginalPortrait) return;
        var stage = (Control)_worldRoster!.FindChild("PortraitStage", true, false)!;
        var art = (Control)_worldRoster.FindChild("PeopleSceneImage", true, false)!;
        var dossier = (Control)_worldRoster.FindChild("PeopleDossier", true, false)!;
        var before = GetWindow().Size;
        foreach (var (size, compact) in new[] { (new Vector2I(1280,720), false), (new Vector2I(720,600), true) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            int oldScroll = _worldScroll.ScrollVertical;
            _worldScroll.EnsureControlVisible(stage);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var scene = art.GetGlobalRect();
            var facts = dossier.GetGlobalRect();
            AssertNative(GetWindow().Size == size && scene.Grow(1).Encloses(stage.GetGlobalRect()) &&
                GetViewportRect().Grow(1).Encloses(stage.GetGlobalRect()) &&
                scene.Size.Y >= (compact ? 180 : 290) &&
                (compact ? scene.End.Y <= facts.Position.Y : scene.End.X <= facts.Position.X),
                $"Original portrait layout compromised the visible character stage at {size}.");
            RequireW1Portrait(true, frame);
            _worldScroll.ScrollVertical = oldScroll;
        }
        GetWindow().Size = before;
        await WaitForLayout(4);
    }

    private static bool W1BufferedPersonOutput =>
        OS.GetCmdlineUserArgs().Contains("--next-w1-buffered-person-output");

    private void RequireW1UnattributedPersonOutput(NativeFrame frame)
    {
        string look = W1BufferedPersonOutput ? "Original visitor appearance evidence." :
            "The gardener wears a plain coat and carries a watering can.";
        string equipment = W1BufferedPersonOutput ? "Original visitor equipment evidence." : "Equipment: plain coat.";
        var visibleLines = string.Join("\n", _screen.Select(row => row.Raw));
        AssertNative(visibleLines.Contains(look, StringComparison.Ordinal) &&
            visibleLines.Contains(equipment, StringComparison.Ordinal),
            "Unbound person output did not remain available in the observed screen.");
        AssertNative(FindChild("ObservedPersonAppearance", true, false) is not Control { Visible: true } &&
            FindChild("EquipmentObservationToggle", true, false) is not Control { Visible: true } &&
            NextBridge.Latest is { } live && live.SessionId == frame.SessionId && live.RequestId == frame.RequestId &&
            live.Receipt == frame.Receipt,
            "Unverified native lines were assigned to a modern person card or the original wait changed.");
    }

    private void VerifyW1PersonText(NativeFrame frame)
    {
        EnsureW1Reading();
        string look = W1BufferedPersonOutput ? "Original visitor appearance evidence." :
            "The gardener wears a plain coat and carries a watering can.";
        string equipment = W1BufferedPersonOutput ? "Original visitor equipment evidence." : "Equipment: plain coat.";
        var scroll = W1Scroll;
        bool ContainsBoth(string text) => text.Contains(look, StringComparison.Ordinal) &&
            text.Contains(equipment, StringComparison.Ordinal);
        bool opened = !ContainsBoth(scroll.W1VisibleText);
        if (opened) PressW1Button(W1Button("ScrollMessages"));
        AssertNative(ContainsBoth(scroll.W1VisibleText) &&
            (ContainsBoth(scroll.W1CurrentMessage) || ContainsBoth(scroll.Passage.Text)) &&
            NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
            "The current appearance and equipment reports were not accessible on the scroll.");
        if (opened) W1Key(Key.Escape);
    }

    private async Task TestW1NativeMenuScopeAsync(NativeFrame frame, string inspectedId)
    {
        AssertNative(_worldPage == WorldPage.People && _worldRoster?.IsVisibleInTree() == true &&
            _worldRoster?.InspectedId == inspectedId && NextBridge.Latest?.RequestId == frame.RequestId &&
            NextBridge.Latest?.Receipt == frame.Receipt,
            "The modern people page lost the same-wait inspected person.");
        var old = GetWindow().Size;
        GetWindow().Size = new Vector2I(720, 600);
        await WaitForLayout(4);
        var toggle = W1Button("OtherNativeOptions");
        PressW1Button(toggle);
        var scope = FindChild("OtherNativeOptionScope", true, false) as Label;
        AssertNative(scope?.IsVisibleInTree() == true && scope.Text.Contains("当前行动 · 仅查看", StringComparison.Ordinal) &&
            scope.Text.Contains("查看人物不会切换互动目标", StringComparison.Ordinal) &&
            _worldRoster?.InspectedId == inspectedId &&
            NextBridge.Latest is { } live && live.SessionId == frame.SessionId && live.RequestId == frame.RequestId &&
            live.Receipt == frame.Receipt && live.Region?.People.Single(p => p.IsTarget).Name == "Gardener",
            "At 720x600 the menu must name its scope while Visitor is inspected and Gardener remains the target.");
        PressW1Button(toggle);
        GetWindow().Size = old;
        GD.Print("ERATW_W1_NATIVE_OPTION_SCOPE:PASS viewedNotTarget=true narrow=true noCommit=true");
    }

    private async Task TestW1OtherNativeOptionsAsync(NativeFrame frame, string? capture)
    {
        var toggle = W1Button("OtherNativeOptions");
        var list = FindChild("OtherNativeOptionsList", true, false) as VBoxContainer;
        AssertNative(list is not null && !list.IsVisibleInTree(), "Original actions need a closed, keyboard-browsable tray.");
        var entrySize = GetWindow().Size;
        GetWindow().Size = new Vector2I(720, 600);
        _worldScroll.ScrollVertical = 0;
        await WaitForLayout(4);
        AssertNative(_worldScroll.GetGlobalRect().Grow(1).Encloses(toggle.GetGlobalRect()),
            "The original menu preview entry was below the visible narrow people view.");
        PressW1Button(toggle);
        await WaitForLayout(4);
        var firstOption = list!.GetChildren().OfType<Button>().First();
        var visible = _worldScroll.GetGlobalRect().Grow(1);
        var art = (Control)_worldRoster!.FindChild("PeopleSceneImage", true, false)!;
        var open = W1Button("OpenObservedNativeOptions");
        float firstY = firstOption.GetGlobalRect().Position.Y, firstBottom = firstOption.GetGlobalRect().End.Y;
        AssertNative(_worldScroll.ScrollVertical == 0 && visible.Encloses(firstOption.GetGlobalRect()) &&
            visible.Encloses(open.GetGlobalRect()) && toggle.HasFocus() && !art.IsVisibleInTree() &&
            _departureStatus.IsVisibleInTree() && GetViewportRect().Encloses(_departureStatus.GetGlobalRect()) &&
            _departureStatus.Text.Contains("正在查看：", StringComparison.Ordinal) &&
            _departureStatus.Text.Contains("当前互动目标：", StringComparison.Ordinal) &&
            NextBridge.Latest?.SessionId == frame.SessionId && NextBridge.Latest?.RequestId == frame.RequestId &&
            NextBridge.Latest?.DecisionId == frame.DecisionId && NextBridge.Latest?.Receipt == frame.Receipt,
            $"W1_COMPACT_ACTION_FIRST_VIEW: first option {firstOption.GetGlobalRect()}, viewport {visible}, scroll {_worldScroll.ScrollVertical}.");
        foreach (var down in new[] { true, false })
            GetWindow().PushInput(new InputEventKey { Keycode = Key.Tab, Pressed = down }, true);
        AssertNative(open.HasFocus(), "Tab from the compact disclosure must reach the original-menu action.");
        foreach (var down in new[] { true, false })
            GetWindow().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = down }, true);
        AssertNative(toggle.HasFocus() && art.IsVisibleInTree() && !list.IsVisibleInTree() &&
            NextBridge.Latest?.DecisionId == frame.DecisionId && NextBridge.Latest?.Receipt == frame.Receipt,
            "Closing the compact actions must restore the art and focus without input.");
        GD.Print($"ERATW_W1_COMPACT_ACTION_FIRST_VIEW:PASS unscrolled=true firstAction=true identity=true focus=true artRestored=true sameWait=true firstTop={firstY} firstBottom={firstBottom}");
        GetWindow().Size = entrySize;
        var inspected = _worldRoster?.InspectedId;
        PressW1Button(toggle);
        var rows = list!.GetChildren().OfType<Button>().ToArray();
        var save = rows.SingleOrDefault(row => row.Text.StartsWith("Save  ·  ", StringComparison.Ordinal));
        var load = rows.Single(row => row.Text.StartsWith("Load  ·  ", StringComparison.Ordinal));
        AssertNative(list.IsVisibleInTree() && save is not null &&
            !rows.Any(row => row.Text.StartsWith("Talk  ·  ", StringComparison.Ordinal)) &&
            NextBridge.Latest?.RequestId == frame.RequestId && NextBridge.Latest?.Receipt == frame.Receipt,
            "The action tray did not retain the exact observed options and same native wait.");
        PressW1Button(save!);
        var detail = FindChild("OtherNativeOptionDetail", true, false) as Label;
        AssertNative(save!.ButtonPressed && !load.ButtonPressed && detail is not null &&
            detail.Text.Contains("Save", StringComparison.Ordinal) &&
            detail.Text.Contains("尚未确认", StringComparison.Ordinal),
            "Original Save preview did not show its actual unconfirmed state.");
        PressW1Button(load);
        PresentOtherNativeOptions(); // Repaint the same real VM wait without submitting.
        AssertNative(!save.ButtonPressed && load.ButtonPressed && load.HasFocus() &&
            detail!.Text.Contains("Load", StringComparison.Ordinal) &&
            NextBridge.Latest?.RequestId == frame.RequestId && NextBridge.Latest?.Receipt == frame.Receipt,
            "Repainting the same wait lost focus or inspecting Load submitted native input.");
        var originalSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            AssertNative(load.HasFocus() && load.ButtonPressed && load.Size.X <= _worldShell.Size.X &&
                NextBridge.Latest?.RequestId == frame.RequestId,
                "Resizing the action tray lost selection, focus, or the native wait.");
        }
        GetWindow().Size = originalSize;
        using var escapeDown = new InputEventKey { Keycode = Key.Escape, Pressed = true };
        using var escapeUp = new InputEventKey { Keycode = Key.Escape, Pressed = false };
        GetWindow().PushInput(escapeDown, true);
        GetWindow().PushInput(escapeUp, true);
        AssertNative(_worldPage == WorldPage.People && _worldRoster?.InspectedId == inspected &&
            !list.IsVisibleInTree() && !toggle.ButtonPressed && toggle.HasFocus() &&
            !load.ButtonPressed && NextBridge.Latest?.RequestId == frame.RequestId &&
            NextBridge.Latest?.Receipt == frame.Receipt,
            "Escape from the original menu preview did not close only the tray and restore the disclosure focus.");
        PressW1Button(toggle);
        PressW1Button(load);
        await CaptureW1SurfaceAsync(capture, "options", load, _worldScroll);
        PressW1Button(W1Button("OpenObservedNativeOptions"));
        AssertNative(W1Reading &&
            W1ScrollFocus && NextBridge.Latest?.SessionId == frame.SessionId &&
            NextBridge.Latest?.RequestId == frame.RequestId && NextBridge.Latest?.Receipt == frame.Receipt,
            "Returning to actual game actions must not send a command.");
        VerifyW1PersonText(frame);
        await TestCommonReturnAsync(frame);
        OpenW1Atlas();
        PressW1Button(_worldPeople);
        AssertNative(_worldPage == WorldPage.People && _worldHeading.HasFocus() &&
            _worldRoster?.InspectedId == inspected && _confirmConversation.IsVisibleInTree() && !list.IsVisibleInTree() &&
            NextBridge.Latest?.RequestId == frame.RequestId &&
            NextBridge.Latest?.DecisionId == frame.DecisionId && NextBridge.Latest?.Receipt == frame.Receipt,
            "Reopening people did not preserve the same inspected person and input.");
        PressW1Button(toggle);
        AssertNative(!list!.GetChildren().OfType<Button>().Any(r => r.ButtonPressed),
            "An inspected action reappeared after handing control to the original menu.");
        PressW1Button(toggle);
        GD.Print("ERATW_W1_NATIVE_OPTIONS:PASS explicitLabels=true previewRows=true focusStable=true sameWait=true focusReturned=true noCommit=true entryInView=true escapeScoped=true");
    }

    private static bool W1DenseAtlas => OS.GetCmdlineUserArgs().Contains("--next-w1-dense-atlas");

    private async Task TestW1CrowdedAtlasAsync(NativeFrame map, Button river)
    {
        var reed = W1Button("Map_0_23");
        var zoom = W1Button("AtlasFocus");
        GetWindow().Size = new Vector2I(720, 600);
        await WaitForLayout(4);
        AssertNative(river.GetGlobalRect().Intersects(reed.GetGlobalRect()) &&
            !river.IsVisibleInTree() && !reed.IsVisibleInTree() &&
            river.FocusMode == Control.FocusModeEnum.None && reed.FocusMode == Control.FocusModeEnum.None,
            "Different native exits became overlapping hit targets in the overview.");
        var reedChoice = map.Region!.Candidates.Single(c => c.Kind == "exit" && c.Value == "23");
        var reedRow = W1Button($"List_native_{reedChoice.ChoiceIndex}");
        reedRow.GrabFocus();
        AssertNative(reedRow.HasFocus() && !reedRow.Disabled,
            "Crowded atlas exits became inaccessible through the actual candidate list.");
        PressW1Button(zoom);
        await WaitForLayout(2);
        AssertNative(river.IsVisibleInTree() && reed.IsVisibleInTree() &&
            !river.GetGlobalRect().Intersects(reed.GetGlobalRect()),
            $"The actual cell centers did not recover separate hit targets in the nearby view. " +
            $"zoom={zoom.ButtonPressed}, focus={zoom.HasFocus()}, " +
            $"chart={((Control)river.GetParent()).GetGlobalRect()}, " +
            $"river={river.GetGlobalRect()}/{river.IsVisibleInTree()}, " +
            $"reed={reed.GetGlobalRect()}/{reed.IsVisibleInTree()}.");
        PressW1Button(zoom);
        AssertNative(!river.IsVisibleInTree() && !reed.IsVisibleInTree() && reedRow.IsVisibleInTree() &&
            NextBridge.Latest?.DecisionId == map.DecisionId && NextBridge.Latest?.Receipt == map.Receipt &&
            !_depart.IsVisibleInTree(), "A crowded zoom round trip selected or submitted an exit.");
        GD.Print("ERATW_W1_ATLAS_CROWD:PASS nativeAdjacent=true listFocus=true zoomRestores=true noCommit=true");
    }

    private async Task TestW1SelectedLandmarkAsync(NativeFrame frame, Control chart, Control current, Button marker)
    {
        var label = FindChild("SelectedAtlasLandmark", true, false) as Label;
        AssertNative(label is not null, "No selected landmark annotation on original map.");
        var bubble = (Control)label!.GetParent();
        var originalSize = GetWindow().Size;
        bool dense = W1DenseAtlas;
        var zoom = W1Button("AtlasFocus");
        if (dense)
        {
            AssertNative(!bubble.IsVisibleInTree() && !marker.IsVisibleInTree() && _depart.IsVisibleInTree(),
                "A crowded landmark annotation covered the original chart.");
            PressW1Button(zoom);
        }
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            var box = bubble.GetGlobalRect();
            AssertNative(bubble.IsVisibleInTree() && label.Text == "Riverside" &&
                chart.GetGlobalRect().Encloses(box) && !marker.GetGlobalRect().Intersects(box) &&
                !current.GetGlobalRect().Intersects(box) && bubble.MouseFilter == MouseFilterEnum.Ignore &&
                WorkbenchSurface.Contrast(label.GetThemeColor("font_color"),
                    ((StyleBoxFlat)bubble.GetThemeStylebox("panel")).BgColor) >= 4.5 &&
                !chart.GetChildren().OfType<Button>().Any(button => button.IsVisibleInTree() &&
                    button.GetGlobalRect().Intersects(box)) &&
                NextBridge.Latest?.SessionId == frame.SessionId &&
                NextBridge.Latest?.DecisionId == frame.DecisionId && NextBridge.Latest?.Receipt == frame.Receipt &&
                _depart.IsVisibleInTree(),
                $"The selected observed place wasn't annotated safely at {size}.");
        }
        if (dense) PressW1Button(zoom);
        GetWindow().Size = originalSize;
        await WaitForLayout(4);
        GD.Print("ERATW_W1_ATLAS_LANDMARK:PASS observedName=true noOverlap=true twoSizes=true sameDecision=true");
    }

    private async Task TestW1AtlasFocusAsync(NativeFrame map, Control chart, Control current, Button exit)
    {
        var zoom = FindChild("AtlasFocus", true, false) as Button;
        AssertNative(zoom?.IsVisibleInTree() == true, "Observed map has no independent nearby view.");
        var far = W1Button("Map_0_99");
        bool cropped = false;
        var original = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            await WaitForLayout(4);
            var overview = current.GetGlobalRect();
            PressW1Button(zoom!);
            await WaitForLayout(2);
            var live = NextBridge.Latest;
            var bounds = chart.GetGlobalRect();
            AssertNative(zoom!.ButtonPressed && !_depart.Disabled && _depart.IsVisibleInTree() &&
                live is not null && live.DecisionId == map.DecisionId && live.Region?.Current?.Room == 53 && live.Receipt == map.Receipt,
                "Atlas view changed the inspected route or submitted native input.");
            AssertNative(Math.Abs(current.GetGlobalRect().GetCenter().X - bounds.GetCenter().X) <= 2 &&
                current.GetGlobalRect().Position.DistanceTo(overview.Position) > 3 &&
                (!exit.IsVisibleInTree() || bounds.Encloses(exit.GetGlobalRect())),
                $"Nearby view did not center the real current cell or clipped a clickable exit at {size}.");
            cropped |= !far.IsVisibleInTree();
            AssertNative((exit.IsVisibleInTree() || exit.FocusMode == Control.FocusModeEnum.None) &&
                (far.IsVisibleInTree() || far.FocusMode == Control.FocusModeEnum.None),
                "A cropped map marker can steal keyboard focus from the usable list.");
            PressW1Button(zoom);
            await WaitForLayout(2);
            AssertNative(!zoom.ButtonPressed && exit.IsVisibleInTree() && exit.FocusMode != Control.FocusModeEnum.None &&
                far.IsVisibleInTree() && far.FocusMode != Control.FocusModeEnum.None &&
                current.GetGlobalRect().IsEqualApprox(overview) && _depart.IsVisibleInTree(),
                "Returning to overview did not restore the route marker and selected exit.");
        }
        GetWindow().Size = original;
        AssertNative(cropped, "The real far marker never left the cropped map.");
        GD.Print("ERATW_W1_ATLAS_FOCUS:PASS authoredCells=true decisionUnchanged=true exitSelectionPreserved=true offscreenNotFocusable=true");
    }

    private async Task TestW1AtlasBrowseReturnAsync(NativeFrame original, Button exit)
    {
        var priorSize = GetWindow().Size;
        GetWindow().Size = new Vector2I(720, 520);
        await WaitForLayout(4);
        PressW1Button(exit);
        var scrollbar = _worldScroll.GetVScrollBar();
        int dwell = Math.Min(64, (int)(scrollbar.MaxValue - scrollbar.Page));
        AssertNative(dwell > 16, $"Original compact route view did not need scrolling: {scrollbar.MaxValue}/{scrollbar.Page}.");
        _worldScroll.ScrollVertical = dwell;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(_worldScroll.ScrollVertical == dwell && _depart.IsVisibleInTree(),
            "The original route was not inspected at a distinct scroll position.");

        PressW1Button(W1Button("WorldPeople"));
        await WaitForLayout(3);
        PressW1Button(W1Button("WorldBack"));
        await WaitForLayout(4);
        AssertNative(_worldPage == WorldPage.Atlas && _worldScroll.ScrollVertical == dwell &&
            _worldPeople.HasFocus() && !_depart.IsVisibleInTree() && _exitIntent is null &&
            NextBridge.Latest?.SessionId == original.SessionId && NextBridge.Latest?.DecisionId == original.DecisionId &&
            NextBridge.Latest?.Receipt == original.Receipt,
            $"Read-only people visit lost atlas scroll {dwell}→{_worldScroll.ScrollVertical} or revived an old departure.");

        GetWindow().Size = new Vector2I(720, 420);
        await WaitForLayout(4);
        _worldScroll.ScrollVertical = (int)scrollbar.MaxValue;
        await WaitForLayout();
        var person = FindChild("AtlasPeopleEntries", true, false)!.GetChildren().OfType<Button>().First();
        AssertNative(!ChoiceVisibility.Readable(_worldScroll, person), "Atlas bookmark fixture did not clip the first person.");
        PressW1Button(_worldPeople);
        await WaitForLayout();
        PressW1Button(W1Button("WorldBack"));
        person.GrabFocus();
        await WaitForLayout(4);
        AssertNative(person.HasFocus() && ChoiceVisibility.Readable(_worldScroll, person) &&
            NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
            "Late atlas scroll restoration covered a newly focused person.");
        PressW1Button(W1Button("WorldBack"));
        await WaitForFreshW1TimedMapAsync(original);
        OpenW1Atlas();
        await WaitForLayout(4);
        AssertNative(_worldScroll.ScrollVertical == 0 && !_depart.IsVisibleInTree(),
            "A new map visit from reading reused a temporary atlas scroll bookmark.");
        _worldScroll.ScrollVertical = dwell;
        PressW1Button(W1Button("WorldPeople"));
        GetWindow().Size = new Vector2I(720, 580);
        await WaitForLayout(4);
        PressW1Button(W1Button("WorldBack"));
        await WaitForLayout(4);
        AssertNative(_worldScroll.ScrollVertical == 0 && !_depart.IsVisibleInTree() &&
            NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
            "A map with changed viewport dimensions used an outdated scroll bookmark.");
        GetWindow().Size = priorSize;
        await WaitForLayout(4);
        GD.Print("ERATW_W1_ATLAS_BROWSE_RETURN:PASS scroll=true focus=true sameDecision=true noInput=true noOldConfirm=true newEntryTop=true resizedTop=true");
    }

    private async Task TestW1LiveSceneRailAsync(NativeFrame pause, Texture2D? riverArt)
    {
        EnsureW1Reading();
        var scroll = W1Scroll;
        var originalSize = GetWindow().Size;
        var passage = scroll.Passage;
        if (passage.VisibleCharacters >= 0) PressW1Button(scroll.W1Reveal);
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600),
            new Vector2I(720, 420), new Vector2I(920, 420) })
        {
            await ResizeW1ScrollAsync(size);
            AssertNative(W1InView(scroll.Paper) && W1InView(passage) && W1InView(scroll.W1Location) &&
                scroll.W1Location.Text == "Riverside" && W1ScrollFocus &&
                NextBridge.Latest?.SameInput(pause) == true && NextBridge.Latest.Receipt == pause.Receipt,
                $"Dialogue lost the current place, passage, focus or same input at {size}.");
            if (riverArt is not null)
                AssertNative(scroll.HasBackdrop && ReferenceEquals(scroll.W1Sky.Texture, riverArt) &&
                    scroll.W1Sky.MouseFilter == MouseFilterEnum.Ignore &&
                    scroll.W1Sky.GetGlobalRect().Grow(1).Encloses(scroll.GetGlobalRect()),
                    $"The observed background stopped covering the scroll at {size}.");
            if (size.Y != 600) continue;
            var bounds = passage.GetGlobalRect();
            int previous = passage.GetThemeFontSize("normal_font_size");
            scroll.ZoomReading(1);
            await WaitForLayout(2);
            AssertNative(passage.GetThemeFontSize("normal_font_size") > previous &&
                passage.GetGlobalRect().IsEqualApprox(bounds) && W1InView(passage) &&
                NextBridge.Latest?.SameInput(pause) == true, "Zooming changed the hit area or consumed the wait.");
            scroll.ZoomReading(-1);
            await WaitForLayout(2);
            AssertNative(passage.GetThemeFontSize("normal_font_size") == previous && W1ScrollFocus,
                "The compact scroll failed to restore text size and focus.");
        }
        await ResizeW1ScrollAsync(originalSize);
        GD.Print($"ERATW_W1_LIVE_SCENE:PASS artwork={riverArt is not null} compactAt600=true shortWindows=true largeType=true sameInput=true");
    }

    private async Task<NativeFrame> TestW1SpeakerStageAsync(NativeFrame firstWait)
    {
        var scroll = W1Scroll;
        var old = GetWindow().Size;
        await ResizeW1ScrollAsync(new Vector2I(1280, 720));
        AssertNative(!W1SpeakingPortrait.IsVisibleInTree() && !scroll.Speaker.IsVisibleInTree() &&
            W1InView(scroll.Paper) && W1InView(scroll.Passage) &&
            firstWait.Region?.People.Any(person => person.Number == 2) != true &&
            !scroll.Passage.Text.Contains("〔角色发言 · ", StringComparison.Ordinal),
            "An offstage authored speaker was replaced by the current target.");
        await AdvanceW1ReadingAsync(firstWait);
        var second = await WaitFor(f => f.SessionId == firstWait.SessionId && f.RequestId >= 0 &&
            f.RequestId != firstWait.RequestId && f.FunctionName == "COM300" && f.InputType == "EnterKey");
        await WaitForPresentationAsync(second);
        await WaitForLayout(4);
        var portrait = W1SpeakingPortrait;
        AssertNative(_worldRoster?.FindChild("PortraitStage", true, false) is NextPortraitStage dossier &&
            portrait.SharesLoadedOriginalWith(dossier) && NextBridge.Latest?.SameInput(second) == true,
            "The dossier and speaking stage must share the same decoded original artwork.");
        GD.Print("ERATW_W1_PORTRAIT_SHARED:PASS onePackage=true sameWait=true");
        const string line = "I will keep the lantern lit by the river.";
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(1440, 900), new Vector2I(720, 600) })
        {
            await ResizeW1ScrollAsync(size);
            AssertNative(W1InView(portrait) && portrait.Size.Y >= 650 && portrait.Size.X >= 160 &&
                portrait.MouseFilter == MouseFilterEnum.Ignore && W1InView(scroll.Speaker) &&
                scroll.Speaker.MouseFilter == MouseFilterEnum.Ignore && scroll.Speaker.Text == "Gardener" &&
                !portrait.GetGlobalRect().Intersects(scroll.Speaker.GetGlobalRect()) &&
                !portrait.GetGlobalRect().Intersects(scroll.W1Location.GetGlobalRect()) &&
                W1InView(scroll.Passage) && scroll.Passage.Text.Contains(line, StringComparison.Ordinal) &&
                scroll.Passage.Text.Split("〔角色发言 · ", StringSplitOptions.None).Length <= 2 &&
                NextBridge.Latest?.SameInput(second) == true && NextBridge.Latest.Receipt == second.Receipt,
                $"The source-bound speaker or its noninteractive scene was lost at {size}.");
        }
        var roles = W1Scroll.FindChild("LiveRoleToggle", true, false) as Button ?? throw new InvalidOperationException("Missing scroll role control.");
        PressW1Button(roles);
        AssertNative(!portrait.IsVisibleInTree() && !scroll.Speaker.IsVisibleInTree() &&
            !scroll.Passage.Text.Contains("〔角色发言 · ", StringComparison.Ordinal) &&
            scroll.Passage.Text.Contains(line, StringComparison.Ordinal) && NextBridge.Latest?.SameInput(second) == true,
            "Raw view retained a speaker identity, lost original dialogue or changed the wait.");
        PressW1Button(roles);
        await ResizeW1ScrollAsync(old);
        AssertNative(W1InView(portrait) && W1InView(scroll.Speaker) && scroll.Speaker.Text == "Gardener",
            "Restoring the role view did not restore the exact portrait and name.");
        GD.Print("ERATW_W1_SPEAKER_STAGE:PASS unmatchedHidden=true exactSpeaker=true compactScroll=true sameWait=true portraitBudget=true");
        return second;
    }

    private void SetW1Motion(NativeFrame frame, bool reduced)
    {
        EnsureW1Reading();
        var scroll = W1Scroll;
        PressW1Button(scroll.W1Settings);
        AssertNative(W1InView(scroll.W1QuickMotion), "The quick motion preference was not visible.");
        if (scroll.W1Still != reduced) PressW1Button(scroll.W1QuickMotion);
        W1Key(Key.Escape);
        AssertNative(scroll.W1Still == reduced && ReduceMotion == reduced && !scroll.BetaLayerVisible &&
            NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
            "The scroll motion setting did not reach the scene or changed the current input.");
    }

    private void TestW1ReducedMotion(NativeFrame frame)
    {
        if (!W1OriginalPortrait) return;
        var stage = (NextPortraitStage)_worldRoster!.FindChild("PortraitStage", true, false)!;
        AssertNative(stage.IsVisibleInTree() && stage.IsProcessing(), "The default original portrait did not animate.");
        foreach (var reduced in new[] { true, false })
        {
            LeaveW1WorldForReading();
            SetW1Motion(frame, reduced);
            ReturnW1ToPeople(frame);
            AssertNative(stage.IsVisibleInTree() && stage.IsProcessing() != reduced &&
                NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
                "The same inspected portrait did not respect the motion preference.");
        }
        GD.Print("ERATW_W1_REDUCED_MOTION:PASS immediate=true restored=true settingsReopened=true sameInput=true");
    }

    private async Task TestW1DiagnosticsAsync(NativeFrame frame)
    {
        var system = UiControl<Button>(W1Scroll, "ScrollSystem");
        PressW1Button(system);
        await WaitForLayout();
        PressW1Button(UiControl<Button>(_tools, "SystemDiagnostics"));
        await WaitForLayout();
        var back = UiControl<Button>(_diagnosticSheet, "SheetBack");
        AssertNative(_overlays.Top == UiLayer.Diagnostic && !_tools.Visible && _diagnostics.IsVisibleInTree() &&
            W1InView(_state) && W1InView(back) && back.HasFocus() && !ScrollReady(),
            $"Runtime diagnostics not modal: top={_overlays.Top}, focus={FocusOwner?.Name}, state={_state.GetGlobalRect()}.");
        W1Key(Key.F10);
        await WaitForLayout();
        await CancelFromController();
        AssertNative(_privacy && !_diagnostics.IsVisibleInTree() && !ScrollReady(), "Privacy exposed diagnostics.");
        W1Key(Key.F10);
        await WaitForLayout();
        AssertNative(_diagnostics.IsVisibleInTree() && back.HasFocus() && !ScrollReady(),
            "Diagnostics lost safe focus after privacy.");
        W1Key(Key.Tab);
        await WaitForLayout();
        AssertNative(_stop.HasFocus() && W1InView(_stop), "Tab escaped the diagnostic panel.");
        W1Key(Key.Enter);
        await WaitForLayout();
        AssertNative(_overlays.Top == UiLayer.Confirmation && UiControl<Button>(_confirm, "SheetBack").HasFocus(),
            "Stop bypassed confirmation.");
        await CancelFromController();
        AssertNative(_overlays.Top == UiLayer.Diagnostic && _stop.HasFocus() && !ScrollReady(),
            "Controller cancel closed more than the confirmation.");
        W1Key(Key.Escape);
        await WaitForLayout();
        AssertNative(!SheetOpen && system.HasFocus() && ScrollReady() &&
            NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
            $"Diagnostics lost the system opener or changed the wait: top={_overlays.Top}, focus={FocusOwner?.Name}.");
        GD.Print("ERATW_W1_DIAGNOSTICS:PASS modal=true privacy=true cancel=true focus=true sameWait=true");
    }

    private async Task TestW1SessionGameAudioAsync(NativeFrame frame)
    {
        int master = AudioServer.GetBusIndex("Master");
        AssertNative(master >= 0, "The Godot host did not expose its game mix.");
        bool initial = AudioServer.IsBusMute(master);
        float gain = AudioServer.GetBusVolumeDb(master);
        var mute = W1Scroll.W1Sound;
        foreach (bool muted in new[] { !initial, initial })
        {
            AssertNative(W1InView(mute), "The scroll mute control was not visible.");
            PressW1Button(mute);
            AssertNative(AudioServer.IsBusMute(master) == muted && AudioServer.GetBusVolumeDb(master) == gain &&
                NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
                "The mute control changed gain, advanced the game or failed to update the Master bus.");
        }
        void CheckManualMute(bool expected)
        {
            AssertNative(ReadGameMute() == expected && AudioServer.IsBusMute(master) == expected &&
                mute.Text == (expected ? "静音开" : "静音关") &&
                mute.TooltipText == (expected ? "游戏已静音" : "游戏声音已开启") &&
                mute.AccessibilityName == (expected ? "开声" : "静音") &&
                AudioServer.GetBusVolumeDb(master) == gain && NextBridge.Latest?.SameInput(frame) == true &&
                NextBridge.Latest.Receipt == frame.Receipt,
                $"Manual mute stale: expected={expected}, actual={ReadGameMute()}, label={mute.Text}");
        }
        ToggleSettings();
        _drawer.SelectPage(1);
        await WaitForLayout(4);
        PressW1Button(UiControl<Button>(_drawer, "BackendMute"));
        var remembered = UiControl<Button>(_drawer, "BackendScrollMute");
        remembered.GrabFocus();
        await WaitForLayout(4);
        foreach (var next in new[] { true, false })
        {
            PressW1Button(remembered);
            await WaitForLayout();
            using var prefs = new ConfigFile();
            AssertNative(prefs.Load(PlayerSettingPath("next-scroll.cfg")) == Error.Ok &&
                prefs.HasSectionKey("sound", "mute") && prefs.GetValue("sound", "mute").AsBool() == next &&
                ReadGameMute() == !initial && AudioServer.IsBusMute(master) == !initial,
                $"Next launch mute changed the running mix or was not saved: {next}");
        }
        TogglePrivacy(true);
        TogglePrivacy(false);
        await WaitForLayout();
        AssertNative(!_privacy && ReadGameMute() == !initial && AudioServer.IsBusMute(master) == !initial,
            "Returning from privacy lost manual mute after a preference edit");
        W1Key(Key.Escape);
        await WaitForLayout();
        AssertNative(!DrawerOpen, "Audio settings did not close");
        CheckManualMute(!initial);
        OpenSystemMenu();
        await WaitForLayout();
        PressW1Button(UiControl<Button>(_tools, "SystemMute"));
        CheckManualMute(initial);
        GD.Print("ERATW_W1_GAME_AUDIO:PASS godotBus=true scrollMute=true restored=true gainUnchanged=true sameWait=true");
    }

    private Button W1AuthorChoice(NativeFrame frame, string value)
    {
        AssertModernTree();
        AssertNative(_boot.Phase == BootPhase.TitleOverlay && IsNativeOpening(frame) &&
            NextBridge.Latest?.SameInput(frame) == true && !Exploring && !ScrollReady(),
            "The author title lost exclusive input.");
        var literal = frame.Choices.Single(c => c.Value == value).Label;
        return _boot.GetNode<Control>("TitleNavigation").FindChildren("*", "Button", true, false)
            .OfType<Button>().Single(key => key.Text == literal && key.IsVisibleInTree() && !key.Disabled);
    }

    private async Task ExerciseW1AuthorTitleAsync()
    {
        if (!OS.GetCmdlineUserArgs().Contains("--next-w1-author-title")) return;
        var title = await WaitFor(f => f.FunctionName == "SYSTEM_TITLE" && f.RequestId >= 0);
        await WaitForPresentationAsync(title);
        await WaitForLayout(3);
        AssertNative(title.Lines.Any(line => line.Contains("原创标题 · 河边初见", StringComparison.Ordinal)) &&
            title.Choices.Any(c => c.Label == "开始旅程") && title.Choices.Any(c => c.Label == "留在标题"),
            "The author-owned title was not distinct from the ordinary world.");
        GoToWorld(WorldPage.Atlas, true);
        AssertNative(!Exploring && !Submit(title, "710") && NextBridge.Latest?.SameInput(title) == true,
            "An inactive play action bypassed the exclusive title overlay.");
        PressW1Button(W1AuthorChoice(title, "711"));
        var stayed = await WaitFor(f => f.SessionId == title.SessionId && f.RequestId != title.RequestId &&
            f.FunctionName == "SYSTEM_TITLE" && f.RequestId >= 0);
        await WaitForPresentationAsync(stayed);
        await WaitForLayout(3);
        AssertNative(stayed.Receipt is { Value: "711", Outcome: "handled" } && stayed.Region?.Current?.Room != 53,
            "Staying on the title was treated as starting a new game.");
        PressW1Button(W1AuthorChoice(stayed, "710"));
        var started = await WaitFor(f => f.SessionId == title.SessionId && f.RequestId != stayed.RequestId &&
            f.FunctionName == "MENU" && f.Region?.Current?.Room == 53);
        await WaitForPresentationAsync(started);
        EnsureW1Reading();
        AssertNative(started.Receipt is { Value: "710", Outcome: "handled" } &&
            !BootOwnsInput && W1Scroll.W1Location.Text == "Lantern room",
            "The original start choice did not open the observed world in the same VM.");
        GD.Print("ERATW_W1_AUTHOR_TITLE:PASS literal=true stayNative=true explicitStart=true sameVM=true");
    }

    private async Task ResizeW1ScrollAsync(Vector2I size)
    {
        GetWindow().Size = size;
        await WaitForLayout(4);
        EnsureW1Reading();
        var design = (Vector2)ModernCanvasSize;
        float fit = Math.Min(size.X / design.X, size.Y / design.Y);
        AssertNative(GetWindow().Size == size && GetViewportRect().Size == (Vector2)size &&
            W1Scroll.Size == design && W1Scroll.Scale.IsEqualApprox(Vector2.One * fit) && W1InView(W1Scroll),
            $"The scroll must fit the physical window without clipping at {size}.");
    }

    private void CheckW1SurfaceStates(Button person, Button selected)
    {
        static Color Fill(Button button, string style) => ((StyleBoxFlat)button.GetThemeStylebox(style)).BgColor;
        double minimum = double.PositiveInfinity;
        foreach (var button in new[] { person, selected, _worldBack, _cancelDeparture, _conversationHistory,
            _depart, _confirmTarget, _confirmConversation })
        {
            foreach (var (ink, style) in new[] { ("font_color", "normal"), ("font_hover_color", "hover"),
                ("font_pressed_color", "pressed"), ("font_focus_color", "normal"), ("font_disabled_color", "disabled") })
            {
                double ratio = WorkbenchSurface.Contrast(button.GetThemeColor(ink), Fill(button, style));
                minimum = Math.Min(minimum, ratio);
                AssertNative(ratio >= 4.5, $"Insufficient {style} contrast on {button.Name}: {ratio}.");
            }
            var focus = ((StyleBoxFlat)button.GetThemeStylebox("focus")).BorderColor;
            AssertNative(WorkbenchSurface.Contrast(focus, Fill(button, "normal")) >= 3,
                $"{button.Name} lost its keyboard focus ring.");
        }
        foreach (var primary in new[] { _depart, _confirmTarget, _confirmConversation })
            AssertNative(WorkbenchSurface.Contrast(Fill(primary, "normal"), Fill(_cancelDeparture, "normal")) >= 3 &&
                WorkbenchSurface.Contrast(Fill(primary, "normal"), Fill(primary, "disabled")) >= 3,
                $"{primary.Name} looks like a read-only or disabled action.");
        GD.Print($"ERATW_W1_SURFACES:PASS minButtonRatio={minimum:F2} actionHierarchy=true");
    }

    private static async Task VerifyMenuHistoryWireAsync(string endpointPath, NativeEvent marked, NativeEvent unmarked)
    {
        using var endpoint = System.Text.Json.JsonDocument.Parse(File.ReadAllText(endpointPath));
        var root = endpoint.RootElement;
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
        foreach (var expected in new[] { marked, unmarked })
        {
            using var socket = new System.Net.Sockets.TcpClient();
            await socket.ConnectAsync(root.GetProperty("host").GetString()!,
                root.GetProperty("port").GetInt32(), timeout.Token);
            using var stream = socket.GetStream();
            using var output = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true)
                { AutoFlush = true, NewLine = "\n" };
            await output.WriteLineAsync(System.Text.Json.JsonSerializer.Serialize(new {
                operation = "history", token = root.GetProperty("token").GetString(),
                first = expected.Sequence - 1, limit = 1
            }).AsMemory(), timeout.Token);
            using var input = new StreamReader(stream);
            using var response = System.Text.Json.JsonDocument.Parse((await input.ReadLineAsync(timeout.Token))!);
            var record = response.RootElement.GetProperty("records")[0];
            AssertNative(!record.TryGetProperty("MenuBreaks", out _),
                "W1_MENU_WIRE_OFFSETS: the local history response includes disk-only menu offsets.");
            var baseline = System.Text.Json.JsonSerializer.SerializeToElement(expected with { MenuBreaks = null });
            AssertNative(record.GetRawText() == baseline.GetRawText(),
                "W1_MENU_WIRE_SHAPE: another history record field or raw text changed.");
        }
        GD.Print("ERATW_W1_MENU_WIRE:PASS diskOffsets=true wireOffsets=false rawAndFieldsPreserved=true");
    }

    private async Task TestMovementWorkbenchAsync()
    {
        try
        {
            var capture = W1CaptureDirectory();
            if (capture is not null)
            {
                AssertNative(!DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase),
                    "W1 window capture requires a graphical Godot display; headless cannot produce evidence.");
                AssertNative(Path.IsPathFullyQualified(capture) && Directory.Exists(capture),
                    "W1 window capture requires an existing absolute output directory.");
            }
            await ExerciseW1AuthorTitleAsync();
            var first = await WaitFor(f => f.FunctionName == "MENU" && f.Region?.Current?.Room == 53 && f.RequestId >= 0);
            await WaitForPresentationAsync(first);
            var startSize = GetWindow().Size;
            GetWindow().Size = new Vector2I(1280, 720);
            await WaitForLayout(4);
            EnsureW1Reading();
            await TestW1LocateTargetAsync(first);
            await W1Scroll.TestDraftAudienceAsync();
            if (W1Scroll.W1Directory is { } directory) PressW1Button(directory);
            await WaitForLayout(3);
            var menuActions = new[] { "400", "500", "600", "601" }
                .Select(value => W1BoundButton(first, value)).ToArray();
            AssertNative(menuActions.All(W1InView) && menuActions.Distinct().Count() == menuActions.Length &&
                NextBridge.Latest?.SameInput(first) == true && NextBridge.Latest.Receipt == first.Receipt,
                "The scroll action list did not expose four distinct, bound W1 controls.");
            GetWindow().Size = startSize;
            await WaitForLayout(4);
            GD.Print("ERATW_W1_ACTION_RAIL:PASS modernOwnsInput=true sameWait=true");
            var menuHistory = ReadEvents(NextBridge.Journal!);
            var markedMenu = menuHistory.First(e => e.Kind == "append" &&
                e.Text.Contains("MoveInspect peopleSaveLoad", StringComparison.Ordinal));
            AssertNative(markedMenu.MenuBreaks is { IsDefaultOrEmpty: false },
                "W1_MENU_DISK_OFFSETS: original journal must retain the private offsets.");
            const string control = "--next-control=";
            if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(control, StringComparison.Ordinal))
                is { } endpoint)
                await VerifyMenuHistoryWireAsync(endpoint[control.Length..], markedMenu,
                    menuHistory.First(e => e.MenuBreaks is null && e.Kind == "append"));
            AssertNative(menuActions.Zip(new[] { "Move", "Inspect people", "Save", "Load" })
                .All(pair => pair.First.Text.Contains(pair.Second, StringComparison.Ordinal) ||
                    pair.First.TooltipText.Contains(pair.Second, StringComparison.Ordinal)) &&
                !W1Scroll.W1VisibleText.Contains("MoveInspect peopleSaveLoad", StringComparison.Ordinal)
                && NextBridge.Latest is { } sameMenu && sameMenu.RequestId == first.RequestId &&
                sameMenu.Receipt == first.Receipt && sameMenu.DecisionId == first.DecisionId,
                "W1_MENU_UNSEPARATED: modern reading must separate native button labels without a new decision.");
            GD.Print("ERATW_W1_MENU_READING:PASS separated=true rawPreserved=true sameWait=true");
            AssertNative(FindChild("OfflineReviewOpen", true, false) is null,
                "Default play must not create an offline review button.");
            if (first.Kojo is null)
                AssertNative(W1Scroll.FindChild("LiveRoleToggle", true, false) is not Control { Visible: true },
                    "No H07 snapshot should leave the reading controls unchanged.");
            AssertNative(capture is null || first.Region?.ProfileId == "original-neutral-W1",
                "W1 window capture requires the original fixture profile.");
            AssertNative(GetWindow().Size == new Vector2I(720, 600) &&
                GetViewportRect().Size == new Vector2(720, 600),
                $"Native launch changed the requested size: root={GetWindow().Size}, viewport={GetViewportRect().Size}");
            AssertNative(W1Scroll.W1Location.Text == "Lantern room" && W1Scroll.W1Location.IsVisibleInTree(),
                $"The native opening location did not replace the reading sample title: {W1Scroll.W1Location.Text}.");
            GD.Print($"ERATW_W1_WINDOW:PASS root={GetWindow().Size} viewport={GetViewportRect().Size}");
            var lanternArt = await RequireW1BackdropAsync(first, 192);
            await TestW1DiagnosticsAsync(first);
            await TestW1SessionGameAudioAsync(first);
            if (W1DenseAtlas) await TestW1AuthoredShopSceneAsync(first.SessionId, capture);
            await TestW1TravelRecoveryAsync(first);
            if (W1DenseAtlas)
            {
                await TestW1AtlasContextAsync(first.SessionId);
                await TestW1WithdrawnAtlasFocusAsync(first.SessionId);
                await TestW1ExpiredExitAsync(first.SessionId);
            }
            var handoffSize = GetWindow().Size;
            foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
            {
                await ResizeW1ScrollAsync(size);
                await PressW1BoundChoiceAsync(_shown!, "400");
                var mixed = await WaitFor(f => f.SessionId == first.SessionId &&
                    f.FunctionName == "COM400" && f.TimeoutMs > 0 &&
                    f.Region?.Candidates.Count(c => c.Kind == "exit" && !c.Unambiguous) == 2);
                await WaitForPresentationAsync(mixed);
                OpenW1Atlas();
                var handoff = FindChild("AtlasResolveOriginalMenu", true, false) as Button;
                var safe = mixed.Region!.Candidates.Single(c => c.Value == "22");
                AssertNative(handoff is { } && handoff.IsVisibleInTree() && !handoff.Disabled &&
                    W1Button($"List_native_{safe.ChoiceIndex}").IsVisibleInTree() && !_depart.IsVisibleInTree(),
                    "W1_AMBIGUOUS_EXIT_HANDOFF: unresolved routes have no return-to-game action while the safe route remains available.");
                AssertNative(handoff!.Text == "返回当前游戏", "Ambiguous route handoff must identify the actual game.");
                var before = await WaitForFreshW1TimedMapAsync(mixed);
                PressW1Button(handoff);
                var after = NextBridge.Latest!;
                AssertNative(after.SessionId == before.SessionId && after.DecisionId == before.DecisionId &&
                    after.Receipt == before.Receipt && after.Region?.Current?.Room == before.Region?.Current?.Room,
                    "W1_AMBIGUOUS_EXIT_HANDOFF: handoff consumed the timed route.");
                AssertNative(W1Reading && W1ScrollFocus,
                    "W1_AMBIGUOUS_EXIT_HANDOFF: handoff did not return to the current game input surface.");
                var currentWait = await WaitForFreshW1TimedMapAsync(mixed);
                AssertNative(currentWait.DecisionId is { } decision &&
                    NativeDecision.Allows(currentWait, decision, "100"), "Explicit Back was no longer advertised.");
                await PressW1BoundChoiceAsync(_shown!, "100"); // Explicit original Back, never auto-selected.
                var back = await WaitFor(f => f.SessionId == mixed.SessionId && f.RequestId > mixed.RequestId &&
                    f.FunctionName == "MENU" && f.Receipt is { Value: "100", Outcome: "handled" });
                await WaitForPresentationAsync(back);
                ReturnW1ToAtlas(back);
                AssertNative(_worldPage == WorldPage.Atlas && _worldHeading.HasFocus() && !_depart.IsVisibleInTree() &&
                    NextBridge.Latest?.Receipt == back.Receipt && back.Region?.Current?.Room == before.Region?.Current?.Room,
                    "W1_AMBIGUOUS_EXIT_HANDOFF: explicit Back and reopening did not retain the safe atlas.");
                PressW1Button(_worldBack);
            }
            await ResizeW1ScrollAsync(handoffSize);
            GD.Print("ERATW_W1_AMBIGUOUS_EXIT_HANDOFF:PASS actualInputOwner=true noAutomaticInput=true explicitBack=true twoSizes=true");
            await PressW1BoundChoiceAsync(_shown!, "400");
            var map = await WaitFor(f => f.FunctionName == "COM400" && f.Region?.Candidates.Length > 0);
            await WaitForPresentationAsync(map);
            OpenW1Atlas();
            AssertNative(!_worldFallback.IsVisibleInTree() && _worldScroll.IsVisibleInTree() &&
                FindChild("AtlasOpenOriginalMenu", true, false) is not Control { Visible: true },
                "Observed native exits still showed the no-candidates or missing-projection experience.");
            var currentSpot = FindChild("NativeCurrentLocation", true, false) as Label;
            var riverside = W1Button("Map_0_22");
            var chart = FindChild("RouteChart", true, false) as Control;
            AssertNative(currentSpot is { Visible: true, MouseFilter: MouseFilterEnum.Ignore } && chart is not null,
                "Native atlas needs a non-action current location marker.");
            foreach (var size in new[] { new Vector2I(1280,720), new Vector2I(720,600) })
            {
                await ResizeW1TimedAsync(size);
                AssertNative(chart!.GetGlobalRect().Encloses(currentSpot!.GetGlobalRect()) &&
                    chart.GetGlobalRect().Encloses(riverside.GetGlobalRect()) &&
                    currentSpot.GetGlobalRect().End.X < riverside.GetGlobalRect().GetCenter().X &&
                    riverside.TooltipText.Contains(W1DenseAtlas ? "沿河绕行，经过芦苇浅滩" : "Riverside", StringComparison.Ordinal),
                    $"Observed location ordering or route label was lost at {size}.");
            }
            if (W1DenseAtlas) await TestW1CrowdedAtlasAsync(map, riverside);
            var current = NextBridge.Latest;
            AssertNative(current?.DecisionId == map.DecisionId && current?.Region?.Current?.Room == 53,
                "Opening the atlas consumed input or predicted movement.");
            var ambiguous = map.Region!.Candidates.Where(c => !c.Unambiguous).ToArray();
            AssertNative(ambiguous.Length == 2 && !W1Button("ConfirmWorldExit").IsVisibleInTree() &&
                ambiguous.All(c => FindChild($"List_native_{c.ChoiceIndex}", true, false) is null),
                "Same native value produced an unsafe selectable exit.");
            var exit = map.Region.Candidates.Single(c => c.Value == "22");
            PressW1Button(W1Button($"List_native_{exit.ChoiceIndex}"));
            AssertNative(NextBridge.Latest?.Region?.Current?.Room == 53 && NextBridge.Latest?.Receipt == map.Receipt,
                "Inspecting the exit consumed input.");
            AssertNative(WorkbenchSurface.Contrast(_departureStatus.GetThemeColor("font_color"),
                ((StyleBoxFlat)_worldShell.GetThemeStylebox("panel")).BgColor) >= 4.5,
                "Departure hint inherits unreadable text on a dark surface.");
            RequireW1SharedBackdrop("AtlasSceneImage", lanternArt);
            await TestW1SelectedLandmarkAsync(map, chart!, currentSpot!, riverside);
            if (!W1DenseAtlas) await TestW1AtlasFocusAsync(map, chart!, currentSpot!, riverside);
            if (capture is not null && W1DenseAtlas) PressW1Button(W1Button("AtlasFocus"));
            await CaptureW1SurfaceAsync(capture, "atlas", _depart);
            if (capture is not null && W1DenseAtlas) PressW1Button(W1Button("AtlasFocus"));
            var selectedRoute = W1Button($"List_native_{exit.ChoiceIndex}");
            await TestW1AtlasBrowseReturnAsync(map, selectedRoute);
            var preCancelSize = GetWindow().Size;
            foreach (var viewportSize in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
            {
                GetWindow().Size = viewportSize;
                await WaitForLayout(4);
                var routePort = selectedRoute.GetParent().GetParent<ScrollContainer>();
                PressW1Button(selectedRoute);
                AssertNative(_depart.IsVisibleInTree() && _exitIntent != null,
                    $"Resized route at {viewportSize} did not select: {selectedRoute.GetGlobalRect()} in " +
                    $"{routePort.GetGlobalRect()} offset={routePort.ScrollVertical} focus={FocusOwner?.Name}.");
                _depart.GrabFocus();
                var observed = NextBridge.Latest!;
                using var escDown = new InputEventKey { Keycode = Key.Escape, Pressed = true };
                using var escUp = new InputEventKey { Keycode = Key.Escape, Pressed = false };
                GetWindow().PushInput(escDown, true);
                GetWindow().PushInput(escUp, true);
                AssertNative(_worldPage == WorldPage.Atlas && selectedRoute.HasFocus() &&
                    !_depart.IsVisibleInTree() && _exitIntent is null &&
                    NextBridge.Latest?.DecisionId == observed.DecisionId && NextBridge.Latest?.Receipt == observed.Receipt,
                    $"Escape did not clear just the pending original route or return its keyboard focus at {viewportSize}.");
            }
            GetWindow().Size = preCancelSize;
            PressW1Button(selectedRoute);
            PressW1Button(W1Button("CancelWorldExit"));
            AssertNative(!(FindChild("SelectedAtlasLandmark", true, false) is Control name && name.IsVisibleInTree()),
                "Cancelling a route left its annotation on the chart.");
            AssertNative(!W1Button("ConfirmWorldExit").IsVisibleInTree() && selectedRoute.HasFocus() &&
                NextBridge.Latest?.Region?.Current?.Room == 53, "Cancel advanced, lost focus, or retained a submit action.");
            GD.Print("ERATW_W1_CANCEL_ROUTE:PASS escape=true button=true focus=true bothSizes=true sameDecision=true noInput=true");
            PressW1Button(selectedRoute);
            // Submit once just after a new visible redraw, not by retrying.
            var confirm = W1Button("ConfirmWorldExit");
            await WaitForFreshW1TimedMapAsync(map);
            PressW1Button(confirm);
            var encounter = await WaitFor(f => f.Region?.Movement?.Progress == "in-progress");
            await WaitForPresentationAsync(encounter);
            AssertW1Encounter(map, encounter);
            AssertNative(W1Scroll.W1Location.Text == "Lantern room" &&
                W1Notice.Text.Contains("途中", StringComparison.Ordinal),
                "The scene header showed the destination before native arrival.");
            if (W1ObservedBackdrop)
                AssertNative(ReferenceEquals(W1Scroll.W1Sky.Texture, lanternArt),
                    "A selected destination loaded while the original encounter still awaited input.");
            await TestW1EncounterRouteAsync(encounter);
            await CaptureW1SurfaceAsync(capture, "encounter", W1Notice);
            await PressW1BoundChoiceAsync(encounter, "1");
            var arrived = await WaitFor(f => f.Region?.Movement?.Progress == "arrived" && f.Region.Current?.Room == 22);
            await WaitForPresentationAsync(arrived);
            AssertNative(!W1Notice.Text.Contains("拟到：Riverside", StringComparison.Ordinal) &&
                !W1Notice.Text.Contains("已选路线：", StringComparison.Ordinal),
                "A real arrival retained its earlier unconfirmed encounter route.");
            var riverArt = await RequireW1BackdropAsync(arrived, 256);
            await TestW1ArrivalRevealAsync(arrived, riverArt);
            ReturnW1ToAtlas(arrived);
            AssertNative(_worldAtlas is { Visible: true } && arrived.SessionId == first.SessionId &&
                NextBridge.Latest?.Region?.Current?.Room == 22, "Actual arrival did not return to the atlas.");
            RequireW1SharedBackdrop("AtlasSceneImage", riverArt);
            if (W1ObservedBackdrop)
            {
                arrived = await TestW1ArrivalContextAsync(arrived);
                riverArt = await RequireW1BackdropAsync(arrived, 256);
            }
            PressW1Button(W1Button("WorldBack"));
            foreach (var size in new[] { new Vector2I(1280,720), new Vector2I(720,600) })
            {
                GetWindow().Size = size;
                await WaitForLayout(4);
                AssertNative(W1InView(W1Scroll.W1Location) && W1Scroll.W1Location.Text == "Riverside" &&
                    !W1Notice.Text.Contains("途中", StringComparison.Ordinal) &&
                    W1Scroll.GetGlobalRect().Grow(1).Encloses(W1Scroll.W1Location.GetGlobalRect()) &&
                    NextBridge.Latest?.RequestId == arrived.RequestId,
                    $"Returning to reading lost the arrived location, stage, or native wait at {size}.");
            }
            if (W1ObservedBackdrop)
                await CaptureW1SurfaceAsync(capture, "reading", W1Scroll.W1Location);
            OpenW1Atlas();
            PressW1Button(W1Button("WorldPeople"));
            RequireW1SharedBackdrop("PeopleSceneImage", riverArt);
            if (W1ObservedBackdrop)
                GD.Print("ERATW_W1_BACKDROP:PASS actualArrival=true sameTexture=true noInput=true");
            LeaveW1WorldForReading();
            await PressW1BoundChoiceAsync(_shown!, "500");
            var targetMenu = await WaitFor(f => f.FunctionName == "TARGET_CHANGE" && f.RequestId >= 0 &&
                f.Region?.Candidates.Any(c => c.Kind == "target" && c.Character == 1) == true);
            await WaitForPresentationAsync(targetMenu);
            ReturnW1ToPeople(targetMenu);
            AssertNative(FindChild("OtherNativeOptions", true, false) is not Control { Visible: true },
                "The target-only native menu should not show unrelated commands.");
            var gardener = targetMenu.Region!.People.Single(p => p.Index == 1 && p.Name == "Gardener");
            var gardenerButton = _worldRoster!.Entry(gardener.Id);
            AssertNative(WorkbenchSurface.Contrast(gardenerButton.GetThemeColor("font_color"),
                ((StyleBoxFlat)gardenerButton.GetThemeStylebox("normal")).BgColor) >= 4.5,
                "Person row inherits unreadable text on a dark surface.");
            RequireW1Portrait(false, targetMenu);
            PressW1Button(gardenerButton);
            AssertNative(gardenerButton.Text.StartsWith("查看中 · Gardener", StringComparison.Ordinal) &&
                gardenerButton.AccessibilityDescription == "查看中" && gardenerButton.HasFocus() &&
                !gardenerButton.Text.Contains("互动目标", StringComparison.Ordinal),
                "The roster did not explicitly distinguish read-only inspection from a native target.");
            RequireW1Portrait(true, targetMenu);
            await TestW1PortraitLayoutAsync(targetMenu);
            TestW1ReducedMotion(targetMenu);
            var other = targetMenu.Region.People.Single(p => p.Name == "Visitor");
            var otherButton = _worldRoster.Entry(other.Id);
            CheckW1SurfaceStates(otherButton, gardenerButton);
            AssertNative(_worldRoster.InspectedName == "Gardener" && !gardener.IsTarget &&
                NextBridge.Latest?.RequestId == targetMenu.RequestId, "Viewing a real projected actor advanced the VM.");
            var relation = FindChild("ObservedPersonRelationships", true, false) as Label;
            AssertNative(relation is not null && relation.IsVisibleInTree() &&
                relation.Text.Contains("好感：12", StringComparison.Ordinal) &&
                relation.Text.Contains("信任：未观察", StringComparison.Ordinal) &&
                NextBridge.Latest?.RequestId == targetMenu.RequestId,
                "Inspecting the original target menu should show observed affection without guessing trust.");
            AssertNative(FindChild("ConfirmObservedConversation", true, false) is not Button { Visible: true },
                "An inspected but unconfirmed actor exposed a conversation.");
            var targetConfirm = W1Button("ConfirmWorldTarget");
            // An ambiguous candidate must disappear without losing the keyboard.
            // Exercise only the view observation, not the live VM or its input guard.
            var shownTarget = _shown!;
            var liveTargetBefore = NextBridge.Latest!;
            var targetRegion = shownTarget.Region!;
            var targetChoice = _shownTargetIntent!.Choice;
            targetConfirm.GrabFocus();
            try
            {
                _shown = shownTarget with { Region = targetRegion with {
                    Candidates = targetRegion.Candidates.Replace(targetChoice, targetChoice with { Unambiguous = false })
                } };
                UpdateTargetAction();
                AssertNative(!targetConfirm.Visible && _worldHeading.HasFocus() &&
                    _worldBack.IsVisibleInTree() && NextBridge.Latest is { } focusedWait &&
                    focusedWait.SessionId == liveTargetBefore.SessionId && focusedWait.RequestId == liveTargetBefore.RequestId &&
                    focusedWait.Receipt == liveTargetBefore.Receipt,
                    "W1_AMBIGUOUS_TARGET_FOCUS: lost target focus, native wait or the original menu.");
            }
            finally { _shown = shownTarget; UpdateTargetAction(); }
            await TestPeopleGestureAsync(targetConfirm);
            var submittedFrom = NextBridge.Latest!;
            Guid forcedRefusal = EmueraThread.instance.AssertNextObservedChoiceStales(() => PhysicalClick(targetConfirm));
            var failedTarget = await WaitFor(f => f.Receipt?.IntentId == forcedRefusal);
            await WaitForPresentationAsync(failedTarget);
            AssertNative(failedTarget.SessionId == submittedFrom.SessionId &&
                failedTarget.RequestId == submittedFrom.RequestId &&
                failedTarget.DecisionId != submittedFrom.DecisionId && failedTarget.FunctionName == "TARGET_CHANGE" &&
                failedTarget.Receipt is { Origin: "external", Outcome: "stale-before-consumption", Value: "1" } &&
                failedTarget.Region?.People.Any(p => p.Id == gardener.Id && p.IsTarget) == false &&
                targetConfirm.IsVisibleInTree() && !targetConfirm.Disabled,
                "Target refusal did not leave the original choice available for an explicit retry.");
            AssertNative(_worldStatus.Text.Contains("原生未执行目标选择", StringComparison.Ordinal),
                "An original target refusal did not explain why the native target stayed unchanged.");
            await WaitForLayout(4);
            AssertNative(NextBridge.Latest?.RequestId == failedTarget.RequestId &&
                NextBridge.Latest?.Receipt?.IntentId == forcedRefusal &&
                _worldStatus.Text.Contains("原生未执行目标选择", StringComparison.Ordinal),
                "The refusal was overwritten or submitted again without explicit input.");
            GD.Print("ERATW_W1_TARGET_REFUSAL:PASS nativeReceipt=true sameWait=true noRetry=true targetUnchanged=true");

            const string confirmedTarget = "原生已确认交互目标";
            AssertNative(!_worldStatus.Text.Contains(confirmedTarget, StringComparison.Ordinal),
                "A viewed person was described as the confirmed target before any input.");
            PressW1Button(W1Button("ConfirmWorldTarget"));
            AssertNative(!_worldStatus.Text.Contains(confirmedTarget, StringComparison.Ordinal),
                "A queued target choice was described as confirmed before an observed result.");
            var chosen = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId != targetMenu.RequestId &&
                f.FunctionName == "MENU" && f.Region?.People.Any(p => p.Id == gardener.Id && p.IsTarget) == true);
            await WaitForPresentationAsync(chosen);
            AssertNative(chosen.Receipt?.Value == "1" && W1Refuses(KeyOf(targetMenu), "1") &&
                _worldRoster.TargetText.Contains("Gardener", StringComparison.Ordinal) &&
                _worldStatus.Text == confirmedTarget + "：Gardener。",
                "Target change was not an authoritative one-time native choice.");
            AssertNative(gardenerButton.Text.StartsWith("互动目标 · 查看中 · Gardener", StringComparison.Ordinal) &&
                gardenerButton.AccessibilityDescription == "互动目标、查看中",
                "The authoritative target and the inspection could not coexist on one visible row.");
            AssertNative(relation!.Text.Contains("信任：7", StringComparison.Ordinal),
                "Confirmed native target did not expose its observed trust on the same person's card.");
            RequireW1UnattributedPersonOutput(chosen);
            PressW1Button(otherButton);
            RequireW1Portrait(false, chosen);
            AssertNative(!relation.IsVisibleInTree() && NextBridge.Latest?.RequestId == chosen.RequestId &&
                _worldStatus.Text == confirmedTarget + "：Gardener。" &&
                _departureStatus.Text.Contains("正在查看：Visitor", StringComparison.Ordinal),
                "Inspecting another person reused the former relationship values or consumed input.");
            RequireW1UnattributedPersonOutput(chosen);
            var rosterSize = GetWindow().Size;
            foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
            {
                GetWindow().Size = size;
                await WaitForLayout(4);
                AssertNative(gardenerButton.Text == "互动目标 · Gardener" &&
                    gardenerButton.AccessibilityDescription == "互动目标" &&
                    otherButton.Text == "查看中 · Visitor" && otherButton.AccessibilityDescription == "查看中" &&
                    otherButton.HasFocus() && gardenerButton.ClipText && otherButton.ClipText &&
                    otherButton.GetGlobalRect().Size.X <= _worldShell.Size.X &&
                    NextBridge.Latest?.RequestId == chosen.RequestId && NextBridge.Latest?.Receipt == chosen.Receipt,
                    $"The actual target and inspected rows were conflated or lost keyboard focus at {size}.");
            }
            GetWindow().Size = rosterSize;
            GD.Print("ERATW_W1_ROSTER_ROLES:PASS originalTarget=true inspectionSeparate=true keyboard=true sameWait=true twoSizes=true");
            await TestW1NativeMenuScopeAsync(chosen, other.Id);
            PressW1Button(gardenerButton);
            RequireW1UnattributedPersonOutput(chosen);
            RequireW1Portrait(true, chosen);
            if (W1OriginalPortrait)
            {
                var stage = (Control)_worldRoster.FindChild("PortraitStage", true, false)!;
                await CaptureW1SurfaceAsync(capture, "portrait", stage, _worldScroll);
                GD.Print("ERATW_W1_PORTRAIT:PASS oneVisiblePerson=true sameVM=true layout=2");
            }
            await TestW1OtherNativeOptionsAsync(chosen, capture);
            GD.Print($"ERATW_W1_PERSON_OUTPUT:PASS buffered={W1BufferedPersonOutput} nativeText=true noAttribution=true");
            await CaptureW1SurfaceAsync(capture, "people", _confirmConversation);
            var journal = NextBridge.Journal ?? throw new InvalidOperationException("Native journal not open.");
            long beforeTalk = journal.Count;
            AssertNative(NextBridge.Latest?.RequestId == chosen.RequestId, "Choosing the target also ran a command.");
            var summary = FindChild("RecentConversationObservation", true, false) as Label;
            AssertNative(summary is not null && !summary.Visible,
                "The native interaction observation did not start empty.");
            var talkBefore = NextBridge.Latest!;
            var talkButton = W1Button("ConfirmObservedConversation");
            // Exercise the presentation boundary without publishing a fake VM wait.
            var shownTalk = _shown!;
            var observedRegion = shownTalk.Region!;
            var observedTalkChoice = _shownConversation!.Choice;
            talkButton.GrabFocus();
            try
            {
                _shown = shownTalk with { Region = observedRegion with {
                    Candidates = observedRegion.Candidates.Remove(observedTalkChoice)
                } };
                UpdateConversationAction();
                AssertNative(!talkButton.Visible && _worldHeading.HasFocus() &&
                    NextBridge.Latest is { } still && still.SessionId == talkBefore.SessionId &&
                    still.RequestId == talkBefore.RequestId && still.Receipt == talkBefore.Receipt,
                    "W1_WITHDRAWN_CONVERSATION_FOCUS: a removed action must leave focus on the people page.");
            }
            finally { _shown = shownTalk; UpdateConversationAction(); }
            await TestPeopleGestureAsync(talkButton);
            var refusedTalkId = EmueraThread.instance.AssertNextObservedChoiceStales(() => PhysicalClick(talkButton));
            var refusedTalk = await WaitFor(f => f.Receipt?.IntentId == refusedTalkId);
            await WaitForPresentationAsync(refusedTalk);
            AssertNative(refusedTalk.SessionId == talkBefore.SessionId &&
                refusedTalk.RequestId == talkBefore.RequestId && refusedTalk.FunctionName == talkBefore.FunctionName &&
                refusedTalk.Receipt is { Origin: "external", Value: "300", Outcome: "stale-before-consumption" } &&
                refusedTalk.Region?.People.Any(person => person.Id == gardener.Id && person.IsTarget) == true &&
                !summary!.Visible && FindChild("RecentConversationHistory", true, false) is not Button { Visible: true },
                "A rejected dialogue must remain in the unchanged native wait without a fabricated journal entry.");
            AssertNative(_worldPage == WorldPage.People && _worldStatus.IsVisibleInTree() &&
                _worldStatus.Text.Contains("互动未受理", StringComparison.Ordinal),
                "The actual interaction surface did not explain the observed dialogue refusal.");
            await WaitForLayout(4);
            AssertNative(NextBridge.Latest?.RequestId == refusedTalk.RequestId &&
                NextBridge.Latest?.Receipt?.IntentId == refusedTalkId,
                "The displayed refusal submitted another native command automatically.");
            PressW1Button(_worldBack);
            PressW1Button(_worldPeople);
            AssertNative(_worldPage == WorldPage.People && _worldRoster?.IsVisibleInTree() == true &&
                _worldHeading.HasFocus() && _worldStatus.Text.Contains("互动未受理", StringComparison.Ordinal) &&
                NextBridge.Latest?.Receipt?.IntentId == refusedTalkId,
                "Returning to the people page after a refusal consumed a choice.");
            PressW1Button(_worldRoster!.Entry(gardener.Id));
            AssertNative(talkButton.IsVisibleInTree() && !talkButton.Disabled,
                "The player could not explicitly reselect the still-advertised conversation.");
            beforeTalk = journal.Count;
            GD.Print("ERATW_W1_PEOPLE_INPUT:PASS guarded=2 cancelled=8 pointerRefusals=2");
            GD.Print("ERATW_W1_CONVERSATION_REFUSAL:PASS nativeReceipt=true sameWait=true noHistory=true noRetry=true explicitReturn=true");
            PressW1Button(W1Button("ConfirmObservedConversation"));
            bool livePreview = OS.GetCmdlineUserArgs().Contains("--next-h07-live-preview");
            long? liveRequest = null;
            if (livePreview)
            {
                var pause = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
                    f.RequestId != chosen.RequestId && f.FunctionName == "COM300" && f.InputType == "EnterKey");
                await WaitForPresentationAsync(pause);
                AssertNative(!summary!.Visible, "An authored WAIT was mistaken for an observed result.");
                if (OS.GetCmdlineUserArgs().Contains("--next-art-review-test"))
                {
                    await TestArtReviewAsync(pause);
                    await CloseAsync(0);
                    return;
                }
                EnsureW1Reading();
                AssertNative(W1Reading && !W1Scroll.Menu && ScrollReady() &&
                    NextBridge.Matches(pause.SessionId, pause.RequestId, pause.Revision),
                    "The observed dialogue did not own an active scroll wait.");
                await TestW1LiveSceneRailAsync(pause, riverArt);
                AssertNative(W1Reading && W1InView(W1Scroll.Passage) &&
                    W1Scroll.Passage.Text.Contains("〔角色发言〕\n[枝声🌿]\n〔旁白〕\n[薄雾]", StringComparison.Ordinal) &&
                    W1Scroll.Passage.Text.Contains("[known fragment][unknown fragment]", StringComparison.Ordinal) &&
                    NextBridge.Latest?.RequestId == pause.RequestId,
                    "The live reading rail must show only verified roles beside the original WAIT.");
                AssertNative(pause.Receipt is { Value: "300", Outcome: "handled" },
                    "The live pause must belong to the submitted original conversation.");
                var liveRoleToggle = W1Scroll.FindChild("LiveRoleToggle", true, false) as Button ?? throw new InvalidOperationException("Missing scroll role control.");
                var displayed = W1Scroll.Passage.Text;
                AssertNative(liveRoleToggle.ButtonPressed, "Launch preference did not select the live role view.");
                PressW1Button(liveRoleToggle);
                AssertNative(!liveRoleToggle.ButtonPressed &&
                    W1Scroll.Passage.Text.Contains("[枝声🌿][薄雾]", StringComparison.Ordinal) &&
                    !W1Scroll.Passage.Text.Contains("〔角色发言〕", StringComparison.Ordinal) &&
                    NextBridge.Latest?.RequestId == pause.RequestId &&
                    NextBridge.Latest?.Receipt == pause.Receipt,
                    "Changing the visible passage to raw must not advance the native wait.");
                PressW1Button(liveRoleToggle);
                AssertNative(liveRoleToggle.ButtonPressed && W1Scroll.Passage.Text == displayed &&
                    NextBridge.Latest?.RequestId == pause.RequestId &&
                    NextBridge.Latest?.Receipt == pause.Receipt,
                    "Restoring reviewed roles must only change presentation.");
                if (OS.GetCmdlineUserArgs().Contains("--next-w1-speaker-portrait-test"))
                    pause = await TestW1SpeakerStageAsync(pause);
                await CaptureW1SurfaceAsync(capture, "live-passage", W1Scroll.Passage);
                if (OS.GetCmdlineUserArgs().Contains("--next-w1-speaker-portrait-test"))
                {
                    var previous = pause;
                    await AdvanceW1ReadingAsync(previous);
                    pause = await WaitFor(f => f.SessionId == previous.SessionId && f.RequestId >= 0 &&
                        f.RequestId != previous.RequestId && f.FunctionName == "COM300" && f.InputType == "EnterKey");
                    await WaitForPresentationAsync(pause);
                    var oldSize = GetWindow().Size;
                    GetWindow().Size = new Vector2I(1280, 720);
                    await WaitForLayout(4);
                    AssertNative(!W1SpeakingPortrait.IsVisibleInTree() && !W1Scroll.Speaker.IsVisibleInTree() &&
                        W1Scroll.Passage.Text.Contains("keep the lantern lit") && !W1Scroll.Passage.Text.Contains("〔角色发言 · "),
                        "A new native WAIT without an authored line replayed the old speaker.");
                    GetWindow().Size = oldSize;
                    GD.Print("ERATW_W1_SPEAKER_NO_REPLAY:PASS newWait=true oldTextOnly=true");
                }
                liveRequest = pause.RequestId;
                await AdvanceW1ReadingAsync(pause);
            }
            var talked = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
                f.RequestId != chosen.RequestId && f.FunctionName == "MENU" &&
                f.Region?.Action is { Function: "COM300", Progress: "function-returned" });
            await WaitForPresentationAsync(talked);
            if (livePreview)
            {
                AssertNative(!W1Scroll.Passage.Text.Contains("[枝声🌿]", StringComparison.Ordinal) &&
                    talked.Receipt?.RequestId == liveRequest,
                    "Leaving the original WAIT did not clear the previous passage from the live rail.");
                AssertNative(W1Scroll.FindChild("ScrollSpeakingPortrait", true, false) is not Control { Visible: true },
                    "A past speaker kept the stage after leaving the native Wait.");
                GD.Print("ERATW_H07_LIVE_READING:PASS verifiedRoles=true unknownPlain=true nativeWait=true nativeClear=true liveToggle=true");
            }
            AssertNative((livePreview ? talked.Receipt?.RequestId == liveRequest : talked.Receipt?.Value == "300") &&
                W1Refuses(KeyOf(chosen), "300") &&
                ReadEvents(journal, beforeTalk).Any(e => e.Kind == "append" &&
                e.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal)),
                "Native dialogue did not reach the ordered journal before the menu cleared it.");
            AssertNative(talked.Region?.Action is { } completedCommand &&
                ReadEvents(journal, beforeTalk).Any(e => e.Kind == "append" &&
                    e.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal) &&
                    e.Source?.Function == completedCommand.Function &&
                    e.Line is { PlainText: true, CommandRequest: { } request } && request == completedCommand.RequestId),
                "The actual conversation append is missing its source-bound command request.");
            EnsureW1Reading();
            var jump = W1Button("RecentConversationHistory");
            ReturnW1ToPeople(talked);
            await WaitForLayout(3);
            AssertNative(_worldPage == WorldPage.People && W1InView(jump) && !jump.Disabled &&
                !W1Scroll.IsVisibleInTree() && NextBridge.Latest?.RequestId == talked.RequestId &&
                NextBridge.Latest?.Receipt == talked.Receipt,
                "Reopening people after the conversation did not preserve the review and wait.");
            jump.GrabFocus();
            AssertNative(jump.HasFocus(), "The current conversation cannot be reviewed from the keyboard.");
            AssertNative(!_worldStatus.Text.Contains(confirmedTarget, StringComparison.Ordinal),
                "A later real interaction carried an old target confirmation as a new result.");
            GD.Print("ERATW_W1_TARGET_CONFIRMATION:PASS queuedNotSuccess=true observedOnce=true inspectionIndependent=true laterCleared=true");
            var nativeAction = talked.Region!.Action!;
            AssertNative(nativeAction.Before.Spirit is { } beforeSpirit && nativeAction.After?.Spirit is { } afterSpirit &&
                beforeSpirit != afterSpirit && summary!.IsVisibleInTree() &&
                summary.Text.Contains("原生返回时", StringComparison.Ordinal) &&
                summary.Text.Contains($"玩家精神：调用前 {beforeSpirit}，返回时 {afterSpirit}", StringComparison.Ordinal) &&
                !summary.Text.Contains("结算", StringComparison.Ordinal) &&
                NextBridge.Latest?.RequestId == talked.RequestId && NextBridge.Latest?.Receipt == talked.Receipt,
                "The returned interaction did not show the actual observed player state without implying settlement.");
            GD.Print("ERATW_W1_CONVERSATION_OBSERVED:PASS masterValues=true nativeReturn=true sameWait=true");
            W1Key(Key.Enter);
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (_historyLoading && deadline.Elapsed.TotalSeconds < 4)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(ReadingHistory && (_playerHistory || _historyOffset >= beforeTalk) &&
                _historyText.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal),
                "The history shortcut missed the original conversation records.");
            if (_playerHistory)
                AssertNative(!_historyText.Text.Contains("H04_STATE:", StringComparison.Ordinal) &&
                    !_historyText.Text.Contains("MoveInspect peopleSaveLoad", StringComparison.Ordinal) &&
                    !_historyText.Text.Contains("Move · Inspect people · Save · Load", StringComparison.Ordinal),
                    "The modern review included unrelated original HUD or menu rows.");
            if (OS.GetCmdlineUserArgs().Contains("--next-h07-history-preview"))
            {
                const string original = "The gardener says the river is calm today.";
                const string narrator = "Evening mist hangs over the water.";
                const string dialoguePart = "[枝声🌿]", narratorPart = "[薄雾]";
                const string mixed = dialoguePart + narratorPart;
                const string partial = "[known fragment][unknown fragment]";
                const string unknown = "An unlabelled ripple goes by.";
                var preview = W1Button("HistoryPerformancePreview");
                string raw = _historyText.Text;
                AssertNative(raw.Contains(mixed, StringComparison.Ordinal) && raw.Contains(unknown, StringComparison.Ordinal) &&
                    raw.Contains(partial, StringComparison.Ordinal) &&
                    !raw.Contains("〔角色发言〕", StringComparison.Ordinal), "Raw history should remain the default.");
                PressW1Button(preview);
                AssertNative(preview.ButtonPressed &&
                    _historyText.Text.Contains("〔角色发言〕\n" + original, StringComparison.Ordinal) &&
                    _historyText.Text.Contains("〔旁白〕\n" + narrator, StringComparison.Ordinal) &&
                    _historyText.Text.Contains("〔角色发言〕\n" + dialoguePart + "\n〔旁白〕\n" + narratorPart, StringComparison.Ordinal) &&
                    _historyText.Text.Contains(narratorPart + "\n" + partial, StringComparison.Ordinal) &&
                    !_historyText.Text.Contains("〔角色发言〕\n" + partial, StringComparison.Ordinal) &&
                    !_historyText.Text.Contains("〔旁白〕\n" + partial, StringComparison.Ordinal),
                    "Complete mixed original lines need ordered UTF-16 segments, while partial lines must remain plain.");
                await CaptureW1SurfaceAsync(capture, "history", _historyText);
                PressW1Button(_historyTechnical);
                AssertNative(_historyText.Text.Contains(original, StringComparison.Ordinal) &&
                    !_historyText.Text.Contains("〔角色发言〕", StringComparison.Ordinal),
                    "Technical history was overwritten by a display heading.");
                PressW1Button(_historyTechnical);
                PressW1Button(preview);
                AssertNative(_historyText.Text == raw && NextBridge.Latest?.RequestId == talked.RequestId,
                    "Toggling role presentation changed the raw record or consumed input.");
                GD.Print("ERATW_H07_HISTORY_PREVIEW:PASS original=true narrator=true role=true mixedOrdered=true partialPlain=true rawRestored=true sameWait=true");
            }
            if (_playerHistory)
            {
                AssertNative(!_historyNext.IsVisibleInTree() && !_historyTechnical.IsVisibleInTree() &&
                    !_historySessions.IsVisibleInTree(), "Player review exposed retired technical controls.");
                await TestPlayerBacklogAsync();
                long start = _historyOffset;
                if (!_historyPrevious.Disabled)
                {
                    PressW1Button(_historyPrevious);
                    AssertNative(_historyOffset < start &&
                        _historyText.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal),
                        "Loading earlier player paragraphs lost the bookmarked conversation.");
                }
                AssertNative(NextBridge.Latest?.RequestId == talked.RequestId &&
                    NextBridge.Latest?.Receipt == talked.Receipt, "Player review consumed native input.");
                GD.Print("ERATW_W1_BOOKMARK_ROUNDTRIP:PASS playerReview=true earlierContent=true sameVM=true");
            }
            else
            {
                long destination = _historyOffset;
                int backCount = 0;
                while (!_historyPrevious.Disabled && backCount < 24)
                {
                    PressW1Button(_historyPrevious);
                    deadline.Restart();
                    while (_historyLoading && deadline.Elapsed.TotalSeconds < 4)
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    backCount++;
                }
                AssertNative(destination > 0 && destination % HistoryPageSize != 0 && backCount > 0 &&
                    _historyOffset == 0 && _historyPrevious.Disabled, $"History bookmark fixture not useful: destination={destination}, current={_historyOffset}, back={backCount}.");
                string firstHistoryRange = _historyLocation.Text;
                for (int forward = 0; forward < backCount && !_historyNext.Disabled; forward++)
                {
                    PressW1Button(_historyNext);
                    deadline.Restart();
                    while (_historyLoading && deadline.Elapsed.TotalSeconds < 4)
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                AssertNative(_historyOffset == destination &&
                    _historyText.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal) &&
                    NextBridge.Latest?.RequestId == talked.RequestId && NextBridge.Latest?.Receipt == talked.Receipt,
                    $"W1_BOOKMARK_ROUNDTRIP: forward did not return to saved dialogue page {destination}, landed on {_historyOffset}.");
                AssertNative(firstHistoryRange.StartsWith($"记录 1–{destination % HistoryPageSize} /", StringComparison.Ordinal),
                    $"The first bookmark page overlapped its successor: {firstHistoryRange}.");
                GD.Print("ERATW_W1_BOOKMARK_ROUNDTRIP:PASS firstPagePartition=true exactPage=true sameVM=true");
            }
            if (_playerHistory) W1Key(Key.Escape);
            else PressW1Button(W1Button("HistoryReturn"));
            AssertNative(!ReadingHistory && jump.HasFocus() && NextBridge.Latest?.RequestId == talked.RequestId,
                "Reviewing recent native output consumed input or lost exploration focus.");
            LeaveW1WorldForReading();
            ReturnW1ToPeople(talked);
            AssertNative(_worldHeading.HasFocus() && !jump.HasFocus() &&
                NextBridge.Latest?.RequestId == talked.RequestId && NextBridge.Latest?.Receipt == talked.Receipt,
                "Ordinary modern navigation focused the previous conversation or consumed input.");
            GD.Print("ERATW_W1_CONVERSATION_RETURN:PASS people=true keyboardReview=true manualNormalFocus=true sameWait=true");
            PressW1Button(W1Button("WorldBack"));
            AssertNative(_worldAtlas is { Visible: true } && NextBridge.Latest?.SessionId == first.SessionId,
                "Native interaction did not return through the existing atlas.");
            var saved = await SaveW1WorldAsync(await CheckW1TimedActorAsync(talked));
            await TestWarmRestoreWorkbenchAsync(saved);
            GD.Print("ERATW_W1_MOVEMENT:PASS observed=true explicit=true sameVM=true noPreviewInput=true encounter=true staleRefused=true cancel=true ambiguousFallback=true observedTarget=true observedConversation=true nativeTalk=true recentHistory=true surfaceContrast=true requestedWindow=true nativeAtlas=true readingPlace=true observedRelations=true nativePersonText=true");
            await CloseAsync(0);
        }
        catch (Exception error)
        {
            GD.PushError("ERATW_W1_MOVEMENT:FAIL " + error);
            await CloseAsync(1);
        }
    }
}
