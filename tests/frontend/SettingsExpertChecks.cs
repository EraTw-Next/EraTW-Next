using EraTW.Next.GEmuera;
using static Program;

internal static class SettingsExpertChecks
{
    public static void Run()
    {
        Check(BackendLogField.Accepts("logging.rate_limit", "default_per_second", "120") &&
            BackendLogField.Accepts("logging.rate_limit", "record_dropped_count", "true") &&
            BackendLogField.Accepts("debug.performance_sampling", "sample_interval_ms", "500") &&
            BackendLogField.Accepts("debug.performance_sampling", "include_memory", "false") &&
            BackendLogField.Accepts("debug.ui_layout", "mismatch_threshold_px", "4") &&
            BackendLogField.Accepts("debug.dynamic_map", "max_lines", "8") &&
            BackendLogField.Accepts("debug.input_replay", "max_events", "120"),
            "Editable expert diagnostics do not round-trip");
        foreach (var (section, key, value) in new[]
        {
            ("logging.rate_limit", "default_per_second", "0"),
            ("logging.rate_limit", "record_dropped_count", "true\nfile_sink=true"),
            ("debug.performance_sampling", "sample_interval_ms", "499"),
            ("debug.performance_sampling", "include_input", "true"),
            ("debug.input_replay", "enabled", "true"),
            ("debug.input_replay", "capture_keyboard", "true"),
            ("debug.input_replay", "max_events", "2147483647"),
            ("debug.dynamic_map", "max_lines", "08"),
            ("logging.redaction", "enabled", "false"),
            ("diagnostic_retention", "max_packages", "1"),
            ("logging.rate_limit]", "default_per_frame", "64"),
        })
            Check(!BackendLogField.Accepts(section, key, value), "Unsafe expert preference " + key);

        bool logging = false;
        var bridge = new BackendSettingsBridge();
        bridge.Switch(4, "Log", "Logging", "Log", "", () => logging, v => logging = v, true, reset: false);
        Check(bridge.Reset(4) && !logging, "Reset could activate dormant capture settings");
        Check(bridge.Change(bridge.Items[0], 1) && logging, "Explicit logging action blocked");
    }
}
