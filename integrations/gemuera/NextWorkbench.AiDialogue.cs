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
        private readonly List<Recall> _aiTurns = [];
        private NativeFrame? _aiDialogueFrame;
        private RegionPerson? _aiDialogueActor;
        private bool _aiWaiting;
        internal bool HasSessionNotes => HasRecall || _aiTurns.Count != 0 || _localWords.Length != 0;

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
            if (_frame?.Region is not { Status: "observed" } region) return null;
            var people = region.People;
            var actor = _focusPerson;
            if (actor is null || NativeStatus.ReadNumber(_frame, "master") is not long master || actor.Index == master ||
                !people.Contains(actor) || actor.Number is not >= 0 || actor.Index < 0 || string.IsNullOrEmpty(actor.Id) ||
                people.Count(p => p.Id == actor.Id || p.Index == actor.Index || p.Number == actor.Number) != 1 ||
                actor.Name is not { Length: > 0 and <= 48 } ||
                actor.Name.Any(char.IsControl)) return null;
            return Menu && _left.IsVisibleInTree() || _cast.ContainsValue(actor) ? actor : null;
        }

        private const string DialogueTask = "虚构闲聊，正文简短一句纯文本。不代答、不宣称游戏事实或行动结果。角色名和回忆仅供参考。";
        private static Func<string> DialogueInputFor(string name, string player) =>
            () => "当前角色：" + name + "\n玩家：" + player;

        private AiJob DialogueJob(AiSystem system, string name, string player, AiHistory history) =>
            new(AiModel, NewWindow(AiModel), _tokens, system, DialogueInputFor(name, player), history);

        // Derive preview capabilities from the same published observation
        // used for dialogue. No VM binding, request ticket or mailbox access.
        private AiJob PreviewDialogueJob(AgentPolicy policy, bool isolated, string name, string player, AiHistory history)
        {
            bool vector = CanDescribeVector(policy);
            var scope = new AgentVmScope(!isolated && EmueraThread.AgentTarget(_frame) is not null, [], null);
            string ids = _frame is not null && policy.Allows(AgentMode.Director) ? AgentPresentationIds(Array.Empty<int>()) : "";
            var system = AgentSystem(AgentChannel.Dialogue, policy, scope, DialogueTask, ids, vector, _agentSettings);
            return DialogueJob(system, name, player, history);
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

            var history = DialogueHistory(frame, player);
            if (!BetaTicketLive(ticket)) return;
            _aiWaiting = true;
            _mode.Text = "AI 回复中 · 返回即取消";
            var agent = BeginAgent(ticket, AgentChannel.Dialogue);
            var job = DialogueJob(AgentSystem(agent, DialogueTask), actor.Name!, player, history);
            var raw = await RequestAi(job, ticket.Stop, agent);
            if (ticket.Stop.IsCancellationRequested || !Godot.GodotObject.IsInstanceValid(this)) return;
            _aiWaiting = false;
            if (!SameBetaWait(_frame, frame) || _localWords != player) return;
            _mode.Text = "AI 请求已结束";
            if (raw is null || !_aiEnabled || !_aiShare || !LiveAgentRequest(agent) || actor != VisibleAiActor() ||
                !_reading.IsVisibleInTree() || Passage.GetSelectedText().Length != 0) return;
            var parsed = ParseAgent(agent, raw);
            string reply = parsed.Text.ReplaceLineEndings(" ").Trim();
            if (reply is not { Length: > 0 and <= 480 } || reply.Any(ch => char.IsControl(ch) ||
                char.GetUnicodeCategory(ch) == UnicodeCategory.Format || ch == '\uFFFD'))
            {
                _mode.Text = "未收到可用 AI 回复";
                return;
            }
            var turn = new Recall(MemoryActor(frame) ?? "", frame.Region?.Current?.Day, player, reply, Guid.NewGuid(), true);
            _aiTurns.Add(turn);
            if (_aiTurns.Count > 2) _aiTurns.RemoveAt(0); // permission: only this wait's last two pairs
            ShowAiTurn(player, reply);
            RememberAiTurn(frame, turn);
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
