#nullable enable
namespace EraTW.Next.GEmuera;

// Local, player-private preferences only. Never treat these values as a consent grant:
// Developer always needs an explicit confirmation in the current run.
internal sealed record AgentSettings(
    AgentMode Mode = AgentMode.TextOnly,
    AgentPlacement Placement = AgentPlacement.Suffix,
    string Addon = "");
