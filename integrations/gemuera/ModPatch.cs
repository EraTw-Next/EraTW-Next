#nullable enable
using System.Globalization;

namespace EraTW.Next.GEmuera;

// One registered, inert line in the current VM branch. The default snapshot is the original line.
// Staging never publishes or grants authority; AgentTransaction owns commit, restore and the fuse.
internal readonly struct ModPatch
{
    internal long Baseline { get; }
    internal string? Dialogue { get; }

    private ModPatch(long baseline, string? dialogue)
    {
        Baseline = baseline;
        Dialogue = dialogue;
    }

    internal AgentCommand.Patch Replace(string text) =>
        new("dialogue", Baseline.ToString(CultureInfo.InvariantCulture), text);

    internal static bool Reveals(string text, string secret) =>
        secret.Length > 0 && text.Contains(secret, System.StringComparison.Ordinal);

    internal static bool Supports(AgentCommand command) => command is
        AgentCommand.Patch { Id: "dialogue" } or AgentCommand.Console { Id: "rollback" };

    internal AgentResult Stage(AgentPolicy policy, AgentCommand command, out ModPatch next)
    {
        next = this;
        // Only the owner's intersected policy can authorize this slot. Reuse its literal grammar.
        var code = policy.Check(command, Supports);
        if (code != AgentCode.Ready) return new(code);
        if (Baseline == long.MaxValue) return new(AgentCode.Conflict);
        if (command is AgentCommand.Patch patch)
        {
            if (patch.Baseline != Baseline.ToString(CultureInfo.InvariantCulture))
                return new(AgentCode.Conflict, Baseline);
            next = new(Baseline + 1, patch.Text);
        }
        else
        {
            if (Dialogue is null) return new(AgentCode.Conflict, Baseline);
            next = new(Baseline + 1, null); // Explicit rollback advances the version to prevent ABA.
        }
        return new(AgentCode.Ready, next.Baseline);
    }
}
