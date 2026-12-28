using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeArtWindow()
    {
        var viewport = new SubViewport { Size = new Vector2I(1280, 720) };
        AddChild(viewport);
        var host = new Control { Size = viewport.Size };
        viewport.AddChild(host);
        var draft = new LineEdit { Text = "等待输入" };
        host.AddChild(draft);
        draft.GrabFocus();
        int connections = host.GetSignalConnectionList(SignalName.Resized).Count;
        var art = new FloatingArtWindow();
        host.AddChild(art);
        var area = new Rect2(64, 36, 1060, 600);
        var saved = WindowMediaLayout.Default;
        int changes = 0, closed = 0;
        art.LayoutChanged += layout => { saved = layout; changes++; };
        art.Dismiss.Pressed += () => { closed++; art.SetPresented(false); };

        void Mouse(Vector2 at, MouseButton button, bool down)
        {
            using var input = new InputEventMouseButton
            {
                Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = down,
                ButtonMask = down && button == MouseButton.Left ? MouseButtonMask.Left : 0
            };
            viewport.PushInput(input, true);
        }

        void Click(Vector2 at, MouseButton button = MouseButton.Left)
        {
            Mouse(at, button, true);
            Mouse(at, button, false);
        }

        art.SetSafeArea(area);
        art.SetLayout(saved);
        Require(!art.Visible, "art exposed before presentation");
        art.Content.Text = string.Join("\n", Enumerable.Repeat(new string('M', 140), 90));
        art.SetPresented(true);
        await Frame();
        await Frame();
        Require(art.Visible && art.Name == "CharacterArtPopup" && art.Size == new Vector2(640, 420) &&
            area.Encloses(art.GetRect()) && art.GetRect().End.X == area.End.X, "art initial right dock");
        Require(art.Content.AutowrapMode == TextServer.AutowrapMode.Off &&
            art.Content.GetThemeFont("font") is SystemFont && art.Content.AccessibilityName == "等宽字符画" &&
            art.Dismiss.AccessibilityName == "关闭字符画，不推进剧情", "art accessibility or font");
        var scroll = art.Content.GetParent<ScrollContainer>();
        Click(scroll.GetGlobalRect().GetCenter(), MouseButton.WheelDown);
        Require(scroll.ScrollVertical > 0 && changes == 0, "art wheel must scroll the page");
        scroll.ScrollHorizontal = 40;
        art.ResetScroll();
        Require(scroll.ScrollVertical == 0 && scroll.ScrollHorizontal == 0, "art page reset");
        var handle = new Vector2(35, 18);
        Click(art.Position + handle);
        Require(changes == 0, "art title click saved unchanged layout");
        Click(art.Position + handle, MouseButton.WheelUp);
        Require(changes == 1 && saved.Scale > 1 && art.Size.X > 640 && area.Encloses(art.GetRect()),
            "art title zoom");
        Click(art.GetNode<Button>("Shrink").GetGlobalRect().GetCenter());
        Require(changes == 2 && art.Size.X == 640, "art shrink button");
        Click(art.GetNode<Button>("Grow").GetGlobalRect().GetCenter());
        Require(changes == 3 && art.Size.X > 640, "art grow button");
        var start = art.Position + handle;
        var end = area.Position + new Vector2(15, 75) + handle;
        Mouse(start, MouseButton.Left, true);
        using (var motion = new InputEventMouseMotion
        {
            Position = end, GlobalPosition = end, Relative = end - start, ButtonMask = MouseButtonMask.Left
        }) viewport.PushInput(motion, true);
        Mouse(end, MouseButton.Left, false);
        Require(changes == 4 && saved.Dock == DockEdge.Left && art.Position.X == area.Position.X &&
            Mathf.IsEqualApprox(art.Position.Y, area.Position.Y + 75), "art drag or edge snap");
        var anchor = art.Position + handle;
        var beforeLost = art.Position;
        Mouse(anchor, MouseButton.Left, true);
        using (var motion = new InputEventMouseMotion { Position = anchor + new Vector2(40, 55),
            GlobalPosition = anchor + new Vector2(40, 55), Relative = new Vector2(40, 55) })
            viewport.PushInput(motion, true);
        Mouse(anchor, MouseButton.Left, false);
        Require(art.Position == beforeLost && changes == 4, "lost character-window grab was saved");
        for (int i = 0; i < 3; i++)
        {
            host.Size = area.Position + new Vector2(199, 110);
            Require(!art.Visible, "art width below minimum");
            host.Size = area.Position + new Vector2(200, 109);
            Require(!art.Visible, "art height below minimum");
            host.Size = area.Position + new Vector2(200, 110);
            Require(art.Visible && art.Size == new Vector2(200, 110) &&
                art.GetRect().Encloses(art.Dismiss.GetGlobalRect()), "art minimum fit");
            host.Size = viewport.Size;
            Require(art.Position.X == area.Position.X && art.Size.X > 640 && changes == 4,
                "art dock or scale lost after resize");
        }

        art.SetSafeArea(new Rect2(area.Position, new Vector2(200, 110)));
        await Frame();
        Click(art.Dismiss.GetGlobalRect().GetCenter());
        Require(closed == 1 && !art.Visible && draft.HasFocus() && draft.Text == "等待输入",
            "art dismissal stole focus or repeated");
        art.SetSafeArea(area);
        Require(!art.Visible, "area change resurrected art");
        host.RemoveChild(art);
        Require(host.GetSignalConnectionList(SignalName.Resized).Count == connections, "art resize leak");
        art.QueueFree();
        viewport.QueueFree();
        await Frame();
        GD.Print("ERATW_ART_WINDOW:PASS drag dock zoom scroll minimum resize focus dismiss detach");
    }
}
