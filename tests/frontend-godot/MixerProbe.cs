using System.Buffers.Binary;
using System.Diagnostics;
using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private static AudioStreamWav LoopTone(int rate, int hz, int amplitude)
    {
        // Supply the loop point itself as well as the complete one-second
        // period. A mix block can include LoopEnd before it wraps.
        byte[] pcm = new byte[(rate + 1) * sizeof(short)];
        for (int i = 0; i < rate; i++)
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), (short)(amplitude * Math.Sin(Math.Tau * hz * i / rate)));
        pcm.AsSpan(0, 2).CopyTo(pcm.AsSpan(rate * 2));
        return new AudioStreamWav
        {
            MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopEnd = rate
        };
    }

    private void ProbeOutputHotplug(PresentationSettings settings)
    {
        var bridge = new BackendSettingsBridge();
        string source = "正在查找素材";
        bridge.Info(1, "媒体", "SceneSource", "场景媒体来源", "", () => source);
        string[] devices = ["Default"];
        int writes = 0, enumerations = 0;
        bridge.AudioOutput(() => "Test", () => { enumerations++; return devices; }, () => "Default",
            _ => writes++, _ => { writes++; return true; });
        var drawer = new PresentationDrawer();
        AddChild(drawer);
        try
        {
            drawer.Bind(settings, [new("test", "Test", Colors.White, Colors.Black, Colors.Gray,
                Colors.Blue, Colors.Gold, Colors.Gray, Colors.Black, 4, 0)], () => 0);
            drawer.BindBackend(bridge, () => 0, () => false);
            drawer.Toggle();
            drawer.SelectPage(1);
            var next = (Button)drawer.FindChild("BackendOutputDeviceNext", true, false);
            var row = next.GetParent();
            var timer = row.FindChildren("*", "Timer", true, false).OfType<Godot.Timer>().Single();
            void Verify(bool locked, string reason = "当前没有其他可用的音频输出")
            {
                string copy = locked ? "受限 · " + reason : "本次有效 · 切换前核对目标设备与音量";
                Require(!timer.IsStopped() && row.FindChildren("*", "Label", true, false).OfType<Label>()
                    .Any(label => label.IsVisibleInTree() && label.Text == copy), "output hotplug explanation");
                foreach (var button in row.GetChildren().OfType<Button>())
                    Require(button.Disabled == locked && button.TooltipText == button.AccessibilityDescription &&
                        button.TooltipText.Contains(locked ? reason : "系统默认"), "output hotplug controls");
                Require(writes == 0, "hotplug poll wrote output state");
            }
            Verify(true);
            source = "目录不存在或不可访问 · 已使用备用资源包";
            drawer.RefreshAudioPage();
            Require(drawer.FindChildren("*", "Label", true, false).OfType<Label>()
                .Any(label => label.IsVisibleInTree() && label.Text == source) && writes == 0,
                "Visible audio settings kept a stale media scan result.");
            enumerations = 0;
            devices = ["Default", "USB"];
            timer.EmitSignal(Godot.Timer.SignalName.Timeout);
            Verify(false);
            next.GrabFocus();
            devices = ["Default"];
            timer.EmitSignal(Godot.Timer.SignalName.Timeout);
            Verify(true);
            Require(enumerations == 2, "Output selector enumerated devices more than once per tick");
            Require(((Button)drawer.FindChild("SettingsPage1", true, false)).HasFocus(), "hotplug focus");
            devices = ["USB", "HDMI"];
            timer.EmitSignal(Godot.Timer.SignalName.Timeout);
            Verify(true, "当前设备已断开，请重新连接或检查系统音频输出");
            devices = ["Default", "USB"];
            timer.EmitSignal(Godot.Timer.SignalName.Timeout);
            Verify(false);
            Require(enumerations == 4, "Reconnect polled devices repeatedly");
            next.GrabFocus();
            drawer.Suspend(true);
            Require(timer.IsStopped(), "Concealed selector kept polling");
            devices = ["Default"];
            drawer.Suspend(false);
            Verify(true);
            Require(enumerations == 5 && ((Button)drawer.FindChild("SettingsPage1", true, false)).HasFocus(),
                "Resume restored focus to a disconnected output before refreshing the selector");
            drawer.Dismiss();
            Require(timer.IsStopped(), "hidden output selector polling");
        }
        finally { drawer.Free(); }
    }

    private async Task ProbeDisplayRefresh(PresentationSettings settings)
    {
        bool fullscreen = false;
        int height = 720, writes = 0, reads = 0;
        var bridge = new BackendSettingsBridge();
        bridge.Switch(0, "显示", "Fullscreen", "全屏", "", () => { reads++; return fullscreen; },
            _ => writes++, false, BackendTiming.Session);
        bridge.Choice(0, "显示", "Resolution", "窗口高度", "", () => height, _ => writes++,
            [720, 900], 720, h => h + "p", ready: () => !fullscreen);
        var drawer = new PresentationDrawer();
        AddChild(drawer);
        try
        {
            drawer.Bind(settings, [new("test", "Test", Colors.White, Colors.Black, Colors.Gray,
                Colors.Blue, Colors.Gold, Colors.Gray, Colors.Black, 4, 0)], () => 0);
            drawer.BindBackend(bridge, () => 0, () => false);
            drawer.Toggle();
            drawer.SelectPage(0);
            var toggle = (Button)drawer.FindChild("BackendFullscreen", true, false);
            var next = (Button)drawer.FindChild("BackendResolutionNext", true, false);
            await Frame();
            await Frame();
            Require(!toggle.ButtonPressed && !next.Disabled, "Display did not read the initial mode");
            reads = 0;
            fullscreen = true;
            drawer.QueueDisplayRefresh();
            drawer.QueueDisplayRefresh();
            await Frame();
            await Frame();
            Require(toggle.ButtonPressed && next.Disabled && reads == 1 && writes == 0,
                $"Mode refresh failed or wrote preferences: reads={reads} writes={writes}");
            fullscreen = false;
            height = 900;
            GetWindow().EmitSignal(Viewport.SignalName.SizeChanged);
            await Frame();
            await Frame();
            Require(!toggle.ButtonPressed && !next.Disabled && next.TooltipText.Contains("900p") && writes == 0,
                "Window restore did not read actual height");
            drawer.Suspend(true);
            fullscreen = true;
            drawer.QueueDisplayRefresh();
            await Frame();
            Require(!toggle.ButtonPressed, "Concealed drawer refreshed before reveal");
            drawer.Suspend(false);
            await Frame();
            await Frame();
            Require(toggle.ButtonPressed && next.Disabled && writes == 0, "Reveal lost a display change");
            drawer.Dismiss();
        }
        finally { drawer.Free(); }
    }

    private async Task ProbeMixer(string root)
    {
        Require(AudioServer.GetDriverName() == "Dummy", "run with --headless --audio-driver Dummy");
        var output = new BackendSettingsBridge();
        using var mute = new PresentationMute();
        AudioOutput.Register(output, mute);
        var device = output.Items.Single();
        string initial = AudioServer.OutputDevice;
        Require(!device.Editable && !output.Change(device, 1) && output.Reset(1) &&
            AudioServer.OutputDevice == initial && double.IsFinite(AudioOutput.LatencySeconds),
            "Dummy output must remain read-only");
        int master = AudioServer.GetBusIndex("Master"), before = AudioServer.BusCount;
        int slot = AudioServer.GetBusEffectCount(master), rate = (int)AudioServer.GetMixRate();
        float original = AudioServer.GetBusVolumeDb(master);
        string path = Path.Combine(root, $"mixer-{System.Environment.ProcessId}-{Time.GetTicksUsec()}.json");
        var settings = new PresentationSettings(path);
        ProbeOutputHotplug(settings);
        await ProbeDisplayRefresh(settings);
        using var capture = new AudioEffectCapture { BufferLength = 2 };
        var mixer = new PresentationMixer();
        AddChild(mixer);

        // The 100 ms window contains exactly 44 and 66 cycles. Phase is arbitrary.
        double Amplitude(Vector2[] samples, int hz)
        {
            double sine = 0, cosine = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double phase = Math.Tau * hz * i / rate;
                sine += samples[i].X * Math.Sin(phase);
                cosine += samples[i].X * Math.Cos(phase);
            }
            return 2 * Math.Sqrt(sine * sine + cosine * cosine) / samples.Length;
        }

        async Task<(double Bgm, double Media, float PeakDb)> Measure(string stage)
        {
            int window = rate / 10, skip = rate / 20;
            capture.ClearBuffer();
            var timer = Stopwatch.StartNew();
            while (capture.GetFramesAvailable() < skip + window)
            {
                Require(timer.Elapsed.TotalSeconds < 4, $"mixer stalled at {stage}");
                await Frame();
            }
            var samples = capture.GetBuffer(skip + window)[skip..];
            Require(samples.Length == window && capture.GetDiscardedFrames() == 0, "incomplete mixer capture");
            // Master effects precede its gain. Read the actual output peak separately.
            float peak = Math.Max(AudioServer.GetBusPeakVolumeLeftDb(master, 0), AudioServer.GetBusPeakVolumeRightDb(master, 0));
            double bgm = Amplitude(samples, 440), media = Amplitude(samples, 660);
            GD.Print($"ERATW_MIXER_PCM {stage} 440Hz={bgm:F5} 660Hz={media:F5} output={peak:F2}dB");
            return (bgm, media, peak);
        }

        async Task Fade(int bus, float target, PresentationPreferences next)
        {
            float start = AudioServer.GetBusVolumeLinear(bus);
            var timer = Stopwatch.StartNew();
            settings.Update(next);
            float mid = start;
            long midMs = 0;
            while (true)
            {
                await Frame();
                float gain = AudioServer.GetBusVolumeLinear(bus);
                if (target == 0 ? gain == 0 : Mathf.IsEqualApprox(gain, target)) break;
                Require(timer.Elapsed.TotalSeconds < 2, $"bus {bus} gain stuck at {gain}, target {target}");
                float halfway = (start + target) / 2;
                if (Math.Abs(gain - halfway) < Math.Abs(mid - halfway))
                    (mid, midMs) = (gain, timer.ElapsedMilliseconds);
            }
            Require(mid != start, $"bus {bus} jumped to {target}");
            GD.Print($"ERATW_MIXER_FADE bus={bus} 0ms={start:F4} {midMs}ms={mid:F4} {timer.ElapsedMilliseconds}ms={target:F4}");
        }

        using var low = LoopTone(rate, 440, 6400);
        using var high = LoopTone(rate, 660, 6400);
        var music = new AudioStreamPlayer { Stream = low, Bus = PresentationBuses.Music };
        var media = new AudioStreamPlayer { Stream = high, Bus = PresentationBuses.Media };
        AudioServer.AddBusEffect(master, capture);
        try
        {
            mute.SetManual(false);
            AudioServer.SetBusVolumeDb(master, -6);
            float entry = AudioServer.GetBusVolumeLinear(master);
            mixer.Bind(settings, mute);
            int bgmBus = AudioServer.GetBusIndex("NextBgm"), mediaBus = AudioServer.GetBusIndex("NextMedia");
            Require(bgmBus > 0 && mediaBus > 0 && bgmBus != mediaBus &&
                AudioServer.GetBusSend(bgmBus) == "Master" && AudioServer.GetBusSend(mediaBus) == "Master",
                "missing independent music and media routes into Master");
            Require(Mathf.IsEqualApprox(AudioServer.GetBusVolumeLinear(master), entry), "lost Master entry gain");
            AddChild(music);
            AddChild(media);
            music.Play();
            media.Play();
            var both = await Measure("both");
            Require(both.Bgm > .05 && Math.Abs(both.Media / both.Bgm - .7) < .01 && both.PeakDb > -40,
                "two tones or initial media preference missing");

            await Fade(bgmBus, 0, settings.Current with { BackgroundVolume = 0 });
            var mediaOnly = await Measure("media-only");
            Require(mediaOnly.Bgm < .0001 && Math.Abs(mediaOnly.Media - both.Media) < .001, "background leaked or media changed");
            await Fade(mediaBus, 0, settings.Current with { BackgroundVolume = 1, MediaVolume = 0 });
            var musicOnly = await Measure("bgm-only");
            Require(musicOnly.Media < .0001 && Math.Abs(musicOnly.Bgm - both.Bgm) < .001, "media leaked or background changed");

            await Fade(master, 0, settings.Current with { MediaVolume = .7f, MasterVolume = 0 });
            var silent = await Measure("master-zero");
            Require(silent.Bgm > .05 && silent.Media > .05 && silent.PeakDb < -90, "Master did not silence both playing tones");
            await Fade(master, entry * .5f, settings.Current with { MasterVolume = .5f });
            var half = await Measure("master-half");
            Require(Math.Abs(half.PeakDb - both.PeakDb + 6.02) < .2, "Master gain not relative to entry volume");

            // Drive Godot's notification path directly here. Real desktop switching runs separately.
            mixer.Notification((int)NotificationApplicationFocusOut);
            Require(!AudioServer.IsBusMute(master), "focus loss muted with preference off");
            settings.Update(settings.Current with { MuteInBackground = true });
            Require(AudioServer.IsBusMute(master) && mute.Manual == false, "enabling while away did not mute temporarily");
            Require((await Measure("away")).PeakDb < -90, "audio escaped background mute");
            settings.Update(settings.Current with { MuteInBackground = false });
            Require(!AudioServer.IsBusMute(master), "disabling while away did not restore gain");
            settings.Update(settings.Current with { MuteInBackground = true });
            string saved = File.ReadAllText(path);
            mute.SetPrivacy(true);
            mixer.Notification((int)NotificationApplicationFocusIn);
            Require((await Measure("privacy")).PeakDb < -90, "focus gain overrode privacy");
            Require(mute.ProtectOutput(true), "Cannot guard output switch");
            mute.SetPrivacy(false);
            Require(AudioServer.IsBusMute(master) && mute.Manual == false, "Privacy reveal leaked guarded output");
            Require((await Measure("switch")).PeakDb < -90, "Audio escaped output protection");
            mute.SetManual(true);
            Require(mute.ProtectOutput(false) && AudioServer.IsBusMute(master), "Output switch overrode manual mute");
            mixer.Notification((int)NotificationApplicationFocusOut);
            mixer.Notification((int)NotificationApplicationFocusIn);
            Require(AudioServer.IsBusMute(master) && mute.Manual == true, "focus gain overrode manual mute");
            mute.SetManual(false);
            Require(Math.Abs((await Measure("resume")).PeakDb - half.PeakDb) < .2, "focus cycle changed gain");
            mixer.Notification((int)NotificationApplicationFocusOut);
            Require(AudioServer.IsBusMute(master) && File.ReadAllText(path) == saved, "focus change wrote preferences");

            await StopTones(music, media);
            RemoveChild(mixer);
            Require(!AudioServer.IsBusMute(master), "background mute survived exit");
            settings.Update(settings.Current with { MasterVolume = 0, MuteInBackground = false });
            await Frame();
            Require(!mixer.IsProcessing() && AudioServer.BusCount == before && AudioServer.GetBusVolumeDb(master) == -6,
                "exit leaked settings subscription, gain or routes");

            // A stored zero must be applied before the first sample, without a fade down from full volume.
            AddChild(mixer);
            mixer.Bind(settings, mute);
            Require(AudioServer.GetBusVolumeLinear(master) == 0, "saved zero leaked sound at bind");
            RemoveChild(mixer);
            Require(AudioServer.BusCount == before && AudioServer.GetBusVolumeDb(master) == -6, "rebind leaked mixer state");
            AudioServer.AddBus();
            AudioServer.SetBusName(before, PresentationBuses.Music);
            AudioServer.SetBusVolumeDb(before, -5);
            try
            {
                AddChild(mixer);
                mixer.Bind(settings, mute);
                Require(AudioServer.BusCount == before + 2 && AudioServer.GetBusVolumeDb(before) == -5,
                    "Duplicated or reset an existing music bus");
                RemoveChild(mixer);
                Require(AudioServer.BusCount == before + 1 && AudioServer.GetBusName(before) == PresentationBuses.Music &&
                    AudioServer.GetBusVolumeDb(before) == -5, "Removed or changed a pre-existing route");
            }
            finally { AudioServer.RemoveBus(before); }
            GD.Print("ERATW_MIXER:PASS focusNotifications=true restored=true existingBus=true");
        }
        finally
        {
            music.Free();
            media.Free();
            mixer.Free();
            AudioServer.RemoveBusEffect(master, slot);
            AudioServer.SetBusVolumeDb(master, original);
            File.Delete(path);
        }
    }
}
