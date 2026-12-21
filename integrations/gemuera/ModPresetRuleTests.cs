#nullable enable
using System;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal static class ModPresetRuleTests
{
    private sealed class Bridge : IModNativeBridge
    {
        internal long? Protocol = 1;
        internal bool Linked = true;
        public long? Read(ModField field) => field switch
        {
            ModField.LegacyReady => Protocol,
            ModField.LegacyEndCall or ModField.LegacyFollow or ModField.LegacySleep => Linked ? 1 : 0,
            ModField.WakeTime => 15,
            _ => null
        };
        public void Write(ModField field, long value) => throw new InvalidOperationException("Unexpected native write");
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Legacy preset: " + reason);
    }

    internal static void Run()
    {
        const string end = "snake.no-onanism", follow = "snake.always-follow", sleep = "snake.short-sleep";
        var bridge = new Bridge();
        var p = new ModHookPipeline(bridge);
        foreach (string id in new[] { end, follow, sleep })
        {
            Require(ModPresetRules.Supports(id), id);
            p.Register(id, "1", required: true);
            p.State.BindOnUse(id, values => ModPresetRules.ValidState(id, values));
            ModPresetRules.Install(p, id);
        }
        ModSignal Fire(string key, long value = 0, string? caller = null) =>
            p.Dispatch(ModPoint.LegacyRule, ModPhase.Before, key, new(value, caller));
        bool Toggle(string id, string command) => p.Execute(id, command, static () => { });
        long Metric(string id) => p.Describe().Metrics.Single(m => m.Owner == id && m.Id == "enabled").Value;

        // 1. No writes, no save dependency and no effect before activation.
        Require(Metric(end) == 0 && !Fire(ModPresetRules.EndCall).Cancelled &&
            !Fire(ModPresetRules.Countdown, 8).Cancelled && Fire(ModPresetRules.Minimum, 240).Value == 240 &&
            p.State.Capture() == null, "untouched slot");

        // 2. Only the qualified subcall is refused, never the event or a player command.
        Require(Toggle(end, "enable") && Metric(end) == 1 && Fire(ModPresetRules.EndCall).Cancelled &&
            !p.Dispatch(ModPoint.Event, ModPhase.Before, "EVENTEND", new(0)).Cancelled &&
            !p.Dispatch(ModPoint.Command, ModPhase.Before, "COM451", new(451)).Cancelled &&
            Toggle(end, "disable") && !Fire(ModPresetRules.EndCall).Cancelled, "end call");

        // 3. Preserve a positive timer on holiday and ordinary movement; never start one.
        Require(Toggle(follow, "enable") && Fire(ModPresetRules.Holiday, 8).Cancelled &&
            Fire(ModPresetRules.Countdown, 8).Cancelled && !Fire(ModPresetRules.Holiday, 0).Cancelled &&
            !Fire(ModPresetRules.Countdown, 0).Cancelled, "existing follower only");

        // 4. Just before midnight: the native next assignment still performs the wrap.
        Require(Toggle(sleep, "enable") && Fire(ModPresetRules.Minimum, 1439 + 240, "起床時間設定").Value == 1440 &&
            Fire(ModPresetRules.WakeGate, 1).Value == 240 && Fire(ModPresetRules.WakeGate, 0).Value == 0 &&
            Fire(ModPresetRules.Minimum, 1439 + 240, "SHOW_SHOP").Value == 15, "short sleep and chosen alarm");

        // 5. Neither activation nor saved effects may cross into a new or unknown protocol.
        bridge.Protocol = 0;
        Require(p.Describe().Metrics.IsEmpty && p.Describe().Commands.IsEmpty && !Toggle(end, "enable") &&
            !Toggle(follow, "disable") && !Fire(ModPresetRules.Holiday, 8).Cancelled &&
            Fire(ModPresetRules.Minimum, 240).Value == 240, "modern pass-through");
        bridge.Protocol = null;
        Require(!Toggle(sleep, "disable") && Fire(ModPresetRules.WakeGate, 1).Value == 1, "unknown protocol");
        bridge.Protocol = 1;
        bridge.Linked = false;
        Require(p.Describe().Metrics.IsEmpty && !Toggle(end, "enable") &&
            !Fire(ModPresetRules.Countdown, 8).Cancelled, "missing consumer");
        bridge.Linked = true;

        // 6. A bare save clears the state; reloading restores the explicit zero as well.
        var saved = p.State.Capture();
        p.State.Prepare(null)();
        Require(saved != null && p.State.Capture() == null && !Fire(ModPresetRules.Countdown, 8).Cancelled, "bare save");
        p.State.Prepare(saved)();
        Require(p.State.Read(end)["enabled"] == 0 && Fire(ModPresetRules.Countdown, 8).Cancelled &&
            Metric(sleep) == 1 && Toggle(sleep, "disable") && Fire(ModPresetRules.WakeGate, 1).Value == 1, "restore and disable");

        // 7. Invalid persisted state is rejected before replacement.
        try
        {
            p.State.Prepare("[{\"Id\":\"snake.always-follow\",\"Version\":\"1\",\"Values\":{\"enabled\":2}}]"u8.ToArray());
            throw new InvalidOperationException("Accepted invalid preset state");
        }
        catch (InvalidDataException) { Require(Metric(follow) == 1, "rejected save changed state"); }

        // 8. Failed publication rolls back and fuses only that command.
        bool published = false;
        Require(!p.Execute(follow, "disable", () => { published = Metric(follow) == 0; throw new IOException(); }) &&
            published && p.Faults == 1 && !Toggle(follow, "disable") && Fire(ModPresetRules.Holiday, 8).Cancelled &&
            Toggle(end, "enable"), "publication rollback");
    }
}
