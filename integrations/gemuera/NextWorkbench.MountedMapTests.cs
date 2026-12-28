#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        internal bool SettingsRestored(int page) => page < 0 ? _quickSettings.IsVisibleInTree() :
            _settingPages[page].IsVisibleInTree() && _settingIndex == page &&
            _veil.MouseFilter == (page >= 4 ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore);

        internal static void TestEmptyMapBoundary(NativeFrame current)
        {
            var next = current with { RequestId = current.RequestId + 1, Revision = current.Revision + 1 };
            AssertNative(SameEmptyTravelPage(current, next), "Fresh empty poll lost local continuity.");
            var map = NeutralMapFrame();
            NativeFrame[] boundaries = [
                current, next with { RequestId = current.RequestId }, next with { Revision = current.Revision },
                next with { SessionId = Guid.Empty }, next with { LoadEpoch = current.LoadEpoch + 1 },
                next with { ContentEpoch = current.ContentEpoch + 1 }, next with { InputType = "StrValue" },
                next with { FunctionName = "OTHERREGIONS" }, next with { SourceFile = "" },
                next with { SourceLine = current.SourceLine + 1 }, next with { TimeoutMs = 81 },
                next with { AuthorShowsTimer = !current.AuthorShowsTimer }, next with { Choices = map.Choices },
                next with { Region = map.Region }, next with { Ended = true }, next with { Error = "stopped" }
            ];
            foreach (var boundary in boundaries)
                AssertNative(!SameEmptyTravelPage(current, boundary), "A changed map inherited a local gesture.");
        }

        internal static void TestPortraitCandidates()
        {
            static RegionPerson Person(long index, long? number) =>
                new($"actor-{index}-{number}", index, number, null, false, []);
            RegionPerson[] people = [Person(0, 3), Person(1, 3), Person(2, null), Person(3, 0), Person(4, -1),
                Person(5, 17), Person(6, 28), Person(7, 7), Person(8, 28), Person(9, 28), Person(10, 54), Person(7, 60)];
            AssertNative(PortraitCandidates(people, 0, 7).SequenceEqual([people[7], people[11], people[5], people[10]]),
                "Portrait identity collision or unstable focus ordering.");
            AssertNative(PortraitCandidates(people, 5, null).SequenceEqual([people[7], people[10], people[11]]),
                "Portrait selection included the player or reordered the source.");
            AssertNative(PortraitCandidates([], null, null).Count == 0, "Empty scene retained a portrait.");
        }

        internal void SearchFixtureCommands(string query) => SearchActions(query);

        internal void TestActionStyles()
        {
            var a = new Button();
            var b = new Button();
            var original = _themeIndex;
            try
            {
                StyleButton(a, Colors.Transparent, null, CurrentLook.Ink, CurrentLook.AccentText);
                StyleButton(b, Colors.Transparent, null, CurrentLook.Ink, CurrentLook.AccentText);
                var normal = a.GetThemeStylebox("normal");
                AssertNative(normal == b.GetThemeStylebox("normal"), "Identical rows allocated separate styles.");
                b.SetMeta("cost_label", true);
                StyleButton(b, Colors.Transparent, null, CurrentLook.Ink, CurrentLook.AccentText);
                AssertNative(b.GetThemeStylebox("normal").ContentMarginRight == 88 &&
                    normal.ContentMarginRight == 6, "Cost padding leaked into other rows.");
                b.RemoveMeta("cost_label");
                StyleButton(b, Colors.Transparent, null, CurrentLook.Ink, CurrentLook.AccentText, underlineReset: true);
                AssertNative(b.GetThemeStylebox("normal") != normal, "Selection reused plain button chrome.");
                TintModernHud();
                var selected = _hudPrivacy.GetThemeStylebox("normal");
                var ordinary = _tripKey.GetThemeStylebox("normal");
                TintModernHud();
                AssertNative(selected != ordinary && _hudPrivacy.GetThemeStylebox("normal") == selected &&
                    _tripKey.GetThemeStylebox("normal") == ordinary, "HUD did not reuse its two button states.");
                _themeIndex = (original + 1) % BetaThemes.Length;
                TintModernHud();
                AssertNative(_hudPrivacy.GetThemeStylebox("normal") != selected &&
                    _tripKey.GetThemeStylebox("normal") != ordinary, "HUD retained the previous theme.");
                StyleButton(b, Colors.Transparent, null, CurrentLook.Ink, CurrentLook.AccentText);
                AssertNative(b.GetThemeStylebox("normal") != normal &&
                    ((StyleBoxFlat)b.GetThemeStylebox("focus")).BorderColor == CurrentLook.FocusBorder,
                    "Changing theme retained the old action style.");
            }
            finally
            {
                _themeIndex = original;
                TintModernHud();
                a.Free();
                b.Free();
            }
        }
    }

    private async Task<bool> TrialAction(NativeFrame frame, string action, int index = -1, string? value = null)
    {
        var command = JsonSerializer.SerializeToElement(new { action, request = frame.RequestId,
            revision = frame.Revision, index, value });
        var reply = JsonSerializer.SerializeToElement(await TrialAcceptanceOnUi(command));
        await WaitForLayout();
        return reply.GetProperty("ok").GetBoolean();
    }

    private async Task TestModPreviewAsync(NativeFrame wait)
    {
        var ui = W1Scroll;
        var report = UiControl<Panel>(ui, "BetaReport");
        Button VisibleKey(string label) => ui.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.AccessibilityName == label);
        var original = _preferences.Current;
        var settings = UiControl<Button>(ui, "BetaSettingsKey");
        var hint = UiControl<Label>(ui, "QuickKeyHint");
        _preferences.Update(original with { PrivacyKey = 6 }, persist: false);
        PressW1Button(settings);
        await WaitForLayout();
        AssertNative(hint.IsVisibleInTree() && hint.Text.Contains("F6 隐私遮屏") && !hint.Text.Contains("切换操作区"),
            "Quick settings advertised navigation on the active privacy key.");
        TapShortcut(Key.F6);
        AssertNative(_privacy, "F6 did not conceal quick settings.");
        TapShortcut(Key.F6);
        AssertNative(!_privacy && ui.SettingsRestored(-1), "F6 did not restore quick settings.");
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertPendingScroll(wait);
        _preferences.Update(original, persist: false);
        PressW1Button(settings);
        await WaitForLayout();
        AssertNative(hint.Text.Contains("F6 切换操作区") && !hint.Text.Contains("F6 隐私遮屏"),
            "Reopening quick settings retained the old privacy binding.");
        foreach (int page in new[] { -1, 1, 4 })
        {
            if (page == 1)
            {
                PressW1Button(VisibleKey("更多设置"));
                await WaitForLayout();
            }
            if (page >= 0) PressW1Button(UiControl<Button>(ui, $"SettingsTab{page}"));
            if (page == 1)
            {
                PressW1Button(VisibleKey("模组管理"));
                await WaitForLayout();
                var dialog = (AcceptDialog)ui.FindChild("ModManager", true, false);
                Button ModKey(string caption) => dialog.FindChildren("*", "Button", true, false)
                    .OfType<Button>().Single(b => b.Text == caption);
                const string debug = "调试与高风险";
                ModKey(debug).EmitSignal(BaseButton.SignalName.Pressed);
                await WaitForLayout();
                var tab = ModKey(debug);
                var heading = dialog.FindChildren("*", "Label", true, false).OfType<Label>()
                    .Single(l => l.Text.StartsWith("开发 · COM300"));
                // A local editor in the real list exercises its lifetime without granting developer access.
                var edit = new LineEdit();
                heading.GetParent().AddChild(edit);
                await WaitForLayout();
                edit.GrabFocus();
                edit.Edit();
                foreach (var c in "候选")
                {
                    using var key = new InputEventKey { Pressed = true, Unicode = c };
                    dialog.PushInput(key, true);
                }
                await WaitForLayout();
                AssertNative(edit.Text == "候选" && edit.HasUndo(),
                    $"Mod draft fixture text={edit.Text} undo={edit.HasUndo()} focus={edit.HasFocus()}");
                void PrivacyKey(bool conceal)
                {
                    foreach (bool down in new[] { true, false })
                    {
                        using var key = new InputEventKey { Pressed = down, Keycode = Key.F10, CtrlPressed = conceal };
                        dialog.PushInput(key, true);
                    }
                }
                var cover = dialog.GetNode<CanvasLayer>("PresentationGuard").GetChild<ColorRect>(0);
                string title = dialog.Title;
                PrivacyKey(true);
                await WaitForLayout();
                AssertNative(_privacy && dialog.Visible && cover.IsVisibleInTree() &&
                    title.Length > 1 && string.IsNullOrWhiteSpace(dialog.Title), $"Child privacy={_privacy} visible={dialog.Visible} cover={cover.IsVisibleInTree()} title={dialog.Title}");
                PrivacyKey(false);
                await WaitForLayout();
                AssertNative(!_privacy && !cover.Visible && dialog.Title == title && edit.HasFocus() &&
                    edit.Text == "候选" && edit.HasUndo(), "Privacy lost child title, focus or pending edit");
                tab.EmitSignal(BaseButton.SignalName.Pressed);
                AssertNative(dialog.Visible && ModKey(debug) == tab && edit.IsInsideTree() &&
                    edit.Text == "候选" && edit.HasUndo(), $"Mod tab refreshed={ModKey(debug) != tab} undo={edit.HasUndo()}");
                ModKey("刷新状态").EmitSignal(BaseButton.SignalName.Pressed);
                AssertNative(!edit.IsInsideTree() && ModKey(debug) != tab, "Explicit mod refresh retained stale controls");
                dialog.Hide();
                await WaitForLayout();
                AssertPendingScroll(wait);
                GD.Print("ERATW_MOD_TAB:PASS draft=true undo=true explicitRefresh=true sameWait=true");
            }
            var entry = VisibleKey("Mod 外观");
            PressW1Button(entry);
            await WaitForLayout();
            AssertNative(report.IsVisibleInTree() && !entry.IsVisibleInTree(), "Missing Mod preview.");
            if (page < 0) TapShortcut(Key.Escape);
            else if (page == 1) PhysicalClick(VisibleKey("关闭"));
            else
            {
                var pos = report.GetGlobalRect().GetCenter();
                using var motion = new InputEventMouseMotion { Position = pos, GlobalPosition = pos };
                GetViewport().PushInput(motion, true);
                foreach (bool down in new[] { true, false })
                {
                    using var click = new InputEventMouseButton { Position = pos, GlobalPosition = pos, Pressed = down,
                        ButtonIndex = MouseButton.Right, ButtonMask = down ? MouseButtonMask.Right : 0 };
                    GetViewport().PushInput(click, true);
                }
            }
            await WaitForLayout();
            AssertNative(!report.Visible && _overlays.Top == UiLayer.Menu && entry.HasFocus() &&
                ui.SettingsRestored(page), $"Mod preview lost page {page}, focus or modal state.");
            AssertPendingScroll(wait);
        }
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(!_overlays.BlocksFloating, "Settings did not close after preview.");
        AssertPendingScroll(wait);
        GD.Print("ERATW_MOD_PREVIEW:PASS quick=true reading=true modal=true sameWait=true");
    }

    private async Task TestHomeNoticeAsync(string function, string label, string choice, bool mouse)
    {
        var wait = await WaitFor(f => f.FunctionName == function && f.InputType == "IntValue");
        await WaitForPresentationAsync(wait);
        await WaitForLayout();
        var ui = W1Scroll;
        var notice = ui.MapKeys.SingleOrDefault(b => b.Text == label);
        AssertNative(notice != null && notice.IsVisibleInTree(), $"No {label} in {function}: {ui.MapKeys.Length} keys.");
        var list = ui.AtlasPanel.FindChildren("*", "ScrollContainer", true, false)
            .OfType<ScrollContainer>().Single(n => n.IsVisibleInTree());
        if (!mouse)
        {
            var row = ui.MapKeys.First(key => list.IsAncestorOf(key) && !key.Disabled);
            row.GrabFocus();
            await WaitForLayout();
            list.ScrollVertical = 360;
            await WaitForLayout();
            AssertNative(row.HasFocus() && !ChoiceVisibility.Readable(list, row), "Residence row not clipped");
            TapShortcut(Key.F10);
            await WaitForLayout();
            TapShortcut(Key.F10);
            await WaitForLayout();
            var original = _commands;
            int attempts = 0;
            _commands = new HostCommandProxy(() => { ++attempts; return null; });
            try
            {
                AssertNative(row.HasFocus() && ChoiceVisibility.Readable(list, row),
                    "Privacy restored residence focus outside the viewport");
                list.ScrollVertical = 360;
                await WaitForLayout();
                AssertNative(!ChoiceVisibility.Readable(list, row), "Expected clipped residence before Enter");
                TapShortcut(Key.Enter);
                await WaitForLayout();
                AssertNative(attempts == 0 && ChoiceVisibility.Readable(list, row),
                    $"Hidden residence row submitted: attempts={attempts}");
                AssertPendingScroll(wait);
            }
            finally { _commands = original; }
        }
        list.ScrollVertical = 180;
        await WaitForLayout();
        int offset = list.ScrollVertical;
        AssertNative(mouse || offset > 0, "Residence list was not scrollable.");
        if (mouse) PhysicalClick(notice!);
        else PressW1Button(notice!);
        await WaitForLayout();
        var report = UiControl<Panel>(ui, "BetaReport");
        AssertNative(report.IsVisibleInTree() && !ui.AtlasPanel.Visible, "Map notice did not open.");
        var close = report.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.AccessibilityName == "关闭");
        if (!mouse)
        {
            var body = report.FindChildren("*", "RichTextLabel", true, false).OfType<RichTextLabel>().Single();
            var bar = body.GetVScrollBar();
            TapShortcut(Key.Tab);
            AssertNative(body.HasFocus() && bar.MaxValue > bar.Page, "Long notice did not receive Tab.");
            TapShortcut(Key.Pagedown);
            await WaitForLayout();
            AssertNative(bar.Value > 0 && body.HasFocus(), "PageDown did not scroll the report.");
            TapShortcut(Key.End);
            await WaitForLayout();
            AssertNative(bar.Value + bar.Page >= bar.MaxValue - 1, "End did not reveal the last notice line.");
            TapShortcut(Key.Pageup);
            AssertNative(bar.Value + bar.Page < bar.MaxValue, "PageUp left the report at its end.");
            TapShortcut(Key.Home);
            TapShortcut(Key.Tab);
            AssertNative(bar.Value == 0 && close.HasFocus(), "Tab escaped the report or Home lost its first line.");
            AssertPendingScroll(wait);
        }
        close.ReleaseFocus();
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(_privacy && _overlays.Concealed, "Notice did not enter privacy.");
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(!_privacy && close.HasFocus(), "Notice lost its local close control.");
        if (mouse) PhysicalClick(close);
        else TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(_overlays.Top == UiLayer.Menu && ui.AtlasPanel.IsVisibleInTree() && notice!.HasFocus() &&
            !report.Visible && list.ScrollVertical == offset, "Notice discarded map, scroll position or focus.");
        AssertPendingScroll(wait);
        notice!.ReleaseFocus();
        TapShortcut(Key.F10);
        await WaitForLayout();
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(!_privacy && FocusOwner is Button { Text: "收起" } local && !local.HasMeta("native_value") &&
            list.ScrollVertical == offset, "Unfocused atlas armed a game action on reveal.");
        AssertPendingScroll(wait);
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(!_overlays.BlocksFloating && !ui.AtlasPanel.Visible, "Second Escape did not leave the map.");
        AssertPendingScroll(wait);
        if (mouse) await TestModPreviewAsync(wait);
        PressW1Button(UiControl<Button>(ui, "BetaAllActions"));
        await WaitForLayout();
        PressW1Button(ui.MapKeys.Single(b => b.HasMeta("native_value") && b.GetMeta("native_value").AsString() == choice));
        var after = await WaitFor(f => f.RequestId > wait.RequestId && f.Receipt?.RequestId == wait.RequestId);
        AssertNative(after.Receipt is { Outcome: "handled" } receipt && receipt.Value == choice,
            "Map notice changed the original choice.");
    }

    private async Task TestAmbiguousAtlasCellsAsync()
    {
        var viewport = new SubViewport { Size = new(1280, 720), HandleInputLocally = true };
        AddChild(viewport);
        var map = new NextRegionMap { Size = viewport.Size };
        viewport.AddChild(map);
        try
        {
            static MapExit Exit(int place, string id, Vector2? cell) =>
                new(new MapPlace("test", place), id, cell, ExitAccess.Unknown, "", id);
            MapExit[] exits = [
                Exit(1, "splitA", new(1, 1)), Exit(1, "splitB", new(2, 2)),
                Exit(2, "sharedA", new(3, 3)), Exit(3, "sharedB", new(3, 3)),
                Exit(4, "sharedC", new(3, 3)), Exit(5, "here", Vector2.Zero),
                Exit(6, "unknown", null), Exit(7, "first", new(1, 1)),
                Exit(8, "other", new(4, 4)), Exit(7, "second", new(1, 1)), Exit(8, "otherB", null),
                .. Enumerable.Range(10, 30).Select(i => Exit(i, $"extra{i}", null))
            ];
            map.Build(new("区域", "当前位置", "", "", exits, Vector2.Zero, NativeGeometry: true,
                Plot: new NativeAtlasPlot(new Rect2(0, 0, 5, 5), [])));
            await WaitForLayout(4);
            var pins = map.FindChildren("Map_*", "Button", true, false).OfType<Button>().ToArray();
            AssertNative(pins.Length == 2 && pins[0].Name == "Map_test_7" && pins[0].Text == "01" &&
                pins[1].Name == "Map_test_8" && pins[1].Text == "02" &&
                exits.All(exit => map.FindChild("List_" + exit.CandidateId, true, false) is Button),
                "Conflicting or missing map coordinates changed the ordered pins or original route list");
            string? selected = null;
            map.CandidateSelected += id => selected = id;
            void Inspect(Button button)
            {
                if (!button.HasFocus()) button.GrabFocus();
                AssertNative(button.IsVisibleInTree() && button.HasFocus(), $"Map fixture could not focus {button.Name}");
                foreach (bool down in new[] { true, false })
                {
                    using var input = new InputEventKey { Keycode = Key.Enter, Pressed = down };
                    viewport.PushInput(input, true);
                }
            }
            var first = UiControl<Button>(map, "List_splitA");
            var port = first.GetParent().GetParent<ScrollContainer>();
            first.GrabFocus();
            port.ScrollVertical = (int)port.GetVScrollBar().MaxValue;
            await WaitForLayout();
            AssertNative(first.HasFocus() && !ChoiceVisibility.Readable(port, first),
                "The route fixture did not retain focus outside the viewport");
            Inspect(first);
            await WaitForLayout();
            AssertNative(selected == null && map.Selection == null && ChoiceVisibility.Readable(port, first),
                "Enter selected an unseen route instead of revealing it");
            using (var down = new InputEventKey { Keycode = Key.Enter, Pressed = true })
                viewport.PushInput(down, true);
            port.ScrollVertical = (int)port.GetVScrollBar().MaxValue;
            port.ScrollVertical = 0;
            using (var up = new InputEventKey { Keycode = Key.Enter, Pressed = false })
                viewport.PushInput(up, true);
            AssertNative(selected == null, "Scrolling away and back revived a held route");
            Inspect(first);
            AssertNative(selected == "splitA", "Enter did not select the revealed route");
            selected = null;
            map.ClearSelection();
            Inspect(pins[1]);
            var unplaced = UiControl<Button>(map, "List_otherB");
            AssertNative(selected == null && map.Selection == null && pins[1].AccessibilityName.Contains("2 条路线") &&
                UiControl<Button>(map, "List_other").HasFocus() && unplaced.Text.Contains("未标到地图"),
                $"Ambiguous marker changed selection or focus: selected={selected}, focus={viewport.GuiGetFocusOwner()?.Name}");
            unplaced.GrabFocus();
            await WaitForLayout();
            Inspect(unplaced);
            AssertNative(selected == "otherB", "The unplaced route lost its explicit action");
        }
        finally { viewport.Free(); }
    }

    private async Task TestDuplicateCommandsAsync()
    {
        var menu = await WaitFor(f => f.FunctionName == "SHOW_USERCOM" && f.Choices.Length == 3);
        await WaitForPresentationAsync(menu);
        async Task OpenDirectory()
        {
            PressW1Button(W1Scroll.W1Directory!);
            await WaitForLayout();
        }
        var items = W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == "物品检索");
        var center = items.GetGlobalRect().GetCenter();
        ReadingPointer(center, true);
        var observed = NextBridge.Observe();
        var permit = observed?.SameInput(menu) == true ? RequestAgentPermit(observed, "player") : null;
        AssertNative(permit != null && RevokePlanPermit(permit) && items.HasFocus(),
            "Item lookup could not transfer player control.");
        ReadingPointer(center, false);
        AssertNative(W1Scroll.W1ActiveCategory != "物品检索" && NextBridge.Latest?.SameInput(menu) == true,
            "A stale press opened item lookup after the control handoff.");
        PressW1Button(items);
        AssertNative(W1Scroll.W1ActiveCategory == "物品检索" && NextBridge.Latest?.SameInput(menu) == true &&
            NextBridge.Latest.Receipt == menu.Receipt, "Fresh item lookup did not stay local.");
        W1Key(Key.Escape);
        await WaitForLayout();
        await OpenDirectory();
        foreach (var (value, title) in new[] { ("7101", "整理 [7101]"), ("7102", "整理 [7102]"), ("7103", "查看物品") })
        {
            var key = W1BoundButton(menu, value);
            AssertNative(key.Text == title && key.TooltipText == title && key.AccessibilityName == title,
                $"Command {value} displayed as {key.Text} / {key.TooltipText} / {key.AccessibilityName}");
        }
        W1Scroll.SearchFixtureCommands("整理");
        await WaitForLayout();
        Button FindLink(string value) => W1Scroll.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == $"定位 · 整理 [{value}]" &&
                b.AccessibilityName == b.Text && b.TooltipText == $"整理 [{value}]");
        _ = FindLink("7101");
        PressW1Button(FindLink("7102"));
        await WaitForLayout();
        var second = W1BoundButton(menu, "7102");
        AssertNative(second.HasFocus() && NextBridge.Latest?.SameInput(menu) == true,
            "Offline lookup submitted or selected a different command");
        W1Key(Key.Enter);
        var next = await WaitFor(f => f.Receipt?.RequestId == menu.RequestId && f.Choices.Length == 2);
        await WaitForPresentationAsync(next);
        AssertNative(next.Receipt is { Value: "7102", Outcome: "handled" }, "Duplicate title changed the command");
        if (W1Scroll.W1Directory != null) await OpenDirectory();
        var unique = W1BoundButton(next, "7102");
        AssertNative(unique.Text == "整理" && unique != second, "A previous title collision survived its wait");
        PressW1Button(unique);
        var question = await WaitFor(f => f.FunctionName == "ASK_CHOICES" && f.Choices.Length == 5);
        await WaitForPresentationAsync(question);
        var answers = ScrollAnswerButtons(question);
        string longName = question.Choices[1].Label[4..].Trim();
        string[] names = ["整理 [1]", longName + " [4]", "查看", longName + " [5]", "整理 [2]"];
        for (int i = 0; i < answers.Length; ++i)
        {
            var answer = answers[i];
            answer.GrabFocus();
            await WaitForLayout();
            AssertNative(answer.HasFocus() && answer.AccessibilityName == names[i] && answer.TooltipText == names[i] &&
                (i is 1 or 3 ? W1Scroll.FixtureBody.Text.StartsWith(names[i], StringComparison.Ordinal) :
                    answer.Text == names[i]), $"Question page lost label {i}: {answer.Text} / {answer.AccessibilityName}");
            AssertPendingScroll(question);
        }
        W1Key(Key.Enter);
        var submitted = await WaitFor(f => f.Receipt?.RequestId == question.RequestId);
        AssertNative(submitted.Receipt is { Value: "2", Outcome: "handled" }, "Question chose a namesake");
        GD.Print("ERATW_DISTINCT_COMMANDS:PASS names=true keyboard=true freshWait=true");
    }

    // Headless real-VM coverage. Force a rejection only at the final proxy
    // boundary, after hit testing, projection and host checks have passed.
    private async Task TestMapInputAsync()
    {
        try
        {
            await TestHomeNoticeAsync("SET_MAINHOME", "地区介绍", "1999", true);
            await TestHomeNoticeAsync("引っ越し初期位置設定", "入住条件", "0", false);
            GD.Print("ERATW_HOME_NOTICE:PASS mouse=true keyboard=true offset=true focus=true");
            await TestDuplicateCommandsAsync();
            var frame = await WaitFor(f => f.FunctionName == "OTHERREGIONS" && f.Choices.Length == 6);
            await WaitForPresentationAsync(frame);
            await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
            AssertModernTree();
            ScrollView.TestPortraitCandidates();
            _scroll!.TestActionStyles();
            AssertNative(MapNavigationOpen && _overlays.Top == UiLayer.Map, "Map did not own the travel wait.");
            var button = UiControl<Button>(_mapNavigation, "MapDestination_0");
            AssertNative(button.HasFocus() && button.GetMeta("native_value").AsString() == "23",
                "Map did not bind the first original choice.");
            SendShortcut(Key.Enter, true);
            TapShortcut(Key.F10);
            await WaitForLayout();
            AssertNative(_privacy && !button.IsVisibleInTree() && AudioServer.IsBusMute(0), "Map leaked under privacy.");
            await CancelFromController();
            AssertNative(_privacy && MapNavigationOpen && _overlays.Top == UiLayer.Map,
                "Concealed controller cancel closed the live map");
            TapShortcut(Key.F10);
            SendShortcut(Key.Enter, false);
            await WaitForLayout();
            AssertPendingScroll(frame);
            AssertNative(button.HasFocus(), "Privacy lost the map destination.");

            // Hovering an unavailable card releases the previous travel target.
            button.ReleaseFocus();
            foreach (bool down in new[] { true, false })
            {
                using var direction = new InputEventJoypadButton { ButtonIndex = JoyButton.DpadDown, Pressed = down };
                GetViewport().PushInput(direction, true);
            }
            await WaitForLayout();
            var close = UiControl<Button>(_mapNavigation, "MapClose");
            AssertNative(close.HasFocus() && MapNavigationOpen && _overlays.Top == UiLayer.Map &&
                NextBridge.Latest!.Receipt == frame.Receipt, "Controller navigation failed to recover disarmed travel.");
            AssertPendingScroll(frame);
            close.ReleaseFocus();
            TapShortcut(Key.F10);
            await WaitForLayout();
            AssertNative(_privacy && !button.IsVisibleInTree(), "Unfocused map was not hidden.");
            AssertNative(!await TrialAction(frame, "dismiss") && !await TrialAction(frame, "move", 0) &&
                _privacy && MapNavigationOpen && _overlays.Top == UiLayer.Map,
                "Trial action altered a concealed map.");
            AssertPendingScroll(frame);
            TapShortcut(Key.F10);
            await WaitForLayout();
            AssertPendingScroll(frame);
            AssertNative(UiControl<Button>(_mapNavigation, "MapClose").HasFocus() &&
                NextBridge.Latest!.Receipt == frame.Receipt, "Unfocused map did not restore to close.");
            button.GrabFocus();

            AssertNative(!await TrialAction(frame with { Revision = frame.Revision - 1 }, "reading") && MapNavigationOpen,
                "A stale trial action closed the current map.");
            AssertNative(await TrialAction(frame, "reading") && !MapNavigationOpen &&
                UiControl<Button>(W1Scroll, "BetaAllActions").HasFocus(), "Trial reading left a map over the scroll.");
            AssertNative(await TrialAction(frame, "atlas") && MapNavigationOpen,
                "Trial map could not use the visible scroll opener.");
            AssertPendingScroll(frame);
            button = UiControl<Button>(_mapNavigation, "MapDestination_0");
            int attempts = 0;
            var original = _commands;
            _commands = new HostCommandProxy(() => { ++attempts; return null; });
            try { PhysicalClick(button); }
            finally { _commands = original; }
            await WaitForLayout();
            AssertPendingScroll(frame);
            AssertNative(attempts == 1 && MapNavigationOpen && _overlays.Top == UiLayer.Map &&
                button.IsVisibleInTree() && button.HasFocus(),
                $"Rejected travel closed or replayed the map: attempts={attempts} top={_overlays.Top}.");
            await CancelFromController();
            AssertNative(!MapNavigationOpen && !_overlays.BlocksFloating &&
                UiControl<Button>(_scroll!, "BetaAllActions").HasFocus() &&
                NextBridge.Latest?.SameInput(frame) == true && NextBridge.Latest.Receipt == frame.Receipt,
                "Controller map return did not restore the shortcut and original wait");
            await TestMountedMapAsync(frame);
            PhysicalClick(UiControl<Button>(_scroll!, "BetaAllActions"));
            await WaitForLayout();
            PhysicalClick(UiControl<Button>(_mapNavigation, "MapDestination_0"));
            var arrived = await WaitFor(f => f.FunctionName == "OTHERREGIONS" && f.RequestId != frame.RequestId &&
                f.InputType is "EnterKey" or "AnyKey");
            await WaitForPresentationAsync(arrived);
            AssertNative(!MapNavigationOpen && Transcript(arrived).Contains("已选择 23") &&
                arrived.Receipt is { Outcome: "handled", Value: "23" } receipt &&
                receipt.RequestId == frame.RequestId && receipt.Revision == frame.Revision,
                "Travel receipt did not match the chosen destination.");
            await AdvanceW1ReadingAsync(arrived);
            var plain = await WaitFor(f => f.FunctionName == "COM604" && f.Choices.Length == 2);
            await WaitForPresentationAsync(plain);
            await WaitForLayout(5);
            AssertNative(MapNavigationOpen && UiControl<Button>(_mapNavigation, "MapTool_0").HasFocus(),
                $"No plain route menu: {plain.Region?.Status} {plain.Choices[0]} pointer={plain.ButtonSurface?.Pointer}");
            var row = plain.Choices[0];
            var duplicate = NextBridge.SurfaceFor(plain)! with { Region = null, Choices = [
                row with { Label = "[23] - 渡口" }, plain.Choices[1] with { Label = "[100] - 渡口" }] };
            AssertNative(ProjectMap(duplicate) is { Nodes: [
                { Name: "[23] - 渡口", CanFavorite: false, CanChoose: false } a,
                { Name: "[100] - 渡口", CanFavorite: false, CanChoose: false } b] } && a.Id != b.Id,
                "Ambiguous travel rows lost their printed identities or shared a favorite.");
            var unmapped = NextBridge.SurfaceFor(plain)! with { Region = null };
            AssertNative(ProjectMap(unmapped) is { Nodes: [{ Access: MapAccess.Tool, Value: "23" },
                    { Access: MapAccess.Tool, Value: "100" }] } &&
                !PlainTravelTool(unmapped with { Choices = [row, row with { Label = "别处" }] }, row) &&
                !PlainTravelTool(unmapped with { Choices = [row, row with { Value = "24" }] }, row) &&
                !PlainTravelTool(unmapped with { ButtonSurface = new([], true) }, row) &&
                !PlainTravelTool(unmapped with { ScrollTargets = false, TrialScrollInput = false,
                    TrialTextInputComplete = true, ButtonSurface = null }, row) &&
                !SameTextTarget(unmapped, plain with { ScrollTargets = false }, 0) &&
                !SameTextTarget(unmapped, plain with { ButtonSurface = new([], true) }, 0) &&
                !PlainTravelTool(unmapped with { SourceFile = "OTHER.ERB" }, row) &&
                !PlainTravelTool(unmapped with { FunctionName = "COM400" }, row) &&
                !PlainTravelTool(unmapped, row with { Label = "[99] 渡口" }),
                "Plain command bypassed source, label, pointer or uniqueness checks.");
            TapShortcut(Key.Tab);
            await WaitForLayout();
            AssertNative(UiControl<Button>(_mapNavigation, "MapTool_1").HasFocus() &&
                UiControl<Label>(_mapNavigation, "MapSelection").Text.StartsWith("回去"),
                "Tab did not select the original return command.");
            TapShortcut(Key.Enter);
            var back = await WaitFor(f => f.FunctionName == "COM604" && f.RequestId != plain.RequestId &&
                f.InputType is "EnterKey" or "AnyKey");
            await WaitForPresentationAsync(back);
            AssertNative(!MapNavigationOpen && Transcript(back).Contains("已返回 100") &&
                back.Receipt is { Outcome: "handled", Value: "100" } result &&
                result.RequestId == plain.RequestId && result.Revision == plain.Revision,
                "Plain return did not use the live WaitKey.");
            await AdvanceW1ReadingAsync(back);
            var signed = await WaitFor(f => f.FunctionName == "COM604" && f.RequestId != plain.RequestId &&
                f.Choices.Length == 2 && f.Choices[1].Value == "-1");
            await WaitForPresentationAsync(signed);
            await WaitForLayout(5);
            AssertNative(MapNavigationOpen, "Signed return menu did not open.");
            TapShortcut(Key.Escape);
            await WaitForLayout();
            AssertPendingScroll(signed);
            AssertNative(!MapNavigationOpen, "Closing a map executed the negative return command.");
            PhysicalClick(UiControl<Button>(_scroll!, "BetaAllActions"));
            await WaitForLayout();
            TapShortcut(Key.Tab);
            await WaitForLayout();
            AssertNative(UiControl<Button>(_mapNavigation, "MapTool_1").HasFocus(),
                "Canonical signed return did not remain an original command.");
            AssertNative(await TrialAction(signed, "move", 1), "Trial move missed the signed map tool.");
            var returned = await WaitFor(f => f.FunctionName == "COM604" && f.RequestId != signed.RequestId &&
                f.InputType is "EnterKey" or "AnyKey");
            await WaitForPresentationAsync(returned);
            AssertNative(Transcript(returned).Contains("已返回 -1") &&
                returned.Receipt is { Outcome: "handled", Value: "-1" } negative &&
                negative.RequestId == signed.RequestId && negative.Revision == signed.Revision,
                "Signed return did not match the original wait.");
            await AdvanceW1ReadingAsync(returned);
            var risk = await WaitFor(f => f.FunctionName == "COM604" && f.Choices.Length == 2 &&
                f.Choices[1].Value == "99");
            await WaitForPresentationAsync(risk);
            await WaitForLayout(5);
            var title = UiControl<Button>(_mapNavigation, "MapTool_1");
            title.GrabFocus();
            TapShortcut(Key.Enter);
            await WaitForLayout();
            AssertNative(_overlays.Top == UiLayer.Confirmation && MapNavigationOpen &&
                NextBridge.Latest?.Receipt == risk.Receipt, "Risky map tool bypassed confirmation.");
            TapShortcut(Key.Escape);
            await WaitForLayout();
            AssertNative(_overlays.Top == UiLayer.Map && title.HasFocus() &&
                NextBridge.Latest?.Receipt == risk.Receipt, "Confirmation cancellation escaped the map.");
            PhysicalClick(title);
            await WaitForLayout();
            AssertNative(!await TrialAction(risk, "move", 0) && _overlays.Top == UiLayer.Confirmation &&
                await TrialAction(risk, "dismiss") && _overlays.Top == UiLayer.Map && title.HasFocus(),
                "Trial input escaped a confirmation or closed its parent.");
            AssertPendingScroll(risk);
            PhysicalClick(title);
            await WaitForLayout();
            PhysicalClick(UiControl<Button>(_confirm, "ConfirmAction"));
            returned = await WaitFor(f => f.FunctionName == "COM604" && f.RequestId != risk.RequestId &&
                f.InputType is "EnterKey" or "AnyKey");
            await WaitForPresentationAsync(returned);
            AssertNative(!MapNavigationOpen && Transcript(returned).Contains("已返回 99") &&
                returned.Receipt is { Outcome: "handled", Value: "99" } accepted &&
                accepted.RequestId == risk.RequestId && accepted.Revision == risk.Revision,
                "Confirmed map tool did not submit its original wait.");
            var topStyle = W1Scroll.W1TopStyle;
            await AdvanceW1ReadingAsync(returned);
            long lastRequest = -1;
            int observed = 0;
            for (int i = 0; i < 300 && observed < 3; i++)
            {
                await WaitForLayout(1);
                if (_boundScroll is not { FunctionName: "COM604", TimeoutMs: 80, Choices.Length: 0 } tick ||
                    tick.RequestId == lastRequest) continue;
                lastRequest = tick.RequestId;
                observed++;
                AssertNative(W1Scroll.W1TopStyle == topStyle, "Empty travel timer rebuilt the surrounding theme.");
                AssertNative(!MapNavigationOpen && !_scroll!.AtlasPanel.Visible && !_overlays.BlocksFloating &&
                    UiControl<Button>(_scroll, "BetaAllActions").IsVisibleInTree() &&
                    tick.Receipt?.RequestId == returned.RequestId,
                    $"Timed map {observed}: open={MapNavigationOpen} atlas={_scroll!.AtlasPanel.Visible} top={_overlays.Top} receipt={tick.Receipt?.RequestId} expected={returned.RequestId}.");
            }
            AssertNative(observed == 3, $"Expected three timed map prompts, saw {observed}.");
            ScrollView.TestEmptyMapBoundary(_boundScroll!);
            var entry = UiControl<Button>(_scroll!, "BetaAllActions");
            // Compare owner receipts to the same owner, not to the journal's
            // deserialized world arrays. Capture once before any local gesture.
            var idleReceipt = NextBridge.Latest!.Receipt;
            AssertNative(idleReceipt?.RequestId == returned.RequestId, "Unexpected idle receipt.");
            async Task NextEmptyTick()
            {
                var previous = _boundScroll!;
                await UiWait(() => _boundScroll is { FunctionName: "COM604", TimeoutMs: 80, Choices.Length: 0 } now &&
                    now.RequestId > previous.RequestId && ScrollReady(), "No new readable empty map wait.");
                AssertNative(NextBridge.Latest?.Receipt == idleReceipt, "Local map browsing sent a command.");
            }
            entry.GrabFocus();
            await NextEmptyTick();
            AssertNative(entry.HasFocus(), "Timed redraw took focus from the map opener.");
            PressW1Button(entry);
            await WaitForLayout();
            AssertNative(_overlays.Top == UiLayer.Menu && W1Scroll.AtlasPanel.IsVisibleInTree(),
                $"Empty route was not inspectable. Top={_overlays.Top} map={MapNavigationOpen} atlas={W1Scroll.AtlasPanel.Visible} focus={FocusOwner?.Name}");
            var notice = W1Scroll.MapKeys.SingleOrDefault(b => b.Text == "本次提示");
            AssertNative(notice != null, $"Timed atlas lacks its notice (text length {_scrollNotice.Length}).");
            await NextEmptyTick();
            PressW1Button(notice!);
            var report = UiControl<Panel>(W1Scroll, "BetaReport");
            await NextEmptyTick();
            await NextEmptyTick();
            AssertNative(report.IsVisibleInTree() && _overlays.Top == UiLayer.Menu,
                "Timed polling evicted the local map notice.");
            TapShortcut(Key.Escape);
            await NextEmptyTick();
            AssertNative(W1Scroll.AtlasPanel.IsVisibleInTree() && notice!.HasFocus(),
                "Closing a timed map notice lost the atlas.");
            var collapse = UiControl<Button>(W1Scroll, "CloseUnlocatedAtlas");
            collapse.GrabFocus();
            await NextEmptyTick();
            await NextEmptyTick();
            AssertNative(collapse.HasFocus() && collapse.IsVisibleInTree(), "An empty map poll evicted the reader.");
            var center = collapse.GetGlobalRect().GetCenter();
            ReadingPointer(center, true);
            foreach (var point in new[] { Vector2.Zero, center })
            {
                using var drag = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                    ButtonMask = MouseButtonMask.Left, Relative = point == center ? -center : center };
                GetViewport().PushInput(drag, true);
            }
            ReadingPointer(center, false);
            AssertNative(collapse.IsVisibleInTree(), "Drag-return collapsed the map.");
            ReadingPointer(center, true);
            InterruptGesture();
            ReadingPointer(center, false);
            AssertNative(collapse.IsVisibleInTree(), "Interrupted press collapsed the map.");
            ReadingPointer(center, true);
            await NextEmptyTick();
            ReadingPointer(center, false);
            await NextEmptyTick();
            AssertNative(entry.HasFocus() && !_overlays.BlocksFloating, "Local collapse lost the map opener.");
            PressW1Button(entry);
            await NextEmptyTick();
            TapShortcut(Key.Escape);
            await NextEmptyTick();
            AssertNative(entry.HasFocus() && !_overlays.BlocksFloating && !W1Scroll.AtlasPanel.Visible,
                "Escape reopened the empty atlas or lost focus.");
            // Hold a real mouse press through the transition. Only the next
            // map should own focus, and the old release must be inert.
            PressW1Button(entry);
            await NextEmptyTick();
            var oldKey = UiControl<Button>(W1Scroll, "CloseUnlocatedAtlas");
            var held = oldKey.GetGlobalRect().GetCenter();
            ReadingPointer(held, true);
            AssertNative(oldKey.HasFocus(), "Pointer missed the last empty atlas.");
            var routes = await WaitFor(f => f.FunctionName == "OTHERREGIONS" && f.Choices.Length == 6 &&
                f.RequestId > returned.RequestId);
            await WaitForPresentationAsync(routes);
            await WaitForLayout();
            ReadingPointer(held, false);
            await WaitForLayout();
            AssertNative(MapNavigationOpen && _overlays.Top == UiLayer.Map && !W1Scroll.AtlasPanel.Visible &&
                UiControl<Button>(_mapNavigation, "MapDestination_0").HasFocus() &&
                NextBridge.Latest?.Receipt == idleReceipt, "New routes inherited an empty map gesture.");
            AssertPendingScroll(routes);
            AssertNative(!await TrialAction(routes, "move", 99), "Trial accepted an absent destination.");
            AssertPendingScroll(routes);
            AssertNative(await TrialAction(routes, "move", 1), "Trial could not activate the displayed route.");
            var arrival = await WaitFor(f => f.RequestId != routes.RequestId && f.InputType is "EnterKey" or "AnyKey");
            AssertNative(arrival.Receipt is { Outcome: "handled", Value: "46" } moved &&
                moved.RequestId == routes.RequestId && moved.Revision == routes.Revision,
                "Trial move changed the displayed destination or wait.");
            // A SubViewport still shares keyboard focus with this window.
            // Exercise the independent map only after the last live input.
            await TestAmbiguousAtlasCellsAsync();
            AssertNative(NextBridge.Latest?.SameInput(arrival) == true && NextBridge.Latest.Receipt == arrival.Receipt,
                "Fixture pins altered the active native wait");
            GD.Print("ERATW_MAP_LIVE:PASS privacy=true rejectedOnce=true restored=true value=23 plain=100 signed=-1");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_MAP_LIVE:FAIL " + failure);
            await CloseAsync(1);
        }
    }

    // Geometry/ownership probe only. No N01 identity, fake input authority, or command submission.
    // Called in ui_probe after Escape from the real neutral OTHERREGIONS wait.
    private async Task TestMountedMapAsync(NativeFrame cross)
    {
        var ui = _scroll!;
        var shown = _shown!;
        AssertNative(ScrollReady() && ReferenceEquals(_boundScroll, shown) && shown.SameInput(cross) &&
            !_overlays.BlocksFloating && !MapNavigationOpen && cross.FunctionName == "OTHERREGIONS" &&
            NextBridge.Latest!.SameInput(cross), "Expected a live, unconsumed OTHERREGIONS scroll.");
        var receipt = NextBridge.Latest!.Receipt;
        var travel = UiControl<Button>(ui, "BetaAllActions");
        var local = NeutralMapFrame();
        local = local with { Region = local.Region! with { ProfileId = "neutral-scroll-probe" } };
        AssertNative(PreferMapPanel(local, true) && PreferMapPanel(shown, TravelReady(shown)) &&
            !ui.AtlasPanel.Visible && travel.IsVisibleInTree() && travel.HasFocus(),
            "The navigation projection lost its visible scroll entry.");
        PhysicalClick(travel);
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Map && !ui.AtlasPanel.Visible &&
            UiControl<Button>(_mapNavigation, "MapDestination_0").HasFocus(),
            "The cross-region panel did not own the first destination.");
        TapShortcut(Key.Escape);
        await WaitForLayout(5);
        AssertNative(!MapNavigationOpen && !_overlays.BlocksFloating && !ui.AtlasPanel.Visible &&
            travel.HasFocus(), "Escape left a layer, reopened the map or failed to return focus.");

        // Render the read-only fallback against the same bound scroll and live wait.
        BindTravelSurface(ui, shown, false);
        await WaitForLayout(3);
        AssertNative(_overlays.Top == UiLayer.Menu && ui.AtlasPanel.IsVisibleInTree() &&
            !MapNavigationOpen && FocusOwner is { } key && ui.AtlasPanel.IsAncestorOf(key) &&
            !ui.AtlasPanel.FindChildren("*", "Button", true, false).OfType<Button>()
                .Any(b => b.IsVisibleInTree() && !b.Disabled && b.HasMeta("native_value")),
            "The read-only atlas lost focus or exposed a travel command.");
        TapShortcut(Key.Escape);
        await WaitForLayout(5);
        AssertNative(!ui.AtlasPanel.Visible && !MapNavigationOpen && !_overlays.BlocksFloating &&
            travel.HasFocus() && ReferenceEquals(_shown, shown) && ReferenceEquals(_boundScroll, shown) &&
            NextBridge.Latest!.SameInput(cross) && NextBridge.Latest.Receipt == receipt &&
            _submittedRevision != cross.Revision,
            "Projection consumed a live wait or reopened a dismissed atlas.");
        BindTravelSurface(ui, shown with { RequestId = shown.RequestId + 1 }, false);
        BindTravelSurface(ui, shown with { RequestId = shown.RequestId + 2 }, false);
        AssertNative(!ui.AtlasPanel.Visible && !_overlays.BlocksFloating && travel.HasFocus(),
            "Transport redisplay reopened a dismissed read-only atlas.");
        GD.Print("ERATW_SCROLL_MAP_PROJECTION:PASS neutral=true mountedN01=false " +
            "realScrollView=true preferred=COM400,OTHERREGIONS fallback=true focus=true " +
            "reopened=false sameWait=true");
    }
}
