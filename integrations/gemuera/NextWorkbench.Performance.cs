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
    private readonly string? _w3Data = System.Environment.GetEnvironmentVariable("ERATW_W3_DATA");
    private bool _w3Started;
    private object? _w3Replay;

    private void ObserveW3Frame(double elapsedMs, bool worked)
    {
        if (!_w3MeasurementEnabled) return;
        if (worked)
        {
            if (_w3ProjectionSamples.Count == W3SampleLimit) ++_w3DroppedSamples;
            else _w3ProjectionSamples.Add(elapsedMs);
        }
        // Only the isolated controller knows when the *same* workload will be
        // repeated. No automatic warm-up, and no inference from a cache hit.
        if (_w3Data == null || _w3Replay != null) return;
        if (!_w3Started && System.IO.File.Exists(System.IO.Path.Combine(_w3Data, "steady.begin")))
        {
            RouteCounters.BeginSteady();
            _w3Started = true;
            GD.Print("W3:steady-started");
        }
        if (_w3Started && System.IO.File.Exists(System.IO.Path.Combine(_w3Data, "steady.end")))
        {
            var p = RegexRuntime.Cache.Snapshot();
            _w3Replay = RouteCounters.EndSteady(p.ConstantFirstUses, p.ConstantEvictionReentries,
                p.HistoryEvictions, p.DynamicRequests, p.DynamicChanges, _w3DroppedSamples);
            GD.Print("W3:steady-ended");
        }
    }

    private void PrintW3Measurement()
    {
        if (!_w3MeasurementEnabled) return;
        var p = RegexRuntime.Cache.Snapshot();
        var output = new Dictionary<string, object?>
        {
            ["schema"] = "w3-host-observation-v1",
            ["status"] = "MEASURE_INVALID",
            ["projection_samples_ms"] = _w3ProjectionSamples,
            ["projection_samples_dropped"] = _w3DroppedSamples,
            ["lifetime_patterns"] = p,
        };
        if (_w3Replay != null && _w3ProjectionSamples.Count > 0 && _w3DroppedSamples == 0)
            foreach (var field in JsonSerializer.SerializeToElement(_w3Replay).EnumerateObject())
                output[field.Name] = field.Value;
        else if (_w3Started && _w3Replay == null)
            RouteCounters.EndSteady(p.ConstantFirstUses, p.ConstantEvictionReentries,
                p.HistoryEvictions, p.DynamicRequests, p.DynamicChanges, _w3DroppedSamples);
        GD.Print(JsonSerializer.Serialize(output));
    }
}
