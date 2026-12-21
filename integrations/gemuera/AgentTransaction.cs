#nullable enable
using System;
using System.Collections.Generic;
using MinorShift.Emuera.GameData.Variable;

namespace EraTW.Next.GEmuera;

// One owner, one native session. InputRequest.ID survives redraws and is not a decision hash.
internal sealed class AgentTransaction
{
    private readonly HashSet<long> rewarded = [];
    internal bool Tripped { get; private set; }
    private ModPatch content;
    internal ModPatch Snapshot => content;
    internal long Baseline => content.Baseline;
    internal string? Dialogue => content.Dialogue;

    internal void ClearDialogue() => content = default;

    // Local, compiled modules are not Agent commands. They cannot acquire an Agent permit.
    internal static bool ValidModValue(ModRead read, ModField field, long n) => field switch
    {
        ModField.Money => n is >= 0 and <= 1000000000,
        ModField.Stamina => n >= 0 && read.Read(ModField.MaxStamina) is long cap && n <= cap,
        ModField.Spirit => n >= 0 && read.Read(ModField.MaxSpirit) is long cap && n <= cap,
        ModField.Affection => n is >= -1000000 and <= 1000000,
        ModField.Strength => n is >= 0 and <= 100,
        ModField.Weather => n is >= 0 and <= 13,
        ModField.Time => n is >= 0 and < 1440,
        _ => false
    };

    internal static void CommitMod(IModNativeBridge native, Dictionary<ModField,long> writes,
        Action install, Action restore, Action publish)
    {
        var previous = new Stack<(ModField Field, long Value)>();
        try
        {
            foreach (var (field, value) in writes)
            {
                long before = native.Read(field) ?? throw new InvalidOperationException("Unavailable native field");
                previous.Push((field, before));
                native.Write(field, value);
            }
            install();
            publish();
        }
        catch
        {
            restore();
            Exception? rollbackError = null;
            while (previous.TryPop(out var prior))
            {
                try { native.Write(prior.Field, prior.Value); }
                catch (Exception error) { rollbackError ??= error; }
            }
            if (rollbackError is not null) throw new InvalidOperationException("Mod rollback failed", rollbackError);
            throw;
        }
    }

    internal static bool Supports(AgentCommand command, bool affection, bool dialogue) => command switch
    {
        AgentCommand.Affection or AgentCommand.Read { Id: "affection" } or
            AgentCommand.Write { Id: "affection" } => affection,
        AgentCommand.Console { Id: "status" } => true,
        _ when ModPatch.Supports(command) => dialogue,
        _ => false // No verified ordinary-item registry in the native projection.
    };

    // The owner resolves CFLAG and the registered line before entering this boundary.
    // Publication is part of the transaction, never a notification of presumed success.
    internal AgentResult Apply(AgentPolicy policy, AgentCommand command, SparseArray<long>? flags,
        long request, Action publish, long? dialogueBaseline = null)
    {
        if (request < 0) return new(AgentCode.Stale);
        var code = policy.Check(command, c => Supports(c, flags is { Length: > 2 }, true));
        if (code != AgentCode.Ready) return new(code);
        if (command is AgentCommand.Console { Id: "status" })
            return new(AgentCode.Applied, Baseline, Tripped ? "写入已熔断" : Dialogue is null ? "原始对白" : "本句已覆盖");
        if (command is AgentCommand.Read) return new(AgentCode.Applied, flags![2]);
        if (Tripped) return new(AgentCode.Failed, null, "本局写入已熔断");

        bool reward = command is AgentCommand.Affection;
        bool numeric = reward || command is AgentCommand.Write;
        long before = numeric ? flags![2] : 0;
        var original = content;
        var staged = original;
        long after;
        switch (command)
        {
            case AgentCommand.Affection a:
                if (rewarded.Contains(request)) return new(AgentCode.Conflict);
                if (before is < -1000000 or > 1000000) return new(AgentCode.Forbidden);
                after = before + a.Delta;
                break;
            case AgentCommand.Write w:
                // A host safety envelope, not a claim about the game's native maximum.
                if (w.Value is < -1000000 or > 1000000 || before < w.Value - 100 || before > w.Value + 100)
                    return new(AgentCode.Forbidden);
                after = w.Value;
                break;
            case AgentCommand.Patch or AgentCommand.Console { Id: "rollback" }:
                // Console rollback carries no wire baseline. Pin the player's displayed version too.
                if (dialogueBaseline is long expected && expected != original.Baseline)
                    return new(AgentCode.Conflict, original.Baseline);
                var result = original.Stage(policy, command, out staged);
                if (result.Code != AgentCode.Ready) return result;
                after = staged.Baseline;
                break;
            default: return new(AgentCode.UnsupportedByHost);
        }
        if (numeric && (after is < -1000000 or > 1000000)) return new(AgentCode.Forbidden);
        var receipt = new AgentResult(AgentCode.Applied, after);
        try
        {
            if (reward) rewarded.Add(request);
            if (numeric) flags![2] = after;
            else content = staged;
            publish();
            return receipt;
        }
        catch (Exception)
        {
            Tripped = true;
            if (numeric) flags![2] = before;
            if (reward) rewarded.Remove(request);
            content = original;
            return new(AgentCode.Failed, null, "发布失败，已恢复并熔断本局写入");
        }
    }
}
