#nullable enable
using System;
using System.Linq;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private string _actionTitle = "当前行动";
    private PresentedCommand ProjectCommand(NativeFrame frame, NativeChoice choice, string? label = null) =>
        _interactionMap.Route(choice.Source?.Function ?? frame.FunctionName, label ?? choice.Label,
            choice.Value, frame.Choices.Length);

    // Do not alter the event stream, history search text or role annotations.
    private int PresentedEcho()
    {
        if (_shown is not { Ended: false, Choices.Length: >= 2 } frame ||
            !_choiceScroll.Visible || NextBridge.Latest?.SameInput(frame) != true)
            return 0;
        return CommandEcho.Count(Newest(), frame.Choices.Select(c => c.Label).ToArray());

        System.Collections.Generic.IEnumerable<string> Newest()
        {
            for (var node = _screen.Last; node != null; node = node.Previous)
            {
                if (node.Value.Voice != null || _screenRoles.ContainsKey(node.Value.Sequence)) yield break;
                yield return node.Value.Raw;
            }
        }
    }

    private void ArrangeDecisionGrid()
    {
        if (_choices == null || !_choiceScroll.Visible) return;
        int count = 0, chars = 0;
        for (int i = 0; i < _choiceButtons.Length && _choiceButtons[i].Visible; ++i)
        {
            count++;
            chars = Math.Max(chars, _choiceLabels[i].Text.Length);
        }
        float width = _choiceScroll.Size.X;
        // Leave room for scroll bar, button insets and a fallback glyph per cell.
        int columns = count >= 2 && _hostArea.Size.Y >= 505 && _readingType <= 23 && chars <= 12 &&
            width >= 2 * (chars * _readingType + 42) + 26
            ? (count >= 9 && width >= 3 * Math.Max(172, chars * _readingType + 42) + 36 ? 3 : 2) : 1;
        if (_choices.Columns != columns) _choices.Columns = columns;
    }

    private NativeFrame? _searchWait;

    // Text search cannot substitute for a pointer surface or an atlas permit.
    private static bool TextChoiceAllowed(NativeFrame frame, NativeChoice choice) =>
        frame.ButtonSurface is null && frame.Primitive is null && !string.IsNullOrWhiteSpace(choice.Label) &&
        frame.Choices.Count(c => c.Value == choice.Value) == 1 && ScrollOptionAllowed(frame, choice);

    private static bool Searchable(NativeFrame frame) =>
        frame is { Choices.Length: > 0, ButtonSurface: null, InputType: "IntValue" or "StrValue" } &&
        !AtlasMenu(frame) && !HomeMenu(frame) && ScrollView.IsNativeConfirmation(frame) &&
        frame.Choices.Any(c => TextChoiceAllowed(frame, c));

    // Browsing an unchanged timed question never queues an input. The action
    // still has to resolve its index and a live WaitKey on release.
    private bool CanBrowseQuestion(NativeFrame frame)
    {
        if (frame.TimeoutMs <= 0) return ScrollReady() && CurrentCommandWait() == KeyOf(frame);
        return !PresentationOwnsInput && _scroll is { Visible: true } && ReferenceEquals(_boundScroll, frame) &&
            NextBridge.Latest is { ScrollTargets: true, Primitive: null, ButtonSurface: null } live &&
            live.TimeoutMs == frame.TimeoutMs && KeyOf(frame).SameDecision(KeyOf(live)) &&
            frame.Choices.SequenceEqual(live.Choices) && CurrentCommandWait() == KeyOf(live) &&
            ScrollSafe(live) && NextBridge.CanSubmitPlayer(live);
    }

    private void FindAction()
    {
        if (_shown is not { } frame || !Searchable(frame) || !CanBrowseQuestion(frame) ||
            !OpenPanel(UiLayer.Search, DismissSearch, focusFallback: _tools.FocusSafeControl)) return;
        _searchWait = frame;
        var context = ScrollView.ReadChoiceSwitchContext(frame);
        var actions = frame.Choices.Select((c, i) =>
        {
            var (state, label) = ScrollView.ProjectChoiceSwitch(frame, i, c.Label, context);
            (_, label) = ScrollView.ProjectTimeStop(frame, c, state, label);
            var command = ProjectCommand(frame, c, label);
            var intent = new ChoiceIntent(frame, c.Value, command, i);
            return new SheetAction("FindAction" + i, command.Caption, $"{command.Section}   ·   {command.Caption}   ·   {c.Value}",
                () =>
                {
                    if (_overlays.Top != UiLayer.Search || !ReferenceEquals(_searchWait, frame)) return;
                    _overlays.Back();
                    ActivatePresented(intent);
                }, command.Dangerous);
        }).Where((_, i) => TextChoiceAllowed(frame, frame.Choices[i])).ToArray();
        _tools.SetSkin(_drawer.Appearance);
        _tools.Search("查找行动", actions);
        OnSheetChanged();
    }

    private void DismissSearch()
    {
        _searchWait = null;
        _tools.Hide();
        OnSheetChanged();
    }

    private void ActivatePresented(ChoiceIntent intent)
    {
        if (ResolveChoice(intent) == null) return;
        if (intent.Command.Dangerous)
        {
            ConfirmUi(intent.Command.Caption + "？", "确认后将执行此操作，未保存的内容可能丢失。",
                intent.Command.Caption, () => SubmitIntent(intent));
            return;
        }
        SubmitIntent(intent);
    }
}
