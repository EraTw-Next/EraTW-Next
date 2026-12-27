using System.Diagnostics;
using System.Runtime.InteropServices;
using EraTW.Next.GEmuera;
using static Program;

internal static class MediaStreamChecks
{
    private sealed class Playback : IMediaSink
    {
        internal long Sent, Index = -1, Frames, Capacity = 4800;
        public long PlayedFrames { get; set; }
        internal bool Audible, Changed;
        internal readonly HashSet<byte[]> Buffers = new();
        private uint _start;
        public bool PushPcm(ReadOnlySpan<byte> pcm)
        {
            if (Sent - PlayedFrames >= Capacity) return false;
            foreach (var sample in MemoryMarshal.Cast<byte, float>(pcm))
            {
                Check(float.IsFinite(sample) && Math.Abs(sample) <= 1.2, "invalid PCM");
                Audible |= Math.Abs(sample) > .001;
            }
            Sent += pcm.Length / 8;
            return true;
        }
        public void Present(MediaInfo info, byte[] pixels, long index)
        {
            Check(pixels.Length == 96 * 64 * 4 && index > Index, "geometry/PTS order");
            uint hash = 1;
            foreach (byte b in pixels) hash = unchecked(hash * 31 + b);
            if (Index == -1) _start = hash;
            Changed |= hash != _start;
            Index = index;
            Frames++;
            Buffers.Add(pixels);
        }
    }

    private static void CloseDuringLaunch(string clip, int target)
    {
        using var launched = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int attempt = 0;
        static SafeHandle Handle(Stream pipe) => pipe switch
        {
            System.IO.Pipes.PipeStream stream => stream.SafePipeHandle,
            FileStream file => file.SafeFileHandle,
            _ => throw new InvalidOperationException($"Unknown decoder pipe {pipe.GetType()}")
        };
        SafeHandle? output = null, error = null;
        DecoderProcess Launch(string executable, string[] arguments)
        {
            var child = DecoderProcess.Start(executable, arguments);
            if (++attempt != target) return child;
            output = Handle(child.Output);
            error = Handle(child.Error);
            launched.Set();
            if (!release.Wait(8000))
            {
                child.Dispose();
                throw new TimeoutException("Decoder registration gate timed out");
            }
            return child;
        }
        using var run = new DecoderRun(clip, null, false, Launch);
        try
        {
            Check(launched.Wait(8000), $"Launch {target} did not reach registration: {run.Failure}");
            run.Dispose();
            Check(!run.Completion.IsCompleted && output is { IsClosed: false } && error is { IsClosed: false },
                "Shutdown completed while an unregistered child still owned pipes");
        }
        finally { release.Set(); }
        Check(run.Completion.Wait(8000) && run.Failure == null && run.DecoderId == null &&
            output is { IsClosed: true } && error is { IsClosed: true },
            $"Launch {target} did not drain: {run.Failure}, stdout={output?.IsClosed}, stderr={error?.IsClosed}");
    }

    private static void CloseRegisteredDecoder(string clip)
    {
        using var detached = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        int caller = Environment.CurrentManagedThreadId;
        bool offThread = false;
        using var run = new DecoderRun(clip, null, false, retire: child =>
        {
            offThread = Environment.CurrentManagedThreadId != caller;
            child.Dispose();
            detached.Set();
            if (!finish.Wait(8000)) throw new TimeoutException("Decoder retirement gate timed out");
        });
        try
        {
            Check(SpinWait.SpinUntil(() => run.DecoderId.HasValue, 8000), $"No decoder to detach: {run.Failure}");
            using var process = Process.GetProcessById(run.DecoderId!.Value);
            var shutdown = run.ShutdownAsync();
            Check(detached.Wait(8000) && offThread && process.WaitForExit(2000) && run.DecoderId == null &&
                !shutdown.IsCompleted && run.ShutdownAsync() == shutdown, "Shutdown blocked UI or lost process ownership");
        }
        finally { finish.Set(); }
        Check(run.Completion.Wait(8000) && run.Failure == null, "Decoder did not complete after retirement");
    }

    private static void RefillOnCatchUp(string clip)
    {
        if (!OperatingSystem.IsLinux()) return;
        // At 12 fps the initial 200 ms lead admits 18 whole blocks. Queue
        // enough PCM before the first two pictures to rule out pipe starvation.
        int launches = 0;
        DecoderProcess Launch(string executable, string[] arguments) => ++launches == 1
            ? DecoderProcess.Start(executable, arguments)
            : DecoderProcess.Start("/bin/sh", "-c",
                "head -c 262144 /dev/zero >&2 && head -c 49152 /dev/zero && exec sleep 30");
        using var run = new DecoderRun(clip, null, false, Launch);
        var sink = new Playback { Capacity = 18 * MediaInfo.SamplesPerBlock };
        Check(SpinWait.SpinUntil(() =>
        {
            run.Pump(sink, .01);
            return sink.Index == 0 && sink.Sent == sink.Capacity || run.Failure != null;
        }, 8000) && run.Failure == null, $"Could not prime catch-up fixture: {run.Failure}");
        sink.PlayedFrames = sink.Sent;
        Check(SpinWait.SpinUntil(() =>
        {
            run.Pump(sink, .01);
            return sink.Index == 1 || run.Failure != null;
        }, 5000) && run.Failure == null && sink.Sent == 26 * MediaInfo.SamplesPerBlock,
            $"Catching up a video frame left the device empty until the next UI tick: {sink.Sent}");
    }

    private static void StalledPcm(string clip)
    {
        if (!OperatingSystem.IsLinux()) return;
        int launches = 0;
        DecoderProcess Launch(string executable, string[] arguments) => ++launches == 1
            ? DecoderProcess.Start(executable, arguments)
            : DecoderProcess.Start("/bin/sh", "-c",
                "head -c 4096 /dev/zero >&2 && head -c 73728 /dev/zero && exec sleep 30");
        using var run = new DecoderRun(clip, null, false, Launch);
        var sink = new Playback();
        Check(SpinWait.SpinUntil(() =>
        {
            run.Pump(sink, .01);
            return sink.Index == 0 || run.Failure != null;
        }, 8000) && sink.Sent == MediaInfo.SamplesPerBlock && run.DecoderId != null,
            $"Stall fixture did not deliver the first PCM block: {run.Failure}");
        using var process = Process.GetProcessById(run.DecoderId!.Value);
        for (int i = 0; i < 100; ++i) run.Pump(sink, .25);
        Check(run.Failure == null && !run.MissingAudio, "Device backlog was mistaken for PCM starvation");
        sink.PlayedFrames = sink.Sent;
        run.Pump(sink, 30);
        Check(run.Failure == null, "A single frame after suspension triggered an audio timeout");
        Check(SpinWait.SpinUntil(() =>
        {
            run.Pump(sink, .25);
            return run.Failure != null;
        }, 5000) && run.Failure == "音频解码超时。" && !run.MissingAudio &&
            run.Completion.Wait(5000) && process.WaitForExit(1000) && run.DecoderId == null,
            $"Stalled audio did not retire the decoder and both readers: {run.Failure}");
    }

    public static void Run()
    {
        using var fixture = new MediaFixtures();
        CloseRegisteredDecoder(fixture.Clip("mp4"));
        RefillOnCatchUp(fixture.Clip("mp4"));
        StalledPcm(fixture.Clip("mp4"));
        CloseDuringLaunch(fixture.Clip("mp4"), 1);
        CloseDuringLaunch(fixture.Clip("mp4"), 2);
        var owned = new List<Process>();
        foreach (string extension in new[] { "gif", "mp4", "webm", "apng", "webp" })
        {
            using var stream = new FfmpegMediaStream(fixture.Clip(extension));
            var sink = new Playback();
            bool audio = extension is "mp4" or "webm";
            Until(stream, () => sink.Index >= 0 && (!audio || sink.Audible), () => stream.Pump(sink, .01));
            Check(stream.Info is { Width: 96, Height: 64, FramesPerSecond: > 0 } info &&
                info.HasAudio == audio, "incorrect ffprobe facts");
            owned.Add(Process.GetProcessById(stream.DecoderId!.Value));
            var fps = stream.Info!.FramesPerSecond;
            if (audio)
            {
                for (int i = 0; i < 30; i++) stream.Pump(sink, .1);
                Check(sink.Index == 0, "video advanced with a stopped audio device");
            }
            Until(stream, () => sink.Index >= fps * 2.3, () =>
            {
                if (audio) sink.PlayedFrames = Math.Min(sink.Sent, sink.PlayedFrames + 720);
                stream.Pump(sink, .015);
                if (audio) Check(sink.Index <= sink.PlayedFrames * fps / 48000 + .001, "video led audio");
            });
            Check(sink.Changed && sink.Buffers.Count == 2 && sink.Frames > 3, "expected animated double buffering");
            Check(!audio || sink.Sent > 96000, "audio did not loop");
            long bytes = 0;
            int uploaded = 0;
            for (int i = 0; i < 500 && uploaded < 18; i++)
            {
                if (audio) sink.PlayedFrames = Math.Min(sink.Sent, sink.PlayedFrames + 960);
                var prev = sink.Index;
                long before = GC.GetAllocatedBytesForCurrentThread();
                stream.Pump(sink, .02);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                if (sink.Index > prev) uploaded++;
                Thread.Sleep(1);
            }
            Check(uploaded == 18 && bytes == 0, $"hot path: {bytes} bytes for {uploaded} uploads");
            Console.WriteLine($"  {extension}: {fps:F3} fps, frames={sink.Frames}, PCM={sink.Sent}, managed={bytes} B");
        }

        // A stream header can advertise audio even if no audio packet is decodable.
        string silent = Path.Combine(fixture.Root, "empty.webm");
        fixture.Generate(silent, "-f", "lavfi", "-i", "testsrc2=size=96x64:rate=12:duration=1",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1", "-af", "aselect=0",
            "-c:v", "libvpx", "-threads", "2", "-c:a", "libopus");
        using (var stream = new FfmpegMediaStream(silent))
        {
            var sink = new Playback();
            Until(stream, () => stream.DecoderId.HasValue, () => stream.Pump(sink, .016));
            Check(stream.Info is { HasAudio: true }, "Fixture must advertise audio");
            using var blocked = Process.GetProcessById(stream.DecoderId!.Value);
            Until(stream, () => sink.Index >= 0, () => stream.Pump(sink, .016));
            int? decoder = stream.DecoderId;
            Until(stream, () => sink.Index >= 26, () => stream.Pump(sink, .016));
            Check(stream.RecoveredVideoOnly && stream.Info is { HasAudio: false } &&
                blocked.WaitForExit(1000) && decoder != null && stream.DecoderId == decoder &&
                sink.Sent == 0 && sink.Changed, "An empty audio track froze or restarted visible playback");
        }
        using (var stream = new FfmpegMediaStream(fixture.Clip("mp4")))
        {
            var sink = new Playback();
            Until(stream, () => sink.Index >= 0 && sink.Audible, () => stream.Pump(sink, .016));
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 1250)
            {
                stream.Pump(sink, .016);
                Thread.Sleep(5);
            }
            Check(sink.Index == 0 && !stream.RecoveredVideoOnly,
                "A full audio device must not switch to silent playback");
            Until(stream, () => sink.Index >= 5, () =>
            {
                sink.PlayedFrames = Math.Min(sink.Sent, sink.PlayedFrames + 720);
                stream.Pump(sink, .015);
            });
        }

        var finite = fixture.Clip("webp", "finite");
        byte[] original = File.ReadAllBytes(finite);
        using (var stream = new FfmpegMediaStream(finite))
        {
            var sink = new Playback();
            Until(stream, () => sink.Index > 150, () => stream.Pump(sink, .015));
            Check(sink.Changed && File.ReadAllBytes(finite).SequenceEqual(original), "finite WebP must loop without edits");
        }
        string bad = Path.Combine(fixture.Root, "bad.mp4");
        File.WriteAllText(bad, "not a movie");
        foreach (var stream in new[] { new FfmpegMediaStream(bad),
            new FfmpegMediaStream(fixture.Clip("gif"), fixture.Root),
            new FfmpegMediaStream(Path.Combine(fixture.Root, "missing.mp4")) })
        {
            using (stream)
            {
                Until(stream, () => stream.Failure != null, () => { }, true);
                Check(stream.DecoderId is null && stream.Info is null, "invalid input started playback");
            }
        }
        for (int i = 0; i < 10; i++)
        {
            using var stream = new FfmpegMediaStream(fixture.Clip(i % 2 == 0 ? "gif" : "mp4"));
            var sink = new Playback();
            Until(stream, () => sink.Index >= 0, () => stream.Pump(sink, .016));
            var proc = Process.GetProcessById(stream.DecoderId!.Value);
            owned.Add(proc);
            if (i == 4)
            {
                proc.Kill();
                Until(stream, () => stream.Failure != null, () => stream.Pump(sink, .05), true);
            }
            stream.Dispose();
            Check(stream.ShutdownAsync().Wait(8000), "Media readers outlived shutdown");
            var last = sink.Index;
            stream.Pump(sink, 1);
            Check(sink.Index == last && stream.DecoderId == null, "stale frame/process after dispose");
        }
        var closing = Enumerable.Range(0, 10)
            .Select(_ => new FfmpegMediaStream(fixture.Clip("gif")).ShutdownAsync()).ToArray();
        Check(Task.WaitAll(closing, 8000), "An immediately closed decoder did not drain");
        foreach (var proc in owned)
        {
            Check(proc.WaitForExit(2000), "surviving decoder");
            proc.Dispose();
        }
    }

    private static void Until(FfmpegMediaStream stream, Func<bool> ready, Action poll, bool allowFailure = false)
    {
        var clock = Stopwatch.StartNew();
        while (!ready())
        {
            if (!allowFailure && stream.Failure is { } error) throw new InvalidOperationException(error);
            if (clock.Elapsed.TotalSeconds > 8) throw new TimeoutException($"no media progress: {stream.Info}, {stream.Failure}");
            poll();
            Thread.Sleep(2);
        }
    }
}
