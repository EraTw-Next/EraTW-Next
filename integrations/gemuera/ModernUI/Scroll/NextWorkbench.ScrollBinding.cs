#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private ScrollView? _scroll;
    private NativeFrame? _boundScroll, _scrollWait;
    private long _scrollThrough, _scrollStart, _scrollNoticeStart;
    private string _scrollText = "", _scrollNotice = "";

    // Only authored speech and interaction sources belong on the dialogue paper.
    // Unknown material remains available in the current information window.
    private static bool StorySource(string? source) => source is not null &&
        (source.StartsWith("M_KOJO_", StringComparison.OrdinalIgnoreCase) ||
         source.StartsWith("KOJO_", StringComparison.OrdinalIgnoreCase) ||
         source.StartsWith("EVENTCOM", StringComparison.OrdinalIgnoreCase) ||
         source.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && source.Length > 3 &&
         source[3..].All(char.IsAsciiDigit) && source != "COM400");

    private static bool MapOutput(string? source) => source is "GETMAP" or "DRAW_MAP" or "DRAW_COLOREDMAP";
    private ScreenLine? _scrollLine;
    private readonly HashSet<int> _shopTools = [];
    private readonly Dictionary<int, string> _shopTitles = [];
    private string? _shopWeekday;
    private (NativeEvent Entry, bool StartChoice)? _askEcho;
    private long _answeredSequence = -1;
    private int _askParagraph;
    private NativeFrame? _characterPrompt;
    private string _characterQuestion = "";

    // The current KOJO wait, not a remembered actor, last resolver or visible
    // portrait. The trace must bind this instruction and active interaction.
    private static bool CharacterPrompt(NativeEvent entry, NativeFrame frame)
    {
        if (entry.Kojo is not { Phase: "wait", Target: >= 0, Source.Revision: not null } call ||
            call.Epoch != frame.ContentEpoch || call.Boundary != frame.InputType ||
            NativeRegion.Resolve(new(frame.SourceFile, frame.SourceLine, frame.FunctionName)) is not { } at ||
            at.File != call.Source.File || at.Line != call.Source.Line || at.Function != call.Source.Function ||
            at.Revision != call.Source.Revision || NativeStatus.ReadNumber(frame, "master") is not long master ||
            call.Target == master) return false;
        return call is { Event.Length: > 0, Author: { } author } && author.Resolver.Revision == at.Revision ||
            frame.Region?.Action is { Function: "COM300", FollowingRequestId: null } talk &&
            call.CommandRequestId == talk.RequestId;
    }

    private async Task<bool> BuildScrollViewAsync()
    {
        _fixedCanvasPreview = true;
        // Window signals need a live parent. Keep the hidden view out of
        // input and preferences until every required control is ready.
        var view = new ScrollView { Name = "ScrollView", Visible = false };
        _modernSlots.Play.AddChild(view);
        MoveChild(_historyWindow, -1);
        if (!await view.BuildAsync(this, _mediaRoot)) return false;
        _scroll = view;
        ApplyModernCanvas();
        return true;
    }

    private bool MountedScroll(NativeFrame f) => _scroll != null;

    // Only the display copy loses missing-sprite placeholders. Values, receipts,
    // the native screen and the ordered history retain the exact strings.
    private static string ScrollText(string text)
    {
        int start = 0;
        while ((start = text.IndexOf("<img ", start, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = text.IndexOf('>', start);
            if (end < 0) return text[..start].Trim();
            text = text.Remove(start, end - start + 1);
        }
        return text.Trim();
    }

    private NativeEvent? _displayEvidenceState, _pauseOrigin;
    private NativeDisplayContinuation.Step? _reviewedDisplayStep;
    // Retain provenance only for the projected interval. The native screen
    // remains authoritative for remove/trim/clear and the order of surviving rows.
    private readonly Dictionary<long, (long? Call, NativeLineShape? Shape, NativeSource? Site, NativeSkillBar? Bar)> _noticeLines = new();
    private readonly List<(int Paragraph, NativeSkillBar Bar)> _pageBars = [];
    private long? _noticeRoot, _waitExecution, _firstNoticeExecution, _promptOwner;
    private long _noticeFirst;
    private bool _noticeOwned;
    private readonly Dictionary<long, NativePresentationInvocation> _displayInvocations = new();
    // Cursor delivery is ordered, even across UI ticks. Keep only the current
    // interval; a render budget or a disk page is never a semantic boundary.
    private readonly List<NativeEvent> _displayInterval = [];
    private readonly HashSet<long> _roleRows = [];
    private Guid _displayEvidenceSession;
    private long _displayEvidenceLoad = -1;
    private bool _noticeSystemPage, _returnsWithOutput, _hasRoleReading;

    private NativePresentationInvocation? DisplayInvocation(long id) => _displayInvocations.GetValueOrDefault(id);

    // Display scope only. Sibling helpers can return to the same actual
    // caller. Equal names, missing declarations or a new invocation do not join.
    private long? SharedNoticeScope(long first, long second)
    {
        while (DisplayInvocation(first) is { Entry: { } site } call &&
            NativeRegion.Resolve(site) is not null)
        {
            if (NativeDisplayContinuation.InScope(second, first, DisplayInvocation)) return first;
            if (call.ParentId is not long parent || parent >= first) break;
            first = parent;
        }
        return null;
    }

    private void ObserveDisplayEvidence(NativeEvent entry)
    {
        if (entry.SessionId != _displayEvidenceSession || entry.Kind == "begin" ||
            entry.PresentationCall is { } epoch && epoch.LoadEpoch != _displayEvidenceLoad)
        {
            _displayEvidenceSession = entry.SessionId;
            _displayEvidenceLoad = entry.PresentationCall?.LoadEpoch ?? -1;
            _displayInvocations.Clear();
            _displayInterval.Clear();
            _roleRows.Clear();
            _displayEvidenceState = _pauseOrigin = null;
            _reviewedDisplayStep = null;
            _noticeLines.Clear();
        }
        if (entry.PresentationCall?.NewInvocations is { } scopes)
        {
            // Only declaration metadata. An evicted ancestor makes a future
            // review incomplete, never grants permission or rereads history.
            if (_displayInvocations.Count >= 4096) _displayInvocations.Clear();
            foreach (var scope in scopes) _displayInvocations[scope.Id] = scope;
        }
        if (entry.Kind == "append")
        {
            long? owner = entry.PresentationCall is { } call &&
                entry.Source is { Line: > 0 } source && DisplayInvocation(call.Id)?.Entry is { } origin &&
                origin.File == source.File && origin.Function == source.Function ? call.Id : null;
            if (entry.Sequence > _scrollNoticeStart)
            {
                // Dispatcher selection alone is not a speaker. A reviewed
                // generic COMMAND can carry the same metadata as an EVENT.
                if (entry.KojoSpans is { IsDefaultOrEmpty: false } fragments &&
                    fragments.Any(s => s.Length > 0 && s.Context.Source.Revision is not null &&
                        (s.Context.Voice.Kind == "character" ||
                         s.Context is { SelectedBranch.Event: "EVENT", Author: not null })))
                    _roleRows.Add(entry.Sequence);
                // The title belongs to the nested printer. The next line is flushed
                // by that very same SOURCE_CHECK invocation after both returns.
                var bar = entry.PresentationCall?.SkillBar is { } skill && owner is long id &&
                    entry.Source is { File: "N01-1190.ir39", Function: "SOURCE_CHECK", Line: 655 } &&
                    _noticeLines.GetValueOrDefault(entry.Sequence - 1) is { Call: long title,
                        Site: { File: "N01-430.ir39", Function: "QOL_PRINTBAR", Line: 45 } } &&
                    DisplayInvocation(title) is { ParentId: long parent, Entry.Line: 38 } &&
                    DisplayInvocation(parent) is { ParentId: long sourceId,
                        Entry: { File: "N01-430.ir39", Function: "QOL_SKILLPROGRESSBAR", Line: 11 } } &&
                    sourceId == id ? skill : null;
                _noticeLines[entry.Sequence] = (owner, entry.Line, entry.Source, bar);
            }
        }
        if (entry.State is { RequestId: >= 0 })
        {
            _reviewedDisplayStep = _displayEvidenceState is { } prior
                ? NativeDisplayContinuation.ReviewedStep(prior, entry, _displayInterval, DisplayInvocation,
                    _pauseOrigin, _reviewedDisplayStep) : null;
            // Keep the original INPUT echo for MatchesAskEcho. The reviewed
            // answer still has to match the actual locally queued button.
            if (_reviewedDisplayStep is { Phase: NativeDisplayContinuation.Report.Battle, EchoSequence: >= 0 } battle &&
                ReferenceEquals(_scrollWait, battle.Previous) && _displayInterval.Count > 0 &&
                _displayInterval[0].Sequence == battle.EchoSequence)
                _askEcho = (_displayInterval[0], false);
            _pauseOrigin = NativeDisplayContinuation.TimedTransition(entry) ? _displayEvidenceState : null;
            _displayEvidenceState = entry;
            _displayInterval.Clear();
        }
        else if (_displayEvidenceState is not null) _displayInterval.Add(entry);
    }

    private void ObserveScrollPrint(NativeEvent entry)
    {
        if (_scroll is null) return;
        ObserveDisplayEvidence(entry);
        if (entry.Kind is "begin" or "clear")
        {
            _noticeLines.Clear();
            _roleRows.Clear();
            _pageBars.Clear();
            _askEcho = null;
            _answeredSequence = -1;
            _scrollWait = null; _scrollLine = null; _scrollText = _scrollNotice = "";
            _scrollStart = _scrollThrough = _scrollNoticeStart = entry.Sequence;
        }
        // doInputToEmueraProgram prints the submitted text before executing
        // the successor. Its first plain append can lack a script location.
        // Only the matching local receipt below can hide that single sequence.
        if (entry.Kind == "append" && entry.Sequence == _scrollThrough + 1 &&
            _scrollWait is { InputType: "IntValue" or "StrValue" or "IntButton" or "StrButton" } wait &&
            entry.SessionId == wait.SessionId && entry.MenuBreaks is not { IsDefaultOrEmpty: false } &&
            entry.KojoSpans is not { IsDefaultOrEmpty: false } && entry.Line?.Reviewed is null &&
            (entry.Source is { File.Length: > 0, Line: > 0 } site &&
                site == new NativeSource(wait.SourceFile, wait.SourceLine, wait.FunctionName) ||
             entry.Source is (null or { File: "", Line: <= 0 }) && entry.PresentationCall is null &&
                entry.Line is { PlainText: true } && entry.Text.Length > 0 && entry.Text.All(char.IsAsciiDigit)))
        {
            // The final setup answer can enter EVENTFIRST before the receipt's
            // successor is published. Prove the echo on the old invocation now.
            bool start = entry.Source is { File: "N01-379.ir39", Function: "ASK_CHOICES", Line: 80 } &&
                entry.Text.Trim() == "100";
            if (!start || wait.InputType == "IntValue" && entry.Line is { PlainText: true } &&
                _displayEvidenceState is { State: { } shown, PresentationCall: { } prior } &&
                ReferenceEquals(wait, shown) && entry.PresentationCall is { } output &&
                prior.Id == output.Id && prior.LoadEpoch == wait.LoadEpoch && output.LoadEpoch == wait.LoadEpoch &&
                wait.Choices.Count(c => c.Value == "100") == 1 &&
                NativeRegion.Resolve(entry.Source)?.Revision ==
                    "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f")
                _askEcho = (entry, start);
        }
        if (entry.State is not { RequestId: >= 0 } frame || !MountedScroll(frame)) return;
        long echo = _askEcho is { Entry: var printed, StartChoice: var startChoice } && _scrollWait is { } before &&
            printed.Sequence == _scrollThrough + 1 && _scroll.MatchesAskEcho(before, frame, printed.Text, startChoice)
            ? printed.Sequence : -1;
        _askEcho = null;
        bool same = (NativeDecision.KeepsTextDraft(_scrollWait, frame) || NativeDecision.KeepsChoicePage(_scrollWait, frame)) &&
            _scrollWait?.ContentEpoch == frame.ContentEpoch;
        if (!same) _scrollStart = _scrollThrough;
        if (!same || echo >= 0) _answeredSequence = echo;
        bool question = ScrollView.IsNativeConfirmation(frame);
        _characterPrompt = (question || frame is { TrialScrollInput: true, Choices.IsEmpty: true,
            InputType: "IntValue" or "StrValue" or "AnyValue" } && !AtlasMenu(frame)) &&
            CharacterPrompt(entry, frame) ? frame : null;
        if (question || frame.InputType is "EnterKey" or "AnyKey" or "Void")
        {
            if (!same || _scrollWait?.RequestId != frame.RequestId) _scrollNoticeStart = _scrollThrough;
        }
        else _scrollNoticeStart = _scrollStart;
        foreach (long sequence in _noticeLines.Keys.Where(id => id <= _scrollNoticeStart).ToArray())
            _noticeLines.Remove(sequence);
        _roleRows.RemoveWhere(id => id <= _scrollNoticeStart);
        // Known helpers can be anchored directly in the caller. Other prompts
        // use their own verified invocation or an already open ancestor.
        bool helper = question && frame.FunctionName is "ASK_M" or "ASK_YN" or "ASK_CHOICES";
        var rootId = NativeDisplayContinuation.NoticeRoot(entry, helper, DisplayInvocation);
        // Missing provenance does not remove a real answer. It only prevents
        // attaching this question to another notification's transcript.
        if (question && frame.Choices.Any(c => c.Source is not { File.Length: > 0, Function.Length: > 0, Line: > 0 } ||
            NativeRegion.Resolve(c.Source) is null)) rootId = null;
        _noticeRoot = rootId;
        // Keep the actual prompt caller distinct from the possibly wider
        // common ancestor used for rendering the surviving system rows.
        _promptOwner = rootId;
        var priorExecution = _waitExecution;
        _waitExecution = NativeDisplayContinuation.ExecutionRoot(rootId, DisplayInvocation);
        _firstNoticeExecution = null;
        _returnsWithOutput = !question && priorExecution.HasValue && _waitExecution.HasValue &&
            priorExecution != _waitExecution;
        bool returned = false;
        _noticeOwned = rootId.HasValue;
        _noticeSystemPage = !question;
        _hasRoleReading = false;
        _noticeFirst = entry.Sequence;
        _scrollThrough = entry.Sequence;
        _scrollWait = frame;
        _scrollLine = null;
        bool atlas = AtlasMenu(frame);
        bool inventory = ScrollView.InventoryPage(frame);
        bool shop = ScrollView.ShopMenu(frame);
        _shopTools.Clear();
        _shopTitles.Clear();
        _shopWeekday = null;
        long? shopCall = null;
        long toolsAfter = 0;
        if (shop)
        {
            // The built-in wait has no active call. Recover the last surviving
            // section heading and its actual invocation from this screen only.
            for (var node = _screen.Last; node is not null && node.Value.Sequence > _scrollStart; node = node.Previous)
            {
                if (_noticeLines.GetValueOrDefault(node.Value.Sequence) is not { Call: long id,
                    Site: { File: "N01-415.ir39", Function: "SHOW_SHOP", Line: 62 or 115 } heading } ||
                    DisplayInvocation(id)?.Entry is not { File: "N01-415.ir39", Function: "SHOW_SHOP", Line: 8 }) continue;
                shopCall = id;
                if (heading.Line == 115) toolsAfter = node.Value.Sequence;
                break;
            }
        }
        NativeChoice[] mapControls = atlas ? frame.Choices.Where(c => HomeChoice(frame, c) ||
            TravelRow(frame, c) is not null || frame.FunctionName == "SKIP_MOVE" &&
            c.Source is { } source && source.Function == frame.FunctionName && source.File == frame.SourceFile).ToArray() : [];
        // Only strip a complete row of displayed controls. A matching prefix may
        // also introduce a refusal or a description printed by the same script.
        bool MenuCopy(string text)
        {
            if (text.All(ch => char.IsWhiteSpace(ch) || "─━═=-".Contains(ch))) return true;
            if (text.All(char.IsAsciiDigit) && mapControls.Any(c => c.Value == text)) return true;
            while (text.Length > 0)
            {
                string? prefix = null;
                foreach (var choice in mapControls)
                {
                    string label = choice.Label.Trim();
                    if (label.Length > (prefix?.Length ?? 0) && text.StartsWith(label, StringComparison.Ordinal))
                        prefix = label;
                }
                if (prefix is null) return false;
                text = text[prefix.Length..].TrimStart();
            }
            return true;
        }
        var lines = new System.Collections.Generic.List<string>();
        var notices = new List<(string Text, NativeLineShape? Shape, NativeSkillBar? Bar)>();
        var characterQuestion = new List<string>();
        // Button origin is the declaration, not the later line that flushes a row.
        // Match an entire run of current choices in order, including mixed padding.
        bool ShopControls(string raw, int flush, bool tools)
        {
            for (int start = 0; start < frame.Choices.Length; start++)
            {
                var rest = raw.AsSpan().Trim();
                for (int i = start; i < frame.Choices.Length; i++)
                {
                    var choice = frame.Choices[i];
                    if (choice.Source is not { File: "N01-415.ir39", Function: "SHOW_SHOP", Line: > 8 } source ||
                        source.Line > flush || tools != (source.Line > 115)) break;
                    var label = choice.Label.AsSpan().Trim();
                    if (label.IsEmpty || !rest.StartsWith(label, StringComparison.Ordinal)) break;
                    rest = rest[label.Length..].TrimStart();
                    if (!rest.IsEmpty)
                    {
                        if (rest[0] is '│' or '┃' or '|' or '｜') rest = rest[1..].TrimStart();
                        continue;
                    }
                    if (tools)
                        for (int index = start; index <= i; index++) _shopTools.Add(index);
                    return true;
                }
            }
            return false;
        }

        // Bind the complete mixed row to one printed button. The instruction that
        // flushes the row is distinct from the one that declared its live choice.
        bool ShopDetail(string text, NativeSource site, long id, long menu)
        {
            bool kojo = site is { File: "N01-1246.ir39", Function: "SHOWKOJOSHOPBUTTON", Line: 1402 } &&
                NativeDisplayContinuation.InScope(id, menu, DisplayInvocation);
            if (!kojo && (id != menu || site.Line is not (52 or 55))) return false;
            var declaration = site with { Line = kojo ? 1387 : site.Line == 52 ? 47 : 54 };
            var indices = Enumerable.Range(0, frame.Choices.Length)
                .Where(i => frame.Choices[i].Source == declaration).Take(2).ToArray();
            if (indices is not [var index]) return false;
            var choice = frame.Choices[index];
            string label = choice.Label.Trim();
            if (kojo)
            {
                if (choice.Value != "797" || label.Length <= 2 || label[0] != '【' || label[^1] != '】' ||
                    text != "【口上菜单】【＜】" + label + "【＞】") return false;
                return _shopTitles.TryAdd(index, "口上菜单 · " + label[1..^1]);
            }

            if (label != (site.Line == 52 ? "[自宅位置]" : "[起床時間]") ||
                !text.StartsWith(label, StringComparison.Ordinal)) return false;
            string rest = text[label.Length..].TrimStart();
            if (rest.Length == 0 || rest[0] is not ('：' or ':')) return false;
            string value = rest[1..].Trim();
            return value.Length > 0 && value.IndexOfAny(['[', '【', '\r', '\n']) < 0 &&
                _shopTitles.TryAdd(index, (site.Line == 52 ? "自宅位置 · " : "起床时间 · ") + value);
        }

        bool ShopText(ScreenLine line) => line.Voice is null && !_screenRoles.ContainsKey(line.Sequence) &&
            !_roleRows.Contains(line.Sequence) && line.Sequence > _scrollStart;
        LinkedListNode<ScreenLine>? ShopChrome(LinkedListNode<ScreenLine> tail)
        {
            var line = tail.Value;
            if (shopCall is not long menu || !ShopText(line) ||
                _noticeLines.GetValueOrDefault(line.Sequence) is not
                    { Call: long id, Site: { } site, Bar: null } row) return null;
            if (row.Shape is { IsLogicalLine: true, IsLineEnd: true, Reviewed: null, CommandRequest: null } &&
                ShopDetail(line.Raw.Trim(), site, id, menu)) return tail;
            if (id == menu && site.Line != 38)
            {
                if (site.Line == 28 && _shopWeekday is null &&
                    row.Shape is { PlainText: true, IsLogicalLine: true, IsLineEnd: true, Reviewed: null, CommandRequest: null } &&
                    frame.Region?.Current is { Room: not null, Day: long day } && frame.World?.CharacterCount > 0 &&
                    ScrollView.ReadMetric(frame, "money") is long cash)
                {
                    // Only the printed weekday is new. Never infer it from the day counter.
                    string amount = cash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                    var date = RegexRuntime.Cache.Match($@"\A\s*{day}日目\s*\(([日月火水木金土])\)\s*所持金\s*[:：]\s*[\\¥￥]\s*{amount}\s*\z", line.Raw, constant: false);
                    if (date.Success)
                    {
                        _shopWeekday = "周" + "日一二三四五六"["日月火水木金土".IndexOf(date.Groups[1].Value[0])];
                        return tail;
                    }
                }
                if (site.Line is 62 or 115) return tail;
                return row.Shape is { PlainText: false, Reviewed: null, CommandRequest: null } &&
                    ShopControls(line.Raw, site.Line, toolsAfter > 0 && line.Sequence > toolsAfter) ? tail : null;
            }
            bool vitals = id != menu && DisplayInvocation(id) is { ParentId: long parent,
                Entry: { File: "N01-215.ir39", Function: "BASE_BAR", Line: 1804 } } && parent == menu &&
                site is { File: "N01-215.ir39", Function: "BASE_BAR", Line: 1827 };
            if ((!vitals && id != menu) || row.Shape is not
                    { PlainText: true, IsLineEnd: true, Reviewed: null, CommandRequest: null } shape ||
                frame.Region?.Current?.Room is null || frame.World?.CharacterCount is not > 0 ||
                NativeStatus.ReadNumber(frame, "master") is null ||
                tail.Next is { } next && _noticeLines.GetValueOrDefault(next.Value.Sequence) is
                    { Call: long following, Site: { } loc, Shape.IsLogicalLine: false } && following == id && loc == site)
                return null;

            // IsLineEnd can be true on BOTH physical pieces. Validate the whole
            // surviving logical line before skipping any part of it in the reverse walk.
            string raw = line.Raw;
            var first = tail;
            while (!shape.IsLogicalLine)
            {
                if (first.Previous is not { } previous || !ShopText(previous.Value) ||
                    _noticeLines.GetValueOrDefault(previous.Value.Sequence) is not
                        { Call: long call, Site: { } at, Bar: null,
                          Shape: { PlainText: true, Reviewed: null, CommandRequest: null } prior } ||
                    call != id || at != site || prior.LineNo + 1 != shape.LineNo) return null;
                raw = previous.Value.Raw + raw;
                first = previous;
                shape = prior;
            }

            bool Pair(string left, string a, string right, string b) =>
                NativeStatus.ReadNumber(frame, a) is long av && NativeStatus.ReadNumber(frame, a + "Max") is long am && am > 0 &&
                NativeStatus.ReadNumber(frame, b) is long bv && NativeStatus.ReadNumber(frame, b + "Max") is long bm && bm > 0 &&
                RegexRuntime.Cache.IsMatch($@"\A\s*{left}\s*▅{{28}}\s*\(\s*{av}\s*/\s*{am}\s*\)\s*{right}\s*▅{{28}}\s*\(\s*{bv}\s*/\s*{bm}\s*\)\s*\z", raw, constant: false);
            bool shown = vitals ? Pair("[体體]力", "health", "[气氣気]力", "spirit") :
                Pair("精力", "energy", "TSP", "tsp") || Pair("TSP", "tsp", "精力", "energy");
            return shown ? first : null;
        }
        bool ProjectedRow(ScreenLine line)
        {
            if (line.MenuPreview is null || line.Function is null || line.Voice is not null ||
                _screenRoles.ContainsKey(line.Sequence) || _roleRows.Contains(line.Sequence) || atlas) return false;
            bool shopRow = shopCall is long root && _noticeLines.GetValueOrDefault(line.Sequence).Call is long printer &&
                NativeDisplayContinuation.InScope(printer, root, DisplayInvocation);
            var labels = line.MenuPreview.Split(" · ", StringSplitOptions.TrimEntries);
            for (int start = 0; start + labels.Length <= frame.Choices.Length; ++start)
            {
                int i = 0;
                while (i < labels.Length && frame.Choices[start + i] is { Source: { Line: > 0 } source } choice &&
                    (source.Function == line.Function || shopRow && NativeRegion.Resolve(source) is not null) &&
                    choice.Label.Trim() == labels[i]) ++i;
                if (i == labels.Length) return true;
            }
            return false;
        }
        int promptFromEnd = 0;
        // Walk the already mutated screen, not the append log: removed and trimmed
        // lines cannot leak into a later question. Button rows have their own UI.
        for (var node = _screen.Last; node is not null && node.Value.Sequence > _scrollStart; node = node.Previous)
        {
            var line = node.Value;
            if (line.Sequence == _answeredSequence || MapOutput(line.Function)) continue;
            if (shop && ShopChrome(node) is { } first)
            {
                node = first;
                continue;
            }
            // Only the verified inventory's own rows belong to the item table.
            if (inventory && line.Voice is null && !_screenRoles.ContainsKey(line.Sequence) &&
                _noticeLines.GetValueOrDefault(line.Sequence).Site is
                ({ Function: "SHOW_ALLITEM", File: "N01-1080.ir39", Line: 210 or 213 or 220 } or
                 { Function: "LIST_ITEM", File: "N01-420.ir39", Line: 173 })) continue;
            string text = ScrollText(line.Raw);
            if (text.Length == 0 || !atlas && frame.Choices.Any(c => c.Label.Trim() == text)) continue;
            if (text.Length > 8 && text.All(ch => char.IsWhiteSpace(ch) || "─━═┌┐└┘│├┤┬┴┼+-=|*#_　".Contains(ch))) continue;
            if (atlas && line.Voice is null && !_screenRoles.ContainsKey(line.Sequence) &&
                (line.Function == frame.FunctionName || line.MenuPreview is not null) && MenuCopy(text)) continue;
            bool inPrompt = question && _characterPrompt is null && rootId is long owner &&
                _noticeLines.TryGetValue(line.Sequence, out var originRow) && originRow.Call is long printedBy &&
                NativeDisplayContinuation.InScope(printedBy, owner, DisplayInvocation);
            bool actor = line.Voice is not null || _screenRoles.ContainsKey(line.Sequence) ||
                _roleRows.Contains(line.Sequence);
            // Legacy story hints only keep ambiguous reading manual. They
            // never identify an actor, authorize a skip or split the stream.
            bool battleRow = _reviewedDisplayStep is { BattleRows: { } reports } step &&
                ReferenceEquals(step.Frame, frame) && reports.Contains(line.Sequence);
            if (line.MenuPreview is not null || !actor && (battleRow || inPrompt || !StorySource(line.Function) ||
                _noticeLines.GetValueOrDefault(line.Sequence).Shape?.Reviewed?.ResultCommand is not null))
            {
                if (ProjectedRow(line)) continue;
                string notice = line.MenuPreview ?? line.Raw;
                if (line.Sequence <= _scrollNoticeStart) continue;
                var (call, shape, _, meter) = _noticeLines.GetValueOrDefault(line.Sequence);
                if (_characterPrompt is not null && line.MenuPreview is null && meter is null &&
                    shape?.Reviewed is null && call is long writer && writer == entry.PresentationCall?.Id)
                {
                    characterQuestion.Add(text);
                    continue;
                }
                _noticeFirst = line.Sequence;
                // Reverse screen walk: the last assignment is the first
                // surviving system row, even if the VM subsequently returned
                // to its caller or entered the next reporting callback.
                _firstNoticeExecution = NativeDisplayContinuation.ExecutionRoot(call, DisplayInvocation);
                if (_returnsWithOutput)
                {
                    if (_firstNoticeExecution == priorExecution) returned = true;
                    else if (_firstNoticeExecution != _waitExecution || returned) _returnsWithOutput = false;
                }
                if (call is long id && _noticeRoot is long root && SharedNoticeScope(root, id) is long scope)
                    _noticeRoot = scope;
                else _noticeSystemPage = false;
                if (line.MenuPreview is not null || actor || shape?.Reviewed is { ResultCommand: null } &&
                    !(_reviewedDisplayStep is { Phase: NativeDisplayContinuation.Report.NarratedActivity } activity &&
                      ReferenceEquals(activity.Frame, frame) && activity.OutputOwner == call))
                    _returnsWithOutput = _noticeSystemPage = false;
                notices.Add((ScrollView.TrialDecoration(notice) ?? ScrollText(notice), shape, meter));
                if (question && line.Function == frame.FunctionName && line.MenuPreview is null)
                    promptFromEnd = notices.Count;
                continue;
            }
            if (actor) _hasRoleReading = true;
            if (lines.Count == 0) _scrollLine = line;
            else _scrollLine = null;
            lines.Add(text);
        }
        characterQuestion.Reverse();
        _characterQuestion = string.Join("\n", characterQuestion);
        lines.Reverse();
        _scrollText = string.Join("\n", lines);
        _returnsWithOutput &= returned && lines.Count == 0;
        _noticeSystemPage &= lines.Count == 0 && notices.Count > 0 && _noticeOwned;
        notices.Reverse();
        var page = new System.Text.StringBuilder();
        _pageBars.Clear();
        _askParagraph = 0;
        int paragraph = 0;
        for (int i = 0; i < notices.Count; ++i)
        {
            var row = notices[i];
            if (i > 0 && !(row.Shape is { IsLogicalLine: false } && notices[i - 1].Shape is { IsLineEnd: false }))
            {
                page.Append('\n');
                paragraph++;
            }
            if (i == notices.Count - promptFromEnd) _askParagraph = paragraph;
            if (row.Bar is { } meter && row.Text == meter.Original)
            {
                _pageBars.Add((paragraph, meter));
                page.Append(meter.Caption);
            }
            else
            {
                page.Append(row.Text);
                paragraph += row.Text.Count(c => c == '\n');
            }
        }
        _scrollNotice = page.ToString();
    }

    private bool ScrollSafe(NativeFrame f) => MountedScroll(f) && !Exploring && !ReadingHistory &&
        !EditingPalette && !MediaPanelOpen && !_closing && !_transitioning && _presentationFailure is null &&
        f is { Ended: false, Error: null, RequestId: >= 0 } &&
        _submittedRevision != f.Revision && NextBridge.Matches(f.SessionId, f.RequestId, f.Revision);

    private bool ScrollReady() => !PresentationOwnsInput && _scroll is { Visible: true } && _shown is { } f &&
        ReferenceEquals(_boundScroll, f) && ScrollSafe(f) && f.InputType != "Void" &&
        NextBridge.RemainingMs(f) != 0 && _playerCanSubmit && NextBridge.CanSubmitPlayer(f);

    private PresentationWaitKey? _offeredReadOnlyAtlas;

    private void BindTravelSurface(ScrollView ui, NativeFrame frame, bool ready)
    {
        if (PreferMapPanel(frame, ready)) return;
        if (!ready)
        {
            // A read-only sheet cannot answer a timer. Keep the prompt and
            // manual map entry reachable instead of stealing focus every tick.
            var key = KeyOf(frame);
            if (frame.TimeoutMs > 0 || _overlays.BlocksFloating ||
                _offeredReadOnlyAtlas == key || _offeredReadOnlyAtlas.GetValueOrDefault().SameDecision(key)) return;
            _offeredReadOnlyAtlas = key;
        }
        ui.BindAtlas(frame, ready);
    }

    // Opt-in diagnostics for short waits. Record durations in memory so no
    // logging or string formatting runs between binding and the clock sample.
    private sealed class ProjectionTrace
    {
        private long _start = System.Diagnostics.Stopwatch.GetTimestamp();
        private readonly List<(string Stage, double Ms)> _stages = new(8);

        // Nested samples retain the enclosing stage's original time origin.
        private long _partStart;
        internal void Part(string stage)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            _stages.Add((stage, System.Diagnostics.Stopwatch.GetElapsedTime(_partStart == 0 ? _start : _partStart, now).TotalMilliseconds));
            _partStart = now;
        }

        internal void Mark(string stage)
        {
            _partStart = 0;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            _stages.Add((stage, System.Diagnostics.Stopwatch.GetElapsedTime(_start, now).TotalMilliseconds));
            _start = now;
        }

        internal void Report(long revision, string surface = "SCROLL") => GD.Print($"ERATW_{surface}_TIMING revision={revision} " +
            string.Join(" ", _stages.Select(s => FormattableString.Invariant($"{s.Stage}={s.Ms:F2}"))));
    }

    private void SyncScrollView(ProjectionTrace? timing = null)
    {
        if (_scroll is not { } ui || ReadingHistory || MediaPanelOpen) return;
        bool active = false;
        if (_shown is { } f && ScrollSafe(f))
        {
            active = true;
            ui.BindMedia(_mediaBackground?.Texture ?? _localBackdrop?.Texture, _mediaPortrait?.Texture);
            if (!ReferenceEquals(_boundScroll, f))
            {
                _boundScroll = f;
                bool reading = f.InputType is "EnterKey" or "AnyKey" or "Void";
                string speaker = reading && _scrollLine is { } line ? LiveSpeakerName(line) ?? "" : "";
                timing?.Mark("prepare");
                ui.Present(f, !reading, speaker, _scrollText, timing);
                timing?.Mark("layout");
                if (AtlasMenu(f)) BindTravelSurface(ui, f, HomeMenu(f) || TravelReady(f));
                timing?.Mark("travel");
                TrialInteractionTiming.Mark(f, TrialInteractionTiming.Stage.Bound);
            }
        }
        else if (ui.Visible && !Exploring && !EditingPalette && !_closing &&
            _presentationFailure is null && _shown is { Ended: false, Error: null } pending &&
            NextBridge.Latest is not { Ended: true } && MountedScroll(pending))
        {
            // Hold an inert composition while the VM advances or the cursor catches up.
            ui.HoldInertPage(NextBridge.Latest);
            return;
        }
        RefreshWorldHud();
        if (ui.Visible == active) return;
        _hostArea.GetParent<Control>().Visible = Exploring;
        ui.Visible = active;
        if (active) ui.FocusWait();
        else
        {
            _boundScroll = null;
            ui.CancelGesture();

        }
    }

    private void DispatchScroll(NativeFrame frame, NativeChoice? selected, bool answerCard = false)
    {
        if (!ReferenceEquals(frame, _shown) || !ScrollReady() ||
            ScrollView.IsNativeConfirmation(frame) != answerCard) return;
        if (selected is null)
        {
            if (frame.InputType is not ("EnterKey" or "AnyKey") || frame.Choices.Length != 0) return;
        }
        else if (AtlasMenu(frame) || !_scroll!.Menu || !frame.Choices.Any(c => ReferenceEquals(c, selected)) ||
            !ScrollOptionAllowed(frame, selected))
        {
            _scroll!.ShowBetaMessage("当前不能选择此项，请重新选择。");
            return;
        }
        // An answer card identifies the control layout. It is not consent to
        // discard progress. The direct path must match search and the title.
        if (selected != null && ProjectCommand(frame, selected) is { Dangerous: true } risk)
        {
            ConfirmUi(risk.Caption + "？", "执行后可能丢失当前进度。", risk.Caption, () =>
            {
                if (ReferenceEquals(frame, _shown) && ScrollReady() && ScrollOptionAllowed(frame, selected))
                    _scroll!.SubmitChoice(frame, selected.Value, command: selected);
            });
            return;
        }
        if (selected is not null || frame.Region?.Movement?.Progress == "in-progress")
            _scroll!.SubmitChoice(frame, selected?.Value ?? "", command: selected);
        else if (Submit(frame, "")) _scroll!.LeaveScrollWait();
    }

    private static bool ScrollOptionAllowed(NativeFrame frame, NativeChoice choice) =>
        (!HomeMenu(frame) || HomeChoice(frame, choice)) && ScrollChoiceAllowed(frame, choice.Value) &&
        (frame.InputType is not ("IntValue" or "StrValue") || frame.DecisionId is not { } id ||
         NativeDecision.Allows(frame, id, choice.Value));

    private static bool ScrollChoiceAllowed(NativeFrame frame, string value)
    {
        // Only the atlas may resolve a verified duplicate map marker and its text shortcut.
        if (frame.FunctionName is "COM400" or "COM604" or "OTHERREGIONS" or "SKIP_MOVE" &&
            frame.Choices.Count(c => c.Value == value) != 1) return false;
        if (frame.Region is not { } region) return frame.Choices.Count(c => c.Value == value) switch
        {
            1 => true,
            0 => NextBridge.SurfaceFor(frame)?.ValueEntry != null && !AtlasMenu(frame),
            _ => false
        };
        if (frame is { FunctionName: "COM400", InputType: "StrValue" } && region.MapMode == "LOCAL" &&
            long.TryParse(value, out var room) && room > 0 && region.Tiles.Any(t => t.Area == region.Current?.Area &&
                t.Room == room && RoomDenied(region,t))) return false;
        foreach (var candidate in region.Candidates.Where(c => c.Value == value))
        {
            if (candidate.Availability == "gate-denied") return false;
            if (candidate.Kind == "exit" && (!candidate.Unambiguous || candidate.Room == region.Current?.Room ||
                ObservedExitPlace(region, candidate) is null)) return false;
        }
        return true;
    }
}
