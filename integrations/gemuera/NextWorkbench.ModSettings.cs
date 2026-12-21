#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private AcceptDialog _modDialog = null!;

        private void BuildModSettings()
        {
            var mount = _owner.InitMods();
            var ink = new Color("F5FAFF");
            var slate = new Color("21354B");
            var mint = new Color("8CF5C8");
            var dark = new Color("08271B");
            var amber = new Color("FFE0A0");
            var rust = new Color("492E20");
            var dialog = _modDialog = new AcceptDialog {
                Name = "ModManager", Title = "模组管理", OkButtonText = "关闭",
                MinSize = new Vector2I(900, 580), Exclusive = true, Transient = true
            };
            _settings.AddChild(dialog);
            var page = new PanelContainer();
            page.AddThemeStyleboxOverride("panel", Box(new Color("14212B"), padX: 20, padY: 16));
            dialog.AddChild(page);
            var body = new VBoxContainer();
            body.AddThemeConstantOverride("separation", 12);
            page.AddChild(body);
            var heading = new HBoxContainer();
            body.AddChild(heading);
            var notice = Text(heading, "挂载不改写存档。原生选项逐步确认，状态以游戏回执为准。", ink);
            var scroll = new ScrollContainer {
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            body.AddChild(scroll);
            var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            list.AddThemeConstantOverride("separation", 10);
            scroll.AddChild(list);
            int generation = 0;

            Label Text(Control parent, string value, Color color, int size = 17)
            {
                var label = new Label { Text = value, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
                label.AddThemeFontOverride("font", _sans);
                label.AddThemeFontSizeOverride("font_size", size);
                label.AddThemeColorOverride("font_color", color);
                parent.AddChild(label);
                return label;
            }

            Button ButtonFor(Control parent, string label, Action? click = null, bool active = false)
            {
                var key = new Button { Text = label, CustomMinimumSize = new Vector2(112, 40) };
                key.AddThemeFontOverride("font", _sans);
                key.AddThemeFontSizeOverride("font_size", 17);
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                {
                    bool light = state == "normal" ? active : state != "disabled" && !active;
                    key.AddThemeStyleboxOverride(state, Box(light ? mint : slate, light ? dark : mint, 1, 6, 14, 6));
                    key.AddThemeColorOverride(state == "normal" ? "font_color" : "font_" + state + "_color",
                        light ? dark : ink);
                }
                // Focus draws on top of the current state. Outline only: keep the text legible.
                key.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, amber, 3, 6));
                key.AddThemeColorOverride("font_focus_color", active ? dark : ink);
                if (click is not null) key.Pressed += click;
                parent.AddChild(key);
                return key;
            }

            string Reason(AgentCode code) => code switch
            {
                AgentCode.Forbidden => "请先在 Agent 设置中两次确认「开发」并保存。含会话密钥的内容不可用。",
                AgentCode.UnsupportedByHost => "当前没有可核实的 COM300 单句。请返回原文，等待具名角色的单句对白。",
                AgentCode.InvalidSchema => "只接受 1–120 字单行台词和常用标点，不接受脚本、标签或路径。",
                AgentCode.Conflict => "已有请求或版本冲突，请稍后刷新。",
                AgentCode.Failed => "写入不可用，请检查宿主回执或本局写入熔断状态。",
                _ => "等待或审批已失效，请回到当前对白后刷新。"
            };

            void Developer(int current)
            {
                Text(list, "开发 · COM300 单句热修　仅限当前可核实的玩家等待，不改原件或存档。", mint, 18);
                var code = ReadModDialogue(out var shown);
                if (shown is null) { Text(list, Reason(code), amber); return; }
                bool Active() => current == generation && dialog.Visible && _settings.IsVisibleInTree();
                Text(list, $"原文　{shown.Line.Raw}\n− 当前 v{shown.Patch.Baseline}　{shown.Current}", ink);
                var edit = new LineEdit { PlaceholderText = "候选台词 · 单行纯文本，最多 120 字",
                    CustomMinimumSize = new Vector2(0, 40), AccessibilityName = "候选台词" };
                edit.AddThemeFontOverride("font", _sans);
                edit.AddThemeFontSizeOverride("font_size", 17);
                list.AddChild(edit);
                var diff = Text(list, "先预览差分，再确认热修。重绘后可重开本页恢复原句。", amber);
                var actions = new HFlowContainer();
                list.AddChild(actions);
                AgentCommand.Patch? proposed = null;
                var preview = ButtonFor(actions, "预览差分");
                var apply = ButtonFor(actions, "确认热修", active: true);
                var restore = ButtonFor(actions, "一键恢复原句");
                preview.Pressed += Preview;
                apply.Pressed += () => Commit(false);
                restore.Pressed += () => Commit(true);
                apply.Disabled = true;
                restore.Disabled = shown.Patch.Dialogue is null;
                edit.TextChanged += text => {
                    proposed = null;
                    apply.Disabled = true;
                    diff.Text = "候选已变更，请重新预览。";
                    if (!ModPatch.Reveals(text, _aiSecret.Text)) return;
                    edit.Clear();
                    diff.Text = "含会话密钥，已拒绝。";
                };

                void Preview()
                {
                    if (!Active() || !edit.Editable || edit.HasImeText()) return;
                    proposed = null;
                    apply.Disabled = true;
                    var check = ReadModDialogue(out var live);
                    if (shown != live) { diff.Text = Reason(check); return; }
                    var command = shown.Patch.Replace(edit.Text);
                    check = shown.Preview(CurrentAgentPolicy(_frame), command, _aiSecret.Text, out var candidate);
                    if (check != AgentCode.Ready) { diff.Text = Reason(check); return; }
                    if (candidate.Dialogue == shown.Current) { diff.Text = "候选与当前相同，无需写入。"; return; }
                    diff.Text = $"＋ 候选 v{candidate.Baseline}　{candidate.Dialogue}";
                    proposed = command;
                    apply.Disabled = false;
                }

                async void Commit(bool rollback)
                {
                    if (!Active() || !edit.Editable || edit.HasImeText()) return;
                    AgentCommand command;
                    if (rollback && shown.Patch.Dialogue is not null) command = new AgentCommand.Console("rollback");
                    else if (!rollback && proposed is { } patch && patch.Text == edit.Text) command = patch;
                    else return;
                    edit.Editable = false;
                    preview.Disabled = apply.Disabled = restore.Disabled = true;
                    diff.Text = "正在等待原生回执…";
                    AgentResult result;
                    try { result = await RunAgentConsoleAsync(command, shown); }
                    catch (Exception) { result = new(AgentCode.Failed); }
                    if (!GodotObject.IsInstanceValid(this) || _owner._closing || !GodotObject.IsInstanceValid(dialog)) return;
                    // Present can already have dismissed the veil. Never address a rebuilt editor.
                    if (result is { Code: AgentCode.Applied, Published: { } stamp } &&
                        NextBridge.Latest is { } live && live.Revision == stamp.Revision && live.DecisionId == stamp.Decision &&
                        EraTW.Next.GEmuera.AgentLine.At(live, shown.Line.Speaker) == shown.Line)
                    {
                        string message = (rollback ? "已恢复原句" : "本句已热修") + $" · v{result.Value}";
                        if (Active()) diff.Text = message;
                        ShowBetaMessage(message);
                    }
                    else if (Active()) diff.Text = Reason(result.Code);
                }
            }

            void ClearList()
            {
                foreach (var old in list.GetChildren()) { list.RemoveChild(old); old.QueueFree(); }
            }

            static int GroupOf(ModManifest mod) => mod.Id switch
            {
                ModMaster.Id => 2,
                "snake.auto-sweep" or ModManifest.SafeSave => 1,
                _ => ModPresetCatalog.All.FirstOrDefault(p => p.Id == mod.Id)?.Group ?? (mod.Official ? 0 : 1)
            };
            string[] groups = ["玩法扩展", "便捷功能", "调试与高风险"];
            int selectedGroup = 0;
            var tabs = new HBoxContainer();
            body.AddChild(tabs);
            body.MoveChild(tabs, scroll.GetIndex());

            void RefreshMods()
            {
                int current = ++generation;
                ClearList();
                foreach (var child in tabs.GetChildren()) { tabs.RemoveChild(child); child.QueueFree(); }
                for (int i = 0; i < groups.Length; i++)
                {
                    int group = i;
                    ButtonFor(tabs, groups[i], () => {
                        if (current != generation) return;
                        selectedGroup = group;
                        scroll.ScrollVertical = 0;
                        RefreshMods();
                    }, selectedGroup == group);
                }
                if (selectedGroup == 2)
                {
                    Text(list, "调试项可能影响整份存档。请先另存，再按原生提示确认。", amber);
                    Developer(current);
                }
                var frame = NextBridge.Observe();
                var projection = frame is { InputControl: { Owner: "player", Permit: null, Pending: false } } &&
                    ModNativeAdapter.SameWait(_owner._shown, frame) ? ModHost.Display(frame) : null;
                if (mount.Ordered.IsEmpty) Text(list, "没有可用模组。请检查安装目录和清单后重新启动。", amber);
                foreach (var mod in mount.Ordered.Where(m => GroupOf(m) == selectedGroup)
                    .OrderByDescending(m => m.Id == ModManifest.SafeSave))
                {
                    var view = _owner.DescribeMod(mod);
                    bool legacyRule = mod.Official && mod.Capabilities is ["native.option", "native.legacy"] &&
                        projection?.Metrics.Any(m => m.Owner == mod.Id && m.Id == "enabled") == true;
                    bool active = view.Status is "已启用" or "本场景已应用" or "可打开";
                    bool off = view.Status is "未启用" or "未应用";
                    var panel = new PanelContainer();
                    panel.AddThemeStyleboxOverride("panel", Box(slate, padX: 16, padY: 10));
                    list.AddChild(panel);
                    var row = new VBoxContainer();
                    panel.AddChild(row);
                    var title = new HBoxContainer();
                    row.AddChild(title);
                    var preset = ModPresetCatalog.All.FirstOrDefault(p => p.Id == mod.Id);
                    string origin = legacyRule ? $"旧版等效 #{preset!.Number}" : mod.Id == ModManifest.SafeSave ? "官方 #37" :
                        preset is null ? (mod.Official ? "官方" : "社区") :
                        preset.Legacy == ModPresetCatalog.Control.Absent ? $"新版 #{preset.Number}" :
                        preset.Modern == ModPresetCatalog.Control.Absent ? $"旧版 #{preset.Number}" : $"官方 #{preset.Number}";
                    Text(title, origin + "  ·  " + mod.Name, ink, 20);
                    var badge = new PanelContainer();
                    badge.AddThemeStyleboxOverride("panel", Box(active ? mint : off ? ink : rust, radius: 5));
                    title.AddChild(badge);
                    var status = Text(badge, view.Status, active ? dark : off ? slate : amber);
                    status.AutowrapMode = TextServer.AutowrapMode.Off;
                    Text(row, $"{mod.Id}   ·   {mod.Version}   ·   " +
                        (mod.Capabilities is ["native.option", "native.legacy"] ? "原生选项 / 旧版启用后绑定" : mod.SaveBinding switch { "native" => "原生存档", "required" => "启用后绑定存档", _ => "不绑定存档" }),
                        new Color("C4D8E7"), 15);
                    Text(row, view.Hint, ink);
                    if (mod.Official && mod.Id == ModManifest.SafeSave && active && frame != null)
                    {
                        ButtonFor(row, "打开宿主存读档 · 选择手动槽", () => {
                            if (current != generation || !dialog.Visible || !_settings.IsVisibleInTree()) return;
                            var now = NextBridge.Observe();
                            if (!EmueraThread.instance.NextHasCheckpointProfile || _owner._checkpointAction != null ||
                                _owner._closing || _owner._transitioning || !_owner.ScrollReady() ||
                                !ModPresetRules.CanOpenSave(_owner._shown, now) || now is null ||
                                !frame.SameInput(now) || frame.InputControl != now.InputControl)
                            {
                                notice.Text = "当前等待或权限已变化，请刷新。";
                                return;
                            }
                            dialog.Hide();
                            OpenGallery();
                        }, active: true);
                    }
                    if (mod.Adapter == ModMaster.Id) Text(row, "仅玩家原生调试，不授权 AI。时刻与天气只调当前值，不补跑事件。", amber);
                    if (projection != null && frame != null && mod.Official &&
                        (legacyRule || mod.Id == ModMagic.Id || mod.Id == ModMaster.Id && active))
                    {
                        var target = frame.Region?.People.FirstOrDefault(p => p.IsTarget);
                        bool Visible(string id) => !id.StartsWith(ModMaster.Affection, StringComparison.Ordinal) ||
                            target is { Number: not null } && target.Fields.Any(f => f.Unit == "native-affection-unit" && f.Value is long);
                        if (mod.Id == ModMaster.Id && Visible(ModMaster.Affection))
                            Text(row, $"当前目标：{target!.Name}（编号 {target.Number}）", ink);
                        foreach (var metric in projection.Metrics.Where(m => m.Owner == mod.Id && Visible(m.Id)))
                            Text(row, $"{metric.Label}  {metric.Value}", mint);
                        var controls = new HFlowContainer();
                        row.AddChild(controls);
                        Button? armed = null;
                        string prior = "";
                        foreach (var choice in projection.Commands.Where(c => c.Owner == mod.Id && Visible(c.Id)))
                        {
                            var key = ButtonFor(controls, choice.Label);
                            key.Pressed += async () => {
                                if (current != generation || !dialog.Visible || !_settings.IsVisibleInTree() ||
                                    !_owner.ScrollReady() || !ModNativeAdapter.SameWait(_owner._shown, frame)) return;
                                if (armed != key)
                                {
                                    if (armed != null) armed.Text = prior;
                                    armed = key;
                                    prior = choice.Label;
                                    key.Text = "确认 · " + choice.Label;
                                    notice.Text = choice.Id == "enable" ? "启用后存档依赖此模块和运行包，请另存新槽。再次点击确认。" :
                                        "再次点击同一项确认；刷新或关闭取消。";
                                    return;
                                }
                                key.Disabled = true;
                                bool ok = await EmueraThread.instance.RequestMod(frame, choice);
                                if (!GodotObject.IsInstanceValid(this) || _owner._closing || current != generation ||
                                    !GodotObject.IsInstanceValid(dialog) || !dialog.Visible) return;
                                notice.Text = ok ? "已结算：" + choice.Label + "。如面板未更新，请刷新。" : "未执行：状态或权限变化，请刷新。";
                                RefreshMods();
                            };
                        }
                    }
                    if (view.Actions.IsEmpty) continue;
                    var buttons = new HFlowContainer();
                    row.AddChild(buttons);
                    foreach (var action in view.Actions)
                        ButtonFor(buttons, action.Label, () => {
                            if (current != generation || !dialog.Visible || !_settings.IsVisibleInTree()) return;
                            string error = action.Run();
                            if (error.Length == 0 && mod.Adapter is not null)
                            {
                                ++generation;
                                dialog.Hide();
                                CloseOverlay();
                                return;
                            }
                            notice.Text = error.Length == 0 ? "已更新当前场景，不写入原生存档。" : error;
                            notice.AddThemeColorOverride("font_color", error.Length == 0 ? mint : amber);
                            RefreshMods();
                        }, active);
                }
                foreach (var issue in mount.Diagnostics)
                    Text(list, $"不可用 · {issue.Id}  [{issue.Code}]  {issue.Detail}", amber);
            }

            ButtonFor(heading, "刷新状态", RefreshMods);
            dialog.VisibilityChanged += () => {
                if (dialog.Visible) RefreshMods();
                else { ++generation; ClearList(); }
            };
            _settings.VisibilityChanged += () => { if (!_settings.IsVisibleInTree()) dialog.Hide(); };
            KeyButton(_settings, "模组管理", 366, 621, 164, 46, () => {
                notice.Text = "挂载不改写存档。原生选项逐步确认，状态以游戏回执为准。";
                notice.AddThemeColorOverride("font_color", ink);
                dialog.PopupCentered();
            }, 20);
        }
    }
}
