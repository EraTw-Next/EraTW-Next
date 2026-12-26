#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestPresentationUiAsync(NativeFrame title)
    {
        await WaitForPresentationAsync(title);
        AssertModernTree();
        await UiWait(() => _boot.OriginalPlaying && _boot.FrameIndex >= 55, "Missing original character sequence");
        if (OS.GetCmdlineUserArgs().Contains("--next-settings-ui-test"))
        {
            await TestSettingsScreens(title);
            GD.Print($"ERATW_UI:PASS scope=settings shots={_uiImages} rects={_rectChecks} pairs={_pairs} overlap=0 clip=0");
            return;
        }
        var menu = _boot.GetNode<Control>("TitleNavigation");
        var track = _boot.GetNode<AudioStreamPlayer>("BadApplePlayer/BadAppleSound");
        AssertNative(track.Playing && track.Stream is AudioStreamMP3 && track.Bus == PresentationBuses.Media,
            "Title did not play the supplied MP3");
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            var port = menu.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().Single();
            var actions = UiControl<HBoxContainer>(menu, "TitleTools");
            AssertNative(!port.GetVScrollBar().Visible &&
                Math.Abs(UiControl<Button>(menu, "TitleChoice0").Size.X - actions.Size.X) <= 1,
                $"Unexpected title scrollbar or misaligned menu at {size}");
            await UiShot($"title-{size.X}", UiLeaves(_boot));
        }
        var index = _boot.FrameIndex;
        var original = FocusOwner;
        TapShortcut(Key.F10);
        await WaitForLayout(3);
        AssertNative(!_boot.Visible && AudioServer.IsBusMute(0) && _boot.FrameIndex == index, "Title leaked");
        TapShortcut(Key.F10);
        await UiWait(() => _boot.FrameIndex > index, "No title resume");
        AssertNative(FocusOwner == original, "Title focus lost");
        await UiResize(UiSizes[0]);
        GD.Print($"ERATW_ORIGINAL:PASS frame={_boot.FrameIndex} played={_boot.PlayedFrames} pcm={track.Playing}");
        await TestMenusUiAsync(title);
        // Sample the actual high-density part of the supplied sequence as
        // well as the sparse silhouette seen during the first title pass.
        await UiWait(() => _boot.FrameIndex >= 540, "Title stream stopped before contrast pass", 25);
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            await UiShot($"title-dense-{size.X}", UiLeaves(_boot));
        }
        await UiResize(UiSizes[0]);
        await TestSettingsScreens(title);
        await TestAuthorUiAsync(UiControl<Button>(_boot, "TitleAuthor"), title, true);
        var enter = UiLeaves(menu).OfType<Button>().Single(b => b.Text.Contains("开始新游戏"));
        PhysicalClick(enter);
        var window = _mediaWindow!;
        var surface = window.GetNode<MediaSurface>("MediaSurface");
        var seen = new HashSet<long>();
        var timed = await WaitFor(f => f.FunctionName == "PRINT_IMAGE_ANIMATION" && f.TimeoutMs > 0);
        await WaitForPresentationAsync(timed);
        GD.Print($"ERATW_GRID mode=scroll type={timed.InputType} keys={string.Join("/",timed.SceneMediaKeys ?? [])} complete={timed.TrialTextInputComplete} surface={timed.ButtonSurface?.Targets.Length} primitive={timed.Primitive != null} count={timed.Choices.Length} ready={MediaOnlyWait(timed)}");
        await WaitForLayout(3);
        await CaptureDisplay(CapturePath!, "atlas-start");
        long epoch = -1;
        while (NextBridge.Latest?.FunctionName == timed.FunctionName)
        {
            if (window.Visible)
            {
                if (epoch < 0) epoch = window.Epoch;
                AssertNative(window.Epoch == epoch && surface.Texture?.GetWidth() == 180 &&
                    surface.Texture?.GetHeight() == 180 && surface.DecoderId == null, "Atlas shape or epoch");
                if (seen.Add(surface.FrameIndex) && seen.Count is 2 or 7)
                    await UiShot($"atlas-{seen.Count}", window, _sceneToolbar, _dialoguePaper, _send);
            }
            await WaitForLayout(1);
        }
        AssertNative(seen.Count >= 7, $"Only {seen.Count} observed atlas frames, mode=scroll claimed={window.IsPlaying}");
        var cue = await WaitFor(f => f.FunctionName == "UI_VISIT" && f.InputType is "EnterKey" or "AnyKey");
        await WaitForPresentationAsync(cue);
        await UiWait(() => window.Visible && window.Epoch > epoch && surface.DecoderId.HasValue,
            $"No GIF in the mounted archive: {string.Join(",", cue.SceneMediaKeys ?? [])}");
        long gif = window.Epoch, start = surface.FrameIndex;
        await UiWait(() => surface.FrameIndex > start, "GIF remained still");
        AssertNative(surface.Texture?.GetWidth() == 240 && surface.Texture?.GetHeight() == 298 &&
            surface.StretchMode == TextureRect.StretchModeEnum.KeepAspectCentered, $"GIF shape {surface.Texture?.GetSize()}");
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            AssertNative(window.Visible && window.Epoch == gif, "Media lost its safe area");
            await UiShot($"gif-{size.X}", [window, .. UiLeaves(window), .. UiLeaves(_sceneToolbar),
                _dialoguePaper, .. UiLeaves(_readingActions), _send]);
        }
        TapShortcut(Key.F10);
        await WaitForLayout(2);
        AssertNative(!window.Visible && AudioServer.IsBusMute(0), "GIF still visible");
        TapShortcut(Key.F10);
        await UiResize(UiSizes[0]);
        AssertNative(window.Visible && window.Epoch == gif, "Lost GIF after privacy");
        _send.GrabFocus();
        SendShortcut(Key.V, true, alt: true);
        SendShortcut(Key.V, false, alt: true);
        await WaitForLayout(2);
        var smaller = UiControl<Button>(window, "Shrink");
        AssertNative(smaller.HasFocus(), "Alt+V did not focus media tools");
        float scale = _preferences.Current.MediaLayout.Scale;
        TapShortcut(Key.Enter);
        await WaitForLayout(2);
        AssertNative(_preferences.Current.MediaLayout.Scale < scale, "Keyboard zoom failed");
        TapShortcut(Key.Tab);
        await WaitForLayout(2);
        AssertNative(UiControl<Button>(window, "Grow").HasFocus(), "Keyboard media cycle failed");
        TapShortcut(Key.Space);
        await WaitForLayout(2);
        TapShortcut(Key.Escape);
        AssertNative(_send.HasFocus() && Math.Abs(_preferences.Current.MediaLayout.Scale - scale) < .01f &&
            NextBridge.Latest!.SameInput(cue), "Floating focus or wait was lost");
        bool audio = AudioServer.IsBusMute(0);
        PhysicalClick(_readingMute);
        AssertNative(AudioServer.IsBusMute(0) != audio && _readingMute.ButtonPressed, "Mute did not reach master");
        PhysicalClick(_readingMute);
        AssertNative(AudioServer.IsBusMute(0) == audio && !_readingMute.ButtonPressed, "Mute did not restore");
        PhysicalClick(_pin);
        AssertNative(!_tail.Following && _tail.Visible, "Could not pin the current passage");
        PhysicalClick(_pin);
        AssertNative(_tail.Following && !_tail.Visible, "Could not resume following");
        PhysicalClick(_autoRead);
        AssertNative(_pace.Mode == ReadingSpeed.Auto && _autoRead.ButtonPressed, "Auto did not arm");
        PhysicalClick(_fastRead);
        AssertNative(_pace.Mode == ReadingSpeed.Fast && !_autoRead.ButtonPressed, "Fast/auto not exclusive");
        PhysicalClick(_fastRead);
        AssertNative(_pace.Mode == ReadingSpeed.Manual && NextBridge.Latest!.SameInput(cue), "Could not cancel");
        PhysicalClick(_send);
        var question = await WaitFor(f => f.Choices.Length == 2 && f.Revision > cue.Revision);
        await WaitForPresentationAsync(question);
        await WaitForLayout(4);
        AssertNative(!window.IsPlaying && !window.Visible && window.Epoch > gif && surface.Texture == null, "GIF leak");
        GD.Print($"ERATW_ARCHIVE:PASS atlasFrames={seen.Count} epoch={epoch}/{gif}/{window.Epoch} gif=240x298");
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            AssertNative(!_transcript.Text.Contains("[1]") && _transcript.Text.Contains("风铃") &&
                _choices.Columns == 2 && _choiceLabels[0].Text == "在廊下等候", "Event duplicated menu text");
            await UiShot($"event-{size.X}", [.. UiLeaves(_sceneToolbar), _dialoguePaper, _input, _send,
                .. UiLeaves(_readingActions), .. UiLeaves(_choices)]);
        }
        PhysicalClick(_choiceButtons[0]);
        var choices = await WaitFor(f => f.Choices.Length == 8);
        await WaitForPresentationAsync(choices);
        await UiResize(UiSizes[0]);
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            AssertNative(_choiceButtons.Take(8).All(b => _choiceScroll.GetGlobalRect().Grow(1).Encloses(b.GetGlobalRect())),
                "A short command was below the fold");
            await UiShot($"commands-{size.X}", [.. UiLeaves(_sceneToolbar), _dialoguePaper, _input, _send,
                .. UiLeaves(_readingActions), .. UiLeaves(_choices)]);
        }
        await UiResize(UiSizes[0]);
        await TestAuthorUiAsync(_authorKey, choices, false);
        _choiceButtons[0].GrabFocus();
        TapShortcut(Key.Down);
        AssertNative(_choiceButtons[2].HasFocus(), "Grid down changed column");
        TapShortcut(Key.Right);
        TapShortcut(Key.Up);
        AssertNative(_choiceButtons[1].HasFocus(), "Grid right/up changed row");
        TapShortcut(Key.Left);
        AssertNative(_choiceButtons[0].HasFocus() && NextBridge.Latest!.SameInput(choices), "Grid traversal consumed a wait");
        await TestReadingContextAsync();
        PhysicalClick(_findCommand);
        await WaitForLayout(4);
        var filter = UiControl<LineEdit>(_tools, "CommandSearch");
        AssertNative(filter.HasFocus(), "Command search did not take focus");
        filter.Text = "物品";
        filter.EmitSignal(LineEdit.SignalName.TextChanged, filter.Text);
        await WaitForLayout(3);
        await UiShot("command-filter", UiLeaves(_tools));
        TapShortcut(Key.F10);
        AssertNative(!_privacy && _overlays.Top == UiLayer.Search &&
            UiLeaves(_tools).OfType<Button>().Count(b => b.Name.ToString().StartsWith("FindAction")) == 1,
            "Command filter leak");
        TapShortcut(Key.Down);
        AssertNative(FocusOwner == UiControl<Button>(_tools, "FindAction4"), "Filter arrow selected hidden action");
        TapShortcut(Key.Escape);
        await WaitForLayout(3);
        AssertNative(_findCommand.HasFocus() && NextBridge.Latest!.SameInput(choices), "Search back changed the decision");
        await TestMapUiAsync(CapturePath!);
        GD.Print($"ERATW_UI:PASS shots={_uiImages} rects={_rectChecks} pairs={_pairs} overlap=0 clip=0");
    }
}
