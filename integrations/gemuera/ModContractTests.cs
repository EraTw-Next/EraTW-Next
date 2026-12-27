#nullable enable
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

// Offline contracts for the mod surface in the composed host assembly. No Godot scene,
// no player save, no private game reference or asset.
internal static class ModContractTests
{
    public static string RunDeveloper()
    {
        var policy = new AgentPolicy(AgentMode.Developer, true);
        var vm = new AgentTransaction();
        var actor = new NativeInputActor("player");
        var person = new RegionPerson("voice", 1, 42, "说话人", false, []);
        var position = new RegionPosition(1, 2, null, 3, 4);
        var action = new RegionAction("COM300", 7, null, new(position, null, null), null, null,
            "observed", new("source", 1, "COM300", "rev"));
        var frame = new NativeFrame(Guid.NewGuid(), 8, 9, "EnterKey", 0, "WaitInput", ["原句"], [],
            false, "source", 2, "COM300", DecisionId: "wait")
        {
            TrialScrollInput = true, LoadEpoch = 2, ContentEpoch = 3, Kojo = new("observed", 3, 5, null),
            InputActor = actor, InputControl = new(actor, "player", 1, null, false),
            Region = new("observed", null, null, position, [], [], [], [], [person], [], null, action)
        };
        var shown = ModDebug.Capture(frame, person.Id, policy, 1, null);
        if (shown is null || shown.Line.Raw != "原句" || shown.Current != "原句" ||
            shown.Preview(policy, shown.Patch.Replace("新句"), "", out var diff) != AgentCode.Ready ||
            diff.Baseline != 1 || diff.Dialogue != "新句" || shown.Patch.Baseline != 0 || vm.Dialogue is not null)
            throw new InvalidOperationException("COM300 preview must be inert");

        if (ModDebug.Capture(frame with { LoadEpoch = 4 }, person.Id, policy, 1, null) == shown ||
            ModDebug.Capture(frame, person.Id, policy, 2, null) == shown)
            throw new InvalidOperationException("Reload or reapproval retained the preview");

        if (ModDebug.Capture(frame, person.Id, new(AgentMode.Developer), 1, null) is not null ||
            shown.Preview(policy, shown.Patch.Replace("abc123"), "abc123", out _) != AgentCode.Forbidden ||
            shown.Preview(policy, shown.Patch.Replace("<script>"), "", out _) != AgentCode.InvalidSchema)
            throw new InvalidOperationException("Developer, secret or literal gate failed");

        AgentView? view = null;
        void Publish() => view = new(shown.Line, frame.Revision, vm.Snapshot);
        var applied = vm.Apply(policy, shown.Patch.Replace("新句"), null, frame.RequestId, Publish, shown.Patch.Baseline);
        frame = frame with { Revision = frame.Revision + 1 };
        var updated = ModDebug.Capture(frame, person.Id, policy, 1, view);
        if (applied.Code != AgentCode.Applied || updated is not { Current: "新句", Patch.Baseline: 1, Line.Raw: "原句" })
            throw new InvalidOperationException("Published line lost the original or version");

        var rollback = new AgentCommand.Console("rollback");
        if (vm.Apply(policy, rollback, null, frame.RequestId, Publish, shown.Patch.Baseline).Code != AgentCode.Conflict ||
            vm.Apply(policy, rollback, null, frame.RequestId, Publish, updated.Patch.Baseline).Code != AgentCode.Applied ||
            ModDebug.Capture(frame with { Revision = frame.Revision + 1 }, person.Id, policy, 1, view) is not
                { Current: "原句", Patch.Dialogue: null, Patch.Baseline: 2 })
            throw new InvalidOperationException("Rollback ignored the baseline or did not restore the original");
        return "MOD_DEVELOPER PASS: preview, expiry, gates, publication, rollback";
    }

    public static string RunBinding()
    {
        CheckProjection();
        var button = new NativeChoice("选项", "400") { Source = new NativeSource("menu", 1, "SHOW_SHOP") };
        var live = new NativeFrame(Guid.NewGuid(), 2, 9, "IntValue", 0, "Shop_WaitInput", [], [button],
            false, "menu", 1, "SHOW_SHOP", DecisionId: "current") { TrialScrollInput = true };
        var wire = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(live);
        var shown = System.Text.Json.JsonSerializer.Deserialize<NativeFrame>(wire)
            ?? throw new InvalidOperationException("No displayed frame");
        var copy = shown.Choices.Single();
        var bound = ModNativeAdapter.BindDisplayed(shown, live, button);
        if (ReferenceEquals(copy, button) || !ReferenceEquals(bound, copy) ||
            ModNativeAdapter.BindDisplayed(shown with { LoadEpoch = 1 }, live, button) is not null ||
            ModNativeAdapter.BindDisplayed(shown with { Choices = [copy with { Source = new("other", 1, "SHOW_SHOP") }] }, live, button) is not null ||
            ModNativeAdapter.BindDisplayed(shown with { Choices = [copy, copy] }, live, button) is not null)
            throw new InvalidOperationException("Displayed choice identity or stale/ambiguous source guard failed");
        return "MOD_BINDING PASS: journal roundtrip, displayed reference, stale/source/duplicate rejected";
    }

    private static void Require(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
    }

    internal static ModMount CheckOfficial(string officialRoot)
    {
        // Official packages: only the mounted folder is trusted; ids come from the real manifests.
        var mount = new ModMount(officialRoot, null, _ => false);
        Require(mount.Diagnostics.IsEmpty, "official mount emitted diagnostics: " +
            string.Join("; ", mount.Diagnostics.Select(d => d.Id + "/" + d.Code + "/" + d.Detail)));
        string[] officialIds = ["snake.auto-sweep", "snake.gensokyo-master", "snake.magic-233",
            "snake.magic-system", "snake.medicine", ModManifest.SafeSave, "snake.self-pregnancy"];
        var presets = ModPresetCatalog.All;
        Require(presets.Length == 65 && presets.Count(row => row.Legacy != ModPresetCatalog.Control.Absent) == 32,
            "incomplete versioned preset catalog");
        var expected = officialIds.Concat(presets.Select(row => row.Id)).OrderBy(id => id, StringComparer.Ordinal);
        Require(mount.Ordered.Select(mod => mod.Id).SequenceEqual(expected), "official ids or ordinal order changed");
        foreach (var mod in mount.Ordered)
        {
            if (mod.Id == ModManifest.SafeSave)
            {
                Require(mod.Official && mod.Kind == "native_module" && mod.SaveBinding == "none" &&
                    mod.Capabilities is ["native.checkpoint"] && mod.Adapter is null && mod.TablePath is null &&
                    mod.ResourcePath is null && mod.Slot == mod.Id, "unsafe save shortcut");
                continue;
            }
            if (mod.Id == ModMagic.Id)
            {
                Require(mod.Official && mod.Kind == "native_module" && mod.SaveBinding == "required" &&
                    mod.Capabilities is ["native.magic"] && mod.Adapter is null && mod.TablePath == "spells.json" &&
                    mount.Table(mod) is { } table && ModMagic.ValidTable(table), "invalid magic package");
                continue;
            }
            bool legacy = ModPresetRules.Supports(mod.Id);
            Require(mod.Official && mod.Kind == "native_adapter" && mod.SaveBinding == (legacy ? "required" : "native") &&
                (legacy ? mod.Capabilities is ["native.option", "native.legacy"] : mod.Id == ModMaster.Id ? mod.Capabilities is ["native.option", "native.master"] :
                    mod.Capabilities is ["native.option"]) && mod.Adapter == mod.Id && mod.Target is null &&
                mod.ResourcePath is null && mount.ImagePath(mod) is null &&
                mod.Requires.IsEmpty && mod.Conflicts.IsEmpty && mod.LoadAfter.IsEmpty,
                "official native binding is incomplete: " + mod.Id);
        }
        return mount;
    }

    private static NativeFrame CheckProjection()
    {
        ModPresetTests.Run();
        static NativeChoice Pick(string value, string function) =>
            new("选" + value, value) { Source = new NativeSource("src", 1, function) };
        static NativeFrame Wait(string function, params NativeChoice[] choices) =>
            new(Guid.Empty, 1, 3, "IntValue", 0, "WaitInput", [], choices.ToImmutableArray(), false,
                "src", 1, function, DecisionId: "decision")
            {
                InputActor = new NativeInputActor("player"),
                TrialScrollInput = true,
                LoadEpoch = 1,
                ContentEpoch = 1
            };
        static bool GrantsAuthority() => typeof(ModNativeAdapter.Reading).GetProperties()
            .Concat(typeof(ModNativeAdapter.Step).GetProperties())
            .Any(property => property.Name.Contains("Permit", StringComparison.OrdinalIgnoreCase) ||
                property.PropertyType == typeof(NativeAgentPermit));

        // Adapter projection: synthetic frames only. A step is inert and grants no model authority.
        var sweep = ModNativeAdapter.Project("snake.auto-sweep", 2,
            Wait("GETINFO_DLC", Pick("2", "GETINFO_DLC")), "src", 32, false, 400);
        Require(sweep.Status == "已启用" && sweep.Steps.Length == 1 &&
            sweep.Steps[0].Choice.Value == "2" && sweep.Steps[0].Label.Contains("静默") &&
            sweep.Hint.Contains("睡前扫地 · 静默"), "auto-sweep branch 32 did not map 2 to silent");

        var medicine = ModNativeAdapter.Project("snake.medicine", 0,
            Wait("GETINFO_DLC_33", Pick("0", "GETINFO_DLC_33")), "src", null, false, 400, modern: true);
        Require(medicine.Status == "未启用" && medicine.Steps.Length == 1 &&
            medicine.Steps[0].Choice.Value == "0" && medicine.Steps[0].Label.Contains("切换行医"),
            "medicine modern entry did not map 0 to the toggle");

        var magic = ModNativeAdapter.Project("snake.magic-233", 2,
            Wait("GETINFO_DLC_34", Pick("2", "GETINFO_DLC_34"), Pick("4", "GETINFO_DLC_34")),
            "src", null, false, 400, modern: true);
        Require(magic.Status == "已启用" && magic.Hint.Contains("魔法 233 · EX") &&
            magic.Steps.Any(step => step.Choice.Value == "2" && step.Label.Contains("EX")) &&
            magic.Steps.Any(step => step.Choice.Value == "4" && step.Label.Contains("打开魔法设置")),
            "magic modern 2=EX or 4=settings is missing");
        var legacyMagic = ModNativeAdapter.Project("snake.magic-233", 1,
            Wait("GETINFO_DLC", Pick("2", "GETINFO_DLC")), "src", 34, false, 400);
        Require(legacyMagic.Steps.Length == 1 && legacyMagic.Steps[0].Choice.Value == "2" &&
            legacyMagic.Steps[0].Label.Contains("打开魔法设置"),
            "legacy branch 34 did not map 2 to settings");

        var pregnancy = ModNativeAdapter.Project("snake.self-pregnancy", 0,
            Wait("IFON", Pick("0", "IFON"), Pick("1", "IFON")), "src", null, false, 400, modern: true);
        Require(pregnancy.Status == "未启用" && pregnancy.Steps.IsEmpty &&
            pregnancy.Hint.Contains("当前无可核验按钮。请在绘卷中依次选择"), "IFON without a trusted caller offered an action");

        var debugFrame = Wait("IFON", Pick("0", "IFON"));
        var master = ModNativeAdapter.Project("snake.gensokyo-master", 1, debugFrame, "src", null, false, 400,
            modern: true, ifOnCaller: "GETINFO_DLC_4");
        Require(master.Steps.Length == 1 && master.Steps[0].Choice.Value == "0" &&
            master.Steps[0].Label.Contains("确认切换幻想乡之主") &&
            ReferenceEquals(master.Steps[0].Choice, debugFrame.Choices[0]) && !GrantsAuthority(),
            "verified IFON caller lost the confirmation or granted authority");

        return debugFrame;
    }

    public static string Run(string officialRoot)
    {
        static void Throws(Action action, string name)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException(name);
        }
        static bool Has(ModRegistry registry, string id, string code) =>
            registry.Diagnostics.Any(d => d.Id == id && d.Code == code);
        static string NativeJson(string id, string adapter, string saveBinding = "native",
            string requires = "{}", string conflicts = "[]", string loadAfter = "[]") => $$"""
            {"schema":1,"id":"{{id}}","name":"Nova Test Mod","version":"1.0.0","kind":"native_adapter",
             "requires":{{requires}},"conflicts":{{conflicts}},"load_after":{{loadAfter}},
             "save_binding":"{{saveBinding}}","capabilities":["native.option"],"entry":{"adapter":"{{adapter}}"} }
            """;
        static string ResourceJson(string id, string target, string path) => $$"""
            {"schema":1,"id":"{{id}}","name":"Nova Test Mod","version":"1.0.0","kind":"resource",
             "requires":{},"conflicts":[],"load_after":[],"save_binding":"none",
             "capabilities":["resource.background"],"entry":{"target":"{{target}}","path":"{{path}}"} }
            """;
        static ModManifest Community(string id, string adapter, string requires = "{}",
            string conflicts = "[]", string loadAfter = "[]") =>
            ModManifest.Parse(NativeJson(id, adapter, "native", requires, conflicts, loadAfter));
        var mount = CheckOfficial(officialRoot);
        Throws(() => Community("demo.appeal", "snake.weather"), "community claimed official-only preset");
        var weather = mount.Ordered.Single(m => m.Id == "snake.weather");
        var challenge = ModRegistry.Resolve([weather, Community("demo.conflict", "snake.medicine", conflicts: "[\"snake.weather\"]")]);
        Require(challenge.Ordered is [var survivor] && survivor == weather && Has(challenge, "demo.conflict", "conflict"),
            "a community conflict displaced the official weather adapter");
        // Manifest boundaries: self-claimed trust, traversal, required saves and privileged adapters.
        Throws(() => ModManifest.Parse(NativeJson("snake.auto-sweep", "snake.auto-sweep")),
            "community package claimed an official namespace");
        Throws(() => ModManifest.Parse(ResourceJson("mod.escape", "title", "../escape.png")),
            "traversal background path was accepted");
        Throws(() => ModManifest.Parse(NativeJson("mod.required", "snake.medicine", "required")),
            "save_binding=required was accepted");
        Throws(() => ModManifest.Parse(NativeJson("mod.debug", "snake.gensokyo-master")),
            "community package bound the privileged adapter");
        var background = ModManifest.Parse(ResourceJson("mod.background", "title", "bg/title.png"));
        Require(!background.Official && background.Kind == "resource" && background.SaveBinding == "none" &&
            background.Target == "title" && background.ResourcePath == "bg/title.png" &&
            background.Slot == "background:title" && background.Capabilities is ["resource.background"],
            "legal inert background reference");

        // Registry: complete in-memory sets only, never last-writer-wins.
        var missing = ModRegistry.Resolve([
            Community("mod.missing", "snake.medicine", requires: """{"mod.absent":"1.0.0"}""")]);
        Require(missing.Ordered.IsEmpty && Has(missing, "mod.missing", "missing"), "missing dependency was mounted");

        var cycle = ModRegistry.Resolve([
            Community("mod.a", "snake.medicine", requires: """{"mod.b":"1.0.0"}"""),
            Community("mod.b", "snake.auto-sweep", requires: """{"mod.a":"1.0.0"}""")]);
        Require(cycle.Ordered.IsEmpty && Has(cycle, "mod.a", "cycle") && Has(cycle, "mod.b", "cycle"),
            "two-package cycle was not rejected");

        var conflict = ModRegistry.Resolve([
            Community("mod.x", "snake.medicine", conflicts: """["mod.y"]"""),
            Community("mod.y", "snake.auto-sweep")]);
        Require(conflict.Ordered.IsEmpty && Has(conflict, "mod.x", "conflict") && Has(conflict, "mod.y", "conflict"),
            "one-sided conflict did not remove both packages");

        var order = ModRegistry.Resolve([
            Community("mod.a_top", "snake.magic-233", loadAfter: """["mod.mid"]"""),
            Community("mod.mid", "snake.auto-sweep", requires: """{"mod.z_base":"1.0.0"}"""),
            Community("mod.z_base", "snake.medicine")]);
        Require(order.Ordered.Select(mod => mod.Id).SequenceEqual(["mod.z_base", "mod.mid", "mod.a_top"]),
            "topological order is not deterministic");

        var slot = ModRegistry.Resolve([
            ModManifest.Parse(ResourceJson("mod.bg1", "title", "bg/one.png")),
            ModManifest.Parse(ResourceJson("mod.bg2", "title", "bg/two.png"))]);
        Require(slot.Ordered.IsEmpty && Has(slot, "mod.bg1", "slot") && Has(slot, "mod.bg2", "slot"),
            "same background slot accepted two owners");
        var split = ModRegistry.Resolve([
            ModManifest.Parse(ResourceJson("mod.bg3", "default", "bg/three.png")),
            ModManifest.Parse(ResourceJson("mod.bg4", "title", "bg/four.png"))]);
        Require(split.Ordered.Select(mod => mod.Id).SequenceEqual(["mod.bg3", "mod.bg4"]),
            "title and default slots collided");

        var debugFrame = CheckProjection();
        var unprobed = ModNativeAdapter.Read(mount.Ordered.Single(mod => mod.Id == "snake.auto-sweep"), debugFrame);
        Require(unprobed.Status == "状态未验证" && unprobed.Steps.IsEmpty, "unprobed native read was not inert");

        // The only agent path here: a dialogue patch whose publication is transactional and fuses on fault.
        var patch = new AgentTransaction();
        var denied = patch.Apply(new AgentPolicy(AgentMode.Developer),
            new AgentCommand.Patch("dialogue", "0", "第一句"), null, 12, () => { });
        Require(denied.Code == AgentCode.Forbidden && patch.Dialogue is null && patch.Baseline == 0,
            "unconfirmed developer patch was not forbidden");

        var developer = new AgentPolicy(AgentMode.Developer, true);
        bool published = false;
        var applied = patch.Apply(developer, new AgentCommand.Patch("dialogue", "0", "第一句"), null, 12,
            () => published = patch.Dialogue == "第一句");
        Require(applied.Code == AgentCode.Applied && published && patch.Dialogue == "第一句" &&
            patch.Baseline == 1, "confirmed patch did not write before publish");

        bool sawStaged = false;
        var failed = patch.Apply(developer, new AgentCommand.Patch("dialogue", "1", "第二句"), null, 12, () =>
        {
            sawStaged = patch.Baseline == 2 && patch.Dialogue == "第二句";
            throw new InvalidOperationException("injected publication failure");
        });
        Require(sawStaged && failed.Code == AgentCode.Failed && patch.Tripped && patch.Dialogue == "第一句" &&
            patch.Baseline == 1, "failed publication did not restore the baseline");

        var fused = patch.Apply(developer, new AgentCommand.Patch("dialogue", "1", "第三句"), null, 12, () => { });
        Require(fused.Code == AgentCode.Failed && patch.Dialogue == "第一句" && patch.Baseline == 1,
            "the fuse did not stop the next patch");

        return $"MOD_CHECKS PASS: official mount {mount.Ordered.Length}, versioned presets, manifest rejections and background, " +
            "registry missing/cycle/conflict/order/slot, adapter 5 projections + 1 unprobed read, dialogue patch transaction";
    }
}