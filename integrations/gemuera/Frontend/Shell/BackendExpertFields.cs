#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EraTW.Next.GEmuera;

// Keep the user profile whitelist and the visible presets in sync. None of these
// settings starts a recorder, changes a path or triggers a cleanup/export.
internal static class BackendExpertFields
{
    internal const string Rate = "logging.rate_limit", Sample = "debug.performance_sampling",
        Layout = "debug.ui_layout", Map = "debug.dynamic_map", Replay = "debug.input_replay";

    public static readonly string[] ProfileSections = ["logging", "logging.categories", Rate, Sample, Layout, Map, Replay];

    // Use values that survive the host's quick-debug expansion and bounds checks.
    private static readonly Dictionary<(string, string), int[]> Presets = new()
    {
        [(Rate, "default_per_second")] = [30, 60, 120, 180, 240],
        [(Rate, "default_per_frame")] = [4, 8, 16, 32, 64],
        [(Rate, "per_event_per_second")] = [1, 3, 5, 10, 15, 20, 30],
        [(Layout, "mismatch_threshold_px")] = [1, 2, 4, 8, 16, 32],
        [(Map, "max_lines")] = [4, 6, 8, 12],
        [(Map, "context_window_ms")] = [1000, 2000, 3000, 5000],
        [(Replay, "max_events")] = [16, 32, 64, 120, 180, 240],
        [(Sample, "sample_interval_ms")] = [500, 1000, 2000, 5000, 10000]
    };

    public static int[] Options(string section, string key) => Presets[(section, key)];

    public static bool Accepts(string section, string key, string literal)
    {
        if (Presets.TryGetValue((section, key), out var values))
            return values.Any(v => v.ToString(CultureInfo.InvariantCulture) == literal);
        if (literal is not ("true" or "false")) return false;
        return section switch
        {
            Rate => key == "record_dropped_count",
            Sample => key is "include_fps" or "include_frame_ms" or "include_ui_queue" or "include_texture_queue"
                or "include_ring_buffer" or "include_dropped_count" or "include_memory",
            _ => false
        };
    }
}
