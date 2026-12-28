#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    // Read the actual focused controls. No duplicate test widgets or fixture-side submission.
    private sealed partial class ScrollView
    {
        internal LineEdit HostEditor => _answer;
        internal Button HostSend => _sendAnswer;
        internal RichTextLabel HostDocument => _confirmBody;
        internal Label HostHeading => _confirmTitle;
        internal Button HostSettings => _hudSettings;
        internal Control[] HostTargets => [_hudSettings, _historyKey, _settingsKey, _confirmBody, _answer,
            Passage, .. _confirmButtons];
        internal Button HostOption(int i) => _confirmButtons[i];
        internal Button? HostHeld => _pressedAnswer;
        internal int HostPage => _answerStart;
        internal bool HostQuestion(NativeFrame frame) => _question?.SameInput(frame) == true;
    }

    private void CheckScrollWait(NativeFrame wait)
    {
        AssertModernTree();
        AssertNative(_scroll!.IsVisibleInTree() && _boundScroll?.SameInput(wait) == true &&
            NextBridge.Latest is { } live && live.SameInput(wait) && live.Receipt == wait.Receipt &&
            _submittedRevision != wait.Revision && ScrollReady(),
            $"Scroll did not own {wait.FunctionName}/{wait.RequestId}: focus={FocusOwner?.Name}, " +
            $"visible={_scroll!.IsVisibleInTree()} bound={_boundScroll?.RequestId} latest={NextBridge.Latest?.RequestId}");
    }

    private async Task<NativeFrame> FollowingHostWaitAsync(NativeFrame previous, string marker, string? value = null)
    {
        var next = await WaitFor(f => f.SessionId == previous.SessionId && f.RequestId >= 0 &&
            f.RequestId != previous.RequestId);
        AssertNative(Transcript(next).Contains(marker) &&
            next.Receipt is { Outcome: "handled", Progress: "next-wait", IntentId: not null } r &&
            r.SessionId == previous.SessionId && r.RequestId == previous.RequestId && r.Revision == previous.Revision &&
            r.DecisionId == previous.DecisionId && r.FollowingRequestId == next.RequestId && r.ObservedRevision == next.Revision &&
            (value == null || r.Value == value), $"Wrong receipt for {marker}: {next.Receipt}");
        await WaitForPresentationAsync(next);
        await WaitForLayout(4);
        if (next.Primitive != null)
        {
            AssertModernTree();
            AssertNative(_boardFrame?.SameInput(next) == true && !ScrollReady() &&
                _primitivePanel.IsVisibleInTree(), "Primitive did not acquire the wait");
        }
        else CheckScrollWait(next);
        return next;
    }

    private async Task<NativeFrame> AnswerScrollAsync(NativeFrame wait, string answer, string marker)
    {
        var ui = _scroll!;
        CheckScrollWait(wait);
        AssertNative(ui.HostQuestion(wait) && ui.HostEditor.IsVisibleInTree() && ui.HostEditor.Editable &&
            ui.HostSend.IsVisibleInTree() && !ui.HostSend.Disabled,
            $"No live scroll editor for {wait.InputType}/{wait.RequestId}: scroll={wait.TrialScrollInput} " +
            $"value={wait.ValueEntry != null} focus={FocusOwner?.Name} window={GetWindow().HasFocus()}");
        ui.HostEditor.GrabFocus();
        ui.HostEditor.Text = answer;
        TapShortcut(Key.Enter);
        await WaitForLayout(2);
        CheckScrollWait(wait);
        AssertNative(ui.HostEditor.Text == answer, "Editor Enter lost the unsubmitted draft");
        PhysicalClick(ui.HostSend);
        return await FollowingHostWaitAsync(wait, marker, answer);
    }

    private async Task<NativeFrame> AdvanceScrollAsync(NativeFrame previous, string marker, Key key)
    {
        CheckScrollWait(previous);
        var passage = _scroll!.Passage;
        var reveal = Stopwatch.StartNew();
        while (passage.VisibleCharacters >= 0 && reveal.Elapsed.TotalSeconds < 2) await WaitForLayout(1);
        AssertNative(passage.VisibleCharacters < 0, "Scroll text did not finish revealing");
        passage.Deselect();
        passage.GrabFocus();
        AssertNative(passage.IsVisibleInTree() && passage.HasFocus() && previous.InputType is "AnyKey" or "EnterKey",
            "Missing live scroll passage");
        var point = passage.GetGlobalRect().GetCenter();
        using var hover = new InputEventMouseMotion { Position = point, GlobalPosition = point };
        GetViewport().PushInput(hover, true);
        ReadingPointer(point, true);
        await WaitForLayout(1);
        CheckScrollWait(previous);
        if (key != Key.None) TapShortcut(key);
        else ReadingPointer(point, false);
        var next = await FollowingHostWaitAsync(previous, marker);
        if (key != Key.None) ReadingPointer(point, false);
        await WaitForLayout(3);
        CheckScrollWait(next);
        return next;
    }

    private async Task TestBoardEndAsync()
    {
        var previous = NextBridge.Latest!;
        CheckScrollWait(previous);
        _scroll!.Passage.GrabFocus();
        TapShortcut(Key.Enter);
        var frame = await FollowingHostWaitAsync(previous, "FRONTEND_BOARD_");
        for (int i = 0; i < 120 && (!_boardReady || !_board.IsVisibleInTree()); i++) await WaitForLayout(1);
        AssertNative(frame.Primitive?.Layers.Length == 1 && _board.IsVisibleInTree() && _boardReady &&
            _board.GetChildCount() == 1, "Missing native CBG");
        var sprite = _board.GetChild<EmueraImage>(0);
        AssertNative(sprite.SourceTexture != null && sprite.IsVisibleInTree() &&
            sprite.VisibilityLayer != 0, "Expected a visible renderer-sourced image");
        var prefs = _preferences.Current;
        var key = (Key)((long)Key.F1 + prefs.PrivacyKey - 1);
        _primitiveArea.GrabFocus();
        var bounds = sprite.GetGlobalRect();
        var point = bounds.Position + bounds.Size * .76f;
        async Task<float> Sample()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var img = GetViewport().GetTexture().GetImage();
            var px = point * GetWindow().ContentScaleFactor;
            var sample = img.GetPixel((int)px.X, (int)px.Y);
            return .2126f * sample.R + .7152f * sample.G + .0722f * sample.B;
        }
        bool pixels = CapturePath != null;
        float initial = pixels ? await Sample() : 0, peak = 0;
        foreach (bool solid in new[] { false, true })
        {
            _preferences.Update(prefs with { PrivacyCurtain = solid });
            for (int i = 0; i < 10; i++)
            {
                SendShortcut(Key.A, true);
                AssertNative(_keyDown?.Key == Key.A, "Privacy test did not start from an active board press");
                TapShortcut(key);
                SendShortcut(Key.A, false);
                await WaitForLayout(2);
                AssertNative(_privacy && AudioServer.IsBusMute(0) && _shield.Solid == solid &&
                    (sprite.VisibilityLayer == 0 || _board.VisibilityLayer == 0 || !sprite.IsVisibleInTree()) &&
                    PrimitiveBlocked() && _keyDown == null && _mouseDown == null,
                    "Private native image or active gesture remained");
                if (pixels) peak = Math.Max(peak, await Sample());
                PhysicalClick(sprite);
                TapShortcut(Key.B);
                await WaitForLayout(2);
                TapShortcut(key);
                await WaitForLayout(2);
                AssertNative(!_privacy && sprite.IsVisibleInTree() && sprite.VisibilityLayer != 0 &&
                    _board.VisibilityLayer != 0 && _primitiveIntent == null && _keyDown == null && _mouseDown == null &&
                    NextBridge.Latest?.SameInput(frame) == true, "Concealed board accepted input or failed to recover");
            }
        }
        float restored = pixels ? await Sample() : 0;
        _preferences.Update(prefs);
        GD.Print($"ERATW_BOARD_PIXELS gpu={pixels} before={initial:F3} maskedPeak={peak:F3} after={restored:F3}");
        AssertNative(!pixels || initial > .65f && peak < .32f && Math.Abs(initial - restored) < .02f,
            "Native image pixels did not follow privacy");
        GD.Print("ERATW_PRIVATE_BOARD:PASS default=10 curtain=10 media=false input=0 sameWait=true");
        var board = NextBridge.Latest!;
        AssertModernTree();
        AssertNative(board.InputType == "PrimitiveMouseKey" && _primitivePanel.IsVisibleInTree() &&
            _primitiveArea.HasFocus() && !PrimitiveBlocked() && !ScrollReady(), "Board lost exclusive input");
        SendShortcut(Key.B, true);
        AssertNative(_keyDown?.Key == Key.B && NextBridge.Latest?.SameInput(board) == true, "Board submitted on press");
        SendShortcut(Key.B, false);
        var tail = await FollowingHostWaitAsync(board, "FRONTEND_BOARD_END");
        AssertNative(!_primitivePanel.IsVisibleInTree() && _board.GetChildCount() == 0 &&
            tail.Receipt?.Origin == "primitive-ui" && tail.InputType is "EnterKey" or "AnyKey",
            $"Board leaked after release at {tail.InputType}, origin={tail.Receipt?.Origin}");
        GD.Print("ERATW_MODERN_BOARD_END:PASS nativeKey=true cleared=true scroll=true");
    }

    private async Task TestModernReadingAsync(NativeFrame reading)
    {
        var ui = _scroll!;
        var editor = ui.HostEditor;
        var document = ui.HostDocument;
        var passage = ui.Passage;
        CheckScrollWait(reading);
        AssertNative(reading.InputType == "StrValue" && ui.HostQuestion(reading) && editor.IsVisibleInTree() &&
            editor.Editable && document.IsVisibleInTree() && _screen.Count >= 500 &&
            document.GetParsedText().Contains("段落499") && document.GetParsedText().Contains("FRONTEND_MARKER second"),
            $"No 500-line scroll prompt: {_screen.Count} rows, document={document.GetParsedText().Length}");
        editor.GrabFocus();
        editor.Text = "未提交的草稿";
        var original = ReadDrawerLayout();
        double worst = 99;
        foreach (var theme in new[] { 1, 2, 3 })
        {
            ApplyDrawerLayout(new(24, 8, 24, theme, true));
            await WaitForLayout(4);
            var ink = passage.GetThemeColor("default_color");
            var matte = (StyleBoxFlat)passage.GetThemeStylebox("normal");
            foreach (var background in new[] { Colors.Black, Colors.White, new Color(.5f, .5f, .5f) })
                worst = Math.Min(worst, WorkbenchSurface.Contrast(ink, background.Blend(matte.BgColor)));
            var bar = document.GetVScrollBar();
            document.ScrollToParagraph(0);
            await WaitForLayout(1);
            AssertNative(bar.Value <= 1 && document.GetParsedText().Contains("FRONTEND_MARKER first"),
                "The first line of the long prompt was lost");
            document.ScrollToParagraph(document.GetParagraphCount() - 1);
            await WaitForLayout(2);
            AssertNative(passage.GetThemeFontSize("normal_font_size") == 24 &&
                passage.GetThemeConstant("line_separation") == 8 && matte.ContentMarginLeft == 24 &&
                bar.MaxValue > bar.Page && bar.MaxValue - bar.Page - bar.Value <= 1,
                $"Scroll theme {theme} lost the prompt tail or padding {bar.Value}/{bar.Page}/{bar.MaxValue}");
        }
        using var config = new ConfigFile();
        AssertNative(config.Load(PlayerSettingPath("next-scroll.cfg")) == Error.Ok &&
            config.GetValue("appearance", "size").AsInt32() == 24 &&
            config.Load(PlayerSettingPath("next-reading.cfg")) == Error.Ok &&
            config.GetValue("reading", "theme").AsInt32() == 3 && worst >= 4.5 &&
            editor.Text == "未提交的草稿" && editor.HasFocus(), "Typography changed draft, focus, contrast or persistence");
        ApplyDrawerLayout(original);
        await WaitForLayout(3);
        CheckScrollWait(reading);
        GD.Print($"ERATW_TYPE:PASS lines={_screen.Count} scale=true themes=9 minimum={worst:F2} persisted=true sameWait=true");
        await TestScrollDrawerAsync(reading, editor);
        await TestScrollBacklogAsync(editor);
        await TestScrollDisplayAsync(reading);
    }

    private async Task TestModernWaitsAsync(NativeFrame current)
    {
        void Right(bool down)
        {
            Vector2 p = _scroll!.Passage.GetGlobalRect().GetCenter();
            using var click = new InputEventMouseButton { Position = p, GlobalPosition = p, Pressed = down,
                ButtonIndex = MouseButton.Right, ButtonMask = down ? MouseButtonMask.Right : 0 };
            GetViewport().PushInput(click, true);
        }

        for (int i = 0; i < 20; i++)
        {
            string target = "FRONTEND_HOLD_" + i;
            current = i == 0 ? await AnswerScrollAsync(current, "draft", target) :
                await AdvanceScrollAsync(current, target, i % 2 == 1 ? Key.Enter : Key.KpEnter);
            await WaitForPresentationAsync(current);
            await WaitForLayout();
            CheckScrollWait(current);
            _scroll!.Passage.GrabFocus();
            var start = NextBridge.Latest!;
            AssertNative(start.RequestId >= 0 && start.InputType is "AnyKey" or "EnterKey" && start.SameInput(current),
                $"Not a wait {i}: {start.InputType}/{start.RequestId}");
            if (i == 0)
            {
                await TestScrollInterruptionsAsync(start);
                SendShortcut(Key.Ctrl, true, true);
                TapShortcut(Key.C, true);
                await ToSignal(GetTree().CreateTimer(.22), SceneTreeTimer.SignalName.Timeout);
                AssertNative(!Accelerating, "Ctrl+C accelerated");
                SendShortcut(Key.Ctrl, false);
            }
            if (i % 2 == 0)
            {
                _scroll!.Passage.GrabFocus();
                SendShortcut(Key.Ctrl, true, true);
            }
            else Right(true);
            var clock = Stopwatch.StartNew();
            while (!Accelerating && clock.Elapsed.TotalSeconds < .6) await WaitForLayout(1);
            AssertNative(Accelerating, $"No hold at {i}, mode=scroll focus={GetViewport().GuiGetFocusOwner()?.Name}");
            await WaitForLayout();
            if (i % 2 == 0)
            {
                var saved = _preferences.Current;
                foreach (Key code in new[] { Key.F10, Key.F8 })
                {
                    if (code == Key.F8)
                    {
                        _preferences.Update(saved with { PrivacyKey = 8 }, persist: false);
                        SendShortcut(Key.Ctrl, true, true);
                        clock.Restart();
                        while (!Accelerating && clock.Elapsed.TotalSeconds < .6) await WaitForLayout(1);
                        AssertNative(Accelerating, "No hold for remapped shortcut");
                    }
                    TapShortcut(code, ctrl: true);
                    AssertNative(_privacy && !Accelerating && AudioServer.IsBusMute(0), "Ctrl acceleration suppressed privacy");
                    SendShortcut(Key.Ctrl, false);
                    TapShortcut(code);
                }
                _preferences.Update(saved, persist: false);
            }
            else Right(false);
            await WaitForLayout();
            AssertNative(!Accelerating && NextBridge.Latest is { } end && end.SameInput(start) &&
                end.Receipt == start.Receipt && _submittedRevision != start.Revision && _scroll!.HostEditor.Text.Length == 0,
                $"A presentation gesture advanced wait {i}");
        }
        GD.Print("ERATW_HOLDS:PASS realWaits=20 ctrl=10 right=10 unintended=0 copy=true");
        current = await AdvanceScrollAsync(current, "FRONTEND_HOLD_20", Key.KpEnter);
        current = await AdvanceScrollAsync(current, "FRONTEND_HOLD_21", Key.None);
        current = await AdvanceScrollAsync(current, "FRONTEND_HOLD_22", Key.None);
        GD.Print("ERATW_READING_ADVANCE:PASS enter=10 keypad=10 click=2 doubleSubmit=0");
        var graphic = await AdvanceScrollAsync(current, "FRONTEND_GRAPHIC", Key.Enter);
        var ui = _scroll!;
        var clip = _mediaWindow!;
        var timer = Stopwatch.StartNew();
        while (!clip.IsPlaying && timer.Elapsed.TotalSeconds < 5) await WaitForLayout(1);
        AssertNative(ui.HostQuestion(graphic) && graphic.Choices.Length == 30 &&
            graphic.SceneMediaKeys is ["NEXT_STATIC"] && clip.IsPlaying &&
            (!clip.Visible || !clip.GetGlobalRect().Intersects(ui.Passage.GetGlobalRect())),
            "Decorative media did not leave the live scroll prompt intact");
        GD.Print("ERATW_IMAGE_MENU:PASS modernOwner=true choices=30 protected=true");
        var first = ui.HostOption(0);
        AssertNative(first.IsVisibleInTree() && !first.Disabled && first.GetMeta("native_value").AsString() == "1",
            "First image-menu button lost its value");
        PhysicalClick(first);
        var dense = await FollowingHostWaitAsync(graphic, "FRONTEND_DENSE", "1");
        await TestDenseScrollAsync(dense);
    }

    private async Task TestDenseScrollAsync(NativeFrame dense)
    {
        var ui = _scroll!;
        AssertNative(dense.Choices.Length == 30 && ui.HostQuestion(dense) && !_mediaWindow!.IsPlaying,
            "Expected a text-only prompt with 30 choices");
        // The opener can disappear on redisplay. Returning without an origin
        // must focus the live prompt, never the first actionable answer.
        FocusOwner?.ReleaseFocus();
        ToggleSettings();
        AssertNative(DrawerOpen && _overlays.Top == UiLayer.Settings, "No drawer over the dense prompt");
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(!DrawerOpen && ui.HostHeading.HasFocus(), "Back lost the current prompt without an opener");
        CheckScrollWait(dense);
        await TestScrollFloatingAsync(dense);
        await TestScrollPressAsync(dense);
        await CheckScrollButtonsAsync(dense);
        ui.HostHeading.GrabFocus();
        void Preview(int index)
        {
            CheckScrollWait(dense);
            AssertNative(_hotkeys.PreviewIndex == index && ui.HostOption(index).HasFocus() &&
                ui.HostEditor.Text.Length == 0, $"Preview {index} was {_hotkeys.PreviewIndex}, page={ui.HostPage}");
        }
        TapShortcut(Key.Key1); Preview(0);
        TapShortcut(Key.Key0); Preview(9);
        TapShortcut(Key.Backspace); Preview(0);
        TapShortcut(Key.Key1); Preview(10);
        for (int i = 11; i < 30; i++) { TapShortcut(Key.Down); Preview(i); }
        TapShortcut(Key.Key9); TapShortcut(Key.Key9); TapShortcut(Key.Enter);
        AssertNative(_hotkeys.PreviewIndex == -1, "Invalid prefix selected a button");
        CheckScrollWait(dense);
        TapShortcut(Key.Escape);
        TapShortcut(Key.Key1); TapShortcut(Key.Kp1); Preview(10);
        TapShortcut(Key.Backspace); TapShortcut(Key.Key0); Preview(9);
        TapShortcut(Key.Tab);
        await WaitForLayout();
        AssertNative(ui.HostOption(10).HasFocus() && _hotkeys.Digits.Length == 0,
            "Explicit focus should supersede the numeric prefix");
        SendShortcut(Key.Enter, true);
        AssertNative(ui.HostHeld == ui.HostOption(10), "Tab did not arm the actual eleventh option");
        SendShortcut(Key.Enter, true, echo: true);
        SendShortcut(Key.Enter, false);
        await FollowingHostWaitAsync(dense, "FRONTEND_CHOSEN_11", "11");
        GD.Print("ERATW_DENSE:PASS choices=30 digits=1/10/11 preview=true paged=true rejected=99 confirm=11 once=true");
    }

    private async Task TestScrollInterruptionsAsync(NativeFrame wait)
    {
        var profile = _preferences.Current;
        void SameWait(string gesture) =>
            AssertNative(NextBridge.Latest is { } next && next.SameInput(wait) && next.Receipt == wait.Receipt &&
                _submittedRevision != wait.Revision, $"Reading interruption submitted {gesture}");
        if (CapturePath is { } directory) await CaptureScrollThemesAsync(wait, directory);
        int points = _scroll!.DrawerSize;
        var center = _scroll.Passage.GetGlobalRect().GetCenter();
        foreach (var direction in new[] { MouseButton.WheelUp, MouseButton.WheelDown })
        {
            ReadingPointer(center, true, direction, ctrl: true);
            ReadingPointer(center, false, direction, ctrl: true);
            await WaitForLayout(2);
            int expected = direction == MouseButton.WheelUp ? points + 2 : points;
            AssertNative(_scroll.DrawerSize == expected && _scroll.Passage.GetThemeFontSize("normal_font_size") == expected,
                "Ctrl+Wheel did not zoom exactly once");
            SameWait("Ctrl+Wheel");
        }
        int cases = 0;
        foreach (string mode in new[] { "privacy", "restore", "solid", "settings", "blur", "right", "wheel",
            "zoom", "drag", "return", "selection", "double" })
        {
            _preferences.Update(profile with { PrivacyCurtain = mode == "solid", PrivacyKey = 10 }, persist: false);
            _scroll!.Passage.Deselect();
            await WaitForLayout(3);
            _scroll!.Passage.GrabFocus();
            var p = _scroll!.Passage.GetGlobalRect().GetCenter();
            if (mode == "selection")
            {
                _scroll.Passage.SelectAll();
                AssertNative(_scroll.Passage.GetSelectedText().Contains("FRONTEND_HOLD_0"), "No live selection to protect");
            }
            ReadingPointer(p, true, twice: mode == "double");
            await WaitForLayout(1);
            switch (mode)
            {
                case "privacy": TapShortcut(Key.F10); break;
                case "restore": case "solid": case "settings":
                    var key = mode == "settings" ? Key.F2 : Key.F10;
                    TapShortcut(key);
                    await WaitForLayout(2);
                    TapShortcut(key);
                    break;
                case "blur":
                    _shortcuts._Notification((int)NotificationApplicationFocusOut);
                    await WaitForLayout(2);
                    _shortcuts._Notification((int)NotificationApplicationFocusIn);
                    break;
                case "right": case "wheel": case "zoom":
                    var other = mode == "right" ? MouseButton.Right : MouseButton.WheelUp;
                    ReadingPointer(p, true, other, ctrl: mode == "zoom");
                    ReadingPointer(p, false, other, ctrl: mode == "zoom");
                    break;
                case "drag": case "return":
                    Vector2 drag = new(60, 24);
                    void Move(Vector2 by)
                    {
                        p += by;
                        using var motion = new InputEventMouseMotion { Position = p, GlobalPosition = p,
                            Relative = by, ButtonMask = MouseButtonMask.Left };
                        GetViewport().PushInput(motion, true);
                    }
                    Move(drag);
                    if (mode == "return") Move(-drag);
                    break;
            }
            await WaitForLayout(2);
            SameWait(mode + " down");
            ReadingPointer(p, false);
            await WaitForLayout(3);
            SameWait(mode + " up");
            if (_privacy) TapShortcut(Key.F10);
            if (ReadingHistory) TapShortcut(Key.Escape);
            if (mode == "zoom")
            {
                ReadingPointer(p, true, MouseButton.WheelDown, ctrl: true);
                ReadingPointer(p, false, MouseButton.WheelDown, ctrl: true);
            }
            cases++;
        }
        _preferences.Update(profile, persist: false);
        _scroll!.Passage.Deselect();
        await WaitForLayout(5);
        SameWait("return to bottom");
        GD.Print($"ERATW_READING_INTERRUPTS:PASS cases={cases} submitted=0 sameWait=true");
    }

    private async Task TestScrollPressAsync(NativeFrame frame)
    {
        var ui = _scroll!;
        var baseline = _preferences.Current;
        string draft = ui.HostEditor.Text;
        for (int repeat = 0; repeat < 10; repeat++)
        foreach (Key overlay in new[] { Key.F2, Key.F10, Key.F8 })
        {
            _preferences.Update(baseline with { PrivacyKey = overlay == Key.F8 ? 8 : 10,
                PrivacyCurtain = overlay == Key.F8 }, persist: false);
            foreach (Key code in new[] { Key.Enter, Key.KpEnter, Key.None })
            {
                ui.HostHeading.GrabFocus();
                TapShortcut(Key.Key1);
                await WaitForLayout(2);
                var target = ui.HostOption(0);
                var hit = target.GetGlobalRect().GetCenter();
                void Activate(bool down)
                {
                    if (code != Key.None) { SendShortcut(code, down); return; }
                    using var mouse = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down,
                        Position = hit, GlobalPosition = hit, ButtonMask = down ? MouseButtonMask.Left : 0 };
                    GetViewport().PushInput(mouse, true);
                }
                Activate(true);
                AssertNative(ui.HostHeld == target, $"No active press at {code}/{overlay}");
                TapShortcut(overlay);
                Activate(false);
                TapShortcut(overlay);
                await WaitForLayout(2);
                var state = target.GetDrawMode();
                AssertNative(target.HasFocus() && !_privacy && !DrawerOpen &&
                    state is not (BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed) &&
                    ui.HostHeld == null && ui.HostEditor.Text == draft &&
                    NextBridge.Latest is { } end && end.SameInput(frame) && end.Receipt == frame.Receipt,
                    $"Stale press at {code}/{overlay} draw={state} focus={target.HasFocus()} pending={ui.HostHeld == target}");
                TapShortcut(Key.Escape);
            }
        }
        _preferences.Update(baseline);
        GD.Print("ERATW_INTERRUPTED:PASS keyboard=60 mouse=30 stale=0 sameWait=true");
    }

    private async Task TestScrollFloatingAsync(NativeFrame dense)
    {
        var ui = _scroll!;
        var clip = _mediaWindow!;
        var art = _artPanel!;
        var prefs = _preferences.Current;
        const string sample = "     . .   .\n   /      \\\n   |  夜  |\n    \\____/";
        AssertNative(_artPopup.Show(101, "F002", 1, sample), "Neutral art page rejected");
        art.Content.Text = _artPopup.Text;
        // Exercise the same real clip through the window API on this plain-text decision.
        string path = System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ERATW_SCENE_MEDIA")!, "NEXT_STATIC.gif");
        AssertNative(clip.Play(path, clip.Epoch), $"Window refused current epoch {clip.Epoch}");
        AssertNative(!ui.HostEditor.IsVisibleInTree() && ui.HostHeading.IsVisibleInTree(),
            "An option-only prompt should present its navigation heading");
        ui.HostHeading.GrabFocus();
        var timer = Stopwatch.StartNew();
        while (!clip.IsPlaying && timer.Elapsed.TotalSeconds < 4) await WaitForLayout(1);
        await WaitForLayout();
        void CheckWindows()
        {
            AssertNative(art.Visible && clip.Visible && !art.GetGlobalRect().Intersects(clip.GetGlobalRect()) &&
                ui.HostHeading.HasFocus(), $"Floating panels at {Size}: {art.Visible} {art.GetRect()} / {clip.IsPlaying} {clip.Visible} {clip.GetRect()}");
            foreach (var panel in new Control[] { art, clip })
            foreach (var control in new Control[] { ui.HostEditor, ui.HostSend, ui.HostDocument, ui.Passage, ui.HostHeading })
                AssertNative(!control.IsVisibleInTree() || !panel.GetGlobalRect().Intersects(control.GetGlobalRect()),
                    $"{panel.Name} over {control.Name}: {panel.GetGlobalRect()} / {control.GetGlobalRect()}");
        }
        CheckWindows();
        await TestScrollDisplayAsync(dense, true);
        CheckWindows();
        _preferences.Update(prefs with { PrivacyKey = 8, PrivacyCurtain = true });
        bool muted = AudioServer.IsBusMute(0);
        await WaitForLayout(2);
        AssertNative(ui.HostHeading.HasFocus(), $"Rebinding lost prompt focus: {FocusOwner?.Name}, visible={ui.HostHeading.IsVisibleInTree()}");
        for (int i = 0; i < 10; i++)
        {
            TapShortcut(Key.F8, ctrl: i % 2 == 0);
            await WaitForLayout(2);
            AssertNative(_privacy && _shield.Solid && AudioServer.IsBusMute(0) && !art.Visible && !clip.Visible,
                "Curtain failed to cover host");
            TapShortcut(Key.Key1);
            TapShortcut(Key.Enter);
            TapShortcut(Key.F8);
            await WaitForLayout(2);
            CheckWindows();
            AssertNative(!_privacy && !_shield.Solid && AudioServer.IsBusMute(0) == muted && ui.HostEditor.Text.Length == 0 &&
                NextBridge.Latest?.SameInput(dense) == true, "Curtain leaked input or retained mute");
        }
        _preferences.Update(prefs);
        _artPopup.Close(101, "test");
        art.Content.Text = "";
        await WaitForLayout();
        GD.Print("ERATW_FLOATING:PASS dense=30 realGif=true neutralArt=true remap=F8 curtain=10 overlap=0");
    }

    private async Task CaptureScrollThemesAsync(NativeFrame wait, string directory)
    {
        var passage = _scroll!.Passage;
        var parent = passage.GetParent<Control>();
        var original = ReadDrawerLayout();
        var background = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        var half = new ColorRect { Color = Colors.White, MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(background);
        parent.MoveChild(background, passage.GetIndex());
        background.AddChild(half);
        half.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        half.AnchorLeft = .5f;
        try
        {
            foreach (int theme in new[] { 1, 2, 3 })
            {
                ApplyDrawerLayout(new(24, 8, 24, theme, true));
                await WaitForLayout(6);
                background.Position = passage.Position;
                background.Size = passage.Size;
                AssertNative(passage.IsVisibleInTree() && passage.GetParsedText().Contains("FRONTEND_HOLD_0"),
                    "The themed passage has no visible story");
                foreach (string backdrop in new[] { "black", "white", "split" })
                {
                    background.Color = backdrop == "white" ? Colors.White : Colors.Black;
                    half.Visible = backdrop == "split";
                    await WaitForLayout(2);
                    await CaptureDisplay(directory, $"theme-{theme}-{backdrop}");
                    CheckScrollWait(wait);
                }
            }
            GD.Print("ERATW_SCROLL_THEMES:PASS papers=3 backdrops=3 sameWait=true");
        }
        finally
        {
            background.Free();
            ApplyDrawerLayout(original);
        }
        await WaitForLayout(6);
    }

    private async Task TestScrollDisplayAsync(NativeFrame wait, bool floating = false)
    {
        if (CapturePath is not { } directory) return;
        var ui = _scroll!;
        var prefs = _preferences.Current;
        var start = GetWindow().Size;
        var draft = ui.HostEditor.Text;
        var art = _artPanel!;
        var clip = _mediaWindow!;
        if (floating)
            _preferences.Update(prefs with {
                ArtLayout = prefs.ArtLayout with { Dock = DockEdge.Left, Scale = .85f },
                MediaLayout = prefs.MediaLayout with { Dock = DockEdge.Right, Scale = 1.15f }
            });
        foreach (var (width, height, percent) in new[] { (1920,1080,100), (2560,1440,125), (2560,1440,150), (3840,2160,200) })
        {
            string tag = $"{width}-{percent}";
            var full = new Vector2I(width, height);
            GetWindow().Size = full;
            _preferences.Update(_preferences.Current with { ScalePercent = percent });
            await WaitForLayout(8);
            var scale = GetWindow().ContentScaleFactor;
            AssertNative(GetWindow().Size == full && Mathf.IsEqualApprox(scale, percent / 100f) &&
                (Size * scale - (Vector2)full).Length() < 2, $"Physical size mismatch {full} / {Size} at {scale}");
            await CaptureDisplay(directory, (floating ? "scroll-options-" : "scroll-reading-") + tag);
            OnScreen([.. ui.HostTargets, art, clip]);
            GD.Print($"ERATW_DPI {tag} dense={floating} scale={scale} body={Size} prompt={ui.HostDocument.GetGlobalRect()}");
            if (!floating)
            {
                using var image = GetViewport().GetTexture().GetImage();
                var text = ui.HostDocument.GetGlobalRect();
                var region = new Rect2I((Vector2I)(text.Position * scale), (Vector2I)(text.Size * scale));
                using var glyphs = image.GetRegion(region);
                AssertNative(glyphs.SavePng(System.IO.Path.Combine(directory, $"glyphs-reading-{tag}.png")) == Error.Ok,
                    "Could not save glyphs from the visible scroll prompt");
            }
            var first = (art.GetGlobalRect(), clip.GetGlobalRect());
            for (int i = 0; i < (floating ? 3 : 1); i++)
            {
                if (floating)
                {
                    AssertNative(art.Visible && clip.Visible, $"Missing media windows at {tag}");
                    GetWindow().Size = new Vector2I(640, 360);
                    await WaitForLayout(7);
                    AssertNative(GetWindow().Size == new Vector2I(640, 360) && GetWindow().ContentScaleFactor == 1,
                        $"Small window: {GetWindow().Size} / {Size}");
                    if (i == 0) await CaptureDisplay(directory, "scroll-compact-" + tag);
                }
                OnScreen([.. ui.HostTargets, art, clip]);
                var body = ui.HostDocument;
                AssertNative(body.Size.Y >= body.GetThemeFont("normal_font").GetHeight(body.GetThemeFontSize("normal_font_size")),
                    $"Compact prompt cannot display one complete line at {tag}");
                if (!floating)
                {
                    PhysicalClick(ui.HostEditor);
                    AssertNative(ui.HostEditor.IsVisibleInTree() && ui.HostEditor.HasFocus(), $"Missed editor at {tag}");
                }
                AssertNative(ui.HostSettings.IsVisibleInTree() && !ui.HostSettings.Disabled, "Settings inaccessible");
                PhysicalClick(ui.HostSettings);
                await WaitForLayout();
                var close = (Button)_drawer.FindChild("SettingsClose", true, false)!;
                AssertNative(DrawerOpen && close.IsVisibleInTree(), "Drawer not accessible");
                OnScreen(close);
                if (i == 0) await CaptureDisplay(directory, (floating ? "compact-drawer-" : "drawer-") + tag);
                PhysicalClick(close);
                await WaitForLayout();
                AssertNative(!DrawerOpen && ui.HostEditor.Text == draft && FocusOwner is { } owner &&
                    owner.IsVisibleInTree() && ui.IsAncestorOf(owner), $"Drawer lost focus or draft at {tag}");
                if (floating) ui.HostHeading.GrabFocus();
                else ui.HostEditor.GrabFocus();
                if (!floating) continue;
                GetWindow().Size = full;
                await WaitForLayout(7);
                OnScreen([.. ui.HostTargets, art, clip]);
                AssertNative(art.Visible && clip.Visible && ui.HostHeading.HasFocus() && art.GetGlobalRect().IsEqualApprox(first.Item1) &&
                    clip.GetGlobalRect().IsEqualApprox(first.Item2), $"Lost docking at {tag} round {i}");
            }
            CheckScrollWait(wait);
        }
        GetWindow().Size = start;
        _preferences.Update(prefs);
        await WaitForLayout(8);
        if (floating) GD.Print("ERATW_DISPLAY:PASS nativeFramebuffers=4 shrinkRestore=12 physicalClicks=true");
    }

    private async Task CheckScrollButtonsAsync(NativeFrame wait)
    {
        var ui = _scroll!;
        var old = GetWindow().Size;
        int clicks = 0;
        var small = new Vector2I(640, 360);
        var samples = new[] { (old, 18), (small, 18), (small, 30), (small, 36) };
        if (CapturePath != null)
            samples = [.. samples, (new Vector2I(640, 492), 18), (new Vector2I(920, 360), 36)];
        var original = ReadDrawerLayout();
        foreach (var (size, type) in samples)
        {
            GetWindow().Size = size;
            ApplyDrawerLayout(new(type, 8, 24, 1, true));
            await WaitForLayout(6);
            ui.HostHeading.GrabFocus();
            TapShortcut(Key.Key1);
            for (int step = 0; step < 60; ++step)
            {
                int i = step < 30 ? step : 59 - step;
                if (step is not (0 or 30)) TapShortcut(step < 30 ? Key.Down : Key.Up);
                await WaitForLayout(2);
                var button = ui.HostOption(i);
                var row = button.GetGlobalRect();
                AssertNative(button.HasFocus() && button.IsVisibleInTree() && !button.Disabled &&
                    button.GetMeta("native_value").AsString() == wait.Choices[i].Value &&
                    button.GetParent<Control>().GetGlobalRect().Grow(1).Encloses(row) && GetViewportRect().Encloses(row),
                    $"Choice {i + 1} clipped at {type}px {Size}, row={row} page={ui.HostPage}");
                var p = row.GetCenter();
                using var motion = new InputEventMouseMotion { Position = p, GlobalPosition = p };
                GetViewport().PushInput(motion, true);
                ReadingPointer(p, true);
                AssertNative(ui.HostHeld == button, $"Choice {i + 1} missed its press");
                ++clicks;
                using var away = new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left };
                GetViewport().PushInput(away, true);
                AssertNative(ui.HostHeld == null, "Leaving the option did not cancel the press");
                if (step >= 30)
                {
                    using var back = new InputEventMouseMotion
                        { Position = p, GlobalPosition = p, ButtonMask = MouseButtonMask.Left };
                    GetViewport().PushInput(back, true);
                }
                ReadingPointer(step < 30 ? Vector2.Zero : p, false);
                AssertNative(ui.HostHeld == null && NextBridge.Latest?.SameInput(wait) == true,
                    "A cancelled click left a stale intent");
            }
            TapShortcut(Key.Key2); TapShortcut(Key.Key7);
            await WaitForLayout(3);
            AssertNative(ui.HostPage > 0 && ui.HostOption(26).HasFocus() &&
                GetViewportRect().Encloses(ui.HostOption(26).GetGlobalRect()), $"Numeric preview clipped at {type}px");
            TapShortcut(Key.Escape);
            ui.HostHeading.GrabFocus();
            TapShortcut(Key.Key1);
            AssertNative(ui.HostPage == 0 && ui.HostOption(0).HasFocus(), "Lost first answer after returning");
            TapShortcut(Key.Escape);
            CheckScrollWait(wait);
        }
        ApplyDrawerLayout(original);
        GetWindow().Size = old;
        await WaitForLayout(6);
        GD.Print($"ERATW_DENSE_HITS:PASS buttons={clicks} clipped=0 leaked=0");
    }

    private async Task TestScrollDrawerInterruptionsAsync(NativeFrame reading, LineEdit editor)
    {
        var original = _preferences.Current;
        string draft = editor.Text;
        _preferences.Update(original with { PrivacyKey = 10, PrivacyCurtain = true, SettingsPage = 1 });
        TapShortcut(Key.F2);
        TapShortcut(Key.F10);
        AssertNative(!DrawerOpen && !_privacy && editor.HasFocus(), "Editor accepted single-key shortcuts");
        _preferences.Update(_preferences.Current with { PrivacyKey = 8 }, persist: false);
        for (int i = 0; i < 10; i++)
        {
            TapShortcut(Key.F10);
            TapShortcut(Key.F8);
            AssertNative(editor.IsVisibleInTree() && editor.HasFocus() && editor.Editable && !_privacy &&
                editor.Text == draft, "An unbound F10 or remapped key stole the active draft");
            TapShortcut(Key.F8, ctrl: true);
            AssertNative(_privacy && AudioServer.IsBusMute(0), "Modified privacy key missed the active editor");
            TapShortcut(Key.F8);
            AssertNative(!_privacy && editor.HasFocus() && editor.Text == draft &&
                NextBridge.Latest?.SameInput(reading) == true, "Privacy did not restore the editor");
        }
        _preferences.Update(_preferences.Current with { PrivacyKey = 10 }, persist: false);
        GD.Print("ERATW_EDITOR_KEYS:PASS bare=20 modified=10 retainedDraft=true");
        TapShortcut(Key.F2, ctrl: true);
        await WaitForLayout();
        foreach (string name in new[] { "MasterLevel", "MusicLevel", "MediaLevel" })
        {
            var slider = (HSlider)_drawer.FindChild(name, true, false)!;
            for (int i = 0; i < 10; ++i)
            {
                slider.GrabFocus();
                await WaitForLayout(1);
                var point = slider.GetGlobalRect().GetCenter();
                point.X += (i % 2 == 0 ? 0 : -.1f) * slider.Size.X;
                void Click(bool down)
                {
                    using var click = new InputEventMouseButton { Position = point, GlobalPosition = point,
                        ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 };
                    GetViewport().PushInput(click, true);
                }
                double old = slider.Value;
                Click(true);
                double chosen = slider.Value;
                AssertNative(chosen != old && slider.HasFocus(), $"No slider press on {name} at {i}");
                TapShortcut(Key.F10);
                AssertNative(_shortcuts.Covered, "Curtain did not take input");
                Click(false);
                TapShortcut(Key.F10);
                await WaitForLayout(1);
                point.X += slider.Size.X * .25f;
                using var motion = new InputEventMouseMotion { Position = point, GlobalPosition = point };
                GetViewport().PushInput(motion, true);
                AssertNative(slider.Value == chosen && slider.HasFocus() && !_privacy,
                    $"Stale {name} drag {chosen} -> {slider.Value}");
            }
        }
        await TestDrawerToggleDragAsync(reading);
        foreach (string name in new[] { "AutoMute", "Curtain" })
        for (int i = 0; i < 10; i++)
        {
            _preferences.Update(_preferences.Current with { PrivacyCurtain = true });
            _drawer.SelectPage(name == "Curtain" ? 2 : 1);
            await WaitForLayout(2);
            var toggle = (Button)_drawer.FindChild(name, true, false)!;
            var prior = _preferences.Current;
            toggle.GrabFocus();
            await WaitForLayout(2);
            bool before = toggle.ButtonPressed;
            SendShortcut(Key.Enter, true);
            TapShortcut(Key.F10);
            AssertNative(_shortcuts.Covered, "Curtain did not interrupt the toggle");
            SendShortcut(Key.Enter, false);
            TapShortcut(Key.F10);
            await WaitForLayout(2);
            bool depressed = toggle.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;
            AssertNative(depressed == before && toggle.ButtonPressed == before && toggle.HasFocus() &&
                _preferences.Current == prior, $"Interrupted {name} changed appearance or state");
            TapShortcut(Key.Enter);
            AssertNative(toggle.ButtonPressed != before, "Next toggle press was lost");
        }
        await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
        var disk = new PresentationSettings(ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json")));
        AssertNative(disk.Current == _preferences.Current && NextBridge.Latest?.SameInput(reading) == true &&
            NextBridge.Latest.Receipt == reading.Receipt && draft == editor.Text, "Stale preference, draft or receipt");
        TapShortcut(Key.F2);
        _preferences.Update(original);
        await WaitForLayout(2);
        GD.Print("ERATW_DRAWER_PRESS:PASS slider=30 toggle=20 stale=0 sameWait=true persisted=true");
    }

    private async Task TestScrollDrawerAsync(NativeFrame reading, LineEdit editor)
    {
        await TestScrollDrawerInterruptionsAsync(reading, editor);
        var original = _preferences.Current;
        _preferences.Update(original with { SettingsPage = 1 });
        string draft = editor.Text;
        for (int i = 0; i < 5; ++i)
        {
            AssertNative(editor.HasFocus() && draft.Length != 0, "Drawer test requires a draft");
            SendShortcut(Key.F2, true, ctrl: true);
            SendShortcut(Key.F2, true, ctrl: true, echo: true);
            SendShortcut(Key.F2, false, ctrl: true);
            await WaitForLayout();
            AssertNative(DrawerOpen && _drawer.FindChild("MasterLevel", true, false) is HSlider { } master && master.HasFocus(),
                $"F2 did not open on Master at {i}, focus={GetWindow().GuiGetFocusOwner()?.Name}");
            TapShortcut(Key.Key1);
            for (int j = 0; j < 4; j++)
            {
                Key code = j < 2 ? Key.F10 : Key.F8;
                _preferences.Update(_preferences.Current with { PrivacyKey = j < 2 ? 10 : 8 });
                TapShortcut(code, ctrl: true);
                AssertNative(_privacy && AudioServer.IsBusMute(0), "Privacy key unavailable in settings");
                var curtain = (Button)_drawer.FindChild("Curtain", true, false)!;
                var saved = _preferences.Current;
                TapShortcut(Key.Enter);
                TapShortcut(Key.Escape);
                TapShortcut(Key.F2);
                await WaitForLayout(1);
                AssertNative(_privacy && DrawerOpen && !curtain.IsVisibleInTree() && _preferences.Current == saved &&
                    _shortcuts.Covered, "Hidden drawer accepted input");
                TapShortcut(code, ctrl: true);
                AssertNative(_privacy && _shortcuts.Covered, "Modified shortcut uncovered an overlay");
                TapShortcut(code);
                AssertNative(DrawerOpen && !_privacy && sliderFocus() && _preferences.Current == saved,
                    "Drawer round trip lost the visible target");
                bool sliderFocus() => _drawer.FindChild("MasterLevel", true, false) is HSlider slider && slider.HasFocus();
                _preferences.Update(_preferences.Current with { PrivacyCurtain = original.PrivacyCurtain,
                    PrivacyKey = original.PrivacyKey });
            }
            for (int t = 0; t < 14; t++)
            {
                TapShortcut(Key.Tab);
                AssertNative(_drawer.IsAncestorOf(GetWindow().GuiGetFocusOwner()), "Tab escaped the drawer");
            }
            if (i == 0)
            {
                var slider = (HSlider)_drawer.FindChild("MasterLevel", true, false)!;
                slider.GrabFocus();
                await WaitForLayout(2);
                double level = slider.Value;
                TapShortcut(Key.Left);
                await WaitForLayout();
                AssertNative(slider.Value < level && Mathf.IsEqualApprox(_preferences.Current.MasterVolume, .99f),
                    $"Volume arrow did not operate the focused slider {level} -> {slider.Value}");
            }
            TapShortcut(i % 2 == 0 ? Key.Escape : Key.F2);
            await WaitForLayout();
            AssertNative(!DrawerOpen && editor.HasFocus() && editor.Text == draft &&
                NextBridge.Latest?.SameInput(reading) == true && NextBridge.Latest.Receipt == reading.Receipt,
                $"Settings changed focus, draft or wait at {i}");
            var loaded = new PresentationSettings(ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json")));
            AssertNative(Mathf.IsEqualApprox(loaded.Current.MasterVolume, .99f), "Final slider position was not saved");
        }
        _preferences.Update(original);
        GD.Print("ERATW_DRAWER:PASS cycles=5 curtainDuringPrivacy=20 tab=true persisted=true draft=true sameWait=true");
    }

    private async Task TestScrollBacklogAsync(LineEdit editor)
    {
        var live = NextBridge.Latest ?? throw new InvalidOperationException("History requires a live wait.");
        AssertNative(_shown != null && live.SameInput(_shown), "History did not start on the displayed wait.");
        string draft = editor.Text;
        AssertNative(editor.HasFocus() && draft.Length > 0 && editor.Editable, "Need a focused draft before history.");
        var copied = new List<string>();
        var writer = _writeHistoryLine;
        _writeHistoryLine = copied.Add;
        void Press(Key key, bool ctrl = false, uint code = 0)
        {
            foreach (bool down in new[] { true, false })
            {
                using var input = new InputEventKey { Keycode = key, CtrlPressed = ctrl, Unicode = code, Pressed = down };
                GetWindow().PushInput(input, true);
            }
        }
        async Task Wait(Func<bool> ready, string reason)
        {
            var clock = Stopwatch.StartNew();
            do { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            while (!ready() && clock.Elapsed.TotalSeconds < 5);
            AssertNative(ready(), reason);
        }
        void CheckDraft()
        {
            var current = NextBridge.Latest;
            bool sameDraft = editor.Text == draft;
            bool sameInput = current?.SameInput(live) == true;
            bool sameReceipt = current?.Receipt == live.Receipt;
            AssertNative(sameDraft && sameInput && sameReceipt,
                $"History changed state. draft={sameDraft} input={sameInput} receipt={sameReceipt}");
        }
        try
        {
            AssertNative(!_showHistoryPerformancePreview, "Player history must open without technical access");
            ShowHistoryPage(_historyPaths.Count - 1, returnFocus: _scroll);
            await Wait(() => ReadingHistory && !_historyLoading, "Player review failed to open");
            AssertNative(_playerHistory && _paragraphs.Count == 0 && !_historyTechnical.IsVisibleInTree() &&
                _historyText.Text == "还没有可回顾的内容" && !_historySessions.IsVisibleInTree(),
                "Empty history exposed the technical journal");
            AssertNative(_historyLocation.Text.Contains("当前正文") && _backlog.IsVisibleInTree() &&
                _backlog.Query.PlaceholderText.Contains("仅查找当前正文"), "Missing scroll page search");
            var displayed = _scroll!.HostDocument.GetParsedText().TrimEnd('\r', '\n').Split('\n');
            var page = _scroll.CurrentSearchPage(_shown!);
            AssertNative(displayed.Length >= 500 && page == string.Join("\n", displayed.TakeLast(200)) &&
                !page.Contains(draft), "Current search scope exposed more than the last 200 displayed rows");
            Press(Key.F, ctrl: true);
            foreach (char c in "FRONTEND_MARKER") Press((Key)c, code: c);
            await Wait(() => _backlog.Count == 2 && _backlog.Result.Text == "FRONTEND_MARKER second",
                "Expected the two current-page matches only");
            Press(Key.Enter);
            AssertNative(_backlog.MatchNumber == 2 && _backlog.Result.Text == "FRONTEND_MARKER second",
                "Hidden earlier content leaked into page search");
            Press(Key.Escape);
            AssertNative(ReadingHistory && _historyText.HasFocus() && !_backlog.Result.Visible &&
                _backlog.Query.Text.Length == 0, "Escape skipped the search layer");
            Press(Key.Escape);
            await Wait(() => !ReadingHistory && editor.HasFocus(), "Player history lost the scroll editor");
            GD.Print("ERATW_PAGE_SEARCH:PASS visible=200 matches=2 review=0 exposedJournal=false sameWait=true");
            CheckDraft();
            await TestDeveloperHistoryAsync(async () =>
            {
                ShowHistoryPage(_historyPaths.Count - 1, returnFocus: editor);
                await Wait(() => ReadingHistory && !_historyLoading, "History failed to open.");
                AssertNative(!ScrollReady() && _historyText.HasFocus(), "History did not isolate game input.");
                Press(Key.F, ctrl: true);
                AssertNative(_backlog.Query.HasFocus(), "Ctrl+F did not focus search.");
                foreach (char c in "FRONTEND_MARKER") Press((Key)c, code: c);
                await Wait(() => _backlog.Count == 3 && _backlog.Result.Text.Contains("FRONTEND_MARKER first"),
                    "Expected three matching lines including a duplicate.");
                var profile = _preferences.Current;
                foreach (Key key in new[] { Key.F10, Key.F8 })
                {
                    if (key == Key.F8) _preferences.Update(profile with { PrivacyKey = 8 }, persist: false);
                    for (int i = 0; i < 10; i++)
                    {
                        Press(key);
                        AssertNative(!_privacy && _backlog.Query.HasFocus(), "Bare privacy shortcut while typing");
                        Press(key, ctrl: true);
                        AssertNative(_privacy && _backlog.Query.HasFocus() && AudioServer.IsBusMute(0), "Search intercepted privacy");
                        Press(key);
                    }
                }
                _preferences.Update(profile, persist: false);
                for (int i = 1; i <= 3; i++)
                {
                    await WaitForLayout(2);
                    var match = _backlog.Result.Text;
                    foreach (var direction in new[] { MouseButton.WheelUp, MouseButton.WheelDown })
                    {
                        Vector2 center = _backlog.Result.GetGlobalRect().GetCenter();
                        foreach (bool down in new[] { true, false })
                        {
                            using var wheel = new InputEventMouseButton { Position = center, GlobalPosition = center,
                                CtrlPressed = true, ButtonIndex = direction, Pressed = down };
                            GetViewport().PushInput(wheel, true);
                        }
                        await WaitForLayout(1);
                        int points = direction == MouseButton.WheelUp ? 23 : 21;
                        AssertNative(_scroll!.Passage.GetThemeFontSize("normal_font_size") == points &&
                            _backlog.Result.GetThemeFontSize("normal_font_size") == _historyText.GetThemeFontSize("normal_font_size") && _backlog.Count == 3 &&
                            _backlog.MatchNumber == i && _backlog.Query.HasFocus() && _backlog.Result.Text == match &&
                            _backlog.Query.Text == "FRONTEND_MARKER", $"Search zoom or match changed at {i}/{points}");
                        CheckDraft();
                    }
                    Press(Key.Enter);
                }
                CheckDraft();
                Press(Key.Enter);
                AssertNative(_backlog.Result.Text == "FRONTEND_MARKER second" && copied.Count == 0,
                    "Enter should advance only the selected match.");
                Press(Key.Tab);
                AssertNative(_backlog.Previous.HasFocus(), "Tab escaped search.");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var at = _backlog.CopyLine.GetGlobalRect().GetCenter();
                foreach (bool down in new[] { true, false })
                {
                    using var click = new InputEventMouseButton { Position = at, GlobalPosition = at,
                        ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down };
                    GetViewport().PushInput(click, true);
                }
                AssertNative(copied is ["FRONTEND_MARKER second"] && ReadingHistory,
                    "Copy did not select exactly one original line or leaked a click.");
                CheckDraft();
                Press(Key.F, ctrl: true);
                foreach (char c in "ZZZABSENT") Press((Key)c, code: c);
                await Wait(() => _backlog.Count == 0 && _backlog.Result.Text == "没有匹配的记录",
                    "No-match query retained an old result.");
                AssertNative(_backlog.CopyLine.Disabled && copied.Count == 1, "No-match copy was enabled.");

                // A single matching line can wrap for several screens.
                string longLine = "LONG_HEAD" + string.Concat(System.Linq.Enumerable.Repeat(" A123456789", 600)) + " LONG_TAIL";
                _backlog.Bind("历史", _ => new[] { longLine });
                Press(Key.F, ctrl: true);
                foreach (char c in "LONG_HEAD") Press((Key)c, code: c);
                var result = _backlog.Result;
                var bar = result.GetVScrollBar();
                await Wait(() => _backlog.Count == 1 && result.Text == longLine && bar.MaxValue > bar.Page * 2,
                    "Expected a scrollable long match");
                await WaitForLayout(2);
                Press(Key.Tab);
                AssertNative(_backlog.CopyLine.HasFocus(), "Tab did not skip disabled match controls");
                Press(Key.Tab);
                AssertNative(result.HasFocus(), "Matching text cannot be reached by keyboard");
                for (int cycle = 0; cycle < 3; ++cycle)
                {
                    Press(Key.Pagedown);
                    AssertNative(bar.Value > 0 && bar.Value <= bar.Page + 1, "Page Down skipped the match");
                    Press(Key.End);
                    AssertNative(Math.Abs(bar.Value - (bar.MaxValue - bar.Page)) < 1, "End missed the last line");
                    double end = bar.Value;
                    Press(Key.Pageup);
                    AssertNative(bar.Value < end && bar.Value > 0, "Page Up lost the match");
                    Press(Key.Home);
                    Press(Key.Down);
                    AssertNative(bar.Value > 0 && bar.Value < bar.Page, "Down did not move one line");
                    Press(Key.Up);
                    AssertNative(bar.Value == 0 && result.HasFocus() && _backlog.MatchNumber == 1, "Lost match focus");
                    CheckDraft();
                }
                Press(Key.F, ctrl: true);
                Press(Key.Tab);
                Press(Key.Enter);
                AssertNative(copied.Count == 2 && copied[1] == longLine && ReadingHistory,
                    "Keyboard copy truncated a long match");
                GD.Print($"ERATW_LONG_MATCH:PASS chars={longLine.Length} range={bar.MaxValue - bar.Page:F0} cycles=3 copy=true");
                Press(Key.Escape);
                AssertNative(ReadingHistory && _historyText.HasFocus() && !_backlog.Result.Visible, "Search closed the reader");
                Press(Key.F2);
                await WaitForLayout(2);
                AssertNative(!ReadingHistory && DrawerOpen && _overlays.Top == UiLayer.Settings, "Peer overlays overlapped");
                Press(Key.Escape);
                await Wait(() => !ReadingHistory && !DrawerOpen && editor.HasFocus() && editor.Editable, "Draft focus lost on Escape.");
                GD.Print("ERATW_STACK:PASS search=2 peer=true restored=true bareBlocked=20");
                CheckDraft();
            });
        }
        finally { _writeHistoryLine = writer; }
        GD.Print("ERATW_BACKLOG:PASS hits=3 zoom=3 absent=0 duplicate=true copy=1 draft=true sameWait=true");
    }
}
