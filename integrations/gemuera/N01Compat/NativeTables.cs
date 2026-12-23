#nullable enable
using System;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Function;
using Core = EraTW.Next.KojoCore;

namespace MinorShift.Emuera.GameProc;

internal sealed partial class ErbLoader
{
    // Use the registered method instances: they own the engine's single RuntimeDataStore,
    // row id sequence, and implicit RESULT/RESULTS side effects. Never resolve a label.
    internal static bool NativeTableSignature(string wire, ReadOnlySpan<byte> parameters, byte result) =>
        EraTW.Next.GEmuera.CompatDispatch.NativeTableSignature(wire, parameters, result);

    internal static Core.ServiceResult InvokeNativeTable(string wire, ReadOnlySpan<Core.Value> args)
    {
        Core.ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
        string[] parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "dt" || parts[2].Length != args.Length) return denied;
        byte result = EraTW.Next.GEmuera.CompatDispatch.NativeTableShape(parts[1], parts[2]);
        if (result == 0 || !EraTW.Next.GEmuera.NextBridge.IsOwnerThread
            || !FunctionMethodCreator.GetLegacyHandlerMethodList().TryGetValue(parts[1], out var fn)
            || !ReferenceEquals(GlobalStatic.IdentifierDictionary.GetFunctionIdentifier(parts[1])?.Method, fn)
            || fn.ReturnType != (result == 1 ? EraType.Integer : EraType.String)) return denied;
        var terms = new IOperandTerm[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            if (parts[2][i] == 'i' && args[i].Kind == 1) terms[i] = new SingleTerm(args[i].Scalar);
            else if (parts[2][i] == 's' && args[i].Kind == 2 && args[i].Text is string text) terms[i] = new SingleTerm(text);
            else return denied;
        }
        var exm = GlobalStatic.EMediator;
        if (exm == null || fn.CheckArgumentType(parts[1], terms) != null) return denied;
        return new(0, result == 1 ? Core.Value.I64(fn.GetIntValue(exm, terms))
            : Core.Value.String(fn.GetStrValue(exm, terms) ?? ""), "OK");
    }
}
