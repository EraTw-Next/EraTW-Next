#nullable enable
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestReadingHeightAsync(NativeFrame wait)
    {
        var profile = _preferences.Current;
        var original = GetWindow().Size;
        var (type, spacing, gutter, theme) = (_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme);
        var bar = _transcript.GetVScrollBar();
        async Task Settle()
        {
            await WaitForLayout(6);
            for (int i = 0; i < 120 && (_tail.Restoring || !_transcript.IsFinished()); ++i)
                await WaitForLayout(1);
            AssertNative(_transcript.IsFinished() && !_tail.Restoring, "Reading layout did not settle");
        }
        // Earlier pointer and keyboard tests can leave the reader browsing history.
        if (_tail.Visible)
        {
            PhysicalClick(_tail);
            await Settle();
        }
        AssertNative(_tail.Following, "Need a following transcript before checking the last line");
        var cases = new[]
        {
            (640, 388, 18, 100), (640, 390, 18, 100), (640, 488, 18, 100), (640, 492, 18, 100),
            (640, 360, 34, 100), (640, 360, 36, 100), (918, 492, 36, 100), (919, 520, 36, 100),
            (919, 360, 36, 100), (920, 360, 36, 100), (920, 360, 18, 100), (936, 390, 30, 100),
            (960, 492, 18, 100), (1280, 720, 36, 200)
        };
        foreach (var (width, height, points, scale) in cases)
        {
            _preferences.Update(profile with { ScalePercent = scale }, persist: false);
            ApplyReadingLayout(points, 8, 24, 2);
            GetWindow().Size = new Vector2I(width, height);
            await Settle();
            int last = _transcript.GetLineCount() - 1;
            var box = _transcript.GetGlobalRect();
            var top = _transcript.GetLineOffset(last) - bar.Value;
            var line = _transcript.GetLineHeight(last);
            string detail = $"{width}x{height} font={points} box={box} page={bar.Page} line={line} top={top}";
            AssertNative(GetWindow().Size == new Vector2I(width, height) && GetWindow().ContentScaleFactor == scale / 100f &&
                _transcript.IsVisibleInTree() && _tail.Following && _transcript.GetVisibleLineCount() > 0 &&
                line > 0 && bar.Page >= line && top >= 0 && top + line <= bar.Page + 1,
                "Last line clipped " + detail);
            AssertNative(_choiceScroll.IsVisibleInTree() && _choiceScroll.Size.Y >= _choiceButtons[0].Size.Y &&
                _pager.IsVisibleInTree() && _input.IsVisibleInTree() && _send.IsVisibleInTree(),
                "Missing decision controls " + detail);
            OnScreen(_sceneToolbar, _dialoguePaper, _actionHeading, _choiceScroll, _pager, _input, _send);
            if (CapturePath is { } dir) await CaptureDisplay(dir, $"threshold-{width}-{height}-{points}");
            var point = box.GetCenter();
            foreach (bool down in new[] { true, false })
            {
                using var wheel = new InputEventMouseButton { Position = point, GlobalPosition = point,
                    ButtonIndex = MouseButton.WheelUp, Pressed = down, Factor = 1 };
                GetViewport().PushInput(wheel, true);
            }
            await WaitForLayout(2);
            AssertNative(_tail.IsVisibleInTree() && box.Encloses(_tail.GetGlobalRect()),
                $"Reading badge missing or clipped at {_tail.GetGlobalRect()} " + detail);
            if (width == 919 && height == 360)
            {
                int anchor = _transcript.GetParagraphCount() / 2;
                bar.Value = _transcript.GetParagraphOffset(anchor) + 3;
                await WaitForLayout(2);
                GetWindow().Size = new Vector2I(920, height);
                await Settle();
                AssertNative(_tail.IsVisibleInTree() && !_tail.Following &&
                    _transcript.GetGlobalRect().Encloses(_tail.GetGlobalRect()) &&
                    System.Math.Abs(bar.Value - _transcript.GetParagraphOffset(anchor) - 3) <= 1,
                    "Resizing across the stage breakpoint lost the reading position " + detail);
            }
            PhysicalClick(_tail);
            await WaitForLayout(3);
            AssertNative(!_tail.Visible && _tail.Following && bar.Value + bar.Page >= bar.MaxValue - 1 &&
                NextBridge.Latest is { } latest && latest.SameInput(wait) && latest.Receipt == wait.Receipt,
                "Could not return to the same reading tail " + detail);
        }
        _preferences.Update(profile, persist: false);
        GetWindow().Size = original;
        ApplyReadingLayout(type, spacing, gutter, theme);
        await Settle();
        GD.Print($"ERATW_READING_HEIGHT:PASS cases={cases.Length} lastLine=true badge=true anchor=true sameWait=true");
    }
}
