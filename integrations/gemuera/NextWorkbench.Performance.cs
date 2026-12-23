#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private const int W3SampleLimit = 16384;
    private readonly List<double> _w3ProjectionSamples = [];
    private long _w3DroppedSamples;
    private readonly bool _w3MeasurementEnabled =
        System.Environment.GetEnvironmentVariable("ERATW_W3_MEASURE") == "1";

    private void ObserveW3Frame(double elapsedMs, bool worked)
    {
        if (!_w3MeasurementEnabled || !worked) return;
        if (_w3ProjectionSamples.Count == W3SampleLimit) ++_w3DroppedSamples;
        else _w3ProjectionSamples.Add(elapsedMs);
    }

    private void PrintW3Measurement()
    {
        if (!_w3MeasurementEnabled) return;
        var patterns = RegexRuntime.Cache.Snapshot();
        var routes = RouteCounters.Snapshot();
        var output = new Dictionary<string, object?>
        {
            ["schema"] = "w3-host-observation-v1",
            ["status"] = _w3DroppedSamples > 0 || patterns.HistoryEvictions > 0 ? "MEASURE_INVALID" : "UNVERIFIED",
            ["counter_scope"] = "process-lifetime-including-first-use",
            ["projection_samples_ms"] = _w3ProjectionSamples.ToArray(),
            ["projection_samples_dropped"] = _w3DroppedSamples,
            ["constant_requests"] = patterns.ConstantRequests,
            ["constant_hits"] = patterns.ConstantHits,
            ["constant_regex_constructions"] = patterns.ConstantRegexConstructions,
            ["constant_first_uses"] = patterns.ConstantFirstUses,
            ["constant_eviction_reentries"] = patterns.ConstantEvictionReentries,
            ["pattern_history_evictions"] = patterns.HistoryEvictions,
            ["dynamic_requests"] = patterns.DynamicRequests,
            ["dynamic_hits"] = patterns.DynamicHits,
            ["dynamic_regex_constructions"] = patterns.DynamicRegexConstructions,
            ["route_hits"] = routes.RouteHits,
            ["route_misses"] = routes.RouteMisses,
            ["probePoints"] = new List<string>(patterns.ProbePoints),
            ["unexpectedStacks"] = routes.UnexpectedStacks,
            ["allocation_metrics"] = "UNVERIFIED",
            ["allocation_probe_coverage"] = "UNVERIFIED",
            ["route_temp_dictionary_allocations"] = "UNVERIFIED",
            ["route_temp_array_allocations"] = "UNVERIFIED",
            ["route_concat_key_allocations"] = "UNVERIFIED",
            ["route_temp_dictionary_bytes"] = "UNVERIFIED",
            ["route_temp_array_bytes"] = "UNVERIFIED",
            ["route_concat_key_bytes"] = "UNVERIFIED",
            ["steady_state"] = "UNVERIFIED",
            ["workloadMatched"] = "UNVERIFIED",
            ["cold_start"] = "UNVERIFIED",
            ["resident_memory"] = "UNVERIFIED",
        };
        ((List<string>)output["probePoints"]!).AddRange(routes.ProbePoints);
        GD.Print(JsonSerializer.Serialize(output));
    }
}
