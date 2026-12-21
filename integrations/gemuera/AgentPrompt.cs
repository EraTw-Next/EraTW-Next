#nullable enable
namespace EraTW.Next.GEmuera;

internal enum AgentPlacement { Prefix, Suffix }

internal static partial class AgentPrompt
{
    // The caller supplies the complete built-in system and an embedded default.
    // No user messages, transport probes, file reads or recursive placeholder expansion.
    internal static string Compose(string builtInSystem, string? playerAddon, string? defaultAddon,
        AgentPlacement placement)
    {
        if (string.IsNullOrWhiteSpace(playerAddon))
            return string.IsNullOrWhiteSpace(defaultAddon) ? builtInSystem : defaultAddon + "\n" + builtInSystem;
        return placement == AgentPlacement.Prefix
            ? playerAddon + "\n" + builtInSystem : builtInSystem + "\n" + playerAddon;
    }
}
