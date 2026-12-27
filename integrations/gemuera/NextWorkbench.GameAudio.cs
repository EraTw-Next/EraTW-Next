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

    private string? SceneMusicPath(int mode)
    {
        string? selected = null;
        int separator = MediaSceneKey.IndexOf(':');
        if (separator > 0 && int.TryParse(MediaSceneKey.AsSpan(0, separator), NumberStyles.None,
            CultureInfo.InvariantCulture, out int map) && map is >= 0 and <= 10)
        {
            string mood = mode switch
            {
                1 => "lively",
                2 => "tense",
                _ => _mediaLight switch { MediaLight.Dusk => "dusk", MediaLight.Night => "night", _ => "day" }
            };
            selected = Path.Combine(SceneMusicRoot, FormattableString.Invariant($"{map:00}-{mood}.ogg"));
        }
        return selected;
    }

    private static AudioStreamOggVorbis? LoadSceneMusic(string selected)
    {
        if (!File.Exists(selected) || !MediaLocalPath(selected)) return null;
        return AudioStreamOggVorbis.LoadFromBuffer(ReadBackdropFile(selected, 2 * 1024 * 1024));
    }

    private bool SelectSceneMusic(int mode) => ChangeSceneMusic(mode, false, true, LoadSceneMusic);

    private void RefreshSceneMusic(bool restart) =>
        ChangeSceneMusic(_sceneMusicMode, restart, false, LoadSceneMusic);

    private bool ChangeSceneMusic(int mode, bool restart, bool manual, Func<string, AudioStreamOggVorbis?> load)
    {
        string? selected = SceneMusicPath(mode);
        if (!restart && selected != null && _sceneMusic?.Stream != null &&
            string.Equals(_sceneMusicFile, selected, StringComparison.Ordinal)) return true;

        AudioStreamOggVorbis? candidate = null;
        if (selected != null)
        {
            try
            {
                candidate = load(selected);
                if (candidate != null && !(candidate.GetLength() > 0))
                {
                    candidate.Dispose();
                    candidate = null;
                }
            }
            catch (Exception error) when (MediaFileFailure(error))
            {
                candidate?.Dispose();
                candidate = null;
            }
        }
        // A manual choice may be declined. A real scene change must retire
        // the old place's music even when the next location has no track.
        if (manual && candidate == null) return false;
        _sceneMusicMode = mode;
        _sceneMusicFile = selected;
        if (_sceneMusic is { } previous)
        {
            previous.Stop();
            var stream = previous.Stream;
            previous.Stream = null;
            stream?.Dispose();
        }
        if (candidate == null) return false;
        candidate.Loop = true;
        if (_sceneMusic is null)
        {
            _sceneMusic = new AudioStreamPlayer { Name = "SceneBgm", Bus = PresentationBuses.Music };
            AddChild(_sceneMusic);
        }
        _sceneMusic.Stream = candidate;
        TickSceneMusic();
        _sceneMusic.Play();
        TickSceneMusic();
        return true;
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
