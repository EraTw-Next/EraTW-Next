#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace EraTW.Next.GEmuera;

// One owner, consent generation, branch, load epoch and encoder instance.
// Reuse only actual embeddings. Geometry, graph statistics and calibration
// are re-derived from the immutable visible set for each query.
internal sealed class MemoryIndex(LocalEmbedding encoder)
{
    private sealed record Indexed(float[][] Body, RiverTag[] Tags);
    private readonly Dictionary<Guid, Indexed> _cache = [];
    private object? _identity;

    // Only verbatim spans in this event can become tags. Neither a tag nor
    // a correction ever confers access to another event.
    private static readonly Regex Labels = new(
        "「([^「」\r\n]+)」|《([^《》\r\n]+)》|“([^“”\r\n]+)”|#([\\p{L}\\p{N}_]+)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static IEnumerable<string> Tags(Recall turn, bool quotedOnly = false)
    {
        foreach (var source in new[] { turn.Player, turn.Reply })
        foreach (Match match in Labels.Matches(source))
            foreach (Group group in match.Groups.Cast<Group>().Skip(1).Take(quotedOnly ? 3 : 4))
                if (group.Success && group.Value.Trim() is { Length: > 0 } term) yield return term;
    }

    // Treat a short exchange as one passage. For a narrative, index adjacent
    // sentences together: a pronoun keeps its antecedent and a detail late in
    // the exchange isn't averaged away by unrelated earlier sentences. ORT
    // still splits every passage at the tokenizer limit. The book, permission,
    // graph edge and eventual prompt all refer to the one original event.
    private static IEnumerable<string> Passages(Recall turn, CancellationToken stop)
    {
        string text = turn.Player + "\n" + turn.Reply;
        int start = 0, prior = -1;
        for (int i = 0; i < text.Length; ++i)
        {
            if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
            if (text[i] is not ('。' or '？' or '！' or '?' or '!' or '\n') && i + 1 < text.Length) continue;
            while (i + 1 < text.Length && (char.IsWhiteSpace(text[i + 1]) ||
                text[i + 1] is '。' or '？' or '！' or '?' or '!' or '”' or '」' or '』')) ++i;
            if (prior >= 0) yield return text[prior..(i + 1)];
            prior = start;
            start = i + 1;
        }
        if (prior == 0) yield return text;
    }

    private (float[]? Query, RiverChunk[] Chunks) Encode(Recall[] rows, string player, StringBuilder info,
        CancellationToken stop)
    {
        if (rows.Length == 0) return (null, []);
        var chunks = new List<RiverChunk>();
        float[]? query = null;
        bool ready = encoder.Encode((cpu, loadMs) =>
        {
            if (!ReferenceEquals(_identity, cpu.Identity))
            {
                _cache.Clear();
                _identity = cpu.Identity;
            }
            var timing = Stopwatch.StartNew();
            query = cpu.Direction(player, stop);
            double queryMs = timing.Elapsed.TotalMilliseconds;
            timing.Restart();
            // Rebuild only the map of terms still in scope. A retired record
            // contributes neither tag embeddings nor statistics to this query.
            var allowed = rows.Select(t => t.Id).ToHashSet();
            foreach (var id in _cache.Keys)
                if (!allowed.Contains(id)) _cache.Remove(id);
            var terms = new Dictionary<string, RiverTag>(StringComparer.Ordinal);
            foreach (var entry in _cache.Values)
                foreach (var tag in entry.Tags) terms.TryAdd(tag.Name, tag);
            int prior = _cache.Count, priorTerms = terms.Count;
            for (int i = 0; i < rows.Length; i++)
            {
                stop.ThrowIfCancellationRequested();
                var turn = rows[i];
                if (!_cache.TryGetValue(turn.Id, out var indexed))
                {
                    var body = Passages(turn, stop).SelectMany(s => cpu.Fragments(s, stop)).ToArray();
                    var attached = new List<RiverTag>();
                    foreach (string term in Tags(turn).Distinct(StringComparer.Ordinal))
                    {
                        stop.ThrowIfCancellationRequested();
                        if (!terms.TryGetValue(term, out var tag))
                        {
                            if (cpu.Direction(term, stop) is not { } vector) continue;
                            tag = new(term, vector);
                            terms.Add(term, tag);
                        }
                        attached.Add(tag);
                    }
                    stop.ThrowIfCancellationRequested();
                    _cache.Add(turn.Id, indexed = new(body, attached.ToArray()));
                }
                foreach (var v in indexed.Body) chunks.Add(new(i, v, indexed.Tags));
            }
            var indexMs = timing.Elapsed.TotalMilliseconds;
            string load = loadMs > 0 ? $"校验加载 {loadMs:F1} ms" : "复用会话";
            info.AppendLine($"{load} · 问句 {queryMs:F1} ms · 索引 {indexMs:F1} ms · 新增 {_cache.Count - prior} 轮 / {terms.Count - priorTerms} 标签 · 复用 {prior} 轮");
        }, stop);
        if (ready) return (query, chunks.ToArray());
        _cache.Clear();
        _identity = null;
        return (null, []);
    }

    // Sending gate only. The two Chinese contrast sets yielded non-target
    // p95 .686/.694, p99 .757/.730. Round the higher values up, retaining
    // the local background margin without reranking or changing V6 scores.
    private static double EvidenceFloor(RiverHit[] hits)
    {
        if (hits.Length < 2) return .70;
        int middle = (hits.Length - 1) / 2;
        double median = hits.Select(h => h.Similarity).Order().ElementAt(middle);
        // The median robust spread over 12 contrast queries was .04.
        // Apply that margin on both sides: clear local background and
        // stay near the strongest hit. A noisy history must not widen the
        // band and admit unrelated remarks. Keep ties and jostling events.
        const double margin = .04;
        return Math.Clamp(Math.Max(median + margin, hits.Max(h => h.Similarity) - margin), .70, .76);
    }

    internal AiSelection Select(IReadOnlyList<Recall> allowed, string player, RiverFix? fix, bool review, CancellationToken stop)
    {
        lock (_cache)
        {
            stop.ThrowIfCancellationRequested();
            var watch = Stopwatch.StartNew();
            var rows = allowed.ToArray();
            var evidence = new List<AiEvidence>();
            var info = new StringBuilder();
            if (review)
            {
                // Diagnostic only; never feed the historical policy into assembly.
                int first = Math.Max(0, rows.Length - 3);
                string old = rows.Length == 0 ? "无" :
                    string.Join("、", Enumerable.Range(first + 1, rows.Length - first).Select(i => "#" + i));
                info.AppendLine($"同域旧规则 · 仅末三轮候选 {old}（推算）");
            }
            var (query, chunks) = Encode(rows, player, info, stop);
            RiverFix? valid = null;
            var details = new StringBuilder();
            if (query is not null && chunks.Length != 0)
            {
                if (fix is { Weight: >= -1 and <= 2 and not 0 } && fix.Source != fix.Target &&
                    chunks.Any(c => c.Tags.Any(t => t.Name == fix.Source)) &&
                    chunks.Any(c => c.Tags.Any(t => t.Name == fix.Target))) valid = fix;
                var search = Stopwatch.StartNew();
                var result = RiverMemo.Search(player, query, chunks, valid, stop);
                var elapsed = search.Elapsed.TotalMilliseconds;
                if (!result.Calibrated) valid = null;
                bool fields = result.LocalSteps > 0 && result.TransferSteps > 0;
                info.AppendLine($"{RiverResult.Algorithm} · {LocalEmbedding.Version}");
                info.AppendLine($"精确片段 {result.Chunks} · 标签 {result.TagCandidates}/{result.Tags} · 入池 {result.PoolCount} · 检索 {elapsed:F1} ms");
                info.AppendLine((fields ? $"双场 {result.LocalSteps}/{result.TransferSteps}" : "仅正文精确检索") +
                    $" · EPA {(result.HasEpa ? "有" : "无")} · 层 {result.Layers} · 属 {result.Parents} · 种子 {result.Seeds} · 到达 {result.Reached}");
                info.AppendLine($"观测边 {result.Edges} · 解释 {result.Explained:P1} · 完整 {(result.Complete ? "是" : "否")}" +
                    $" · Ω {result.Omega:G5} · Ωₑ {result.RouteOmega:G5} · 旋转 {(result.Rotated ? 1 : 0)}");
                double floor = EvidenceFloor(result.Hits);
                if (review) info.AppendLine($"正文证据线 {floor:F3} · B 基础 / P 路径 / G 图与代理 · 校准{(result.Calibrated ? "已调整局部归属" : "未改变归属")}");
                int rank = 0;
                foreach (var hit in result.Hits)
                {
                    stop.ThrowIfCancellationRequested();
                    bool strong = hit.Score > 0 && hit.Similarity >= floor;
                    if (review)
                    {
                        string rotation = result.Rotated ? $"→{hit.Measured:F5}" : "";
                        string adjustment = hit.Calibrated ? $" · 归属 {hit.NaturalGate:F4}→{hit.FinalGate:F4}" : "";
                        details.AppendLine($"{++rank}. 池 #{hit.Record + 1} · 正文 {hit.Similarity:F5}{rotation} · B {hit.Base:F5} P {hit.Path:F5} G {hit.Graph:F5} · " +
                            $"{hit.BeforeFix:F5}→{hit.Score:F5}{adjustment}" + (strong ? "" : " · 证据不足"));
                    }
                    if (strong) evidence.Add(new(hit.Record + 1, rows[hit.Record],
                        $"正文 {hit.Similarity:F3} · 终分 {hit.Score:F4}"));
                }
            }
            else
            {
                // Verbatim lookup is deliberately separate from V6.
                // No invented vectors, semantic labels, scores or neighbours.
                string literal = player.Trim().TrimEnd('。', '？', '！', '?', '!', '.', '…').TrimEnd();
                int length = literal.EnumerateRunes().Count();
                if (length >= 2)
                    for (int i = rows.Length - 1; i >= 0; --i)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (rows[i].Player.Contains(literal, StringComparison.Ordinal) ||
                            rows[i].Reply.Contains(literal, StringComparison.Ordinal))
                            evidence.Add(new(i + 1, rows[i], "问句原文匹配"));
                        else if (length >= 4 && Tags(rows[i], quotedOnly: true).Any(span =>
                        {
                            // Only a complete, explicitly delimited source phrase,
                            // at least four scalars and a third of this utterance.
                            // No partial word overlap, similarity weights or graph.
                            int n = span.EnumerateRunes().Count();
                            return n >= 4 && n * 3L >= length && span.Any(char.IsLetterOrDigit) &&
                                literal.Contains(span, StringComparison.Ordinal);
                        })) evidence.Add(new(i + 1, rows[i], "原话中的完整引文逐字重合"));
                    }
                string reason = rows.Length == 0 ? "没有可见记录" :
                    $"语义检索未就绪（{encoder.Status}，没有可用向量）";
                info.AppendLine($"{reason} · 仅普通逐字检索 · 匹配 {evidence.Count} · 未运行 V6");
            }
            info.Append($"可见 {rows.Length} 轮 · 有据 {evidence.Count} · 含本机编码 {watch.Elapsed.TotalMilliseconds:F1} ms");
            if (details.Length != 0) info.AppendLine().Append(details);
            return new(evidence.ToArray(), info.ToString(), valid);
        }
    }
}
