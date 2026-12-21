#nullable enable
using System;
using System.Collections.Immutable;

namespace EraTW.Next.GEmuera;

internal static class ModPresetTests
{
    internal static void Run()
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        static NativeChoice Pick(string value, string function, string file = "src") =>
            new("选" + value, value) { Source = new NativeSource(file, 1, function) };
        static NativeFrame Wait(string function, params NativeChoice[] choices) =>
            new(Guid.Empty, 1, 3, "IntValue", 0, "WaitInput", [], choices.ToImmutableArray(), false,
                "src", 1, function, DecisionId: "decision")
            {
                InputActor = new NativeInputActor("player"), TrialScrollInput = true, LoadEpoch = 1, ContentEpoch = 1
            };

        const string weather = "GETINFO_DLC_3";
        var forecast = ModNativeAdapter.Project("snake.weather", 0,
            Wait(weather, Pick("0", weather, "other"), Pick("1", weather), Pick("2", weather)),
            "src", null, false, 400, modern: true);
        Require(forecast.Status == "未启用" && forecast.Steps.Length == 2 &&
            forecast.Steps[0].Choice.Value == "1" && forecast.Steps[1].Choice.Value == "2" &&
            forecast.Steps[1].Label.Contains("天气列表"), "modern weather: source or list action");

        var toggle = Wait("IFON", Pick("0", "IFON"));
        var encounter = ModNativeAdapter.Project("snake.encounter", 1, toggle, "src", null, false, 400,
            modern: true, ifOnCaller: "GETINFO_DLC_2");
        Require(encounter.Status == "已启用" && encounter.Steps.Length == 1 &&
            ReferenceEquals(encounter.Steps[0].Choice, toggle.Choices[0]), "encounter lost its native button");

        var wrongCaller = ModNativeAdapter.Project("snake.encounter", 1, toggle, "src", null, false, 400,
            modern: true, ifOnCaller: "GETINFO_DLC_15");
        Require(wrongCaller.Steps.IsEmpty, "shared IFON crossed branches");

        var collision = ModNativeAdapter.Project("snake.recolored-maps", 1,
            Wait("OPTION_DLC", Pick("22", "PT01")), "src", null, false, 400, modern: true);
        Require(collision.Status == "底包不可用" && collision.Steps.IsEmpty, "modern 22 exposed legacy maps");

        var legacy = ModNativeAdapter.Project("snake.expanded-affinities", 1,
            Wait("GETINFO_DLC", Pick("1", "GETINFO_DLC")), "src", 58, false, 400);
        Require(legacy.Status == "底包不可用" && legacy.Steps.IsEmpty, "legacy content exposed modern affinities");

        var children = ModNativeAdapter.Project("snake.child-actors", 1,
            Wait("GETINFO_DLC_71", Pick("1", "GETINFO_DLC_71")), "src", null, false, 400, modern: true);
        Require(children.Steps.IsEmpty && children.Hint.Contains("释放"), "child entities require native confirmation");

        var original = Wait("GETINFO_DLC", Pick("1", "GETINFO_DLC"), Pick("2", "GETINFO_DLC"));
        var oldWeather = ModNativeAdapter.Project("snake.weather", 1, original, "src", 3, false, 400);
        Require(oldWeather.Steps.Length == 2 && ReferenceEquals(oldWeather.Steps[0].Choice, original.Choices[0]),
            "legacy weather lost its original confirmation choice");

        var repair = ModNativeAdapter.Project("snake.umbrella-repair", 2,
            Wait("GETINFO_DLC", Pick("1", "GETINFO_DLC"), Pick("1", "GETINFO_DLC"), Pick("3", "GETINFO_DLC")),
            "src", 38, false, 400);
        Require(repair.Status == "已启用" && repair.Hint.Contains("TSP") && repair.Steps.Length == 1 &&
            repair.Steps[0].Choice.Value == "3" && repair.Steps[0].Label.Contains("作弊"), "legacy umbrella modes or duplicate button");
    }
}
