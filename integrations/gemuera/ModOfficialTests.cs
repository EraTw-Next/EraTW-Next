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
        return platform + $"; {mount.Ordered.Length} official packages, magic, master isolation and save activation";
    }
}
