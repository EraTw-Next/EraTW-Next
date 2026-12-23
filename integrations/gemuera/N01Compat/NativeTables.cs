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
    private static byte TableShape(string name, string types)
    {
        if (types.Length is 0 or > 256) return 0;
        foreach (char c in types) if (c is not ('i' or 's')) return 0;
        bool valid = name switch
        {
            "DT_CREATE" or "DT_EXIST" or "DT_RELEASE" or "DT_CLEAR" or "DT_COLUMN_LENGTH"
                or "DT_COLUMN_NAMES" or "DT_ROW_LENGTH" or "DT_TOXML" => types == "s",
            "DT_NOCASE" or "DT_ROW_REMOVE" => types == "si",
            "DT_COLUMN_ADD" => types is "ss" or "ssi" or "sss" or "ssii" or "sssi",
            "DT_COLUMN_EXIST" or "DT_COLUMN_REMOVE" => types == "ss",
            "DT_ROW_ADD" or "DT_ROW_SET" => RowPairs(types, name == "DT_ROW_SET"),
            "DT_CELL_GET" or "DT_CELL_GETS" or "DT_CELL_ISNULL" => types is "sis" or "sisi",
            "DT_CELL_SET" => types is "sis" or "sisi" or "siss" or "sisii" or "sissi",
            "DT_SELECT" => types is "s" or "ss" or "sss",
            "DT_FROMXML" => types == "sss",
            // DT_CELL_GETF/SETF need a real float. No v1 float or writable array references.
            _ => false
        };
        return !valid ? (byte)0 : name is "DT_CELL_GETS" or "DT_TOXML" ? (byte)2 : (byte)1;

        static bool RowPairs(string types, bool update)
        {
            int start = update ? 2 : 1;
            if (!types.StartsWith(update ? "si" : "s", StringComparison.Ordinal) || (types.Length - start) % 2 != 0)
                return false;
            for (int i = start; i < types.Length; i += 2) if (types[i] != 's') return false;
            return true;
        }
    }

    internal static bool NativeTableSignature(string wire, ReadOnlySpan<byte> parameters, byte result)
    {
        string[] parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "dt" || result == 0 || parts[2].Length != parameters.Length ||
            TableShape(parts[1], parts[2]) != result) return false;
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i] != (parts[2][i] == 'i' ? 1 : 2)) return false;
        return true;
    }

    internal static Core.ServiceResult InvokeNativeTable(string wire, ReadOnlySpan<Core.Value> args)
    {
        Core.ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
        string[] parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "dt" || parts[2].Length != args.Length) return denied;
        byte result = TableShape(parts[1], parts[2]);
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
