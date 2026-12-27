using System;

namespace EraTW.Next.GEmuera;

// The generator releases a whole mix block at once. Its tail is still
// pending until the next mix, even on drivers that report zero latency.
internal struct PcmPlaybackClock
{
    private long _played;
    public long PendingOutputFrames { get; private set; }

    public long Update(long mixed, double sinceMix, double untilMix, double outputLatency)
    {
        double pending = Math.Max(0, Math.Max(untilMix, outputLatency - sinceMix));
        long heard = mixed - (long)Math.Round(pending * MediaInfo.SampleRate);
        // Mix callbacks and the UI can straddle a block boundary. A late
        // poll may catch up to consumed PCM but never to unconsumed audio.
        _played = Math.Max(_played, heard);
        PendingOutputFrames = Math.Max(0, mixed - _played);
        return _played;
    }
}
