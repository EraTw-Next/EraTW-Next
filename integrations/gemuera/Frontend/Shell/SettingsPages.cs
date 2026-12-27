#nullable enable
using System;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal readonly record struct SettingsReading(int Points, int Spacing, int Gutter, int Theme, bool Scroll = false)
{
    public int StepSize(int direction) => Scroll
        ? Math.Clamp(Points + 2 * Math.Sign(direction), 16, 42) : ReadingScale.Step(Points, direction);
    internal SettingsReading Defaults => new(Scroll ? 21 : 18, 4, 12, 0, Scroll);
}

internal static class SettingsPages
{
    public static readonly string[] Titles = ["外观排版", "启动与媒体", "浮窗与老板键", "快捷键与交互", "高级与诊断"];

    internal static (string Prompt, string Success) ResetNotice(int page, IBackendSettingsBridge? backend)
    {
        if (page == 0 && backend?.Items.Any(item => item.Page == page && item.Id == "Resolution" && !item.Editable) == true)
            return ("仅恢复当前可调整的项目。窗口高度暂不可调，将保留已保存的高度。",
                "已恢复可调整项，窗口高度已保留");
        return (page == 4 ? "仅恢复可调整的全局项目。保留需要单独确认的设置与正在采集的输入回放，不更改存档。" :
            "仅恢复本页可调整的项目。其他页面保持不变。", Titles[page] + "的可调整项已恢复默认值");
    }

    // Reset only controls exposed on this page, preserving custom sources and window placement.
    public static PresentationPreferences Reset(int page, PresentationPreferences current)
    {
        var defaults = new PresentationPreferences();
        return page switch
        {
            0 => current with { PanelOpacity = defaults.PanelOpacity, ScalePercent = defaults.ScalePercent },
            1 => current with
            {
                MasterVolume = defaults.MasterVolume, BackgroundVolume = defaults.BackgroundVolume,
                MediaVolume = defaults.MediaVolume, MuteInBackground = defaults.MuteInBackground,
                ShowBootHint = defaults.ShowBootHint
            },
            2 => current with
            {
                PrivacyKey = defaults.PrivacyKey, PrivacyCurtain = defaults.PrivacyCurtain, ClipMuted = defaults.ClipMuted,
                MediaLayout = defaults.MediaLayout with { X = current.MediaLayout.X, Y = current.MediaLayout.Y },
                ArtLayout = defaults.ArtLayout with { X = current.ArtLayout.X, Y = current.ArtLayout.Y }
            },
            _ => current
        };
    }
}
