#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private sealed record SavedRecall(Guid Branch, long Ordinal, string Revision, long Written, Recall[] Lines, int Version = 1);
        // Full records are opt-in and partitioned at acquisition. The original
        // short-term policy remains available without widening its retention.
        // The tail carries references to the same events, not another transcript.
        // Without full permission its only projection is the original short summary.
        private const int SummaryLimit = 40;
        private ImmutableList<Recall> _summaries = [];
        private ImmutableDictionary<string, ImmutableList<Recall>> _full = ImmutableDictionary<string, ImmutableList<Recall>>.Empty;
        private (Guid Session, long Content, long Load) _recallBranch;
        private bool _keepRecall, _saveRecall, _keepFull, _sendFull;
        private string? _recallConsentActor;
        private Button _localRecall = null!, _slotRecall = null!, _seeRecall = null!, _longRecall = null!, _shareFull = null!;
        private Label _recallNote = null!;
        private (int Slot, string Path)? _attachedRecall;
        private CancellationTokenSource? _recallIo;
        private LocalEmbedding? _embedding;
        private LocalEmbedding Embedding =>
            _embedding ??= new LocalEmbedding(ProjectSettings.GlobalizePath("res://Next/media/yuan"));
        private MemoryIndex? _index;

        private void ReleaseEmbedding()
        {
            _index = null;
            var encoder = _embedding;
            _embedding = null;
            // In-flight ORT runs are canceled first. Never wait on a native
            // session or its worker lock from the frame / audio thread.
            if (encoder is not null) _ = Task.Run(encoder.Dispose);
        }

        private RiverFix? _calibration;
        private bool HasRecall => _summaries.Count != 0 || !_full.IsEmpty;

        private void BuildAiMemoryPage(Control page)
        {
            _localRecall = KeyButton(page, "本地记忆", 0, 0, 166, 36, () => {
                RevokeRecall();
                _keepRecall = !_keepRecall;
                if (!_keepRecall)
                {
                    _saveRecall = _keepFull = false;
                    ForgetSession();
                    ReleaseEmbedding();
                }
                RefreshAiMemoryPage();
                RefreshAiConnectionPage();
            }, 17);
            _slotRecall = KeyButton(page, "随手动档保留", 174, 0, 196, 36, () => {
                _saveRecall = !_saveRecall;
                if (!_saveRecall) _recallIo?.Cancel();
                RefreshAiMemoryPage();
            }, 17);
            _seeRecall = KeyButton(page, "查看本角色", 378, 0, 155, 36, () => _ = ShowRecalls(), 17);
            KeyButton(page, "清空本局与关联槽记忆", 541, 0, 314, 36, ClearAiMemory, 17);
            _longRecall = KeyButton(page, "本地完整留存", 0, 42, 230, 36, () => {
                RevokeRecall();
                _recallIo?.Cancel();
                _keepFull = !_keepFull;
                if (!_keepFull)
                {
                    _summaries = _summaries.ConvertAll(Summarize);
                    _full = _full.Clear();
                }
                RefreshAiMemoryPage();
                RefreshAiConnectionPage();
            }, 17);
            _longRecall.TooltipText = "开启后保存后续完整对话，不限轮数。关闭即移除本局完整记录，已存手动档副本需单独清空。";
            _shareFull = KeyButton(page, "允许外发本角色完整记录", 238, 42, 298, 36, () => {
                if (!_keepFull || !_aiCarry || _recallConsentActor is null || MemoryActor(_frame) != _recallConsentActor) return;
                CancelAiDialogue();
                _sendFull = !_sendFull;
                ClearMemoryIndex();
                RefreshAiMemoryPage();
                RefreshAiConnectionPage();
            }, 17);
            _shareFull.TooltipText = "需要先在 AI 连接页允许附带本地记忆。只对本分支、本次连接和已选择的角色生效。";
            _recallNote = AddLabel(page, "", 544, 42, 310, 36, 16, _accentLabels);
            AddLabel(page, "仅记录已回复的闲聊。普通记忆留 40 轮摘要。完整留存与外发分别授权，手动档另存本机明文。\n关闭本地记忆清空本局，已保存的副本不变。关闭完整留存会移除本局完整记录。",
                0, 82, 856, 52, 16, _mutedLabels, true);
            page.TreeExiting += () =>
            {
                _recallIo?.Cancel();
                _preview?.Cancel();
                _aiTest?.Cancel();
                ReleaseEmbedding();
            };
            RefreshAiMemoryPage();
        }

        private async Task ShowRecalls()
        {
            if (MemoryActor(_frame) is not string actor) return;
            long generation = _connectionVersion;
            var turns = ForActor(actor, _keepFull);
            var frame = _frame;
            string report = await Task.Run(() => string.Join("\n\n", turns.Select(t =>
                $"{(t.Full ? "原记录" : "摘要")} · {(t.Day is long day ? $"第{day}日" : "日期未知")}\n玩家说法　{t.Player}\nAI 闲聊　{t.Reply}")));
            if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !_owner._privacy &&
                _seeRecall.IsVisibleInTree() && generation == _connectionVersion && MemoryActor(frame) == actor)
                OpenReport("私人记忆 · 非游戏事实", report);
        }

        private void RefreshAiMemoryPage()
        {
            if (_localRecall is null) return;
            _localRecall.Text = _keepRecall ? "本地记忆 · 开" : "本地记忆 · 关";
            _slotRecall.Disabled = !_keepRecall || !HasCheckpointProfile;
            _slotRecall.Text = _saveRecall ? "随手动档保留 · 开" : "随手动档保留 · 关";
            _longRecall.Disabled = !_keepRecall;
            _longRecall.Text = _keepFull ? "本地完整留存 · 开" : "本地完整留存 · 关";
            _shareFull.Disabled = !_keepFull || !_aiCarry || _recallConsentActor is null || MemoryActor(_frame) != _recallConsentActor;
            _shareFull.Text = "外发本角色完整记录 · " + (_sendFull ? "开" : "关");
            int count = MemoryActor(_frame) is string key ? ForActor(key, _keepFull).Count : 0;
            _seeRecall.Disabled = count == 0;
            _recallNote.Text = $"本角色 {count} 轮 · " + (_attachedRecall is { } slot ? $"关联槽 {slot.Slot:00}" : "未关联手动槽");
        }

        private static (Guid, long, long) RecallBranch(NativeFrame f) => (f.SessionId, f.ContentEpoch, f.LoadEpoch);

        private void ClearMemoryIndex()
        {
            _index = null;
            _calibration = null;
            InvalidateAiPreview();
        }

        private void RevokeRecall()
        {
            _aiCarry = _sendFull = false;
            _recallConsentActor = null;
            ClearMemoryIndex();
            CancelAiDialogue();
        }

        private void ForgetSession()
        {
            _recallIo?.Cancel();
            _summaries = [];
            _full = _full.Clear();
        }

        private void ObserveAiMemory(NativeFrame frame)
        {
            if (_recallBranch == RecallBranch(frame)) return;
            bool retirePreview = _recallBranch != default && _preview != null;
            RevokeRecall();
            _recallBranch = RecallBranch(frame);
            ForgetSession();
            _attachedRecall = null;
            // A preview captures its original speaker and branch. Invalidate
            // the whole child panel without discarding the author's document.
            if (retirePreview)
            {
                DismissAiPreview();
                _owner._overlays.Closed(UiLayer.Search);
            }
            else RefreshAiConnectionPage();
        }

        private string? MemoryActor(NativeFrame? frame)
        {
            if (!_keepRecall || frame is null || _recallBranch != RecallBranch(frame) || !SameBetaWait(_frame, frame) ||
                VisibleAiActor() is not { Number: long number, Name: { Length: > 0 } name } actor) return null;
            return $"{actor.Index}:{number}:{name}";
        }

        private static Recall Summarize(Recall turn)
        {
            if (!turn.Full) return turn;
            static string Short(string value) => string.Concat(value.EnumerateRunes().Take(60)).ReplaceLineEndings(" ");
            return turn with { Full = false, Player = Short(turn.Player), Reply = Short(turn.Reply) };
        }

        private ImmutableList<Recall> ForActor(string actor, bool includeFull)
        {
            var allowed = _summaries.FindAll(t => t.Actor == actor);
            if (!includeFull) return allowed.ConvertAll(Summarize);
            var older = allowed.FindAll(t => !t.Full);
            return _full.TryGetValue(actor, out var lines) ? lines.InsertRange(0, older) : older;
        }

        private ImmutableList<Recall> AuthorizedMemory(NativeFrame frame)
        {
            if (!_aiCarry || !_aiShare || !_aiEnabled || _recallConsentActor is not string actor ||
                MemoryActor(frame) != actor) return [];
            return ForActor(actor, _keepFull && _sendFull);
        }

        private AiHistory DialogueHistory(NativeFrame frame, string player, bool review = false, RiverFix? proposed = null)
        {
            Recall[] recent = _aiShare && _aiDialogueFrame is { } previous && SameBetaWait(frame, previous) &&
                _aiDialogueActor == VisibleAiActor() ? _aiTurns.ToArray() : [];
            var allowed = AuthorizedMemory(frame);
            if (allowed.IsEmpty) return new(recent, null);
            var index = _index ??= new MemoryIndex(Embedding);
            var fix = proposed ?? _calibration;
            return new(recent, stop => index.Select(allowed, player, fix, review, stop));
        }

        private void RememberAiTurn(NativeFrame frame, Recall turn)
        {
            if (MemoryActor(frame) is not string actor || actor != turn.Actor) return;
            if (_keepFull)
                _full = _full.SetItem(actor, _full.GetValueOrDefault(actor, ImmutableList<Recall>.Empty).Add(turn));
            _summaries = _summaries.Add(_keepFull ? turn : Summarize(turn));
            // The worker retires individual entries against the next immutable
            // visible snapshot. Sliding the summary window must not re-encode it.
            if (_summaries.Count > SummaryLimit) _summaries = _summaries.RemoveAt(0);
        }

        private void ClearAiMemory()
        {
            RevokeRecall();
            ForgetSession();
            ReleaseEmbedding();
            try
            {
                if (_attachedRecall is { } attached)
                {
                    if (new FileInfo(attached.Path).LinkTarget is not null) throw new IOException();
                    File.Delete(attached.Path);
                }
                _attachedRecall = null;
                ShowBetaMessage("本局与当前关联槽的私人记忆已清空，游戏存档不变。");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { ShowBetaMessage("本局记忆已清空，磁盘副本无法删除。"); }
            RefreshAiMemoryPage();
            RefreshAiConnectionPage();
        }

        // This is called only after a successful current manual slot operation.
        // Checkpoint data remains untouched. Epoch, content, branch, ordinal and
        // exact write stamp must all agree before exposing a sidecar.
        internal void CompleteRecall(int slot, bool reading, CheckpointNode node, DateTime written)
        {
            if (NextBridge.Latest is not { } live || reading && live.LastLoadedSlot != slot) return;
            if (reading) ObserveAiMemory(live);
            if (!_saveRecall || !_keepRecall || _recallBranch != RecallBranch(live) || node.Branch == Guid.Empty ||
                node.ContentRevision.Length != 64 || !node.ContentRevision.All(Uri.IsHexDigit)) return;
            string name = $"conversation-{node.ContentRevision}-{node.Branch:N}-{slot}.json";
            _recallIo?.Cancel();
            _ = SyncRecall(ProjectSettings.GlobalizePath(PlayerSettingPath(name)), slot, reading, node, written);
        }

        private async Task SyncRecall(string path, int slot, bool reading, CheckpointNode node, DateTime written)
        {
            using var stop = new CancellationTokenSource();
            _recallIo = stop;
            var branch = _recallBranch;
            bool full = _keepFull;
            var summaries = _summaries;
            var archive = _full;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool Current() => !stop.IsCancellationRequested && _recallIo == stop && GodotObject.IsInstanceValid(this) &&
                IsInsideTree() && _saveRecall && _keepRecall && branch == _recallBranch && full == _keepFull &&
                NextBridge.Latest is { } live && RecallBranch(live) == branch;
            try
            {
                if (new FileInfo(path).LinkTarget is not null) return;
                if (reading)
                {
                    if (!File.Exists(path)) return;
                    var loaded = await Task.Run(() => ReadRecall(path, node, written, full, stop.Token), stop.Token);
                    if (!Current() || !ReferenceEquals(summaries, _summaries) || !ReferenceEquals(archive, _full)) return;
                    RevokeRecall();
                    _summaries = loaded.Short;
                    _full = loaded.Full;
                }
                else
                {
                    await Task.Run(() =>
                    {
                        // Store each event once. Keep the global short tail in original
                        // order, including full events also available via the actor map.
                        var tail = summaries.Select(t => t.Id).ToHashSet();
                        var lines = archive.Values.SelectMany(rows => rows).Where(t => !tail.Contains(t.Id))
                            .Concat(summaries).ToArray();
                        stop.Token.ThrowIfCancellationRequested();
                        var data = new SavedRecall(node.Branch, node.Ordinal, node.ContentRevision, written.Ticks, lines, 2);
                        using var stream = File.Open(temp, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None);
                        JsonSerializer.Serialize(stream, data);
                    }, stop.Token);
                    if (!Current() || new FileInfo(path).LinkTarget is not null) return;
                    File.Move(temp, path, true);
                }
                _attachedRecall = (slot, path);
                RefreshAiMemoryPage();
                RefreshAiConnectionPage();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                if (Current()) ShowBetaMessage("游戏存读档已完成，独立的私人记忆未能同步。");
            }
            finally
            {
                if (_recallIo == stop) _recallIo = null;
                if (!reading)
                {
                    try { File.Delete(temp); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }
        }

        private static (ImmutableList<Recall> Short, ImmutableDictionary<string, ImmutableList<Recall>> Full)
            ReadRecall(string path, CheckpointNode node, DateTime written, bool keepFull, CancellationToken stop)
        {
            using var stream = File.OpenRead(path);
            var data = JsonSerializer.Deserialize<SavedRecall>(stream);
            if (data is not { Lines: not null, Version: 1 or 2 } || data.Branch != node.Branch ||
                data.Ordinal != node.Ordinal || data.Revision != node.ContentRevision ||
                data.Written != written.Ticks) throw new InvalidDataException();
            var summaries = ImmutableList.CreateBuilder<Recall>();
            var full = ImmutableDictionary.CreateBuilder<string, ImmutableList<Recall>>();
            var seen = new HashSet<Guid>();
            int tail = Math.Max(0, data.Lines.Length - SummaryLimit);
            for (int i = 0; i < data.Lines.Length; ++i)
            {
                stop.ThrowIfCancellationRequested();
                var row = data.Lines[i];
                if (row is not { Actor.Length: > 0 and <= 128, Player.Length: > 0, Reply.Length: > 0 and <= 480 } ||
                    data.Version == 1 && row.Full || !row.Full && (row.Player.Length > 120 || row.Reply.Length > 120) ||
                    data.Version == 2 && (row.Id == Guid.Empty || !seen.Add(row.Id))) throw new InvalidDataException();
                if (i >= tail)
                    summaries.Add(data.Version == 1 ? row with { Id = Guid.NewGuid() } : keepFull ? row : Summarize(row));
                else if (!row.Full) throw new InvalidDataException();
                if (row.Full && keepFull)
                {
                    if (!full.TryGetValue(row.Actor, out var lines)) lines = [];
                    full[row.Actor] = lines.Add(row);
                }
            }
            return (summaries.ToImmutable(), full.ToImmutable());
        }
    }
}
