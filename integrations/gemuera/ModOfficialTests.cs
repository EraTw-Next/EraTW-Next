#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal static class ModOfficialTests
{
    private sealed class Fields : Dictionary<ModField,long>, IModNativeBridge
    {
        public long? Read(ModField field) => TryGetValue(field, out var value) ? value : null;
        public void Write(ModField field, long value) => this[field] = value;
    }
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid official binding accepted");
    }
    public static string Run(string officialRoot)
    {
        var platform = ModPlatformTests.Run(officialRoot);
        var mount = ModContractTests.CheckOfficial(officialRoot);
        var magic = mount.Ordered.Single(mod => mod.Id == ModMagic.Id);
        var table = mount.Table(magic)!;
        ModMagicTests.Run(table);
        ModPresetRuleTests.Run();
        var gallery = File.ReadAllText(Path.Combine(officialRoot, ModManifest.SafeSave, "manifest.json"));
        Reject(() => ModManifest.Parse(gallery));
        Reject(() => ModManifest.Parse(gallery.Replace("gallery", "overwrite", StringComparison.Ordinal), true));
        var actor = new NativeInputActor("player");
        var wait = new NativeFrame(Guid.NewGuid(), 4, 7, "IntValue", 0, "WaitInput", [], [], false,
            "fixture", 1, "SHOW_USERCOM", DecisionId: "menu")
        {
            LoadEpoch = 3, ContentEpoch = 2, TrialScrollInput = true, InputActor = actor,
            InputControl = new(actor, "player", 2, null, false)
        };
        Require(ModPresetRules.CanOpenSave(wait, wait) &&
            !ModPresetRules.CanOpenSave(wait, wait with { LoadEpoch = 4 }) &&
            !ModPresetRules.CanOpenSave(wait, wait with { ContentEpoch = 3 }) &&
            !ModPresetRules.CanOpenSave(wait, wait with { TimeoutMs = 1 }) &&
            !ModPresetRules.CanOpenSave(wait, wait with { InputControl = new(actor, "player", 2, null, true) }),
            "checkpoint shortcut accepted a changed, timed or pending wait");
        var birth = ModNativeAdapter.Project("snake.birth-options", 2, wait, null, null, false, 400, modern: true);
        Require(birth.Status == "分项设置" && birth.Hint.Contains("卵生") && birth.Steps.IsEmpty &&
            ModNativeAdapter.Project("snake.birth-options", 2, wait, null, null, false, 400).Status == "底包不可用",
            "per-character setting became a legacy or global toggle");
        var native = new Fields { [ModField.Strength] = 9, [ModField.Weather] = 13, [ModField.Affection] = 15,
            [ModField.Day] = 7, [ModField.Time] = 1435, [ModField.MasterEnabled] = 0 };
        var pipeline = new ModHookPipeline(native);
        var pack = new string('a', 64);
        var control = ModHost.RegisterOfficial(pipeline, mount, pack);
        Require(control?.Id == ModMaster.Id, "missing official master");
        Reject(() => ModManifest.Parse(File.ReadAllText(Path.Combine(officialRoot, ModMagic.Id, "manifest.json"))));
        Reject(() => ModManifest.Parse(File.ReadAllText(Path.Combine(officialRoot, ModMaster.Id, "manifest.json"))
            .Replace(ModMaster.Id, "example.control", StringComparison.Ordinal)));
        bool Master(string id) => pipeline.Execute(ModMaster.Id, id, () => { });
        var developer = new AgentPolicy(AgentMode.Developer, true);
        Require(developer.Check(new AgentCommand.Write("weather", 2), c => AgentTransaction.Supports(c, true, true))
            == AgentCode.UnsupportedByHost && !Master("weather.down") && native[ModField.Weather] == 13 &&
            !pipeline.Describe().Commands.Any(c => c.Owner == ModMaster.Id), "Developer crossed the player gate");
        native[ModField.MasterEnabled] = 1;
        Require(!Master("weather.up") && !Master("time.up") && Master("weather.down") && Master("time.down") &&
            Master("strength.up") && Master("affection.down") && native[ModField.Weather] == 12 &&
            native[ModField.Time] == 1425 && native[ModField.Day] == 7 && native[ModField.Strength] == 10 &&
            native[ModField.Affection] == 14 && pipeline.Faults == 0, "bounded player controls");
        native[ModField.MasterEnabled] = 0;
        Require(!Master("strength.up") && native[ModField.Strength] == 10 && pipeline.State.Capture() is null,
            "revoked control or unselected module affected a legacy slot");
        Require(pipeline.Execute(ModMagic.Id, "enable", () => { }), "explicit activation");
        var saved = pipeline.State.Capture() ?? throw new InvalidDataException("Missing active binding");
        var wrong = new ModHookPipeline(native);
        ModHost.RegisterOfficial(wrong, mount, new string('b', 64));
        Reject(() => wrong.State.Prepare(saved));
        Reject(() => new ModStateStore().Prepare(saved));
        pipeline.State.Prepare(null)();
        Require(pipeline.State.Read(ModMagic.Id).IsEmpty && pipeline.State.Capture() is null, "legacy retained previous magic");
        pipeline.State.Prepare(saved)();
        Require(ModMagic.ValidState(table, pipeline.State.Read(ModMagic.Id)) && pipeline.State.Read(ModMaster.Id).IsEmpty,
            "bound magic row did not restore independently");
        native[ModField.LegacyReady] = native[ModField.LegacyFollow] = 1;
        Require(pipeline.Execute("snake.always-follow", "enable", static () => { }), "official legacy registration");
        var combined = pipeline.State.Capture() ?? throw new InvalidDataException("Missing paired state");
        pipeline.State.Prepare(null)();
        Require(pipeline.Execute("snake.always-follow", "enable", static () => { }), "isolated rule activation");
        var ruleOnly = pipeline.State.Capture() ?? throw new InvalidDataException("Missing standalone rule");
        Require(pipeline.State.Read(ModMagic.Id).IsEmpty, "wrong-pack test must not depend on magic");
        Reject(() => wrong.State.Prepare(ruleOnly));
        pipeline.State.Prepare(saved)();
        Require(pipeline.State.Read("snake.always-follow").IsEmpty, "unrelated slot kept a prior rule");
        pipeline.State.Prepare(combined)();
        Require(pipeline.State.Read("snake.always-follow")["enabled"] == 1 &&
            ModMagic.ValidState(table, pipeline.State.Read(ModMagic.Id)), "module pair failed to restore");
        return platform + $"; {mount.Ordered.Length} official packages, magic, master isolation, legacy rules and checkpoint gates";
    }
}
