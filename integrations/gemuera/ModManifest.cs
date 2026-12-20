#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EraTW.Next.GEmuera;

// Schema 1. Only ModMount knows the trusted root; no JSON field conveys trust.
public sealed class ModManifest
{
    internal const string SafeSave = "snake.safe-save";
    public int Schema => 1;
    public bool Official { get; }
    public string Id { get; }
    public string Name { get; }
    public string Version { get; }
    public string Kind { get; }
    public ImmutableSortedDictionary<string, string> Requires { get; }
    public ImmutableArray<string> Conflicts { get; }
    public ImmutableArray<string> LoadAfter { get; }
    public string SaveBinding { get; }
    public ImmutableArray<string> Capabilities { get; }
    public string? Adapter { get; }
    public string? Target { get; }
    public string? ResourcePath { get; }
    public string? TablePath { get; }
    // A community reference can expose an existing option, never own its official slot.
    internal string Slot => Id == SafeSave ? SafeSave : TablePath is not null ? "table:" + Id : Adapter is null ? "background:" + Target : Official ? Adapter : "reference:" + Adapter;

    public static ModManifest Parse(string json, bool official = false)
    {
        if (json is not { Length: > 0 and <= 32768 }) throw new InvalidDataException("Invalid manifest size.");
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
            return new ModManifest(doc.RootElement, official);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new InvalidDataException("Invalid manifest JSON or field type.", e);
        }
    }

    private ModManifest(JsonElement root, bool official)
    {
        Fields(root, "schema", "id", "name", "version", "kind", "requires", "conflicts", "load_after",
            "save_binding", "capabilities", "entry");
        if (root.GetProperty("schema").GetRawText() != "1") throw new InvalidDataException("Expected schema 1.");
        Official = official;
        Id = Identifier(Text(root.GetProperty("id")));
        if (official ? !Registered(Id) && Id != ModMagic.Id && Id != SafeSave && !Preset(Id) : Id.StartsWith("snake.", StringComparison.Ordinal))
            throw new InvalidDataException("Package ID does not match its trusted namespace.");
        Name = Text(root.GetProperty("name"));
        Version = VersionLabel(root.GetProperty("version"));
        Kind = Text(root.GetProperty("kind"));
        SaveBinding = Text(root.GetProperty("save_binding"));
        if (SaveBinding == "required" && Id != ModMagic.Id && !(official && ModPresetRules.Supports(Id)))
            throw new InvalidDataException("规则包须离线编译并用 --rule-profile 与 --approve-rules 明确选择；不可热挂载。");

        // Exact labels, not ranges. An absent load_after peer is not a dependency.
        var requires = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("requires").EnumerateObject())
        {
            string id = Identifier(item.Name);
            if (requires.ContainsKey(id)) throw new InvalidDataException("Duplicate requires ID.");
            requires.Add(id, VersionLabel(item.Value));
        }
        Requires = requires.ToImmutable();
        Conflicts = Ids(root.GetProperty("conflicts"));
        LoadAfter = Ids(root.GetProperty("load_after"));
        Capabilities = Ids(root.GetProperty("capabilities"));
        if (official && !Requires.Keys.Concat(LoadAfter).All(Registered))
            throw new InvalidDataException("Official ordering cannot depend on community packages.");

        var entry = root.GetProperty("entry");
        if (Id == SafeSave)
        {
            Fields(entry, "action");
            if (!official || Kind != "native_module" || SaveBinding != "none" ||
                Capabilities is not ["native.checkpoint"] || Text(entry.GetProperty("action")) != "gallery")
                throw new InvalidDataException("Invalid checkpoint shortcut.");
        }
        else if (Id == ModMagic.Id)
        {
            Fields(entry, "path");
            if (!official || Kind != "native_module" || SaveBinding != "required" ||
                Capabilities is not ["native.magic"] || Text(entry.GetProperty("path")) != "spells.json")
                throw new InvalidDataException("Invalid official magic module.");
            TablePath = "spells.json";
        }
        else if (Kind == "native_adapter" &&
            (SaveBinding == "native" && (Capabilities is ["native.option"] ||
                official && Id == ModMaster.Id && Capabilities is ["native.option", "native.master"]) ||
             official && SaveBinding == "required" && ModPresetRules.Supports(Id) &&
                Capabilities is ["native.option", "native.legacy"]))
        {
            Fields(entry, "adapter");
            Adapter = Text(entry.GetProperty("adapter"));
            if (official ? Adapter != Id || !(Registered(Id) || Preset(Id)) : !Registered(Adapter) || Adapter == ModMaster.Id)
                throw new InvalidDataException("Unknown, mismatched or privileged adapter.");
        }
        else if (!official && Kind == "resource" && SaveBinding == "none" && Capabilities is ["resource.table"])
        {
            Fields(entry, "path");
            TablePath = Text(entry.GetProperty("path"));
            if (!Regex.IsMatch(TablePath, @"\A[a-z][a-z0-9_-]{0,63}\.(?:json|csv)\z") ||
                Regex.IsMatch(TablePath, @"\A(?:manifest|con|prn|aux|nul|com[0-9]|lpt[0-9])\."))
                throw new InvalidDataException("Invalid local table path.");
        }
        else if (!official && Kind == "resource" && SaveBinding == "none" && Capabilities is ["resource.background"])
        {
            Fields(entry, "target", "path");
            Target = Text(entry.GetProperty("target"));
            ResourcePath = Text(entry.GetProperty("path"));
            if (Target is not ("title" or "default")) throw new InvalidDataException("Unknown background target.");
            // Portable relative names only. Mount must still check links, containment and image bytes.
            if (!Regex.IsMatch(ResourcePath, @"\A(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.(?:png|jpg|webp)\z") ||
                Regex.IsMatch(ResourcePath, @"(?:\A|/)(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:/|\.)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("Unsafe background path or unsupported image extension.");
        }
        else throw new InvalidDataException("Unsupported kind, save_binding or capabilities.");
    }

    private static bool Preset(string id) => ModPresetCatalog.All.Any(row => row.Id == id);
    private static bool Registered(string id) => id is "snake.auto-sweep" or "snake.medicine" or
        "snake.magic-233" or "snake.self-pregnancy" or "snake.gensokyo-master";

    private static void Fields(JsonElement obj, params string[] expected)
    {
        var missing = new HashSet<string>(expected, StringComparer.Ordinal);
        foreach (var field in obj.EnumerateObject())
            if (!missing.Remove(field.Name)) throw new InvalidDataException("Unknown or duplicate manifest field.");
        if (missing.Count != 0) throw new InvalidDataException("Missing manifest field: " + missing.First());
    }

    private static string Text(JsonElement value)
    {
        if (value.GetString() is not { Length: > 0 and <= 128 } text || text.Trim() != text ||
            text.Any(c => char.IsControl(c) || c is '<' or '>' or '[' or ']'))
            throw new InvalidDataException("Expected a plain, nonempty manifest string.");
        return text;
    }

    private static string VersionLabel(JsonElement value)
    {
        string text = Text(value);
        return Regex.IsMatch(text, @"\A[0-9][A-Za-z0-9]*(?:[.+_-][A-Za-z0-9]+)*\z") ? text :
            throw new InvalidDataException("Invalid version label.");
    }

    private static string Identifier(string id) => id.Length <= 128 &&
        Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]*(?:\.[a-z0-9][a-z0-9_-]*)+\z") ? id :
        throw new InvalidDataException("Expected a lowercase namespaced ID.");

    private static ImmutableArray<string> Ids(JsonElement array)
    {
        var ids = array.EnumerateArray().Select(item => Identifier(Text(item))).ToImmutableArray();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length) throw new InvalidDataException("Duplicate ID in list.");
        return ids;
    }
}
