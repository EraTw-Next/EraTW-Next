#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestChoiceEdgesAsync(NativeFrame wait)
    {
        const int slot = 4;
        var button = _choiceButtons[slot];
        int checks = 0;
        foreach (bool top in new[] { true, false })
        foreach (bool held in new[] { false, true })
        foreach (var (pixels, key, sameFrame) in new[]
        {
            (1, Key.Enter, false), (2, Key.Enter, false), (3, Key.KpEnter, false),
            (4, Key.Space, false), (5, Key.None, false), (6, Key.None, false), (2, Key.Enter, true)
        })
        {
            _actionHeading.GrabFocus();
            TapShortcut(Key.Key5);
            await WaitForLayout();
            var view = _choiceScroll.GetGlobalRect();
            void Confirm(bool down)
            {
                if (key != Key.None) SendShortcut(key, down);
                else if (pixels == 6)
                {
                    var p = view.Intersection(button.GetGlobalRect()).GetCenter();
                    using var click = new InputEventMouseButton { Position = p, GlobalPosition = p,
                        ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 };
                    GetViewport().PushInput(click, true);
                }
                else
                {
                    using var accept = new InputEventAction { Action = "ui_accept", Pressed = down };
                    GetViewport().PushInput(accept, true);
                }
            }
            var detail = $"top={top} held={held} pixels={pixels} sameFrame={sameFrame}";
            AssertNative(button.HasFocus() && view.Grow(1).Encloses(button.GetGlobalRect()),
                $"Bad preview {detail} index={_hotkeys.PreviewIndex} row={button.GetGlobalRect()} view={view}");
            if (held)
            {
                Confirm(true);
                AssertNative(_pressedChoices[slot] != null, "Inactive press " + detail);
            }
            _choiceScroll.ScrollVertical = Mathf.RoundToInt(button.Position.Y +
                (top ? button.Size.Y - pixels : pixels - view.Size.Y));
            if (!sameFrame)
            {
                await WaitForLayout(2);
                AssertNative(view.Intersection(button.GetGlobalRect()).Size.Y == pixels, "Wrong strip " + detail);
            }
            if (!held)
            {
                Confirm(true);
                await WaitForLayout(2);
                if (key == Key.Enter) SendShortcut(Key.Enter, true, echo: true);
                AssertNative(_pressedChoices[slot] == null, "Armed a clipped choice " + detail);
            }
            Confirm(false);
            await WaitForLayout(2);
            AssertNative(view.Grow(1).Encloses(button.GetGlobalRect()) && button.HasFocus() &&
                _pressedChoices.All(p => p == null) && _submittedRevision != wait.Revision &&
                NextBridge.Latest is { } latest && latest.SameInput(wait) && latest.Receipt == wait.Receipt,
                $"Clipped choice confirmed or not revealed {detail} row={button.GetGlobalRect()} view={view}");
            ++checks;
            TapShortcut(Key.Escape);
        }
        GD.Print($"ERATW_CHOICE_EDGES:PASS checks={checks} pixels=1-6 top=true bottom=true held=true sameWait=true");
    }

    private async Task TestChoiceWrappingAsync(NativeFrame wait)
    {
        const int slot = 6;
        var original = _preferences.Current;
        var size = GetWindow().Size;
        int type = _readingType;
        var button = _choiceButtons[slot];
        var label = _choiceLabels[slot];
        string text = label.Text;
        // Stress the rendered caption only. Keep the native choice, value and wait intact.
        string longText = "07 " + string.Concat(Enumerable.Repeat("夜風と月、。……「」漢字 A1 123，！？中文——……", 14)) + "END";
        label.Text = longText;
        MeasureChoice(slot);
        foreach (var (width, height, scale, points) in new[]
        {
            (640, 360, 200, 18), (412, 780, 200, 18), (360, 640, 200, 18),
            (1280, 720, 200, 18), (3840, 2160, 200, 18), (1280, 720, 100, 23),
            (640, 360, 100, 36), (640, 360, 200, 18)
        })
        {
            GetWindow().Size = new Vector2I(width, height);
            _preferences.Update(original with { ScalePercent = scale }, persist: false);
            SetReadingType(points);
            await WaitForLayout(5);
            _actionHeading.GrabFocus();
            TapShortcut(Key.Key7);
            await WaitForLayout();
            var view = _choiceScroll.GetGlobalRect();
            var row = button.GetGlobalRect();
            float shaped = label.GetCombinedMinimumSize().Y;
            string detail = $"{width}x{height} scale={scale} type={points} fixed={_fixedCanvasPreview} " +
                $"height={row.Size.Y} text={shaped} view={view.Size.Y}";
            AssertNative(button.HasFocus() && label.Text == longText && label.GetLineCount() > 2 &&
                label.GetVisibleLineCount() == label.GetLineCount() && row.Encloses(label.GetGlobalRect()) &&
                row.Size.Y >= shaped && row.Size.Y <= shaped + 15 && row.Position.Y == view.Position.Y,
                $"Bad wrapped choice {detail} row={row} label={label.GetGlobalRect()}");
            await WaitForLayout();
            AssertNative(row == button.GetGlobalRect(), "Unstable choice " + detail);
            int pages = 0;
            while (button.GetGlobalRect().End.Y > view.End.Y && pages < 50)
            {
                int before = _choiceScroll.ScrollVertical;
                TapShortcut(Key.Pagedown);
                await WaitForLayout(2);
                int step = _choiceScroll.ScrollVertical - before;
                AssertNative(step > 0 && step < view.Size.Y && button.HasFocus(), "Skipped text " + detail);
                ++pages;
            }
            AssertNative(Math.Abs(label.GetGlobalRect().End.Y - view.End.Y) <= 1 && pages > 0,
                "Inaccessible final line " + detail);
            SendShortcut(Key.Enter, true);
            AssertNative(_pressedChoices[slot]?.Value == wait.Choices[slot].Value, "Cannot confirm " + detail);
            _actionHeading.GrabFocus();
            SendShortcut(Key.Enter, false);
            AssertNative(NextBridge.Latest?.SameInput(wait) == true && _submittedRevision != wait.Revision,
                "Paging submitted a choice " + detail);
            GD.Print($"ERATW_CHOICE_WRAP:PASS {detail} pages={pages} lastLine=true");
        }
        // Keep focus throughout the change. Taking focus again would hide
        // a row pushed out by the new heights of the choices above it.
        foreach (var target in new[] { _choiceButtons[4], button, _choiceButtons[8] })
        {
            target.GrabFocus();
            await WaitForLayout();
            foreach (int points in new[] { 36, 18 })
            {
                SetReadingType(points);
                await WaitForLayout(4);
                var view = _choiceScroll.GetGlobalRect();
                var row = target.GetGlobalRect();
                AssertNative(target.HasFocus() && view.Intersection(row).Size.Y >= Math.Min(row.Size.Y, view.Size.Y) - 1,
                    $"Choice left viewport on resize to {points}px: row={row} view={view}");
            }
        }
        GD.Print("ERATW_CHOICE_REFLOW:PASS rows=3 sizes=18/36/18 focus=true");
        _actionHeading.GrabFocus();
        label.Text = text;
        GetWindow().Size = size;
        _preferences.Update(original, persist: false);
        SetReadingType(type);
        _choiceScroll.ScrollVertical = 0;
        await WaitForLayout(6);
    }
}
