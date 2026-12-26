using System.Diagnostics;
using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private int _appFocusIn, _appFocusOut;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn) _appFocusIn++;
        if (what == NotificationApplicationFocusOut) _appFocusOut++;
    }

    private async Task ProbeApplicationFocus(string directory)
    {
        Require(OS.GetName() == "Windows" && DisplayServer.GetName() != "headless" &&
            AudioServer.GetDriverName() == "Dummy", "use focus_windows.py with the Dummy audio driver");
        var main = GetWindow();
        int seq = 0, master = AudioServer.GetBusIndex("Master");
        var settings = new PresentationSettings(Path.Combine(directory, "settings.json"));
        settings.Update(settings.Current with { MasterVolume = .75f, MediaVolume = .6f });
        using var mute = new PresentationMute();
        var mixer = new PresentationMixer();
        int rate = (int)AudioServer.GetMixRate();
        using var tone = LoopTone(rate, 440, 8000);
        var player = new AudioStreamPlayer { Stream = tone, Bus = PresentationBuses.Media };
        var child = new Window { Visible = false, ForceNative = true, Size = new Vector2I(240, 160) };
        float baseline = 0;
        using var capture = new AudioEffectCapture { BufferLength = 4 };
        int slot = AudioServer.GetBusEffectCount(master);
        AudioServer.AddBusEffect(master, capture);

        async Task Focus(Window? target)
        {
            long hwnd = target == null ? 0 : DisplayServer.WindowGetNativeHandle(
                DisplayServer.HandleType.WindowHandle, target.GetWindowId());
            Require(target == null || hwnd != 0, "missing native HWND");
            string path = Path.Combine(directory, (++seq).ToString());
            // Publish a marker only after closing the data file. A renamed
            // file may be visible before a Windows reader can open it.
            File.WriteAllText(path + ".hwnd", hwnd.ToString());
            File.WriteAllText(path + ".req", "");
            var timer = Stopwatch.StartNew();
            while (!File.Exists(path + ".done"))
            {
                Require(timer.Elapsed.TotalSeconds < 5, $"Win32 focus timed out at {seq}");
                await Frame();
            }
            await Frame();
        }

        async Task<float> Measure(string stage, bool silent)
        {
            // Consume real audio time. A stalled rendering frame can consume a
            // SceneTree timer in a single tick when the native child is created.
            int skip = rate / 20, window = rate / 10;
            // Include every point of the loop twice, including the wrap.
            if (stage == "initial") window = rate * 2;
            capture.ClearBuffer();
            var clock = Stopwatch.StartNew();
            while (capture.GetFramesAvailable() < skip + window)
            {
                Require(clock.Elapsed.TotalSeconds < 4, $"no mixer samples during {stage}");
                await Frame();
            }
            var samples = capture.GetBuffer(skip + window)[skip..];
            Require(samples.Length == window && capture.GetDiscardedFrames() == 0, $"{stage} incomplete capture");
            double rms = Math.Sqrt(samples.Average(sample => (double)sample.X * sample.X));
            double amplitude = 8000 * .60 / 32767;
            float samplePeak = samples.Max(s => Math.Max(Math.Abs(s.X), Math.Abs(s.Y)));
            if (stage == "initial")
            {
                double drift = 0;
                for (int i = rate; i < samples.Length; ++i)
                    drift = Math.Max(drift, samples[i].DistanceTo(samples[i - rate]));
                Require(drift < .0001, $"WAV period discontinuity: {drift}");
                GD.Print($"ERATW_FOCUS_PERIOD:PASS frames={rate} periods=2 drift={drift:F6} samplePeak={samplePeak:F5}");
            }
            float mainGain = AudioServer.GetBusVolumeLinear(master);
            float mediaGain = AudioServer.GetBusVolumeLinear(AudioServer.GetBusIndex(PresentationBuses.Media));
            float peak = Math.Max(AudioServer.GetBusPeakVolumeLeftDb(master, 0),
                                  AudioServer.GetBusPeakVolumeRightDb(master, 0));
            GD.Print($"ERATW_FOCUS_PCM {stage} step={seq} output={peak:F2}dB in={_appFocusIn} out={_appFocusOut} " +
                $"master={mainGain:F2} media={mediaGain:F2} preMasterRMS={rms:F5} samplePeak={samplePeak:F5}");
            // Capture is pre-Master, while the peak meter includes mute and gain.
            Require(Math.Abs(mainGain - .75f) < .001 && Math.Abs(mediaGain - .6f) < .001 &&
                Math.Abs(rms - amplitude / Math.Sqrt(2)) < .002 && Math.Abs(samplePeak - amplitude) < .0001,
                $"{stage} PCM or gain drift");
            Require(player.Playing && (silent ? peak < -90 : peak > -40 && (baseline == 0 || Math.Abs(peak - baseline) < .2)),
                $"{stage}: unexpected Master peak {peak}dB, silent={silent}, baseline={baseline}dB");
            return peak;
        }

        async Task Round(string label, bool awayMuted, bool returnMuted)
        {
            int beforeIn = _appFocusIn, beforeOut = _appFocusOut;
            await Focus(null);
            await Measure(label + "-away", awayMuted);
            Require(!main.HasFocus() && _appFocusOut == beforeOut + 1 && _appFocusIn == beforeIn,
                $"{label}: unexpected application focus loss");
            await Focus(main);
            await Measure(label + "-return", returnMuted);
            Require(main.HasFocus() && _appFocusIn == beforeIn + 1 && _appFocusOut == beforeOut + 1,
                $"{label}: unexpected application focus return");
        }

        try
        {
            await Focus(main);
            Require(main.HasFocus(), "main HWND did not acquire focus");
            mute.SetManual(false);
            AddChild(mixer);
            mixer.Bind(settings, mute);
            AddChild(player);
            player.Play();
            baseline = await Measure("initial", false);
            foreach (bool enabled in new[] { false, true })
            {
                settings.Update(settings.Current with { MuteInBackground = enabled });
                for (int i = 1; i <= 10; i++)
                    await Round($"auto-{enabled}-{i}", enabled, false);
            }

            int ins = _appFocusIn, outs = _appFocusOut;
            AddChild(child);
            child.Show();
            await Frame();
            await Focus(child);
            await Measure("child", false);
            Require(child.HasFocus() && !main.HasFocus(), "native subwindow was not focused");
            await Focus(main);
            await Measure("main", false);
            Require(main.HasFocus() && !child.HasFocus() && ins == _appFocusIn && outs == _appFocusOut,
                "in-app focus triggered application notifications");
            child.Hide();

            mute.SetManual(true);
            await Round("manual", true, true);
            mute.SetManual(false);
            await Measure("manual-release", false);
            mute.SetPrivacy(true);
            await Round("privacy", true, true);
            mute.SetPrivacy(false);
            await Measure("privacy-release", false);
            GD.Print("ERATW_FOCUS:PASS off=10 on=10 nativeChild=true manual=true privacy=true");
        }
        finally
        {
            AudioServer.RemoveBusEffect(master, slot);
            await StopTones(player);
            child.Free();
            player.Free();
            mixer.Free();
        }
    }
}
