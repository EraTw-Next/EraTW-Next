#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace EraTW.Next.GEmuera;

// Total and input-only limits have different meanings. Never infer limits from
// a family prefix, a friendly alias or the size of a previous successful call.
internal readonly record struct AiWindow(long Preference, long? Total, long? InputOnly, int Output, string? Encoding)
{
    internal long Effective => Math.Min(Preference, Total ?? long.MaxValue);
    internal long Available => Math.Min(Math.Max(0, Effective - Output), InputOnly ?? long.MaxValue);

    internal static AiWindow For(string model, long preference, int output)
    {
        // Exact public IDs. developers.openai.com/api/docs/models/{gpt-4o,gpt-4.1}
        // and ai.google.dev/gemini-api/docs/models/gemini-2.5-flash (input limit).
        return model switch
        {
            "gpt-4o" or "gpt-4o-2024-08-06" or "gpt-4o-2024-11-20" or "gpt-4o-mini" or
            "gpt-4o-mini-2024-07-18" => new(preference, 128_000, null, output, "o200k_base"),
            "gpt-4.1" or "gpt-4.1-mini" or "gpt-4.1-nano" or "gpt-4.1-2025-04-14" or
            "gpt-4.1-mini-2025-04-14" or "gpt-4.1-nano-2025-04-14" =>
                new(preference, 1_047_576, null, output, "o200k_base"),
            "gemini-2.5-flash" => new(preference, null, 1_048_576, output, null),
            _ => new(preference, null, null, output, null)
        };
    }

    internal string Limits => $"模型总窗 {Total?.ToString("N0") ?? "未知"} · 独立输入 {InputOnly?.ToString("N0") ?? "未知"}";
}

// The optional public vocabulary is selected on this computer, never fetched
// by the client. Ordinary message text cannot inject a special token.
internal sealed class AiTokens
{
    private readonly Dictionary<string, int>? _ranks;
    internal static readonly AiTokens Estimate = new(null);
    private AiTokens(Dictionary<string, int>? ranks) => _ranks = ranks;
    internal string Method => _ranks is null ? "估算 · 按文字类别与消息封装" : "本地 o200k_base · 封装估算";
    internal AiTokens For(AiWindow window) => window.Encoding == "o200k_base" ? this : Estimate;

    // OpenAI tiktoken_ext/openai_public.py (MIT), o200k_base vocabulary identity
    // and Unicode pre-token boundaries. No vocabulary or model is redistributed.
    private const string O200kSha = "446A9538CB6C348E3516120D7C08B09F57C36495E2ACFFFE59A5BF8B0CFB1A2D";
    internal static AiTokens Open(string path, CancellationToken stop)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != 3613922 || Convert.ToHexString(SHA256.HashData(input)) != O200kSha)
            throw new InvalidDataException();
        input.Position = 0;
        using var reader = new StreamReader(input, Encoding.ASCII);
        var ranks = new Dictionary<string, int>(200_000, StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            stop.ThrowIfCancellationRequested();
            int separator = line.IndexOf(' ');
            ranks.Add(Encoding.Latin1.GetString(Convert.FromBase64String(line[..separator])),
                int.Parse(line.AsSpan(separator + 1), CultureInfo.InvariantCulture));
        }
        return new(ranks);
    }

    private const string Upper = @"[\p{Lu}\p{Lt}\p{Lm}\p{Lo}\p{M}]";
    private const string Lower = @"[\p{Ll}\p{Lm}\p{Lo}\p{M}]";
    private const string Prefix = @"[^\r\n\p{L}\p{N}]?";
    private const string Suffix = "(?i:'s|'t|'re|'ve|'m|'ll|'d)?";
    private static readonly Regex Words = new(Prefix + Upper + "*" + Lower + "+" + Suffix + "|" +
        Prefix + Upper + "+" + Lower + "*" + Suffix + @"|\p{N}{1,3}| ?[^\s\p{L}\p{N}]+[\r\n/]*|\s*[\r\n]+|\s+(?!\S)|\s+",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    // Chat message overhead is an estimate, even with exact text merges.
    // cookbook.openai.com/examples/how_to_count_tokens_with_tiktoken
    internal long Message(string role, string content, CancellationToken stop) =>
        3 + Count(role, stop) + Count(content, stop);

    internal long Count(string value, CancellationToken stop)
    {
        if (_ranks is null) return Approximate(value, stop);
        long tokens = 0;
        foreach (var match in Words.EnumerateMatches(value))
        {
            stop.ThrowIfCancellationRequested();
            var word = value.AsSpan(match.Index, match.Length);
            int size = Encoding.UTF8.GetByteCount(word);
            byte[] bytes = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                Encoding.UTF8.GetBytes(word, bytes);
                tokens += MergeCount(Encoding.Latin1.GetString(bytes, 0, size), stop);
            }
            finally { ArrayPool<byte>.Shared.Return(bytes, clearArray: true); }
        }
        return tokens;
    }

    // Merge the globally lowest-ranked adjacent pair, leftmost first. Stale
    // queue entries are invalidated by the linked segment boundaries.
    private int MergeCount(string word, CancellationToken stop)
    {
        if (_ranks!.ContainsKey(word)) return 1;
        int length = word.Length, count = length;
        var queue = new PriorityQueue<(int Left, int Right, int End), (int Rank, int Left)>();
        var next = new int[length + 1];
        var prev = new int[length + 1];
        void Offer(int left)
        {
            if (left < 0 || next[left] >= length) return;
            int right = next[left], end = next[right];
            if (_ranks.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(word.AsSpan(left, end - left), out int rank))
                queue.Enqueue((left, right, end), (rank, left));
        }
        for (int i = 0; i <= length; ++i) { next[i] = i + 1; prev[i] = i - 1; }
        for (int i = 0; i < length; ++i)
        {
            if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
            Offer(i);
        }
        while (queue.TryDequeue(out var pair, out _))
        {
            stop.ThrowIfCancellationRequested();
            var (left, right, end) = pair;
            if (next[left] != right || next[right] != end) continue;
            next[left] = end;
            prev[end] = left;
            next[right] = length + 1;
            --count;
            Offer(prev[left]);
            Offer(left);
        }
        return count;
    }

    private static long Approximate(string value, CancellationToken stop)
    {
        long tokens = 0, run = 0;
        int stride = 0;
        foreach (var r in value.EnumerateRunes())
        {
            if ((run & 1023) == 0) stop.ThrowIfCancellationRequested();
            int group = Rune.IsWhiteSpace(r) ? 5 : r.IsAscii && Rune.IsLetter(r) ? 4 :
                Rune.IsDigit(r) ? 3 : 1;
            if (group != stride) { stride = group; run = 0; }
            if (run++ % stride == 0) ++tokens;
            if (r.Value > 0xffff) ++tokens;
        }
        return tokens;
    }
}
