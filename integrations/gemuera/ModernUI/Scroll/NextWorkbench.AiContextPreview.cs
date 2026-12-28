#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        // Isolated author rows never enter the session book. Filter metadata
        // before interpreting any body, recording any tag or constructing a graph.
        private sealed class DraftIndex(LocalEmbedding encoder)
        {
            private readonly MemoryIndex _index = new(encoder);
            private List<Recall> _last = [];

            internal AiHistory Select(string branch, string actor, int through, string rows, string question, RiverFix? fix) =>
                new([], stop =>
                {
                    var visible = new List<Recall>();
                    using var reader = new StringReader(rows);
                    for (int i = 0; i < through && reader.ReadLine() is { } row; ++i)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (string.IsNullOrWhiteSpace(row)) continue;
                        string[] parts = row.Split('|', 4);
                        if (parts.Length != 4) throw new InvalidDataException();
                        if (parts[0].Trim() != branch || parts[1].Trim() != actor) continue;
                        if (string.IsNullOrWhiteSpace(parts[2]) || string.IsNullOrWhiteSpace(parts[3])) throw new InvalidDataException();
                        visible.Add(new(actor, null, parts[2].Trim(), parts[3].Trim(), Full: true));
                    }
                    // One identity per visible event, including repeated text.
                    // Editing a row replaces only its own identity. A change of
                    // scope or consent discards this whole page-local index.
                    lock (_index)
                    {
                        stop.ThrowIfCancellationRequested();
                        for (int i = 0; i < visible.Count; ++i)
                        {
                            var row = visible[i];
                            visible[i] = i < _last.Count && row.Player == _last[i].Player && row.Reply == _last[i].Reply
                                ? _last[i] : row with { Id = Guid.NewGuid() };
                        }
                        _last = visible;
                        return _index.Select(visible, question, fix, true, stop);
                    }
                });
        }

        private void BuildContextPreview(AiPreview panel, bool author)
        {
            var page = panel.Body;
            var speaker = VisibleAiActor();
            bool isolated = author || speaker is null;
            bool grant = true;
            var switcher = AiPreview.Row(page);
            var editor = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            editor.AddThemeConstantOverride("separation", 8);
            page.AddChild(editor);
            var source = AiPreview.Note(switcher, "", "FolioValue");
            Button? toggle = null, consent = null;
            var identity = AiPreview.Row(editor);
            var branch = AiPreview.Field(identity, "分支代号");
            var actor = AiPreview.Field(identity, "角色代号或名称");
            var through = AiPreview.Field(identity, "读至第几行 · 空为全部");
            var guide = AiPreview.Note(editor, "每行：分支 | 角色代号 | 玩家说法 | AI 闲聊。标签须为原话中的「词」、书名号、引号或 #词。");
            var draft = panel.Text(editor, "仅限非私密草稿 · 每行一个独立事件 · 不保存", 116);
            var question = panel.Text(editor, "输入本轮发言，按下方按钮进行本地业务预检", 68);
            if (!isolated && _aiShare && DialogueAudienceMatches(speaker!))
                question.Text = DialogueInput.Text;
            var relation = AiPreview.Row(editor);
            var from = AiPreview.Field(relation, "RiverFix 来源标签");
            var to = AiPreview.Field(relation, "目标标签");
            var weight = AiPreview.Field(relation, "权重 −1 至 2");
            var about = AiPreview.Note(editor, "单条校准 · 正值增强已有归属，负值只在精确焦点下反证。先预检，再确认。");
            var actions = AiPreview.Row(page);
            var report = panel.Text(page, "预算、来源与选择依据将显示在这里，不显示历史原文。", 166, true);
            report.Name = "AiPreflightReport";
            RiverFix? local = null, pending = null;
            DraftIndex? draftIndex = null;
            var run = AiPreview.Key(actions, "离线预检");
            var cancel = AiPreview.Key(actions, "取消");
            var apply = AiPreview.Key(actions, "确认校准");
            var undo = AiPreview.Key(actions, "撤销校准");
            run.Pressed += () => _ = Preview();
            cancel.Pressed += () => { Reset(); panel.Status.Text = "已取消，无外发。"; };
            apply.Pressed += () =>
            {
                if (pending is null || !author || !Active()) return;
                if (isolated) local = pending;
                else { _calibration = pending; InvalidateAiPreview(); }
                Reset();
                from.Clear(); to.Clear(); weight.Clear();
                panel.Status.Text = isolated ? "本页草稿校准已生效，关闭即丢弃。" : "仅本角色的当前授权内生效，撤权即失效。";
                _ = Preview();
            };
            undo.Pressed += () =>
            {
                if (!Active()) return;
                if (isolated) local = null;
                else { _calibration = null; InvalidateAiPreview(); }
                Reset();
                from.Clear(); to.Clear(); weight.Clear();
                _ = Preview();
            };
            var clear = AiPreview.Key(actions, "清空草稿", () => { draft.Clear(); DropDraft(); });
            var detail = AiPreview.Key(actions, "仅看结果");
            detail.Pressed += () =>
            {
                editor.Visible = !editor.Visible;
                detail.Text = editor.Visible ? "仅看结果" : "显示输入";
                if (!editor.Visible) report.ScrollVertical = 0;
            };
            bool Active() => _preview == panel && !_owner._privacy && (isolated ? grant :
                speaker is not null && speaker == VisibleAiActor() && _aiCarry &&
                _recallConsentActor is not null && MemoryActor(_frame) == _recallConsentActor);

            void Reset()
            {
                panel.Cancel();
                report.Clear();
                pending = null;
                apply.Disabled = true;
                undo.Disabled = (isolated ? local : _calibration) is null;
                cancel.Disabled = true;
                run.Disabled = false;
                panel.Status.Text = "本地预检 · 不联网、不计次、不写入游戏";
            }

            void DropDraft()
            {
                draftIndex = null;
                local = null;
                Reset();
            }

            void RefreshScope()
            {
                bool manual = isolated && author;
                DropDraft();
                if (!grant && !_keepRecall) ReleaseEmbedding();
                branch.Visible = through.Visible = draft.Visible = guide.Visible = clear.Visible = manual;
                identity.Visible = isolated;
                relation.Visible = about.Visible = apply.Visible = undo.Visible = author;
                if (consent is not null)
                {
                    consent.Visible = manual;
                    consent.Text = grant ? "撤回草稿授权" : "允许读取草稿";
                }
                if (toggle is not null) toggle.Text = isolated ? "切到当前角色" : "切到隔离草稿";
                Describe();
            }

            void Describe()
            {
                string mode = _agentSettings.Mode == AgentMode.Director ? "导演" :
                    _agentSettings.Mode == AgentMode.Developer ? "开发" : "纯文本";
                source.Text = $"{mode} · {(isolated ? "隔离草稿" : "当前可见角色")} · " +
                    (string.IsNullOrWhiteSpace(_agentSettings.Addon) ? "默认附加词" : "自定义附加词") +
                    " · " + (isolated && !grant ? "草稿未授权" : _embedding?.Status ?? "内置 Yuan · 按需加载");
            }

            if (author)
            {
                toggle = AiPreview.Key(switcher, "", () => { isolated = !isolated; RefreshScope(); });
                toggle.Disabled = speaker is null || !_aiCarry || !_aiShare;
                toggle.TooltipText = "仅当当前角色在场且已授权外发记忆，才可切到该角色的可见集合。";
                consent = AiPreview.Key(switcher, "", () => { grant = !grant; RefreshScope(); });
            }
            foreach (var field in new[] { actor, branch, through })
                field.TextChanged += _ => DropDraft();
            foreach (var field in new[] { from, to, weight }) field.TextChanged += _ => Reset();
            // Godot 4.7 keeps the old first line when a scrolled selection
            // is replaced by a shorter draft. Reset during removal, before
            // TextEdit recalculates wrapping for the pasted lines.
            draft.LinesEditedFrom += (fromLine, toLine) =>
            {
                if (fromLine > toLine && draft.GetLineCount() == 1) draft.ScrollVertical = 0;
            };
            draft.TextChanged += () =>
            {
                if (draft.GetLineCount() == 1 && draft.GetLine(0).Length == 0) draftIndex = null;
                local = null;
                Reset();
            };
            question.TextChanged += Reset;
            panel.Invalidated = DropDraft;
            RefreshScope();
            if (author) branch.GrabFocus();
            else if (isolated) actor.GrabFocus();
            else question.GrabFocus();

            async Task Preview()
            {
                Reset();
                string input = question.Text.Trim();
                string name = isolated ? actor.Text.Trim() : speaker?.Name ?? "";
                if (name.Length == 0 || input.Length == 0)
                { panel.Status.Text = "请填写角色与本轮发言。"; return; }
                if (isolated && author && branch.Text.Trim().Length == 0)
                { panel.Status.Text = "请输入要读取的草稿分支。"; return; }
                int end = int.MaxValue;
                if (isolated && author && through.Text.Length > 0 &&
                    (!int.TryParse(through.Text, NumberStyles.None, CultureInfo.InvariantCulture, out end) || end < 0))
                { panel.Status.Text = "读至行号须为非负整数。"; return; }
                if (!isolated && (speaker != VisibleAiActor() || author && !Active()))
                { panel.Status.Text = "角色或权限已变化，旧预览已作废。"; return; }

                RiverFix? trial = null;
                if (author && (from.Text.Length != 0 || to.Text.Length != 0 || weight.Text.Length != 0))
                {
                    if (!Active() || string.IsNullOrWhiteSpace(from.Text) || string.IsNullOrWhiteSpace(to.Text) ||
                        !double.TryParse(weight.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double amount) ||
                        amount is not (>= -1 and <= 2 and not 0))
                    { panel.Status.Text = "请核对授权、标签和非零权重（−1 至 2）。"; return; }
                    trial = new(from.Text.Trim(), to.Text.Trim(), amount);
                }
                AiHistory history = !isolated ? DialogueHistory(_frame, input, true, trial) :
                    !grant || !author ? new([], null) :
                    (draftIndex ??= new DraftIndex(Embedding)).Select(branch.Text.Trim(), name, end,
                        draft.Text, input, trial ?? local);
                var policy = CurrentAgentPolicy(_frame);
                var job = PreviewDialogueJob(policy, isolated, name, input, history);
                long version = _connectionVersion;
                var frame = _frame;
                panel.Status.Text = "正在本机检索、分词与组装…";
                using var stop = new CancellationTokenSource();
                panel.Work = stop;
                run.Disabled = true;
                cancel.Disabled = false;
                try
                {
                    var prepared = await Task.Run(() => AiContext.Prepare(job, stop.Token), stop.Token);
                    if (!CurrentPreview(panel, stop) || version != _connectionVersion || !ReferenceEquals(_frame, frame) ||
                        !isolated && speaker != VisibleAiActor()) return;
                    Describe();
                    report.Text = prepared.Describe(job.Window);
                    report.ScrollVertical = 0;
                    bool available = !isolated && _aiEnabled && _aiShare && AiEndpoint() is not null && _aiUsed < AiLimit &&
                        _frame is { TimeoutMs: <= 0, AuthorShowsTimer: false, DecisionId.Length: > 0,
                            InputControl: { Owner: "player", Pending: false, Permit: null } } &&
                        policy.EffectiveMode != AgentMode.Developer;
                    panel.Status.Text = prepared.Body is null ? "预算不足 · 未发出" :
                        isolated ? "草稿预检通过 · 不可直接发送，未外发" :
                        available ? "预算与授权符合 · 正式发送时复核，未外发" : "预算通过 · 请核对连接、权限、次数与等待，未外发";
                    if (trial is not null && prepared.Body is not null)
                    {
                        pending = trial == prepared.CheckedFix ? trial : null;
                        apply.Disabled = pending is null;
                        panel.Status.Text = pending is null ? "授权范围内没有有效的局部归属变化，无法确认。" : "已预览单条关系 · 尚未生效";
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception error) when (error is InvalidDataException or IOException or InvalidOperationException or
                    ArgumentException or OverflowException or System.Text.Json.JsonException)
                {
                    if (CurrentPreview(panel, stop)) panel.Status.Text = "预检未完成，请检查草稿分隔、授权与模型文件。";
                }
                finally
                {
                    if (panel.Work == stop)
                    {
                        panel.Work = null;
                        if (GodotObject.IsInstanceValid(cancel)) cancel.Disabled = true;
                        if (GodotObject.IsInstanceValid(run)) run.Disabled = false;
                    }
                }
            }
        }

        private bool DialogueAudienceMatches(RegionPerson speaker) =>
            _draftAudience is { } audience && audience.Actor == speaker && audience.Connection == _connectionVersion &&
            audience.IncludeMemory == _aiCarry && audience.Full == _sendFull;
    }
}
