#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private AudioStreamPlayer? _sceneMusic;
    private string? _sceneMusicFile;
    private int _sceneMusicMode;
    private bool SceneMusicAvailable => Directory.Exists(SceneMusicRoot);
    private static string SceneMusicRoot => ProjectSettings.GlobalizePath("res://Next/media/bgm");

    private void SelectSceneMusic(int mode)
    {
        _sceneMusicMode = mode;
        RefreshSceneMusic(restart: false);
    }

    private void RefreshSceneMusic(bool restart)
    {
        string? selected = null;
        int separator = MediaSceneKey.IndexOf(':');
        if (separator > 0 && int.TryParse(MediaSceneKey.AsSpan(0, separator), NumberStyles.None,
            CultureInfo.InvariantCulture, out int map) && map is >= 0 and <= 10)
        {
            string mood = _sceneMusicMode switch
            {
                1 => "lively",
                2 => "tense",
                _ => _mediaLight switch { MediaLight.Dusk => "dusk", MediaLight.Night => "night", _ => "day" }
            };
            selected = Path.Combine(SceneMusicRoot, FormattableString.Invariant($"{map:00}-{mood}.ogg"));
        }
        if (!restart && string.Equals(_sceneMusicFile, selected, StringComparison.Ordinal)) return;

        _sceneMusicFile = selected;
        if (_sceneMusic is { } previous)
        {
            previous.Stop();
            var stream = previous.Stream;
            previous.Stream = null;
            stream?.Dispose();
        }
        if (selected is null || !File.Exists(selected)) return;

        try
        {
            if (!MediaLocalPath(selected)) return;
            var stream = AudioStreamOggVorbis.LoadFromBuffer(ReadBackdropFile(selected, 2 * 1024 * 1024));
            if (stream is null) return;
            if (stream.GetLength() <= 0) { stream.Dispose(); return; }
            stream.Loop = true;
            if (_sceneMusic is null)
            {
                _sceneMusic = new AudioStreamPlayer { Name = "SceneBgm", Bus = PresentationBuses.Music };
                AddChild(_sceneMusic);
            }
            _sceneMusic.Stream = stream;
            TickSceneMusic();
            _sceneMusic.Play();
            TickSceneMusic();
        }
        catch (Exception error) when (MediaFileFailure(error)) { }
    }

    private void TickSceneMusic()
    {
        if (_sceneMusic?.Stream is null) return;
        _sceneMusic.StreamPaused = _closing || _transitioning || _stagePlaying.ContainsKey(StageTrack.Music);
        // The Music bus already carries the player's background volume.
        // A previous performance's private gain must not silence a new scene.
        _sceneMusic.VolumeDb = Mathf.LinearToDb(.55f);
    }

    private static float LegacyMasterLevel()
    {
        if (!OS.GetCmdlineUserArgs().Contains("--next-scroll")) return 1f;
        using var prefs = new ConfigFile();
        if (prefs.Load(PlayerSettingPath("next-scroll.cfg")) != Error.Ok || !prefs.HasSectionKey("sound", "volume"))
            return 1f;
        return Math.Clamp(prefs.GetValue("sound", "volume").AsInt32(), 0, 100) / 100f;
    }

    private Button _gameMute = null!;
    private IPresentationMute _mute = null!;
    private bool? _beforeAudioPreview, _lastGameMuteWrite;
    private bool _changedAudioPreview;

    private void BuildGameAudioControl(HBoxContainer row)
    {
        bool? current = ReadGameMute();
        _gameMute = new Button
        {
            Name = "PaletteGameMute", Text = "静音", ToggleMode = true, Disabled = current is null,
            AccessibilityName = "游戏静音，仅本次运行",
            TooltipText = "预览游戏总静音。应用仅保留到本次运行；不写入外观默认值，也不改原生音量。"
        };
        _gameMute.SetPressedNoSignal(current ?? false);
        _gameMute.Toggled += muted =>
        {
            if (EditingPalette && _beforeAudioPreview is not null)
                _changedAudioPreview |= TrySetGameMute(muted);
        };
        row.AddChild(_gameMute);
    }

    private bool? ReadGameMute() => _mute.Manual;

    private bool TrySetGameMute(bool muted)
    {
        if (!_mute.SetManual(muted)) return false;
        _lastGameMuteWrite = muted;
        return true;
    }

    private void BeginGameAudioPreview()
    {
        _beforeAudioPreview = ReadGameMute();
        _changedAudioPreview = false;
        _gameMute.Disabled = _beforeAudioPreview is null;
        _gameMute.SetPressedNoSignal(_beforeAudioPreview ?? false);
    }

    private void FinishGameAudioPreview(bool apply)
    {
        if (!apply && _changedAudioPreview && _beforeAudioPreview is { } before &&
            ReadGameMute() == _lastGameMuteWrite)
            TrySetGameMute(before);
        _beforeAudioPreview = null;
        _changedAudioPreview = false;
    }
}
