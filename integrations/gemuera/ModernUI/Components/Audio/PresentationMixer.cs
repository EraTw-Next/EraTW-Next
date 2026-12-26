#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal static class PresentationBuses
{
    public const string Music = "NextBgm", Media = "NextMedia";
}

internal sealed partial class PresentationMixer : Node
{
    private const double FadeSeconds = .12;
    private IPresentationSettings? _settings;
    private IPresentationMute? _mute;
    private bool _away;
    private int _master;
    private Route _music, _media;
    private float _entryDb;
    private Vector3 _from, _current, _target;
    private double _elapsed;

    public void Bind(IPresentationSettings settings, IPresentationMute mute)
    {
        _settings = settings;
        _mute = mute;
        _master = AudioServer.GetBusIndex("Master");
        _entryDb = AudioServer.GetBusVolumeDb(_master);
        _music = Route.Acquire(PresentationBuses.Music);
        _media = Route.Acquire(PresentationBuses.Media);
        _away = !System.Array.Exists(DisplayServer.GetWindowList(), DisplayServer.WindowIsFocused);
        ApplyFocus();
        _target = Gains(settings.Current);
        Apply(_target);
        SetProcess(false);
        settings.Changed += OnChanged;
    }

    private readonly record struct Route(string Name, float InitialDb, bool Owned)
    {
        public static Route Acquire(string name)
        {
            int index = AudioServer.GetBusIndex(name);
            if (index >= 0) return new(name, AudioServer.GetBusVolumeDb(index), false);
            index = AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, "Master");
            return new(name, 0, true);
        }

        public void SetGain(float volume)
        {
            int index = AudioServer.GetBusIndex(Name);
            if (index > 0) AudioServer.SetBusVolumeDb(index, InitialDb + Mathf.LinearToDb(volume));
        }

        public void Release()
        {
            int index = AudioServer.GetBusIndex(Name);
            if (index <= 0) return;
            if (Owned) AudioServer.RemoveBus(index);
            else AudioServer.SetBusVolumeDb(index, InitialDb);
        }
    }

    private static Vector3 Gains(PresentationPreferences p) => new(p.MasterVolume, p.BackgroundVolume, p.MediaVolume);

    private void OnChanged(PresentationPreferences next)
    {
        if (_away) ApplyFocus();
        var gains = Gains(next);
        if (gains == _target) return;
        _from = _current;
        _target = gains;
        _elapsed = 0;
        SetProcess(true);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusIn && what != NotificationApplicationFocusOut) return;
        _away = what == NotificationApplicationFocusOut;
        ApplyFocus();
    }

    private void ApplyFocus() => _mute?.SetBackground(_away && _settings?.Current.MuteInBackground == true);

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_elapsed < FadeSeconds)
        {
            Apply(_from.Lerp(_target, (float)(_elapsed / FadeSeconds)));
            return;
        }
        Apply(_target);
        SetProcess(false);
    }

    private void Apply(Vector3 gains)
    {
        // The player's Master preference scales the host's entry gain. Zero maps to exact silence.
        AudioServer.SetBusVolumeDb(_master, _entryDb + Mathf.LinearToDb(gains.X));
        _music.SetGain(gains.Y);
        _media.SetGain(gains.Z);
        _current = gains;
    }

    public override void _ExitTree()
    {
        if (_settings == null) return;
        _settings.Changed -= OnChanged;
        _settings = null;
        _mute?.SetBackground(false);
        _mute = null;
        SetProcess(false);
        AudioServer.SetBusVolumeDb(_master, _entryDb);
        _media.Release();
        _music.Release();
    }
}
