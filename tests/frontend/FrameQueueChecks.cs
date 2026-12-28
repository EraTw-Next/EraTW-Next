using EraTW.Next.GEmuera;
using static Program;

internal static class FrameQueueChecks
{
    public static void Run()
    {
        var video = new MediaBlocks(2, 1);
        using var guard = new Timer(_ => video.Close(), null, 3000, Timeout.Infinite);
        using var input = new MemoryStream(Enumerable.Range(0, 16).Select(i => (byte)i).ToArray());
        Check(video.Due(10, out _) is null, "empty queue");
        for (int i = 0; i <= 7; ++i) video.ReadNext(input);
        var borrowed = video.Due(10, out var first);
        Check(first == 7 && borrowed is [7], "a late burst lost its last image");
        video.ReadNext(input);
        Check(borrowed![0] == 7, "upload buffer was overwritten");
        video.Release();
        video.ReadNext(input);
        video.ReadNext(input);
        video.ReadNext(input);
        Check(video.Due(10, out var latest) is [10] && latest == 10, "late skip or early frame");
        video.Release();
        Check(video.Due(10, out _) == null && video.Due(11, out _) is [11], "future frame was lost");
        video.Release();
    }
}
