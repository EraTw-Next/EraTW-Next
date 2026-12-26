#nullable enable
using System;
using System.Threading.Tasks;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private async Task TestFixedCanvasAsync()
    {
        try
        {
            var frame = await WaitFor(f => f.RequestId >= 0);
            await WaitForPresentationAsync(frame);
            AssertModernTree();
            // Original ERB's transient branch ends at an ordinary untimed WAIT.
            // Use it rather than photographing the test launch's action menu.
            frame = await Act(frame, "60", "NEXT_TRANSIENT_DONE");
            await WaitForPresentationAsync(frame);
            AssertNative(frame.InputType == "EnterKey" && _scroll!.IsVisibleInTree(),
                "Art-first fixture did not reach an ordinary readable wait.");
            var window = GetWindow();
            Vector2I canvas = new(1920, 1080);
            Rect2 stablePassage = default;
            int stableFont = 0;
            foreach (var size in new Vector2I[] { canvas, new(1280, 720), new(1280, 800) })
            {
                window.Size = size;
                for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(window.Size == size && GetViewportRect().Size == (Vector2)canvas,
                    $"Fixed canvas lost: actual={window.Size} logical={GetViewportRect().Size}");
                AssertModernTree();
                var stage = _scroll!.GetGlobalRect();
                var passage = _scroll.Passage.GetGlobalRect();
                var font = _scroll.Passage.GetThemeFontSize("normal_font_size");
                AssertNative(stage.Grow(.5f).Encloses(passage) && passage.HasArea() && stage.Size == canvas,
                    $"Modern scroll lost its reading room: {stage} {passage}.");
                if (stableFont == 0) { stablePassage = passage; stableFont = font; }
                AssertNative(stablePassage == passage && font == stableFont,
                    "Resize changed the logical type or passage measure.");
                var scale = Mathf.Min(size.X / 1920f, size.Y / 1080f);
                var transform = window.GetStretchTransform();
                AssertNative(transform.Scale.IsEqualApprox(new Vector2(scale, scale)),
                    $"Non-uniform canvas transform: {transform}");
                AssertNative(NextBridge.Latest?.RequestId == frame.RequestId,
                    "Changing the window consumed the native wait.");
                GD.Print($"ERATW_FIXED_CANVAS:PASS physical={size} logical={canvas} scale={scale} type={font} passage={passage}");
            }
            ToggleSettings();
            await WaitForLayout();
            AssertNative(DrawerOpen, "Settings did not mount above the modern canvas.");
            ToggleSettings();
            await WaitForLayout();
            AssertModernTree();
            AssertNative(!DrawerOpen && window.GetVisibleRect().Size == (Vector2)canvas &&
                NextBridge.Latest?.RequestId == frame.RequestId, "Panel changed the pending wait.");
            GD.Print("ERATW_FIXED_CANVAS_MODERN:PASS scroll=true sameWait=true");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_FIXED_CANVAS:FAIL " + failure);
            GetTree().Quit(1);
        }
    }
}
