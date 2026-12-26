#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private ReadingContextBar? _readingContextBar;
    private NativeFrame? _readingContextFrame;
    private ReadingContext? _readingContext;

    private void BuildReadingContextBar()
    {
        var bar = _readingContextBar = new ReadingContextBar();
        _stageCaption.GetParent().AddChild(bar);
        _shield.ProtectImage(bar);
        bar.InspectRequested += InspectReadingActor;
    }

    private static ReadingContext? ProjectReadingContext(NativeFrame? frame)
    {
        if (frame is not { Ended: false, Error: null, RequestId: >= 0, AtBuiltInTitle: false,
            AtScriptedTitle: false, Region: { Status: "observed", Current: { } here } region }) return null;
        string clock = ReadingContext.Moment(here.Day, here.Time);
        long? player = NativeStatus.ReadNumber(frame, "master");
        var actors = region.People.Where(p => p.Index != player && !string.IsNullOrWhiteSpace(p.Id) &&
            p.Name != null && SafeTravelLabel(p.Name.Trim()) && region.People.Count(a => a.Id == p.Id) == 1)
            .OrderByDescending(p => p.IsTarget).Select(person =>
            {
                var target = BindObservedTarget(frame, person.Id)?.Choice;
                bool canSelect = target != null && (uint)target.ChoiceIndex < (uint)frame.Choices.Length &&
                    frame.Choices[target.ChoiceIndex].Value == target.Value &&
                    frame.Choices[target.ChoiceIndex].Label == target.Label &&
                    frame.Choices.Count(c => c.Value == target.Value) == 1;
                return new ReadingActor(person.Id, person.Name!.Trim(), person.IsTarget,
                    ProjectObservedRelationships(person)?.Affection, canSelect);
            }).ToArray();
        return actors.Length == 0 && clock.Length == 0 ? null : new ReadingContext(clock, actors, frame.TimeoutMs > 0);
    }

    private void UpdateReadingContextBar()
    {
        if (_readingContextBar is not { } bar) return;
        if (_closing || _transitioning || _privacy || !FloatingAllowed || NativeSurfaceActive ||
            _scroll is { Visible: true } || _originalWorld || !_sceneStage.IsVisibleInTree() ||
            !_stageCaption.IsVisibleInTree() || _shown is not { } frame || OpeningWait ||
            CurrentCommandWait() != KeyOf(frame))
        {
            bar.Present(null, 0, 0);
            return;
        }
        if (!ReferenceEquals(frame, _readingContextFrame))
        {
            _readingContextFrame = frame;
            _readingContext = ProjectReadingContext(frame);
        }
        PositionReadingContext(bar, _readingContext);
    }

    private void PositionReadingContext(ReadingContextBar bar, ReadingContext? data)
    {
        var canvas = _stageCaption.GetParentControl()!;
        var start = new Vector2(_stageCaption.Position.X, _stageCaption.GetRect().End.Y + 9);
        float width = Math.Min(326, canvas.Size.X - start.X - 12);
        float height = Math.Min(ReadingContext.Header + ReadingContext.Row * 3, canvas.Size.Y - start.Y - 12);
        // Work with the final stage geometry, before the floating-window coordinator runs.
        void Avoid(Control? control)
        {
            if (control is null || !control.IsVisibleInTree() || width <= 0 || height <= 0) return;
            var rect = control.GetGlobalRect().Grow(7);
            var origin = canvas.GlobalPosition + start;
            if (!rect.Intersects(new Rect2(origin, new(width, height)))) return;
            if (rect.Position.X - origin.X >= 224) width = rect.Position.X - origin.X;
            else height = rect.Position.Y - origin.Y;
        }
        Avoid(_mediaPortrait);
        Avoid(_portrait);
        Avoid(_artFirstSpeaker);
        Avoid(_stageStatus);
        Avoid(_dialoguePaper);
        Avoid(_readingRail);
        Avoid(_diagnostics);
        bar.Position = start;
        bar.Present(data, width, height);
    }

    // Neutral fixture only. This separate card has no interaction callback and does not
    // replace the live frame, the wait binding, or a character portrait.
    private async System.Threading.Tasks.Task TestReadingContextAsync()
    {
        var card = new ReadingContextBar();
        var context = ProjectReadingContext(NeutralMapFrame());
        AssertNative(context is { People.Length: 2, Clock.Length: > 0 }, "Missing neutral context.");
        _stageCaption.GetParent().AddChild(card);
        try
        {
            foreach (var size in UiSizes)
            {
                await UiResize(size);
                PositionReadingContext(card, context);
                await WaitForLayout(3);
                AssertNative(card.IsVisibleInTree() && _sceneStage.GetGlobalRect().Encloses(card.GetGlobalRect()),
                    "Neutral card did not fit the reading stage.");
                await UiShot($"context-neutral-{size.X}", UiLeaves(card).Append(card)
                    .Append(_stageCaption).Append(_dialoguePaper).ToArray());
            }
        }
        finally { card.Hide(); card.QueueFree(); }
        await UiResize(UiSizes[0]);
    }

    // Inspection never submits. The roster's existing ConfirmWorldTarget rebinds
    // the only advertised candidate and uses DispatchPresented on confirmation.
    private void InspectReadingActor(ReadingContext data, string id)
    {
        if (!ReferenceEquals(_readingContext, data) || _readingContextBar is not { Visible: true } ||
            !FloatingAllowed || _originalWorld || OpeningWait || _scroll is { Visible: true } ||
            NativeSurfaceActive || MustKeepNativeVisible() || _shown is not { TimeoutMs: <= 0 } frame ||
            !ReferenceEquals(_readingContextFrame, frame) || CurrentCommandWait() != KeyOf(frame) ||
            frame.Region?.People.Count(p => p.Id == id) != 1) return;
        GoToWorld(WorldPage.People, focus: false);
        if (_worldPage == WorldPage.People && _worldRoster?.Inspect(id, focus: true) != true)
            GoToWorld(WorldPage.Reading, focus: true);
    }
}
