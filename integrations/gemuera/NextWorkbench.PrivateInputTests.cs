#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestScrolledTitleAsync(Control menu, NativeFrame wait)
    {
        var port = menu.GetChildren().OfType<ScrollContainer>().Single();
        var first = menu.FindChildren("*", "Button", true, false).OfType<Button>().First();
        first.GrabFocus();
        await WaitForLayout();
        foreach (var key in new[] { Key.Enter, Key.KpEnter, Key.Space })
        foreach (int strip in new[] { -300, 2, 6 })
        foreach (bool held in new[] { false, true })
        {
            AssertNative(first.HasFocus() && port.GetGlobalRect().Grow(1).Encloses(first.GetGlobalRect()),
                "Title did not reveal its selected command");
            if (held) SendShortcut(key, true);
            port.ScrollVertical = Mathf.RoundToInt(first.Size.Y) - strip;
            await WaitForLayout();
            AssertNative(first.HasFocus() && first.GetGlobalRect().Intersection(port.GetGlobalRect()).Size.Y <= 7,
                "Title row was not clipped");
            if (!held) SendShortcut(key, true);
            SendShortcut(key, true, echo: true);
            SendShortcut(key, false);
            await WaitForLayout();
            AssertNative(_boot.Phase == BootPhase.TitleOverlay && NextBridge.Latest?.SameInput(wait) == true &&
                first.HasFocus() && !first.ButtonPressed && port.GetGlobalRect().Grow(1).Encloses(first.GetGlobalRect()),
                $"Title accepted a hidden {key} at {strip}, held={held}");
        }
        GD.Print("ERATW_TITLE_CLIP:PASS choices=24 hiddenPress=9 hiddenRelease=9 submitted=0");
    }

    private async Task TestPrivateBoardAsync()
    {
        var previous = NextBridge.Latest!;
        var frame = await Act(previous, "", "FRONTEND_BOARD_");
        await WaitForPresentationAsync(frame);
        for (int i = 0; i < 120 && (!_boardReady || !_board.IsVisibleInTree()); i++) await WaitForLayout(1);
        AssertNative(frame.Primitive?.Layers.Length == 1 && _board.IsVisibleInTree() && _boardReady &&
            _board.GetChildCount() == 1, "Missing native CBG");
        var sprite = _board.GetChild<EmueraImage>(0);
        AssertNative(sprite.SourceTexture != null && sprite.IsVisibleInTree() &&
            sprite.VisibilityLayer != 0, "Expected a visible renderer-sourced image");
        var prefs = _preferences.Current;
        var key = (Key)((long)Key.F1 + prefs.PrivacyKey - 1);
        _primitiveArea.GrabFocus();
        var bounds = sprite.GetGlobalRect();
        var point = bounds.Position + bounds.Size * .76f;
        async Task<float> Sample()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var img = GetViewport().GetTexture().GetImage();
            var px = point * GetWindow().ContentScaleFactor;
            var sample = img.GetPixel((int)px.X, (int)px.Y);
            return .2126f * sample.R + .7152f * sample.G + .0722f * sample.B;
        }
        bool pixels = CapturePath != null;
        float initial = pixels ? await Sample() : 0, peak = 0;
        foreach (bool solid in new[] { false, true })
        {
            _preferences.Update(prefs with { PrivacyCurtain = solid });
            for (int i = 0; i < 10; i++)
            {
                SendShortcut(Key.A, true);
                TapShortcut(key);
                SendShortcut(Key.A, false);
                await WaitForLayout(2);
                AssertNative(_privacy && AudioServer.IsBusMute(0) && _shield.Solid == solid &&
                    (sprite.VisibilityLayer == 0 || _board.VisibilityLayer == 0 || !sprite.IsVisibleInTree()) &&
                    PrimitiveBlocked() && _keyDown == null && _mouseDown == null,
                    "Private native image or active gesture remained");
                if (pixels) peak = Math.Max(peak, await Sample());
                PhysicalClick(sprite);
                TapShortcut(Key.B);
                await WaitForLayout(2);
                TapShortcut(key);
                await WaitForLayout(2);
                AssertNative(!_privacy && sprite.IsVisibleInTree() && sprite.VisibilityLayer != 0 &&
                    _board.VisibilityLayer != 0 && _primitiveIntent == null && _keyDown == null && _mouseDown == null &&
                    NextBridge.Latest?.SameInput(frame) == true, "Concealed board accepted input or failed to recover");
            }
        }
        float restored = pixels ? await Sample() : 0;
        _preferences.Update(prefs);
        GD.Print($"ERATW_BOARD_PIXELS gpu={pixels} before={initial:F3} maskedPeak={peak:F3} after={restored:F3}");
        AssertNative(!pixels || initial > .65f && peak < .32f && Math.Abs(initial - restored) < .02f,
            "Native image pixels did not follow privacy");
        GD.Print("ERATW_PRIVATE_BOARD:PASS default=10 curtain=10 media=false input=0 sameWait=true");
    }
}
