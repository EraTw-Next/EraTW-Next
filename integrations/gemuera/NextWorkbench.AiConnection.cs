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
        // Only the numeric token preference is durable. The meter belongs to this process.
        private static int _aiUsed;
        private LineEdit _aiUrl = null!, _aiModel = null!, _aiSecret = null!, _aiLimit = null!;
        private Button _aiConnect = null!, _aiSpeech = null!, _aiMemorySend = null!, _aiProbe = null!;
        private Label _aiStatus = null!, _aiBudget = null!;
        private LineEdit _aiWindow = null!;
        private AiTokens _tokens = AiTokens.Estimate;
        private long WindowPreference => _owner._preferences.Current.ContextTokens;
        private string AiModel => _aiModel.Text.Trim();
        private AiWindow NewWindow(string model, int output = AiContext.ReplyTokens) =>
            AiWindow.For(model, WindowPreference, output);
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
                RevokeRecall();
                _aiShare = !_aiShare;
                RefreshAiConnectionPage();
            });
            _aiMemorySend = KeyButton(page, "记忆", 622, 88, 236, 38, () => {
                if (!_aiShare || !_keepRecall) return;
                bool grant = !_aiCarry;
                RevokeRecall();
                if (grant)
                {
                    _recallConsentActor = MemoryActor(_frame);
                    _aiCarry = _recallConsentActor is not null;
                    if (!_aiCarry) ShowBetaMessage("请先选择可确认身份的在场角色。");
                }
                RefreshAiConnectionPage();
            });
            AddLabel(page, "上下文窗口（tokens）", 0, 134, 184, 38, 18, _inkLabels);
            _aiWindow = At(page, new LineEdit { Name = "ContextTokens", AccessibilityName = "上下文窗口（tokens）",
                Text = WindowPreference.ToString(CultureInfo.InvariantCulture), MouseForcePassScrollEvents = false },
                185, 134, 177, 38);
            _aiWindow.TextChanged += _ => RefreshWindow();
            _aiWindow.TextSubmitted += _ => ApplyWindow();
            _aiWindow.FocusExited += () => ApplyWindow();
            KeyButton(page, "恢复默认", 372, 134, 127, 38, () => {
                _aiWindow.Text = PresentationPreferences.DefaultContextTokens.ToString(CultureInfo.InvariantCulture);
                ApplyWindow();
            }, 18);
            KeyButton(page, "离线预检", 509, 134, 157, 38, () => {
                if (ApplyWindow()) OpenAiPreview();
            }, 19).TooltipText = "使用实际业务组装器计算本轮来源与预算。不会发出请求或消耗次数。";
            KeyButton(page, "本地模型与分词", 676, 134, 182, 38, () => {
                if (ApplyWindow()) OpenAiPreview(models: true);
            }, 18);
            _aiBudget = AddLabel(page, "", 0, 176, 858, 50, 17, _mutedLabels, true);
            _aiBudget.Name = "AiTokenBudget";
            _aiBudget.TooltipText = "仅窗口偏好存盘。建议发送候选编号与互动标记，CLI 含角色编号。测试只发 OK 探针。失败和探针也可能计费。";
            _aiProbe = KeyButton(page, "测试连接", 0, 230, 180, 40, () => _ = TestAiConnection());
            KeyButton(page, "停止并撤权", 202, 230, 192, 40, StopAiConnection);
            KeyButton(page, "清空连接与临时对话", 416, 230, 270, 40, () => {
                StopAiConnection();
                _aiSecret.Text = _aiUrl.Text = _aiModel.Text = "";
            });
            _aiTitles = KeyButton(page, "外发行动名", 695, 230, 163, 40, () => {
                if (!_aiEnabled) return;
                CancelBetaAdvice();
                InvalidateAiPreview();
                _aiSendTitles = !_aiSendTitles;
                RefreshAiConnectionPage();
            });
            _aiTitles.TooltipText = "启用后，点击建议时会附带当前行动名称，便于模型按行动内容规划。";
            _aiStatus = AddLabel(page, "", 0, 274, 858, 50, 17, _accentLabels, true);
            page.VisibilityChanged += () => { if (!page.IsVisibleInTree()) _aiTest?.Cancel(); };
        }

        private long TypedWindow
        {
            get
            {
                string value = _aiWindow.Text.Trim().Replace('，', ',');
                if (value.Contains(','))
                {
                    string[] groups = value.Split(',');
                    if (groups[0].Length is < 1 or > 3 || groups.Skip(1).Any(g => g.Length != 3)) return 0;
                    value = string.Concat(groups);
                }
                return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;
            }
        }

        private void RefreshWindow()
        {
            if (_aiBudget is null) return;
            var window = AiWindow.For(AiModel, TypedWindow, AiContext.ReplyTokens);
            _aiBudget.Text = window.Preference <= 0 ? "请输入大于零的整数，尚未更改窗口。" :
                $"{window.Limits} · 有效窗口 {window.Effective:N0}\n" +
                $"预留输出 {window.Output} · 可用输入 {window.Available:N0} · {_tokens.For(window).Method}";
        }

        private bool ApplyWindow()
        {
            long value = TypedWindow;
            if (value == 0) { RefreshWindow(); return false; }
            if (WindowPreference != value)
            {
                CancelBetaAdvice();
                _aiTest?.Cancel();
                InvalidateAiPreview();
                var prefs = _owner._preferences;
                prefs.Update(prefs.Current with { ContextTokens = value });
                _aiNotice = prefs.SavePending ? "窗口仅本次生效" : "窗口已保存";
            }
            _aiWindow.Text = value.ToString(CultureInfo.InvariantCulture);
            RefreshAiConnectionPage();
            return true;
        }

        private void ResetAiConnection()
        {
            RevokeAgentConsent();
            _aiEnabled = _aiShare = _aiSendTitles = false;
            RevokeRecall();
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
            Mark(_aiMemorySend, _aiCarry, _sendFull ? "记忆含完整记录" : "附带本角色摘要");
            _aiProbe.Disabled = !_aiEnabled || _aiTest is not null || _aiUsed >= AiLimit;
            _aiSpeech.Disabled = !_aiEnabled;
            _aiMemorySend.Disabled = !_aiShare || !_keepRecall;
            _aiMemorySend.TooltipText = _keepRecall ? "选取当前角色的较早摘要。完整记录须在委托与记忆页另行授权。" : "请先在委托与记忆页开启本地记忆。";
            _aiTitles.Disabled = !_aiEnabled;
            Mark(_aiTitles, _aiSendTitles, "外发行动名");
            RefreshWindow();
            _aiStatus.Text = $"{mode} · 已用 {_aiUsed}/{AiLimit} 次 · {_aiNotice}\n" +
                "仅手动调用，测试和失败可能计费。发言含角色与本等待近两轮，较早记忆另需授权。";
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
            var job = new AiJob(AiModel, NewWindow(AiModel, AiContext.ProbeTokens), _tokens, null, () => "Reply OK.");
            var reply = await RequestAi(job, stop.Token);
            if (!GodotObject.IsInstanceValid(this)) return;
            _aiTest = null;
            if (!stop.IsCancellationRequested && reply is not null) _aiNotice = "连接成功 · " + _aiNotice;
            RefreshAiConnectionPage();
        }

        private AiJob BusinessJob(AgentRequest request, string task, Func<string> input)
        {
            string model = request.Channel == AgentChannel.Cli ? "local" : AiModel;
            return new(model, NewWindow(model), _tokens, AgentSystem(request, task), input);
        }

        private async Task<string?> RequestAi(AiJob job, CancellationToken stop, AgentRequest? agent = null, ushort port = 0)
        {
            long version = _connectionVersion;
            var url = port != 0 ? new Uri($"http://127.0.0.1:{port}/v1/chat/completions") : _aiEnabled ? AiEndpoint() : null;
            bool Live() => !stop.IsCancellationRequested && GodotObject.IsInstanceValid(this) && IsInsideTree() &&
                version == _connectionVersion && !_owner._privacy && !_owner._closing &&
                job.Window.Preference == WindowPreference && GetWindow().HasFocus() &&
                (agent is null ? _aiTest?.Token == stop && _aiEnabled && job.System is null :
                    job.System is not null && LiveAgentRequest(agent) &&
                    (port == 0 ? _aiEnabled && job.Model == AiModel : _betaLocalPort == port && agent.Channel == AgentChannel.Cli));
            if (url is null || !Live()) return null;

            void Notice(string message)
            {
                _aiNotice = message;
                RefreshAiConnectionPage();
                if (agent is not null) ShowBetaMessage(message);
            }
            if (_aiUsed >= AiLimit) { Notice("次数已用尽，未发出"); return null; }
            AiPrepared prepared;
            try { prepared = await Task.Run(() => AiContext.Prepare(job, stop), stop); }
            catch (OperationCanceledException) { return null; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                System.IO.InvalidDataException or System.IO.IOException or JsonException or OverflowException)
            {
                if (Live()) Notice("本地预检失败，未发出。请检查上下文或本地模型。");
                return null;
            }
            // Resume on the Godot thread. Reserve once, after revalidating the
            // snapshot and immediately before sending those very same bytes.
            if (!Live() || agent is { Vector: true } && !VectorLive(agent)) return null;
            if (prepared.Body is null)
            {
                Notice($"必需输入 {prepared.Used:N0}，可用 {job.Window.Available:N0}。请调整窗口或提示词。\n" + prepared.Sources.TrimEnd());
                return null;
            }
            if (_aiUsed >= AiLimit) { Notice("次数已用尽，未发出"); return null; }
            if (agent is { Channel: not AgentChannel.Dialogue } &&
                !_aiAdviceSent.TryReserve(agent.Ticket.Observed, agent.Channel == AgentChannel.Narration)) return null;
            if (agent is not null) { _agentFeedback.Remove(agent.Channel); _agentSending = true; }
            ++_aiUsed;
            _aiNotice = $"已发出 · 输入预计 {prepared.Used:N0} tokens";
            RefreshAiConnectionPage();

            var result = await PostAi(url, port != 0 ? "" : _aiSecret.Text, prepared.Body, stop);
            if (stop.IsCancellationRequested || !GodotObject.IsInstanceValid(this)) return null;
            if (agent is not null) _agentSending = false;
            if (!Live()) return null;
            if (result.Reply is null)
            {
                if (agent is not null) _agentFeedback[agent.Channel] = AgentCode.Failed;
                Notice(result.Message);
            }
            else { _aiNotice = result.Message; RefreshAiConnectionPage(); }
            return result.Reply;
        }

        private static async Task<(string? Reply, string Message)> PostAi(Uri url, string secret, byte[] body, CancellationToken stop)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
            deadline.CancelAfter(8000);
            try
            {
                using var client = new System.Net.Http.HttpClient(new SocketsHttpHandler {
                    AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ActivityHeadersPropagator = null
                }) { MaxResponseContentBufferSize = 32768 };
                if (secret.Length != 0) client.DefaultRequestHeaders.Authorization = new("Bearer", secret);
                using var content = new ByteArrayContent(body);
                content.Headers.ContentType = new("application/json");
                using var response = await client.PostAsync(url, content, deadline.Token).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
                    return (null, "上游超时，未重发");
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    return (null, "上游限流或配额不足，未重发");
                if (response.StatusCode == HttpStatusCode.RequestEntityTooLarge)
                    return (null, "上游拒绝请求大小，未重发");
                if (!response.IsSuccessStatusCode)
                {
                    string reason = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
                    if (new[] { "context_length_exceeded", "maximum context", "too many tokens", "input token limit",
                        "context window", "max_tokens_exceeded", "上下文超限" }.Any(x => reason.Contains(x, StringComparison.OrdinalIgnoreCase)))
                        return (null, "上游上下文超限，请调低窗口或更换模型。未重发");
                    return (null, $"上游拒绝请求（HTTP {(int)response.StatusCode}），未重发");
                }
                using var envelope = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false),
                    new JsonDocumentOptions { MaxDepth = 16 });
                var root = envelope.RootElement;
                string usage = "用量未知";
                if (root.TryGetProperty("usage", out var meter) && meter.ValueKind == JsonValueKind.Object &&
                    meter.TryGetProperty("total_tokens", out var total) && total.ValueKind == JsonValueKind.Number &&
                    total.TryGetInt64(out long tokens) && tokens > 0) usage = $"上次报告 {tokens} tokens";
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0 &&
                    choices[0].TryGetProperty("message", out var message) && message.TryGetProperty("content", out var value) &&
                    value.GetString()?.Trim() is { Length: > 0 } reply &&
                    (secret.Length == 0 || !reply.Contains(secret, StringComparison.Ordinal)) && !deadline.IsCancellationRequested)
                    return (reply, usage);
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or
                InvalidOperationException or System.IO.IOException or ArgumentException or FormatException)
            { /* No provider text, credential, URL or header in a diagnostic. */ }
            return (null, deadline.IsCancellationRequested ? "请求超时，未重发" : "连接或回包失败，未重发");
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
