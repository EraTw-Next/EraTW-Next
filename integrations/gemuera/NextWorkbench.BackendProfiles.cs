#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using EraTW.Next.GEmuera;
using Godot;
using File = System.IO.File;

public partial class NextWorkbench
{
    private static void SaveField(string path, string section, string key, Variant value)
    {
        string absolute = ProjectSettings.GlobalizePath(path);
        if (new FileInfo(absolute).LinkTarget != null) throw new InvalidDataException();
        using var settings = new ConfigFile();
        if (settings.Load(path) is not (Error.Ok or Error.FileNotFound)) throw new IOException();
        settings.SetValue(section, key, value);
        if (settings.Save(path) != Error.Ok) throw new IOException();
    }

    // Mounted play creates an isolated user:// each run. Keep just the settings this
    // drawer changed, never a copy of the native profile or a path from its TOML.
    private static void KeepNative(string key, Variant value, string section = "Display")
    {
        string path = PlayerSettingPath("next-backend.cfg");
        if (!path.StartsWith("user://", StringComparison.Ordinal)) SaveField(path, section, key, value);
    }

    private static void RestoreBackendProfile(ConfigFile profile)
    {
        try
        {
            Restore("Display", "user://settings.cfg");
            Restore("stage", "user://next-stage-volume.cfg");
            if (File.Exists(ProjectSettings.GlobalizePath("user://config.toml"))) return;
            var logs = new List<(string Section, string Key, string Value)>();
            foreach (string section in BackendExpertFields.ProfileSections)
            {
                if (!profile.HasSection(section)) continue;
                foreach (string key in profile.GetSectionKeys(section))
                {
                    var raw = profile.GetValue(section, key);
                    if (raw.VariantType == Variant.Type.String && BackendLogField.Accepts(section, key, raw.AsString()))
                        logs.Add((section, key, raw.AsString()));
                }
            }
            if (logs.Count > 0) WriteLogFields(logs);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            GD.PushWarning("部分本地偏好无法恢复，保留宿主现有设置。");
        }

        void Restore(string section, string target)
        {
            string path = ProjectSettings.GlobalizePath(target);
            if (!profile.HasSection(section) || File.Exists(path) || new FileInfo(path).LinkTarget != null) return;
            using var output = new ConfigFile();
            foreach (string key in profile.GetSectionKeys(section))
            {
                var value = profile.GetValue(section, key);
                if (ValidNative(section, key, value)) output.SetValue(section, key, value);
            }
            if (output.HasSection(section) && output.Save(target) != Error.Ok) throw new IOException();
        }
    }

    private static bool FitsDisplay(int height)
    {
        if (DisplayServer.GetName() == "headless" || OS.HasFeature("mobile")) return false;
        var size = DisplayServer.WindowGetSize();
        var border = DisplayServer.WindowGetSizeWithDecorations() - size;
        var area = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen()).Size - border;
        return size.X > size.Y && BackendSettingsBridge.WindowHeights([height], area.X, area.Y, size.X, size.Y).Length != 0;
    }

    private static bool ValidNative(string section, string key, Variant value)
    {
        bool Range(long min, long max) => value.VariantType == Variant.Type.Int &&
            value.AsInt64() >= min && value.AsInt64() <= max;
        if (section == "stage") return Range(0, 100) && key is "music" or "ambience" or "effect" or "voice";
        return key switch
        {
            "FrameRateIndex" => Range(0, 5),
            "ResolutionHeight" => Range(360, 4320) && FitsDisplay(value.AsInt32()),
            "QuickButtonWidth" => Range(48, 220),
            "QuickButtonFontSize" => Range(8, 32),
            "MaxVisibleLines" => Range(120, 3000),
            "ContentDragSensitivity" => value.VariantType == Variant.Type.Float && value.AsDouble() is >= .5 and <= 2,
            "ContentPinchZoomEnabled" => value.VariantType == Variant.Type.Bool,
            "ConsoleRenderBackend" => value.VariantType == Variant.Type.String && value.AsString() is "canvas" or "controls",
            "Language" => value.VariantType == Variant.Type.String && value.AsString() is "default" or "zh_cn" or "en_us" or "jp",
            _ => false
        };
    }
}
