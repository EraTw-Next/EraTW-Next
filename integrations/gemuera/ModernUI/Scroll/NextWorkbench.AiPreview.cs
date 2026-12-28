#nullable enable
using System;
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
        // Child of the existing settings/author surface. Everything in this
        // layer, including the draft and diagnostics, dies with its opener.
        private sealed class AiPreview
        {
            internal readonly CanvasLayer Layer = new() { Name = "OfflinePreview", Layer = 96 };
            internal readonly VBoxContainer Body;
            internal readonly Label Status;
            internal readonly FolioSkin Skin;
            internal readonly Button Back;
            internal CancellationTokenSource? Work;
            internal Action? StopDrawing, Invalidated;

            internal AiPreview(NextWorkbench owner, string title)
            {
                var (skin, theme) = owner._drawer.Appearance;
                Skin = skin;
                owner.AddChild(Layer);
                var shade = new ColorRect { Color = new Color(skin.Shade, .95f), Theme = theme,
                    MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false };
                Layer.AddChild(shade);
                shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                var panel = new PanelContainer();
                panel.AddThemeStyleboxOverride("panel", skin.Plate(skin.Solid, skin.Gold, 1, 20, 15));
                shade.AddChild(panel);
                void Fit()
                {
                    var area = shade.Size;
                    var size = new Vector2(Math.Min(1080, area.X - 24), Math.Min(760, area.Y - 24));
                    panel.Size = size;
                    panel.Position = ((area - size) / 2).Round();
                }
                shade.Resized += Fit;
                Fit();
                var stack = new VBoxContainer();
                panel.AddChild(stack);
                var header = Row(stack);
                var caption = Note(header, title, "FolioTitle");
                caption.AddThemeFontSizeOverride("font_size", 24);
                Back = Key(header, "返回   Esc", () => { if (owner._overlays.Top == UiLayer.Search) owner._overlays.Back(); });
                var scroll = new ScrollContainer { FollowFocus = true, SizeFlagsVertical = SizeFlags.ExpandFill,
                    HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
                stack.AddChild(scroll);
                Body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
                scroll.AddChild(Body);
                Body.AddThemeConstantOverride("separation", 10);
                Status = Note(stack, "仅在本机预览 · 不联网、不计次、不写入游戏", "FolioValue");
            }

            internal static HBoxContainer Row(Control parent)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                parent.AddChild(row);
                return row;
            }

            internal static Label Note(Control parent, string text, string style = "FolioNote")
            {
                var label = new Label { Text = text, ThemeTypeVariation = style, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart };
                parent.AddChild(label);
                return label;
            }

            internal static Button Key(Control parent, string title, Action? press = null)
            {
                var key = new Button { Text = title, CustomMinimumSize = new(0, 38),
                    MouseDefaultCursorShape = CursorShape.PointingHand };
                parent.AddChild(key);
                if (press is not null) key.Pressed += press;
                return key;
            }

            internal static LineEdit Field(Control parent, string hint, string value = "")
            {
                var field = new LineEdit { PlaceholderText = hint, Text = value, AccessibilityName = hint,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(56, 38), ClearButtonEnabled = true };
                parent.AddChild(field);
                return field;
            }

            internal TextEdit Text(Control parent, string hint, int height, bool readOnly = false)
            {
                var edit = new TextEdit { Editable = !readOnly, PlaceholderText = hint, AccessibilityName = hint,
                    WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new(0, height),
                    SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                var plate = Skin.Plate(Skin.Raised, Skin.Line, 1, 10, 8);
                edit.AddThemeStyleboxOverride("normal", plate);
                edit.AddThemeStyleboxOverride("read_only", plate);
                edit.AddThemeColorOverride("font_color", Skin.Ink);
                edit.AddThemeColorOverride("font_readonly_color", Skin.Ink);
                edit.AddThemeColorOverride("caret_color", Skin.Gold);
                edit.AddThemeColorOverride("font_placeholder_color", Skin.Muted);
                edit.AddThemeConstantOverride("line_spacing", 4);
                parent.AddChild(edit);
                return edit;
            }

            internal void Cancel()
            {
                Work?.Cancel();
                Work = null;
                StopDrawing?.Invoke();
            }
        }

        private AiPreview? _preview;
        internal bool AiPreviewOpen => _preview is not null;
        internal bool AiPrivate => AiPreviewOpen || _aiDialogueFrame is not null || _localWords.Length != 0 ||
            _intent?.Visible == true || _agentDialog?.Visible == true || _veil?.Visible == true;

        private void CancelPreviewWork()
        {
            _preview?.Cancel();
            _preview?.Invalidated?.Invoke();
        }

        internal void SuspendAi()
        {
            CancelPreviewWork();
            _agentHandoff = null;
            CancelBetaAdvice();
            _aiTest?.Cancel();
            if (_owner._privacy && _agentDialog?.Visible == true) _agentDialog.EmitSignal(AcceptDialog.SignalName.Canceled);
        }

        private void InvalidateAiPreview()
        {
            ++_connectionVersion;
            CancelPreviewWork();
        }

        internal void OpenAiPreview(bool models = false, bool author = false, bool vector = false)
        {
            if (_preview is not null || _owner._privacy || _owner._closing || _frame is { TimeoutMs: > 0 }) return;
            if (!_owner.OpenPanel(UiLayer.Search, DismissAiPreview)) return;
            var panel = _preview = new AiPreview(_owner, vector ? "舞台预览  /  矢量排演" : author ?
                "作者工作台  /  记忆预览" : models ? "AI 连接  /  本地模型与分词" : "AI 连接  /  离线业务预检");
            _owner.OnSheetChanged();
            if (vector) BuildVectorPreview(panel);
            else if (models) BuildLocalModels(panel);
            else BuildContextPreview(panel, author);
        }

        private void DismissAiPreview()
        {
            var preview = _preview;
            if (preview is null) return;
            _preview = null;
            preview.Cancel();
            preview.Layer.Hide();
            preview.Layer.QueueFree();
            _owner.OnSheetChanged();
            RefreshAiConnectionPage();
        }

        private bool CurrentPreview(AiPreview panel, CancellationTokenSource stop) =>
            !stop.IsCancellationRequested && GodotObject.IsInstanceValid(this) && IsInsideTree() &&
            !_owner._privacy && _preview == panel && panel.Work == stop;

        private void BuildLocalModels(AiPreview panel)
        {
            var page = panel.Body;
            AiPreview.Note(page, "本机推理文件", "FolioSection");
            AiPreview.Note(page, "仅本次会话。只读取你指定的本机文件，按公开版本指纹检查。不会下载、外发或保存路径。");
            AiPreview.Note(page, "中文语义 · BAAI/bge-small-zh-v1.5 · 7999e1d · 512 维", "FolioValue");
            var encoder = AiPreview.Field(page, "粘贴本机 model.safetensors 完整路径，同目录应有 vocab.txt");
            AiPreview.Note(page, "本地分词 · o200k_base · 仅用于匹配的 GPT-4o、GPT-4.1 系列", "FolioValue");
            var ranks = AiPreview.Field(page, "粘贴本机 o200k_base.tiktoken 完整路径");
            var row = AiPreview.Row(page);
            var status = AiPreview.Note(page, "", "FolioValue");
            void Describe() => status.Text = $"{(_embedding is null ? "语义检索未就绪" : LocalEmbedding.Version)}  ·  {_tokens.For(NewWindow(AiModel)).Method}";
            Describe();
            AiPreview.Key(row, "校验并加载", () => _ = Load());
            AiPreview.Key(row, "卸载", () =>
            {
                InvalidateAiPreview();
                _embedding = null;
                _tokens = AiTokens.Estimate;
                ClearMemoryIndex();
                encoder.Clear();
                ranks.Clear();
                Describe();
                panel.Status.Text = "已卸载 · 保留授权内普通对话";
            });
            encoder.TextChanged += _ => panel.Cancel();
            ranks.TextChanged += _ => panel.Cancel();
            encoder.GrabFocus();

            async Task Load()
            {
                string path = encoder.Text.Trim(), table = ranks.Text.Trim();
                if (path.Length == 0 && table.Length == 0) { panel.Status.Text = "请先选择至少一个本机文件。"; return; }
                panel.Cancel();
                using var stop = new CancellationTokenSource();
                panel.Work = stop;
                panel.Status.Text = "正在本机校验，返回即可取消…";
                try
                {
                    var files = await Task.Run(() =>
                    {
                        foreach (string file in new[] { path, table }.Where(f => f.Length > 0))
                            if (!Path.IsPathFullyQualified(file) || file.StartsWith(@"\\", StringComparison.Ordinal) ||
                                file.StartsWith("//", StringComparison.Ordinal) || new FileInfo(file).LinkTarget is not null)
                                throw new InvalidDataException();
                        return (Encoder: path.Length > 0 ? LocalEmbedding.Load(path, stop.Token) : null,
                            Counter: table.Length > 0 ? AiTokens.Open(table, stop.Token) : null);
                    }, stop.Token);
                    if (!CurrentPreview(panel, stop)) return;
                    panel.Work = null;
                    if (files.Encoder is { } model) { _embedding = model; ClearMemoryIndex(); }
                    if (files.Counter is { } tokens) _tokens = tokens;
                    InvalidateAiPreview();
                    encoder.Clear();
                    ranks.Clear();
                    Describe();
                    panel.Status.Text = "已在本机完成校验与加载。";
                }
                catch (OperationCanceledException) { }
                catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException or
                    System.Collections.Generic.KeyNotFoundException or
                    System.Text.Json.JsonException or ArgumentException or FormatException or OverflowException or InvalidOperationException)
                {
                    if (CurrentPreview(panel, stop)) panel.Status.Text = "读取失败或版本不匹配。原设置不变，请检查文件与词表。";
                }
                finally { if (panel.Work == stop) panel.Work = null; }
            }
        }
    }
}
