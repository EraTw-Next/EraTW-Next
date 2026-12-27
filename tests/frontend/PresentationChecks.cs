using EraTW.Next.GEmuera;
using static Program;

internal static class PresentationChecks
{
    private sealed class TestCatalog : ISceneMediaCatalog
    {
        public bool IsEmpty => false;
        public SnakeMedia? Resolve(string sprite, bool allowAtlas) =>
            allowAtlas && sprite is "first" or "second" ? new("clip", null,
                new SnakeFrame("sequence", sprite == "first" ? 0 : 1, 0, 0, 16, 16)) : null;
    }

    // No Godot control or native session is required to consume media boundaries.
    private sealed class TestPlayer : IWindowMediaPlayer<object>
    {
        public long Epoch { get; private set; } = -1;
        public bool IsPlaying { get; private set; }
        public readonly List<int> Frames = [];
        public int Stops;
        public bool Play(string path, long epoch) => throw new NotSupportedException();
        public void Show(object media, long epoch)
        {
            Check(epoch == Epoch, "Displayed before invalidating the old media");
            Frames.Add(((SnakeMedia)media).Frame!.Index);
            IsPlaying = true;
        }
        public void Stop() { IsPlaying = false; Stops++; }
        public void InvalidateEpoch(long epoch) => Epoch = epoch;
        public void SetVisible(bool visible) { }
        public void SetMuted(bool muted) { }
        public void SetVolume(float volume) { }
        public void SetLayout(WindowMediaLayout layout) { }
        public event Action<WindowMediaLayout>? LayoutChanged { add { } remove { } }
        public event Action<bool>? MuteChanged { add { } remove { } }
        public event Action<string>? PlaybackFailed { add { } remove { } }
    }

    private static void CheckMediaPort(IPresentationSettings store)
    {
        var player = new TestPlayer();
        using var gate = new ManualResetEventSlim();
        using var session = new SceneMediaSession(player, token =>
        {
            gate.Wait(token);
            return new TestCatalog();
        }, store);
        Check(!session.ScanComplete && session.DescribeSource("默认目录") == "默认目录 · 正在查找素材",
            "Pending scene scan was reported as available");
        gate.Set();
        var first = new MediaBoundary(Guid.NewGuid(), 1, 1, 0, 0, "scene", "PRINT_IMAGE_ANIMATION", true);
        Check(SpinWait.SpinUntil(() => session.Covers(["first"], true), 5000), "Media scan did not settle");
        Check(session.ScanComplete && session.DescribeSource("默认目录") == "默认目录",
            "Completed scene scan retained its loading message");
        session.Observe(first, ["first"]);
        session.Observe(first with { Revision = 2, Request = 2 }, ["second"]);
        session.Observe(first, ["first"]);
        Check(player.Frames.SequenceEqual([0, 1]) && player.Epoch == 0, "Typed scene port restarted or replayed an atlas");
        session.Dispose();
        Check(!player.IsPlaying && player.Stops == 1 && !session.Observe(first, ["first"]),
            "Disposed scene port accepted late frames");
    }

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
        var broken = new PresentationSettings(file);
        Check(broken.Current == new PresentationPreferences(), "broken preference fallback");
        broken.Update(broken.Current with { SettingsPage = 2 });
        Check(broken.SavePending && File.ReadAllText(file) == "broken", "Page change overwrote damaged settings");
        File.WriteAllText(file, """{"Addon":{"enabled":true},"MediaLayout":{"Other":123}}""");
        var future = new PresentationSettings(file);
        future.Update(future.Current with { SettingsPage = 3, MediaVolume = .4f });
        using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)))
            Check(!future.SavePending && doc.RootElement.GetProperty("Addon").GetProperty("enabled").GetBoolean() &&
                doc.RootElement.GetProperty("MediaLayout").GetProperty("Other").GetInt32() == 123 &&
                new PresentationSettings(file).Current.SettingsPage == 3, "Unknown preference was lost");
        File.WriteAllText(file, "{}");
        future.Update(future.Current with { SettingsPage = 4 });
        Check(future.SavePending && File.ReadAllText(file) == "{}", "Concurrent profile edit was lost");
        var inaccessible = new PresentationSettings(Path.Combine(file, "nested.json"));
        inaccessible.Update(inaccessible.Current with { PanelOpacity = 80 });
        Check(inaccessible.SavePending && inaccessible.Current.PanelOpacity == 80, "Write failure reported success");
        if (OperatingSystem.IsLinux() && Environment.UserName != "root")
        {
            // Real EACCES during atomic staging, with a previously valid file.
            var directory = Path.GetDirectoryName(file)!;
            var mode = File.GetUnixFileMode(directory);
            var denied = new PresentationSettings(file);
            int errors = 0, applied = 0;
            denied.SaveFailed += _ => ++errors;
            denied.Changed += _ => ++applied;
            try
            {
                File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                denied.Update(denied.Current with { PanelOpacity = 81 });
                Check(denied.SavePending && errors == 1 && applied == 1 &&
                    denied.Current.PanelOpacity == 81 && File.ReadAllText(file) == "{}" &&
                    !Directory.EnumerateFiles(directory, "*.tmp").Any(), "Read-only profile lost pending state");
            }
            finally { File.SetUnixFileMode(directory, mode); }
            denied.Flush();
            Check(!denied.SavePending && errors == 1 && applied == 1 &&
                new PresentationSettings(file).Current.PanelOpacity == 81, "Retry lost or reapplied preferences");
        }
        var temporary = new PresentationSettings(file, sessionOnly: true);
        var original = File.ReadAllText(file);
        temporary.Update(temporary.Current with { PrivacyKey = 7 });
        Check(temporary.SavePending && temporary.Current.PrivacyKey == 7 && File.ReadAllText(file) == original,
            "Disposable preferences were reported as persistent");
        CheckConcurrentWriters(file);
        CheckMediaPort(store);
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

    private static void CheckConcurrentWriters(string file)
    {
        File.WriteAllText(file, """{"Addon":"keep"}""");
        var windows = Enumerable.Range(0, 6).Select(_ => new PresentationSettings(file)).ToArray();
        using var start = new Barrier(windows.Length);
        var writes = windows.Select((settings, index) => Task.Factory.StartNew(() =>
        {
            settings.Update(settings.Current with { PanelOpacity = 80 + index }, persist: false);
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            settings.Flush();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        Task.WaitAll(writes);
        var saved = windows.Where(window => !window.SavePending).ToArray();
        Check(saved.Length == 1 && new PresentationSettings(file).Current == saved[0].Current &&
            File.ReadAllText(file).Contains("keep") &&
            !Directory.EnumerateFiles(Path.GetDirectoryName(file)!, "*.tmp").Any(),
            $"Concurrent saves acknowledged {saved.Length} different profiles");
        var retry = saved.Single();
        var initial = File.ReadAllText(file);
        using (File.Open(file + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            retry.Update(retry.Current with { PanelOpacity = 97 });
            Check(retry.SavePending && File.ReadAllText(file) == initial, "A busy preference lease was ignored");
        }
        retry.Flush();
        Check(!retry.SavePending && new PresentationSettings(file).Current.PanelOpacity == 97,
            "The released lease still blocked retry");
        if (OperatingSystem.IsLinux())
        {
            var previous = File.GetUnixFileMode(file);
            try
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead);
                retry.Update(retry.Current with { PanelOpacity = 98 });
                Check(retry.SavePending && new PresentationSettings(file).Current.PanelOpacity == 97,
                    "Atomic replacement bypassed a read-only preference file");
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                retry.Flush();
                Check(!retry.SavePending && File.GetUnixFileMode(file) == (UnixFileMode.UserRead | UnixFileMode.UserWrite),
                    "Published preferences changed private permissions");
            }
            finally { File.SetUnixFileMode(file, previous); }
            File.Delete(file + ".lock");
            File.CreateSymbolicLink(file + ".lock", file);
            retry.Update(retry.Current with { PanelOpacity = 99 });
            Check(retry.SavePending && new PresentationSettings(file).Current.PanelOpacity == 98,
                "A redirected preference lease was followed");
            File.Delete(file + ".lock");
        }
    }
}
