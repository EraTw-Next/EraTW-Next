#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace EraTW.Next.GEmuera;

internal static class ModTableTests
{
    internal static void Run()
    {
        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
        }
        static void Throws(Action action, string name)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException(name);
        }
        static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

        // 1. CSV escaping, BOM, quoted comma/doubled quote, trailing newline, ordinal keys.
        var csv = ModDataTable.Parse(".CSV", [0xEF, 0xBB, 0xBF, .. Utf8("key,name,note\r\nb,\"a,b\",\"say \"\"hi\"\"\"\r\nA,plain,\r\n")]);
        Require(csv.Keys.SequenceEqual(["A", "b"]), "csv keys order");
        Require(csv.Get("b", "name") == "a,b" && csv.Get("b", "note") == "say \"hi\"" &&
            csv.Get("A", "note") == "" && csv.Get("A", "absent") is null && csv.Get("none", "name") is null, "csv escaping");

        // 2. JSON positive: string and Int64 cells, ordinal keys, missing column is null.
        var json = ModDataTable.Parse(".Json", Utf8(
            "{\"b\":{\"n\":\"1\",\"max\":9223372036854775807},\"A\":{\"n\":\"x\"}}"));
        Require(json.Keys.SequenceEqual(["A", "b"]), "json keys order");
        Require(json.Get("b", "n") == "1" && json.Get("b", "max") == "9223372036854775807" &&
            json.Get("A", "n") == "x" && json.Get("A", "max") is null && json.Get("z", "n") is null, "json cells");

        // 3. Duplicate keys (CSV and JSON) are rejected.
        Throws(() => ModDataTable.Parse(".csv", Utf8("key,a\nk,1\nk,2\n")), "csv duplicate key");
        Throws(() => ModDataTable.Parse(".json", Utf8("{\"k\":{\"a\":\"1\"},\"k\":{\"a\":\"2\"}}")), "json duplicate key");

        // 4. Row width mismatch is rejected (short and long).
        Throws(() => ModDataTable.Parse(".csv", Utf8("key,a,b\nk,1\n")), "csv short row");
        Throws(() => ModDataTable.Parse(".csv", Utf8("key,a\nk,1,2\n")), "csv long row");

        // 5. Invalid UTF-8 bytes are rejected.
        Throws(() => ModDataTable.Parse(".csv", [.. Utf8("key,a\nk,"), 0xC3, 0x28]), "invalid utf8");
    }
}
