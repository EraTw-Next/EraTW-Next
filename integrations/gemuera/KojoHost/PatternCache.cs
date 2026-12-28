#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EraTW.Next.GEmuera;

internal readonly record struct PatternCacheSnapshot(
    long ConstantRequests, long ConstantHits, long ConstantRegexConstructions,
    long ConstantFirstUses, long ConstantEvictionReentries,
    long DynamicRequests, long DynamicHits, long DynamicRegexConstructions,
    long HistoryEvictions, long DynamicChanges, int Entries, int Capacity, string[] ProbePoints);

internal sealed class PatternCache
{
    private readonly object gate = new();
    private readonly int capacity;
    private readonly Dictionary<PatternKey, LinkedListNode<(PatternKey Key, Regex Value)>> entries = new();
    private readonly LinkedList<(PatternKey Key, Regex Value)> lru = new();
    private readonly Dictionary<PatternKey, LinkedListNode<PatternKey>> known = new();
    private readonly LinkedList<PatternKey> knownLru = new();
    private readonly HashSet<string> probes = new(StringComparer.Ordinal);
    private string? lastDynamic;
    private long dynamicChanges;
    private long constantRequests, constantHits, constantRegexConstructions;
    private long constantFirstUses, constantEvictionReentries;
    private long dynamicRequests, dynamicHits, dynamicRegexConstructions, historyEvictions;

    private readonly record struct PatternKey(string Pattern, RegexOptions Options, string Culture, long? TimeoutTicks);

    internal PatternCache(int capacity = 128)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
    }

    // A null timeout preserves the runtime default used by new Regex(pattern).
    internal Regex Get(string pattern, bool constant) => GetCore(pattern, RegexOptions.None, null, constant);

    internal Regex Get(string pattern, RegexOptions options, TimeSpan timeout, bool constant) =>
        GetCore(pattern, options, timeout, constant);

    private Regex GetCore(string pattern, RegexOptions options, TimeSpan? timeout, bool constant)
    {
        if (pattern is null) throw new ArgumentNullException(nameof(pattern));
        var probe = new RouteCounters.Probe(constant);
        string culture = (options & RegexOptions.CultureInvariant) != 0 ? "" : CultureInfo.CurrentCulture.Name;
        var key = new PatternKey(pattern, options, culture, timeout?.Ticks);
        lock (gate)
        {
            if (constant) ++constantRequests;
            else
            {
                if (lastDynamic != null && lastDynamic != pattern) ++dynamicChanges;
                lastDynamic = pattern;
                ++dynamicRequests;
            }
            probes.Add("pattern-cache.lookup");
            if (entries.TryGetValue(key, out var hit))
            {
                if (constant) ++constantHits;
                else ++dynamicHits;
                lru.Remove(hit);
                lru.AddFirst(hit);
                probe.Constant(true);
                return hit.Value.Value;
            }

            // Count attempted construction, including invalid patterns. Construction
            // stays at the caller's original exception boundary and is never prewarmed.
            probes.Add("pattern-cache.construct");
            if (constant)
            {
                ++constantRegexConstructions;
                if (known.ContainsKey(key)) ++constantEvictionReentries;
                else ++constantFirstUses;
            }
            else ++dynamicRegexConstructions;
            probe.Constant(false);
            Regex value = timeout is { } limit ? new Regex(pattern, options, limit) : new Regex(pattern, options);
            if (entries.Count == capacity)
            {
                var old = lru.Last!;
                entries.Remove(old.Value.Key);
                lru.RemoveLast();
            }
            entries.Add(key, lru.AddFirst((key, value)));
            Remember(key);
            return value;
        }
    }

    internal bool IsMatch(string pattern, string input, bool constant) => Get(pattern, constant).IsMatch(input);

    internal Match Match(string pattern, string input, bool constant) => Get(pattern, constant).Match(input);

    internal PatternCacheSnapshot Snapshot()
    {
        lock (gate)
            return new(constantRequests, constantHits, constantRegexConstructions,
                constantFirstUses, constantEvictionReentries, dynamicRequests, dynamicHits,
                dynamicRegexConstructions, historyEvictions, dynamicChanges, entries.Count, capacity, [.. probes]);
    }

    private void Remember(PatternKey key)
    {
        if (known.TryGetValue(key, out var old))
        {
            knownLru.Remove(old);
            knownLru.AddFirst(old);
            return;
        }
        known.Add(key, knownLru.AddFirst(key));
        if (known.Count > (long)capacity * 4)
        {
            var last = knownLru.Last!;
            known.Remove(last.Value);
            knownLru.RemoveLast();
            ++historyEvictions;
        }
    }
}

internal static class RegexRuntime
{
    internal static readonly PatternCache Cache = new();

    // E enumerates matches, then group names (including group zero). The
    // destination clips only the writes, never the returned match count.
    internal static (int Count, int Groups, string[] Values) Captures(string text, string pattern,
        int capacity, bool constant)
    {
        var regex = Cache.Get(pattern, constant);
        var matches = regex.Matches(text);
        int count = matches.Count;
        var names = regex.GetGroupNames();
        int length = (int)Math.Min(capacity, (long)count * names.Length);
        string[] values = length == 0 ? [] : new string[length];
        for (int i = 0; i < values.Length; i++)
            values[i] = matches[i / names.Length].Groups[names[i % names.Length]].Value;
        return (count, names.Length, values);
    }
}
