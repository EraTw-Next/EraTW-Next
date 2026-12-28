using System.Diagnostics;
using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeWindow(string root)
    {
        // Headless root windows can be 64x64. Exercise real GUI dispatch in a fixed viewport.
        var viewport = new SubViewport { Size = new Vector2I(1280, 720) };
        AddChild(viewport);
        var host = new Control { Size = new Vector2(1280, 720) };
        viewport.AddChild(host);
        var draft = new LineEdit { Text = "等待输入" };
        viewport.AddChild(draft);
        draft.GrabFocus();
        var window = new SceneMediaWindow();
        IWindowMediaPlayer player = window;
        host.AddChild(window);
        var surface = window.GetNode<MediaSurface>("MediaSurface");
        var video = Path.Combine(root, "sample.mp4");
        var gif = Path.Combine(root, "sample.gif");
        int errors = 0;
        player.PlaybackFailed += _ => errors++;
        WindowMediaLayout? saved = null;
        bool? muted = null;
        player.LayoutChanged += layout => saved = layout;
        player.MuteChanged += value => muted = value;

        async Task Until(Func<bool> ready)
        {
            var timer = Stopwatch.StartNew();
            while (!ready())
            {
                Require(timer.Elapsed.TotalSeconds < 8, $"window stalled at epoch {player.Epoch}: {surface.Failure}");
                await Frame();
            }
        }

        void Mouse(Vector2 at, MouseButton button, bool pressed)
        {
            using var input = new InputEventMouseButton
            {
                Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed,
                ButtonMask = pressed && button == MouseButton.Left ? MouseButtonMask.Left : 0
            };
            viewport.PushInput(input, true);
        }

        void Click(Control target, MouseButton button = MouseButton.Left)
        {
            var point = target.GetGlobalRect().GetCenter();
            Mouse(point, button, true);
            Mouse(point, button, false);
            Require(draft.HasFocus(), $"Draft focus after {target.Name} was {viewport.GuiGetFocusOwner()?.Name}");
        }

        await Frame();
        Require(!window.Visible && player.Epoch == -1 && !player.IsPlaying && !player.Play(video, -1), "initial epoch");
        player.SetVolume(.4f);
        Require(player.Play(video, 0) && !player.Play(gif, 0), "single open per epoch");
        Require(!window.Visible && !player.IsPlaying, "pre-roll was exposed");
        await Until(() => player.IsPlaying && surface.PlayedFrames > 0);
        var sound = surface.GetNode<AudioStreamPlayer>("MediaSound");
        Require(!window.Visible && surface.Texture != null && sound.VolumeLinear == 0,
            "Decoded frame covered the scroll or played audio before receiving a safe area");
        window.SetSafeArea(new Rect2(Vector2.Zero, host.Size));
        Require(window.Visible && surface.Texture != null && Mathf.IsEqualApprox(sound.VolumeLinear, .4f), "first frame");
        host.Hide();
        Require(sound.VolumeLinear == 0, "hidden parent leaks audio");
        host.Show();
        host.Size = new Vector2(560, 330);
        Require(window.GetRect().End.X == host.Size.X && host.GetRect().Encloses(window.GetRect()), "resize");
        host.Size = new Vector2(1280, 720);
        var area = new Rect2(60, 30, 740, 480);
        window.SetSafeArea(area);
        Require(area.Encloses(window.GetRect()) && window.GetRect().End.X == area.End.X, "right dock");
        var before = window.Size.X;
        Click(surface, MouseButton.WheelUp);
        Require(window.Size.X > before && saved?.Scale > 1 && area.Encloses(window.GetRect()), "wheel");
        var start = surface.GetGlobalRect().GetCenter();
        var shift = new Vector2(area.Position.X - window.Position.X + 4, 70);
        Mouse(start, MouseButton.Left, true);
        using (var move = new InputEventMouseMotion
        {
            Position = start + shift, GlobalPosition = start + shift,
            ButtonMask = MouseButtonMask.Left, Relative = shift
        }) viewport.PushInput(move, true);
        Mouse(start + shift, MouseButton.Left, false);
        Require(window.Position.X == area.Position.X && saved?.Dock == DockEdge.Left, "drag to left edge");
        var docked = window.GetRect();
        var old = saved;
        var grip = surface.GetGlobalRect().GetCenter();
        Mouse(grip, MouseButton.Left, true);
        using (var held = new InputEventMouseMotion { Position = grip + new Vector2(90, 23),
            GlobalPosition = grip + new Vector2(90, 23), Relative = new(90, 23), ButtonMask = MouseButtonMask.Left })
            viewport.PushInput(held, true);
        Require(window.GetRect() != docked, "focus-loss drag fixture remained stationary");
        window.CancelDrag();
        using (var loose = new InputEventMouseMotion { Position = grip, GlobalPosition = grip, Relative = new(-90, -23) })
            viewport.PushInput(loose, true);
        Mouse(grip, MouseButton.Left, false);
        Require(window.GetRect() == docked && saved == old, "lost media grab committed a new dock");
        Click(window.GetNode<Button>("Opacity"));
        Require(saved?.Opacity < WindowMediaLayout.Default.Opacity && surface.Modulate.A < 1, "opacity");
        var frame = window.GetNode<Panel>("Frame");
        Require(!((StyleBoxFlat)frame.GetThemeStylebox("panel")).DrawCenter, "solid frame blocks translucency");
        Click(window.GetNode<Button>("Mute"));
        Require(muted == true && sound.VolumeLinear == 0, "mute");
        window.SetSafeArea(default);
        Require(!window.Visible && sound.VolumeLinear == 0, "no safe space");
        player.SetMuted(false);
        Require(sound.VolumeLinear == 0, "no space leaks audio");
        window.SetSafeArea(area);
        Require(window.Visible && sound.VolumeLinear > 0 && window.Position.X == area.Position.X, "dock restore");
        player.SetVisible(false);
        Require(!window.Visible && sound.VolumeLinear == 0, "hidden audio");
        using (var process = Process.GetProcessById(surface.DecoderId!.Value))
        {
            player.InvalidateEpoch(1);
            Require(!window.Visible && !player.IsPlaying && surface.Texture == null &&
                surface.DecoderId == null && process.WaitForExit(1000), "invalidation");
        }
        for (int i = 1; i <= 10; i++)
        {
            Require(!player.Play(gif, i - 1) && player.Play(video, i), "stale epoch");
            player.InvalidateEpoch(i - 1);
            await Until(() => player.IsPlaying && surface.PlayedFrames > 0);
            Require(!window.Visible && sound.VolumeLinear == 0 && player.Epoch == i, "hidden across epochs");
        }
        player.SetLayout(new WindowMediaLayout(.5f, .5f, .65f, 1, DockEdge.None));
        Require(window.GetRect().GetCenter().IsEqualApprox(area.GetCenter()), "floating layout");
        player.SetMuted(true);
        player.SetVisible(true);
        Require(window.Visible && sound.VolumeLinear == 0, "restored manual mute");
        Click(window.GetNode<Button>("Close"));
        Require(!player.IsPlaying && !window.Visible && surface.Texture == null && !player.Play(gif, 10), "late show");
        Require(player.Play(Path.Combine(root, "missing.gif"), 11), "missing file dispatch");
        await Until(() => errors == 1);
        Require(!window.Visible && !player.IsPlaying && !player.Play(video, 11), "failed epoch resurrected");
        Require(player.Play(gif, 12), "gif recovery");
        await Until(() => player.IsPlaying && surface.FrameIndex > 1);
        Require(window.Visible && draft.HasFocus() && draft.Text == "等待输入", "input focus or draft lost");
        int focusLosses = 0;
        window.FocusLostOnFailure += () => focusLosses++;
        surface.Play(Path.Combine(root, "missing.gif"));
        await Until(() => errors == 2);
        Require(!window.Visible && draft.HasFocus() && focusLosses == 0, "Background failure stole focus");
        Require(player.Play(gif, 13), "Could not reopen after late failure");
        await Until(() => player.IsPlaying && surface.FrameIndex > 1);
        var muteKey = window.GetNode<Button>("Mute");
        muteKey.GrabFocus();
        Require(muteKey.HasFocus(), "Missing keyboard focus on media");
        surface.Play(Path.Combine(root, "missing.gif"));
        await Until(() => errors == 3);
        Require(!window.Visible && !player.IsPlaying && focusLosses == 1, "Lost focused failure notification");
        viewport.QueueFree();
        await Frame();
        await ToSignal(GetTree().CreateTimer(.15), SceneTreeTimer.SignalName.Timeout);
        GD.Print("ERATW_WINDOW:PASS privacy=10 drag wheel focus audio epoch recovery");
    }
}
