#nullable enable
namespace EraTW.Next.GEmuera;

internal enum AgentPlacement { Prefix, Suffix }

internal static class AgentPrompt
{
    internal const string DefaultAddonFile = "agent_default_addon.txt";

    // The caller supplies the complete built-in system and the already loaded fallback.
    // No user messages, transport probes, file reads or recursive placeholder expansion.
    internal static string Compose(string builtInSystem, string? playerAddon, string? defaultAddon,
        AgentPlacement placement)
    {
        string? addon = string.IsNullOrWhiteSpace(playerAddon) ? defaultAddon : playerAddon;
        if (string.IsNullOrWhiteSpace(addon)) return builtInSystem;
        return placement == AgentPlacement.Prefix ? addon + "\n" + builtInSystem : builtInSystem + "\n" + addon;
    }
}
