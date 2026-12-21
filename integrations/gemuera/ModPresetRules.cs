#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

// Per-save opt-ins only. Never mirror a native DLC variable into this namespace.
internal static class ModPresetRules
{
    private const string End = "snake.no-onanism", Follow = "snake.always-follow", Sleep = "snake.short-sleep";
    internal const string EndCall = "EVENTEND:ONANISM", Holiday = "休日移動処理", Countdown = "同行処理";
    internal const string Minimum = "最低睡眠時間設定", WakeGate = "起床時間設定:睡眠時間予測";
    private const int OriginalMinimum = 240, ShortMinimum = 1;

    // This only admits the gallery. The host still owns slot selection, overwrite and VM acceptance.
    internal static bool CanOpenSave(NativeFrame? shown, NativeFrame? live) =>
        shown is { TimeoutMs: <= 0, AtBuiltInTitle: false, TrialScrollInput: true, InputActor.Kind: "player" } &&
        live is { TimeoutMs: <= 0, AtBuiltInTitle: false, TrialScrollInput: true, InputActor.Kind: "player",
            InputControl: { Owner: "player", Pending: false, Permit: null }, DecisionId.Length: > 0 } &&
        live.FunctionName != "SYSTEM_TITLE" && shown.SameInput(live);

    internal static bool Supports(string id) => id is End or Follow or Sleep;

    // An absent slot is handled by BindOnUse. A persisted zero is an explicit disable.
    internal static bool ValidState(string id, IReadOnlyDictionary<string,long> values) =>
        Supports(id) && values is { Count: 1 } && values.TryGetValue("enabled", out long enabled) && enabled is 0 or 1;

    internal static void Install(ModHookPipeline pipeline, string id)
    {
        var (probe, label) = id switch
        {
            End => (ModField.LegacyEndCall, "禁止日末自动自慰"),
            Follow => (ModField.LegacyFollow, "持续同行"),
            Sleep => (ModField.LegacySleep, "自机最低睡眠一分钟"),
            _ => throw new ArgumentException("Unsupported legacy rule", nameof(id))
        };
        bool Ready(ModRead c) => c.Read(ModField.LegacyReady) == 1 && c.Read(probe) == 1;
        pipeline.Metric(id, "enabled", label, c => Ready(c) ? c.Get("enabled") : null);
        void Toggle(string key, string caption, long next) => pipeline.CommandFor(id, key, caption + label,
            c => c.Get("enabled") == 1 - next && Ready(c), c =>
            {
                // Execute rechecks the predicate on the VM thread immediately before staging.
                c.Set("enabled", next);
                return true;
            });
        Toggle("enable", "启用·", 1);
        Toggle("disable", "关闭·", 0);

        pipeline.On(id, ModPoint.LegacyRule, ModPhase.Before, 0, c =>
        {
            if (c.Get("enabled") != 1) return;
            switch (id, c.Key)
            {
                case (End, EndCall):
                case (Follow, Holiday or Countdown) when c.Value > 0:
                    if (Ready(c)) c.Cancel();
                    break;
                case (Sleep, Minimum) when Ready(c):
                    // Only the first assignment, before the original wrap/clamp. SHOW_SHOP
                    // also calls this for a valid short night; preserve the chosen alarm.
                    if (c.Value < OriginalMinimum - 1440 || c.Value >= OriginalMinimum + 1440) return;
                    long bedtime = c.Value - OriginalMinimum;
                    if (c.Text == "SHOW_SHOP")
                    {
                        if (c.Read(ModField.WakeTime) is not long alarm || alarm is < 0 or >= 1440) return;
                        if (alarm != bedtime) { c.Value = alarm; return; }
                    }
                    c.Value = bedtime + ShortMinimum;
                    break;
                case (Sleep, WakeGate) when c.Value is >= ShortMinimum and < OriginalMinimum && Ready(c):
                    // These two IF operands compare against 240. Never inflate the duration
                    // displayed to the player or consumed by recovery, and never admit zero.
                    c.Value = OriginalMinimum;
                    break;
            }
        });
    }
}
