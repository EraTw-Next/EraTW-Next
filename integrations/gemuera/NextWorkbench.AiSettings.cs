#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

// Player-facing Agent settings page. Preferences stay in one local file: no keys, no shared
// config, no network. Restoring never grants Developer; that always needs a click in this run.
public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private AgentSettings _agentSettings = new();
        private AgentMode _agentRestoreMode = AgentMode.TextOnly;
        private AgentPlacement _agentRestorePlacement = AgentPlacement.Suffix;
        private bool _agentPendingDeveloper, _agentBusy;
        private AcceptDialog _agentDialog = null!;
        private VBoxContainer _agentDebug = null!;
        private TextEdit _agentText = null!;
        private LineEdit _agentWriteValue = null!, _agentPatchBaseline = null!, _agentPatchText = null!;
        private Label _agentTierCaption = null!, _agentDevState = null!, _agentRisk = null!;
        private Label _agentSource = null!, _agentStatus = null!, _agentDiagnostic = null!;
        private Button _agentTierText = null!, _agentTierDirector = null!, _agentTierDeveloper = null!;
        private Button _agentPrefix = null!, _agentSuffix = null!;
        private readonly List<Button> _agentDebugKeys = [];

        private static readonly Color AgentInk = new(0.90f, 0.89f, 0.86f);
        private static readonly Color AgentBlue = new(0.55f, 0.78f, 1f);
        private static readonly Color AgentGreen = new(0.56f, 0.87f, 0.62f);
        private static readonly Color AgentGray = new(0.62f, 0.62f, 0.66f);
        private static readonly Color AgentRisk = new(1f, 0.55f, 0.38f);

        private void BuildAgentSettings()
        {
            string settingPath = Godot.ProjectSettings.GlobalizePath(PlayerSettingPath("agent_settings.json"));
            _agentSettings = new AgentSettings();
            if (System.IO.File.Exists(settingPath))
            {
                try
                {
                    using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(settingPath));
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        // Developer is never restored: it always needs a click in the current run.
                        if (root.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String)
                            _agentSettings = _agentSettings with
                            {
                                Mode = mode.GetString() switch
                                {
                                    "Director" => AgentMode.Director,
                                    _ => AgentMode.TextOnly
                                }
                            };
                        if (root.TryGetProperty("placement", out var placement) &&
                            placement.ValueKind == JsonValueKind.String)
                            _agentSettings = _agentSettings with
                            {
                                Placement = placement.GetString() switch
                                {
                                    "Prefix" => AgentPlacement.Prefix,
                                    _ => AgentPlacement.Suffix
                                }
                            };
                        if (root.TryGetProperty("addon", out var addon) && addon.ValueKind == JsonValueKind.String)
                            _agentSettings = _agentSettings with { Addon = addon.GetString() ?? "" };
                    }
                }
                catch (Exception ex) when (ex is JsonException or System.IO.IOException or
                    UnauthorizedAccessException or ArgumentException)
                {
                    _agentSettings = new AgentSettings();
                }
            }
            _agentRestoreMode = _agentSettings.Mode;
            _agentRestorePlacement = _agentSettings.Placement;
            SetAgentConsent(_agentSettings.Mode, false);

            _agentDialog = new AcceptDialog
            {
                Name = "AgentSettingsDialog", Title = "Agent 设置", OkButtonText = "保存",
                DialogHideOnOk = false, Exclusive = true, Transient = true,
                MinSize = new Vector2I(900, 640)
            };
            _settings.AddChild(_agentDialog);
            _agentDialog.Visible = false;
            _agentDialog.AddCancelButton("关闭");
            // Restore the actual policy at launch, but only construct the
            // editor and developer tools when the player opens this dialog.
            KeyButton(_settings, "Agent 设置", 866, 26, 174, 44, () =>
            {
                if (_agentText == null) BuildAgentEditor(settingPath);
                RefreshAgentSettings();
                _agentDialog.PopupCentered();
            }, 20);
        }

        private void BuildAgentEditor(string settingPath)
        {
            var scroll = new ScrollContainer
            {
                Name = "AgentSettingsScroll", CustomMinimumSize = new Vector2(840, 540),
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            _agentDialog.AddChild(scroll);
            var body = new VBoxContainer
            {
                Name = "AgentSettingsBody", SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            body.AddThemeConstantOverride("separation", 8);
            scroll.AddChild(body);
            AgentNote(body, "只写本机设置文件，不发送网络请求。开发档需要在本局二次确认。", 17, AgentGray);

            _agentTierCaption = AgentNote(body, "", 18, AgentBlue);
            var tierRow = new HBoxContainer { Name = "AgentTierRow" };
            tierRow.AddThemeConstantOverride("separation", 10);
            body.AddChild(tierRow);
            _agentTierText = AgentButton(tierRow, "纯文本", 132, () => ApplyMode(AgentMode.TextOnly));
            _agentTierDirector = AgentButton(tierRow, "导演模式", 150, () => ApplyMode(AgentMode.Director));
            _agentTierDirector.TooltipText = "允许已列出的演出与候选。合适的对话可附带一幅临时线绘，可随时跳过。";
            _agentTierDeveloper = AgentButton(tierRow, "开发", 168, () =>
            {
                if (!_agentPendingDeveloper)
                {
                    _agentPendingDeveloper = true;
                    _agentStatus.Text = "开发档仅会话对白数据热更与好感白名单读写，可能影响游戏进度；" +
                        "读完风险提示后再次点击「开发」才授予。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentRisk);
                    RefreshAgentSettings();
                    return;
                }
                _agentPendingDeveloper = false;
                _agentSettings = _agentSettings with { Mode = AgentMode.Developer };
                SetAgentConsent(AgentMode.Developer, true);
                bool granted = _agentSettings.Mode == AgentMode.Developer;
                _agentStatus.Text = granted
                    ? "开发权限已在本局开启；关闭对话框不会保留未保存的授权。"
                    : "开发权限未授予：需要先进入可绑定的实机局面再确认。";
                _agentStatus.AddThemeColorOverride("font_color", granted ? AgentRisk : AgentGray);
                RefreshAgentSettings();
            });
            _agentDevState = AgentNote(tierRow, "", 18, AgentGray);

            _agentRisk = AgentNote(body,
                "开发档风险：仅会话对白数据热更与好感白名单读写，可能影响游戏进度与存档；" +
                "附加提示词存本机，但下一次模型请求会发送。授权只在本局有效，重启后只恢复纯文本或演出。",
                17, AgentGray, 52);

            var placeRow = new HBoxContainer { Name = "AgentPlacementRow" };
            placeRow.AddThemeConstantOverride("separation", 10);
            body.AddChild(placeRow);
            AgentCaption(placeRow, "附加位置", 116);
            _agentPrefix = AgentButton(placeRow, "前缀 Prefix", 150, () =>
            {
                _agentSettings = _agentSettings with { Placement = AgentPlacement.Prefix };
                RefreshAgentSettings();
            });
            _agentSuffix = AgentButton(placeRow, "后缀 Suffix", 150, () =>
            {
                _agentSettings = _agentSettings with { Placement = AgentPlacement.Suffix };
                RefreshAgentSettings();
            });
            AgentNote(placeRow, "前缀先于内置系统、后缀在后；只决定附加文本的拼接位置。", 17, AgentGray);

            AgentNote(body, "自定义附加文本（多行；存本机，但下一次模型请求会发送；留空回退默认模板）", 18, AgentInk);
            _agentText = new TextEdit
            {
                Name = "AgentAddonText", WrapMode = TextEdit.LineWrappingMode.Boundary,
                CustomMinimumSize = new Vector2(0, 132), SizeFlagsVertical = SizeFlags.ExpandFill,
                PlaceholderText = "留空保存后恢复内置说明；自定义内容只替换说明，不改变工具权限。"
            };
            _agentText.AddThemeFontOverride("font", _song);
            _agentText.AddThemeFontSizeOverride("font_size", 18);
            _agentText.TextChanged += RefreshAgentSettings;
            body.AddChild(_agentText);

            var sourceRow = new HBoxContainer { Name = "AgentSourceRow" };
            sourceRow.AddThemeConstantOverride("separation", 10);
            body.AddChild(sourceRow);
            _agentSource = AgentNote(sourceRow, "", 18, AgentGray);
            AgentButton(sourceRow, "清空恢复默认", 176, () =>
            {
                _agentText.Text = "";
                _agentStatus.Text = "已清空输入；保存后回退" +
                    (string.IsNullOrWhiteSpace(AgentPrompt.DefaultAddon) ? "空占位。" : "默认模板。") + "不复制模板正文。";
                _agentStatus.AddThemeColorOverride("font_color", AgentBlue);
                RefreshAgentSettings();
            });

            AgentNote(body, "内置说明放在系统提示词开头；前置／后置仅用于自定义内容。", 16, AgentGray, 40);
            _agentStatus = AgentNote(body, "尚未保存修改。", 17, AgentGray, 40);

            _agentDebug = new VBoxContainer { Name = "AgentDeveloperConsole", Visible = false };
            _agentDebug.AddThemeConstantOverride("separation", 8);
            body.AddChild(_agentDebug);
            AgentNote(_agentDebug, "开发调试（受限）：只走宿主命令通道，不发网络，不接受任意路径。", 17, AgentRisk);

            var consoleRow = new HBoxContainer();
            consoleRow.AddThemeConstantOverride("separation", 8);
            _agentDebug.AddChild(consoleRow);
            _agentDebugKeys.Add(AgentButton(consoleRow, "状态 status", 138,
                () => Dispatch(new AgentCommand.Console("status"))));
            _agentDebugKeys.Add(AgentButton(consoleRow, "读取 affection", 150,
                () => Dispatch(new AgentCommand.Read("affection"))));
            _agentWriteValue = AgentLine(consoleRow, "0", 96, "long");
            _agentDebugKeys.Add(AgentButton(consoleRow, "写入 affection", 150, () =>
            {
                if (!long.TryParse(_agentWriteValue.Text.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long value))
                {
                    _agentStatus.Text = "写入取消：请输入合法 long 整数。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentRisk);
                    return;
                }
                Dispatch(new AgentCommand.Write("affection", value));
            }));

            var patchRow = new HBoxContainer();
            patchRow.AddThemeConstantOverride("separation", 8);
            _agentDebug.AddChild(patchRow);
            AgentCaption(patchRow, "基线", 52);
            _agentPatchBaseline = AgentLine(patchRow, "0", 110, "基线非空");
            _agentPatchText = AgentLine(patchRow, "", 240, "对白补丁文本");
            _agentDebugKeys.Add(AgentButton(patchRow, "补丁 dialogue", 140, () =>
            {
                string baseline = _agentPatchBaseline.Text.Trim();
                if (baseline.Length == 0)
                {
                    _agentStatus.Text = "补丁取消：基线不能为空。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentRisk);
                    return;
                }
                Dispatch(new AgentCommand.Patch("dialogue", baseline, _agentPatchText.Text));
            }));
            _agentDebugKeys.Add(AgentButton(patchRow, "回滚 rollback", 130,
                () => Dispatch(new AgentCommand.Console("rollback"))));
            _agentDiagnostic = AgentNote(_agentDebug, "尚未执行命令。", 16, AgentGray, 40);

            void ApplyMode(AgentMode mode)
            {
                _agentPendingDeveloper = false;
                _agentSettings = _agentSettings with { Mode = mode };
                SetAgentConsent(mode, false);
                _agentStatus.Text = mode == AgentMode.Director
                    ? "导演模式已开启。对话可带一幅临时线绘，点「跳过」清除。减少动态或限时等待时不自动播放。"
                    : "已切到纯文本：仅文本与受控奖励（好感±1、白名单道具）。";
                _agentStatus.AddThemeColorOverride("font_color", AgentBlue);
                RefreshAgentSettings();
            }

            async void Dispatch(AgentCommand command)
            {
                if (_agentBusy) return;
                _agentBusy = true;
                foreach (var key in _agentDebugKeys) key.Disabled = true;
                _agentDiagnostic.Text = "正在执行…";
                _agentDiagnostic.AddThemeColorOverride("font_color", AgentGray);
                try
                {
                    ShowAgentDiagnostic(await RunAgentConsoleAsync(command));
                }
                catch (Exception ex)
                {
                    ShowAgentDiagnostic(new AgentResult(AgentCode.Failed, null,
                        "本机调用未返回结果（" + ex.GetType().Name + "）"));
                }
                finally
                {
                    _agentBusy = false;
                    foreach (var key in _agentDebugKeys) key.Disabled = false;
                }
            }

            int generation = 0;
            async Task Save()
            {
                var ok = _agentDialog.GetOkButton();
                if (ok.Disabled || !_agentDialog.Visible) return;
                var current = _agentSettings;
                string addon = _agentText.Text;
                if (_aiSecret.Text.Length > 0 && addon.Contains(_aiSecret.Text, StringComparison.Ordinal))
                {
                    _agentStatus.Text = "附加词中含有会话密钥，请移除后再保存。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentRisk);
                    return;
                }
                ok.Disabled = true;
                string temp = settingPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                int edit = generation;
                bool Current() => GodotObject.IsInstanceValid(this) && IsInsideTree() && !_owner._privacy &&
                    !_owner._closing && _agentDialog.Visible && edit == generation;
                try
                {
                    await Task.Run(() =>
                    {
                        string? folder = System.IO.Path.GetDirectoryName(settingPath);
                        if (!string.IsNullOrEmpty(folder)) System.IO.Directory.CreateDirectory(folder);
                        using var stream = System.IO.File.Open(temp, System.IO.FileMode.CreateNew,
                            System.IO.FileAccess.Write, System.IO.FileShare.None);
                        JsonSerializer.Serialize(stream, new { mode = current.Mode.ToString(),
                            placement = current.Placement.ToString(), addon }, new JsonSerializerOptions { WriteIndented = true });
                    });
                    if (!Current()) return;
                    if (current != _agentSettings || addon != _agentText.Text)
                    {
                        _agentStatus.Text = "编辑内容已变化，请重新保存。";
                        return;
                    }
                    System.IO.File.Move(temp, settingPath, true);
                    _agentSettings = current with { Addon = addon };
                    _agentRestoreMode = current.Mode;
                    _agentRestorePlacement = current.Placement;
                    InvalidateAiPreview();
                    _agentStatus.Text = "已保存到本机设置文件。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentGreen);
                    _agentDialog.Hide();
                }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or
                    ArgumentException or JsonException or NotSupportedException)
                {
                    if (!Current()) return;
                    _agentStatus.Text = "保存失败，原设置文件保持不变，已保留编辑内容。";
                    _agentStatus.AddThemeColorOverride("font_color", AgentRisk);
                }
                finally
                {
                    if (GodotObject.IsInstanceValid(ok)) ok.Disabled = false;
                    try { System.IO.File.Delete(temp); }
                    catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
                }
            }

            void Dismiss()
            {
                ++generation;
                _agentPendingDeveloper = false;
                if (_agentSettings.Mode == AgentMode.Developer && _agentRestoreMode != AgentMode.Developer)
                {
                    _agentSettings = _agentSettings with { Mode = _agentRestoreMode };
                    SetAgentConsent(_agentRestoreMode, false);
                }
                if (_agentSettings.Placement != _agentRestorePlacement)
                    _agentSettings = _agentSettings with { Placement = _agentRestorePlacement };
                if (_agentDialog.Visible) _agentDialog.Hide();
            }

            Label AgentCaption(Control parent, string text, float width)
            {
                var label = new Label
                {
                    Text = text, CustomMinimumSize = new Vector2(width, 40), ClipText = true,
                    VerticalAlignment = VerticalAlignment.Center
                };
                label.AddThemeFontOverride("font", _song);
                label.AddThemeFontSizeOverride("font_size", 18);
                label.AddThemeColorOverride("font_color", AgentInk);
                parent.AddChild(label);
                return label;
            }

            Label AgentNote(Control parent, string text, int size, Color color, float minHeight = 0)
            {
                var label = new Label
                {
                    Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (minHeight > 0) label.CustomMinimumSize = new Vector2(0, minHeight);
                label.AddThemeFontOverride("font", _song);
                label.AddThemeFontSizeOverride("font_size", size);
                label.AddThemeColorOverride("font_color", color);
                parent.AddChild(label);
                return label;
            }

            Button AgentButton(Control parent, string text, float width, Action pressed)
            {
                var button = new Button
                {
                    Text = text, CustomMinimumSize = new Vector2(width, 40), ClipText = true,
                    MouseDefaultCursorShape = CursorShape.PointingHand
                };
                button.AddThemeFontOverride("font", _sans);
                button.AddThemeFontSizeOverride("font_size", 18);
                button.Pressed += pressed;
                parent.AddChild(button);
                return button;
            }

            LineEdit AgentLine(Control parent, string text, float width, string placeholder)
            {
                var edit = new LineEdit
                {
                    Text = text, PlaceholderText = placeholder, CustomMinimumSize = new Vector2(width, 40)
                };
                edit.AddThemeFontOverride("font", _sans);
                edit.AddThemeFontSizeOverride("font_size", 17);
                parent.AddChild(edit);
                return edit;
            }

            _agentDialog.Canceled += Dismiss;
            _agentDialog.CloseRequested += Dismiss;
            _agentDialog.Confirmed += () =>
            {
                _agentPendingDeveloper = false;
                _ = Save();
            };
            _veil.VisibilityChanged += () => { if (!_veil.Visible) Dismiss(); };

        }

        private void RefreshAgentSettings()
        {
            if (_agentText == null) return;
            AgentMode effective = _frame is { } frame ? CurrentAgentPolicy(frame).EffectiveMode : AgentMode.TextOnly;
            bool custom = !string.IsNullOrWhiteSpace(_agentSettings.Addon);
            bool fallback = !string.IsNullOrWhiteSpace(AgentPrompt.DefaultAddon);
            void Paint(Button button, Color color)
            {
                button.AddThemeColorOverride("font_color", color);
                button.AddThemeColorOverride("font_hover_color", color);
                button.AddThemeColorOverride("font_pressed_color", color);
                button.AddThemeColorOverride("font_focus_color", color);
            }
            _agentTierCaption.Text = effective switch
            {
                AgentMode.Developer => "当前生效：「开发」（受限，本局授权）",
                AgentMode.Director => "当前生效：「导演模式」",
                _ => "当前生效：「纯文本」"
            };
            _agentTierCaption.AddThemeColorOverride("font_color", effective switch
            {
                AgentMode.Developer => AgentRisk,
                AgentMode.Director => AgentGreen,
                _ => AgentBlue
            });
            _agentTierText.Text = (_agentSettings.Mode == AgentMode.TextOnly ? "● " : "") + "纯文本";
            _agentTierDirector.Text = (_agentSettings.Mode == AgentMode.Director ? "● " : "") + "导演模式";
            _agentTierDeveloper.Text = _agentPendingDeveloper
                ? "再次点击确认开发"
                : (_agentSettings.Mode == AgentMode.Developer ? "● 开发" : "开发");
            Paint(_agentTierText, _agentSettings.Mode == AgentMode.TextOnly ? AgentBlue : AgentGray);
            Paint(_agentTierDirector, _agentSettings.Mode == AgentMode.Director ? AgentGreen : AgentGray);
            Paint(_agentTierDeveloper,
                _agentPendingDeveloper || _agentSettings.Mode == AgentMode.Developer ? AgentRisk : AgentGray);
            _agentDevState.Text = _agentPendingDeveloper
                ? "开发权限：待二次确认"
                : effective == AgentMode.Developer ? "开发权限：已开启" : "开发权限：已关闭";
            _agentDevState.AddThemeColorOverride("font_color", _agentPendingDeveloper
                ? AgentRisk
                : effective == AgentMode.Developer ? AgentGreen : AgentGray);
            _agentRisk.AddThemeColorOverride("font_color",
                _agentPendingDeveloper || effective == AgentMode.Developer ? AgentRisk : AgentGray);
            Paint(_agentPrefix, _agentSettings.Placement == AgentPlacement.Prefix ? AgentBlue : AgentGray);
            Paint(_agentSuffix, _agentSettings.Placement == AgentPlacement.Suffix ? AgentBlue : AgentGray);
            if (!_agentDialog.Visible) _agentText.Text = _agentSettings.Addon;
            string source = custom ? "当前生效：自定义" : fallback ? "当前生效：默认模板" : "当前生效：空占位";
            if (_agentDialog.Visible && _agentText.Text != _agentSettings.Addon)
                source += string.IsNullOrWhiteSpace(_agentText.Text)
                    ? "　·　待保存：清空（保存后回退" + (fallback ? "默认模板" : "空占位") + "）"
                    : "　·　待保存：自定义输入";
            _agentSource.Text = source;
            _agentSource.AddThemeColorOverride("font_color",
                custom ? AgentBlue : fallback ? AgentGreen : AgentGray);
            _agentDebug.Visible = effective == AgentMode.Developer && !_agentPendingDeveloper;
        }

        private void ShowAgentDiagnostic(AgentResult result)
        {
            string detail = result.Detail ?? "";
            var clean = new System.Text.StringBuilder();
            foreach (char c in detail)
            {
                if (clean.Length >= 120) break;
                clean.Append(char.IsControl(c) ? ' ' : c);
            }
            _agentDiagnostic.Text = "Code " + result.Code + " · Value " +
                (result.Value?.ToString(CultureInfo.InvariantCulture) ?? "（无）") + " · Detail " +
                (clean.Length == 0 ? "（无）" : clean.ToString());
            _agentDiagnostic.AddThemeColorOverride("font_color", result.Code switch
            {
                AgentCode.Applied or AgentCode.Ready => AgentGreen,
                AgentCode.Forbidden or AgentCode.Failed or AgentCode.InvalidSchema or AgentCode.Conflict => AgentRisk,
                _ => AgentBlue
            });
        }
    }
}
