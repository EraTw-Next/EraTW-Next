#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private static ReadingContext? ProjectReadingContext(NativeFrame? frame)
    {
        if (frame is not { Ended: false, Error: null, RequestId: >= 0, AtBuiltInTitle: false,
            AtScriptedTitle: false, Region: { Status: "observed", Current: { } here } region }) return null;
        string clock = ReadingContext.Moment(here.Day, here.Time);
        long? player = NativeStatus.ReadNumber(frame, "master");
        var actors = region.People.Where(p => !string.IsNullOrWhiteSpace(p.Id) &&
            p.Name != null && SafeTravelLabel(p.Name.Trim()) && region.People.Count(a => a.Id == p.Id) == 1)
            .OrderByDescending(p => p.IsTarget).ThenBy(p => p.Index == player).Select(person =>
            {
                var target = BindObservedTarget(frame, person.Id)?.Choice;
                bool canSelect = target != null && (uint)target.ChoiceIndex < (uint)frame.Choices.Length &&
                    frame.Choices[target.ChoiceIndex].Value == target.Value &&
                    frame.Choices[target.ChoiceIndex].Label == target.Label &&
                    frame.Choices.Count(c => c.Value == target.Value) == 1;
                string display = person.Name!.Trim();
                if (person.Index == player) display += " · 自己";
                else
                {
                    var same = region.People.Where(p => p.Index != player && p.Name?.Trim() == display)
                        .OrderBy(p => p.Index).ToArray();
                    if (same.Length > 1) display += " · 同名 " + (Array.FindIndex(same, p => p.Id == person.Id) + 1);
                }
                return new ReadingActor(person.Id, display, person.IsTarget,
                    person.Index == player ? null : ProjectObservedRelationships(person)?.Affection, canSelect);
            }).ToArray();
        return actors.Length == 0 && clock.Length == 0 ? null : new ReadingContext(clock, actors, frame.TimeoutMs > 0);
    }

    // Neutral fixture only. This separate card has no interaction callback and does not
    // replace the live frame, the wait binding, or a character portrait.
    private async System.Threading.Tasks.Task TestReadingContextAsync()
    {
        var card = new ReadingContextBar();
        var context = ProjectReadingContext(NeutralMapFrame());
        AssertNative(context is { People.Length: 2, Clock.Length: > 0 }, "Missing neutral context.");
        var view = _scroll!;
        view.AddChild(card);
        card.Position = new Vector2(28, 130);
        void Present(ReadingContext? data) => card.Present(data, 326, ReadingContext.Header + ReadingContext.Row * 3);
        try
        {
            foreach (var size in UiSizes)
            {
                await UiResize(size);
                Present(context);
                await WaitForLayout(3);
                AssertNative(card.IsVisibleInTree() && view.GetGlobalRect().Encloses(card.GetGlobalRect()),
                    "Neutral card did not fit the reading stage.");
                await UiShot($"context-neutral-{size.X}", UiLeaves(card).Append(card)
                    .Append(view.Passage).ToArray());
            }
            await UiResize(UiSizes[0]);
            var group = context! with { People = [.. context!.People,
                new("p3", "岚", false, null, false), new("p4", "初雪", false, null, false)] };
            string? id = null;
            card.InspectRequested += (_, key) => id = key;
            Present(group);
            await WaitForLayout(3);
            await UiShot("context-roster", [card, .. UiLeaves(card)]);
            PhysicalClick(card.Entry("")!);
            AssertNative(id == "", "More than three people lost their roster entry");
            PhysicalClick(card.Entry("p1")!);
            AssertNative(id == "p1" && card.Entry("p4") == null, "Actor row rebound to a hidden person");
        }
        finally { card.Hide(); card.QueueFree(); }
        await UiResize(UiSizes[0]);
    }

}
