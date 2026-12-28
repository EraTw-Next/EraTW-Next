#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;
using HistoryPhase = EraTW.Next.GEmuera.NativeDisplayContinuation.Report;

public partial class NextWorkbench
{
    private Control _historyWindow = null!;
    private PanelContainer _historyPanel = null!;
    private Button _historyOpen = null!, _historyPrevious = null!, _historyNext = null!, _historyLatest = null!;
    private bool _historyLoading, _playerHistory;
    private Label _historyTitle = null!;
    private Control[] _historyTabs = [];
    private Control? _historyReturnFocus;
    private bool ReadingHistory => _historyWindow is { Visible: true };
    private OptionButton _historySessions = null!;
    private CheckButton _historyTechnical = null!, _historyPerformancePreview = null!;
    private bool _showHistoryPerformancePreview;
    private (string Narrative, string Trace, string Preview, long Through)? _historyViews;
    private RichTextLabel _historyText = null!;
    private Label _historyLocation = null!;
    private readonly List<string> _historyPaths = new();
    private long _historyOffset;
    private int _historyPageOrigin;
    private long _historyRequest;
    // Journal reads and developer navigation use record offsets. The player
    // sees completed paragraphs, whose batch size is a presentation preference.
    private const int HistoryPageSize = 64;

    private void BuildHistory()
    {
        _historyWindow = new ColorRect
        {
            Name = "HistoryOverlay", Color = new Color(0, 0, 0, .56f), Visible = false,
            MouseFilter = MouseFilterEnum.Stop, Theme = _readingTheme
        };
        AddChild(_historyWindow);
        _historyWindow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _historyWindow.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _historyPanel = new PanelContainer { Name = "HistoryPanel" };
        center.AddChild(_historyPanel);
        _historyWindow.VisibilityChanged += HistoryVisibilityChanged;
        _historyWindow.Resized += () => { if (ReadingHistory) ReflowHistory(); };
        _showHistoryPerformancePreview = OS.GetCmdlineUserArgs().Contains("--next-h07-history-preview");
        // Player review reads the active journal. Only the session chooser
        // needs to enumerate and sort archived journals from previous runs.
        if (!_showHistoryPerformancePreview) return;
        Directory.CreateDirectory(NextBridge.HistoryDirectory);
        foreach (string path in Directory.EnumerateFiles(NextBridge.HistoryDirectory, "*.etnlog").OrderBy(File.GetLastWriteTimeUtc))
            AddHistoryPath(path);
    }

    private void BuildHistoryReader()
    {
        // The shell owns overlay exclusion from startup. Create the search,
        // text and navigation controls once, on the first permitted visit.
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        _historyPanel.AddChild(layout);
        _historyTitle = new Label { Text = "演出历史 · 仅本机" };
        _historyTitle.AddThemeFontSizeOverride("font_size", 18);
        var header = new HBoxContainer();
        layout.AddChild(header);
        header.AddChild(_historyTitle);
        _historySessions = new OptionButton
        {
            AccessibilityName = "历史会话", ClipText = true, FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        foreach (string path in _historyPaths) _historySessions.AddItem(Path.GetFileNameWithoutExtension(path));
        _historySessions.ItemSelected += index => _ = RenderHistoryAsync(firstOverride: 0, originOverride: 0);
        var filters = new HBoxContainer();
        layout.AddChild(filters);
        filters.AddChild(_historySessions);
        _historyTechnical = new CheckButton
        {
            Name = "HistoryTechnical", Text = "技术记录",
            TooltipText = "显示同一页的来源、请求和非正文事件"
        };
        _historyTechnical.Toggled += _ => ApplyHistoryView();
        filters.AddChild(_historyTechnical);
        _historyPerformancePreview = new CheckButton
        {
            Name = "HistoryPerformancePreview", Text = "演出预览", Visible = _showHistoryPerformancePreview,
            TooltipText = "仅按来源完整的原文片段显示角色发言或旁白；不能核实的行原样保留。"
        };
        _historyPerformancePreview.Toggled += _ => ApplyHistoryView();
        filters.AddChild(_historyPerformancePreview);
        _historyLocation = new Label { Text = "尚无记录" };
        layout.AddChild(_historyLocation);
        _historyText = new RichTextLabel
        {
            BbcodeEnabled = false, Threaded = true, SizeFlagsVertical = SizeFlags.ExpandFill,
            SelectionEnabled = true, FocusMode = FocusModeEnum.All,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, AccessibilityName = "演出记录正文"
        };
        layout.AddChild(_historyText);
        BuildBacklog(header, layout);
        _historyText.GetVScrollBar().ValueChanged += top =>
        {
            if (_playerHistory && top <= _readingType * 2 && !_historyLoading)
                EarlierParagraphs();
        };
        var row = new HBoxContainer();
        layout.AddChild(row);
        _historyPrevious = new Button { Name = "HistoryPrevious", Text = "上一页", Disabled = true };
        _historyNext = new Button { Name = "HistoryNext", Text = "下一页", Disabled = true };
        _historyLatest = new Button { Name = "HistoryLatest", Text = "最新记录",
            TooltipText = "刷新并跳到当前会话的最后一页" };
        var back = new Button { Name = "HistoryReturn", Text = "返回游戏" };
        _historyPrevious.Pressed += () =>
        {
            if (_playerHistory) EarlierParagraphs();
            else if (!_historyLoading && !_historyPrevious.Disabled)
                _ = RenderHistoryAsync(firstOverride: Math.Max(0, _historyOffset - HistoryPageSize));
        };
        _historyNext.Pressed += () =>
        {
            if (!_historyLoading && !_historyNext.Disabled)
                _ = RenderHistoryAsync(firstOverride: _historyOffset + HistoryPageLength(_historyOffset, _historyPageOrigin));
        };
        _historyLatest.Pressed += () =>
        {
            if (!_historyLoading && !_historyLatest.Disabled) _ = RenderHistoryAsync(latest: true);
        };
        back.Pressed += CloseHistory;
        row.AddChild(_historyPrevious); row.AddChild(_historyNext);
        row.AddChild(_historyLatest); row.AddChild(back);
        _backlog.Result.VisibilityChanged += () =>
        {
            bool browsing = !_backlog.Result.IsVisibleInTree();
            _historyLocation.Visible = _historyPrevious.Visible = browsing;
            _historyNext.Visible = _historyLatest.Visible = browsing && !_playerHistory;
        };
        _historyTabs = [_historySessions, _historyTechnical, _historyPerformancePreview, .. _backlog.Tabs, _historyText, _historyPrevious, _historyNext,
            _historyLatest, back];
    }

    private void AddHistoryPath(string path)
    {
        if (_historyPaths.Contains(path)) return;
        _historyPaths.Add(path);
        _historySessions?.AddItem(Path.GetFileNameWithoutExtension(path));
    }

    private void AddHistorySession(PresentationJournal journal) => AddHistoryPath(journal.Path);

    private void ShowHistory() => ShowHistoryPage(_historyPaths.Count - 1);

    private void ShowHistoryPage(int index, long? offset = null, Control? returnFocus = null)
    {
        _playerHistory = returnFocus is ScrollView || !_showHistoryPerformancePreview;
        if (_playerHistory)
        {
            int liveIndex = NextBridge.Journal is { } live ? _historyPaths.IndexOf(live.Path) : -1;
            if (index != liveIndex) offset = null;
            index = liveIndex;
            if (_shown is { TimeoutMs: > 0 }) return;
            _scroll?.ObserveHistoryTurn();
        }
        if (!ReadingHistory && !OpenPanel(UiLayer.History, CloseHistory)) return;
        if (_historyTabs.Length == 0) BuildHistoryReader();
        _historyOpened = _shown;
        _historyFocus = GetViewport().GuiGetFocusOwner();
        if (index >= 0) _historySessions.Select(index);
        _historyTitle.Text = _playerHistory ? "回顾" : "演出历史 · 仅本机";
        _historySessions.Visible = _historyTechnical.Visible = !_playerHistory;
        _historyNext.Visible = _historyLatest.Visible = !_playerHistory;
        _historyPrevious.Text = _playerHistory ? "更早的内容" : "上一页";
        _historyText.Threaded = !_playerHistory;
        _historyPerformancePreview.Visible = !_playerHistory && _showHistoryPerformancePreview;
        _historyReturnFocus = returnFocus;
        _historyPanel.AddThemeStyleboxOverride("panel", Surface(CurrentPalette.Rail, 18, 12));
        _historyText.AddThemeFontOverride("normal_font", _transcript.GetThemeFont("normal_font"));
        _historyText.AddThemeFontSizeOverride("normal_font_size", _readingType);
        if (_playerHistory && _scroll is { } scroll)
        {
            scroll.StyleHistory(_historyWindow, _historyPanel, _historyText, _historyTabs);
            _historyText.AddThemeConstantOverride("line_separation", scroll.Passage.GetThemeConstant("line_separation"));
        }
        ApplyHistoryTypography();
        ReflowHistory();
        _historyTechnical.SetPressedNoSignal(false);
        _historyPerformancePreview.SetPressedNoSignal(false);
        _historyWindow.Show();
        _historyText.GrabFocus();
        // A shortcut starts at an exact journal record, not a rounded page.
        // Keep that grid for both directions, including a shorter first page.
        int origin = (int)(offset.GetValueOrDefault() % HistoryPageSize);
        _ = RenderHistoryAsync(latest: offset is null, firstOverride: offset, originOverride: origin);
    }

    private void ReflowHistory()
    {
        var size = GetViewportRect().Size;
        _historyPanel.CustomMinimumSize = new Vector2(
            Math.Clamp(size.X - 24, 1, 900), Math.Clamp(size.Y - 32, 1, 600));
        _historyPanel.ResetSize();
    }

    private void CloseHistory()
    {
        if (!ReadingHistory) return;
        _historyWindow.Hide();
        _backlog.Reset();
        ++_historyRequest; // A result from the closed view cannot overwrite another branch.
        _historyLoading = false;
        var from = _historyReturnFocus;
        _historyReturnFocus = null;
        var priorFocus = _historyFocus;
        var opened = _historyOpened;
        _historyFocus = null;
        _historyOpened = null;
        if (from is ScrollView)
        {
            SyncScrollView();
            if (ReferenceEquals(opened, _shown) && opened is not null &&
                NextBridge.Matches(opened.SessionId, opened.RequestId, opened.Revision) &&
                priorFocus is not null && GodotObject.IsInstanceValid(priorFocus) &&
                priorFocus.IsVisibleInTree() && priorFocus is not BaseButton { Disabled: true })
                priorFocus.GrabFocus();
            else if (_scroll is { Visible: true } scroll) scroll.FocusWait();
        }
        else if (from is not null && GodotObject.IsInstanceValid(from) && from.IsVisibleInTree())
            from.GrabFocus();
        else if (priorFocus == _input && _input.Editable && _input.IsVisibleInTree() &&
            opened != null && NextBridge.Latest?.SameInput(opened) == true)
            _input.GrabFocus();
        else _historyOpen.GrabFocus();
        _overlays.Closed(UiLayer.History);
    }

    private void HistoryVisibilityChanged()
    {
        SyncInlinePlaceStrip();
        Array.Clear(_pressedChoices);
        SyncPanelInput();
        RenderChoices();
        RenderInput();
    }

    private void RouteHistoryInput(InputEvent @event)
    {
        var viewport = GetViewport();
        if (_playerHistory && viewport.GuiGetFocusOwner() is Button button &&
            _historyPanel.IsAncestorOf(button) && _shortcuts.RouteLocalButton(@event, button))
        {
            viewport.SetInputAsHandled();
            return;
        }
        if (IsReadingPanelCancel(@event))
        {
            if (!@event.IsEcho())
            {
                if (_backlog.Query.HasFocus() && _backlog.Query.HasImeText()) _backlog.Query.CancelIme();
                else if (!_overlays.Back()) CloseHistory();
            }
            viewport.SetInputAsHandled();
            return;
        }
        if (@event is not InputEventKey { Pressed: true } key) return;
        if (_backlog.HandleKey(key))
        {
            viewport.SetInputAsHandled();
            return;
        }
        var reader = _backlog.VisibleText;
        if ((_playerHistory || reader == _backlog.Result) && reader.HasFocus() &&
            !key.CtrlPressed && !key.AltPressed && !key.ShiftPressed && !key.MetaPressed &&
            key.Keycode is Key.Up or Key.Down or Key.Pageup or Key.Pagedown or Key.Home or Key.End)
        {
            var bar = reader.GetVScrollBar();
            if (reader == _historyText && !_historyLoading && key.Keycode == Key.Home &&
                _historyOffset > 0 && reader.GetSelectedText().Length == 0)
                ShowParagraphs(0, true);
            bar.Value = key.Keycode switch {
                Key.Home => 0, Key.End => bar.MaxValue, Key.Up => bar.Value - _readingType,
                Key.Down => bar.Value + _readingType, Key.Pageup => bar.Value - bar.Page, _ => bar.Value + bar.Page
            };
            viewport.SetInputAsHandled();
            return;
        }
        bool backwards = key.IsActionPressed("ui_focus_prev", true, true);
        if (!backwards && !key.IsActionPressed("ui_focus_next", true, true)) return;
        int index = Array.IndexOf(_historyTabs, viewport.GuiGetFocusOwner());
        int count = _historyTabs.Length;
        if (backwards && index < 0) index = 0;
        for (int i = 0; i < count; i++)
        {
            index = (index + count + (backwards ? -1 : 1)) % count;
            var target = _historyTabs[index];
            if (!target.IsVisibleInTree() || target is BaseButton { Disabled: true }) continue;
            target.GrabFocus();
            break;
        }
        viewport.SetInputAsHandled();
    }

    private void ApplyHistoryView()
    {
        if (_playerHistory || _historyViews is not { } views) return;
        _historyText.Text = _historyTechnical.ButtonPressed ? views.Trace :
            _showHistoryPerformancePreview && _historyPerformancePreview.ButtonPressed ? views.Preview : views.Narrative;
        if (_scroll is not null) _historyText.Text = ScrollText(_historyText.Text);
        _historyText.ScrollToLine(0);
        BindSessionBacklog(views.Through);
    }

    private static bool IsReviewedVoice(KojoVoice role) =>
        role.Evidence == "reviewed-exact-source-statement" &&
        role is { Kind: "narrator", CharacterNumber: null } or { Kind: "character", CharacterNumber: >= 0 };

    private static string RenderVerifiedKojoLine(NativeEvent entry) => RenderVerifiedKojoLine(entry, out _);

    private readonly record struct StageVoice(long Epoch, long Root, long Command, long Number);

    private static string RenderVerifiedKojoLine(NativeEvent entry, out StageVoice? stageVoice) =>
        RenderVerifiedKojoLine(entry, out stageVoice, out _);

    private static string RenderVerifiedKojoLine(NativeEvent entry, out StageVoice? stageVoice, out bool verified)
    {
        verified = false;
        stageVoice = null;
        StageVoice? uniform = null;
        bool singleVoice = true;
        if (entry.Line is not { IsLogicalLine: true, IsLineEnd: true } ||
            entry.KojoSpans is not { IsDefaultOrEmpty: false } spans || string.IsNullOrWhiteSpace(entry.Text))
            return entry.Text;

        // Validate the whole native line before adding any headings. An
        // unbound fragment must not inherit the previous fragment's voice.
        const int MaximumSections = 24;
        var sections = new List<(KojoVoice Voice, int Start)>();
        int cursor = 0;
        foreach (var span in spans)
        {
            if (span?.Context is not { Source: { } source, Voice: { } role } context)
                return entry.Text;
            var revision = source.Revision;
            if (span.Start != cursor || span.Length <= 0 || span.Length > entry.Text.Length - cursor ||
                span.OriginOffset < 0 ||
                (cursor > 0 && char.IsLowSurrogate(entry.Text[cursor]) && char.IsHighSurrogate(entry.Text[cursor - 1])) ||
                revision is null || revision.Length != 64 || !revision.All(Uri.IsHexDigit) ||
                source.Line <= 0 || source.DefinitionLine <= 0 || context.Disposition is not ("original" or "unknown") ||
                !IsReviewedVoice(role)) return entry.Text;

            // The visual stage needs stronger evidence than a role caption:
            // a single character and one actual command root across the whole line.
            StageVoice? voice = role.CharacterNumber is { } number && context.CommandRequestId is { } command &&
                context.Disposition == "original" ? new(context.Epoch, context.RootId, command, number) : null;
            if (cursor == 0) uniform = voice;
            else if (uniform != voice) singleVoice = false;
            if (sections.Count == 0 || sections[^1].Voice != role)
            {
                if (sections.Count == MaximumSections) return entry.Text;
                sections.Add((role, cursor));
            }
            cursor += span.Length;
        }
        if (cursor != entry.Text.Length || sections.Count == 0) return entry.Text;

        verified = true;
        if (singleVoice) stageVoice = uniform;
        var preview = new StringBuilder(entry.Text.Length);
        for (int i = 0; i < sections.Count; i++)
        {
            var (role, start) = sections[i];
            int end = i + 1 < sections.Count ? sections[i + 1].Start : cursor;
            if (i > 0) preview.Append('\n');
            preview.Append(role.Kind == "narrator" ? "〔旁白〕\n" : "〔角色发言〕\n");
            preview.Append(entry.Text, start, end - start);
        }
        return preview.ToString();
    }

    private static int HistoryPageLength(long offset, int origin) =>
        offset == 0 && origin > 0 ? origin : HistoryPageSize;

    private void UpdateHistoryNavigation(long offset, long count)
    {
        bool previousHadFocus = _historyPrevious.HasFocus();
        bool nextHadFocus = _historyNext.HasFocus();
        _historyPrevious.Disabled = offset <= 0;
        _historyNext.Disabled = offset + HistoryPageLength(offset, _historyPageOrigin) >= count;
        _historyLatest.Disabled = _historySessions.Selected < 0;
        if (ReadingHistory && ((previousHadFocus && _historyPrevious.Disabled) ||
            (nextHadFocus && _historyNext.Disabled)))
            _historyText.GrabFocus();
    }

    private static bool SameHistoryBranch(NativeFrame? a, NativeFrame? b) =>
        a is not null && b is not null && a.SessionId == b.SessionId &&
        a.LoadEpoch == b.LoadEpoch && a.ContentEpoch == b.ContentEpoch;

    // Only completed presentations enter this branch-local index. It contains display
    // coordinates, not a second transcript. The journal remains the source of the original bytes.
    private sealed record HistoryAction(long Request, string Value, RegionSource Source, long? Invocation);
    private sealed record AnswerScope(KojoAnswer Answer, long? Owner);
    private sealed record CommandDispatch(HistoryAction Action, long Root, long Call, KojoAuthor Author);
    private CommandDispatch? _historyDispatch;
    private sealed record HistoryTurn(long[] Lines, HistoryAction? Action, NativePresentationInvocation? Wait, KojoAnswer? Answer,
        long Load, (long? Number, string? Name)[] People, HashSet<long>? Reports, bool GenericCommand = false);
    private readonly List<HistoryTurn> _historyTurns = [];
    private sealed record Section(long Root, KojoVoice Voice, string Heading);
    private sealed record Paragraph(long Sequence, string Text, string? Original, Section? Role);
    private readonly List<Paragraph> _paragraphs = [];
    private readonly Dictionary<string, int> _printedFragments = [];
    private NativeFrame? _historyWait, _historyOpened;
    private HistoryAction? _historyAction;
    private AnswerScope? _historyAnswer;
    private NativePresentationInvocation? _historyInvocation;
    private long _historyThrough;
    private bool _historyIndexed;
    private Control? _historyFocus;
    private const string HistoryPacket = NativeKojo.ReadingPacket;

    // The ordinary modern reading surface has no bound ScrollView. Index
    // only original command output with an observed region and a handled
    // player receipt; never use the raw visible legacy menu as the review.
    private sealed record ReadingOutput(long Sequence, long Request, RegionSource Source);
    private readonly List<ReadingOutput> _readingOutput = [];
    private HistoryAction? _readingAction;

    private static bool GenericHistoryFrame(NativeFrame? frame) =>
        frame is { Region: { Status: "observed", ProfileId: { } profile } } && profile != "n01-tw-a-4910";

    private static bool ReceiptForReading(NativeFrame before, NativeFrame after) =>
        before is { Ended: false, InputActor.Kind: "player", DecisionId: not null, RequestId: >= 0 } &&
        after is { Ended: false, Error: null, Receipt: { Origin: "external", Outcome: "handled", Progress: "next-wait",
            IntentId: not null } receipt } &&
        receipt.SessionId == before.SessionId && receipt.RequestId == before.RequestId &&
        receipt.Revision == before.Revision && receipt.DecisionId == before.DecisionId &&
        receipt.FollowingRequestId == after.RequestId && after.RequestId > before.RequestId;

    private HistoryAction? ReadingActionFor(NativeFrame before, NativeFrame after)
    {
        if (!ReceiptForReading(before, after) || after.Region?.Action is not { Source: { Revision.Length: > 0 } origin } action ||
            origin.Function != action.Function) return null;
        if (_readingAction is { } prior && before.Region?.Action is { FollowingRequestId: null } active &&
            action.RequestId == prior.Request && active.RequestId == prior.Request &&
            action.Source == prior.Source && active.Source == prior.Source)
            return prior;

        var value = after.Receipt!.Value;
        if (value is not { Length: > 0 } || action.RequestId != before.RequestId ||
            action.Function != "COM" + value ||
            before.Choices.Where(c => c.Value == value).Take(2).ToArray() is not
                [{ Source: { } choiceSource } choice] ||
            NativeRegion.Resolve(choiceSource) is not { } source ||
            before.Region?.Candidates.Where(c => c.Kind == "command" && c.Value == value).Take(2).ToArray() is not
                [{ Unambiguous: true, Availability: "advertised" } candidate] ||
            candidate.Label != choice.Label || candidate.Source != source) return null;
        return new(action.RequestId, value, origin, null);
    }

    private void ObserveReadingHistory(NativeEvent entry)
    {
        if (entry.Kind == "append" && GenericHistoryFrame(_shown) &&
            entry.Line is { PlainText: true, CommandRequest: long request } && entry.MenuBreaks is null &&
            NativeRegion.Resolve(entry.Source) is { } source &&
            !string.IsNullOrWhiteSpace(entry.Text) &&
            !entry.Text.All(ch => char.IsWhiteSpace(ch) || "─━═┌┐└┘│├┤┬┴┼+-=|*#_　".Contains(ch)))
        {
            _readingOutput.Add(new(entry.Sequence, request, source));
            return;
        }
        if (entry.State is not { } frame) return;
        if (ReadingHistory && _historyOpened is { } opened && !SameHistoryBranch(opened, frame))
            CloseHistory();
        if (!GenericHistoryFrame(frame))
        {
            _readingOutput.Clear();
            _readingAction = null;
            return; // the mounted N01 presentation owns its source-reviewed index
        }
        var before = _historyWait;
        if (!SameHistoryBranch(before, frame))
        {
            _historyTurns.Clear();
            _historyDispatch = null;
            _paragraphs.Clear();
            _printedFragments.Clear();
            _readingAction = null;
        }
        else if (before is not null)
        {
            _readingAction = ReadingActionFor(before, frame);
            if (_readingAction is { } action)
            {
                // Match the executed definition and exact request; caller
                // menus, status redraws and unrelated subsequent prints are not results.
                var rows = _readingOutput.Where(row => row.Request == action.Request &&
                    row.Source.File == action.Source.File && row.Source.Revision == action.Source.Revision &&
                    row.Source.Function == action.Source.Function).Select(row => row.Sequence).ToArray();
                if (rows.Length != 0)
                    _historyTurns.Add(new(rows, action, null, null, frame.LoadEpoch,
                        frame.Region!.People.Select(p => (p.Number, p.Name)).ToArray(),
                        rows.ToHashSet(), GenericCommand: true));
            }
        }
        _readingOutput.Clear();
        _historyWait = frame;
    }

    // Pin only the coordinates of proved, surviving output while the invocation
    // table still belongs to this frame. The reader must not consult a later card.
    private bool HistoryReportRow(NativeFrame frame, ScreenLine row)
    {
        long sequence = row.Sequence;
        if (row.MenuPreview is not null || sequence < _noticeFirst || sequence == _answeredSequence ||
            _noticeLines.GetValueOrDefault(sequence) is not { Call: long id, Site: { } site,
                Shape: { PlainText: true, Reviewed: null } shape, Bar: var meter } ||
            DisplayInvocation(id) is not { Entry: { } definition } writer) return false;

        // The built-in shop wait has no script stack. Only the tip helper
        // under this menu owns a report, not the headings, buttons or meters.
        if (site is { File: "N01-415.ir39", Function: "TW_TIPS", Line: 394 })
            return shape.CommandRequest is null && definition.Line == 294 && writer.ParentId is long menu &&
                DisplayInvocation(menu)?.Entry is { File: "N01-415.ir39", Function: "SHOW_SHOP", Line: 8 } &&
                ScrollView.ShopMenu(frame) && NativeRegion.Resolve(site)?.Revision == HistoryPacket;

        // The live projection skips separator-only rows even inside a report.
        if (row.Raw.Length > 8 && row.Raw.All(ch => char.IsWhiteSpace(ch) || "─━═┌┐└┘│├┤┬┴┼+-=|*#_　".Contains(ch)))
            return false;
        bool bound = _historyAction is { } recorded && frame.Region?.Action is { } current &&
            recorded.Request == current.RequestId && recorded.Source == current.Source;
        // A real ASK_M has no automatic display step. Only the roll and its
        // result immediately before this question belong to the battle log.
        if (frame is { SourceFile: "N01-215.ir39", FunctionName: "ASK_M", SourceLine: 74,
                InputType: "IntValue" or "IntButton", Choices.IsDefaultOrEmpty: false,
                Receipt: { Value: "", SubmittedAt: { File: "N01-1015.ir39", Function: "DANMAKU_BATTLE", Line: 299 } } })
        {
            if (!bound || _historyAction is not { Invocation: long commandId,
                    Source: { File: "N01-1005.ir39", Function: "COM480", Line: 5 } } battleAction ||
                shape.CommandRequest is long request && request != battleAction.Request ||
                _historyInvocation is not { ParentId: long battle,
                    Entry: { File: "N01-215.ir39", Function: "ASK_M", Line: 56 } } prompt ||
                DisplayInvocation(battle) is not { ParentId: long owner,
                    Entry: { File: "N01-1015.ir39", Function: "DANMAKU_BATTLE", Line: 89 } } ||
                owner != commandId || NativeRegion.Resolve(site)?.Revision != HistoryPacket) return false;
            return (id == battle && site.Line is 315 or 316) ||
                writer.ParentId == battle && id < prompt.Id &&
                definition is { File: "N01-1015.ir39", Function: "DICE_PRINT", Line: 565 } && site.Line == 609;
        }

        if (_reviewedDisplayStep is not { } step || !ReferenceEquals(step.Frame, frame) ||
            sequence == step.EchoSequence || _displayEvidenceState?.PresentationCall is not
                { Id: var wait, Barrier: { } fence } || fence.Request != frame.RequestId ||
            sequence <= fence.After || sequence > fence.Through) return false;

        // A reviewed wait may contain several producers. Keep only the report
        // writer and its proved companion prints, never the entire interval.
        // The live screen has coordinates, not NativeEvents. Snapshot only
        // the same session and sequence membership as Step.IsBattleOutput.
        if (step.Phase == HistoryPhase.Battle)
            return bound && _displayEvidenceState?.SessionId == frame.SessionId &&
                step.BattleRows?.Contains(sequence) == true &&
                (shape.CommandRequest is null || shape.CommandRequest == _historyAction?.Request);
        if (step.Phase == HistoryPhase.Settlement)
        {
            // The engine seals SOURCE_CHECK before switching to SHOW_STATUS.
            // Use the completed action's writers, never the next callback.
            long root = step.OutputOwner;
            if (!bound || shape.CommandRequest is not null || fence is not { Origin: "action-end", Site: null } ||
                DisplayInvocation(root) is not { SourceCheck: true, Entry: { File: "N01-1190.ir39",
                    Function: "SOURCE_CHECK", Line: 1 } } ||
                !NativeDisplayContinuation.InScope(id, root, DisplayInvocation)) return false;
            if (id == root) return site.Line is 957 or 961 or 981 or 986;
            // Preserve the SOURCE report as printed, without claiming a net delta.
            return (definition.Function, definition.Line, site.Line) switch
            {
                ("SHOW_SOURCE", 1122, 1172) => true,
                ("FAVOR_CALC", 8, 409) or ("TRUST_CALC", 8, 263) => writer.ParentId == root,
                _ => false
            };
        }

        if (fence.Site is not { } stop) return false;
        if (step.Phase == HistoryPhase.Dice)
        {
            // DiceReport proves a single complete child run and the parent's
            // final print. The last child flush can precede a blank parent.
            if (shape.CommandRequest is long command &&
                (!bound || _historyAction?.Request != command)) return false;
            if (step.EchoSequence >= 0 && (_answeredSequence != step.EchoSequence || !bound)) return false;
            if (fence.PrintCall is not { } print)
                return shape.CommandRequest is null && id == wait && site.Line is 298 or 299;
            if (stop is not { File: "N01-1015.ir39", Function: "DANMAKU_BATTLE", Line: 299 or 358 } ||
                print.Caller != (stop with { Line = stop.Line - 1 }) ||
                print.Sequence <= fence.After || print.Sequence > fence.Through) return false;
            if (id == wait) return sequence > print.Sequence && site == stop;
            return sequence <= print.Sequence && writer.ParentId == wait &&
                definition is { File: "N01-1015.ir39", Function: "DICE_PRINT", Line: 565 } &&
                site.Line is 590 or 609 or 620 &&
                _noticeLines.GetValueOrDefault(print.Sequence).Call == id;
        }

        if (shape.CommandRequest is not null) return false;
        bool direct = id == wait && site == stop;
        return step.Phase switch
        {
            HistoryPhase.SystemReport or HistoryPhase.StageEntry => direct ||
                id == wait && site is ({ Function: "CHANGE_MONTH", Line: 71 or 80 or 81 } or
                    { Function: "NEWGAME_VERUP", Line: 197 }) ||
                DisplayInvocation(wait)?.ParentId == id && site is { Function: "GOODMORNING", Line: 563 or 579 },
            HistoryPhase.StatusHandoff => direct || id == step.OutputOwner &&
                site is { Function: "EVENTTRAIN", Line: 364 or 365 or 366 },
            HistoryPhase.StatusBulletin => direct || site is { Function: "SEASONAL", Line: 104 } ||
                site is { Function: "AFFAIR_DISCLOSURE" } && DisplayInvocation(wait)?.ParentId == id,
            HistoryPhase.Activity => direct,
            HistoryPhase.Skill => bound &&
                (id == wait && meter is not null ||
                 site is { File: "N01-430.ir39", Function: "QOL_PRINTBAR", Line: 45 } &&
                 _noticeLines.GetValueOrDefault(sequence + 1).Bar is not null),
            // ReviewedStep's original two print sequences precede a question
            // or the morning summary. Neither sequence includes the question.
            HistoryPhase.None => id == wait && site is ({ Function: "NEWGAME_VERUP", Line: 191 or 192 } or
                { Function: "SHOW_CHARISMA", Line: 355 or 356 or 357 }),
            _ => false
        };
    }

    private sealed partial class ScrollView
    {
        private NativePresentationInvocation? InvocationAt(NativeFrame frame) =>
            _owner._displayEvidenceState is { PresentationCall: { } call } state &&
            ReferenceEquals(state.State, frame) && call.LoadEpoch == frame.LoadEpoch
                ? _owner.DisplayInvocation(call.Id) : null;

        private long? Ancestor(NativePresentationInvocation? scope, long? id, NativeSource? definition = null)
        {
            // Locate the command definition once, at the first posted successor.
            // For later waits only the exact live instance can continue it.
            while (scope is not null)
            {
                if (scope.Id == id || definition is not null && scope.Entry == definition) return scope.Id;
                if (scope.ParentId is not { } parent || parent >= scope.Id) break;
                scope = _owner.DisplayInvocation(parent);
            }
            return null;
        }

        private HistoryAction? ResultAction(NativeFrame before, NativeFrame after, out AnswerScope? answer)
        {
            answer = null;
            if (before is not { InputActor.Kind: "player", DecisionId.Length: > 0, TimeoutMs: <= 0, RequestId: >= 0 } ||
                after is { Ended: true } or { Error: not null } ||
                after.Receipt is not { Outcome: "handled", Progress: "next-wait", Value: { } value } receipt ||
                !ReceiptBinds(receipt, before, after) || receipt.IntentId == before.Receipt?.IntentId ||
                after.RequestId <= before.RequestId) return null;

            var action = after.Region?.Action;
            if (value == "" && before.InputType is "EnterKey" or "AnyKey" && before.Choices.IsEmpty)
            {
                // A passive continuation isn't a new player command. It may
                // carry the proven request, but cannot establish one.
                if (_owner._historyAnswer is { Owner: { } root } pending &&
                    Ancestor(_owner._historyInvocation, root) == root) answer = pending;
                // The VM can return from COM before emitting the actual result
                // in its settlement dispatch. A new action or final train wait closes it.
                return _owner._historyAction is { } prior && action is not null &&
                    before.Region?.Action is { FollowingRequestId: null } open &&
                    open.RequestId == prior.Request && action.RequestId == prior.Request &&
                    open.Source == prior.Source && action.Source == prior.Source ? prior : null;
            }

            // The reviewed battle entry can also be a native integer button.
            // Require the same local choice and receipt checks as a typed command.
            bool buttonRoll = before.InputType == "IntButton" &&
                _owner._reviewedDisplayStep is { Phase: HistoryPhase.Dice or HistoryPhase.Battle, EchoSequence: >= 0 } roll &&
                ReferenceEquals(roll.Previous, before) && ReferenceEquals(roll.Frame, after) &&
                _owner._answeredSequence == roll.EchoSequence;
            if (_owner._submittedRevision != before.Revision ||
                (!buttonRoll && before.InputType is not ("IntValue" or "StrValue")) || value.Length == 0 || AtlasMenu(before) ||
                before.Choices.Where(c => c.Value == value).Take(2).ToArray() is not
                    [{ Source: { Line: > 0 } option } chosen] || ReferenceEquals(InventoryEdge(before), chosen) ||
                !ScrollOptionAllowed(before, chosen))
                return null;
            if (before.InputType == "IntValue")
                answer = new(new(before.RequestId, before.Revision, option, value), _owner._historyInvocation?.ParentId);
            // A nested answer may resume a command still on the native stack.
            if (_owner._historyAction is { Invocation: { } commandId } enclosing && action is not null &&
                before.Region?.Action is { FollowingRequestId: null } active &&
                active.RequestId == enclosing.Request && action.RequestId == enclosing.Request &&
                active.Source == enclosing.Source && action.Source == enclosing.Source &&
                Ancestor(_owner._historyInvocation, commandId) == commandId) return enclosing;
            // Bind the consumed live choice to the executed command directly.
            // ScrollOptionAllowed above still rejects a denied region gate.
            if (before.Region is not { Status: "observed" } ||
                option is not { Function: "SHOW_USERCOM", File: "N01-1059.ir39" } ||
                NativeRegion.Resolve(option)?.Revision != HistoryPacket ||
                !int.TryParse(value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int number) || number is < 0 or >= 800 ||
                after.Region is not { Status: "observed" } || action is not { Source.Revision: HistoryPacket } ||
                action.RequestId != before.RequestId || action.Function != "COM" + value ||
                action.Source.Function != action.Function) return null;
            var definition = new NativeSource(action.Source.File, action.Source.Line, action.Source.Function);
            return new(action.RequestId, value, action.Source, Ancestor(InvocationAt(after), null, definition));
        }

        internal void ObserveHistoryTurn()
        {
            if (_owner.ReadingHistory)
            {
                if (_owner._playerHistory && _owner._historyOpened is { } opened &&
                    NextBridge.Latest is { } live && (!SameHistoryBranch(opened, live) ||
                        live.RequestId != opened.RequestId && (live.TimeoutMs > 0 || !live.Choices.IsEmpty)))
                    _owner.CloseHistory();
                return;
            }
            if (_frame is null || !ReferenceEquals(_frame, _owner._shown) ||
                !ReferenceEquals(_frame, _owner._boundScroll) || _owner._scrollThrough != _owner._cursor) return;

            var before = _owner._historyWait;
            if (!ReferenceEquals(before, _frame))
            {
                bool same = SameHistoryBranch(before, _frame);
                if (!same)
                {
                    _owner._historyTurns.Clear();
                    _owner._historyDispatch = null;
                    _owner._paragraphs.Clear();
                    _owner._printedFragments.Clear();
                }
                var invocation = InvocationAt(_frame);
                // An exact, non-consuming repaint is not another input. A retry
                // with a new receipt changes the decision fingerprint.
                if (!(same && invocation is not null && invocation == _owner._historyInvocation &&
                    before!.RequestId == _frame.RequestId && NativeDecision.KeepsChoicePage(before, _frame)))
                {
                    AnswerScope? answer = null;
                    _owner._historyAction = same ? ResultAction(before!, _frame, out answer) : null;
                    _owner._historyAnswer = answer;
                }
                _owner._historyInvocation = invocation;
                _owner._historyWait = _frame;
                // A restored screen precedes its first new state; no pre-load row is its ancestor.
                bool restored = !same && (_frame.LastLoadedSlot is not null ||
                    before is not null && before.SessionId == _frame.SessionId && before.LoadEpoch != _frame.LoadEpoch);
                bool repaint = same && (before!.RequestId == _frame.RequestId ||
                    NativeDecision.KeepsChoicePage(before, _frame));
                _owner._historyIndexed = restored || repaint && _owner._historyIndexed;
                if (!same) _owner._historyThrough = 0;
                if (_owner._historyIndexed) _owner._historyThrough = _owner._scrollThrough;
            }
            if (_owner._historyIndexed || _localWords.Length != 0 || _restoredNotice ||
                _original.Length != 0 && (!Passage.IsVisibleInTree() || Passage.VisibleCharacters >= 0 ||
                    Passage.Text != _original)) return;

            long start = Math.Max(_owner._historyThrough, _owner._scrollStart);
            // A short report may already have yielded its card to the next draw.
            // In that case only its proven output, never hidden story text, is eligible.
            bool reportsOnly = _original.Length == 0 && !_confirm.IsVisibleInTree() && !_interactionPrompt.IsVisibleInTree();
            bool projected = _owner._scrollNotice.Length > 0 && ReferenceEquals(_owner._displayEvidenceState?.State, _frame);
            if (reportsOnly && !projected) return;
            // The screen has already applied remove/trim/clear. Freeze only surviving
            // physical lines of this presentation, never earlier rows in the viewport.
            var lines = new List<long>();
            HashSet<long>? reports = null;
            // Screen wrapping can split a single print. Admit all its physical
            // parts together or none, including when trim removed its head.
            int tail = -1;
            for (var node = _owner._screen.Last; node is not null && node.Value.Sequence > start; node = node.Previous)
            {
                var row = node.Value;
                lines.Add(row.Sequence);
                if (!projected || !_owner.HistoryReportRow(_frame, row))
                {
                    tail = -1;
                    continue;
                }
                var shape = _owner._noticeLines[row.Sequence].Shape!;
                if (shape.IsLineEnd) tail = lines.Count - 1;
                if (!shape.IsLogicalLine || tail < 0) continue;
                for (int i = tail; i < lines.Count; i++) (reports ??= []).Add(lines[i]);
                tail = -1;
            }
            if (reportsOnly)
            {
                if (reports is null) return;
                lines.RemoveAll(seq => !reports.Contains(seq));
            }
            _owner._historyThrough = _owner._scrollThrough;
            _owner._historyIndexed = true;
            if (lines.Count == 0) return;
            lines.Reverse();
            _owner._historyTurns.Add(new(lines.ToArray(), _owner._historyAction,
                _frame is { InputType: "EnterKey" or "AnyKey", Choices.IsEmpty: true } ? _owner._historyInvocation : null,
                _owner._historyAnswer?.Answer,
                _frame.LoadEpoch, _frame.Region?.People.Select(p => (p.Number, p.Name)).ToArray() ?? [], reports));
        }
    }

    private static Section HistoryRole(KojoVoice voice, long root, HistoryTurn turn)
    {
        if (voice.Kind == "narrator") return new(root, voice, "〔旁白〕");
        // Resolve the authored NO against the people of this presentation only.
        // A missing or ambiguous actor does not remove a verified speech span.
        var actors = turn.People.Where(p => p.Number == voice.CharacterNumber).Take(2).ToArray();
        string? name = actors is [var person] ? person.Name?.Trim() : null;
        bool named = name is { Length: > 0 and <= 64 } &&
            !name.Any(c => char.IsControl(c) || c is '〔' or '〕' or '\u2028' or '\u2029' ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);
        return new(root, voice, named ? $"〔{name}〕" : "〔角色发言〕");
    }

    // COMMAND -1 is the generic message path. It supplies no command
    // number: only the consumed request and its exact message definition do.
    private static bool GenericMessage(KojoContext c, HistoryAction action) =>
        c.CommandRequestId == action.Request && c.Source.File == "N01-1221.ir39" &&
        c.Source.Function == "MESSAGE_" + action.Source.Function &&
        c.SelectedBranch is { Event: "COMMAND", Number: -1,
            Dispatcher: { Function: "KOJO_MESSAGE_SEND", Revision: HistoryPacket },
            Destination: { Revision: HistoryPacket } target } branch &&
        branch.DispatcherId >= c.RootId && branch.DispatcherId < c.CallId &&
        target.File == c.Source.File && target.Function == c.Source.Function &&
        target.DefinitionLine == c.Source.DefinitionLine;

    private static bool CommandResult(int number, HistoryTurn turn, NativeEvent entry,
        KojoSource statement, long epoch, KojoContext? part)
    {
        if (turn.Action is not { } action ||
            action.Value != number.ToString(System.Globalization.CultureInfo.InvariantCulture)) return false;
        if (entry.Line?.CommandRequest == action.Request && statement.File == action.Source.File &&
            statement.Function == action.Source.Function) return true;
        if (part is null && entry.Line?.CommandRequest == action.Request &&
            statement.File == "N01-1221.ir39" && statement.Function == "MESSAGE_" + action.Source.Function)
            return true;
        // Use the append-time context when the physical line was flushed later.
        if (part is not null) return part.CommandRequestId == action.Request &&
            (part.SelectedBranch is not { Event: "COMMAND" } branch || branch.Number == number ||
                GenericMessage(part, action));
        return entry.Kojo is { Phase: "display", Boundary: "append", RootId: > 0, CallId: > 0 } trace &&
            trace.Epoch == epoch && trace.Source == statement && trace.CommandRequestId == action.Request &&
            (trace.Event != "COMMAND" || trace.EventNumber == number);
    }

    // An unannotated span may carry a verified reading role but never a
    // speaker. Resolve an early append against its presentation's receipt,
    // not whichever command happens to be active when opening the archive.
    private static bool ReadingSpan(KojoContext c, HistoryTurn turn, NativeEvent entry, CommandDispatch? dispatch)
    {
        if (c.Voice == KojoVoice.Interlude) return true;
        if (c.Voice == KojoVoice.Command)
        {
            if (turn.Action is not { } action || action.Request != c.CommandRequestId) return false;
            if (c.Source.File == "N01-1221.ir39" && c.Source.Function == "MESSAGE_" + action.Source.Function)
                return GenericMessage(c, action) || c.SelectedBranch is not { Event: "COMMAND" } selected ||
                    selected.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture) == action.Value;
            // An author reply can outlive the dispatcher's stack frame. Bind
            // it to the completed message and the current actual waiting call,
            // never to an inherited target, a name or an adjacent append.
            if (c.SelectedBranch is null)
                return dispatch is not null && ReferenceEquals(dispatch.Action, action) &&
                    c.RootId == dispatch.Root && c.CallId > dispatch.Call && c.Author == dispatch.Author &&
                    turn.Wait is { ParentId: { } parent, Entry: { } definition } wait &&
                    parent > 0 && parent < wait.Id && entry.PresentationCall?.Id == wait.Id &&
                    definition == new NativeSource(c.Source.File, c.Source.DefinitionLine, c.Source.Function) &&
                    entry.Source == new NativeSource(c.Source.File, c.Source.Line, c.Source.Function);
            if (c.SelectedBranch is not { Event: "COMMAND", Number: { } number } ||
                number.ToString(System.Globalization.CultureInfo.InvariantCulture) != action.Value) return false;
        }
        else if (c.Voice != KojoVoice.Encounter || c.SelectedBranch?.Event != "ENCOUNTER") return false;
        return c.SelectedBranch is { Dispatcher: { Function: "KOJO_MESSAGE_SEND", Revision: HistoryPacket },
                Destination: { Revision: HistoryPacket } destination } branch &&
            c.Author is { Resolver.Revision: HistoryPacket, Result: not null } author &&
            branch.DispatcherId > 0 && branch.DispatcherId < author.CallId && author.CallId < c.CallId &&
            destination.File == c.Source.File && destination.Function == c.Source.Function &&
            destination.DefinitionLine == c.Source.DefinitionLine;
    }

    // Keep only positively located slices. A menu, unknown neighbour, or a
    // different speaker cannot inherit a previous slice's attribution.
    private static (List<Paragraph>, CommandDispatch?) ReadParagraphs(PresentationJournal journal,
        long epoch, HistoryTurn[] turns, CommandDispatch? dispatch)
    {
        var result = new List<Paragraph>();
        foreach (var turn in turns)
        {
            if (!ReferenceEquals(turn.Action, dispatch?.Action)) dispatch = null;
            CommandDispatch? pending = null;
            var body = new StringBuilder();
            var identity = new StringBuilder();
            Section? role = null;
            long first = 0;
            bool open = false;
            int committed = result.Count;
            void DiscardPartial()
            {
                pending = null;
                result.RemoveRange(committed, result.Count - committed);
                body.Clear();
                identity.Clear();
                role = null;
            }
            void Flush()
            {
                if (body.Length > 0 && ScrollText(body.ToString()) is { Length: > 0 } text)
                    result.Add(new(first, text, identity.Length == 0 ? null : identity.ToString(), role));
                body.Clear();
                identity.Clear();
                role = null;
            }
            void Add(NativeEvent entry, Section? speaker, KojoSpan? span)
            {
                if (speaker != role) Flush();
                if (body.Length == 0) first = entry.Sequence;
                role = speaker;
                if (span is null) body.Append(entry.Text);
                else
                {
                    body.Append(entry.Text, span.Start, span.Length);
                    var c = span.Context;
                    if (turn.Action is { } action && GenericMessage(c, action) &&
                        c.Author is { Resolver.Revision: HistoryPacket, Result: not null } author &&
                        c.SelectedBranch!.DispatcherId < author.CallId && author.CallId < c.CallId)
                        pending = new(action, c.RootId, c.CallId, author);
                    identity.Append($"{c.RootId}/{c.CallId}/{c.FragmentId}/{span.OriginOffset}/{span.Length};");
                }
            }

            NativeEvent? subject = null;
            void ReadLine(NativeEvent entry)
            {
                var previous = subject;
                subject = null;
                if (entry.Kind != "append" || entry.Line is not { PlainText: true } line ||
                    entry.Source is not { File.Length: > 0, Line: > 0, Function.Length: > 0 } source ||
                    entry.MenuBreaks is not null || MapOutput(source.Function) ||
                    entry.PresentationCall is { } call && call.LoadEpoch != turn.Load)
                { Flush(); return; }

                // Generic source-bound commands have no N01 annotation packet.
                // The collector proved the source and consumed player request;
                // keep the actual plain text, without inventing a speaker.
                if (turn.GenericCommand && turn.Reports?.Contains(entry.Sequence) == true &&
                    turn.Action is { } generic && line.CommandRequest == generic.Request &&
                    source.Function == generic.Source.Function)
                { Add(entry, null, null); return; }

                if (entry.KojoSpans is { IsDefaultOrEmpty: false } spans)
                {
                    int end = 0;
                    int lead = -1;
                    for (int index = 0; index < spans.Length; ++index)
                    {
                        var span = spans[index];
                        if (span.Start < end || span.Length <= 0 || span.Length > entry.Text.Length - span.Start ||
                            span.OriginOffset < 0 || char.IsLowSurrogate(entry.Text[span.Start]) ||
                            char.IsHighSurrogate(entry.Text[span.Start + span.Length - 1])) { Flush(); return; }
                        if (span.Start != end) { Flush(); lead = -1; }
                        end = span.Start + span.Length;
                        if (span.Context is not { RootId: > 0, CallId: > 0, FragmentId: > 0,
                            Source: { Revision: HistoryPacket, DefinitionLine: > 0, Line: > 0 } } c || c.Epoch != epoch)
                        { Flush(); lead = -1; continue; }
                        // Commit an unbroken prefix only with the reviewed end
                        // of this exact print buffer and invocation. A neighbour
                        // or the same function in another call cannot supply it.
                        if (lead >= 0 && (spans[lead].Context.CallId != c.CallId ||
                            spans[lead].Context.RootId != c.RootId)) lead = -1;
                        if (c.Disposition == "unknown" && c.Voice == KojoVoice.InterludeLead)
                        {
                            if (lead < 0) lead = index;
                            continue;
                        }
                        if (lead >= 0)
                        {
                            if (c.Disposition == "unknown" && c.Voice == KojoVoice.Interlude)
                                for (int j = lead; j < index; ++j) Add(entry, null, spans[j]);
                            else Flush();
                            lead = -1;
                        }
                        if (c.Disposition != "original")
                        {
                            if (c.Disposition == "unknown" && ReadingSpan(c, turn, entry, dispatch)) Add(entry, null, span);
                            else Flush();
                        }
                        else if (IsReviewedVoice(c.Voice))
                            Add(entry, HistoryRole(c.Voice, c.RootId, turn), span);
                        else if (c.Answer is { Request: not null } answer && answer == turn.Answer ||
                            c.ResultCommand is int command && CommandResult(command, turn, entry, c.Source, epoch, c))
                            Add(entry, null, span);
                        else Flush();
                    }
                    // StatusBulletin has already proved closure by the actual
                    // arrival WAIT or the following interlude, even across rows.
                    if (lead == 0 && end == entry.Text.Length && turn.Wait is not null &&
                        turn.Reports?.Contains(entry.Sequence) == true)
                        foreach (var part in spans) Add(entry, null, part);
                    if (end != entry.Text.Length) Flush();
                    return;
                }

                if (turn.Reports?.Contains(entry.Sequence) == true && entry.Kojo is null &&
                    line.Reviewed is null && (line.CommandRequest is null || line.CommandRequest == turn.Action?.Request))
                {
                    // A name alone is not an event. Keep it in the same paragraph
                    // as its first surviving change, never across an intervening row.
                    if (source is { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 981 })
                    {
                        if (line.IsLogicalLine && line.IsLineEnd) subject = entry;
                        return;
                    }
                    if (line.IsLogicalLine && source.Line == 986 && previous is
                        { Source: { } title, Line: { } head, PresentationCall: { } printed } &&
                        source == (title with { Line = 986 }) && head.LineNo + 1 == line.LineNo &&
                        printed.Id == entry.PresentationCall?.Id)
                    {
                        Add(previous, null, null);
                        body.Append('\n');
                    }
                    // Reuse the same typed skill caption as the live report.
                    if (entry.PresentationCall?.SkillBar is { } meter)
                        Add(entry with { Text = meter.Caption }, null, null);
                    else Add(entry, null, null);
                    return;
                }

                // A complete audited print can exist outside a KOJO dispatch.
                if (line.Reviewed is not { Statement: { Revision: HistoryPacket, DefinitionLine: > 0 } statement } reviewed ||
                    statement.File != source.File || statement.Function != source.Function || statement.Line != source.Line)
                { Flush(); return; }
                if (reviewed.ResultCommand is int number)
                {
                    if (CommandResult(number, turn, entry, statement, epoch, null)) Add(entry, null, null);
                    else Flush();
                }
                else Add(entry, HistoryRole(new("narrator", null, "reviewed-exact-source-statement"),
                    entry.PresentationCall?.Id ?? 0, turn), null);
            }

            int i = 0;
            while (i < turn.Lines.Length)
            {
                long start = turn.Lines[i] - 1;
                int take = (int)Math.Min(HistoryPageSize, turn.Lines[^1] - start);
                var page = journal.ReadPage(start, take);
                if (page.Count != take) throw new InvalidDataException();
                foreach (var entry in page)
                {
                    if (entry.Sequence != turn.Lines[i]) continue;
                    ++i;
                    if (entry.Line is not { } line) { open = false; DiscardPartial(); continue; }
                    if (line.IsLogicalLine) { DiscardPartial(); open = true; }
                    if (!open) continue;
                    ReadLine(entry);
                    if (line.IsLineEnd)
                    {
                        Flush();
                        open = false;
                        if (result.Count > committed && pending is not null) dispatch = pending;
                        committed = result.Count;
                    }
                }
            }
            DiscardPartial();
        }
        return (result, dispatch);
    }

    private void ShowParagraphs(int first, bool prepend)
    {
        var bar = _historyText.GetVScrollBar();
        double top = bar.Value;
        double height = _historyText.GetContentHeight();
        _historyOffset = first;
        _historyPrevious.Disabled = first == 0;
        _historyPrevious.TooltipText = first == 0 ? "已到最早记录" : $"再读取 {Math.Min(first, DrawerHistoryRows)} 段";
        _historyText.Text = _paragraphs.Count == 0 ? "还没有可回顾的内容" :
            string.Join("\n\n", _paragraphs.Skip(first).Select((p, i) =>
                p.Role is { } role && (i == 0 || _paragraphs[first + i - 1].Role != role)
                    ? role.Heading + "\n" + p.Text : p.Text));
        double added = _historyText.GetContentHeight() - height;
        if (prepend) bar.Value = top + added;
        else _historyText.ScrollToLine(Math.Max(0, _historyText.GetLineCount() - 1));
        if (_historyPrevious.Disabled && _historyPrevious.HasFocus()) _historyText.GrabFocus();
    }

    private void EarlierParagraphs()
    {
        if (_historyLoading || _historyOffset <= 0 || !_playerHistory || !ReadingHistory || !_historyText.Visible ||
            _historyText.GetSelectedText().Length != 0) return;
        _historyLoading = true;
        try { ShowParagraphs(PlayerHistoryPaging.Start((int)_historyOffset, DrawerHistoryRows), true); }
        finally { _historyLoading = false; }
    }

    private async Task ReadPlayerHistoryAsync(long request, long? bookmark)
    {
        _historyLocation.Text = "回顾仅收录已完成的剧情片段。";
        _historyLocation.TooltipText = "";
        _historyPrevious.Disabled = _historyNext.Disabled = _historyLatest.Disabled = true;
        _historyText.Text = "还没有可回顾的内容";
        if (NextBridge.Journal is not { } journal || _historyOpened is not { } branch ||
            journal.SessionId != branch.SessionId || !SameHistoryBranch(branch, _historyWait) ||
            !SameHistoryBranch(branch, NextBridge.Latest)) return;
        var turns = _historyTurns.ToArray();
        if (turns.Length != 0)
        {
            _historyText.Text = "正在读取记录…";
            var prior = _historyDispatch;
            var (rows, dispatch) = await Task.Run(() => ReadParagraphs(journal, branch.ContentEpoch, turns, prior));
            if (request != _historyRequest || !IsInsideTree() || !ReadingHistory) return;
            if (!ReferenceEquals(journal, NextBridge.Journal) || !SameHistoryBranch(branch, NextBridge.Latest) ||
                !SameHistoryBranch(branch, _historyWait))
            {
                CloseHistory();
                return;
            }
            foreach (var row in rows)
            {
                // Repainting a known range replaces it. Independent equal words keep both positions.
                if (row.Original is { } key && !_printedFragments.TryAdd(key, _paragraphs.Count))
                    _paragraphs[_printedFragments[key]] = row;
                else _paragraphs.Add(row);
            }
            _historyDispatch = dispatch;
            _historyTurns.RemoveRange(0, turns.Length);
        }
        int anchor = bookmark is { } offset ? _paragraphs.FindIndex(p => p.Sequence > offset) : -1;
        ShowParagraphs(PlayerHistoryPaging.Start(_paragraphs.Count, DrawerHistoryRows, anchor), false);
        BindPlayerBacklog();
    }

    private async Task RenderHistoryAsync(bool latest = false, long? firstOverride = null, int? originOverride = null)
    {
        long request = ++_historyRequest;
        _historyLoading = true;
        _backlog.Reset();
        _historyViews = null;
        if (_playerHistory)
        {
            try
            {
                await ReadPlayerHistoryAsync(request, firstOverride);
                if (request == _historyRequest && IsInsideTree()) BindCurrentReading();
            }
            catch (Exception)
            {
                if (request != _historyRequest || !IsInsideTree()) return;
                if (SameHistoryBranch(_historyOpened, NextBridge.Latest))
                {
                    ShowParagraphs(PlayerHistoryPaging.Start(_paragraphs.Count, DrawerHistoryRows), false);
                    BindPlayerBacklog();
                }
                _historyLocation.Text = "回顾暂时无法读取 · 返回游戏";
            }
            finally { if (request == _historyRequest) _historyLoading = false; }
            return;
        }
        var live = NextBridge.Journal;
        bool available = _historySessions.Selected >= 0;
        _historyText.Text = available ? "正在读取记录…" : "尚无记录。";
        if (!available)
        {
            _historyLocation.Text = "尚无记录";
            _historyLocation.TooltipText = "";
            _historyLoading = false;
            UpdateHistoryNavigation(0, 0);
            return;
        }
        string path = _historyPaths[_historySessions.Selected];
        long first = firstOverride ?? _historyOffset;
        int origin = originOverride ?? _historyPageOrigin;
        bool showPreview = _showHistoryPerformancePreview;
        bool scrollHistory = _scroll is not null;
        long presented = live?.Path != path ? long.MaxValue : ReferenceEquals(live, _stream) ? _cursor : 0;
        try
        {
            var result = await Task.Run(() =>
            {
                using var archive = live?.Path == path ? null : PresentationJournal.OpenReadOnly(path);
                var journal = archive ?? live!;
                long count = journal.Count;
                long lastPage = count == 0 ? 0 : (count - 1) / HistoryPageSize * HistoryPageSize;
                bool ordinaryLatest = latest || first >= count;
                long offset = ordinaryLatest ? lastPage : Math.Max(0, first);
                int pageOrigin = ordinaryLatest ? 0 : origin;
                var page = journal.ReadPage(offset, HistoryPageLength(offset, pageOrigin))
                    .Take((int)Math.Min(HistoryPageSize, count - offset)).ToArray();
                // The reading view shows what was printed, including text later
                // removed. It is not a replay of the final on-screen state.
                string narrative = HistoryPageText(page, scrollHistory, false, false);
                string preview = showPreview ? HistoryPageText(page, scrollHistory, false, true) : narrative;
                string trace = HistoryPageText(page, scrollHistory, true, false);
                return (Offset: offset, Origin: pageOrigin, Count: count, Length: page.Length,
                    Narrative: narrative, Trace: trace, Preview: preview);
            });
            if (request != _historyRequest || !IsInsideTree()) return;
            _historyOffset = result.Offset;
            _historyPageOrigin = result.Origin;
            UpdateHistoryNavigation(result.Offset, result.Count);
            _historyLocation.Text = result.Length == 0 ? "尚无记录" :
                $"记录 {result.Offset + 1}–{result.Offset + result.Length} / 共 {result.Count} 条";
            _historyLocation.TooltipText = path;
            _historyViews = (
                string.IsNullOrWhiteSpace(result.Narrative)
                    ? "本页没有正文，可翻页或查看技术记录。" : result.Narrative,
                result.Length == 0 ? "尚无记录。" : result.Trace,
                string.IsNullOrWhiteSpace(result.Preview) ? "本页没有正文，可翻页或查看技术记录。" : result.Preview,
                Math.Min(result.Count, presented));
            ApplyHistoryView();
        }
        catch (Exception error)
        {
            if (request == _historyRequest && IsInsideTree())
            {
                UpdateHistoryNavigation(0, 0);
                _historyLocation.Text = "无法读取记录";
                _historyLocation.TooltipText = path;
                _historyText.Text = "无法读取记录：" + error.Message;
            }
        }
        finally
        {
            if (request == _historyRequest) _historyLoading = false;
        }
    }
}
