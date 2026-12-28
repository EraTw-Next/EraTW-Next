#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

internal enum AgentCode
{
    NoCommand, InvalidSchema, Forbidden, UnsupportedByHost, Ready, PendingConfirmation,
    Applied, Stale, Conflict, Cancelled, Failed
}

// Ready is a proposal, not an execution receipt. Detail is for sanitized local diagnostics.
internal sealed record AgentResult(AgentCode Code, long? Value = null, string? Detail = null)
{
    // Assigned only by the owner after commit. Never a command, input permit or parser field.
    internal (long Revision, string Decision)? Published { get; init; }
}
internal sealed record AgentReply(string Text, AgentCommand? Command, AgentCode Code);

internal abstract record AgentCommand
{
    private AgentCommand() { }

    // Fixed recipient/field (current TARGET, CFLAG:2) and fixed item quantity (one).
    internal sealed record Affection(int Delta) : AgentCommand;
    internal sealed record Item(string Id) : AgentCommand;
    internal sealed record Background(string Id) : AgentCommand;
    internal sealed record Portrait(string Id) : AgentCommand;
    internal sealed record Bgm(string Id) : AgentCommand;
    internal sealed record Effect(string Id) : AgentCommand;
    internal sealed record Vector(VectorSketch Sketch) : AgentCommand;
    // Original observed indices only. Delegate proposes a step; it never grants a permit.
    internal sealed record Candidate(int Index) : AgentCommand;
    internal sealed record Delegate(int Index) : AgentCommand;
    internal sealed record Read(string Id) : AgentCommand;
    internal sealed record Write(string Id, long Value) : AgentCommand;
    internal sealed record Console(string Id) : AgentCommand;
    internal sealed record Patch(string Id, string Baseline, string Text) : AgentCommand;
}

internal static class AgentProtocol
{
    private const string Open = "<agent>", Close = "</agent>";

    // v1: nonempty prose, optionally followed by LF + <agent>{one command}</agent>.
    // Do not mine the prose for JSON or fall through to a legacy parser on error.
    internal static AgentReply Parse(string? reply, AgentPolicy policy, Func<AgentCommand, bool>? supports = null)
    {
        string raw = (reply ?? "").TrimEnd();
        int start = raw.IndexOf("<agent", StringComparison.OrdinalIgnoreCase);
        int end = raw.IndexOf("</agent", StringComparison.OrdinalIgnoreCase);
        if (start < 0 && end < 0)
        {
            // An output limit may split the opening marker itself. Only drop
            // a stand-alone truncated suffix, never search ordinary prose for JSON.
            int line = raw.LastIndexOf('\n');
            if (line > 0 && raw.Length > line + 1 &&
                Open.AsSpan().StartsWith(raw.AsSpan(line + 1), StringComparison.OrdinalIgnoreCase))
                return new(raw[..line].TrimEnd(), null, AgentCode.InvalidSchema);
            return new(raw, null, AgentCode.NoCommand);
        }
        int cut = start < 0 ? end : end < 0 ? start : Math.Min(start, end);
        string text = raw[..cut].TrimEnd();
        if (text.Length == 0 || start < 1 || raw[start - 1] != '\n' ||
            !raw.AsSpan(start).StartsWith(Open, StringComparison.Ordinal) ||
            !raw.EndsWith(Close, StringComparison.Ordinal) || end != raw.Length - Close.Length ||
            end <= start + Open.Length || end - start > 8192 ||
            raw.IndexOf("<agent", start + Open.Length, StringComparison.OrdinalIgnoreCase) >= 0)
            return new(text, null, AgentCode.InvalidSchema);

        AgentCommand? command;
        try
        {
            using var doc = JsonDocument.Parse(raw.AsMemory(start + Open.Length, end - start - Open.Length),
                new JsonDocumentOptions { MaxDepth = 2 });
            command = Decode(doc.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            return new(text, null, AgentCode.InvalidSchema);
        }
        if (command is null) return new(text, null, AgentCode.InvalidSchema);
        var code = policy.Check(command, supports);
        return new(text, code == AgentCode.Ready ? command : null, code);
    }

    // The CLI object has a single effects envelope. Never salvage a valid action or overlay in isolation.
    internal static (int[] Actions, string? Overlay, string? Text)? ParseLegacy(string? json, int[] choices, string[] effects)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 8192) return null;
        string body = json.Trim();
        if (body.Length >= 6 && body.StartsWith("```", StringComparison.Ordinal) && body.EndsWith("```", StringComparison.Ordinal))
        {
            body = body[3..^3].Trim();
            if (body.StartsWith("json", StringComparison.OrdinalIgnoreCase)) body = body[4..].TrimStart();
        }
        string? text = null;
        try
        {
            using var doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 12 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            bool valid = true;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in root.EnumerateObject())
            {
                if (field.Name is not ("suggested_actions" or "overlay" or "text") || !names.Add(field.Name))
                {
                    if (field.Name == "text") return null;
                    valid = false;
                }
            }
            if (root.TryGetProperty("text", out var line))
            {
                string? prose = line.ValueKind == JsonValueKind.String ? line.GetString()?.Trim() : null;
                if (prose is not { Length: > 0 and <= 120 } || Array.Exists(prose.ToCharArray(), ch => char.IsControl(ch) ||
                    char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format || ch is '[' or ']' or '<' or '>' or '\uFFFD'))
                    return null;
                text = prose;
            }
            var actions = new List<int>();
            if (root.TryGetProperty("suggested_actions", out var list))
            {
                if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 3) valid = false;
                else foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out int i) || i < 0 ||
                        Array.IndexOf(choices, i) < 0 || actions.Contains(i)) { valid = false; break; }
                    actions.Add(i);
                }
            }
            string? overlay = null;
            if (root.TryGetProperty("overlay", out var effect))
            {
                if (effect.ValueKind != JsonValueKind.String || effect.GetString() is not { } name ||
                    Array.IndexOf(effects, name) < 0) valid = false;
                else overlay = name;
            }
            if (valid && (actions.Count != 0 || overlay is not null)) return (actions.ToArray(), overlay, text);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        { /* A malformed effects value cannot authorize any other effect. */ }
        return text is null ? null : (Array.Empty<int>(), null, text);
    }

    private static AgentCommand? Decode(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in root.EnumerateObject())
            if (!fields.TryAdd(field.Name, field.Value)) return null;

        string? Str(string name) => fields.TryGetValue(name, out var f) && f.ValueKind == JsonValueKind.String
            ? f.GetString() : null;
        int? Int(string name) => fields.TryGetValue(name, out var f) && f.ValueKind == JsonValueKind.Number &&
            f.TryGetInt32(out int n) ? n : null;
        if (Int("v") != 1) return null;
        string? id = Str("id");
        // Exact arity plus all required fields rules out extra authority, target or path fields.
        return (Str("op"), fields.Count) switch
        {
            ("affection", 3) when Int("delta") is int delta => new AgentCommand.Affection(delta),
            ("item", 3) when id is not null => new AgentCommand.Item(id),
            ("background", 3) when id is not null => new AgentCommand.Background(id),
            ("portrait", 3) when id is not null => new AgentCommand.Portrait(id),
            ("bgm", 3) when id is not null => new AgentCommand.Bgm(id),
            ("effect", 3) when id is not null => new AgentCommand.Effect(id),
            ("vector", 7) when VectorSketch.Decode(fields) is { } sketch => new AgentCommand.Vector(sketch),
            ("candidate", 3) when Int("index") is int index => new AgentCommand.Candidate(index),
            ("delegate", 3) when Int("index") is int index => new AgentCommand.Delegate(index),
            ("read", 3) when id is not null => new AgentCommand.Read(id),
            ("write", 4) when id is not null && fields.TryGetValue("value", out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) => new AgentCommand.Write(id, n),
            ("console", 3) when id is not null => new AgentCommand.Console(id),
            ("patch", 5) when id is not null && Str("baseline") is string baseline && Str("text") is string text
                => new AgentCommand.Patch(id, baseline, text),
            _ => null
        };
    }
}
