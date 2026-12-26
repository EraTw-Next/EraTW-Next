#nullable enable
using System;
using System.Threading.Tasks;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private void AssertScrollFit(Vector2I size)
    {
        AssertModernTree();
        var view = _scroll!;
        var play = _modernSlots.Play;
        Vector2 design = new(1920, 1080);
        float scale = Math.Min(size.X / design.X, size.Y / design.Y);
        Vector2 expected = ((Vector2)size - design * scale) / 2;
        AssertNative(GetWindow().Size == size && GetViewportRect().Size == (Vector2)size &&
            play.Size == (Vector2)size && play.GetGlobalTransform().Scale.IsEqualApprox(Vector2.One) &&
            GetWindow().GetStretchTransform().Scale.IsEqualApprox(Vector2.One),
            $"Host or viewport was stretched: window={GetWindow().Size} root={GetViewportRect()} play={play.Size}.");
        var bounds = view.GetGlobalRect();
        AssertNative(view.Size == design && view.GetGlobalTransform().Scale.IsEqualApprox(Vector2.One * scale) &&
            bounds.Size.IsEqualApprox(design * scale) && bounds.Position.DistanceTo(expected) <= .72f &&
            play.GetGlobalRect().Grow(.6f).Encloses(bounds) && bounds.Grow(.6f).Encloses(view.Passage.GetGlobalRect()),
            $"Scroll transform or centering changed: area={size} design={view.Size} stage={bounds} expected={expected}.");
    }

    private async Task TestFixedCanvasAsync()
    {
        try
        {
            var frame = await WaitFor(f => f.RequestId >= 0);
            await WaitForPresentationAsync(frame);
            AssertModernTree();
            frame = await Act(frame, "60", "NEXT_TRANSIENT_DONE");
            await WaitForPresentationAsync(frame);
            AssertNative(frame.InputType == "EnterKey" && _scroll!.IsVisibleInTree(),
                "Fixture did not reach an ordinary readable wait.");
            var view = _scroll!;
            Rect2? measured = null;
            int type = view.DrawerSize;
            foreach (var size in new Vector2I[] { new(1920, 1080), new(1280, 720), new(1280, 800),
                new(3840, 2160), new(1920, 800), new(1280, 720) })
            {
                await ResizeReadingFixtureAsync(size);
                AssertScrollFit(size);
                var passage = view.Passage;
                var local = view.GetGlobalTransform().AffineInverse() * passage.GetGlobalRect();
                measured ??= local;
                AssertNative(passage.IsVisibleInTree() && local.HasArea() && measured.Value.IsEqualApprox(local) &&
                    passage.GetThemeFontSize("normal_font_size") == type && type > 0 &&
                    ScrollReady() && _boundScroll?.SameInput(frame) == true,
                    $"Resize changed the logical passage or pending input: local={local} initial={measured}.");
                AssertPendingScroll(frame);
                GD.Print($"ERATW_FIXED_CANVAS:PASS physical={size} logical={view.Size} scale={view.Scale.X} type={type} passage={local}");
            }

            PhysicalClick(view.GetNode<Button>("ModeNavigation/ScrollSettings"));
            await WaitForLayout();
            AssertNative(DrawerOpen && !ScrollReady(), "Physical settings hit missed the scaled scroll.");
            AssertPendingScroll(frame);
            TapShortcut(Key.Escape);
            await WaitForLayout();
            AssertNative(!DrawerOpen && ScrollReady(), "Closing settings did not restore scroll ownership.");
            AssertPendingScroll(frame);
            AssertModernTree();
            var media = _mediaWindow!;
            var notice = UiControl<Label>(view, "BetaMessage");
            string missing = System.IO.Path.Combine(_gameRoot, "missing_scene_probe.mp4");
            AssertNative(media.Play(missing, media.Epoch + 1), "Cannot start missing-media check.");
            await UiWait(() => notice.IsVisibleInTree() && notice.Text.Contains("场景媒体未播放"),
                "Missing scene media failed silently.");
            AssertNative(!media.Visible && !media.IsPlaying && !notice.Text.Contains(missing) &&
                notice.MouseFilter == MouseFilterEnum.Ignore && ScrollReady(), "Media failure exposed a path or blocked input.");
            AssertPendingScroll(frame);
            GD.Print("ERATW_MISSING_SCENE:PASS notice=true sameWait=true input=true");
            PhysicalClick(view.Passage);
            var result = await WaitFor(f => f.SessionId == frame.SessionId && f.RequestId != frame.RequestId &&
                Transcript(f).Contains("NEXT_TRANSIENT_CONTINUED", StringComparison.Ordinal));
            AssertNative(result.Receipt is { Outcome: "handled" } receipt && receipt.RequestId == frame.RequestId,
                "Clicking the scaled passage did not consume the original wait.");
            GD.Print("ERATW_FIXED_CANVAS_MODERN:PASS scroll=true sameWait=true physical=true");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_FIXED_CANVAS:FAIL " + failure);
            await CloseAsync(1);
        }
    }
}
