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
internal sealed class MemoryIndex(LocalEmbedding? encoder)
{
    private sealed record Indexed(float[][] Body, RiverTag[] Tags);
    private readonly Dictionary<Guid, Indexed> _cache = [];
    private readonly Dictionary<string, RiverTag> _terms = new(StringComparer.Ordinal);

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

    private Indexed Embed(Recall turn, CancellationToken stop)
    {
        if (_cache.TryGetValue(turn.Id, out var prior)) return prior;
        var body = encoder!.Fragments(turn.Player + "\n" + turn.Reply, stop).ToArray();
        var attached = new List<RiverTag>();
        foreach (string term in Tags(turn).Distinct(StringComparer.Ordinal))
        {
            stop.ThrowIfCancellationRequested();
            if (!_terms.TryGetValue(term, out var item))
            {
                if (encoder.Direction(term, stop) is not { } vector) continue;
                item = new(term, vector);
                _terms.Add(term, item);
            }
            attached.Add(item);
        }
        stop.ThrowIfCancellationRequested();
        return _cache[turn.Id] = new(body, attached.ToArray());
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
            var query = rows.Length == 0 ? null : encoder?.Direction(player, stop);
            int fragments = 0;
            RiverFix? valid = null;
            if (query is not null)
            {
                var chunks = new List<RiverChunk>();
                for (int i = 0; i < rows.Length; ++i)
                {
                    stop.ThrowIfCancellationRequested();
                    var record = Embed(rows[i], stop);
                    foreach (var v in record.Body) chunks.Add(new(i, v, record.Tags));
                }
                fragments = chunks.Count;
                if (fragments > 0)
                {
                    if (fix is { Weight: >= -1 and <= 2 and not 0 } && fix.Source != fix.Target &&
                        chunks.Any(c => c.Tags.Any(t => t.Name == fix.Source)) &&
                        chunks.Any(c => c.Tags.Any(t => t.Name == fix.Target))) valid = fix;
                    var search = Stopwatch.StartNew();
                    var result = RiverMemo.Search(player, query, chunks.ToArray(), valid, stop);
                    var elapsed = search.Elapsed.TotalMilliseconds;
                    bool fields = result.LocalSteps > 0 && result.TransferSteps > 0;
                    info.AppendLine($"{RiverResult.Algorithm} · {LocalEmbedding.Version}");
                    info.AppendLine($"精确片段 {result.Chunks} · 标签 {result.TagCandidates}/{result.Tags} · 入池 {result.PoolCount} · 检索 {elapsed:F1} ms");
                    info.AppendLine((fields ? $"双场 {result.LocalSteps}/{result.TransferSteps}" : "仅正文精确检索") +
                        $" · EPA {(result.HasEpa ? "有" : "无")} · 观测边 {result.Edges} · 解释 {result.Explained:P1} · 完整 {(result.Complete ? "是" : "否")}");
                    info.AppendLine($"Ω {result.Omega:F4} · Ωₑ {result.RouteOmega:F4} · 旋转 {(result.Rotated ? 1 : 0)} · 校准{(result.Calibrated ? "已调整局部归属" : "未改变归属")}");
                    // BGE cosine has a positive background. Reject weak body
                    // support before transmission, without adding a score bonus
                    // or reranking the V6 pool. Never rely on tags alone.
                    double background = result.Hits.Length > 1 ?
                        result.Hits.Select(h => h.Similarity).Order().ElementAt((result.Hits.Length - 1) / 2) : 0;
                    double floor = Math.Clamp(background + .035, .50, .72);
                    if (review) info.AppendLine($"正文证据线 {floor:F3} · B 基础 / P 路径 / G 图与代理");
                    foreach (var hit in result.Hits)
                    {
                        stop.ThrowIfCancellationRequested();
                        bool strong = hit.Score > 0 && hit.Similarity >= floor;
                        if (review)
                            info.AppendLine($"池 #{hit.Record + 1} · 正文 {hit.Similarity:F3} · B {hit.Base:F3} P {hit.Path:F3} G {hit.Graph:F3} · " +
                                $"{hit.BeforeFix:F4} → {hit.Score:F4}" + (strong ? "" : " · 证据不足"));
                        if (strong) evidence.Add(new(hit.Record + 1, rows[hit.Record],
                            $"正文 {hit.Similarity:F3} · 终分 {hit.Score:F4}"));
                    }
                }
            }
            if (fragments == 0)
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
                    encoder is null ? "语义检索未就绪" : "没有可用向量";
                info.AppendLine($"{reason} · 仅普通逐字检索 · 匹配 {evidence.Count} · 未运行 V6");
            }
            info.Append($"可见 {rows.Length} 轮 · 有据 {evidence.Count} · 含本机编码 {watch.Elapsed.TotalMilliseconds:F1} ms");
            return new(evidence.ToArray(), info.ToString(), valid);
        }
    }
}
