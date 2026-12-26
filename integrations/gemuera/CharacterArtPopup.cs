#nullable enable
using System;

namespace EraTW.Next.GEmuera;

/// <summary>
/// UI-thread model for a separate, monospaced, non-wrapping surface. Each show
/// owns one generation. Timer/input callbacks must capture that generation.
/// </summary>
internal sealed class CharacterArtPopup : IDisposable
{
    private const int LastFrame = 6572;
    private const int LastPage = 174;
    private bool _shown, _disposed;

    public long Generation { get; private set; } = -1;
    public string? Key { get; private set; }
    public int Frame { get; private set; }
    public string? Text { get; private set; }
    public string? CloseReason { get; private set; }
    public bool IsVisible => Key is not null;

    public bool Show(long generation, string key, int frame, string text)
    {
        if (_disposed || generation < 0 || generation < Generation || text is null) return false;
        int limit = key switch { "BADAPPLE" => LastFrame, "F002" => LastPage, _ => 0 };
        if (frame < 1 || frame > limit) return false;
        if (generation > Generation) AdvanceGeneration(generation);
        if (_shown) return false;
        _shown = true;
        Key = key;
        Frame = frame;
        Text = text;
        return true;
    }

    public bool AdvanceFrame(long generation, int frame, string text)
    {
        if (generation != Generation || Key != "BADAPPLE" || text is null ||
            frame <= Frame || frame > LastFrame) return false;
        Frame = frame;
        Text = text;
        return true;
    }

    public bool Skip(long generation) => Close(generation, "skip");

    public bool Close(long generation, string reason)
    {
        if (generation != Generation || !IsVisible) return false;
        Key = null;
        Frame = 0;
        Text = null;
        CloseReason = reason;
        // Keep _shown latched: a late show must not resurrect this event.
        return true;
    }

    public bool AdvanceGeneration(long generation)
    {
        if (_disposed || generation <= Generation) return false;
        Close(Generation, "generation");
        Generation = generation;
        CloseReason = null;
        _shown = false;
        return true;
    }

    public void Dispose()
    {
        Close(Generation, "dispose");
        _disposed = true;
    }
}
