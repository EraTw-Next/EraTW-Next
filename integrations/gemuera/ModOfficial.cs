#nullable enable
using System;
using MinorShift.Emuera;
using MinorShift.Emuera.GameProc;

namespace EraTW.Next.GEmuera;

internal static partial class ModHost
{
    [ThreadStatic] private static ModManifest? master;
    static partial void Install(ModHookPipeline pipeline, ModMount mount) =>
        master = RegisterOfficial(pipeline, mount, Environment.GetEnvironmentVariable("ERATW_N01_SHA256"));

    internal static ModManifest? RegisterOfficial(ModHookPipeline pipeline, ModMount mount, string? pack)
    {
        ModManifest? control = null;
        bool bound = pack is { Length: 64 } && pack.AsSpan().IndexOfAnyExcept("0123456789abcdef".AsSpan()) < 0;
        foreach (var mod in mount.Ordered)
        {
            if (!mod.Official) continue;
            if (bound && mod.Capabilities is ["native.option", "native.legacy"] && ModPresetRules.Supports(mod.Id))
            {
                pipeline.Register(mod.Id, mod.Version + ":1:" + pack, true);
                pipeline.State.BindOnUse(mod.Id, state => ModPresetRules.ValidState(mod.Id, state));
                ModPresetRules.Install(pipeline, mod.Id);
            }
            else if (bound && mod.Id == ModMagic.Id && mount.Table(mod) is { } table)
            {
                pipeline.Register(mod.Id, mount.TableBinding(mod) + ":" + pack, true);
                pipeline.State.BindOnUse(mod.Id, values => ModMagic.ValidState(table, values));
                ModMagic.Install(pipeline, table);
            }
            else if (mod.Id == ModMaster.Id && mod.Capabilities is ["native.option", "native.master"])
            {
                pipeline.Register(mod.Id, mod.Version, false);
                ModMaster.Install(pipeline);
                control = mod;
            }
        }
        return control;
    }

    internal static bool AtPlayerMenu() => NextBridge.IsOwnerThread && NativeN01CheckpointIdentity.Loaded() &&
        GlobalStatic.Process?.State is { IsClone: false, functionCount: 0, ContextStackCount: 0,
            SystemState: SystemStateCode.Train_WaitInput or SystemStateCode.Shop_WaitInput } &&
        GlobalStatic.VEvaluator?.MASTER is long index && index >= 0 && GlobalStatic.VariableData?.CharacterList.Count > index;

    internal static bool MasterCurrent(NativeFrame frame) => master != null &&
        ModNativeAdapter.Read(master, frame).Status == "已启用";
}
