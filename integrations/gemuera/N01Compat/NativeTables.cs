#nullable enable
using System;
using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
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

    // Consume the whole filter, one column/literal comparison at a time. Only
    // grouping and boolean connectives may occur between comparisons.
    private const string DtColumn = @"(?<column>[\p{L}_][\p{L}\p{Nd}_]*|\[[\p{L}\p{Nd}_ ]+\])";
    private static readonly Regex DtComparison = new(
        @"\G\s*(?:NOT\b\s*)?(?<open>\(\s*(?:NOT\b\s*)?)*" + DtColumn +
        @"\s*(?:<>|<=|>=|[<>=])\s*(?:[+-]?[0-9]+(?:\.[0-9]+)?|'(?:[^'\x00\r\n]|'')*')" +
        @"\s*(?<close>\)\s*)*(?:(?<more>AND|OR)\b|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DtOrder = new(@"\A\s*" + DtColumn + @"(?: +(?:ASC|DESC))?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool SafeSelection(DataTable table, string filter, string sort)
    {
        bool RealColumn(Match match)
        {
            if (!match.Success) return false;
            string name = match.Groups["column"].Value;
            if (name[0] == '[') name = name[1..^1];
            else if (name.ToUpperInvariant() is "TRUE" or "FALSE" or "NULL" or "PARENT" or "CHILD") return false;
            return table.Columns[name] is { Expression.Length: 0 };
        }

        int depth = 0;
        for (int at = 0; at < filter.Length;)
        {
            var part = DtComparison.Match(filter, at);
            if (!RealColumn(part)) return false;
            depth += part.Groups["open"].Captures.Count;
            depth -= part.Groups["close"].Captures.Count;
            at += part.Length;
            if (depth < 0 || at == filter.Length && part.Groups["more"].Success) return false;
        }
        if (depth != 0) return false;
        if (sort.Length != 0)
            foreach (string field in sort.Split(','))
                if (!RealColumn(DtOrder.Match(field))) return false;
        return true;
    }

    internal static Core.ServiceResult InvokeNativeTable(string wire, ReadOnlySpan<Core.Value> args)
    {
        Core.ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
        bool idsOnly = wire == "host.dt_ids";
        string[] parts = idsOnly ? ["dt", "DT_SELECT", "sss"] : wire.Split('.');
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
        if (parts[1] == "DT_SELECT")
        {
            if (!RuntimeDataStore.DataTables.TryGetValue(args[0].Text!, out var table))
                return new(0, idsOnly ? Core.Value.String("-1") : Core.Value.I64(-1), "OK");
            string filter = args.Length > 1 ? args[1].Text! : "";
            string sort = args.Length > 2 ? args[2].Text! : "";
            try
            {
                if (!SafeSelection(table, filter, sort)) return denied;
                // Only E's short form owns RESULT. A frame destination gets the
                // complete selection in E's order, never a truncated RESULT copy.
                if (!idsOnly) return new(0, Core.Value.I64(fn.GetIntValue(exm, terms)), "OK");
                DataRow[] rows = sort.Length != 0 ? table.Select(filter, sort)
                    : filter.Length != 0 ? table.Select(filter) : table.Select();
                var ids = new StringBuilder(rows.Length.ToString(CultureInfo.InvariantCulture));
                foreach (DataRow row in rows)
                    ids.Append('|').Append(Convert.ToInt64(row["id"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                return new(0, Core.Value.String(ids.ToString()), "OK");
            }
            catch (Exception error) when (error is DataException or ArgumentException or FormatException or ArithmeticException or InvalidCastException)
            { return new(2, default, "HOST_FAULT"); }
        }
        return new(0, result == 1 ? Core.Value.I64(fn.GetIntValue(exm, terms))
            : Core.Value.String(fn.GetStrValue(exm, terms) ?? ""), "OK");
    }
}
