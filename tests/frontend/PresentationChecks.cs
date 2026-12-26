using EraTW.Next.GEmuera;
using static Program;

internal static class PresentationChecks
{
    public static void Run()
    {
        using var temp = new MediaFixtures();
        var file = Path.Combine(temp.Root, "prefs", "frontend.json");
        IPresentationSettings store = new PresentationSettings(file);
        Check(!File.Exists(file), "read should not create settings");
        int changes = 0;
        store.Changed += _ => changes++;
        var layout = new WindowMediaLayout(-2, .55f, 4, .1f, DockEdge.Left);
        store.Update(store.Current with { MediaLayout = layout, ClipMuted = true, MediaVolume = .7f });
        store.Update(store.Current);
        var saved = new PresentationSettings(file);
        Check(changes == 1 && saved.Current.MediaLayout == new WindowMediaLayout(0, .55f, 2, .35f, DockEdge.Left) &&
            saved.Current.ClipMuted && saved.Current.MediaVolume == .7f, "round trip, clamp and change count");
        var art = new WindowMediaLayout(.2f, .3f, 1.3f, 1, DockEdge.Bottom);
        store.Update(saved.Current with { ArtLayout = art, PrivacyKey = 8, PrivacyCurtain = true });
        var both = new PresentationSettings(file);
        Check(both.Current is { PrivacyKey: 8, PrivacyCurtain: true } &&
            both.Current.ArtLayout == art && both.Current.MediaLayout == saved.Current.MediaLayout, "separate windows and remap");
        both.Update(both.Current with { PrivacyKey = 11 });
        Check(both.Current.PrivacyKey == 10, "reserved fullscreen key");
        both.Update(both.Current with { MediaVolume = .3f }, persist: false);
        Check(new PresentationSettings(file).Current.MediaVolume == .7f && both.Current.MediaVolume == .3f,
            "continuous control should update audio without writing every event");
        both.Flush();
        Check(new PresentationSettings(file).Current.MediaVolume == .3f, "final live adjustment did not persist");
        File.WriteAllText(file, "{\"PrivacyKey\":8}");
        Check(new PresentationSettings(file, .56f).Current is { MasterVolume: .56f, PrivacyKey: 8 },
            "legacy scroll audio did not migrate");
        File.WriteAllText(file, "broken");
        Check(new PresentationSettings(file).Current == new PresentationPreferences(), "broken preference fallback");
        var gate = new SceneMediaEpoch();
        var a = new MediaBoundary(Guid.NewGuid(), 1, 10, 0, 0, "ANIMATION.ERB", "PRINT_IMAGE_ANIMATION", true);
        Check(gate.Observe(a, "x.gif") && gate.Epoch == 0, "first request");
        Check(!gate.Observe(a with { Revision = 2 }, null), "same-request transport refresh");
        var pending = a with { Revision = 3, Request = 11 };
        Check(gate.ContinuesAnimation(pending, "x.gif") && !gate.ContinuesAnimation(pending, "y.gif") &&
            !gate.ContinuesAnimation(pending with { Load = 2 }, "x.gif") &&
            !gate.ContinuesAnimation(pending with { Session = Guid.NewGuid() }, "x.gif") &&
            !gate.ContinuesAnimation(pending with { File = "OTHER.ERB" }, "x.gif") &&
            !gate.ContinuesAnimation(pending with { Timed = false }, "x.gif") && gate.Last?.Revision == 2 &&
            gate.Epoch == 0, "pending work advanced or crossed animation identity");
        Check(!gate.Observe(pending, "x.gif"), "timed image sequence must coalesce");
        Check(gate.Observe(a with { Revision = 4, Request = 12, Timed = false }, "x.gif"), "new command");
        Check(gate.Observe(a with { Revision = 5, Load = 1 }, "x.gif"), "new load");
        Check(gate.Observe(a with { Revision = 6, Load = 1, Content = 1 }, "x.gif"), "new content");
        Check(gate.Observe(a with { Revision = 7, Function = "SYSTEM_TITLE" }, null), "title");
        Check(!gate.Observe(a, "x.gif"), "late callback accepted");
        Check(gate.Observe(a with { Session = Guid.NewGuid() }, "x.gif"), "new session");
        long current = gate.Epoch;
        gate.Invalidate();
        Check(gate.Epoch > current && !gate.Observe(gate.Last!.Value, "x.gif"), "stale redisplay after invalidation");
    }
}
