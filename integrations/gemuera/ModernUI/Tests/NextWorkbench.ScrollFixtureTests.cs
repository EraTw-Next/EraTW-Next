#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // Inspect the actual mounted controls. No replacement model or fake command transport.
    private sealed partial class ScrollView
    {
        internal TextureRect FixtureSky => _sky;
        internal Control FixtureFallback => _landscape;
        internal Label FixtureCaption => _locNameLabel;
        internal Label FixtureTimer => _timerLabel;
        internal Button FixtureHistory => _historyKey;
        internal Button FixtureAppearance => _settingsKey;
        internal Panel FixtureSettings => _quickSettings;
        internal string FixtureTheme => BetaThemes[_themeIndex].Id;
        internal Button FixtureSend => _sendAnswer;
        internal LineEdit FixtureInput => _answer;
        internal Label FixtureHeading => _confirmTitle;
        internal RichTextLabel FixtureBody => _confirmBody;
        internal Control FixtureAnswers => _answers;
    }

    private async Task TestScrollBackdropAsync(NativeFrame frame, bool portrait)
    {
        if (_backdropProfile is null) return;
        var view = _scroll!;
        var sky = view.FixtureSky;
        var texture = sky.Texture;
        AssertNative(texture is not null && texture.GetWidth() == (portrait ? 64 : 160) &&
            texture.GetHeight() == (portrait ? 192 : 120), "Unexpected fixture background dimensions.");
        var mode = portrait ? TextureRect.StretchModeEnum.KeepAspectCentered : TextureRect.StretchModeEnum.KeepAspectCovered;
        foreach (var size in new Vector2I[] { new(1280, 720), new(720, 420), new(1280, 720) })
        {
            await ResizeReadingFixtureAsync(size);
            AssertScrollFit(size);
            AssertNative(ReferenceEquals(sky.Texture, texture) && sky.StretchMode == mode && view.HasBackdrop &&
                sky.GetGlobalRect().Grow(1).Encloses(view.GetGlobalRect()) &&
                view.FixtureFallback.IsVisibleInTree() == portrait && view.FixtureCaption.IsVisibleInTree(),
                $"Backdrop lost its fit, matte or caption at {size}: {sky.StretchMode}.");
            AssertPendingScroll(frame);
        }
        GD.Print($"ERATW_BACKDROP_COMPOSITION:PASS portrait={portrait.ToString().ToLowerInvariant()} sameVM=true");
    }

    private async Task CheckScrollFallbackAsync(NativeFrame frame)
    {
        var view = _scroll!;
        var caption = view.FixtureCaption;
        var logical = caption.GetRect();
        foreach (var size in new Vector2I[] { new(640, 420), new(720, 600), new(1280, 720) })
        {
            await ResizeReadingFixtureAsync(size);
            AssertScrollFit(size);
            var art = view.FixtureFallback;
            AssertNative(view.FixtureSky.Texture == null && art.IsVisibleInTree() &&
                art.GetGlobalRect().Grow(1).Encloses(view.GetGlobalRect()) && caption.IsVisibleInTree() &&
                caption.GetRect().IsEqualApprox(logical) && !caption.GetGlobalRect().Intersects(view.Passage.GetGlobalRect()) &&
                GetViewportRect().Grow(1).Encloses(caption.GetGlobalRect()) && ScrollReady(),
                $"Missing fallback, caption or usable wait at {size}: {art.GetGlobalRect()}.");
            AssertPendingScroll(frame);
        }
    }

    private async Task TestScrollAppearanceAsync(NativeFrame waiting)
    {
        var view = _scroll!;
        string? mode = OS.GetCmdlineUserArgs().FirstOrDefault(s => s.StartsWith("--next-appearance-test-mode="))
            ?.Split('=', 2)[1];
        if (_appearancePath is { } path)
        {
            string? original = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
            var expected = new AppearancePreference(BlueHour, new Color("#222F3D"), BodyTypeface.Serif, true);
            switch (mode)
            {
                case "write":
                    AssertNative(original is null && _savedAppearance is null && !TryParseAccent("#222", out _),
                        "A clean fixture loaded a preference or accepted a short accent.");
                    PublishDefaultAppearance(path, expected);
                    AssertNative(ReadDefaultAppearance(path) == expected, "Explicit preference did not round-trip.");
                    break;
                case "read":
                    AssertNative(_savedAppearance == expected && view.FixtureTheme == "scarlet_mansion",
                        "A fresh process did not recover the selected scroll theme and saved preference.");
                    break;
                case "legacy":
                    AssertNative(_savedAppearance == new AppearancePreference(BlueHour, null, BodyTypeface.Sans),
                        "Version-one appearance migration lost the preset.");
                    break;
                case "malformed":
                case "unknown":
                    AssertNative(_savedAppearance is null && _appearanceNotice != null && _appliedPalette == WarmPaper,
                        "A corrupt or future appearance was applied.");
                    break;
                default: throw new InvalidOperationException("Missing appearance fixture mode.");
            }
            if (mode != "write")
                AssertNative(System.IO.File.ReadAllText(path) == original, "Opening an appearance changed it.");
            GD.Print($"ERATW_APPEARANCE_DEFAULT:PASS mode={mode} sameVM=true");
        }
        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        AssertScrollFit(GetWindow().Size);
        var opener = view.FixtureAppearance;
        AssertNative(opener.IsVisibleInTree() && !opener.Disabled, "Scroll appearance button is unreachable.");
        var history = view.FixtureHistory;
        var auto = view.GetNode<Button>("BetaReading/BetaAuto");
        var reveal = view.GetNode<Button>("BetaReading/ScrollReveal");
        var hide = view.GetNode<Button>("BetaReading/ScrollHide");
        var tools = new[] { history, auto, reveal, hide };
        AssertNative(tools.All(b => b.IsVisibleInTree()) && tools.SequenceEqual(tools.OrderBy(b => b.GetGlobalRect().Position.X)),
            "Scroll reading controls were missing or reordered.");
        OnScreen(history, auto, reveal, hide, view.Passage);
        AssertPendingScroll(waiting);
        GD.Print("ERATW_READING_TOOLBAR:PASS order=true compact=true sameVM=true");
        opener.GrabFocus();
        PhysicalClick(opener);
        await WaitForLayout();
        var pane = view.FixtureSettings;
        AssertNative(pane.IsVisibleInTree() && GetViewportRect().Grow(1).Encloses(pane.GetGlobalRect()),
            $"Scroll settings did not open within the short window: pane={pane.GetGlobalRect()} " +
            $"visible={pane.IsVisibleInTree()} focus={FocusOwner?.GetPath()} ready={ScrollReady()} top={_overlays.Top}.");
        var keys = pane.GetChildren().OfType<Button>().Where(b => b.IsVisibleInTree() && !b.Disabled).ToArray();
        var initial = GetWindow().GuiGetFocusOwner();
        TapShortcut(Key.Tab);
        await WaitForLayout();
        AssertNative(initial != null && GetWindow().GuiGetFocusOwner() is Button next && next != initial && keys.Contains(next),
            "Tab did not advance within the appearance window.");
        foreach (var down in new[] { true, false })
        {
            using var key = new InputEventKey { Keycode = Key.Tab, ShiftPressed = true, Pressed = down };
            GetWindow().PushInput(key, true);
        }
        AssertNative(initial!.HasFocus(), "Reverse Tab did not restore appearance focus.");
        var before = view.DrawerPaper;
        var theme = keys.Single(b => b.Text == view.BetaThemeName);
        var alternate = keys.First(b => b != theme && b.Position.Y == theme.Position.Y);
        int size = view.DrawerSize;
        var minus = keys.Single(b => b.Text == "－");
        var plus = keys.Single(b => b.Text == "＋");
        PhysicalClick(alternate);
        await WaitForLayout();
        AssertNative(view.DrawerPaper != before && view.BetaThemeName == alternate.Text, "Theme did not reach the scroll.");
        PhysicalClick(theme);
        bool increase = size < 42;
        PhysicalClick(increase ? plus : minus);
        await WaitForLayout();
        int requested = size + (increase ? 1 : -1);
        AssertNative(view.DrawerSize == requested && view.Passage.GetThemeFontSize("normal_font_size") == requested,
            "Quick type change missed the actual passage.");
        PhysicalClick(increase ? minus : plus);
        await WaitForLayout();
        AssertNative(view.DrawerPaper == before && view.DrawerSize == size, "Quick reading preferences did not restore.");
        if (mode == "write")
        {
            PhysicalClick(keys.Single(k => k.Name == "scarlet_mansion"));
            await WaitForLayout();
            using var settings = new ConfigFile();
            AssertNative(view.FixtureTheme == "scarlet_mansion" &&
                settings.Load(PlayerSettingPath("next-scroll.cfg")) == Error.Ok &&
                settings.GetValue("appearance", "theme", "").AsString() == view.FixtureTheme &&
                settings.GetValue("appearance", "size", 0).AsInt32() == size,
                "The clicked scroll theme was not written for the next process.");
        }
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(!pane.IsVisibleInTree() && ScrollReady(), "Escape failed to return the scroll.");
        AssertPendingScroll(waiting);
        GD.Print("ERATW_APPEARANCE_KEYS:PASS compact=true forward=true reverse=true escape=true sameVM=true");
        GD.Print("ERATW_SCROLL_THEME:PASS compact=true type=true theme=true restore=true sameVM=true");
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
    }

    private async Task<NativeFrame> TestScrollInputContextAsync(NativeFrame frame)
    {
        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        var view = _scroll!;
        var next = await Act(frame, "87", "NEXT_CONTEXT_CONTINUE");
        await WaitForPresentationAsync(next);
        await WaitForLayout();
        AssertNative(next.InputType == "EnterKey" && !view.FixtureInput.IsVisibleInTree() &&
            view.Passage.IsVisibleInTree() && ScrollReady(), "Continue wait has an editable answer or no passage.");
        view.Passage.GrabFocus();
        PushEnter();
        var text = await WaitFor(f => f.SessionId == next.SessionId && f.RequestId != next.RequestId &&
            f.InputType == "StrValue" && Transcript(f).Contains("NEXT_CONTEXT_TEXT", StringComparison.Ordinal));
        await WaitForPresentationAsync(text);
        await WaitForLayout();
        var input = view.FixtureInput;
        var send = view.FixtureSend;
        AssertNative(text.Receipt is { Outcome: "handled" } && text.Receipt.RequestId == next.RequestId &&
            input.IsVisibleInTree() && input.Editable && input.AccessibilityName == "请输入文字" &&
            send.IsVisibleInTree() && send.Text == "提交" && !send.Disabled, "Missing current text prompt.");
        OnScreen(input, send, view.FixtureHeading);
        AssertScrollFit(GetWindow().Size);
        AssertPendingScroll(text);
        GD.Print("ERATW_SHORT_READING:PASS passage=true action=true input=true reflow=true sameVM=true");
        input.Text = "灯下等候";
        view.FixtureHistory.GrabFocus();
        PhysicalClick(view.FixtureHistory);
        await WaitForLayout();
        AssertNative(ReadingHistory && !ScrollReady() && !Submit(text, "discarded"), "History allowed background input.");
        TapShortcut(Key.Escape);
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        AssertPendingScroll(text);
        AssertNative(input.Editable && input.Text == "灯下等候" && ScrollReady(), "History discarded a live draft.");
        input.GrabFocus();
        PushEnter();
        await WaitForLayout();
        AssertPendingScroll(text);
        AssertNative(input.Text == "灯下等候", "Editor Enter bypassed the explicit submit action.");
        var hit = send.GetGlobalRect().GetCenter();
        foreach (var mode in new[] { "return", "drag", "double", "edit", "restore" })
        {
            ReadingPointer(hit, true, twice: mode == "double");
            if (mode is "return" or "drag")
            {
                foreach (var point in new[] { mode == "return" ? Vector2.Zero : hit + new Vector2(20, 0), hit })
                {
                    using var motion = new InputEventMouseMotion {
                        Position = point, GlobalPosition = point, ButtonMask = MouseButtonMask.Left };
                    GetViewport().PushInput(motion, true);
                }
            }
            if (mode is "edit" or "restore")
            {
                input.Text = "换一行";
                if (mode == "restore")
                {
                    input.EmitSignal(LineEdit.SignalName.TextChanged, input.Text);
                    input.Text = "灯下等候";
                }
            }
            ReadingPointer(hit, false);
            await WaitForLayout();
            AssertPendingScroll(text);
            AssertNative(input.Text == (mode == "edit" ? "换一行" : "灯下等候") &&
                NextBridge.Latest?.Receipt == text.Receipt && !send.Disabled,
                $"Cancelled answer press changed the draft or submitted: {mode}.");
            input.Text = "灯下等候";
        }
        send.GrabFocus();
        PushEnter();
        var ended = await WaitFor(f => f.SessionId == text.SessionId && f.RequestId != text.RequestId &&
            f.InputType == "IntValue" && Transcript(f).Contains("NEXT_CONTEXT_RECEIVED:灯下等候", StringComparison.Ordinal));
        await WaitForPresentationAsync(ended);
        await WaitForLayout();
        AssertNative(ScrollAnswerButtons(ended).Length == 16 && input.Text.Length == 0 &&
            ended.Receipt is { Outcome: "handled", Value: "灯下等候" } && ended.Receipt.RequestId == text.RequestId,
            "New number prompt kept a stale draft or text was not consumed.");
        GD.Print("ERATW_INPUT_DRAFT:PASS freshPromptEmpty=true sameWaitDraft=true guardedPress=true");
        GD.Print("ERATW_INPUT_CONTEXT:PASS continue=true text=true number=true sameVM=true");
        return ended;
    }
}
