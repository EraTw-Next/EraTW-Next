using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private async Task ProbeWindowModes()
    {
        var app = new Control();
        AddChild(app);
        app.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shield = new PrivacyShield();
        var panel = new ColorRect { Color = new Color("142330") };
        app.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        using var pixels = Image.CreateEmpty(96, 64, false, Image.Format.Rgba8);
        pixels.Fill(new Color("ff5500"));
        using var texture = ImageTexture.CreateFromImage(pixels);
        var tile = new TextureRect { Texture = texture, Position = new(20, 20) };
        app.AddChild(tile);
        app.AddChild(shield);
        shield.Bind(app, _ => false);
        var input = new HotkeyLayer();
        var prefs = new PresentationSettings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        input.Bind(new HotkeyFocusRouter(), prefs, (_, _) => HotkeyFocus.Editing, _ => -1);
        app.AddChild(input);
        int count = 0;
        input.FullscreenChanged += () => count++;
        async Task Paint()
        {
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        async Task<Color> Pixel()
        {
            await Paint();
            using var frame = GetViewport().GetTexture().GetImage();
            return frame.GetPixel(64, 48);
        }

        Require((await Pixel()).R > .95, "control texture did not draw");
        shield.Apply(true, false);
        Require((await Pixel()).R < .2, "visibility mask exposed texture");
        shield.Apply(true, true);
        await Paint();
        using (var frame = GetViewport().GetTexture().GetImage())
        {
            var expected = frame.GetPixel(0, 0);
            for (int x = 2; x < frame.GetWidth(); x += 13)
            for (int y = 2; y < frame.GetHeight(); y += 13)
                Require(frame.GetPixel(x, y) == expected, "curtain exposed pixels");
        }
        shield.Apply(false, false);
        Require((await Pixel()).R > .95, "texture did not return");
        var window = GetWindow();
        var initial = window.Mode;
        var oldSize = window.Size;
        foreach (var code in new[] { Key.F11, Key.Enter })
        for (int i = 0; i < 6; i++)
        {
            int previous = count;
            foreach (var step in new[] { 0, 1, 2 })
            {
                using var key = new InputEventKey { Keycode = code, AltPressed = code == Key.Enter,
                    Pressed = step < 2, Echo = step == 1 };
                window.PushInput(key, true);
            }
            await Paint();
            var target = i % 2 == 0 ? Window.ModeEnum.Fullscreen : initial;
            Require(count == previous + 1 && window.Mode == target,
                $"{code} {i} expected={target} got={window.Mode} toggles={count}");
        }
        Require(window.Size == oldSize, $"round trip resized {oldSize} to {window.Size}");
        int toggles = 0;
        input.Privacy += concealOnly =>
        {
            if (concealOnly && input.Covered) return;
            toggles++;
            input.Covered = !input.Covered;
            shield.Apply(input.Covered, true);
        };
        var dialog = new Window { Visible = false, ForceNative = true, Size = new(420, 280) };
        app.AddChild(dialog);
        dialog.AddChild(new ColorRect { Color = Colors.Orange, Size = dialog.Size });
        dialog.Show();
        await Paint();
        foreach (Key code in new[] { Key.F10, Key.F8 })
        {
            prefs.Update(prefs.Current with { PrivacyKey = code == Key.F8 ? 8 : 10 }, persist: false);
            int before = toggles;
            for (int i = 0; i < 20; i++)
            {
                bool conceal = i % 2 == 0;
                foreach (bool down in new[] { true, false })
                {
                    using var key = new InputEventKey { Keycode = code, CtrlPressed = conceal, Pressed = down };
                    dialog.PushInput(key, true);
                }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shot = dialog.GetTexture().GetImage();
                var color = shot.GetPixel(95, 95);
                Require(toggles == before + i + 1 && (color.R < .2f) == conceal,
                    $"Child window leaked: {code} {i} {toggles} {color}");
            }
        }
        dialog.Hide();
        dialog.QueueFree();
        await Paint();
        GD.Print($"ERATW_WINDOW_MODES:PASS fullscreen=12 exactRestore={oldSize} maskPixels=true solidPixels=true dialog=20");
        app.QueueFree();
        await Frame();
    }
}
