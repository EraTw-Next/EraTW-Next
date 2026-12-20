#nullable enable
using System;
using System.IO;
using MinorShift.Emuera;

namespace EraTW.Next.GEmuera;

internal enum ModField
{
    Money, Stamina, MaxStamina, Spirit, MaxSpirit, Affection, Day, Time, Weather, MasterEnabled, MasterIndex, Strength,
    LegacyReady, LegacyEndCall, LegacyFollow, LegacySleep, WakeTime
}
internal interface IModNativeBridge
{
    long? Read(ModField field);
    void Write(ModField field, long value);
}

// These are registered fields, never a path or a variable name from JSON, UI or an Agent reply.
internal sealed class ModNativeBridge : IModNativeBridge
{
    private static (string Bank, long[] At) Address(ModField field)
    {
        var vm = GlobalStatic.VEvaluator ?? throw new InvalidOperationException("Missing native VM");
        return field switch
        {
            ModField.Money => ("MONEY", [0]), ModField.Day => ("DAY", [0]), ModField.Time => ("TIME", [0]),
            ModField.Weather => ("TIME", [5]), ModField.Affection => ("CFLAG", [vm.TARGET, 2]),
            ModField.Stamina => ("BASE", [vm.MASTER, 0]), ModField.Spirit => ("BASE", [vm.MASTER, 1]),
            ModField.MaxStamina => ("MAXBASE", [vm.MASTER, 0]), ModField.MaxSpirit => ("MAXBASE", [vm.MASTER, 1]),
            ModField.Strength => ("ABL", [vm.MASTER, 42]),
            _ => throw new InvalidDataException("Unregistered native field")
        };
    }
    public long? Read(ModField field)
    {
        if (!NextBridge.IsOwnerThread || GlobalStatic.VEvaluator is null || !NativeN01CheckpointIdentity.Loaded()) return null;
        if (field == ModField.MasterIndex) return GlobalStatic.VEvaluator.MASTER;
        if (field == ModField.MasterEnabled) return ModNativeAdapter.MasterSwitch();
        if (field == ModField.LegacyReady) return ModNativeAdapter.LegacyReady() ? 1 : 0;
        if (field is ModField.LegacyEndCall or ModField.LegacyFollow or ModField.LegacySleep)
            return ModVmHooks.LegacyLinked(field) ? 1 : 0;
        if (field == ModField.WakeTime) return NativeRegion.ReadValue("TIME", 3) as long?;
        var (bank, at) = Address(field);
        return NativeRegion.ReadValue(bank, at) as long?;
    }
    public void Write(ModField field, long value)
    {
        if (field is ModField.MasterEnabled or ModField.MasterIndex or ModField.Day or ModField.MaxStamina or ModField.MaxSpirit
            or ModField.LegacyReady or ModField.LegacyEndCall or ModField.LegacyFollow or ModField.LegacySleep or ModField.WakeTime || Read(field) is null)
            throw new InvalidOperationException("Read-only or absent native field");
        var (bank, at) = Address(field);
        var token = GlobalStatic.IdentifierDictionary.GetVariableToken(bank, null, false);
        if (token is not { IsInteger: true, IsForbid: false, IsConst: false, IsCalc: false, IsReference: false,
                           IsLocal: false, IsPrivate: false }) throw new InvalidDataException("Invalid native token");
        token.CheckElement(at);
        token.SetValue(value, at);
        if (token.GetIntValue(null, at) != value) throw new InvalidDataException("Native write rejected");
    }
}
