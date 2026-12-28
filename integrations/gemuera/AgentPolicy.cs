#nullable enable
using System;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal enum AgentMode { TextOnly, Director, Developer }

// Local snapshots only. Never deserialize a policy or a confirmation from the model.
internal readonly record struct AgentPolicy(AgentMode Mode, bool DeveloperConfirmed = false)
{
    internal AgentMode EffectiveMode => Mode switch
    {
        AgentMode.Director => AgentMode.Director,
        AgentMode.Developer when DeveloperConfirmed => AgentMode.Developer,
        _ => AgentMode.TextOnly
    };

    internal AgentPolicy Intersect(AgentPolicy live)
    {
        var mode = (AgentMode)Math.Min((int)EffectiveMode, (int)live.EffectiveMode);
        return new(mode, mode == AgentMode.Developer);
    }

    // Also gate legacy rendering and plan creation, not just v1 JSON.
    internal bool Allows(AgentMode required) => required switch
    {
        AgentMode.TextOnly => true,
        AgentMode.Director => EffectiveMode is AgentMode.Director or AgentMode.Developer,
        AgentMode.Developer => EffectiveMode == AgentMode.Developer,
        _ => false
    };

    // supports is a read-only lookup against this observation, never an executor.
    // Recheck at dispatch: registered IDs, TARGET, variable bounds, baseline and native choices.
    internal AgentCode Check(AgentCommand command, Func<AgentCommand, bool>? supports = null)
    {
        AgentMode? required = command switch
        {
            AgentCommand.Affection { Delta: -1 or 1 } => AgentMode.TextOnly,
            AgentCommand.Item c when Key(c.Id) => AgentMode.TextOnly,
            AgentCommand.Background c when Key(c.Id) => AgentMode.Director,
            AgentCommand.Portrait c when Key(c.Id) => AgentMode.Director,
            AgentCommand.Bgm c when Key(c.Id) => AgentMode.Director,
            AgentCommand.Effect c when Key(c.Id) => AgentMode.Director,
            AgentCommand.Vector { Sketch: not null } => AgentMode.Director,
            AgentCommand.Candidate { Index: >= 0 } or AgentCommand.Delegate { Index: >= 0 } => AgentMode.Director,
            AgentCommand.Read c when Key(c.Id) => AgentMode.Developer,
            AgentCommand.Write c when Key(c.Id) => AgentMode.Developer,
            AgentCommand.Console c when Key(c.Id) => AgentMode.Developer,
            AgentCommand.Patch c when Key(c.Id) && Key(c.Baseline) && Literal(c.Text) => AgentMode.Developer,
            _ => null
        };
        if (required is null) return AgentCode.InvalidSchema;
        if (!Allows(required.Value)) return AgentCode.Forbidden;
        return supports?.Invoke(command) == true ? AgentCode.Ready : AgentCode.UnsupportedByHost;
    }

    private static bool Key(string value) => value is { Length: > 0 and <= 64 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    // Only inert, single-line session copy. No paths, markup or expression syntax.
    private static bool Literal(string text) => text is { Length: > 0 and <= 120 } &&
        !string.IsNullOrWhiteSpace(text) && text.All(c => char.IsLetterOrDigit(c) ||
            " ，。！？、：；…—「」『』（）,!?-".Contains(c));
}
