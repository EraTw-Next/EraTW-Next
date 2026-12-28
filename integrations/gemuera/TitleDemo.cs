#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

// The script's timed wait owns exit and input. This worker only selects
// the current text grid, using TITLE.ERB's original 33 ms threshold.
internal sealed class TitleDemo
{
    private const int Interval = TitleDemoSite.Interval;
    internal sealed record Frame(long Generation, int Number, string[] Rows, bool Failed = false)
    {
        public string Text => Failed ? "标题字符画资源读取失败" : string.Join('\n', Rows);
    }
    private static long serial;
    private static TitleDemo? active;
    private static Task playback = Task.CompletedTask;
    private readonly object activation;
    private readonly long generation = Interlocked.Increment(ref serial);
    private Frame frame;

    private TitleDemo(object activation, BadAppleSource source)
    {
        this.activation = activation;
        frame = Read(source, 1);
    }

    internal static Frame? Visible => Volatile.Read(ref active) is { } live ? Volatile.Read(ref live.frame) : null;
    internal static void Clear() => Interlocked.Exchange(ref active, null);
    // Called after the VM has stopped creating new activations.
    internal static Task DrainAsync() => playback;

    internal static bool End(object activation)
    {
        var current = Volatile.Read(ref active);
        if (current == null || !ReferenceEquals(activation, current.activation) ||
            Interlocked.CompareExchange(ref active, null, current) != current) return false;
        if (Volatile.Read(ref current.frame).Failed) throw new InvalidDataException("Invalid title media.");
        return true;
    }

    internal static void Start(object activation)
    {
        string? root = Environment.GetEnvironmentVariable("ERATW_MEDIA_ROOT");
        if (!BadAppleSource.IsLocal(root)) throw new InvalidDataException("Missing local title media root.");
        var source = new BadAppleSource(root!);
        try
        {
            var demo = new TitleDemo(activation, source);
            if (Interlocked.CompareExchange(ref active, demo, null) != null)
                throw new InvalidOperationException("Title demo already active.");
            long start = Environment.TickCount64;
            var next = Task.Run(() => demo.Play(source, start));
            playback = playback.IsCompletedSuccessfully ? next : Task.WhenAll(playback, next);
        }
        catch { source.Dispose(); throw; }
    }

    private Frame Read(BadAppleSource source, int number) =>
        new(generation, number, source.ReadFrame(number));

    private async Task Play(BadAppleSource source, long start)
    {
        using (source)
        {
            try
            {
                while (ReferenceEquals(this, Volatile.Read(ref active)) && frame.Number < BadAppleClock.Count)
                {
                    int number = (int)Math.Min(BadAppleClock.Count, 1 + (Environment.TickCount64 - start) / Interval);
                    if (number > frame.Number) Volatile.Write(ref frame, Read(source, number));
                    long delay = number * Interval - (Environment.TickCount64 - start);
                    if (delay > 0) await Task.Delay((int)delay).ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                or NotSupportedException or ArgumentException)
            {
                Volatile.Write(ref frame, new(generation, frame.Number, [], true));
            }
        }
    }
}
