#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private Label _resolution = null!, _factor = null!, _sound = null!, _tools = null!;
    private bool _checking;
    private HBoxContainer _masterRow = null!;

    private void BuildPages()
    {
        BuildAppearance();

        var mix = Card(1, "声音");
        _masterRow = Slider(mix, "Master", "主音量", "同步调节所有声道", 0, p => Mathf.RoundToInt(p.MasterVolume * 100),
            (p, v) => p with { MasterVolume = v / 100f });
        Slider(mix, "Music", "背景音乐", "配乐与环境声", 0, p => Mathf.RoundToInt(p.BackgroundVolume * 100),
            (p, v) => p with { BackgroundVolume = v / 100f });
        Slider(mix, "Media", "媒体音量", "片头与场景视频", 0, p => Mathf.RoundToInt(p.MediaVolume * 100),
            (p, v) => p with { MediaVolume = v / 100f });
        ToggleSetting(mix, "AutoMute", "后台静音", "切换到其他应用时静音",
            p => p.MuteInBackground, (p, v) => p with { MuteInBackground = v });
        ToggleSetting(Card(1, "启动"), "BootHint", "加载提示", "下次启动时显示加载进度",
            p => p.ShowBootHint, (p, v) => p with { ShowBootHint = v });

        var window = Card(2, "视频浮窗");
        static string Edge(int dock) => (DockEdge)dock switch
        {
            DockEdge.Left => "靠左", DockEdge.Right => "靠右", DockEdge.Top => "靠上", DockEdge.Bottom => "靠下", _ => "自由"
        };
        Slider(window, "MediaScale", "视频缩放", "空间不足时自动缩小", 65, p => Mathf.RoundToInt(p.MediaLayout.Scale * 100),
            (p, v) => p with { MediaLayout = p.MediaLayout with { Scale = v / 100f } }, 200);
        Preference(window, "MediaDock", "停靠位置", "优先避开输入和选项", [0, 1, 2, 3, 4], Edge,
            p => (int)p.MediaLayout.Dock, (p, v) => p with { MediaLayout = p.MediaLayout with { Dock = (DockEdge)v } });
        Slider(window, "MediaOpacity", "视频不透明度", "只调节场景画面", 35, p => Mathf.RoundToInt(p.MediaLayout.Opacity * 100),
            (p, v) => p with { MediaLayout = p.MediaLayout with { Opacity = v / 100f } });
        ToggleSetting(window, "ClipMuted", "视频浮窗静音", "保留背景音乐与其他声音",
            p => p.ClipMuted, (p, v) => p with { ClipMuted = v });
        var art = Card(2, "角色图文");
        Slider(art, "ArtScale", "图文缩放", "按可用空间调整尺寸", 65, p => Mathf.RoundToInt(p.ArtLayout.Scale * 100),
            (p, v) => p with { ArtLayout = p.ArtLayout with { Scale = v / 100f } }, 200);
        Preference(art, "ArtDock", "停靠位置", "自由模式保留上次拖动位置", [0, 1, 2, 3, 4], Edge,
            p => (int)p.ArtLayout.Dock, (p, v) => p with { ArtLayout = p.ArtLayout with { Dock = (DockEdge)v } });
        Slider(art, "ArtOpacity", "图文不透明度", "调节角色图文浮窗", 35, p => Mathf.RoundToInt(p.ArtLayout.Opacity * 100),
            (p, v) => p with { ArtLayout = p.ArtLayout with { Opacity = v / 100f } });
        var privacy = Card(2, "隐私");
        Preference(privacy, "Privacy", "老板键", "隐藏媒体并静音，再按恢复", [6, 7, 8, 9, 10, 12],
            n => "F" + n, p => p.PrivacyKey, (p, v) => p with { PrivacyKey = v });
        ToggleSetting(privacy, "Curtain", "纯色遮幕", "隐藏时一并遮住正文",
            p => p.PrivacyCurtain, (p, v) => p with { PrivacyCurtain = v });

        var keys = Card(3, "窗口与输入");
        var jump = ActionButton(Field(keys, "老板键", "输入时加按 Ctrl 隐藏，松开 Ctrl 后单按恢复"),
            "PrivacyShortcut", "", () =>
            {
                SelectPage(2);
                GetTree().Connect(SceneTree.SignalName.ProcessFrame, Callable.From(() =>
                {
                    if (IsInstanceValid(this) && Visible && _scrim.Visible && CurrentPage == 2 &&
                        _tabs[2].HasFocus() && FindChild("PrivacyPrev", true, false) is Button key) key.GrabFocus();
                }), (uint)ConnectFlags.OneShot);
            });
        Sync += p => jump.Text = $"更改   F{p.PrivacyKey}";
        Badge(Field(keys, "打开设置", "输入或搜索时使用 Ctrl + F2"), "F2", 96);
        Badge(Field(keys, "切换全屏", "编辑文本时请使用组合键"), "F11 / Alt + Enter", 96);
        Badge(Field(keys, "操作浮窗", "切换映像与字符画工具，Esc 返回正文"), "Alt + V", 96);
        Badge(Field(keys, "本页目录", "快速跳至设置分组"), "Ctrl + G", 96);
        var reading = Card(3, "正文与回顾");
        Badge(Field(reading, "调整字号", "指向正文或回顾记录"), "Ctrl + 滚轮", 96);
        Badge(Field(reading, "查找文字", "打开回顾后搜索"), "Ctrl + F", 96);
        Badge(Field(reading, "加快显示", "按住快进，松开恢复"), "Ctrl / 右键", 96);
        Badge(Field(reading, "预览选项", "按 Enter 确认"), "数字 / 方向键", 96);

        var display = Card(4, "运行状态");
        ActionButton(Field(display, "本地检查", "只检查显示、声音和媒体工具"), "SettingsCheck", "重新检测", CheckDisplay);
        _resolution = Badge(Field(display, "窗口尺寸", "当前窗口的像素宽高"), "", 120);
        _factor = Badge(Field(display, "实际缩放", "小窗会自动限制放大倍数"), "", 120);
        _sound = Badge(Field(display, "主声道", "当前音量与静音状态"), "", 120);
        _tools = Badge(Field(Card(4, "场景视频"), "FFmpeg 与 FFprobe", "仅检查程序文件是否存在"), "", 120);
    }

    private void RequestReset()
    {
        int page = CurrentPage;
        int request = _positionRequest;
        if (!_reset.Visible) return;
        ConfirmRequested?.Invoke($"将「{SettingsPages.Titles[page]}」恢复为默认值？",
            page == 4 ? "仅恢复可调整的全局项目。保留需要单独确认的设置与正在采集的输入回放，不更改存档。" :
                "确认后将替换本页的自定义设置。其他页面保持不变。", "恢复默认", () =>
        {
            if (!Visible || !_scrim.Visible || page != CurrentPage || _directory.Visible ||
                request != _positionRequest) return;
            bool saved = _backend?.Reset(page) != false;
            RefreshBackend();
            if (page == 0 && _read != null) ApplyReading(_read().Defaults);
            _settings.Update(SettingsPages.Reset(page, _settings.Current));
            Status(saved ? SettingsPages.Titles[page] + "已恢复默认值" : "部分设置未能保存");
        });
    }

    private void ReadDisplay()
    {
        var window = GetWindow();
        _resolution.Text = $"{window.Size.X} × {window.Size.Y}";
        _factor.Text = $"{window.ContentScaleFactor * 100:0.#}%";
        int master = AudioServer.GetBusIndex("Master");
        _sound.Text = master < 0 ? "未找到" : AudioServer.IsBusMute(master) ? "已静音" :
            $"{Mathf.RoundToInt(_settings.Current.MasterVolume * 100)}%";
    }

    private async void CheckDisplay()
    {
        ReadDisplay();
        RefreshBackend();
        if (_checking) return;
        _checking = true;
        _tools.Text = "检测中";
        bool found = await Task.Run(() =>
        {
            try
            {
                FfmpegTools.Resolve("ffmpeg", null);
                FfmpegTools.Resolve("ffprobe", null);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        });
        _checking = false;
        if (IsInstanceValid(_tools)) _tools.Text = found ? "已找到" : "未找全";
    }
}
