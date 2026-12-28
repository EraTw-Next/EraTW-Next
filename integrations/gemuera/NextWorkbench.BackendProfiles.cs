#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;
using File = System.IO.File;

public partial class NextWorkbench
{
    // A mounted session discards user:// at exit. If resolution rejected the
    // persistent destination, writing only there cannot count as a saved change.
    private static void RequireBackendDestination(string path)
    {
        if (path == "user://next-backend.cfg" && SessionOnlyPreference(path))
            throw new IOException("挂载偏好目录不可用，本次修改无法持久化。");
    }

    private static void SaveField(string path, string section, string key, Variant value)
    {
        RequireBackendDestination(path);
        UpdateProfile(path, settings => settings.SetValue(section, key, value));
    }

    private static void UpdateProfile(string path, Action<ConfigFile> edit)
    {
        string absolute = ProjectSettings.GlobalizePath(path);
        string? original = PreferenceFile.Read(absolute);
        using var settings = new ConfigFile();
        if (original != null && settings.Parse(original) != Error.Ok) throw new InvalidDataException();
        edit(settings);
        PreferenceFile.Publish(absolute, original, settings.EncodeToText());
    }

    private static bool TryUpdatePlayerProfile(string path, Action<ConfigFile> edit)
    {
        if (SessionOnlyPreference(path)) return false;
        try { UpdateProfile(path, edit); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    // Mounted play creates an isolated user:// each run. Keep just the settings this
    // drawer changed, never a copy of the native profile or a path from its TOML.
    private static void KeepNative(string key, Variant value, string section = "Display")
    {
        string path = PlayerSettingPath("next-backend.cfg");
        RequireBackendDestination(path);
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
                    // Retired display controls must not return through an earlier profile.
                    if (section == "logging" && key == "panel_visible") continue;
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

    private static int[] SupportedWindowHeights()
    {
        if (DisplayServer.GetName() == "headless" || OS.HasFeature("mobile")) return [];
        ResolutionHelper.RefreshResolutions();
        var size = DisplayServer.WindowGetSize();
        var border = DisplayServer.WindowGetSizeWithDecorations() - size;
        var area = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen()).Size - border;
        return BackendSettingsBridge.WindowHeights(ResolutionHelper.resolutions.ToArray(), area.X, area.Y, size.X, size.Y);
    }

    private static bool ValidNative(string section, string key, Variant value)
    {
        bool Range(long min, long max) => value.VariantType == Variant.Type.Int &&
            value.AsInt64() >= min && value.AsInt64() <= max;
        if (section == "stage") return Range(0, 100) && key is "music" or "ambience" or "effect" or "voice";
        return key switch
        {
            "FrameRateIndex" => Range(0, 5),
            "ResolutionHeight" => Range(360, 4320) && SupportedWindowHeights().Contains(value.AsInt32()),
            _ => false
        };
    }
}
