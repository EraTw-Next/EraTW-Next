#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

internal interface IPresentationMute : IDisposable
{
    bool? Manual { get; }
    bool SetManual(bool muted);
    bool ProtectOutput(bool protect);
    void SetPrivacy(bool hidden);
    void SetBackground(bool muted);
}

/// <summary>Temporary silence never becomes a user preference or stops the source.</summary>
internal sealed class PresentationMute : IPresentationMute
{
    private readonly bool? _entry;
    private bool _privacy, _background, _routing;
    private bool? _last;
    public bool? Manual { get; private set; }

    public PresentationMute()
    {
        int master = AudioServer.GetBusIndex("Master");
        if (master >= 0) _entry = Manual = AudioServer.IsBusMute(master);
    }

    public bool SetManual(bool muted)
    {
        if (Manual == null || Manual == muted) return false;
        Manual = muted;
        Apply();
        return true;
    }

    public void SetPrivacy(bool hidden) { _privacy = hidden; Apply(); }
    public void SetBackground(bool muted) { _background = muted; Apply(); }

    public bool ProtectOutput(bool protect)
    {
        int master = AudioServer.GetBusIndex("Master");
        if (Manual == null || master < 0) return false;
        _routing = protect;
        Apply();
        return !protect || AudioServer.IsBusMute(master);
    }

    private void Apply()
    {
        int master = AudioServer.GetBusIndex("Master");
        if (Manual == null || master < 0) return;
        bool muted = _routing || _privacy || _background || Manual.Value;
        if (AudioServer.IsBusMute(master) == muted) return;
        AudioServer.SetBusMute(master, muted);
        _last = muted;
    }

    public void Dispose()
    {
        int master = AudioServer.GetBusIndex("Master");
        if (master >= 0 && _entry is bool original && AudioServer.IsBusMute(master) == _last)
            AudioServer.SetBusMute(master, original);
        _last = null;
    }
}
