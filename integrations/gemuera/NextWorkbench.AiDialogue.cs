#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private readonly List<AiMessage> _aiTurns = [];
        private NativeFrame? _aiDialogueFrame;
        private RegionPerson? _aiDialogueActor;
        private bool _aiWaiting;
        internal bool HasSessionNotes => _recall.Count != 0 || _aiTurns.Count != 0 || _localWords.Length != 0;

        private void CancelAiDialogue()
        {
            if (HoldAgentRedraw(dialogue: true)) return;
            CancelBetaAdvice();
            _aiTest?.Cancel();
            _aiTurns.Clear();
            _agentFeedback.Remove(AgentChannel.Dialogue);
            _aiDialogueActor = null;
            if (_aiDialogueFrame is null) return;
            _aiDialogueFrame = null;
            if (_localWords.Length == 0) return;
            _localWords = "";
            DisplayPassage();
            RevealPassage();
        }

        private RegionPerson? VisibleAiActor()
        {
            if (_frame.Region is not { } region) return null;
            var people = region.People;
            var actor = _focusPerson;
            if (actor is null || NativeStatus.ReadNumber(_frame, "master") is not long master || actor.Index == master ||
                !people.Contains(actor) || actor.Number is null || people.Count(p => p.Id == actor.Id) != 1 ||
                actor.Name is not { Length: > 0 and <= 48 } ||
                actor.Name.Any(char.IsControl)) return null;
            return Menu && _left.IsVisibleInTree() || _cast.ContainsValue(actor) ? actor : null;
        }

        // Only validated prose enters the private transcript. Commands have a separate authority gate.
        private async Task RequestAiDialogue(string player)
        {
            var actor = VisibleAiActor();
            if (!_aiEnabled || !_aiShare || actor is null || actor != _dialogueRecipient ||
                CaptureBetaAdvice(dialogue: true) is not { } ticket) return;
            var frame = ticket.Observed;
            if (_aiDialogueFrame is not { } previous || !SameBetaWait(frame, previous) ||
                previous.InputControl != frame.InputControl || _aiDialogueActor != actor) _aiTurns.Clear();
            if (_aiDialogueActor != actor) _agentFeedback.Remove(AgentChannel.Dialogue);
            _aiDialogueFrame = frame;
            _aiDialogueActor = actor;

            var messages = new List<AiMessage> {
                new("system", "虚构闲聊，正文简短一句纯文本。不代答、不宣称游戏事实或行动结果。角色名和回忆仅供参考。")
            };
            string memory = _aiCarry ? AiMemoryContext(frame) : "";
            string context = "当前角色：" + actor.Name;
            if (memory is { Length: > 0 and <= 512 }) context += "\n回忆：" + memory;
            messages.AddRange(_aiTurns);
            messages.Add(new("user", context + "\n玩家：" + player));
            if (!BetaTicketLive(ticket)) return;
            _aiWaiting = true;
            _mode.Text = "AI 回复中 · 返回即取消";
            var agent = BeginAgent(ticket, AgentChannel.Dialogue);
            var raw = await RequestAi(messages.ToArray(), ticket.Stop, agent: agent);
            if (ticket.Stop.IsCancellationRequested || !Godot.GodotObject.IsInstanceValid(this)) return;
            _aiWaiting = false;
            if (!SameBetaWait(_frame, frame) || _localWords != player) return;
            _mode.Text = "AI 请求已结束";
            if (!_aiEnabled || !_aiShare || !BetaTicketLive(ticket) || actor != VisibleAiActor() ||
                !_reading.IsVisibleInTree() || Passage.GetSelectedText().Length != 0) return;
            var parsed = ParseAgent(agent, raw);
            string reply = parsed.Text.ReplaceLineEndings(" ").Trim();
            if (reply is not { Length: > 0 and <= 480 } || reply.Any(ch => char.IsControl(ch) ||
                char.GetUnicodeCategory(ch) == UnicodeCategory.Format || ch == '\uFFFD'))
            {
                _mode.Text = "未收到可用 AI 回复";
                return;
            }
            _aiTurns.Add(new("user", player));
            _aiTurns.Add(new("assistant", reply));
            if (_aiTurns.Count > 4) _aiTurns.RemoveRange(0, 2);
            ShowAiTurn(player, reply);
            RememberAiTurn(frame, player, reply);
            await DispatchAgent(agent, parsed);
        }

        private void ShowAiTurn(string player, string reply)
        {
            _mode.Text = "AI 闲聊 · 非游戏事实";
            _hint.Text = (_useTab ? "Tab" : "点意图") + " 继续发言\n未提交游戏输入";
            // ScrollBody disables BBCode. Never insert into the native transcript or the story string.
            Passage.Text = "我　" + player + "\nAI　" + reply;
        }
    }
}
