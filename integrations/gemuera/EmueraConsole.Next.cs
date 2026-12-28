#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using EraTW.Next.GEmuera;
using MinorShift.Emuera.GameProc;

namespace MinorShift.Emuera.GameView;

// Travel with the actual styled parts. A split, removed or discarded buffer
// cannot supply values to an unrelated line at a subsequent flush.
abstract partial class AConsoleDisplayPart
{
    internal readonly GameProc.ExecutionContext.SkillPrint? NextSkillPrint =
        GameProc.ExecutionContext.CaptureSkillPrint();
}

internal sealed partial class EmueraConsole
{
    internal (long RequestId, string State) NextIdentity() =>
        (IsWaitInputState && inputReq is not null ? inputReq.ID : -1, state.ToString());

    // Owner only. Take a fresh witness at creation, never reconstruct an
    // implicit pause from the opcode visible at the later Publish call.
    private NativeDisplayBarrier? _nextBarrier;
    private (long Request, long Through)? _printWait;
    private (Guid Session, long After, NativePrintCall Print)? _printCall;

    private void NextMarkScriptWait(InputRequest req)
    {
        _nextBarrier = null;
        _printWait = null;
        var print = _printCall;
        _printCall = null;
        if (!NextBridge.IsOwnerThread || !NextBridge.IsRecording || NextBridge.Journal is not { } journal ||
            GlobalStatic.Process?.State is not { CurrentContext: { } ctx,
                CurrentLine: InstructionLine { IsError: false, Function.Name: { } opcode,
                    ParentLabelLine: { } function, Position: { } pos } } ||
            !ReferenceEquals(ctx.Function, function)) return;
        if (opcode != "WAIT")
        {
            // Only the actual printing dispatch can complete this witness.
            _printWait = (req.ID, journal.Count);
            return;
        }
        // Mode 2 suspends inside the helper. Keep the actual caller separate
        // from any earlier DICE_PRINT which already returned in this page.
        NativeSource? reportCaller = null;
        if (function.LabelName == "COLORMESSAGE" && pos.LineNo == 77 &&
            GlobalStatic.Process?.State?.NextRegionCalls is { Count: >= 2 } stack &&
            ReferenceEquals(stack[^1].CurrentLabel, function) &&
            stack[^1].ReturnAddress is { Position: { } at, ParentLabelLine: { } caller } &&
            ReferenceEquals(stack[^2].CurrentLabel, caller))
            reportCaller = new(at.Filename ?? "", at.LineNo, caller.LabelName ?? "");
        _nextBarrier = new(req.ID, NextBridge.OutputStart, journal.Count, "script-wait",
            new(pos.Filename ?? "", pos.LineNo, function.LabelName ?? ""), NextBridge.LastWriter)
        {
            ReportCaller = reportCaller,
            PrintCall = print is { } witness && witness.Session == journal.SessionId &&
                witness.After == NextBridge.OutputStart ? witness.Print : null
        };
    }

    // Called immediately after ReadAnyKey, before PRINT_DATA jumps past ENDDATA.
    // A mechanical print fence is not a reviewed system report.
    internal void NextMarkAtomicPrint(InstructionLine instruction, int? group = null,
        IReadOnlyList<InstructionLine>? selected = null, bool writesIndex = false)
    {
        if (_printWait is not { } wait) return;
        _printWait = null;
        if (!NextBridge.IsOwnerThread || !NextBridge.IsRecording || !NextAccepts(wait.Request) ||
            NextBridge.Journal is not { } journal || journal.Count != wait.Through ||
            wait.Through <= NextBridge.OutputStart ||
            GlobalStatic.Process?.State is not { CurrentContext: { } ctx, CurrentLine: { } current } ||
            instruction is not { IsError: false, Function.Name: { } opcode,
                ParentLabelLine: { } function, Position: { } pos } ||
            !ReferenceEquals(ctx.Function, function)) return;

        NativePrintRow[]? rows = null;
        if (selected is null)
        {
            if (group is not null || writesIndex || !ReferenceEquals(current, instruction)) return;
        }
        else
        {
            if (group is not >= 0 || selected.Count == 0 || !ReferenceEquals(current, selected[^1])) return;
            rows = new NativePrintRow[selected.Count];
            for (int i = 0; i < selected.Count; ++i)
            {
                var row = selected[i];
                if (row is not { IsError: false, Function.Name: "DATA" or "DATAFORM", Position: { } source } ||
                    !ReferenceEquals(row.ParentLabelLine, function) || source.Filename != pos.Filename) return;
                rows[i] = new(source.LineNo, row.Function.Name);
            }
        }
        _nextBarrier = new(wait.Request, NextBridge.OutputStart, wait.Through, "atomic-print",
            new(pos.Filename ?? "", pos.LineNo, function.LabelName ?? ""), NextBridge.LastWriter)
        {
            AtomicPrint = new(opcode, group, writesIndex, rows)
        };
    }

    internal void NextMarkActionEnd()
    {
        if (NextBridge.IsOwnerThread && NextBridge.IsRecording && NextBridge.Journal is { } journal &&
            inputReq is { } req && NextAccepts(req.ID))
            _nextBarrier = new(req.ID, NextBridge.OutputStart, journal.Count, "action-end", null, NextBridge.LastWriter);
    }

    internal NativeDisplayBarrier? NextDisplayBarrier(NativeFrame frame) =>
        _nextBarrier is { } barrier && barrier.Request == frame.RequestId && NextAccepts(frame.RequestId) &&
        frame.TrialScrollInput && frame.Choices.IsEmpty &&
        inputReq is { InputType: GameProc.InputType.EnterKey, NeedValue: false, StopMesskip: false,
            HasDefValue: false, IsSystemInput: false, OneInput: false, NoFocus: false, Timelimit: <= 0,
            EnablePointerInputMetadata: false, MouseInput: false } ? barrier : null;

    internal bool NextAccepts(long request) =>
        IsWaitInputState && inputReq is not null && inputReq.ID == request;

    // Read on the owner only. Publishing the wait can precede NeedSetTimer.
    internal long? NextTimerRemaining(long request, uint now) =>
        NextAccepts(request) && !need_settimer && timerID == request &&
        !isTimeout && !wait_timeout && timer is { Enabled: true } ?
            TimedInputWindow.Remaining(timer_startTime, timer_endTime, now) : null;

    // The input mailbox can outlive the timer even before its callback runs.
    // A native timer may still be awaiting activation at publication.
    internal bool NextTimerExpired(long request, uint now) =>
        inputReq is { Timelimit: > 0 } && !need_settimer &&
        NextTimerRemaining(request, now) is null or 0;

    // Called on the VM owner. The saved interval is relative, never the old
    // process deadline. An expired or superseded timer cannot yield a checkpoint.
    internal GameProc.NativeWaitRequest? NextCaptureCheckpointWait(uint now)
    {
        var request = inputReq;
        if (!IsWaitInputState || request is null) return null;
        var saved = GameProc.NativeWaitRequest.Capture(request);
        if (request.Timelimit <= 0 || need_settimer) return saved;
        if (isTimeout || wait_timeout || timerID != request.ID || timer is not { Enabled: true }) return null;
        long remaining = TimedInputWindow.Remaining(timer_startTime, timer_endTime, now);
        return remaining > 0 ? saved with { Timelimit = remaining } : null;
    }

    // Only during VM-owner commit, after restoring the display and retiring the
    // old mailbox. WaitInput would consume a pending SEQUENCEINPUT and redraw.
    internal void NextInstallCheckpointWait(GameProc.InputRequest restored)
    {
        if (timer is not null) stopTimer();
        timerID = -1;
        isTimeout = wait_timeout = false;
        inputReq = restored;
        state = restored.NoFocus ? ConsoleState.WaitInputNoFocus : ConsoleState.WaitInput;
        need_settimer = restored.Timelimit > 0;
    }

    // Hooks capture values only. Journal append cannot call Godot or wait for a
    // consumer, including when deleteLine is nested under addDisplayLine's lock.
    private void NextRecord(string kind, string text = "", int count = 0, ImmutableArray<KojoSpan>? spans = null,
        NativeLineShape? line = null, ImmutableArray<int>? menuBreaks = null, NativeSkillBar? skillBar = null)
    {
        if (!NextBridge.IsRecording) return;
        // Boot-time clear happens before Process.State exists. Preserve that
        // display event without a script location. Main-thread cleanup must not
        // inspect a moving VM program counter either.
        var code = NextBridge.IsOwnerThread ? GlobalStatic.Process?.State?.CurrentLine : null;
        NextBridge.Record(kind, text, count, new NativeSource(
            code?.Position?.Filename ?? "", code?.Position?.LineNo ?? 0,
            code?.ParentLabelLine?.LabelName ?? ""), kojo: NativeKojo.Mutation(kind), spans: spans, line: line,
            menuBreaks: menuBreaks, skillBar: skillBar);
        // WAIT can be in the caller after the child has already returned.
        // Capture only the direct call site of the actual native newline.
        if (kind == "append" && code is InstructionLine { IsError: false, Function.Name: "PRINTL",
                ParentLabelLine: { LabelName: "DICE_PRINT" or "SOURCE_ABLUP" or "COLORMESSAGE" } printer } &&
            (printer.LabelName != "COLORMESSAGE" || code.Position?.LineNo == 75) &&
            GlobalStatic.Process?.State?.NextRegionCalls is { Count: >= 2 } stack &&
            ReferenceEquals(stack[^1].CurrentLabel, printer) &&
            stack[^1].ReturnAddress is { Position: { } pos, ParentLabelLine: { } caller } &&
            ReferenceEquals(stack[^2].CurrentLabel, caller) && NextBridge.Journal is { } journal)
            _printCall = (journal.SessionId, NextBridge.OutputStart,
                new(journal.Count, new(pos.Filename ?? "", pos.LineNo, caller.LabelName ?? "")));
    }

    private void NextRecordLine(ConsoleDisplayLine line)
    {
        if (NextBridge.IsRecording)
        {
            if (NextBridge.IsOwnerThread) line.MediaInterval = NextBridge.OutputStart;
            string text = LineText(line);
            var spans = NativeKojo.Enabled ? NextKojoSpans(line) : null;
            long? commandRequest = NextBridge.IsOwnerThread ? GlobalStatic.Process?.State?.NextRegionCalls
                .LastOrDefault(c => c.NextRegionCall is { CanSettle: true, Action: not null })
                ?.NextRegionCall?.Action?.RequestId : null;
            commandRequest ??= NativeRegion.DirectReadingCommandRequest();
            NextRecord("append", text, spans: spans, line: NativeKojo.Enabled || spans is not null || commandRequest is not null
                ? new(line.LineNo, line.IsLogicalLine, line.IsLineEnd) {
                    // Preserve the original event. Reading evidence must survive even when
                    // the buttons are gone by the next wait or a wrapped row spans pages.
                    PlainText = !line.IsTemporary && line.Buttons.All(b => !b.IsButton &&
                        b.StrArray.All(p => p is ConsoleStyledString)),
                    Reviewed = NativeKojo.ReviewedLine(),
                    CommandRequest = commandRequest
                } : null,
                menuBreaks: NextMenuBreaks(line), skillBar: NextSkillBar(line, text));
            NativeRegion.Printed(text);
        }
    }

    // QOL_PRINTBAR:45 emits the gain title only. The level row is flushed
    // after returning through PRINTLEVELBAR to SOURCE_CHECK:655.
    private static NativeSkillBar? NextSkillBar(ConsoleDisplayLine line, string text)
    {
        if (!NextBridge.IsOwnerThread || GlobalStatic.Process?.State is not
            { CurrentLine: { Position: { Filename: "N01-1190.ir39", LineNo: 655 },
                ParentLabelLine.LabelName: "SOURCE_CHECK" }, CurrentContext: { } owner } ||
            line.IsTemporary || !line.IsLogicalLine || !line.IsLineEnd ||
            NativeRegion.Resolve(new("N01-1190.ir39", 655, "SOURCE_CHECK"))?.Revision !=
                "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f") return null;

        const char cell = '\u25AE';
        string row = text.Trim();
        int start = row.IndexOf(cell);
        if (start < 3 || row.LastIndexOf(cell) != start + 19) return null;
        string left = row[..start].TrimEnd(), right = row[(start + 20)..].TrimStart();
        static bool Level(string value) => value.Length > 2 && value.StartsWith("Lv", StringComparison.Ordinal) &&
            value[2..].All(char.IsAsciiDigit);
        if (!Level(left) || !Level(right)) return null;

        GameProc.ExecutionContext.SkillPrint? print = null;
        int cells = 0, filled = 0;
        bool gradient = true;
        foreach (var button in line.Buttons)
        {
            if (button.IsButton) return null;
            foreach (var part in button.StrArray)
            {
                if (part is not ConsoleStyledString span) return null;
                if (span.NextSkillPrint is { } mark)
                {
                    if (!owner.OwnsSkillPrint(mark) || print is not null && !ReferenceEquals(print, mark)) return null;
                    print = mark;
                }
                int rgb = span.StringStyle.Color.ToArgb() & 0xFFFFFF;
                foreach (char ch in span.Str ?? "")
                {
                    if (ch != cell) continue;
                    if (rgb != 0x00415F)
                    {
                        // Only a contiguous two-cells-per-step authored gradient
                        // followed by zero or more exact empty cells is a fallback.
                        int step = cells / 2;
                        int expected = ((109 - 10 * step) << 16) | ((225 - 18 * step) << 8) | (255 - 6 * step);
                        if (filled != cells || rgb != expected) gradient = false;
                        filled++;
                    }
                    cells++;
                }
            }
        }
        if (cells != 20) return null;
        if (print is not null)
            return new(row, $"{left} → {right}   {print.Current} / {print.Maximum}", print.Current, print.Maximum);
        return gradient ? new(row, $"{left} → {right}   {filled} / {cells} 格", filled, cells) : null;
    }

    private static string LineText(ConsoleDisplayLine line) =>
        string.Concat(line.Buttons.SelectMany(b => b.StrArray).Select(p => p.Str ?? ""));

    private static ImmutableArray<int>? NextMenuBreaks(ConsoleDisplayLine line)
    {
        if (line.Buttons.Length < 2) return null;
        ImmutableArray<int>.Builder? breaks = null;
        int offset = 0;
        foreach (var button in line.Buttons)
        {
            int length = 0;
            foreach (var part in button.StrArray)
            {
                if (part is not ConsoleStyledString) return null;
                length += part.Str?.Length ?? 0;
            }
            if (length == 0) continue;
            // A mixed line or a wrapped button is authored layout, not a menu row we may split.
            if (!button.IsButton || button.NextFragmentGroup is not null) return null;
            if (offset > 0) (breaks ??= ImmutableArray.CreateBuilder<int>()).Add(offset);
            offset += length;
        }
        return breaks?.ToImmutable();
    }

    // DLCOPTIONPRINT writes the status before its settings button. Bind only a
    // complete, single-button row with matching status text and foreground.
    private static int? NextDlcRgb(ConsoleDisplayLine line, long id)
    {
        if (!line.IsLogicalLine || !line.IsLineEnd || line.Buttons.Count(b => b.IsButton) != 1 ||
            id is not (>= 1 and <= 4 or >= 7 and <= 10 or >= 12 and <= 21 or 23 or
                >= 25 and <= 29 or >= 33 and <= 37)) return null;
        string row = LineText(line).Trim();
        int colon = row.IndexOf('：'), open = row.IndexOf('['), close = row.IndexOf(']');
        if (colon <= 0 || open <= colon || close <= open || close == row.Length - 1 ||
            row[(open + 1)..close].Trim() != id.ToString(CultureInfo.InvariantCulture)) return null;
        string state = row[(colon + 1)..open].Trim();
        int? expected = (id, state) switch {
            (25, "已开启") => 0x00FF00, (25, "未开启") => 0x994C00,
            (not 25, "已启动") => 0x00FF00, (not 25, "未启动") => 0x994C00,
            _ => null
        };
        if (expected is null) return null;
        int? observed = null;
        foreach (var part in line.Buttons.SelectMany(b => b.StrArray))
        {
            if (part is not ConsoleStyledString span) return null;
            if (span.Str?.Trim() != state) continue;
            if (observed.HasValue || !span.StringStyle.ColorChanged) return null;
            observed = span.StringStyle.Color.ToArgb() & 0xFFFFFF;
        }
        return observed == expected ? observed : null;
    }

    private static int? NextSettingRgb(ConsoleDisplayLine line, ConsoleButtonString button, string? wait)
    {
        if (!button.IsInteger || button.NextOrigin is not { File.Length: > 0, Line: > 0 } source) return null;
        if (wait == "OPTION_DLC" && source.Function == "DLCOPTIONPRINT")
            return NextDlcRgb(line, button.Input);
        bool filter = source.Function == "PRINTBUTTON_EXC" &&
            wait is ("OPTION_COMMAND_FILTER" or "OPTION_COUNTER_FILTER" or "SETUP_USERCOM_FILTER") ||
            source.Function == "PRINTBUTTON_EX" && button.Input is (831 or 832 or >= 835 and <= 840);
        if (!filter && (wait != "CUSTOM_MENU" || source.Function != "CUSTOM_TALENT_MENU" ||
            button.Input is < 0 or 6 or >= 157)) return null;
        int? rgb = null;
        foreach (var part in button.StrArray)
        {
            if (part is not ConsoleStyledString span) return null;
            if (string.IsNullOrWhiteSpace(span.Str)) continue;
            int color = span.StringStyle.Color.ToArgb() & 0xFFFFFF;
            // PRINTBUTTON_EX / EXC use explicit C_L_GRAY for excluded entries and
            // RESETCOLOR for normal ones. Reject overrides and ambiguous defaults.
            if (filter ? span.StringStyle.ColorChanged != (color == 0x777777) : !span.StringStyle.ColorChanged)
                return null;
            if (rgb.HasValue && rgb != color) return null;
            rgb = color;
        }
        return rgb;
    }

    private NativePrimitiveSurface? NextPrimitiveSurface()
    {
        if (!IsWaitingPrimitive || ClientWidth <= 0 || ClientHeight <= 0) return null;
        lock (cbgLock)
        {
            var layers = ImmutableArray.CreateBuilder<object>();
            foreach (var layer in cbgList)
            {
                if (layer.zdepth == 0) continue;
                // Follow the renderer’s committed frame. Mutable graphics handles
                // do not attest which pixel revision reached the renderer.
                if (layer.Img is not MinorShift.Emuera.Content.SpriteAnime { IsCreated: true } &&
                    NextSpriteRef.Capture(layer.Img) is null) return null;
                layers.Add(layer);
            }
            if (cbgButtonMap is not null && (!cbgButtonMap.IsCreated || layers.Count == 0)) return null;
            return new(ClientWidth, ClientHeight, bgColor.ToArgb(), layers.ToImmutable(),
                cbgButtonMap, cbgButtonMap?.DisplayRevision ?? 0);
        }
    }

    // Validate both endpoints against the actual alpha/RGB map. MouseDown itself
    // remains the only operation that writes the script's bottom-origin result.
    internal bool NextGestureCurrent(NativeFrame frame, NativeGesture gesture, int startX, int startY)
    {
        if (!IsWaitingPrimitive || frame.Primitive is not { } board ||
            board.Width != ClientWidth || board.Height != ClientHeight) return false;
        if (gesture.Key != 0) return gesture.Key > 0;
        bool Inside(int x, int y) => (uint)x < (uint)ClientWidth && (uint)y < (uint)ClientHeight;
        if (!Inside(gesture.X, gesture.Y) || !Inside(startX, startY)) return false;
        lock (cbgLock)
        {
            if (!ReferenceEquals(cbgButtonMap, board.HitMap) ||
                !cbgList.Where(l => l.zdepth != 0).SequenceEqual(board.Layers)) return false;
            if (cbgButtonMap is not { } map) return true;
            if (!map.IsCreated || map.DisplayRevision != board.HitRevision) return false;
            int Hit(int x, int y)
            {
                y += map.Height - ClientHeight;
                if ((uint)x >= (uint)map.Width || (uint)y >= (uint)map.Height) return -1;
                var pixel = map.Bitmap.GetPixel(x, y);
                return pixel.A == 255 ? pixel.ToArgb() & 0xffffff : -1;
            }
            return gesture.Wheel != 0 || Hit(startX, startY) == Hit(gesture.X, gesture.Y);
        }
    }

    // Same preorder as CollectRenderedButtonData. The flat public Choices and
    // its decision fingerprint remain untouched, including on checkpoint load.
    private IEnumerable<ConsoleButtonString> NextRenderedTargets(IEnumerable<ConsoleDisplayLine> lines)
    {
        foreach (var line in lines)
        {
            if (line?.Buttons is null) continue;
            foreach (var button in line.Buttons)
            {
                if (button.IsButton && button.Generation == LastButtonGeneration) yield return button;
                foreach (var div in button.StrArray.OfType<ConsoleDivPart>())
                    if (div.Children is { } rows)
                        foreach (var child in NextRenderedTargets(rows)) yield return child;
            }
        }
    }

    // Mirror TryAdvanceTap only for a value wait explicitly requesting mouse
    // input, with no selectable targets. No inferred value or blank keyboard submit.
    private int NextBlankButtons()
    {
        if (inputReq is not { IsSystemInput: false } request || !IsWaitingInput ||
            !request.EnablePointerInputMetadata && !request.MouseInput) return 0;
        if (InputType == GameProc.InputType.IntValue)
            return request.Timelimit <= 0 && IsWaitingDefaultableIntValue ? 1 | 2 | 4 : 0;
        if (InputType != GameProc.InputType.StrValue) return 0;
        return 2 | 4 | (MinorShift.Emuera.Program.Compatibility.EraFl.ShouldSubmitBlankPointerStringInput(1, true) ? 1 : 0);
    }

    internal bool NextTargetCurrent(NativeFrame frame, int index, int mouseVk)
    {
        if (frame.ButtonSurface is not { } surface || inputReq is null || InputType.ToString() != frame.InputType ||
            surface.Pointer != (inputReq.EnablePointerInputMetadata || inputReq.MouseInput)) return false;
        if (index == -1)
        {
            if (!surface.Targets.IsEmpty || (surface.BlankButtons & NextBlankButtons() & mouseVk) == 0) return false;
            lock (displayLineLock) return !NextRenderedTargets(GetDisplayLinesSnapshotForuEmuera()).Any();
        }
        if ((uint)index >= (uint)surface.Targets.Length) return false;
        var target = surface.Targets[index];
        var choice = target.Choice;
        if (InputType == GameProc.InputType.IntButton && (!long.TryParse(choice.Value, out var number) ||
                !CurrentGenerationButtonAcceptsInt(number)) ||
            InputType == GameProc.InputType.StrButton && !CurrentGenerationButtonAcceptsString(choice.Value)) return false;
        lock (displayLineLock)
        {
            int position = 0;
            foreach (var b in NextRenderedTargets(GetDisplayLinesSnapshotForuEmuera()))
            {
                if (position >= surface.Targets.Length || !ReferenceEquals(b, surface.Targets[position].Identity))
                    return false;
                if (position++ == index && (b.NextOrigin != choice.Source ||
                    (b.IsInteger ? b.Input.ToString(CultureInfo.InvariantCulture) : b.Inputs) != choice.Value)) return false;
            }
            return position == surface.Targets.Length;
        }
    }

    private NativeButtonSurface? NextButtonSurface(List<ConsoleButtonString> buttons, bool pointer)
    {
        if (buttons.Count == 0)
        {
            int blank = NextBlankButtons();
            return blank == 0 ? null : new(ImmutableArray<NativeButtonTarget>.Empty, true, blank);
        }
        var targets = ImmutableArray.CreateBuilder<NativeButtonTarget>(buttons.Count);
        foreach (var button in buttons)
        {
            string value = button.IsInteger ? button.Input.ToString(CultureInfo.InvariantCulture) : button.Inputs;
            if (button.NextOrigin is not { File.Length: > 0, Line: > 0 } || button.NextFragmentGroup is not null ||
                string.IsNullOrEmpty(value) || button.StrArray.Any(p => p is not (ConsoleStyledString or ConsoleImagePart)))
                return null;
            object? sprite = null, focus = null;
            var images = button.StrArray.OfType<ConsoleImagePart>().ToArray();
            if (images.Length > 0)
            {
                if (images is not [var image] || image.NextCaptureImage() is not {
                    Image: { X: 0, Y: 0 }, Hit: null, Matrix: null,
                    FlipX: false, FlipY: false, W: > 0, H: > 0 } saved || !string.IsNullOrEmpty(image.MappingGraphName))
                    return null;
                sprite = image.Image;
                if (!string.IsNullOrEmpty(image.ButtonResourceName))
                {
                    if (saved.Focus is not { X: 0, Y: 0 } || image.ImageBackground is null) return null;
                    focus = image.ImageBackground;
                }
            }
            var choice = new NativeChoice(string.Concat(button.StrArray.Select(p => p.Str ?? "")), value)
                { Source = button.NextOrigin };
            string caption = string.IsNullOrWhiteSpace(choice.Label) ? button.Title?.Trim() ?? "" : "";
            targets.Add(new(button, choice, caption.Any(char.IsLetter) ? caption : "", sprite, focus));
        }
        return new(targets.MoveToImmutable(), pointer);
    }

    // ITEM is a global count vector, ITEMNAME its constant name table.
    // Copy at the inventory wait only. Never evaluate script terms on the UI thread.
    private static ImmutableArray<NativeOwnedItem>? NextOwnedItems()
    {
        if (!NextBridge.IsOwnerThread || GlobalStatic.IdentifierDictionary is not { } ids ||
            ids.GetVariableToken("ITEM", null, false) is not { IsArray1D: true, IsInteger: true,
                IsCharacterData: false, IsPrivate: false, IsReference: false, IsForbid: false, IsCalc: false } counts ||
            ids.GetVariableToken("ITEMNAME", null, false) is not { IsArray1D: true, IsString: true, IsConst: true,
                IsCharacterData: false, IsPrivate: false, IsReference: false, IsForbid: false } names) return null;
        var result = ImmutableArray.CreateBuilder<NativeOwnedItem>();
        int size = Math.Min(counts.GetLength(), names.GetLength());
        if (size == 0) return null;
        long[] index = [0];
        for (; index[0] < size; ++index[0])
        {
            long count = counts.GetIntValue(null, index);
            if (count <= 0) continue;
            var name = names.GetStrValue(null, index);
            if (!string.IsNullOrWhiteSpace(name)) result.Add(new(name.Trim(), count));
        }
        return result.ToImmutable();
    }

    internal NativeFrame NextCapture(Guid session, long revision)
    {
        var identity = NextIdentity();
        var process = GlobalStatic.Process?.State;
        var code = process?.CurrentLine;
        string? wait = code?.ParentLabelLine?.LabelName;
        var lines = GetDisplayLinesSnapshotForuEmuera();
        var text = ImmutableArray.CreateBuilder<string>();
        var choices = ImmutableArray.CreateBuilder<NativeChoice>();
        ImmutableDictionary<int, int>? settingColors = null;
        Dictionary<object, (int Index, StringBuilder Label)>? continuations = null;
        bool legacy = InputType == GameProc.InputType.PrimitiveMouseKey;
        bool mounted = GameProc.ErbLoader.N01Selected;
        bool visualTarget = false, nested = false;
        var targets = new List<ConsoleButtonString>();
        // A nested target is not in the flat Choices projection. Only an active
        // generation can own a click; decorative images on older lines cannot.
        bool NestedTarget(ConsoleDivPart box) => box.Children is { } rows && rows.Any(row => row.Buttons.Any(child =>
            child.IsButton && child.Generation == LastButtonGeneration ||
            child.StrArray.OfType<ConsoleDivPart>().Any(NestedTarget)));
        foreach (var line in lines)
        {
            if (line?.Buttons is null) continue;
            text.Add(LineText(line));
            foreach (var button in line.Buttons)
            {
                if (button.StrArray.Any(p => p is not ConsoleStyledString))
                {
                    legacy = true;
                    nested |= button.StrArray.OfType<ConsoleDivPart>().Any(NestedTarget);
                    visualTarget |= nested || button.IsButton && button.Generation == LastButtonGeneration &&
                        button.StrArray.Any(p => p is ConsoleImagePart or ConsoleDivPart);
                }
                if (identity.RequestId < 0 || InputType is GameProc.InputType.EnterKey or GameProc.InputType.AnyKey ||
                    !button.IsButton || button.Generation != LastButtonGeneration) continue;
                string value = button.IsInteger
                    ? button.Input.ToString(CultureInfo.InvariantCulture) : button.Inputs;
                string label = string.Concat(button.StrArray.Select(p => p.Str ?? ""));
                int? rgb = mounted ? NextSettingRgb(line, button, wait) : null;
                if (button.NextFragmentGroup is { } group)
                {
                    continuations ??= new();
                    if (continuations.TryGetValue(group, out var earlier))
                    {
                        var first = choices[earlier.Index];
                        if (settingColors is not null && settingColors.TryGetValue(earlier.Index, out int original) &&
                            (first.Source != button.NextOrigin || first.Value != value ||
                             !string.IsNullOrWhiteSpace(label) && original != rgb))
                            settingColors = settingColors.Remove(earlier.Index);
                        earlier.Label.Append(label);
                        continue;
                    }
                    continuations.Add(group, (choices.Count, new StringBuilder(label)));
                }
                if (rgb is int color)
                    settingColors = (settingColors ?? ImmutableDictionary<int, int>.Empty).Add(choices.Count, color);
                targets.Add(button);
                choices.Add(new NativeChoice(label, value) { Source = button.NextOrigin });
            }
        }
        // Only the choice presentation joins actual continuations. Transcript
        // lines, native hit targets, and independently authored equal values stay intact.
        if (continuations is not null)
            foreach (var piece in continuations.Values)
                choices[piece.Index] = choices[piece.Index] with { Label = piece.Label.ToString() };
        bool graphicalInput;
        lock (cbgLock) graphicalInput = cbgButtonMap is not null || cbgList.Any(layer => layer.isButton);
        // Distinguish decorative output from pointer and sprite-bearing targets.
        // An incomplete label may never create an inferred command.
        bool textInputComplete = identity.RequestId >= 0 && !graphicalInput &&
            (InputType is GameProc.InputType.EnterKey or GameProc.InputType.AnyKey ||
                (InputType is GameProc.InputType.IntValue or GameProc.InputType.StrValue) &&
                choices.Count > 0 && choices.All(choice => !string.IsNullOrWhiteSpace(choice.Label)));
        bool pointer = inputReq is { EnablePointerInputMetadata: true } or { MouseInput: true };
        var buttons = identity.RequestId >= 0 && !graphicalInput &&
            InputType is (GameProc.InputType.IntValue or GameProc.InputType.StrValue or GameProc.InputType.AnyValue or
                GameProc.InputType.IntButton or GameProc.InputType.StrButton) &&
            (pointer || visualTarget || choices.Any(c => string.IsNullOrWhiteSpace(c.Label)))
            ? NextButtonSurface(nested ? NextRenderedTargets(lines).ToList() : targets, pointer) : null;
        bool presentable = identity.RequestId >= 0 && !visualTarget && !graphicalInput &&
                inputReq is { EnablePointerInputMetadata: false, MouseInput: false } &&
                (InputType is GameProc.InputType.EnterKey or GameProc.InputType.AnyKey or
                    GameProc.InputType.IntValue or GameProc.InputType.StrValue or GameProc.InputType.AnyValue ||
                 (InputType is GameProc.InputType.IntButton or GameProc.InputType.StrButton) && choices.Count > 0) &&
                choices.All(c => !string.IsNullOrWhiteSpace(c.Label));
        return new NativeFrame(session, revision, identity.RequestId, InputType.ToString(),
            inputReq?.Timelimit ?? -1, identity.State, text.ToImmutable(), choices.ToImmutable(),
            legacy, code?.Position?.Filename ?? "", code?.Position?.LineNo ?? 0,
            code?.ParentLabelLine?.LabelName ?? "",
            Error: identity.State == "Error" ? string.Join("\n", text.TakeLast(20)) : null,
            World: NativeObservation.Capture())
        {
            OwnedItems = mounted && identity.RequestId >= 0 && wait == "SHOW_ALLITEM" &&
                code?.Position is { Filename: "N01-1080.ir39", LineNo: 222 } &&
                InputType == GameProc.InputType.IntValue ? NextOwnedItems() : null,
            SceneMediaKeys = ConsoleDisplayLine.CurrentSpriteKeys(lines),
            Primitive = identity.RequestId >= 0 ? NextPrimitiveSurface() : null,
            ButtonSurface = buttons,
            ButtonGeneration = LastButtonGeneration,
            AcceptedQuestCount = mounted && identity.RequestId >= 0 &&
                process is not null && process.SystemState != GameProc.SystemStateCode.Openning
                ? NativeObservation.CaptureAcceptedQuestCount() : null,
            // Existing non-serialized foreground map, indexed by this generation's choices.
            TalentTextRgb = settingColors,
            TrialTextInputComplete = textInputComplete,
            // Retain the serialized trial flag. Plain ERB gets a live-only witness.
            TrialScrollInput = mounted && presentable,
            ScrollTargets = presentable,
            AtScriptedTitle = identity.RequestId >= 0 && (GameProc.ErbLoader.BinarySelected
                ? GlobalStatic.Process?.NextKojo?.AtTitleInput == true
                : process?.SystemState == GameProc.SystemStateCode.Normal && wait == "SYSTEM_TITLE"),
            AtBuiltInTitle = process?.SystemState == GameProc.SystemStateCode.Openning &&
                identity.RequestId >= 0 && InputType == GameProc.InputType.IntValue,
            WaitCallPath = identity.RequestId >= 0 && NativeCallTrace.Enabled ? process?.CaptureNextWaitCallPath() : null,
            // NeedValue also includes button-only and pointer requests. Neither
            // is permission to feed an arbitrary value to this instruction.
            ValueEntry = identity.RequestId >= 0 && !graphicalInput &&
                (buttons is not null || !visualTarget && !pointer) && inputReq is {
                    InputType: GameProc.InputType.IntValue or GameProc.InputType.StrValue or GameProc.InputType.AnyValue } entry
                ? new(entry.OneInput, entry.HasDefValue, emuera == null || emuera.InputMacroEnabled, entry.IsSystemInput) : null,
            AuthorShowsTimer = identity.RequestId >= 0 && inputReq is { DisplayTime: true } &&
                (inputReq.Timelimit > 0 || GlobalStatic.Process?.NextOwnedWait(identity.RequestId) is { Timing: 1 or 3 })
        };
    }
}
