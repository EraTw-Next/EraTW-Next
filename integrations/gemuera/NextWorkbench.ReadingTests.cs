#nullable enable
using Godot;
using System;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private async Task TestReadingAsync(NativeFrame reading)
    {
        async Task Settle()
        {
            for (int i = 0; i < 120; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (_transcript.IsFinished() && !_tail.Restoring && i > 4) return;
            }
            throw new TimeoutException($"Reading layout at {_surfaceMode} {_transcript.Size}");
        }

        void Wheel(MouseButton wheel)
        {
            Vector2 at = _transcript.GetGlobalRect().GetCenter();
            foreach (bool down in new[] { true, false })
            {
                using var input = new InputEventMouseButton { Position = at, GlobalPosition = at,
                    CtrlPressed = true, ButtonIndex = wheel, Pressed = down, Factor = 1 };
                GetViewport().PushInput(input, true);
            }
        }

        await Settle();
        if (_inlineToggle.IsVisibleInTree() && !_inlineToggle.Disabled)
        {
            _inlineToggle.EmitSignal(BaseButton.SignalName.Pressed);
            await Settle();
        }
        AssertNative(_input.Editable && reading.InputType == "StrValue" && _transcript.Text.Contains("段落499") &&
            _transcript.Text.Contains("FRONTEND_MARKER") && _screen.Count >= 500,
            $"No 500-line input: {_surfaceMode} {reading.InputType} {_screen.Count} {_input.Editable} " +
            $"legacy={reading.RequiresLegacy} {_inlineToggle.Visible}/{_inlineToggle.Disabled}");
        _input.Text = "未提交的草稿";
        _input.GrabFocus();
        int original = _readingType;
        Wheel(MouseButton.WheelUp);
        await Settle();
        AssertNative(_readingType == ReadingScale.Step(original, 1) &&
            _transcript.GetThemeFontSize("normal_font_size") == _readingType, "Ctrl+Wheel did not zoom exactly once");
        Wheel(MouseButton.WheelDown);
        await Settle();
        AssertNative(_readingType == original && _input.HasFocus(), "Ctrl+Wheel changed focus or failed to restore size");
        var bar = _transcript.GetVScrollBar();
        double worst = 99;
        foreach (int theme in new[] { 1, 2, 3 })
        {
            SaveReadingLayout(24, 8, 24, theme);
            await Settle();
            var ink = _transcript.GetThemeColor("default_color");
            var matte = ((StyleBoxFlat)_transcript.GetThemeStylebox("normal")).BgColor;
            foreach (var background in new[] { Colors.Black, Colors.White, new Color(.5f, .5f, .5f) })
                worst = Math.Min(worst, WorkbenchSurface.Contrast(ink, background.Blend(matte)));
            AssertNative(_transcript.GetThemeConstant("line_separation") == 8 &&
                _readingMargins.GetThemeConstant("margin_left") == 24 && bar.MaxValue - bar.Page - bar.Value <= 1,
                $"Reading theme {theme} lost its tail or padding");
        }
        using var config = new ConfigFile();
        AssertNative(config.Load(PlayerSettingPath("next-reading.cfg")) == Error.Ok &&
            config.GetValue("reading", "points").AsInt32() == 24 && config.GetValue("reading", "theme").AsInt32() == 3 &&
            worst >= 4.5 && _input.Text == "未提交的草稿" && NextBridge.Latest?.SameInput(reading) == true,
            "Typography did not persist, had low contrast or modified input.");
        SaveReadingLayout(18, 4, 12, 0);
        await Settle();
        GD.Print($"ERATW_TYPE:PASS lines={_screen.Count} scale=true themes=9 minimum={worst:F2} persisted=true sameWait=true");
    }
}
