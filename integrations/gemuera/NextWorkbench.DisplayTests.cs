#nullable enable
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private string? CapturePath => OS.GetCmdlineUserArgs()
        .FirstOrDefault(s => s.StartsWith("--next-capture-dir=", StringComparison.Ordinal))?["--next-capture-dir=".Length..];

    private async Task CaptureDisplay(string directory, string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        AssertNative(image.GetSize() == GetWindow().Size &&
            image.SavePng(Path.Combine(directory, name + ".png")) == Error.Ok,
            $"Capture {name}: {image.GetSize()} instead of {GetWindow().Size}");
        if (name.StartsWith("reading-", StringComparison.Ordinal))
        {
            var text = _transcript.GetGlobalRect();
            float factor = GetWindow().ContentScaleFactor;
            var origin = ((Vector2I)(text.End * factor)) - new Vector2I(0, 235);
            origin.X = (int)(text.Position.X * factor);
            using var glyphs = image.GetRegion(new Rect2I(origin, new Vector2I((int)(text.Size.X * factor), 235)));
            AssertNative(glyphs.SavePng(Path.Combine(directory, "glyphs-" + name + ".png")) == Error.Ok, "Glyph capture");
        }
    }

    private void OnScreen(params Control[] controls)
    {
        var visible = controls.Where(c => c.IsVisibleInTree()).ToArray();
        var viewport = GetViewportRect().Grow(1);
        for (int i = 0; i < visible.Length; i++)
        {
            var rect = visible[i].GetGlobalRect();
            AssertNative(rect.HasArea() && viewport.Encloses(rect),
                $"{visible[i].Name} at {rect} outside {viewport} window={GetWindow().Size} size={Size}");
            for (int j = 0; j < i; j++)
                AssertNative(!rect.Intersects(visible[j].GetGlobalRect()),
                    $"{visible[i].Name} at {rect} overlaps {visible[j].Name} at {visible[j].GetGlobalRect()}");
        }
    }

    private void PhysicalClick(Control target)
    {
        var pos = target.GetGlobalRect().GetCenter() * GetWindow().ContentScaleFactor;
        foreach (bool down in new[] { true, false })
        {
            using var click = new InputEventMouseButton { Position = pos, GlobalPosition = pos, Pressed = down,
                ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0 };
            GetViewport().PushInput(click, false);
        }
    }

    private void ClickReadingFooter(Button target, bool? edge = null)
    {
        Vector2 point = target.GetGlobalRect().GetCenter();
        Viewport port = _readingDialog;
        if (_readingDialog.IsEmbedded())
        {
            point += _readingDialog.Position;
            port = GetViewport();
        }
        foreach (bool press in new[] { true, false })
        {
            if (edge.HasValue && edge != press) continue;
            using var click = new InputEventMouseButton { Position = point, GlobalPosition = point,
                ButtonIndex = MouseButton.Left, Pressed = press, ButtonMask = press ? MouseButtonMask.Left : 0 };
            port.PushInput(click, true);
        }
    }

    private async Task ReleaseInDialogAsync(Key code, NativeFrame wait)
    {
        SendShortcut(code, true, ctrl: code == Key.Ctrl);
        PhysicalClick(_themeOpen);
        await WaitForLayout(2);
        PhysicalClick(_readingSize);
        await WaitForLayout(3);
        AssertNative(EditingPalette && _readingDialog.Visible, $"Did not open dialog for {code}");
        using var release = new InputEventKey { Keycode = code, Pressed = false };
        (_readingDialog.IsEmbedded() ? GetViewport() : _readingDialog).PushInput(release, true);
        ClickReadingFooter(_readingDialog.GetCancelButton());
        await WaitForLayout(2);
        TapShortcut(Key.Escape);
        await WaitForLayout(2);
        AssertNative(!EditingPalette && !_readingDialog.Visible && NextBridge.Latest is { } current &&
            current.SameInput(wait) && current.Receipt == wait.Receipt, $"Child key release changed input at {code}");
    }

    private async Task TestInterruptedFooterAsync(NativeFrame wait)
    {
        var preferences = _preferences.Current;
        var privacyKey = (Key)((long)Key.F1 + preferences.PrivacyKey - 1);
        _preferences.Update(preferences with { PrivacyCurtain = true });
        foreach (var button in new[] { _readingDialog.GetOkButton(), _readingDialog.GetCancelButton() })
        foreach (bool keyboard in new[] { false, true })
        {
            void ChangeButton(bool press)
            {
                if (!keyboard) { ClickReadingFooter(button, press); return; }
                if (press) button.GrabFocus();
                using var space = new InputEventKey { Keycode = Key.Space, Pressed = press };
                (_readingDialog.IsEmbedded() ? GetViewport() : _readingDialog).PushInput(space, true);
            }
            ChangeButton(true);
            await WaitForLayout(1);
            AssertNative(button.ButtonPressed, "Reading footer was not pressed");
            TapShortcut(privacyKey);
            await WaitForLayout(1);
            AssertNative(_privacy && _shield.Solid, "Missing child curtain");
            ChangeButton(false);
            TapShortcut(privacyKey);
            await WaitForLayout(2);
            AssertNative(_readingDialog.Visible && !_privacy && !button.ButtonPressed &&
                button.GetDrawMode() is not (BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed) &&
                NextBridge.Latest?.SameInput(wait) == true, "Child retained a press across privacy");
        }
        _preferences.Update(preferences);
    }

    private async Task TestLayoutDialogAsync(NativeFrame wait)
    {
        var start = GetWindow().Size;
        string draft = _input.Text;
        var small = new Vector2I(640, 360);
        var original = (_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme);
        void CheckFooter()
        {
            AssertNative(_readingDialog.Visible, "Reading dialog not opened");
            var client = new Rect2(Vector2.Zero, _readingDialog.Size);
            foreach (var item in new[] { _readingDialog.GetOkButton(), _readingDialog.GetCancelButton() })
            {
                var at = item.GetGlobalRect();
                AssertNative(at.HasArea() && item.IsVisibleInTree() && client.Encloses(at),
                    $"Reading footer clipped in dialog: {at}, {client}");
                if (!_readingDialog.IsEmbedded()) continue;
                at.Position += _readingDialog.Position;
                AssertNative(GetViewportRect().Encloses(at), $"Reading footer outside viewport: {at}, {Size}");
            }
        }
        GetWindow().Size = small;
        await WaitForLayout(6);
        _actionHeading.GrabFocus();
        SendShortcut(Key.Key1, true);
        AssertNative(_hotkeys.Digits == "1", "First preview was unavailable");
        PhysicalClick(_themeOpen);
        await WaitForLayout();
        int cases = 0;
        foreach (int px in new[] { 18, 24, 30, 36 })
        {
            foreach (int spacing in ReadingSpacings)
            {
                foreach (int gutter in ReadingGutters)
                {
                    SaveReadingLayout(px, spacing, gutter, 1);
                    await WaitForLayout(2);
                    PhysicalClick(_readingSize);
                    await WaitForLayout(3);
                    CheckFooter();
                    if (cases == 0)
                    {
                        using var up = new InputEventKey { Keycode = Key.Key1, Pressed = false };
                        (_readingDialog.IsEmbedded() ? GetViewport() : _readingDialog).PushInput(up, true);
                    }
                    if (px == 36 && spacing == 8 && gutter == 24)
                    {
                        for (int j = 0; j < 3; ++j)
                        {
                            GetWindow().Size = start;
                            await WaitForLayout(5);
                            CheckFooter();
                            GetWindow().Size = small;
                            await WaitForLayout(5);
                            CheckFooter();
                        }
                        if (CapturePath is { } dir) await CaptureDisplay(dir, "compact-type");
                    }
                    if (cases < 10) await TestInterruptedFooterAsync(wait);
                    var target = (++cases & 1) == 0 ? _readingDialog.GetOkButton() : _readingDialog.GetCancelButton();
                    ClickReadingFooter(target);
                    await WaitForLayout(2);
                    AssertNative(!_readingDialog.Visible && _input.Text == draft && NextBridge.Latest?.SameInput(wait) == true,
                        $"Reading footer at {px}/{spacing}/{gutter} open={_readingDialog.Visible} " +
                        $"draft={_input.Text == draft} wait={NextBridge.Latest?.SameInput(wait)}");
                }
            }
        }
        TapShortcut(Key.Escape);
        await WaitForLayout();
        SaveReadingLayout(original._readingPoints, original._readingSpacing, original._readingGutter, original._readingLayoutTheme);
        GetWindow().Size = start;
        await WaitForLayout(6);
        AssertNative(!EditingPalette && _input.Text == draft && NextBridge.Latest?.SameInput(wait) == true,
            "Settings changed an action or a draft");
        PhysicalClick(_transcript);
        await WaitForLayout(2);
        TapShortcut(Key.Key1);
        AssertNative(_hotkeys.Digits == "1" && _choiceButtons[0].HasFocus() &&
            NextBridge.Latest?.SameInput(wait) == true, "Lost first digit after key release in the reading dialog");
        TapShortcut(Key.Escape);
        GD.Print($"ERATW_TYPE_DIALOG:PASS combinations={cases} resize=3 interrupted=40 ok=20 cancel=20 mouse=20 space=20 sameWait=true firstDigit=true");
    }

    private async Task TestDisplayAsync(NativeFrame wait, bool floating)
    {
        if (CapturePath is not { } directory) return;
        var original = _preferences.Current;
        var start = GetWindow().Size;
        var area = new Vector2I(640, 360);
        if (floating)
        {
            var docked = original with { ArtLayout = original.ArtLayout with { Dock = DockEdge.Left, Scale = .85f },
                MediaLayout = original.MediaLayout with { Dock = DockEdge.Right, Scale = 1.15f } };
            _preferences.Update(docked);
            _artPanel!.SetLayout(docked.ArtLayout);
        }
        foreach (var (width, height, percent) in new[] { (1920,1080,100), (2560,1440,125), (2560,1440,150), (3840,2160,200) })
        {
            string tag = $"{width}-{percent}";
            var full = new Vector2I(width, height);
            GetWindow().Size = full;
            _preferences.Update(_preferences.Current with { ScalePercent = percent });
            await WaitForLayout(8);
            var scale = GetWindow().ContentScaleFactor;
            AssertNative(GetWindow().Size == full && Mathf.IsEqualApprox(scale, percent / 100f) &&
                (Size * scale - (Vector2)full).Length() < 2, $"Physical size mismatch {full} / {Size} at {scale}");
            await CaptureDisplay(directory, (floating ? "options-" : "reading-") + tag);
            OnScreen(_sceneToolbar, _dialoguePaper, _input, _send, _pager, _choiceScroll, _mediaWindow!, _artPanel!);
            GD.Print($"ERATW_DPI {tag} dense={floating} scale={scale} body={Size} input={_input.GetGlobalRect()}");
            if (!floating)
            {
                AssertNative(_openSettings.IsVisibleInTree() && _input.Text == "未提交的草稿", "No settings or draft");
                PhysicalClick(_openSettings);
                await WaitForLayout();
                AssertNative(DrawerOpen, $"Missed settings opening at {tag}");
                var close = (Button)_drawer.FindChild("SettingsClose", true, false)!;
                OnScreen(close);
                await CaptureDisplay(directory, "drawer-" + tag);
                PhysicalClick(close);
                await WaitForLayout();
                AssertNative(!DrawerOpen && _input.Text == "未提交的草稿", $"Missed settings close at {tag}");
                _input.GrabFocus();
            }
            else
            {
                var art = _artPanel!;
                var clip = _mediaWindow!;
                AssertNative(art.Visible && clip.Visible, $"Missing windows at {tag}");
                var first = (art.GetGlobalRect(), clip.GetGlobalRect());
                for (int i = 0; i < 3; i++)
                {
                    GetWindow().Size = area;
                    await WaitForLayout(7);
                    if (i == 0) await CaptureDisplay(directory, "compact-" + tag);
                    AssertNative(GetWindow().Size == area && GetWindow().ContentScaleFactor == 1,
                        $"Small window: {GetWindow().Size} / {Size}");
                    OnScreen(_sceneToolbar, _dialoguePaper, _input, _send, _pager, _choiceScroll, art, clip);
                    AssertNative(_transcript.Size.Y >= _transcript.GetThemeFont("normal_font").GetHeight(_readingType),
                        $"Compact dialogue cannot show one line: {_transcript.Size}");
                    OnScreen(_historyOpen, _themeOpen, _inlineToggle, _previousChoices, _nextChoices, _input, _send);
                    AssertNative(_openSettings.IsVisibleInTree(), "No room for settings on the compact fixture");
                    PhysicalClick(_openSettings);
                    await WaitForLayout();
                    var close = (Button)_drawer.FindChild("SettingsClose", true, false)!;
                    AssertNative(DrawerOpen && close.IsVisibleInTree(), "Close unavailable in compact mode");
                    OnScreen(close);
                    if (i == 0) await CaptureDisplay(directory, "compact-drawer-" + tag);
                    PhysicalClick(close);
                    await WaitForLayout();
                    AssertNative(!DrawerOpen, "Failed to close the compact drawer");
                    _input.GrabFocus();
                    GetWindow().Size = full;
                    await WaitForLayout(7);
                    OnScreen(_sceneToolbar, _input, _send, _pager, _choiceScroll, art, clip);
                    AssertNative(art.Visible && clip.Visible && _input.HasFocus() &&
                        art.GetGlobalRect().IsEqualApprox(first.Item1) && clip.GetGlobalRect().IsEqualApprox(first.Item2),
                        $"Lost docking at {tag} round {i}: {first} -> {art.GetGlobalRect()}/{clip.GetGlobalRect()}");
                }
            }
            AssertNative(NextBridge.Latest?.SameInput(wait) == true, "DPI operation changed live input");
        }
        GetWindow().Size = start;
        _preferences.Update(original);
        _artPanel!.SetLayout(original.ArtLayout);
        await WaitForLayout(8);
        if (floating) GD.Print("ERATW_DISPLAY:PASS nativeFramebuffers=4 shrinkRestore=12 physicalClicks=true");
        else await CaptureReadingThemes(directory);
    }

    private async Task CaptureReadingThemes(string directory)
    {
        // Put a real solid/split matte immediately behind the reading surface.
        var background = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        var half = new ColorRect { Color = Colors.White, MouseFilter = MouseFilterEnum.Ignore };
        _dialoguePaper.AddChild(background);
        _dialoguePaper.MoveChild(background, _readingMargins.GetIndex());
        background.AddChild(half);
        half.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        half.AnchorLeft = .5f;
        foreach (int theme in new[] { 1, 2, 3 })
        {
            SaveReadingLayout(24, 8, 24, theme);
            await WaitForLayout(6);
            foreach (string type in new[] { "black", "white", "split" })
            {
                background.Color = type == "white" ? Colors.White : Colors.Black;
                half.Visible = type == "split";
                await WaitForLayout(2);
                await CaptureDisplay(directory, $"theme-{theme}-{type}");
            }
        }
        background.Free();
        SaveReadingLayout(18, 4, 12, 0);
        await WaitForLayout(6);
    }
}
