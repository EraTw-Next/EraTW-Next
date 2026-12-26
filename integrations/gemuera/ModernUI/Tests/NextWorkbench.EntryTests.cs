#nullable enable
using Godot;
using System;
using System.Linq;

public partial class NextWorkbench
{
    private void AssertModernTree()
    {
        var nodes = GetTree().Root.FindChildren("*", "", true, false);
        var offender = nodes.FirstOrDefault(n => n is EmueraContent or FirstWindow or NextNativeSurface);
        AssertNative(offender == null && _scroll != null && _modernSlots.Play.IsAncestorOf(_scroll) &&
            nodes.OfType<ScrollView>().Count() == 1, $"Forbidden or missing surface: {offender?.GetPath()}");
    }

    private async System.Threading.Tasks.Task CheckModernEntryAsync()
    {
        try
        {
            var frame = await WaitFor(f => f.RequestId >= 0);
            await WaitForPresentationAsync(frame);
            await WaitForLayout(8);
            AssertModernTree();
            AssertNative(_scroll!.IsVisibleInTree() && _scroll.Size == (Vector2)ModernCanvasSize &&
                _nativeMain.GetChildren().All(child => child is not Control) && _shown!.SameInput(frame),
                "Missing modern stage or changed first wait.");
            AssertNative(_nativeMain.GetNodeOrNull<ModernGameAudio>("GameAudio") != null, "Audio transport absent.");
            var current = EraTW.Next.GEmuera.NextBridge.Latest;
            AssertNative(current is { ScrollTargets: true, ValueEntry: not null } &&
                _shown!.TrialScrollInput && _shown.Choices.SequenceEqual(current.Choices) &&
                !System.Text.Json.JsonSerializer.Serialize(current).Contains("ScrollTargets", StringComparison.Ordinal),
                "The live ERB input witness is missing or leaked into the serialized contract.");
            GD.Print($"ERATW_MODERN_ENTRY:PASS root={SceneFilePath} stage={_scroll.Name} vm={frame.InputType} clip={_boot.OriginalPlaying}");
            await CloseAsync(0);
        }
        catch (Exception failure)
        {
            GD.PushError("ERATW_MODERN_ENTRY:FAIL " + failure);
            await CloseAsync(1);
        }
    }
}
