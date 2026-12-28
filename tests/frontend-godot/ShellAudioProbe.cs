using System.Diagnostics;
using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeShellAudio(string root)
    {
        Require(AudioServer.GetDriverName() == "Dummy", "run with --headless --audio-driver Dummy");
        int rate = (int)AudioServer.GetMixRate(), window = rate / 10;
        int master = AudioServer.GetBusIndex("Master"), slot = AudioServer.GetBusEffectCount(master);
        using var capture = new AudioEffectCapture { BufferLength = 2 };
        var shell = new BootTitleMediaShell();
        AddChild(shell);
        AudioServer.AddBusEffect(master, capture);

        async Task Wait(Func<bool> ready, string stage)
        {
            var timer = Stopwatch.StartNew();
            while (!ready())
            {
                Require(shell.MediaError == null, shell.MediaError ?? stage);
                Require(timer.Elapsed.TotalSeconds < 8, $"audio stalled at {stage}, captured={capture.GetFramesAvailable()}");
                await Frame();
            }
        }

        Vector2[] Read(int count)
        {
            var samples = capture.GetBuffer(count);
            Require(samples.Length == count && capture.GetDiscardedFrames() == 0, "incomplete Master capture");
            return samples;
        }

        // The 660 Hz MediaFixtures tone spans exactly 66 cycles per 100 ms at normal mix rates.
        double Tone(ReadOnlySpan<Vector2> samples, string stage)
        {
            double power = 0, sine = 0, cosine = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double x = (samples[i].X + samples[i].Y) * .5;
                double phase = 2 * Math.PI * 660 * i / rate;
                power += x * x;
                sine += x * Math.Sin(phase);
                cosine += x * Math.Cos(phase);
            }
            double rms = Math.Sqrt(power / samples.Length);
            double fraction = 2 * (sine * sine + cosine * cosine) / (power * samples.Length);
            Require(rms > .01 && fraction > .90, $"{stage}: RMS={rms:F5}, 660Hz power={fraction:P1}");
            return rms;
        }

        async Task<Vector2[]> Settled(string stage)
        {
            capture.ClearBuffer();
            int settle = rate / 20;
            await Wait(() => capture.GetFramesAvailable() >= settle + window, stage);
            // Allow 50 ms for the mixer to apply the gain ramp, then check a full window.
            return Read(settle + window)[settle..];
        }

        static float Quiet(Vector2[] samples, string stage)
        {
            float peak = 0;
            foreach (var v in samples)
                peak = Math.Max(peak, Math.Max(Math.Abs(v.X), Math.Abs(v.Y)));
            Require(peak < .0001f, $"{stage}: unexpected peak={peak}");
            return peak;
        }

        try
        {
            shell.Begin(Path.Combine(root, "sample.mp4"), .6f, true);
            await Wait(() => shell.FrameIndex >= 3, "boot fade-in");
            using var decoder = Process.GetProcessById(shell.DecoderId!.Value);
            capture.ClearBuffer();
            await Wait(() => capture.GetFramesAvailable() >= window, "boot PCM");
            Require(shell.Phase == BootPhase.Booting, "expected boot");
            long frame = shell.FrameIndex;
            // Keep one uninterrupted capture across the call, including any samples mixed inside it.
            int boundary = capture.GetFramesAvailable();
            shell.ShowTitle([new("新游戏", "710")], 5);
            Require(shell.Phase == BootPhase.TitleOverlay && shell.DecoderId == decoder.Id, "title switched decoder");
            await Wait(() => capture.GetFramesAvailable() >= boundary + window * 2, "title PCM");
            var pcm = Read(boundary + window * 2);
            double boot = Tone(pcm.AsSpan(boundary - window, window), "boot");
            double title = Tone(pcm.AsSpan(boundary, window * 2), "title");
            int gap = 0, longest = 0;
            foreach (var sample in pcm)
            {
                gap = Math.Max(Math.Abs(sample.X), Math.Abs(sample.Y)) < .001f ? gap + 1 : 0;
                longest = Math.Max(longest, gap);
            }
            Require(longest < rate / 200, $"transition gap >= 5 ms ({longest} frames)");
            Require(!decoder.HasExited && shell.DecoderId == decoder.Id && shell.FrameIndex > frame,
                "title decoder stopped or restarted");

            shell.SetAudio(.6f, true);
            float muted = Quiet(await Settled("mute"), "mute");
            shell.SetAudio(.6f, false);
            double resumed = Tone(await Settled("unmute"), "unmute");
            Require(!decoder.HasExited && shell.DecoderId == decoder.Id, "mute switched decoder");
            shell.Leave();
            await Wait(() => !shell.Visible && shell.FrameIndex < 0, "leave fade");
            Require(shell.DecoderId == null && decoder.WaitForExit(1000), "decoder survived leave");
            float left = Quiet(await Settled("leave"), "leave");
            GD.Print($"ERATW_SHELL_AUDIO:PASS pid={decoder.Id} mixHz={rate} bootRMS={boot:F5} titleRMS={title:F5} " +
                $"maxGapMs={1000.0 * longest / rate:F3} mutedPeak={muted:G4} resumedRMS={resumed:F5} leftPeak={left:G4}");
        }
        finally
        {
            AudioServer.RemoveBusEffect(master, slot);
            shell.QueueFree();
        }
    }
}
