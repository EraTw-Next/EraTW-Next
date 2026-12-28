#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private readonly Button[] _settingTabs = new Button[6];
        private readonly Control[] _settingPages = new Control[6];
        private int _settingIndex;
        private Label _pageTitle = null!, _pageHint = null!, _typeSample = null!, _levelCaption = null!;
        private Button _fullScreen = null!, _tabShortcut = null!, _rightClick = null!, _muteMaster = null!;
        private Button _scrollPace = null!, _readFont = null!;
        private bool _useTab = true, _useRightClick = true, _sansReading;
        private int _autoPace = 30;
        private static readonly string[] PageTitles = ["画面", "阅读", "控制", "声音", "AI 连接", "委托与记忆"];
        private static readonly string[] PageHints = [
            "主题随选随换。试放只影响舞台，不会改变游戏。",
            "示例随字号与字体更新，原文和游戏进度不变。",
            "即使关掉快捷键，仍可用「意图」按钮与 Esc。",
            "仅调整游戏主声道，不修改系统音量。",
            "默认离线。连通服务不等于授权外发发言。",
            "一次只确认一步。记忆是对话参考，不是已发生的事件。"
        ];

        private async Task<bool> BuildScrollSettingsAsync(NextWorkbench owner)
        {
            _settings = CreateChrome(_veil, 364, 192, 1192, 696, out _);
            _settings.Name = "AdvancedSettings";
            AddLabel(_settings, "设  置", 42, 24, 178, 52, 32, _accentLabels);
            _pageTitle = AddLabel(_settings, "", 278, 28, 578, 46, 28, _inkLabels);
            KeyButton(_settings, "关闭", 1056, 26, 100, 44, CloseOverlay, 20);
            AddRule(_settings, 34, 88, 1124);
            AddRule(_settings, 236, 112, 1, 454);
            for (int i = 0; i < PageTitles.Length; ++i)
            {
                int page = i;
                var tab = _settingTabs[i] = KeyButton(_settings, PageTitles[i], 34, 120 + 71*i, 174, 52,
                    () => SelectSettingsPage(page), 21);
                tab.Name = $"SettingsTab{i}";
                _settingPages[i] = At(_settings, new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop },
                    278, 126, 860, 424);
            }
            if (!await owner.YieldBootFrame(budgeted: true)) return false;
            // Command and mod review read these live fields, even before
            // visiting settings. Keep exactly one copy of their session state.
            BuildAiConnectionFields(_settingPages[4]);
            if (!await owner.YieldBootFrame(budgeted: true, probe: "settings-connection")) return false;
            _pageHint = AddLabel(_settings, "", 278, 555, 860, 32, 18, _mutedLabels);
            AddRule(_settings, 34, 600, 1124);
            AddLabel(_settings, "Ctrl + ← / →   切换页面", 40, 621, 302, 48, 18, _mutedLabels, true);
            ModPreviewButton(_settings, 547, 621, 153, 46);
            _checkpointSettings = KeyButton(_settings, "存读档", 714, 621, 140, 46, OpenGallery);
            BuildAgentSettings();
            if (!await owner.YieldBootFrame(budgeted: true, probe: "settings-agent")) return false;
            BuildModSettings();
            return true;
        }

        internal void OpenAiSettings()
        {
            ShowLayer(_settings);
            _checkpointSettings.Disabled = !HasCheckpointProfile;
            SelectSettingsPage(4);
        }

        private void EnsureSettingsPage(int index)
        {
            var page = _settingPages[index];
            switch (index)
            {
                case 0 when _fullScreen == null: BuildDisplayPage(page); return;
                case 1 when _typeSample == null: BuildReadingPage(page); return;
                case 2 when _tabShortcut == null: BuildControlsPage(page); return;
                case 3 when _levelCaption == null: BuildSoundPage(page); return;
                case 4 when _aiStatus == null:
                    BuildAiConnectionPage(page);
                    BuildAiNarration(At(page, new Control(), 0, 328, 860, 96));
                    foreach (var edit in new[] { _aiUrl, _aiModel, _aiSecret, _aiLimit })
                        edit.TextChanged += _ => TintGrants();
                    break;
                case 5 when _planBody == null:
                    BuildAiPlanPage(page);
                    AddRule(page, 0, 269, 856);
                    BuildAiMemoryPage(At(page, new Control(), 0, 284, 860, 138));
                    break;
                default: return;
            }
            // Newly built grant buttons repaint after their existing handlers,
            // including revocations. Returning to a tab does not reconnect them.
            foreach (var node in page.FindChildren("*", "Button", true, false))
                if (node is Button key) key.Pressed += TintGrants;
        }

        private void SelectSettingsPage(int page)
        {
            _settingIndex = (page + _settingPages.Length) % _settingPages.Length;
            EnsureSettingsPage(_settingIndex);
            UpdateOverlayInput();
            for (int i = 0; i < _settingPages.Length; i++) _settingPages[i].Visible = _settingIndex == i;
            _pageTitle.Text = PageTitles[_settingIndex];
            _pageHint.Text = PageHints[_settingIndex];
            _settingTabs[_settingIndex].GrabFocus();
            if (_settingIndex == 4) RefreshAiConnectionPage();
            if (_settingIndex == 5) { RefreshAiPlanPage(); RefreshAiMemoryPage(); }
            RefreshSettingsLabels();
        }

        private void BuildDisplayPage(Control page)
        {
            AddLabel(page, "绘卷主题", 0, 0, 450, 38, 21, _accentLabels);
            ThemeChoices(page, 0, 48, 854, 55, 13, 22);
            AddRule(page, 0, 133, 854);
            _fullScreen = KeyButton(page, "全屏", 0, 163, 204, 46, () => {
                var window = GetWindow();
                window.Mode = IsFullscreen() ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen;
                RefreshSettingsLabels();
            });
            _motion = KeyButton(page, "减少动态", 217, 163, 204, 46, ToggleMotion);
            AddLabel(page, "全屏仅本次生效，减少动态可抑制震屏。", 442, 163, 412, 46, 18, _mutedLabels);
            AddRule(page, 0, 244, 854);
            AddLabel(page, "临时演出预览", 0, 267, 420, 40, 21, _accentLabels);
            EffectChoices(page, 0, 320, 173, 160, 50);
        }

        private bool IsFullscreen() => GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;

        private void BuildReadingPage(Control page)
        {
            _typeSample = AddLabel(page, "暮色渐深，参道尽头亮起了灯。", 0, 8, 854, 108, 24, _inkLabels);
            AddRule(page, 0, 125, 854);
            KeyButton(page, "－", 0, 154, 54, 46, () => ChangeSize(-1));
            _size = KeyButton(page, "字号", 62, 154, 168, 46, () => ChangeSize(21 - _type));
            KeyButton(page, "＋", 238, 154, 54, 46, () => ChangeSize(1));
            _readFont = KeyButton(page, "字体", 314, 154, 215, 46, () => {
                _sansReading = !_sansReading; ApplyScrollPreferences(_themeIndex);
            });
            _speed = KeyButton(page, "速度", 548, 154, 300, 46, CycleSpeed);
            _scrollPace = KeyButton(page, "自动滚动", 0, 237, 292, 46, () => {
                _autoPace = _autoPace switch { 15 => 30, 30 => 60, _ => 15 };
                ApplyScrollPreferences(_themeIndex);
            });
            AddLabel(page, "自动模式只滚动当前页，不会自动作答。", 318, 237, 528, 46, 18, _mutedLabels);
            KeyButton(page, "还原阅读设置", 0, 331, 200, 45, () => {
                _type = 21; _rate = 36; _autoPace = 30; _sansReading = false;
                ApplyScrollPreferences(_themeIndex);
            });
        }

        private void BuildControlsPage(Control page)
        {
            _tabShortcut = KeyButton(page, "Tab 意图", 0, 6, 280, 48, () => {
                _useTab = !_useTab; ApplyScrollPreferences(_themeIndex);
            });
            _rightClick = KeyButton(page, "右键收起", 0, 84, 280, 48, () => {
                _useRightClick = !_useRightClick; ApplyScrollPreferences(_themeIndex);
            });
            AddLabel(page, "关闭后 Tab 只用于移动焦点。", 312, 6, 544, 48, 19, _mutedLabels);
            AddLabel(page, "关闭后用 Esc 或浮层的关闭按钮返回。", 312, 84, 544, 48, 19, _mutedLabels);
            AddRule(page, 0, 166, 854);
            AddLabel(page, "阅读时", 0, 202, 240, 38, 21, _accentLabels);
            AddLabel(page, "单击或回车：先瞬显，再翻页　　上滚：回看", 0, 256, 854, 38, 20, _inkLabels);
            AddLabel(page, "输入时由编辑框接管按键。游戏答案与 AI 发言使用不同入口。", 0, 309, 854, 38, 19, _inkLabels);
        }

        private bool? _rememberedMute;

        private void BuildSoundPage(Control page)
        {
            AddLabel(page, "主声道", 0, 8, 260, 42, 21, _accentLabels);
            _levelCaption = AddLabel(page, "", 0, 68, 290, 66, 32, _inkLabels);
            int bus = AudioServer.GetBusIndex("Master");
            void Adjust(int amount)
            {
                int level = Math.Clamp(MasterLevel + amount, 0, 100);
                var settings = _owner._preferences;
                settings.Update(settings.Current with { MasterVolume = level / 100f });
                ApplyScrollPreferences(_themeIndex);
            }
            var quieter = KeyButton(page, "音量 －", 284, 78, 153, 46, () => Adjust(-5));
            var louder = KeyButton(page, "音量 ＋", 452, 78, 153, 46, () => Adjust(5));
            _muteMaster = KeyButton(page, "静音", 620, 78, 221, 46, () => {
                if (_owner.ReadGameMute() is not bool previous || !_owner.TrySetGameMute(!previous)) return;
                _rememberedMute = !previous;
                ApplyScrollPreferences(_themeIndex);
            });
            quieter.Disabled = louder.Disabled = _muteMaster.Disabled = bus < 0;
            AddRule(page, 0, 174, 854);
            AddLabel(page, "这里保存主声道偏好。正文工具条上的静音开关只影响本次运行。", 0, 202, 850, 46, 19, _mutedLabels);
        }

        private int MasterLevel => (int)Math.Round(_owner._preferences.Current.MasterVolume * 100);

        private static string SwitchState(bool on) => on ? "已开启" : "已关闭";

        private static void SwitchInk(Button key, Palette p, bool on)
        {
            // Only the supplied state selects inversion. Theme brightness selects the ink pair.
            Color panel = new Color(p.ChromeBg, 1f);
            bool dark = EraTW.Next.GEmuera.WorkbenchSurface.Contrast(Colors.White, panel) >
                EraTW.Next.GEmuera.WorkbenchSurface.Contrast(Colors.Black, panel);
            Color plainInk = dark ? Colors.White : Colors.Black;
            Color fill = on ? plainInk : panel;
            Color ink = on ? (dark ? Colors.Black : Colors.White) : plainInk;

            int radius = (key.GetThemeStylebox("normal") as StyleBoxFlat)?.CornerRadiusTopLeft ?? 3;
            var normal = Box(fill, radius: radius, padX: 6, padY: 3);
            var hover = Box(fill, new Color(ink, .65f), 1, radius, 6, 3);
            var pressed = Box(fill, ink, 1, radius, 6, 3);
            pressed.BorderWidthTop = 2;
            pressed.ContentMarginTop = 4;
            pressed.ContentMarginBottom = 2;
            if (key.HasMeta("cost_label"))
                normal.ContentMarginRight = hover.ContentMarginRight = pressed.ContentMarginRight = 88;

            key.AddThemeStyleboxOverride("normal", normal);
            key.AddThemeStyleboxOverride("hover", hover);
            key.AddThemeStyleboxOverride("pressed", pressed);
            key.AddThemeStyleboxOverride("hover_pressed", pressed);
            // Focus overlays a separate outline without painting over the state.
            key.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, ink, 3, radius, 6, 3));
            key.AddThemeColorOverride("font_color", ink);
            key.AddThemeColorOverride("font_focus_color", ink);
            key.AddThemeColorOverride("font_hover_color", ink);
            key.AddThemeColorOverride("font_pressed_color", ink);
            key.AddThemeColorOverride("font_hover_pressed_color", ink);
        }

        private void TintGrants()
        {
            var p = CurrentLook;
            if (_aiConnect?.IsVisibleInTree() == true)
            {
                SwitchInk(_aiConnect, p, _aiEnabled);
                SwitchInk(_aiSpeech, p, _aiShare);
                SwitchInk(_aiMemorySend, p, _aiCarry);
                SwitchInk(_aiTitles, p, _aiSendTitles);
            }
            if (_localRecall?.IsVisibleInTree() == true)
            {
                SwitchInk(_localRecall, p, _keepRecall);
                SwitchInk(_slotRecall, p, _saveRecall);
                SwitchInk(_longRecall, p, _keepFull);
                SwitchInk(_shareFull, p, _sendFull);
            }
        }

        private void RefreshSettingsLabels()
        {
            if (!_quickSettings.IsVisibleInTree() && !_settings.IsVisibleInTree()) return;
            var p = CurrentLook;
            var panel = _quickSettings.Visible ? _quickSettings : _settings;
            foreach (var key in _buttons)
                if (key.IsVisibleInTree() && panel.IsAncestorOf(key)) StyleActionButton(key);
            if (_aiUrl.IsVisibleInTree()) StyleInputs(p, _aiUrl, _aiModel, _aiSecret, _aiLimit, _aiWindow);
            void Setting(Button key, string label, bool on)
            {
                key.Text = key.AccessibilityName = label + " · " + SwitchState(on);
                SwitchInk(key, p, on);
            }
            void ReadingButtons(Button size, Button speed)
            {
                size.Text = $"字号   {_type}  ·  复位";
                speed.Text = _rate == 0 ? "正文 · 瞬显" : $"正文 · 每秒 {_rate} 字";
            }
            if (_quickSettings.Visible)
            {
                ReadingButtons(_quickSize, _quickSpeed);
                Setting(_quickMotion, "减少动态", _still);
                return;
            }
            switch (_settingIndex)
            {
                case 0:
                    Setting(_motion, "减少动态", _still);
                    Setting(_fullScreen, "全屏", IsFullscreen());
                    break;
                case 1:
                    ReadingButtons(_size, _speed);
                    _readFont.Text = _sansReading ? "字体 · 黑体" : "字体 · 宋体";
                    _scrollPace.Text = $"自动滚动 · {_autoPace} 像素 / 秒";
                    _typeSample.AddThemeFontOverride("font", _sansReading ? _sans : _song);
                    _typeSample.AddThemeFontSizeOverride("font_size", _type);
                    break;
                case 2:
                    Setting(_tabShortcut, "Tab 展开意图", _useTab);
                    Setting(_rightClick, "右键收起", _useRightClick);
                    break;
                case 3: RefreshVolumeLabel(); break;
                default: TintGrants(); break;
            }
        }

        internal void RefreshVolumeLabel()
        {
            SyncMuteKey();
            if (_levelCaption?.IsVisibleInTree() != true) return;
            int bus = AudioServer.GetBusIndex("Master");
            _levelCaption.Text = bus < 0 ? "无主声道" : $"音量  {MasterLevel}%";
        }
    }
}
