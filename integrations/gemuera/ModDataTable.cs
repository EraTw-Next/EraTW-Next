#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

internal sealed class ModDataTable
{
    private const int MaxRows = 4096;
    private const int MaxColumns = 64;
    private const int MaxLength = 1024;
    private const int MaxBytes = 262144;

    private readonly Dictionary<string, Dictionary<string, string>> rows;
    private readonly ImmutableArray<string> keys;

    internal IEnumerable<string> Keys => keys;

    private ModDataTable(Dictionary<string, Dictionary<string, string>> rows)
    {
        this.rows = rows;
        var ordered = new List<string>(rows.Keys);
        ordered.Sort(StringComparer.Ordinal);
        keys = ImmutableArray.CreateRange(ordered);
    }

    internal static ModDataTable Parse(string extension, byte[] bytes)
    {
        try
        {
            if (extension is null || bytes is null) throw new InvalidDataException("缺少表格输入。");
            string? kind = extension.ToLowerInvariant() switch
            {
                ".csv" => "csv",
                ".json" => "json",
                _ => null
            };
            if (kind is null) throw new InvalidDataException("仅支持 .csv 或 .json 表格。");
            if (bytes.Length is < 1 or > MaxBytes) throw new InvalidDataException("表格大小须为 1–262144 字节。");
            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            if (offset >= bytes.Length) throw new InvalidDataException("表格内容为空。");
            string text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            if (text.Length == 0) throw new InvalidDataException("表格内容为空。");
            return kind == "csv" ? ParseCsv(text) : ParseJson(text);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception e) when (e is DecoderFallbackException or JsonException or ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidDataException("表格不是有效的 UTF-8 或格式非法。", e);
        }
    }

    internal string? Get(string key, string column)
    {
        if (key is null || column is null) return null;
        if (!rows.TryGetValue(key, out var row)) return null;
        return row.TryGetValue(column, out var value) ? value : null;
    }

    private static void ValidateName(string value, string what)
    {
        if (value.Length is < 1 or > MaxLength) throw new InvalidDataException($"{what} 长度越界。");
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])) throw new InvalidDataException($"{what} 首尾含空白。");
        foreach (char ch in value)
            if (char.IsControl(ch)) throw new InvalidDataException($"{what} 含控制字符。");
    }

    private static List<string> ParseCsvRecord(string text, ref int pos)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        while (true)
        {
            field.Clear();
            if (pos < text.Length && text[pos] == '"')
            {
                pos++;
                bool closed = false;
                while (pos < text.Length)
                {
                    char ch = text[pos++];
                    if (ch == '"')
                    {
                        if (pos < text.Length && text[pos] == '"')
                        {
                            field.Append('"');
                            pos++;
                            if (field.Length > MaxLength) throw new InvalidDataException("单元格值超长。");
                            continue;
                        }
                        closed = true;
                        break;
                    }
                    if (ch is '\r' or '\n') throw new InvalidDataException("带引号字段不得跨行。");
                    field.Append(ch);
                    if (field.Length > MaxLength) throw new InvalidDataException("单元格值超长。");
                }
                if (!closed) throw new InvalidDataException("引号未闭合。");
                if (pos < text.Length && text[pos] is not (',' or '\r' or '\n'))
                    throw new InvalidDataException("引号闭合后存在多余字符。");
            }
            else
            {
                while (pos < text.Length && text[pos] is not (',' or '\r' or '\n'))
                {
                    if (text[pos] == '"') throw new InvalidDataException("未加引号的字段内含引号。");
                    field.Append(text[pos++]);
                    if (field.Length > MaxLength) throw new InvalidDataException("单元格值超长。");
                }
            }
            if (field.Length > MaxLength) throw new InvalidDataException("单元格值超长。");
            fields.Add(field.ToString());
            if (fields.Count > MaxColumns) throw new InvalidDataException("列数越界。");
            if (pos >= text.Length) return fields;
            char end = text[pos];
            if (end == ',')
            {
                pos++;
                continue;
            }
            if (end == '\r')
            {
                if (pos + 1 >= text.Length || text[pos + 1] != '\n') throw new InvalidDataException("孤立回车。");
                pos += 2;
            }
            else
            {
                pos++;
            }
            return fields;
        }
    }

    private static ModDataTable ParseCsv(string text)
    {
        List<string>? header = null;
        var rows = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        int pos = 0;
        while (pos < text.Length)
        {
            var fields = ParseCsvRecord(text, ref pos);
            if (header is null)
            {
                if (fields[0] != "key") throw new InvalidDataException("CSV 首列头须为 key。");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int c = 1; c < fields.Count; c++)
                {
                    ValidateName(fields[c], "列名");
                    if (!seen.Add(fields[c])) throw new InvalidDataException("CSV 列名重复。");
                }
                header = fields;
                continue;
            }
            if (fields.Count != header.Count) throw new InvalidDataException("CSV 行宽度与表头不一致。");
            if (rows.Count >= MaxRows) throw new InvalidDataException("行数越界。");
            string key = fields[0];
            ValidateName(key, "行键");
            if (rows.ContainsKey(key)) throw new InvalidDataException("CSV 行键重复。");
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int c = 1; c < header.Count; c++)
            {
                if (fields[c].Length > MaxLength) throw new InvalidDataException("单元格值超长。");
                row.Add(header[c], fields[c]);
            }
            rows.Add(key, row);
        }
        if (header is null) throw new InvalidDataException("CSV 为空。");
        return new ModDataTable(rows);
    }

    private static ModDataTable ParseJson(string text)
    {
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("JSON 顶层须为对象。");
        var rows = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var columns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rowProp in root.EnumerateObject())
        {
            string key = rowProp.Name;
            ValidateName(key, "行键");
            if (rows.ContainsKey(key)) throw new InvalidDataException("JSON 行键重复。");
            if (rows.Count >= MaxRows) throw new InvalidDataException("行数越界。");
            if (rowProp.Value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("每一行须为对象。");
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var cell in rowProp.Value.EnumerateObject())
            {
                ValidateName(cell.Name, "列名");
                if (row.ContainsKey(cell.Name)) throw new InvalidDataException("JSON 列名重复。");
                if (!columns.Contains(cell.Name))
                {
                    if (columns.Count >= MaxColumns) throw new InvalidDataException("列数越界。");
                    columns.Add(cell.Name);
                }
                if (row.Count >= MaxColumns) throw new InvalidDataException("列数越界。");
                string value = cell.Value.ValueKind switch
                {
                    JsonValueKind.String => cell.Value.GetString()!,
                    JsonValueKind.Number when cell.Value.TryGetInt64(out long number) =>
                        number.ToString(CultureInfo.InvariantCulture),
                    _ => throw new InvalidDataException("单元格只接受字符串或 Int64。")
                };
                if (value.Length > MaxLength) throw new InvalidDataException("单元格值超长。");
                row.Add(cell.Name, value);
            }
            if (row.Count == 0) throw new InvalidDataException("空行对象。");
            rows.Add(key, row);
        }
        if (rows.Count == 0) throw new InvalidDataException("JSON 为空对象。");
        return new ModDataTable(rows);
    }
}
