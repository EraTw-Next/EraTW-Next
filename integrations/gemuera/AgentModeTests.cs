#nullable enable
using System;
using MinorShift.Emuera.GameData.Variable;

namespace EraTW.Next.GEmuera;

// Entry point for the offline checks in the composed host assembly. No Godot scene or player save.
internal static class AgentModeTests
{
    public static string Run()
    {
        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
        }
        var text = new AgentPolicy(AgentMode.TextOnly);
        var director = new AgentPolicy(AgentMode.Director);
        var developer = new AgentPolicy(AgentMode.Developer, true);
        static AgentReply Parse(AgentPolicy policy, string block) =>
            AgentProtocol.Parse("正文\n<agent>" + block + "</agent>", policy, c =>
                c is AgentCommand.Effect { Id: "vignette_pulse" } || AgentTransaction.Supports(c, true, true));
        const string effect = """{"v":1,"op":"effect","id":"vignette_pulse"}""";
        const string write = """{"v":1,"op":"write","id":"affection","value":18}""";
        Require(Parse(text, """{"v":1,"op":"affection","delta":1}""") is
            { Code: AgentCode.Ready, Command: AgentCommand.Affection { Delta: 1 } }, "bounded reward");
        Require(Parse(text, effect) is { Code: AgentCode.Forbidden, Command: null, Text: "正文" }, "text cannot render");
        Require(Parse(text, """{"v":1,"op":"affection","delta":2}""") is
            { Code: AgentCode.InvalidSchema, Command: null, Text: "正文" }, "reward limit and text fallback");
        Require(Parse(director, effect).Code == AgentCode.Ready, "director effect");
        Require(Parse(director, write).Code == AgentCode.Forbidden, "director cannot write");
        Require(Parse(new(AgentMode.Developer), write).Code == AgentCode.Forbidden, "unconfirmed developer");
        Require(Parse(developer, write).Code == AgentCode.Ready, "confirmed developer");
        Require(Parse(developer.Intersect(text), write).Code == AgentCode.Forbidden, "revoked in flight");
        Require(Parse(developer, """{"v":1,"op":"item","id":"unknown"}""").Code == AgentCode.UnsupportedByHost,
            "no invented item authority");

        const string system = "内置\n完整约束";
        Require(AgentPrompt.Compose(system, "玩家\n自定义", "默认", AgentPlacement.Prefix) == "玩家\n自定义\n" + system, "custom prefix");
        Require(AgentPrompt.Compose(system, "玩家", "默认", AgentPlacement.Suffix) == system + "\n玩家", "custom suffix");
        Require(AgentPrompt.Compose(system, " ", "默认", AgentPlacement.Prefix) == "默认\n" + system, "default prefix");
        Require(AgentPrompt.Compose(system, null, "默认", AgentPlacement.Suffix) == "默认\n" + system, "default stays first with suffix preference");
        Require(AgentPrompt.Compose(system, "", null, AgentPlacement.Suffix) == system, "empty template");

        var flags = new SparseArray<long> { Length = 3 };
        flags[2] = 17;
        var vm = new AgentTransaction();
        long? written = null;
        var failure = vm.Apply(developer, new AgentCommand.Write("affection", 18), flags, 10, () =>
        {
            written = flags[2];
            throw new InvalidOperationException("injected publication failure");
        });
        Require(written == 18 && failure.Code == AgentCode.Failed && flags[2] == 17 && vm.Tripped,
            "native CFLAG storage must change before fault and roll back");
        var retry = vm.Apply(developer, new AgentCommand.Write("affection", 19), flags, 11, () => written = flags[2]);
        Require(retry.Code == AgentCode.Failed && written == 18 && flags[2] == 17, "fuse must stop subsequent writes");

        var patch = new AgentTransaction();
        var first = patch.Apply(developer, new AgentCommand.Patch("dialogue", "0", "第一句"), null, 12, () => { });
        Require(first.Code == AgentCode.Applied && patch.Dialogue == "第一句" && patch.Baseline == 1, "establish patch baseline");
        bool observed = false;
        var rejected = patch.Apply(developer, new AgentCommand.Patch("dialogue", "1", "第二句"), null, 12, () =>
        {
            observed = patch.Dialogue == "第二句" && patch.Baseline == 2;
            throw new InvalidOperationException("injected patch failure");
        });
        Require(observed && rejected.Code == AgentCode.Failed && patch.Tripped &&
            patch.Dialogue == "第一句" && patch.Baseline == 1, "restore previous content and baseline");
        return "AGENT_CHECKS PASS: policy, prompt, CFLAG 17->18->17 + fuse, dialogue revision 1->2->1";
    }

    public static string RunRepair()
    {
        var actor = new RegionPerson("speaker", 1, 7, "甲", true, []);
        var before = new NativeFrame(Guid.NewGuid(), 4, 8, "EnterKey", -1, "WaitInput", [], [],
            false, "", 0, "", DecisionId: "before")
        {
            LoadEpoch = 1, ContentEpoch = 1,
            Region = new("observed", null, null, new(1, 3, "房间", 1, 1), [], [], [], [], [actor], [], null, null),
            InputControl = new(new("player"), "player", 2, null, false)
        };
        var after = before with { Revision = 5, DecisionId = "after" };
        var receipt = new AgentResult(AgentCode.Applied) { Published = (5, "after") };
        using var stop = new System.Threading.CancellationTokenSource();
        bool CanRestore() => AgentRedraw.Confirmed(before, after, receipt, actor, actor, stop.Token);
        if (!CanRestore()) throw new InvalidOperationException("committed self-redraw");
        stop.Cancel();
        if (CanRestore()) throw new InvalidOperationException("cancelled dialogue revived");

        var sent = new AgentCharges();
        if (!sent.TryReserve(before, false) || !sent.Contains(after, false) || sent.TryReserve(after, false) ||
            !sent.TryReserve(before, true) || sent.TryReserve(after, true))
            throw new InvalidOperationException("one charge per channel across a changed fingerprint");

        const string effect = "vignette_pulse";
        var invalid = AgentProtocol.ParseLegacy(
            """{"suggested_actions":"0","overlay":"vignette_pulse","text":"正文"}""", [0], [effect]);
        if (invalid is not { } rejected || rejected.Actions.Length != 0 || rejected.Overlay is not null || rejected.Text != "正文")
            throw new InvalidOperationException("invalid list must also reject an allowed overlay");
        var valid = AgentProtocol.ParseLegacy(
            """{"suggested_actions":[0],"overlay":"vignette_pulse","text":"正文"}""", [0], [effect]);
        if (valid is not { } accepted || accepted.Actions is not [0] || accepted.Overlay != effect || accepted.Text != "正文")
            throw new InvalidOperationException("valid legacy CLI advice");
        return "AGENT_REPAIR PASS: self-redraw/cancel, channel charges, atomic legacy advice";
    }
}
