#nullable enable
using System;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private void BuildModSettings()
        {
            var mount = _owner.InitMods();
            var ink = new Color("F5FAFF");
            var slate = new Color("21354B");
            var mint = new Color("8CF5C8");
            var dark = new Color("08271B");
            var amber = new Color("FFE0A0");
            var rust = new Color("492E20");
            var dialog = new AcceptDialog {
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

            void ButtonFor(Control parent, string label, Action click, bool active = false)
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
                key.Pressed += click;
                parent.AddChild(key);
            }

            void RefreshMods()
            {
                int current = ++generation;
                foreach (var old in list.GetChildren()) { list.RemoveChild(old); old.QueueFree(); }
                if (mount.Ordered.IsEmpty) Text(list, "没有可用模组。请检查安装目录和清单后重新启动。", amber);
                foreach (var mod in mount.Ordered)
                {
                    var view = _owner.DescribeMod(mod);
                    bool active = view.Status is "已启用" or "本场景已应用";
                    bool off = view.Status is "未启用" or "未应用";
                    var panel = new PanelContainer();
                    panel.AddThemeStyleboxOverride("panel", Box(slate, padX: 16, padY: 10));
                    list.AddChild(panel);
                    var row = new VBoxContainer();
                    panel.AddChild(row);
                    var title = new HBoxContainer();
                    row.AddChild(title);
                    Text(title, (mod.Official ? "官方  ·  " : "社区  ·  ") + mod.Name, ink, 20);
                    var badge = new PanelContainer();
                    badge.AddThemeStyleboxOverride("panel", Box(active ? mint : off ? ink : rust, radius: 5));
                    title.AddChild(badge);
                    var status = Text(badge, view.Status, active ? dark : off ? slate : amber);
                    status.AutowrapMode = TextServer.AutowrapMode.Off;
                    Text(row, $"{mod.Id}   ·   {mod.Version}   ·   " +
                        (mod.SaveBinding == "native" ? "原生存档" : "仅表现，不绑定存档"), new Color("C4D8E7"), 15);
                    Text(row, view.Hint, ink);
                    if (mod.Adapter == "snake.gensokyo-master") Text(row, "仅玩家原生调试，不授权 AI。", amber);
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
            _veil.VisibilityChanged += () => { if (!_veil.Visible) dialog.Hide(); };
            KeyButton(_settings, "模组管理", 366, 621, 164, 46, () => {
                notice.Text = "挂载不改写存档。原生选项逐步确认，状态以游戏回执为准。";
                notice.AddThemeColorOverride("font_color", ink);
                RefreshMods();
                dialog.PopupCentered();
            }, 20);
        }
    }
}
