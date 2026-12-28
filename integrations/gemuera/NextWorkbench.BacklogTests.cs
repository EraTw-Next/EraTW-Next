#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestPlayerBacklogAsync()
    {
        var live = NextBridge.Latest!;
        var original = _historyText.Text;
        AssertNative(_backlog.IsVisibleInTree(), "Missing search on the original conversation.");
        TapShortcut(Key.F, ctrl: true);
        AssertNative(_backlog.Query.HasFocus() && _overlays.Top == UiLayer.Search,
            "Ctrl+F did not open the player search layer");
        foreach (char ch in "river")
        {
            using var key = new InputEventKey { Pressed = true, Unicode = ch, Keycode = (Key)char.ToUpperInvariant(ch) };
            GetViewport().PushInput(key, true);
        }
        var timer = Stopwatch.StartNew();
        while (_backlog.Count == 0 && timer.Elapsed.TotalSeconds < 4)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(_backlog.Count >= 1 &&
            _backlog.Result.Text.Contains("The gardener says the river is calm today.", StringComparison.Ordinal) &&
            !_backlog.Result.Text.Contains("H04_STATE:", StringComparison.Ordinal), "Review did not match original dialogue.");
        _backlog.Query.Clear();
        _backlog.Query.EmitSignal(LineEdit.SignalName.TextChanged, "");
        TapShortcut(Key.Tab);
        AssertNative(_historyText.HasFocus() && _overlays.Top == UiLayer.History &&
            _historyText.IsVisibleInTree() && _historyText.Text == original &&
            NextBridge.Latest?.SameInput(live) == true && NextBridge.Latest.Receipt == live.Receipt,
            "Leaving player search lost text or changed input.");
        GD.Print("ERATW_PLAYER_BACKLOG:PASS original=true sameWait=true");
    }

    private async Task TestBacklogAsync()
    {
        var live = NextBridge.Latest ?? throw new InvalidOperationException("History requires a live wait.");
        AssertNative(_shown != null && live.SameInput(_shown), "History did not start on the displayed wait.");
        string draft = _input.Text;
        AssertNative(_input.HasFocus() && draft.Length > 0 && _input.Editable, "Need a focused draft before history.");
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
            bool sameDraft = _input.Text == draft;
            bool sameInput = current?.SameInput(live) == true;
            bool sameReceipt = current?.Receipt == live.Receipt;
            AssertNative(sameDraft && sameInput && sameReceipt,
                $"History changed state. draft={sameDraft} input={sameInput} receipt={sameReceipt}");
        }
        try
        {
            AssertNative(!_showHistoryPerformancePreview && _transcript.Text.StartsWith("〔这里只显示最近 200 条〕") &&
                !_transcript.Text.Contains("FRONTEND_MARKER first"), "The reading page promised missing history");
            ShowHistory();
            await Wait(() => ReadingHistory && !_historyLoading, "Player review failed to open");
            AssertNative(_playerHistory && _paragraphs.Count == 0 && !_historyTechnical.IsVisibleInTree() &&
                _historyText.Text == "还没有可回顾的内容" && _historyLocation.Text.Contains("当前正文") &&
                _backlog.Query.PlaceholderText.Contains("仅查找当前正文"), "Unclear player review boundary");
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
            await Wait(() => !ReadingHistory && _input.HasFocus(), "Did not leave page search");
            CheckDraft();
            GD.Print("ERATW_PAGE_SEARCH:PASS visible=200 matches=2 review=0 exposedJournal=false sameWait=true");
            await TestDeveloperHistoryAsync(async () =>
            {
                ShowHistory();
                await Wait(() => ReadingHistory && !_historyLoading, "History failed to open.");
                AssertNative(!_input.Editable && _historyText.HasFocus(), "History did not isolate game input.");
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
                        int points = direction == MouseButton.WheelUp ? 20 : 18;
                        AssertNative(_backlog.Result.GetThemeFontSize("normal_font_size") == points &&
                            _historyText.GetThemeFontSize("normal_font_size") == points && _backlog.Count == 3 &&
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
                await Wait(() => !ReadingHistory && !DrawerOpen && _input.HasFocus() && _input.Editable, "Draft focus lost on Escape.");
                GD.Print("ERATW_STACK:PASS search=2 peer=true restored=true bareBlocked=20");
                CheckDraft();
            });
        }
        finally { _writeHistoryLine = writer; }
        GD.Print("ERATW_BACKLOG:PASS hits=3 zoom=3 absent=0 duplicate=true copy=1 draft=true sameWait=true");
    }
}
