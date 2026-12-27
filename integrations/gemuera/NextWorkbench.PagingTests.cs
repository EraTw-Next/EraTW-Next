#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task<NativeFrame> TestWrappedActionAsync(NativeFrame frame)
    {
        const string fullLabel = "沿石阶走到河边，在「Moon Gate」的灯下站一会儿。遠處還亮著一盞燈；在紙上寫下 River Log 01 和𠮷字，再畫個🙂。沿木橋慢慢走過去，不要驚動蘆葦間的鳥；等到水面平靜，再把看見的燈火和水紋記下來。繼續沿岸走，直到最後一盞燈在霧裡只剩一團小小的光。";
        const string second = "从桥头向北走，沿着石墙找到旧车站。把时刻表上最后一班列车的到达时间抄在本子里，再从候车室的窗边望向河对岸，直到渡船靠岸、乘客走下跳板，最后一盏路灯也熄灭。";
        var menu = await Act(frame, "85", "NEXT_WRAPPED_ACTIONS_BEGIN");
        await WaitForPresentationAsync(menu);
        AssertNative(menu.FunctionName == "NEXT_WRAPPED_ACTIONS" && menu.Choices.Length == 4 &&
            menu.Choices[0].Value == "131" && menu.Choices[0].Label == fullLabel &&
            menu.Choices[1].Value == "133" && menu.Choices[1].Label == second &&
            menu.Choices[2].Value == "132" && menu.Choices[2].Label == "东边的小门" &&
            menu.Choices[3].Value == "132" && menu.Choices[3].Label == "西边的小门",
            $"Native line continuations or independent equal-value actions were lost: " +
            $"{string.Join(" | ", menu.Choices.Select(c => c.Value + ":" + c.Label))}.");
        AssertNative(menu.Lines.Count(line => line.Length > 0 && fullLabel.Contains(line, StringComparison.Ordinal)) > 1,
            "Fixture did not exercise a real native line split.");
        var view = _scroll!;
        AssertNative(TextChoiceAllowed(menu, menu.Choices[0]) &&
            TextChoiceAllowed(menu, menu.Choices[1]) &&
            !TextChoiceAllowed(menu, menu.Choices[2]) && !TextChoiceAllowed(menu, menu.Choices[3]),
            "Search exposed an ambiguous action.");
        int original = view.DrawerSize;
        foreach (int type in new[] { 23, 36 })
        {
            await ResizeReadingFixtureAsync(new Vector2I(1920, 720));
            view.DrawerSize = type;
            await WaitForLayout(4);
            AssertScrollFit(GetWindow().Size);
            var wide = view.Passage.GetRect();
            AssertNative(view.Passage.GetThemeFontSize("normal_font_size") == type &&
                wide.Size.X > 0 && wide.Size.X < view.Size.X, "Reading size or measure was not applied.");
            await ResizeReadingFixtureAsync(new Vector2I(720, 420));
            AssertScrollFit(GetWindow().Size);
            AssertNative(view.Passage.GetRect() == wide, "Short window changed logical passage measure.");
            var keys = ScrollAnswerButtons(menu);
            AssertNative(keys[0].AccessibilityName == fullLabel && keys[0].TooltipText == fullLabel &&
                !keys[0].Disabled && !keys[1].Disabled && keys[2].Disabled && keys[3].Disabled &&
                keys[2].AccessibilityName == "东边的小门" && keys[3].AccessibilityName == "西边的小门",
                "Confirmation lost a long caption or merged ambiguous equal-valued choices.");
            view.FixtureHeading.GrabFocus();
            TapShortcut(Key.Tab);
            await WaitForLayout();
            var body = view.FixtureBody;
            AssertNative(keys[0].HasFocus() && keys[0].GetMeta("answer_short").AsBool() &&
                body.IsVisibleInTree() && body.Text.StartsWith(fullLabel, StringComparison.Ordinal) &&
                body.GetLineCount() > 2 && body.GetThemeFontSize("normal_font_size") == type - 4,
                $"The focused abbreviation did not expose the entire native caption at {type} px.");
            TapShortcut(Key.Tab);
            await WaitForLayout();
            AssertNative(keys[1].HasFocus() && keys[1].GetMeta("answer_short").AsBool() &&
                body.Text.StartsWith(second, StringComparison.Ordinal), "Second caption did not replace the first.");
            body.GetVScrollBar().Value = body.GetVScrollBar().MaxValue;
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = Key.Tab, ShiftPressed = true, Pressed = down };
                GetWindow().PushInput(key, true);
            }
            await WaitForLayout();
            AssertNative(keys[0].HasFocus() && body.Text.StartsWith(fullLabel, StringComparison.Ordinal) &&
                body.GetVScrollBar().Value <= 1, "Reverse Tab left another action in the preview.");
            AssertPendingScroll(menu);
            foreach (int index in new[] { 1, 0 })
            {
                PhysicalClick(keys[index]);
                await WaitForLayout();
                AssertPendingScroll(menu);
                AssertNative(keys[index].HasFocus() && body.Text.StartsWith(menu.Choices[index].Label,
                    StringComparison.Ordinal), $"Click did not reveal caption {index}.");
            }
            for (int step = 0; step < 6 && !body.HasFocus(); step++) TapShortcut(Key.Tab);
            await WaitForLayout();
            var bar = body.GetVScrollBar();
            AssertNative(body.HasFocus() && bar.Visible && bar.Value <= 1 && bar.Page > 0,
                $"Full caption is not keyboard accessible: focus={FocusOwner?.GetPath()} bar={bar.Value}/{bar.Page}/{bar.MaxValue}.");
            TapShortcut(Key.End);
            await WaitForLayout();
            AssertNative(body.HasFocus() && bar.Value > 0 && bar.Value + bar.Page >= bar.MaxValue - 1,
                $"End did not reach the bottom of the caption: {bar.Value}/{bar.Page}/{bar.MaxValue}.");
            using (var icon = new PlaceholderTexture2D { Size = new Vector2(12, 12) })
            {
                // Tab may have crossed either answer on its way to the body.
                string reading = body.Text.StartsWith(second, StringComparison.Ordinal) ? second : fullLabel;
                AssertNative(body.Text.StartsWith(reading, StringComparison.Ordinal), "Missing caption before icon refresh");
                var offset = bar.Value;
                keys[1].Disabled = true;
                view.ShowReadyIcon(_boundScroll!, 2, icon);
                await WaitForLayout();
                AssertNative(body.HasFocus() && body.Text.StartsWith(reading, StringComparison.Ordinal) &&
                    Math.Abs(bar.Value - offset) <= 1, $"Pending icon focus={body.HasFocus()} text={body.Text.StartsWith(reading)} offset={offset} now={bar.Value}/{bar.Page}/{bar.MaxValue}");
                keys[2].Icon = null;
                view.ShowReadyIcon(_boundScroll!, 1, icon);
                await WaitForLayout();
                AssertNative(body.HasFocus() && body.Text.StartsWith(reading, StringComparison.Ordinal) &&
                    Math.Abs(bar.Value - offset) <= 1, $"Ready icon focus={body.HasFocus()} text={body.Text.StartsWith(reading)} offset={offset} now={bar.Value}/{bar.Page}/{bar.MaxValue}");
                keys[1].Icon = null;
                var reread = keys[reading == second ? 1 : 0];
                PhysicalClick(reread);
                await WaitForLayout();
                AssertPendingScroll(menu);
                AssertNative(reread.HasFocus() && bar.Value <= 1 && body.Text.StartsWith(reading, StringComparison.Ordinal),
                    "Revisiting a scrolled caption did not restore the full answer before confirmation.");
                body.GrabFocus();
                TapShortcut(Key.End);
                await WaitForLayout();
                AssertNative(bar.Value > 0, "Caption did not scroll again after reselecting the answer.");
            }
            TapShortcut(Key.Home);
            await WaitForLayout();
            AssertNative(body.HasFocus() && bar.Value <= 1, "Home did not recover the first line of the caption.");
            AssertPendingScroll(menu);
            GD.Print($"ERATW_SCROLL_CAPTION:PASS px={type} tab=true fullText=true scroll=true sameVM=true");
        }
        view.DrawerSize = original;
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        AssertNative(view.Passage.GetThemeFontSize("normal_font_size") == original, "Restoring text size failed.");
        AssertPendingScroll(menu);
        GD.Print("ERATW_WIDE_MEASURE:PASS normal=true large=true restore=true sameVM=true");
        var target = ScrollAnswerButtons(menu)[0];
        target.GrabFocus();
        await WaitForLayout();
        PushEnter();
        var result = await WaitFor(f => f.SessionId == menu.SessionId && f.RequestId != menu.RequestId &&
            Transcript(f).Contains("NEXT_WRAPPED_ACTION_CHOSEN:131", StringComparison.Ordinal));
        AssertNative(!NextBridge.Choose(menu.DecisionId!, "131"), "Consumed long native choice was accepted twice.");
        AssertNative(result.Receipt is { Value: "131", Outcome: "handled" } receipt &&
            receipt.RequestId == menu.RequestId, "Long action lost its original value or request.");
        GD.Print("ERATW_ACTION_CONTINUATION:PASS fullLabel=true sameValues=true nativeLines=true selected=131");
        return result;
    }


    private Button[] ScrollAnswerButtons(NativeFrame frame)
    {
        var keys = _scroll!.FixtureAnswers.GetChildren().OfType<Button>()
            .Where(b => b.HasMeta("native_index") && b.IsVisibleInTree() && !b.IsQueuedForDeletion()).ToArray();
        AssertNative(keys.Length == frame.Choices.Length &&
            keys.Select((b, i) => b.GetMeta("native_index").AsInt32() == i &&
                b.GetMeta("native_value").AsString() == frame.Choices[i].Value).All(match => match),
            $"Missing, reordered or duplicate answer bindings: expected={frame.Choices.Length} actual={keys.Length}.");
        return keys;
    }

    private async Task<NativeFrame> TestActionPagingAsync(NativeFrame frame)
    {
        var menu = await Act(frame, "84", "NEXT_PAGED_ACTIONS_BEGIN");
        await WaitForPresentationAsync(menu);
        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        var view = _scroll!;
        AssertNative(menu.FunctionName == "NEXT_PAGED_ACTIONS" && menu.Choices.Length == 24 &&
            menu.Choices.Select(c => c.Value).SequenceEqual(Enumerable.Range(101, 24).Select(i => i.ToString())) &&
            ScrollReady() && ReferenceEquals(_boundScroll, _shown), "The paged fixture did not reach its live scroll.");
        int initialType = view.DrawerSize;
        view.DrawerSize = 23;
        await WaitForLayout(4);
        AssertScrollFit(GetWindow().Size);
        var keys = ScrollAnswerButtons(menu);
        var port = view.FixtureAnswers;
        var heading = view.FixtureHeading;
        var items = port.GetParent().GetChildren().OfType<Button>().Where(b => b.IsVisibleInTree()).ToArray();
        var previous = items.Single(b => b.AccessibilityName == "上一组");
        var next = items.Single(b => b.AccessibilityName == "下一组");
        int[] Visible() => keys.Where(b => port.GetGlobalRect().Grow(.5f).Encloses(b.GetGlobalRect()))
            .Select(b => b.GetMeta("native_index").AsInt32()).ToArray();
        int capacity = Visible().Length;
        AssertNative(capacity > 0 && capacity < keys.Length && port.ClipContents &&
            view.FixtureBody.IsVisibleInTree() && view.Passage.IsVisibleInTree(),
            $"Compact answer layout missing: capacity={capacity} port={port.GetGlobalRect()} key={keys[0].GetGlobalRect()}.");
        OnScreen(view.FixtureInput, view.FixtureSend, view.Passage, heading, previous, next, view.FixtureBody);
        void Verify(int offset)
        {
            var visible = Visible();
            int count = Math.Min(keys.Length - offset, capacity);
            AssertNative(visible.SequenceEqual(Enumerable.Range(offset, count)) &&
                previous.Disabled == (offset == 0) && next.Disabled == (offset + count == keys.Length) &&
                heading.Text.Contains($"{offset + 1}–{offset + count} 项 / 共 {keys.Length} 项", StringComparison.Ordinal),
                $"Wrong answer group: expected={offset} heading={heading.Text} indices={string.Join(',', visible)}.");
            OnScreen(visible.Select(i => keys[i]).ToArray());
            AssertPendingScroll(menu);
        }
        Verify(0);
        // The fixture records the number only. Its first caption exercises
        // the same confirmation as an actual return-to-title action.
        keys[0].GrabFocus();
        PushEnter();
        await WaitForLayout();
        AssertNative(_overlays.Top == UiLayer.Confirmation &&
            UiControl<Button>(_confirm, "SheetBack").HasFocus(), "Direct risky answer skipped safe confirmation.");
        var cancel = UiControl<Button>(_confirm, "SheetBack");
        cancel.ReleaseFocus();
        TapShortcut(Key.Tab);
        AssertNative(cancel.HasFocus(), "Tab without focus armed a destructive action.");
        cancel.ReleaseFocus();
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(_privacy && !cancel.IsVisibleInTree(), "Confirmation was not concealed.");
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(!_privacy && cancel.HasFocus(), "Unfocused confirmation did not restore to cancel.");
        AssertPendingScroll(menu);
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(keys[0].HasFocus() && !_confirm.Visible, "Cancel lost the original answer.");
        AssertPendingScroll(menu);
        AssertNative(SameTextTarget(menu, menu, 16) &&
            !SameTextTarget(menu, menu with { ScrollTargets = false }, 16) &&
            !SameTextTarget(menu, menu, -1) && !SameTextTarget(menu, menu, menu.Choices.Length),
            "A search result survived loss of the live text surface or an invalid source index.");
        var find = items.Single(b => b.Name == "ScrollFindAction");
        OnScreen(heading, find, previous, next);
        find.GrabFocus();
        PushEnter();
        await WaitForLayout();
        var search = UiControl<LineEdit>(_tools, "CommandSearch");
        AssertNative(_overlays.Top == UiLayer.Search && search.HasFocus(), "Search did not acquire focus.");
        void Filter(string term)
        {
            search.Text = term;
            search.EmitSignal(LineEdit.SignalName.TextChanged, term);
        }
        Filter("101");
        search.ReleaseFocus();
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(_privacy && !search.IsVisibleInTree(), "Search was not concealed.");
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(!_privacy && search.HasFocus() && search.Text == "101",
            "Search lost its query or focus after privacy.");
        AssertPendingScroll(menu);
        TapShortcut(Key.Down);
        PushEnter();
        await WaitForLayout();
        AssertNative(_overlays.Top == UiLayer.Confirmation && UiControl<Button>(_confirm, "SheetBack").HasFocus(),
            "Search gave a risky answer a different confirmation policy.");
        AssertPendingScroll(menu);
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(find.HasFocus() && !_confirm.Visible, "Search cancellation lost the opener.");
        PushEnter();
        await WaitForLayout();
        search = UiControl<LineEdit>(_tools, "CommandSearch");
        Filter("no-match-000");
        PushEnter();
        AssertNative(search.HasFocus(), "No-result Enter moved focus to an unrelated command.");
        Filter("117");
        await WaitForLayout();
        TapShortcut(Key.Down);
        AssertNative(UiControl<Button>(_tools, "FindAction16").HasFocus(), "Search lost the source index.");
        await CancelFromController();
        AssertNative(!SheetOpen && find.HasFocus(), "Controller cancel lost the action search opener.");
        AssertPendingScroll(menu);
        PushEnter();
        await WaitForLayout();
        search = UiControl<LineEdit>(_tools, "CommandSearch");
        Filter("117");
        await WaitForLayout();
        TapShortcut(Key.Down);
        var hit = UiControl<Button>(_tools, "FindAction16").GetGlobalRect().GetCenter();
        ReadingPointer(hit, true);
        foreach (var point in new[] { Vector2.Zero, hit })
        {
            using var motion = new InputEventMouseMotion {
                Position = point, GlobalPosition = point, ButtonMask = MouseButtonMask.Left };
            GetViewport().PushInput(motion, true);
        }
        ReadingPointer(hit, false);
        AssertNative(_overlays.Top == UiLayer.Search, "Returning drag submitted a search result.");
        AssertPendingScroll(menu);
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(find.HasFocus() && !_tools.Visible, "Search lost the page control on return.");
        Verify(0);
        GD.Print("ERATW_SCROLL_SEARCH:PASS empty=true filtered=117 sameWait=true focus=true riskParity=true controller=true");
        heading.GrabFocus();
        TapShortcut(Key.Ctrl);
        keys[0].GrabFocus();
        keys[0].EmitSignal(BaseButton.SignalName.ButtonDown);
        TapShortcut(Key.Pagedown);
        await WaitForLayout();
        keys[0].EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout();
        Verify(capacity);
        AssertNative(heading.HasFocus(), "Paging left the focus on a clipped answer.");
        TapShortcut(Key.Right);
        Verify(capacity);
        AssertNative(keys[capacity].HasFocus(), "Direction after PageDown used the previous group.");
        heading.GrabFocus();
        TapShortcut(Key.Tab);
        Verify(capacity);
        AssertNative(keys[capacity].HasFocus(), "Tab after PageDown jumped to the first group.");
        if (capacity > 1 && capacity + 1 < keys.Length)
        {
            heading.GrabFocus();
            keys[capacity].Disabled = true;
            try
            {
                TapShortcut(Key.Tab);
                Verify(capacity);
                AssertNative(keys[capacity + 1].HasFocus(), "Tab selected a disabled answer or left the page.");
            }
            finally { keys[capacity].Disabled = false; }
        }
        TapShortcut(Key.Pageup);
        await WaitForLayout();
        Verify(0);
        // Simulate the disabled-to-ready transition of a graphical choice
        // without depending on the worker finishing on a particular frame.
        keys[0].Disabled = true;
        CancelShortcut();
        heading.GrabFocus();
        TapShortcut(Key.Ctrl);
        foreach (bool conceal in new[] { true, false })
        {
            heading.GrabFocus();
            TapShortcut(Key.Key1);
            AssertNative(_hotkeys.Digits == "1" && heading.Text.Contains("待补全"), "Missing prefix before interruption");
            if (conceal)
            {
                var boss = (Key)((long)Key.F1 + _preferences.Current.PrivacyKey - 1);
                TapShortcut(boss);
                AssertNative(_privacy, "Privacy shortcut did not conceal the prefix");
                TapShortcut(boss);
            }
            else
            {
                _shortcuts.Notification((int)NotificationApplicationFocusOut);
                _shortcuts.Notification((int)NotificationApplicationFocusIn);
            }
            AssertNative(!_privacy && _hotkeys.Digits.Length == 0 && !heading.Text.Contains("待补全"),
                $"Interrupted numeric preview survived conceal={conceal}");
            AssertPendingScroll(menu);
        }
        heading.GrabFocus();
        using (var icon = new PlaceholderTexture2D { Size = new Vector2(12, 12) })
        {
            view.ShowReadyIcon(_boundScroll!, 0, icon);
            TapShortcut(Key.Right);
            AssertNative(!keys[0].Disabled && keys[0].HasFocus(), "Ready icon was skipped by cached shortcuts.");
            keys[0].Icon = null;
            keys[2].Disabled = true;
            CancelShortcut();
            heading.GrabFocus();
            TapShortcut(Key.Key1);
            view.ShowReadyIcon(_boundScroll!, 2, icon);
            AssertNative(_hotkeys.Digits == "1" && heading.Text.Contains("待补全"),
                "Icon availability erased the pending numeric prefix");
            TapShortcut(Key.Key0);
            TapShortcut(Key.Key2);
            AssertNative(_hotkeys.Digits == "102" && keys[1].HasFocus() && heading.Text.Contains("102"),
                "Icon completion redirected the numeric shortcut");
            AssertPendingScroll(menu);
            TapShortcut(Key.Escape);
            keys[2].Icon = null;
            keys[1].Disabled = true;
            CancelShortcut();
            heading.GrabFocus();
            TapShortcut(Key.Key1);
            TapShortcut(Key.Key0);
            TapShortcut(Key.Key2);
            AssertNative(heading.HasFocus() && _hotkeys.PreviewIndex < 0, "A disabled icon was previewed");
            view.ShowReadyIcon(_boundScroll!, 1, icon);
            AssertNative(_hotkeys.Digits == "102" && keys[1].HasFocus() && heading.Text.Contains("102"),
                "Auto-focus on the newly available exact choice cleared its digits");
            AssertPendingScroll(menu);
            keys[1].Icon = null;
            foreach (var enter in new[] { Key.Enter, Key.KpEnter })
            {
                if (_hotkeys.Digits.Length == 0)
                {
                    TapShortcut(Key.Key1);
                    TapShortcut(Key.Key0);
                    TapShortcut(Key.Key2);
                }
                AssertNative(keys[1].HasFocus() && _hotkeys.Digits == "102", "Expected a numeric preview");
                SendShortcut(enter, true);
                TapShortcut(Key.Escape);
                SendShortcut(enter, false);
                await WaitForLayout();
                AssertPendingScroll(menu);
                AssertNative(_hotkeys.Digits.Length == 0 && !_confirm.Visible && !keys[1].ButtonPressed,
                    $"Escape left a held {enter} armed after numeric preview");
            }
        }
        Verify(0);
        for (int offset = capacity; offset < keys.Length; offset += capacity)
        {
            next.GrabFocus();
            PushEnter();
            await WaitForLayout();
            Verify(offset);
            AssertNative(heading.HasFocus(), "Paging forward lost focus.");
        }
        int final = (keys.Length - 1) / capacity * capacity;
        TapShortcut(Key.Pagedown);
        await WaitForLayout();
        Verify(final);
        TapShortcut(Key.Tab);
        Verify(final);
        AssertNative(keys[final].HasFocus(), "Tab left the final group.");
        for (int offset = final - capacity; offset >= 0; offset -= capacity)
        {
            previous.GrabFocus();
            PushEnter();
            await WaitForLayout();
            Verify(offset);
        }
        for (int i = 0; i <= 16; i++)
        {
            TapShortcut(Key.Tab);
            AssertNative(keys[i].HasFocus(), $"Tab order changed at choice {i}.");
        }
        await WaitForLayout();
        Verify(16 / capacity * capacity);
        AssertNative(keys[16].AccessibilityName == menu.Choices[16].Label &&
            keys[16].AutowrapMode == TextServer.AutowrapMode.WordSmart && !keys[16].Disabled &&
            keys[16].Size.Y > 44, "Long route lost its source label or wrap room.");
        AssertNative(await TrialAction(menu, "choose", value: "117"), "Trial did not activate the visible paged answer.");
        var result = await WaitFor(f => f.SessionId == menu.SessionId && f.RequestId != menu.RequestId &&
            Transcript(f).Contains("NEXT_PAGED_ACTION_CHOSEN:117", StringComparison.Ordinal));
        AssertNative(result.Receipt is { Outcome: "handled", Value: "117" } receipt && receipt.RequestId == menu.RequestId &&
            !NextBridge.Choose(menu.DecisionId!, "117"), "Paged input was changed or consumed twice.");
        await WaitForPresentationAsync(result);
        await WaitForLayout();
        AssertNative(!IsInstanceValid(next) && !IsInstanceValid(previous) &&
            ScrollAnswerButtons(result)[0].GetGlobalRect().Intersects(port.GetGlobalRect()),
            "New decision retained the previous controls or stale page offset.");
        view.DrawerSize = initialType;
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        GD.Print("ERATW_ACTION_PAGING:PASS scroll=true focus=true sameWait=true selected=117");
        return result;
    }

    private async Task<NativeFrame> TestScrollRefreshAsync(NativeFrame source)
    {
        var frame = await Act(source, "80", "NEXT_REFRESH");
        // The transcript marker can be published before TINPUT owns a wait.
        // Start from a bound player choice, not a transitional display frame.
        var original = await WaitFor(f => f.SessionId == frame.SessionId && f.FunctionName == "NEXT_REFRESH_MENU" &&
            f.Choices is [{ Value: "81" }] && _shown?.SameInput(f) == true && ScrollReady() &&
            TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
        var choice = ScrollAnswerButtons(original).Single();
        AssertNative(choice.AccessibilityName.EndsWith("再看看对岸的灯。", StringComparison.Ordinal) && !choice.Disabled,
            "Original refresh choice is unavailable.");
        choice.GrabFocus();
        TapShortcut(Key.Key8);
        var renewed = await WaitFor(f => f.DecisionId == original.DecisionId && f.RequestId > original.RequestId &&
            f.Revision > original.Revision && _shown?.SameInput(f) == true && ScrollReady() &&
            TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
        TapShortcut(Key.Key1);
        choice = ScrollAnswerButtons(renewed).Single();
        AssertNative(_hotkeys.Digits == "81" && _hotkeys.PreviewIndex == 0 && choice.HasFocus() &&
            renewed.Receipt == original.Receipt && NextBridge.Latest?.Receipt == original.Receipt,
            $"Digit prefix lost across timed refresh: digits={_hotkeys.Digits}, preview={_hotkeys.PreviewIndex}.");
        CancelShortcut();
        var body = _scroll!.FixtureBody;
        var preview = body.Text;
        string fullCaption = choice.AccessibilityName;
        TapShortcut(Key.Tab);
        TapShortcut(Key.End);
        await WaitForLayout();
        var bar = body.GetVScrollBar();
        double offset = bar.Value;
        AssertNative(body.HasFocus() && offset > 1 && preview.StartsWith(fullCaption, StringComparison.Ordinal),
            $"Timed answer could not be read: focus={FocusOwner?.GetPath()} offset={offset}.");
        for (int i = 0; i < 2; ++i)
        {
            var prior = renewed;
            renewed = await WaitFor(f => f.DecisionId == prior.DecisionId && f.RequestId > prior.RequestId &&
                f.Revision > prior.Revision && _shown?.SameInput(f) == true && ScrollReady() &&
                TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
            AssertNative(body.HasFocus() && body.Text == preview && Math.Abs(bar.Value - offset) <= 1 &&
                renewed.Receipt == original.Receipt, "Timed refresh reset the caption, scroll position or focus.");
        }
        original = renewed;
        choice = ScrollAnswerButtons(original).Single();
        // This command sheet owns a semantic intent while the script repeats TINPUT.
        choice.GrabFocus();
        var before = NextBridge.RemainingMs(original);
        TapShortcut(Key.F, ctrl: true);
        var opened = _overlays.Top;
        var after = NextBridge.RemainingMs(original);
        await WaitForLayout();
        var route = _tools.FindChild("FindAction0", true, false) as Button;
        AssertNative(route is { Disabled: false } && route.IsVisibleInTree(),
            $"No live action for redisplay. original={original.Revision} ms={before}/{after}/{NextBridge.RemainingMs(original)} " +
            $"overlay={opened}/{_overlays.Top} search={_searchWait?.Revision} shown={_shown?.Revision} " +
            $"live={NextBridge.Latest?.Revision} same={original.DecisionId == NextBridge.Latest?.DecisionId} focus={FocusOwner?.GetPath()}");
        TapShortcut(Key.Escape);
        await WaitForLayout();
        var bound = await WaitFor(f => f.DecisionId == original.DecisionId &&
            _shown?.SameInput(f) == true && ScrollReady());
        ScrollAnswerButtons(bound).Single().GrabFocus();
        // Stop only the presentation cursor. The real VM must advance once
        // before the shortcut, so a fast render cannot hide the race.
        SetProcess(false);
        try
        {
            var ahead = await WaitFor(f => f.RequestId > bound.RequestId && f.DecisionId == bound.DecisionId &&
                TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
            AssertNative(_shown?.SameInput(bound) == true && !ScrollReady() &&
                !NextBridge.Submit(bound.SessionId, bound.RequestId, bound.Revision, "81"),
                "A previous raw wait remained actionable across the presentation gap.");
            TapShortcut(Key.F, ctrl: true);
            AssertNative(_overlays.Top == UiLayer.Search && _searchWait?.SameInput(bound) == true,
                $"Lost search while the cursor was behind: shown={_shown?.Revision} live={ahead.Revision}.");
        }
        finally { SetProcess(true); }
        await WaitForLayout();
        route = _tools.FindChild("FindAction0", true, false) as Button;
        AssertNative(route is { Disabled: false } && route.IsVisibleInTree(), "Search was lost after cursor catch-up.");
        route!.GrabFocus();
        foreach (var size in new Vector2I[] { new(720, 600), new(1280, 720) })
        {
            await ResizeReadingFixtureAsync(size);
            AssertScrollFit(size);
            AssertNative(route.HasFocus() && route.IsVisibleInTree() && GetViewportRect().Grow(1).Encloses(route.GetGlobalRect()) &&
                NextBridge.Latest?.DecisionId == original.DecisionId,
                $"Window change lost the live semantic choice: size={size} route={route.GetGlobalRect()} " +
                $"focus={FocusOwner?.GetPath()} visible={route.IsVisibleInTree()} overlay={_overlays.Top}.");
        }
        SendShortcut(Key.Enter, true);
        await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
        // Release once, at the start of a *new* timed request. A clock delay
        // alone may expire in the last millisecond of the previous 80 ms wait.
        var last = NextBridge.Latest!;
        var redisplay = await WaitFor(f => f.RequestId != last.RequestId && f.FunctionName == "NEXT_REFRESH_MENU" &&
            TimedInputWindow.Fresh(f.TimeoutMs, NextBridge.RemainingMs(f)));
        AssertNative(route.HasFocus() && _overlays.Top == UiLayer.Search &&
            redisplay.DecisionId == original.DecisionId && CurrentCommandWait() == KeyOf(redisplay) &&
            !NextBridge.Submit(original.SessionId, original.RequestId, original.Revision, "81"),
            "A raw wait survived redisplay or a semantic decision changed.");
        SendShortcut(Key.Enter, false);
        AssertNative(!_tools.Visible && _submittedRevision == redisplay.Revision,
            $"Releasing the held command missed the new wait: expected={redisplay.Revision} submitted={_submittedRevision}.");
        var result = await WaitFor(f => f.FunctionName == "NEXT_MENU" && Transcript(f).Contains("NEXT_REFRESH_DONE"));
        AssertNative(result.Receipt is { Outcome: "handled", Value: "81" } receipt && receipt.RequestId == redisplay.RequestId && receipt.Revision == redisplay.Revision &&
            !NextBridge.Choose(original.DecisionId!, "81"), "Fresh semantic dispatch reused a raw or consumed input.");
        await WaitForPresentationAsync(result);
        await WaitForLayout();
        var first = ScrollAnswerButtons(result)[0];
        first.GrabFocus();
        SendShortcut(Key.Enter, true);
        var next = await Act(result, "10", "NEXT_STATE:10:");
        await WaitForPresentationAsync(next);
        SendShortcut(Key.Enter, false);
        await ToSignal(GetTree().CreateTimer(.12), SceneTreeTimer.SignalName.Timeout);
        AssertPendingScroll(next);
        GD.Print("ERATW_SCROLL_REFRESH:PASS wide=1280 narrow=720 sameVM=true stableFocus=true guardedChoice=true delayedCursor=true");
        return next;
    }
}
