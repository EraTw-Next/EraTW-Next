using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private async Task ProbePrivacy()
    {
        var area = new Control();
        AddChild(area);
        var old = new TextureRect { VisibilityLayer = 5 };
        var draft = new LineEdit { Text = "草稿" };
        area.AddChild(old);
        area.AddChild(draft);
        draft.GrabFocus();
        var screen = new PrivacyShield();
        area.AddChild(screen);
        screen.Bind(area, _ => false);
        int master = AudioServer.GetBusIndex("Master");
        bool before = AudioServer.IsBusMute(master);
        using (var mute = new PresentationMute())
        {
            mute.SetManual(false);
            for (int i = 0; i < 10; i++)
            {
                bool solid = i % 2 == 0;
                mute.SetPrivacy(true);
                screen.Apply(true, solid);
                var late = new TextureRect { VisibilityLayer = 3 };
                area.AddChild(late);
                var card = new Button { VisibilityLayer = 7 };
                area.AddChild(card);
                screen.ProtectImage(card);
                using var image = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
                using var icon = ImageTexture.CreateFromImage(image);
                card.Icon = icon;
                await Frame();
                Require(screen.Solid == solid && old.VisibilityLayer == 0 && late.VisibilityLayer == 0 &&
                    card.VisibilityLayer == 0 && card.Icon == icon &&
                    draft.HasFocus() && draft.Text == "草稿" && AudioServer.IsBusMute(master), "privacy exposed imagery or audio");
                if (i == 9) mute.SetManual(true);
                mute.SetPrivacy(false);
                screen.Apply(false, false);
                Require(!screen.Solid && old.VisibilityLayer == 5 && late.VisibilityLayer == 3 &&
                    draft.HasFocus() && AudioServer.IsBusMute(master) == (i == 9), "privacy restore");
                Require(card.VisibilityLayer == 7 && card.Icon == icon, "lost graphic option");
                card.QueueFree();
                late.QueueFree();
                await Frame();
            }
        }
        Require(AudioServer.IsBusMute(master) == before, "exit changed manual gain");
        area.QueueFree();
        await Frame();
        GD.Print("ERATW_PRIVACY:PASS cycles=10 lateLayers=true manual=true curtain=true focused=true");
    }
}
