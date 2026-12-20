#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

// Only declared persistent namespaces go on disk. All validation precedes the owner-thread swap.
internal sealed class ModStateStore
{
    private sealed record Slot(string Id, string Version, Dictionary<string,long> Values);
    private readonly Dictionary<string,string> required = new(StringComparer.Ordinal);
    private Dictionary<string,ImmutableDictionary<string,long>> slots = new(StringComparer.Ordinal);
    private static readonly ImmutableDictionary<string,long> Empty = ImmutableDictionary<string,long>.Empty;
    internal void Register(string id, string version, bool persistent)
    {
        slots.Add(id, Empty);
        if (persistent) required.Add(id, version);
    }
    internal ImmutableDictionary<string,long> Read(string id) => slots[id];
    internal void Set(string id, ImmutableDictionary<string,long> values) => slots[id] = values;
    internal void Reset()
    {
        foreach (var id in slots.Keys) slots[id] = Empty;
    }
    internal static void CheckKey(string key)
    {
        if (key.Length is < 1 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new InvalidDataException("Invalid mod state key");
    }
    // An installed opt-in module is not a save dependency until the player activates it.
    // An existing row is always mandatory: it cannot be ignored by a host lacking the module.
    private readonly Dictionary<string, Func<IReadOnlyDictionary<string,long>,bool>> optIn = new(StringComparer.Ordinal);
    internal void BindOnUse(string id, Func<IReadOnlyDictionary<string,long>,bool> validate)
    {
        if (!required.ContainsKey(id)) throw new InvalidOperationException("Unregistered persistent module");
        optIn.Add(id, validate);
    }
    internal byte[]? Capture()
    {
        if (required.Count == 0) return null;
        var rows = new List<Slot>();
        foreach (var (id, version) in required)
        {
            var values = slots[id];
            if (optIn.TryGetValue(id, out var validate))
            {
                if (values.IsEmpty) continue;
                if (!validate(values)) throw new InvalidDataException("Invalid active module state");
            }
            rows.Add(new(id, version, values.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal)));
        }
        return rows.Count == 0 ? null : JsonSerializer.SerializeToUtf8Bytes(rows);
    }
    internal Action Prepare(byte[]? bytes)
    {
        var fresh = slots.Keys.ToDictionary(k => k, _ => Empty, StringComparer.Ordinal);
        Slot[] data = [];
        if (bytes is not null)
        {
            if (bytes.Length is 0 or > 1048576) throw new InvalidDataException("Mod state size");
            try
            {
                data = JsonSerializer.Deserialize<Slot[]>(bytes) ?? throw new InvalidDataException("Missing slot list");
                if (data.Length == 0 || data.Length > required.Count || !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(data)))
                    throw new InvalidDataException("Ambiguous mod snapshot");
            }
            catch (JsonException ex) { throw new InvalidDataException("Corrupt mod state", ex); }
        }
        int i = 0;
        foreach (var (id, version) in required)
        {
            var slot = i < data.Length ? data[i] : null;
            if (optIn.TryGetValue(id, out var validate) && slot?.Id != id) continue;
            if (slot is null || slot.Id != id || slot.Version != version || slot.Values is not { Count: <= 256 } ||
                validate != null && !validate(slot.Values))
                throw new InvalidDataException("Required mod, order, version or state changed");
            foreach (var key in slot.Values.Keys) CheckKey(key);
            fresh[id] = slot.Values.ToImmutableDictionary(StringComparer.Ordinal);
            ++i;
        }
        if (i != data.Length) throw new InvalidDataException("Unknown required mod");
        return () => slots = fresh;
    }

    // A trailer belongs to the same immutable native slot bytes and the same atomic rename.
    // Never put extension fields in a native table, or publish a second, independently mutable file.
    private static ReadOnlySpan<byte> Magic => "ETNMOD01"u8;
    internal static byte[] Pack(byte[] native, byte[]? payload)
    {
        if (payload is null) return native;
        if (payload.Length is 0 or > 1048576) throw new InvalidDataException("Mod snapshot size");
        int end = checked(Magic.Length + native.Length + payload.Length);
        var result = new byte[checked(end + 44)];
        Magic.CopyTo(result);
        native.CopyTo(result, Magic.Length);
        payload.CopyTo(result, Magic.Length + native.Length);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(end), payload.Length);
        SHA256.HashData(result.AsSpan(0, end + 4), result.AsSpan(end + 4, 32));
        Magic.CopyTo(result.AsSpan(end + 36));
        return result;
    }
    internal static byte[]? ReadTrailer(Stream file)
    {
        try
        {
            if (file.Length < Magic.Length) return null;
            file.Position = 0;
            Span<byte> prefix = stackalloc byte[8];
            file.ReadExactly(prefix);
            bool marked = prefix.SequenceEqual(Magic);
            if (file.Length < 44)
            {
                if (marked) throw new InvalidDataException("Truncated mod slot");
                return null;
            }
            Span<byte> tail = stackalloc byte[44];
            file.Position = file.Length - tail.Length;
            file.ReadExactly(tail);
            if (marked != tail[36..].SequenceEqual(Magic)) throw new InvalidDataException("Damaged mod marker");
            if (!marked) return null;
            int length = BinaryPrimitives.ReadInt32LittleEndian(tail);
            long start = file.Length - 44 - length;
            if (length is < 1 or > 1048576 || start <= Magic.Length) throw new InvalidDataException("Invalid mod trailer");
            file.Position = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[65536];
            for (long left = file.Length - 40; left > 0;)
            {
                int count = (int)Math.Min(left, buffer.Length);
                file.ReadExactly(buffer, 0, count);
                hash.AppendData(buffer, 0, count);
                left -= count;
            }
            if (!tail[4..36].SequenceEqual(hash.GetHashAndReset())) throw new InvalidDataException("Damaged native/mod pair");
            var payload = new byte[length];
            file.Position = start;
            file.ReadExactly(payload);
            return payload;
        }
        finally { file.Position = 0; }
    }
}
