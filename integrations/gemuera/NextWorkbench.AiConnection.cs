#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        // Nothing on this page is serialized. The meter belongs to the process, not a save.
        private static int _aiUsed;
        private LineEdit _aiUrl = null!, _aiModel = null!, _aiSecret = null!, _aiLimit = null!;
        private Button _aiConnect = null!, _aiSpeech = null!, _aiMemorySend = null!, _aiProbe = null!;
        private Label _aiStatus = null!;
        private long _connectionVersion;
        private bool _aiEnabled, _aiShare, _aiCarry, _aiSendTitles;
        private Button _aiTitles = null!;
        private CancellationTokenSource? _aiTest;
        private string _aiNotice = "未测试";
        private int AiLimit => int.TryParse(_aiLimit?.Text ?? "10", NumberStyles.None, CultureInfo.InvariantCulture,
            out int limit) && limit is >= 1 and <= 50 ? limit : 0;

        private void BuildAiConnectionFields(Control page)
        {
            LineEdit Field(string label, int x, int y, int w, int max, string hint, bool secret = false)
            {
                AddLabel(page, label, x, y, 80, 38, 18, _inkLabels);
                var edit = At(page, new LineEdit { AccessibilityName = label, PlaceholderText = hint,
                    Secret = secret, MaxLength = max, MouseForcePassScrollEvents = false }, x + 82, y, w, 38);
                edit.AddThemeFontOverride("font", _sans);
                edit.AddThemeFontSizeOverride("font_size", 16);
                return edit;
            }
            _aiUrl = Field("完整 URL", 0, 0, 776, 1024, "https://服务地址/v1/chat/completions · 仅回环可用 HTTP");
            _aiModel = Field("模型", 0, 44, 300, 128, "OpenAI 兼容模型 ID");
            _aiSecret = Field("会话密钥", 400, 44, 376, 1024, "可留空 · 不保存", true);
            _aiLimit = Field("次数上限", 0, 88, 62, 2, "1–50");
            _aiLimit.Text = "10";
            _aiUrl.TextChanged += _ => { _aiSecret.Text = ""; ResetAiConnection(); };
            foreach (var edit in new[] { _aiModel, _aiSecret, _aiLimit }) edit.TextChanged += _ => ResetAiConnection();
            page.TreeExiting += StopAiConnection;
            RefreshAiConnectionPage();
        }

        private void BuildAiConnectionPage(Control page)
        {
            _aiConnect = KeyButton(page, "连接", 160, 88, 192, 38, () => {
                if (_aiEnabled) { StopAiConnection(); return; }
                _aiEnabled = AiEndpoint() is not null && AiLimit > 0;
                _aiNotice = _aiEnabled ? "仅手动调用" : "请检查完整地址、模型、密钥格式及 1–50 次上限";
                RefreshAiConnectionPage();
            });
            _aiSpeech = KeyButton(page, "发言", 360, 88, 254, 38, () => {
                if (!_aiEnabled) return;
                CancelAiDialogue();
                _aiShare = !_aiShare;
                _aiCarry = false;
                RefreshAiConnectionPage();
            });
            _aiMemorySend = KeyButton(page, "记忆", 622, 88, 236, 38, () => {
                if (!_aiShare || !_keepRecall) return;
                CancelAiDialogue();
                _recallConsentActor = _aiCarry ? null : MemoryActor(_frame);
                if (!_aiCarry && _recallConsentActor is null) ShowBetaMessage("请先选择可确认身份的在场角色。");
                _aiCarry = _recallConsentActor is not null;
                RefreshAiConnectionPage();
            });
            AddLabel(page, "建议发候选编号及互动标记（CLI 含角色编号）；测试发 OK 探针。可能计费，不发原文、答案或存档。", 0, 132, 858, 28, 18, _mutedLabels);
            AddLabel(page, "勾选发言后，发送或回车会外发本句、可见角色和本等待最近两轮；另勾记忆才携带本地摘要。", 0, 162, 858, 28, 18, _mutedLabels);
            AddLabel(page, "仅本次运行 · 含失败与测试 · 单次请求 ≤16 KiB，输出请求上限 256 tokens · 实际费用未知", 0, 192, 858, 28, 18, _mutedLabels);
            _aiProbe = KeyButton(page, "测试连接", 0, 230, 180, 40, () => _ = TestAiConnection());
            KeyButton(page, "停止并撤权", 202, 230, 192, 40, StopAiConnection);
            KeyButton(page, "清空连接与临时对话", 416, 230, 270, 40, () => {
                StopAiConnection();
                _aiSecret.Text = _aiUrl.Text = _aiModel.Text = "";
            });
            _aiTitles = KeyButton(page, "外发行动名", 695, 230, 163, 40, () => {
                if (!_aiEnabled) return;
                CancelBetaAdvice();
                _aiSendTitles = !_aiSendTitles;
                RefreshAiConnectionPage();
            });
            _aiTitles.TooltipText = "启用后，点击建议时会附带当前行动名称，便于模型按行动内容规划。";
            _aiStatus = AddLabel(page, "", 0, 278, 858, 42, 18, _accentLabels, true);
            page.VisibilityChanged += () => { if (!page.IsVisibleInTree()) _aiTest?.Cancel(); };
        }

        private void ResetAiConnection()
        {
            ++_connectionVersion;
            RevokeAgentConsent();
            _aiEnabled = _aiShare = _aiCarry = _aiSendTitles = false;
            CancelAiDialogue();
            if (_narrationDraft is not null)
            {
                _narrationDraft = null;
                RefreshAiNarration();
            }
            _aiNotice = "未测试";
            RefreshAiConnectionPage();
        }

        private void StopAiConnection()
        {
            _betaLocalPort = 0;
            ResetAiConnection();
            _aiSecret.Text = "";
        }

        private void RefreshAiConnectionPage()
        {
            string mode = _aiEnabled ? "模型" : _betaLocalPort > 0 ? "CLI 回环" : "离线";
            _agent.TooltipText = $"{mode}建议 · 不代答" + (_aiSendTitles ? " · 将外发行动名" : "");
            DialogueSend.Text = _aiShare ? "发 AI" : "发送";
            DialogueSend.TooltipText = _aiShare ? "发送本句、可见角色和近两轮" + (_aiCarry ? "及本地记忆" : "") : "仅本地发言";
            DialogueSend.AccessibilityName = DialogueSend.TooltipText;
            DialogueInput.AccessibilityName = DialogueSend.TooltipText + " · /指令离线检索";
            DialogueInput.PlaceholderText = _aiShare ? "发给 AI · /指令仍离线" : "自由发言（本地） · /编号或名称查行动";
            if (_aiStatus?.IsVisibleInTree() != true) return;
            static void Mark(Button key, bool on, string label)
            {
                key.ToggleMode = true;
                key.SetPressedNoSignal(on);
                key.AccessibilityName = key.Text = (on ? "[√] " : "[ ] ") + label;
            }
            Mark(_aiConnect, _aiEnabled, "启用模型建议与测试");
            Mark(_aiSpeech, _aiShare, "允许外发私密发言与近两轮");
            Mark(_aiMemorySend, _aiCarry, "允许附带本地记忆");
            _aiProbe.Disabled = !_aiEnabled || _aiTest is not null || _aiUsed >= AiLimit;
            _aiSpeech.Disabled = !_aiEnabled;
            _aiMemorySend.Disabled = !_aiShare || !_keepRecall;
            _aiMemorySend.TooltipText = _keepRecall ? "只发送当前角色的近期对话摘要。" : "请先在委托与记忆页开启本地记忆。";
            _aiTitles.Disabled = !_aiEnabled;
            Mark(_aiTitles, _aiSendTitles, "外发行动名");
            _aiStatus.Text = $"{mode} · 已用 {_aiUsed}/{AiLimit} 次 · {_aiNotice}";
        }

        private Uri? AiEndpoint()
        {
            string raw = _aiUrl.Text;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var url) || !url.IsWellFormedOriginalString() ||
                url.Host.Length == 0 || url.UserInfo.Length != 0 || raw.IndexOfAny(['@', '?', '#', '\\']) >= 0 ||
                raw.Any(char.IsWhiteSpace) || string.IsNullOrWhiteSpace(_aiModel.Text) ||
                _aiModel.Text.Any(char.IsControl) || _aiSecret.Text.Any(c => c < '!' || c > '~')) return null;
            if (url.Scheme == Uri.UriSchemeHttps) return url;
            return url.Scheme == Uri.UriSchemeHttp && (url.Host == "localhost" ||
                IPAddress.TryParse(url.IdnHost, out var ip) && IPAddress.IsLoopback(ip)) ? url : null;
        }

        private async Task TestAiConnection()
        {
            if (!_aiEnabled || _aiTest is not null) return;
            using var stop = new CancellationTokenSource();
            _aiTest = stop;
            var reply = await RequestAi([new("user", "Reply OK.")], stop.Token, test: true);
            if (!GodotObject.IsInstanceValid(this)) return;
            _aiTest = null;
            if (!stop.IsCancellationRequested && reply is not null) _aiNotice = "连接成功 · " + _aiNotice;
            RefreshAiConnectionPage();
        }

        private sealed record AiMessage(string role, string content);

        // Main-thread reservation before the first await. Never refund a possibly billed attempt.
        private async Task<string?> RequestAi(AiMessage[] messages, CancellationToken stop, ushort port = 0,
            bool test = false, AgentRequest? agent = null)
        {
            var url = port != 0 ? new Uri($"http://127.0.0.1:{port}/v1/chat/completions") : _aiEnabled ? AiEndpoint() : null;
            if (url is null || stop.IsCancellationRequested) return null;
            string model = port != 0 ? "local" : _aiModel.Text.Trim();
            string secret = port != 0 ? "" : _aiSecret.Text;
            if (!test)
            {
                if (agent is null || !BetaTicketLive(agent.Ticket) || messages[0].role != "system") return null;
                messages[0] = new("system", AgentSystem(agent, messages[0].content));
            }
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { model, stream = false, max_tokens = test ? 8 : 256, messages });
            if (_aiUsed >= AiLimit || body.Length > 16384)
            {
                _aiNotice = "次数用尽或输入过长，未发出";
                RefreshAiConnectionPage();
                return null;
            }
            if (agent is { Channel: not AgentChannel.Dialogue } &&
                !_aiAdviceSent.TryReserve(agent.Ticket.Observed, agent.Channel == AgentChannel.Narration)) return null;
            if (agent is not null) { _agentFeedback.Remove(agent.Channel); _agentSending = true; }
            ++_aiUsed;
            _aiNotice = "已发出 · 用量未知";
            RefreshAiConnectionPage();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
            const int timeoutMs = 8000;
            long started = System.Environment.TickCount64;
            deadline.CancelAfter(timeoutMs);
            string? reply = null;
            string usage = "用量未知";
            try
            {
                using var client = new System.Net.Http.HttpClient(new SocketsHttpHandler {
                    AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ActivityHeadersPropagator = null
                }) { MaxResponseContentBufferSize = 32768 };
                if (secret.Length != 0) client.DefaultRequestHeaders.Authorization = new("Bearer", secret);
                using var content = new ByteArrayContent(body);
                content.Headers.ContentType = new("application/json");
                using var response = await client.PostAsync(url, content, deadline.Token);
                response.EnsureSuccessStatusCode();
                using var envelope = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(deadline.Token),
                    new JsonDocumentOptions { MaxDepth = 16 });
                var root = envelope.RootElement;
                if (root.TryGetProperty("usage", out var meter) && meter.ValueKind == JsonValueKind.Object &&
                    meter.TryGetProperty("total_tokens", out var total) && total.ValueKind == JsonValueKind.Number &&
                    total.TryGetInt32(out int tokens) && tokens > 0) usage = $"上次报告 {tokens} tokens";
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0 &&
                    choices[0].TryGetProperty("message", out var message) && message.TryGetProperty("content", out var value))
                    reply = value.GetString()?.Trim();
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or
                InvalidOperationException or System.IO.IOException or ArgumentException or FormatException)
            { /* Never display provider errors, headers, or response bodies. */ }
            if (stop.IsCancellationRequested || !GodotObject.IsInstanceValid(this)) return null;
            if (agent is not null) _agentSending = false;
            if (deadline.IsCancellationRequested || System.Environment.TickCount64 - started >= timeoutMs ||
                string.IsNullOrEmpty(reply) || secret.Length != 0 && reply.Contains(secret, StringComparison.Ordinal)) reply = null;
            if (reply is null && agent is not null && BetaTicketLive(agent.Ticket)) _agentFeedback[agent.Channel] = AgentCode.Failed;
            _aiNotice = (reply is null ? "失败或超时 · " : "") + usage;
            RefreshAiConnectionPage();
            return reply;
        }
    }
}

namespace EraTW.Next.GEmuera
{
    // One main-thread ledger. A region mutation can change the fingerprint without advancing INPUT.
    internal sealed class AgentCharges
    {
        private readonly System.Collections.Generic.HashSet<(bool, string)> decisions = [];
        private readonly System.Collections.Generic.HashSet<(bool, Guid, long, long, long)> waits = [];

        internal bool Contains(NativeFrame frame, bool narration) => frame.DecisionId is not { Length: > 0 } id ||
            decisions.Contains((narration, id)) ||
            waits.Contains((narration, frame.SessionId, frame.LoadEpoch, frame.ContentEpoch, frame.RequestId));

        internal bool TryReserve(NativeFrame frame, bool narration)
        {
            if (Contains(frame, narration)) return false;
            decisions.Add((narration, frame.DecisionId!));
            waits.Add((narration, frame.SessionId, frame.LoadEpoch, frame.ContentEpoch, frame.RequestId));
            return true;
        }
    }
}
