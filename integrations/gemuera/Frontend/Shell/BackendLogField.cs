#nullable enable
using System;
using System.Linq;

namespace EraTW.Next.GEmuera;

/// <summary>Edit one scalar in gEmuera's minimal TOML dialect, retaining expert sections and comments.</summary>
internal static class BackendLogField
{
    // The mounted preferences folder is player-controlled. Restore only fields that
    // have a drawer control and whose value is one of its own exact TOML literals.
    public static bool Accepts(string section, string key, string literal)
    {
        bool toggle = literal is "true" or "false";
        if (section == "logging.categories")
            return toggle && key is "general" or "sprite" or "audio" or "input" or "script" or "ui" or
                "file_system" or "load" or "save" or "config";
        if (section != "logging") return BackendExpertFields.Accepts(section, key, literal);
        return key switch
        {
            "level" or "file_sink_level" => literal is "\"none\"" or "\"error\"" or "\"warn\"" or "\"info\"" or "\"debug\"",
            "diagnostic_ring_capacity" => literal is "256" or "500" or "1000" or "2000" or "4000",
            "max_message_chars" => literal is "512" or "1024" or "2048" or "4096" or "8192",
            "enabled" or "file_sink" or "panel_visible" or "mirror_to_godot" or "performance" or "touch" or
            "input" or "image" or "ui_layout" or "dynamic_map" or "resource" or "load_save" or
            "statement_recognition" or "input_replay" or "diagnostic_package" or "android_storage" => toggle,
            _ => false
        };
    }

    public static string Edit(string text, string section, string key, string literal)
    {
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Split(newline).ToList();
        int insert = -1;
        bool inside = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();
            if (trimmed.StartsWith('['))
                inside = trimmed.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase);
            if (!inside) continue;
            insert = i + 1;
            int separator = line.IndexOf('=');
            if (separator < 0 || !line[..separator].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            int comment = line.IndexOf('#', separator);
            string token = line[(separator + 1)..(comment < 0 ? line.Length : comment)].Trim();
            int start = line.IndexOf(token, separator + 1, StringComparison.Ordinal);
            lines[i] = line[..start] + literal + line[(start + token.Length)..];
            return string.Join(newline, lines);
        }
        if (insert < 0)
        {
            lines.Add($"[{section}]");
            insert = lines.Count;
        }
        lines.Insert(insert, $"{key} = {literal}");
        return string.Join(newline, lines);
    }
}
