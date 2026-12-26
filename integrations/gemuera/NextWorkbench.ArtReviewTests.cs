#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private NextPortraitStage W1SpeakingPortrait =>
        W1Scroll.FindChild("ScrollSpeakingPortrait", true, false) as NextPortraitStage
        ?? throw new InvalidOperationException("No speaker stage in the modern scroll.");

    private void ChooseW1Theme(string id)
    {
        PressW1Button(W1Scroll.W1Settings);
        var key = W1Scroll.W1ThemeKey(id);
        AssertNative(W1InView(key), $"The scroll theme {id} is not on screen.");
        PressW1Button(key);
        W1Key(Key.Escape);
        AssertNative(!W1Scroll.BetaLayerVisible && W1Scroll.W1Theme == id,
            "The selected theme did not survive closing the settings.");
    }

    private async Task TestArtReviewAsync(NativeFrame first)
    {
        await AdvanceW1ReadingAsync(first);
        var frame = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.RequestId != first.RequestId && f.FunctionName == "COM300" && f.InputType == "EnterKey");
        await WaitForPresentationAsync(frame);
        EnsureW1Reading();
        await WaitForLayout(4);
        var scroll = W1Scroll;
        var portrait = W1SpeakingPortrait;
        AssertNative(W1InView(portrait) && portrait.Size.Y >= 650 &&
            portrait.MouseFilter == MouseFilterEnum.Ignore && scroll.Speaker.Text == "Gardener" &&
            frame.Region?.People.Count(person => person.Number == 1 && person.Name == "Gardener") == 1 &&
            scroll.Passage.Text.Contains("keep the lantern lit", StringComparison.Ordinal),
            "W1_ART_REVIEW: the verified speaker needs the full noninteractive scroll stage.");
        if (scroll.Passage.VisibleCharacters >= 0) PressW1Button(scroll.W1Reveal);
        const string capture = "--next-art-review-dir=";
        var directory = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith(capture, StringComparison.Ordinal))
            ?[capture.Length..];
        AssertNative(directory is null || Path.IsPathFullyQualified(directory) && Directory.Exists(directory) &&
            !DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase),
            "Art review captures require a graphical driver and an existing absolute output directory.");
        var oldSize = GetWindow().Size;
        var oldTheme = scroll.W1Theme;
        var wasStill = scroll.W1Still;
        string story = scroll.Passage.Text;
        Color? firstPaper = null;
        try
        {
            SetW1Motion(frame, true);
            foreach (var (id, title) in new[] { ("hakurei_shrine", "warm"), ("scarlet_mansion", "night") })
            {
                ChooseW1Theme(id);
                await WaitForLayout(3);
                AssertNative(W1InView(scroll.Speaker) && scroll.Speaker.Text == "Gardener" &&
                    W1InView(portrait) && !portrait.IsProcessing() && scroll.W1Still,
                    "Speaker identity or motion setting was not respected.");
                var rgb = ((ShaderMaterial)scroll.GetNode<Control>("BetaReading/BetaScrim")
                    .Material).GetShaderParameter("scrim_rgb").AsVector3();
                var scrim = new Color(rgb.X, rgb.Y, rgb.Z);
                var ink = scroll.Passage.GetThemeColor("default_color");
                AssertNative(scrim.IsEqualApprox(scroll.W1Paper) && WorkbenchSurface.Contrast(scrim, ink) >= 4.5 &&
                    (firstPaper is null || !scrim.IsEqualApprox(firstPaper.Value)),
                    "The scroll must apply distinct theme backgrounds with readable text.");
                firstPaper = scrim;
                foreach (var physical in new Vector2I[] { new(1920,1080), new(1280,720) })
                {
                    GetWindow().Size = physical;
                    await WaitForLayout(5);
                    AssertModernTree();
                    AssertNative(GetViewportRect().Size == (Vector2)physical && GetWindow().Size == physical &&
                        scroll.Size == (Vector2)ModernCanvasSize && W1InView(scroll) &&
                        W1InView(scroll.Passage) && W1InView(scroll.Paper) && W1InView(portrait) &&
                        scroll.Passage.Text == story && NextBridge.Latest?.SameInput(frame) == true &&
                        NextBridge.Latest.Receipt == frame.Receipt,
                        "Art review changed the logical canvas, story, visible portrait or active wait.");
                    if (directory is null) continue;
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture()?.GetImage();
                    AssertNative(image is not null && !image.IsEmpty() && image.GetSize() == physical,
                        "Art review did not return exact physical window pixels.");
                    var png = image!.SavePngToBuffer();
                    string name = $"EraTW-AVG-{title}-{physical.X}x{physical.Y}.png";
                    using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew,
                        System.IO.FileAccess.Write);
                    output.Write(png);
                    GD.Print($"ERATW_W1_ART_CAPTURE:PASS {name}");
                }
            }
            SetW1Motion(frame, false);
            await WaitForLayout(2); // The scroll applies its stage motion in the next presentation update.
            AssertNative(portrait.IsVisibleInTree() && portrait.IsProcessing() && NextBridge.Latest?.SameInput(frame) == true,
                "Re-enabling animation changed the wait or left the visible portrait frozen.");
        }
        finally
        {
            GetWindow().Size = oldSize;
            if (scroll.W1Theme != oldTheme) ChooseW1Theme(oldTheme);
            if (scroll.W1Still != wasStill) SetW1Motion(frame, wasStill);
        }
        GD.Print("ERATW_W1_ART_REVIEW:PASS sameWait=true portrait=true themeContrast=true staticOption=true");
    }
}
