#nullable enable
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task<NativeFrame> TestTimedCueAsync(NativeFrame frame)
    {
        await ResizeReadingFixtureAsync(new Vector2I(720, 420));
        var view = _scroll!;
        var ordinary = _modernSlots.Hud.FindChild("TimedInputNotice", true, false) as Label;
        AssertNative(ordinary is not null && !ordinary.IsVisibleInTree() && !view.FixtureTimer.IsVisibleInTree(), "Untimed input already showed a time limit.");
        var visible = await Act(frame, "86", "NEXT_CUE_VISIBLE");
        await WaitForPresentationAsync(visible);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var cue = ordinary!;
        var input = view.FixtureInput;
        var submit = view.FixtureSend;
        AssertNative(input.IsVisibleInTree() && input.Editable && input.AccessibilityName == "请输入整数" &&
            submit.IsVisibleInTree() && !submit.Disabled && view.FixtureTimer.IsVisibleInTree(),
            "A timed value wait did not expose a real scroll numeric editor.");
        OnScreen(cue, input, submit, view.FixtureHeading);
        AssertPendingScroll(visible);
        AssertNative(visible.TimeoutMs == 4000 && cue.IsVisibleInTree() &&
            cue.Text == "限时输入" && GetWindow().GetVisibleRect().Grow(1).Encloses(cue.GetGlobalRect()),
            "Visible native TINPUT had no readable, on-screen non-countdown cue.");
        AssertNative(visible.AuthorShowsTimer &&
            !System.Text.Json.JsonSerializer.Serialize(visible).Contains(nameof(NativeFrame.AuthorShowsTimer),
                StringComparison.Ordinal), "Author visibility leaked into the native API frame.");
        AssertNative(visible.SessionId == frame.SessionId && visible.RequestId == NextBridge.Latest?.RequestId &&
            NextBridge.Latest?.Receipt == visible.Receipt && !cue!.HasFocus(),
            "Timed indicator focused itself or changed the native request.");
        ToggleSettings();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(DrawerOpen && !cue!.IsVisibleInTree() && !ScrollReady(), "Cue duplicated the settings drawer.");
        ToggleSettings();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(cue!.IsVisibleInTree() && NextBridge.Latest?.RequestId == visible.RequestId,
            "Returning to reading lost the cue or restarted the timer request.");
        AssertPendingScroll(visible);
        input.Text = "181";
        submit.GrabFocus();
        PushEnter();
        var hidden = await WaitFor(f => f.SessionId == visible.SessionId && f.RequestId != visible.RequestId &&
            Transcript(f).Contains("NEXT_CUE_HIDDEN", StringComparison.Ordinal));
        await WaitForPresentationAsync(hidden);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertNative(hidden.TimeoutMs == 4000 && !hidden.AuthorShowsTimer && !cue.IsVisibleInTree() &&
            !view.FixtureTimer.IsVisibleInTree() && input.Text.Length == 0 &&
            hidden.Receipt is { Outcome: "handled", Value: "181" } receipt && receipt.RequestId == visible.RequestId &&
            Transcript(hidden).Contains("NEXT_CUE_VISIBLE_RESULT:181", StringComparison.Ordinal),
            "Hidden author timer was disclosed or the visible result changed.");
        AssertPendingScroll(hidden);
        input.Text = "182";
        PhysicalClick(submit);
        var result = await WaitFor(f => f.SessionId == hidden.SessionId && f.RequestId != hidden.RequestId &&
            Transcript(f).Contains("NEXT_CUE_HIDDEN_RESULT:182", StringComparison.Ordinal));
        await WaitForPresentationAsync(result);
        AssertNative(result.SessionId == frame.SessionId && result.TimeoutMs <= 0 && !cue.IsVisibleInTree() &&
            !view.FixtureTimer.IsVisibleInTree() && result.Receipt is { Outcome: "handled", Value: "182" } final &&
            final.RequestId == hidden.RequestId,
            "Cue leaked past the timer or the native choice did not finish.");
        await ResizeReadingFixtureAsync(new Vector2I(1280, 720));
        GD.Print("ERATW_TIMED_CUE:PASS visible=true hidden=true sameVM=true modernOnly=true");
        return result;
    }
}
