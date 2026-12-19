#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private sealed record Recall(string Actor, long? Day, string Player, string Reply);
        private sealed record SavedRecall(Guid Branch, long Ordinal, string Revision, long Written, Recall[] Lines);
        private readonly List<Recall> _recall = [];
        private (Guid Session, long Content, long Load) _recallBranch;
        private bool _keepRecall, _saveRecall;
        private string? _recallConsentActor;
        private Button _localRecall = null!, _slotRecall = null!, _seeRecall = null!;
        private Label _recallNote = null!;
        private (int Slot, string Path)? _attachedRecall;

        private void BuildAiMemoryPage(Control page)
        {
            _localRecall = KeyButton(page, "本地记忆", 0, 0, 182, 38, () => {
                CancelAiDialogue();
                _keepRecall = !_keepRecall;
                if (!_keepRecall) { _saveRecall = _aiCarry = false; _recall.Clear(); }
                RefreshAiMemoryPage();
                RefreshAiConnectionPage();
            });
            _slotRecall = KeyButton(page, "随手动档保留", 190, 0, 220, 38, () => {
                _saveRecall = !_saveRecall;
                RefreshAiMemoryPage();
            });
            _seeRecall = KeyButton(page, "查看本角色", 420, 0, 156, 38, () => {
                var lines = ActorRecalls(_frame).Select(t => $"{DayOf(t)}\n我　{t.Player}\nAI　{t.Reply}");
                OpenReport("私人记忆 · 非游戏事实", string.Join("\n\n", lines));
            });
            KeyButton(page, "清空本局与关联槽记忆", 584, 0, 272, 38, ClearAiMemory);
            _recallNote = AddLabel(page, "", 0, 46, 854, 36, 18, _accentLabels);
            AddLabel(page, "仅记录已回复的闲聊。手动档记忆在本机明文另存，读取前须开启；外发另需 AI 页授权。",
                0, 87, 854, 35, 17, _mutedLabels);
            RefreshAiMemoryPage();
        }

        private void RefreshAiMemoryPage()
        {
            _localRecall.Text = _keepRecall ? "本地记忆 · 开" : "本地记忆 · 关";
            _slotRecall.Disabled = !_keepRecall || !EmueraThread.instance.NextHasCheckpointProfile;
            _slotRecall.Text = _saveRecall ? "随手动档保留 · 开" : "随手动档保留 · 关";
            _seeRecall.Disabled = _frame is null || !ActorRecalls(_frame).Any();
            _recallNote.Text = $"本分支 {_recall.Count} / 40 轮 · " + (_attachedRecall is { } attached ? $"关联槽 {attached.Slot:00}" : "未关联手动槽") +
                " · 关闭本地记忆清空会话，不删除已保存的副本。";
        }

        private static (Guid, long, long) RecallBranch(NativeFrame f) => (f.SessionId, f.ContentEpoch, f.LoadEpoch);

        private void ObserveAiMemory(NativeFrame frame)
        {
            if (_recallBranch == RecallBranch(frame)) return;
            CancelAiDialogue();
            _recallBranch = RecallBranch(frame);
            _recall.Clear();
            _attachedRecall = null;
            _recallConsentActor = null;
            _aiCarry = false;
            RefreshAiConnectionPage();
        }

        private string? MemoryActor(NativeFrame frame)
        {
            if (!_keepRecall || _recallBranch != RecallBranch(frame) || !SameBetaWait(_frame, frame) ||
                VisibleAiActor() is not { Number: long number, Name: { Length: > 0 } name } actor) return null;
            return $"{actor.Index}:{number}:{name}";
        }

        private IEnumerable<Recall> ActorRecalls(NativeFrame frame) => MemoryActor(frame) is string actor
            ? _recall.Where(item => item.Actor == actor) : [];

        private static string DayOf(Recall t) => t.Day is long day ? $"第{day}日" : "未记录日期";

        private string AiMemoryContext(NativeFrame frame)
        {
            if (!_aiCarry || !_aiShare || !_aiEnabled || _recallConsentActor is null ||
                MemoryActor(frame) != _recallConsentActor) return "";
            return string.Join("\n", ActorRecalls(frame).TakeLast(3).Select(t => $"{DayOf(t)} 我：{t.Player} AI：{t.Reply}"));
        }

        private void RememberAiTurn(NativeFrame frame, string player, string reply)
        {
            if (MemoryActor(frame) is not string actor) return;
            static string Short(string text) => string.Concat(text.ReplaceLineEndings(" ").EnumerateRunes().Take(60));
            _recall.Add(new(actor, frame.Region?.Current?.Day, Short(player), Short(reply)));
            if (_recall.Count > 40) _recall.RemoveAt(0);
        }

        private void ClearAiMemory()
        {
            CancelAiDialogue();
            _aiCarry = false;
            _recall.Clear();
            try
            {
                if (_attachedRecall is { } attached) File.Delete(attached.Path);
                _attachedRecall = null;
                ShowBetaMessage("本局与当前关联槽的私人记忆已清空，游戏存档不变。");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { ShowBetaMessage("本局记忆已清空；磁盘副本无法删除。"); }
            RefreshAiMemoryPage();
            RefreshAiConnectionPage();
        }

        // The gallery blocks dialogue while the VM owns the request. Attach only after
        // a successful manual operation. Never import from an automatic or previous slot.
        internal void CompleteRecall(int slot, bool reading, CheckpointNode node, DateTime written)
        {
            if (reading)
            {
                if (NextBridge.Latest is not { } live || live.LastLoadedSlot != slot) return;
                ObserveAiMemory(live);
            }
            if (!_saveRecall || !_keepRecall || node.Branch == Guid.Empty ||
                node.ContentRevision.Length != 64 || !node.ContentRevision.All(Uri.IsHexDigit)) return;
            // Two different content builds or independent save branches can both have slot 01.
            // A failed read must never attach the other branch's file to the clear button.
            string name = $"conversation-{node.ContentRevision}-{node.Branch:N}-{slot}.json";
            try
            {
                string path = ProjectSettings.GlobalizePath(PlayerSettingPath(name));
                if (new FileInfo(path).LinkTarget is not null) return;
                if (reading)
                {
                    var file = new FileInfo(path);
                    if (!file.Exists || file.Length > 131072 || file.LinkTarget is not null) return;
                    var saved = JsonSerializer.Deserialize<SavedRecall>(File.ReadAllBytes(path));
                    if (saved is not { Lines.Length: <= 40 } || saved.Branch != node.Branch ||
                        saved.Ordinal != node.Ordinal || saved.Revision != node.ContentRevision ||
                        saved.Written != written.Ticks || saved.Lines.Any(t => t is not {
                            Actor.Length: > 0 and <= 128, Player.Length: <= 120, Reply.Length: <= 120 })) return;
                    _recall.Clear();
                    _recall.AddRange(saved.Lines);
                    _attachedRecall = (slot, path);
                    return;
                }
                var data = new SavedRecall(node.Branch, node.Ordinal, node.ContentRevision, written.Ticks, _recall.ToArray());
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var stream = File.Open(temp, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None))
                        JsonSerializer.Serialize(stream, data);
                    File.Move(temp, path, true);
                    _attachedRecall = (slot, path);
                }
                finally { File.Delete(temp); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            { ShowBetaMessage("游戏存读档已完成，独立的私人记忆未能同步。"); }
        }
    }
}
