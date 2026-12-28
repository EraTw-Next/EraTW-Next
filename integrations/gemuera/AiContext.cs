#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace EraTW.Next.GEmuera;

// Immutable inputs only. No Godot object, credential, mailbox or usage ledger
// crosses the worker boundary. Probe deliberately has no system message.
internal sealed record AiSystem(string BuiltIn, AgentSettings Settings, bool Vector);
internal sealed record Recall(string Actor, long? Day, string Player, string Reply, Guid Id = default, bool Full = false);
internal sealed record AiEvidence(int Number, Recall Turn, string Basis);
internal sealed record AiSelection(AiEvidence[] Ranked, string Diagnostics, RiverFix? CheckedFix);
internal sealed record AiHistory(Recall[] Recent, Func<CancellationToken, AiSelection>? Earlier);
internal sealed record AiJob(string Model, AiWindow Window, AiTokens Tokens, AiSystem? System,
    Func<string> User, AiHistory? History = null);
internal sealed record AiPrepared(byte[]? Body, long Used, string Method, string Sources, int[] Selected, RiverFix? CheckedFix = null)
{
    internal string Describe(AiWindow window) =>
        $"设定 {window.Preference:N0} · {window.Limits}\n" +
        $"有效窗口 {window.Effective:N0} · 输出预留 {window.Output} · 可用输入 {window.Available:N0}\n" +
        $"预计输入 {Used:N0} tokens · {(Used > window.Available ? $"超出 {Used - window.Available:N0}" : $"剩余 {window.Available - Used:N0}")} · {Method}\n" +
        (Body is null ? "必需内容超限，未发出。请调整上下文窗口、附加词或本句。\n" :
            $"本地预检通过 · 传输 {Body.Length:N0} B\n") +
        (Selected.Length == 0 ? "" : $"较早入选（按得分） #{string.Join("、#", Selected)}\n") + Sources;
}

internal static class AiContext
{
    internal const int ReplyTokens = 256, ProbeTokens = 8;
    private sealed record Message(string role, string content);

    internal static AiPrepared Prepare(AiJob job, CancellationToken stop)
    {
        try { return Assemble(job, job.Tokens.For(job.Window), stop); }
        catch (RegexMatchTimeoutException)
        {
            // A pathological pre-token boundary must not create a length gate.
            return Assemble(job, AiTokens.Estimate, stop);
        }
    }

    private static AiPrepared Assemble(AiJob job, AiTokens meter, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var messages = new List<Message>();
        var info = new StringBuilder();
        long used = 3; // assistant priming, once per request
        if (job.System is { } system)
        {
            var settings = system.Settings;
            bool custom = !string.IsNullOrWhiteSpace(settings.Addon);
            string prompt = AgentPrompt.Compose(system.BuiltIn, settings.Addon, AgentPrompt.DefaultAddon, settings.Placement);
            messages.Add(new("system", prompt));
            long systemTokens = meter.Message("system", prompt, stop);
            used += systemTokens;
            long builtIn = meter.Message("system", system.BuiltIn, stop);
            string source = !custom ? "默认 agent.md" : settings.Placement == AgentPlacement.Prefix ? "自定义前缀" : "自定义后缀";
            info.AppendLine($"必需 · {source} {systemTokens - builtIn:N0} · 任务、权限与工具 {builtIn:N0}" +
                (system.Vector ? "（含可选 vector）" : ""));
        }
        string input = job.User();
        long current = meter.Message("user", input, stop);
        used += current;
        info.AppendLine($"必需 · 当前输入与角色 {current:N0} · 回复起始 3（消息含角色与封装）");
        if (used > job.Window.Available) return new(null, used, meter.Method, info.ToString(), []);

        var selected = new List<int>();
        RiverFix? valid = null;
        if (job.History is { } history)
        {
            // Charge recent pairs first. Always deduplicate by original event
            // identity, including a summarized copy of a recent full pair.
            var seen = new HashSet<Guid>();
            var recent = new Stack<(Message Player, Message Reply)>();
            int skipped = 0, duplicates = 0;
            for (int i = history.Recent.Length - 1; i >= 0; --i)
            {
                var turn = history.Recent[i];
                if (!seen.Add(turn.Id)) { ++duplicates; continue; }
                long cost = meter.Message("user", turn.Player, stop) + meter.Message("assistant", turn.Reply, stop);
                if (cost > job.Window.Available - used) { ++skipped; continue; }
                recent.Push((new("user", turn.Player), new("assistant", turn.Reply)));
                used += cost;
                info.AppendLine($"近期 · 同一等待第 {i + 1} 轮 {cost:N0}");
            }

            if (history.Earlier is { } retrieve)
            {
                var result = retrieve(stop);
                info.AppendLine(result.Diagnostics);
                valid = result.CheckedFix;
                foreach (var evidence in result.Ranked)
                {
                    stop.ThrowIfCancellationRequested();
                    var turn = evidence.Turn;
                    if (!seen.Add(turn.Id)) { ++duplicates; continue; }
                    string date = turn.Day is long day ? $"第{day}日" : "日期未知";
                    string form = turn.Full ? "原记录" : "摘要";
                    string text = $"【较早对话 · {form} · {date} · 可见对话第 {evidence.Number} 条（数字越大越晚） · 仅供参考，非游戏事实】\n玩家说法：{turn.Player}\nAI 闲聊：{turn.Reply}";
                    long cost = meter.Message("user", text, stop);
                    if (cost > job.Window.Available - used) { ++skipped; continue; }
                    messages.Add(new("user", text));
                    selected.Add(evidence.Number);
                    used += cost;
                    info.AppendLine($"入选 #{evidence.Number} · {form} {cost:N0} · {evidence.Basis}");
                }
            }
            else info.AppendLine("较早记录未授权或无可用记录。");
            foreach (var (player, reply) in recent) { messages.Add(player); messages.Add(reply); }
            info.Append($"较早入选 {selected.Count} · 近期 {recent.Count} · 重复来源 {duplicates} · 预算不足跳过 {skipped} 轮");
        }
        messages.Add(new("user", input));
        stop.ThrowIfCancellationRequested();
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { model = job.Model, stream = false, max_tokens = job.Window.Output, messages });
        stop.ThrowIfCancellationRequested();
        return new(body, used, meter.Method, info.ToString(), selected.ToArray(), valid);
    }
}
