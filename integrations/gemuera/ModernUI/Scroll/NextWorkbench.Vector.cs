#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private const string VectorGuide =
            " vector(可选临场线绘，正文优先。另含 ink=\"#RRGGBB\",ms=800..4000,n=1..12等角副本," +
            "d=绝对路径字符串，仅显式M/L/Q/C/Z，整数±160，ASCII≤480，命令≤32且乘n≤288，" +
            "L/Z各1段、Q12段、C16段，共≤1024段含副本；keys=扁平12整数数组，首/中/末各[x0..1000,y0..560,缩放10..150%,角度±360])";

        private bool CanDescribeVector(AgentPolicy policy) => policy.Allows(AgentMode.Director) &&
            !_still && !_owner.ReduceMotion && _frame is { TimeoutMs: <= 0, AuthorShowsTimer: false, InputType: not ("Void" or "PrimitiveMouseKey") } &&
            _owner._stageSkip is not { Disabled: false } && _scoreEffects.Count == 0 && _previews.Count == 0;

        private bool OfferVector(BetaTicket ticket, AgentChannel channel) =>
            channel is AgentChannel.Dialogue or AgentChannel.Narration && !ticket.Observed.AuthorShowsTimer &&
            CanDescribeVector(ticket.Policy.Intersect(CurrentAgentPolicy(_frame))) &&
            _reading.IsVisibleInTree() && _revealText.IsVisibleInTree() && !_owner.ReadingHistory &&
            _question is null && !OutsideDialog && SameBetaWait(_frame, ticket.Observed);

        // No StageSegment is minted. Only its absolute, monotone timing rule
        // is shared. This projection has no journal, RNG or input binding.
        private sealed class SketchPlayback(VectorSketch sketch)
        {
            private readonly ulong _started = Time.GetTicksMsec();
            private int _position;
            internal bool Sample(bool skip = false)
            {
                int ms = (int)Math.Min(int.MaxValue, Time.GetTicksMsec() - _started);
                _position = StageTimeline.PositionAt(_position, ms, sketch.DurationMs, skip);
                return _position < sketch.DurationMs;
            }

            internal void Draw(Control surface, Rect2 area) =>
                sketch.Draw(surface, area, _position / (float)sketch.DurationMs);
        }

        private (AgentRequest Origin, SketchPlayback Clip)? _temporarySketch;

        private bool VectorLive(AgentRequest request) => request.Vector && LiveAgentRequest(request) &&
            OfferVector(request.Ticket, request.Channel) && GetWindow().HasFocus();

        private void PlayVector(AgentRequest request, VectorSketch sketch)
        {
            _temporarySketch = (request, new(sketch));
            _revealText.Text = _revealText.AccessibilityName = "跳过";
            _revealText.TooltipText = "跳过临时演出，不推进对白";
            RefreshEffects();
        }

        internal void StopVector()
        {
            if (_temporarySketch is not { } active) return;
            active.Clip.Sample(skip: true);
            _temporarySketch = null;
            _revealText.Text = _revealText.AccessibilityName = "显文";
            _revealText.TooltipText = "立即显示本页余文";
            RefreshEffects();
        }

        private void TickVector()
        {
            if (_temporarySketch is not { } active) return;
            if (!VectorLive(active.Origin) || !active.Clip.Sample()) StopVector();
            else _effects.QueueRedraw();
        }

        private void DrawVector()
        {
            if (_temporarySketch is not { } active) return;
            // Behind all HUD controls, outside both action rails and reading paper.
            float left = _left.Visible ? _left.Position.X + _left.Size.X + 20 : 210;
            float right = _right.Visible ? _right.Position.X - 20 : 1710;
            float top = _message.Visible ? _message.Position.Y + _message.Size.Y + 12 : 140;
            active.Clip.Draw(_effects, new Rect2(left, top, right - left, _reading.Position.Y - top - 70));
        }

        // A disposable canvas, drawn only on explicit Play. It has no reference
        // to a workbench, a game session, live effects or the command dispatcher.
        private sealed partial class RehearsalCanvas : Control
        {
            private SketchPlayback? _clip;
            internal Action? Finished;

            internal void Play(VectorSketch sketch)
            {
                _clip = new(sketch);
                SetProcess(true);
                QueueRedraw();
            }

            internal void Stop()
            {
                _clip?.Sample(skip: true);
                _clip = null;
                SetProcess(false);
                QueueRedraw();
            }

            public override void _Process(double delta)
            {
                if (_clip is null || !_clip.Sample() || !IsVisibleInTree())
                {
                    Stop();
                    Finished?.Invoke();
                    return;
                }
                QueueRedraw();
            }

            public override void _Draw()
            {
                var area = new Rect2(Vector2.Zero, Size);
                DrawRect(area, new Color("111e2e"));
                float scale = Math.Min(Size.X / 1000, Size.Y / 560);
                var extent = new Vector2(1000, 560) * scale;
                var stage = new Rect2((Size - extent) * .5f, extent);
                DrawRect(stage, new Color("172c3e"));
                DrawRect(stage, new Color("7d958e"), false);
                _clip?.Draw(this, stage);
            }
        }

        private static void BuildVectorPreview(AiPreview panel)
        {
            AiPreview.Note(panel.Body, "粘贴一条含正文和 vector 的完整回包。只在下方播放，其他操作一律拒绝。");
            var input = panel.Text(panel.Body, "正文后另起一行，附 <agent>…</agent>。修改路径、关键帧或副本数可重放。", 96);
            input.Name = "VectorReply";
            input.SizeFlagsStretchRatio = 1;
            var actions = AiPreview.Row(panel.Body);
            var canvas = new RehearsalCanvas { Name = "VectorRehearsal", ClipContents = true,
                MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new(0, 224),
                SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 3 };
            panel.Body.AddChild(canvas);
            canvas.SetProcess(false);
            var caption = AiPreview.Note(panel.Body, "", "FolioSection");
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            Button? play = null, skip = null;
            play = AiPreview.Key(actions, "播放", Play);
            skip = AiPreview.Key(actions, "跳过", () => Stop("已跳过 · 临时图层已清除"));
            skip.Disabled = true;
            AiPreview.Note(actions, "舞台 1000 × 560 · 首段描边，末段淡出");
            panel.StopDrawing = () => Stop("排演已停止");
            canvas.Finished = () => Stop("已播完 · 临时图层已清除");
            input.TextChanged += () => { Stop("已修改 · 点击播放重新排演"); caption.Text = ""; };
            input.GrabFocus();

            void Stop(string notice)
            {
                canvas.Stop();
                skip!.Disabled = true;
                panel.Status.Text = notice;
            }

            void Play()
            {
                Stop("只接受合法的单条 vector，未播放。");
                var parsed = AgentProtocol.Parse(input.Text.Trim(), new(AgentMode.Director), c => c is AgentCommand.Vector);
                string prose = parsed.Text.Trim();
                caption.Text = prose.Length is > 0 and <= 480 && !prose.Contains('\n') && !prose.Contains('\r') ? prose : "";
                if (parsed is not { Code: AgentCode.Ready, Command: AgentCommand.Vector draw } || caption.Text.Length == 0) return;
                play!.Text = "重放";
                skip!.Disabled = false;
                panel.Status.Text = $"离线排演 · {draw.Sketch.DurationMs} ms · 不写入剧本";
                canvas.Play(draw.Sketch);
            }
        }
    }
}
