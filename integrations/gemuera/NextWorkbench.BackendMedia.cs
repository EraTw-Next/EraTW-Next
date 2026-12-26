#nullable enable
using System;
using System.Linq;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private void RegisterSoundControls(BackendSettingsBridge b)
    {
        const string media = "音频与解码";
        b.Switch(1, media, "Mute", "手动静音", "切换隐私或切回应用时仍保留",
            () => ReadGameMute() == true, v => TrySetGameMute(v), false, BackendTiming.Session,
            () => ReadGameMute() != null && !EditingPalette);
        b.Choice(1, "所在地点", "SceneMusic", "场景配乐", "进入其他地点后恢复按时段播放",
            () => _sceneMusicMode, SelectSceneMusic, [0, 1, 2], 0,
            n => n switch { 1 => "热闹", 2 => "紧张", _ => "按时段" }, BackendTiming.Session,
            () => !_closing && !_transitioning && MediaEnabled && !MediaPanelOpen &&
                MediaSceneKey.Length != 0 && _sceneMusic?.Stream != null);
        AudioOutput.Register(b, _mute);
        b.Info(1, media, "AudioDriver", "音频后端", "启动时由引擎选择", AudioServer.GetDriverName);
        b.Info(1, media, "MixRate", "混音采样率", "当前输出设备的混音频率", () => $"{AudioServer.GetMixRate():0} Hz");
        b.Info(1, media, "Decoder", "视频解码", "仅检查 FFmpeg 与 FFprobe 程序文件，不启动播放",
            () => _boot.OriginalPlaying ? "原版片头播放中" : b.DecoderFileStatus);
        b.Info(1, media, "MediaBuffer", "视频缓冲", "每路使用双帧 RGBA 和固定 PCM 队列", () => "2 帧 / 48 块");
        b.Info(1, media, "AudioStream", "视频音轨", "按已播放的音频采样对齐画面", () => MediaInfo.SampleRate + " Hz");
        b.Info(1, media, "BootSource", "片头来源", "启动参数优先，未指定时自动查找", () =>
            System.Environment.GetEnvironmentVariable("ERATW_BOOT_MEDIA") != null ? "环境指定" :
            string.IsNullOrWhiteSpace(_preferences.Current.BootVideo) ? "自动查找" : "用户指定");
        b.Info(1, media, "SceneSource", "场景媒体来源", "可在启动环境指定场景素材目录", () =>
            System.Environment.GetEnvironmentVariable("ERATW_SCENE_MEDIA") == null ? "默认目录" : "环境指定");
        b.Info(1, media, "ArchiveBudget", "单项解压上限", "原版资源包中每项媒体的读取限制", () => "64 MiB");
        RegisterStageControls(b);
    }

    private void RegisterStageControls(BackendSettingsBridge b)
    {
        const string stage = "演出分轨";
        int[] steps = Enumerable.Range(0, 21).Select(i => i * 5).ToArray();
        b.Switch(1, stage, "StageMute", "演出静音", "仅关闭演出声音，保留各轨音量",
            () => _stageMuted, muted => { _stageMuted = muted; RenderStage(); },
            false, BackendTiming.Session, ready: () => StageChannels.Any(c => HasStageAudio(c.Track)),
            lockedReason: () => _stageAudio.Count == 0 ? "当前演出没有可播放的音轨" : null);
        foreach (var (key, track, title) in StageChannels)
        {
            b.Choice(1, stage, "Stage" + key, title, track == StageTrack.Music ?
                "同时调节场景配乐与演出音乐" : "调节演出中的" + title,
                () => (int)MathF.Round(_stageMix.Gain(track) * 100), value =>
                {
                    SetStageGain(track, value);
                    RenderStage();
                    SaveField(StageVolumePath, "stage", key, value);
                    KeepNative(key, value, "stage");
                }, steps, 100, n => n + "%", ready: () => HasStageAudio(track),
                lockedReason: () => HasStageAudio(track) ? null : "当前演出没有可播放的" + title + "轨道");
        }
        bool CanDuck() => HasStageAudio(StageTrack.Voice) &&
            (HasStageAudio(StageTrack.Music) || HasStageAudio(StageTrack.Ambience));
        b.Choice(1, stage, "StageDuck", "人声期间背景音量", "人声响起时保留的演出音乐和环境音比例",
            () => (int)MathF.Round(_stageMix.Duck * 100),
            value => { _stageMix = _stageMix with { Duck = value / 100f }; RenderStage(); },
            steps, 35, n => n + "%", BackendTiming.Session, ready: CanDuck,
            lockedReason: () => CanDuck() ? null : "需要可播放的人声与音乐或环境音轨");
    }

    private sealed partial class ScrollView
    {
        private static FolioSkin[]? _skins;
        internal static FolioSkin[] DrawerSkins => _skins ??= BetaThemes.Select(t => new FolioSkin(
            t.Id, t.Name, new(t.Panel), new(t.Ink), new(t.Muted), new(t.Accent), new(t.Secondary),
            new(t.Border), new(t.ScrimRgb), t.Radius, t.Pattern)).ToArray();

        internal static int DrawerTheme(ScrollView? view)
        {
            if (view != null) return view._themeIndex;
            using var prefs = new ConfigFile();
            if (prefs.Load(ScrollPrefs) != Error.Ok) return 0;
            var id = prefs.GetValue("appearance", "theme", "").AsString();
            return Math.Max(0, Array.FindIndex(BetaThemes, theme => theme.Id == id));
        }

        private void SaveDrawerPreferences(int index)
        {
            ApplyScrollPreferences(index);
            if (!_savedAppearance) throw new System.IO.IOException("绘卷设置无法保存");
        }

        private static void ChooseDrawerTheme(ScrollView? view, int index)
        {
            if (view != null)
            {
                view.SaveDrawerPreferences(index);
                return;
            }
            using var prefs = new ConfigFile();
            var result = prefs.Load(ScrollPrefs);
            if (result != Error.Ok && result != Error.FileNotFound) throw new System.IO.IOException("无法读取绘卷设置");
            prefs.SetValue("appearance", "theme", BetaThemes[index].Id);
            if (prefs.Save(ScrollPrefs) != Error.Ok) throw new System.IO.IOException("绘卷设置无法保存");
        }

        internal static void RegisterDrawerControls(BackendSettingsBridge b, Func<ScrollView?> get)
        {
            bool Ready() => get() is { Visible: true };
            ScrollView View() => get()!;
            void Update(Action<ScrollView> adjust)
            {
                var view = View();
                adjust(view);
                view.SaveDrawerPreferences(view._themeIndex);
            }
            const string group = "绘卷";
            b.Choice(0, group, "ScrollTheme", "绘卷主题", "背景、文字与面板一起变化",
                () => DrawerTheme(get()), i => ChooseDrawerTheme(get(), i),
                Enumerable.Range(0, BetaThemes.Length).ToArray(), 0, i => BetaThemes[i].Name);
            b.Choice(0, group, "ScrollTypeface", "绘卷字体", "绘卷使用独立的正文样式",
                () => View()._sansReading, f => Update(view => view._sansReading = f),
                [false, true], false, sans => sans ? "黑体" : "宋体", ready: Ready);
            b.Switch(0, group, "ScrollStill", "减少动态", "抑制绘卷震屏等效果",
                () => View()._still, v => Update(view => view._still = v), false, ready: Ready);
            b.Switch(1, group, "ScrollMute", "绘卷静音偏好", "保存为下次进入绘卷时的静音状态",
                () => View()._rememberedMute == true, muted => Update(view =>
                {
                    view._rememberedMute = muted;
                    view._owner.TrySetGameMute(muted);
                }), false, ready: () => Ready() && View()._owner.ReadGameMute() != null);
            b.Info(4, "缓存预算", "Atlas", "地图插画", "地图内切换，换图后释放上一张纹理", () =>
                !Ready() || View()._atlas?.IsVisibleInTree() != true ? "未打开" :
                    View()._atlasAlternate == null ? "原样" : View()._atlasArtId == 99 ? "全图" : "本区");
            b.Choice(3, group, "TextRate", "文字速度", "仅控制当前段落的逐字显示",
                () => View()._rate, rate => Update(view =>
                {
                    view._rate = rate;
                    if (rate == 0) view.RevealPassage();
                }), [18, 36, 72, 0], 36, n => n == 0 ? "瞬显" : n + " 字/秒", ready: Ready);
            b.Choice(3, group, "AutoPace", "自动滚动速度", "只滚动本页，不代替选择",
                () => View()._autoPace, n => Update(view => view._autoPace = n),
                [15, 30, 60], 30, n => n + " px/s", ready: Ready);
            b.Switch(3, group, "Intent", "Tab 展开意图", "关闭后 Tab 仅移动焦点",
                () => View()._useTab, v => Update(view => view._useTab = v), true, ready: Ready);
            b.Switch(3, group, "RightClick", "右键收起", "关闭后仍可按 Esc 返回",
                () => View()._useRightClick, v => Update(view => view._useRightClick = v), true, ready: Ready);
        }
    }
}
