#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private Label _quickKeys = null!;
        private Panel _profile = null!, _report = null!, _actorMenu = null!;
        private RegionPerson? _inspected, _profilePerson;
        private Button _profileClose = null!, _reportClose = null!;
        private MediaPicture? _profilePicture;
        private ImageTexture? _profileOwned;
        private Label _actorMenuName = null!, _monogram = null!;
        internal bool BetaProfileVisible => _profile.IsVisibleInTree();
        internal bool BetaLayerVisible => _veil.IsVisibleInTree();
        private Label _profileName = null!, _reportTitle = null!, _emotion = null!;
        private Button _questKey = null!;
        private Control _profileOverview = null!, _questPage = null!;
        private Label _questSummary = null!;
        private TextureRect _profileArt = null!;
        private RichTextLabel _profileText = null!, _reportText = null!;
        private readonly ColorRect[] _profileBars = new ColorRect[4];
        private readonly Label[] _metrics = new Label[4];

        private void LoadScrollPreferences()
        {
            using var prefs = new ConfigFile();
            if (prefs.Load(ScrollPrefs) == Error.Ok)
            {
                string id = prefs.GetValue("appearance", "theme", "").AsString();
                _themeIndex = Math.Max(0, Array.FindIndex(BetaThemes, entry => entry.Id == id));
                _rate = Math.Clamp(prefs.GetValue("appearance", "rate", 36).AsInt32(), 0, 90);
                _still = prefs.GetValue("appearance", "still", _still).AsBool();
                _useTab = prefs.GetValue("control", "tab", true).AsBool();
                _useRightClick = prefs.GetValue("control", "right_click", true).AsBool();
                _sansReading = prefs.GetValue("appearance", "sans", false).AsBool();
                _autoPace = Math.Clamp(prefs.GetValue("appearance", "pace", 30).AsInt32(), 15, 60);
                if (prefs.HasSectionKey("sound", "mute"))
                    _rememberedMute = prefs.GetValue("sound", "mute").AsBool();
            }
            SyncReducedMotion();
            (_locale, _night) = (BetaThemes[_themeIndex].Locale, BetaThemes[_themeIndex].Night);
        }

        private void SyncReducedMotion()
        {
            _owner._appliedReducedMotion = _still;
            _owner._worldRoster?.SetReducedMotion(_still);
        }

        private void ApplyScrollPreferences(int index)
        {
            SyncReducedMotion();
            _themeIndex = index;
            var theme = BetaThemes[index];
            (_locale, _night) = (theme.Locale, theme.Night);
            Refresh();
            _owner._savedScrollAppearance = TryUpdatePlayerProfile(ScrollPrefs, prefs => WriteScrollPreferences(prefs, theme.Id));
            if (!_owner._savedScrollAppearance) ShowBetaMessage("未能保存偏好，仅在本次游戏生效。");
        }

        private void WriteScrollPreferences(ConfigFile prefs, string themeId)
        {
            prefs.SetValue("appearance", "theme", themeId);
            prefs.SetValue("appearance", "size", _type);
            prefs.SetValue("appearance", "rate", _rate);
            prefs.SetValue("appearance", "still", _still);
            prefs.SetValue("control", "tab", _useTab);
            prefs.SetValue("control", "right_click", _useRightClick);
            prefs.SetValue("appearance", "sans", _sansReading);
            prefs.SetValue("appearance", "pace", _autoPace);
            prefs.SetValue("sound", "volume", MasterLevel);
            if (_rememberedMute is bool mute) prefs.SetValue("sound", "mute", mute);
        }

        private RichTextLabel ScrollBody(Control parent, float x, float y, float w, float h)
        {
            var body = At(parent, new RichTextLabel { BbcodeEnabled = false, SelectionEnabled = true,
                ScrollActive = true, MouseForcePassScrollEvents = false, AutowrapMode = TextServer.AutowrapMode.WordSmart }, x, y, w, h);
            body.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            body.AddThemeFontOverride("normal_font", _sans);
            body.AddThemeFontSizeOverride("normal_font_size", 16);
            body.AddThemeConstantOverride("line_separation", 6);
            return body;
        }

        private Panel _quickSettings = null!;
        private Button _quickSize = null!, _quickMotion = null!, _quickSpeed = null!, _quickCheckpoint = null!;

        private void ThemeChoices(Control page, float x, int y, float width, int height, int gap, int size)
        {
            float stride = (width + gap) / BetaThemes.Length;
            for (int i = 0; i < BetaThemes.Length; i++)
            {
                int index = i;
                var key = KeyButton(page, BetaThemes[i].Name, x + i * stride, y, stride - gap, height,
                    () => ApplyScrollPreferences(index), size);
                key.Name = BetaThemes[i].Id;
            }
        }

        private void EffectChoices(Control page, int x, int y, int stride, int width, int height)
        {
            (string Id, string Caption)[] effects = [("gloom_filter", "阴沉"), ("vignette_pulse", "心跳"),
                ("blood_splash", "冲击"), ("screen_shake", "震屏"), ("clear", "清空演出")];
            for (int i = 0; i < effects.Length; ++i)
            {
                var (effect, label) = effects[i];
                KeyButton(page, label, x + i * stride, y, width, height, () => PlayBetaEffect(effect)).Name = effect;
            }
        }

        private void ToggleMotion()
        {
            _still = !_still;
            ApplyScrollPreferences(_themeIndex);
        }

        private void CycleSpeed()
        {
            _rate = _rate switch { 18 => 36, 36 => 72, 72 => 0, _ => 18 };
            if (_rate == 0) RevealPassage();
            ApplyScrollPreferences(_themeIndex);
        }

        private void BuildQuickSettings()
        {
            _quickSettings = CreateChrome(_veil, 490, 230, 940, 620, out _);
            _quickSettings.Name = "BetaSettings";
            AddLabel(_quickSettings, "阅读与外观", 32, 22, 330, 42, 26, _inkLabels);
            KeyButton(_quickSettings, "关闭", 818, 20, 90, 42, CloseOverlay);
            AddRule(_quickSettings, 32, 82, 876);
            ThemeChoices(_quickSettings, 32, 106, 876, 48, 10, 19);
            KeyButton(_quickSettings, "－", 32, 194, 55, 44, () => ChangeSize(-1));
            _quickSize = KeyButton(_quickSettings, "字号", 92, 194, 160, 44, () => ChangeSize(21 - _type));
            KeyButton(_quickSettings, "＋", 257, 194, 55, 44, () => ChangeSize(1));
            _quickMotion = KeyButton(_quickSettings, "减少动态", 340, 194, 185, 44, ToggleMotion);
            _quickSpeed = KeyButton(_quickSettings, "速度", 537, 194, 185, 44, CycleSpeed);
            KeyButton(_quickSettings, "还原阅读设置", 734, 194, 174, 44, () => {
                _type = 21; _rate = 36; _still = _owner.ReduceMotion; ApplyScrollPreferences(0);
            });
            AddRule(_quickSettings, 32, 265, 876);
            AddLabel(_quickSettings, "舞台预览", 32, 284, 600, 32, 19, _accentLabels);
            EffectChoices(_quickSettings, 32, 334, 177, 166, 46);
            AddRule(_quickSettings, 32, 412, 876);
            ModPreviewButton(_quickSettings, 32, 446, 180, 48);
            _quickCheckpoint = KeyButton(_quickSettings, "存读档", 230, 446, 180, 48, OpenGallery);
            KeyButton(_quickSettings, "AI 连接", 428, 446, 130, 48, OpenAiSettings);
            KeyButton(_quickSettings, "矢量排演", 574, 446, 138, 48, () => OpenAiPreview(vector: true));
            _quickKeys = AddLabel(_quickSettings, "", 32, 539, 876, 38, 18, _mutedLabels, true);
            _quickKeys.Name = "QuickKeyHint";
            KeyButton(_quickSettings, "更多设置", 728, 446, 180, 48, () => {
                ShowLayer(_settings);
                _checkpointSettings.Disabled = !HasCheckpointProfile;
                SelectSettingsPage(0);
            });
        }

        private void BuildBetaPanels()
        {
            _report = CreateChrome(_veil, 535, 215, 850, 650, out _);
            _report.Name = "BetaReport";
            _reportTitle = AddLabel(_report, "", 30, 18, 650, 46, 23, _inkLabels);
            _reportClose = KeyButton(_report, "关闭", 730, 18, 94, 42, CloseOverlay);
            AddRule(_report, 30, 76, 790);
            _reportText = ScrollBody(_report, 30, 98, 790, 524);
            _reportText.FocusMode = FocusModeEnum.All;
            _reportText.AccessibilityName = "提示正文";
            _reportText.TooltipText = "方向键滚动 · Page Up / Page Down 翻页 · Home / End 首尾";

            _actorMenu = CreateChrome(_veil, 224, 92, 238, 108, out _);
            _actorMenuName = AddLabel(_actorMenu, "", 12, 8, 148, 38, 19, _inkLabels);
            KeyButton(_actorMenu, "关闭", 164, 8, 62, 38, CloseOverlay);
            KeyButton(_actorMenu, "镜头聚焦", 12, 54, 103, 40, () => {
                CloseOverlay();
                if (_inspected is not null) FocusActor(_inspected);
            });
            KeyButton(_actorMenu, "查看档案", 123, 54, 103, 40, () => OpenProfile(_inspected));

            _profile = CreateChrome(_veil, 640, 330, 640, 420, out _);
            _profile.Name = "BetaProfile";
            _profileArt = At(_profile, new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore }, 14, 14, 200, 348);
            _monogram = AddLabel(_profile, "", 14, 14, 200, 348, 62, _accentLabels, false, HorizontalAlignment.Center);
            _emotion = AddLabel(_profile, "", 14, 366, 200, 40, 16, _mutedLabels, true, HorizontalAlignment.Center);
            _profileName = AddLabel(_profile, "", 232, 14, 214, 40, 22, _inkLabels);
            _questKey = KeyButton(_profile, "委托", 456, 14, 82, 36, () => SetQuestPage(!_questPage.Visible));
            _profileClose = KeyButton(_profile, "关闭", 544, 14, 82, 36, () => CloseOverlay(true));
            _profile.VisibilityChanged += () =>
            {
                if (_profile.IsVisibleInTree() || !GodotObject.IsInstanceValid(_profileArt)) return;
                var person = _profilePerson;
                _profilePerson = null;
                _profilePicture = null;
                _profileArt.Texture = null;
                _profileOwned?.Dispose();
                _profileOwned = null;
                if (person is null || !_portraitRows.TryGetValue(person, out var row)) return;
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !_veil.Visible &&
                        LivePortraitRow(row) && row.NameKey.IsVisibleInTree() && _owner.ScrollReady() &&
                        GetViewport().GuiGetFocusOwner() == this) row.NameKey.GrabFocus();
                }).CallDeferred();
            };
            _profileOverview = At(_profile, new Control(), 232, 66, 390, 340);
            for (int i = 0; i < 4; ++i)
            {
                _metrics[i] = AddLabel(_profileOverview, "", 0, 43 * i, 380, 25, 16, _inkLabels, true);
                _profileBars[i] = Meter(_profileOverview, 0, 27 + 43 * i, 380);
            }
            _profileText = ScrollBody(_profileOverview, 0, 187, 390, 153);

            _questPage = At(_profile, new Control { Visible = false }, 232, 66, 390, 340);
            AddLabel(_questPage, "委托簿", 0, 0, 380, 36, 19, _accentLabels);
            AddRule(_questPage, 0, 42, 380);
            _questSummary = AddLabel(_questPage, "", 0, 56, 380, 40, 22, _inkLabels);
        }

        private void SetQuestPage(bool open)
        {
            _profileOverview.Visible = !open;
            _questPage.Visible = open;
            _questKey.Text = _questKey.AccessibilityName = open ? "返回" : "委托";
            if (open)
                _questSummary.Text = _frame.AcceptedQuestCount switch {
                    null => "暂时无法读取委托数量。",
                    0 => "暂无已受理的委托。",
                    int count => $"已受理 {count} 项委托"
                };
            if (_questKey.IsVisibleInTree()) _questKey.GrabFocus();
        }

        private void TintProfile()
        {
            var p = CurrentLook;
            for (int i = 0; i < _profileBars.Length; ++i)
                _profileBars[i].Color = i % 2 == 0 ? p.AccentBar : p.AccentText;
            _vitalBars[0].Color = _tspBar.Color = p.AccentBar;
            _vitalBars[1].Color = p.AccentText;
        }

        private void OpenSettings()
        {
            string navigation = _owner._preferences.Current.PrivacyKey == 6
                ? "F6 隐私遮屏　　Tab 移动焦点" : "返回主界面后 F6 切换操作区";
            _quickKeys.Text = navigation + "　　Ctrl+F 查找选项　　Esc 收起浮层";
            ShowLayer(_quickSettings);
            RefreshSettingsLabels();
            _quickCheckpoint.Disabled = !HasCheckpointProfile;
            _quickSize.GrabFocus();
        }

        private void OpenGallery()
        {
            if (!HasCheckpointProfile) return;
            CloseOverlay();
            CancelBetaAdvice();
            _owner.OpenCheckpointModal();
        }

        private bool RouteReportKey(InputEventKey key)
        {
            if (!_report.IsVisibleInTree() || _owner._overlays.Top != UiLayer.Menu ||
                _owner._overlays.Concealed || key.CtrlPressed || key.AltPressed || key.MetaPressed) return false;
            if (key.Keycode == Key.Tab)
            {
                if (key.Pressed && !key.Echo)
                {
                    if (_reportClose.HasFocus()) _reportText.GrabFocus();
                    else _reportClose.GrabFocus();
                }
                return true;
            }
            if (key.ShiftPressed || key.Keycode is not
                (Key.Up or Key.Down or Key.Pageup or Key.Pagedown or Key.Home or Key.End)) return false;
            if (!key.Pressed) return true;
            var bar = _reportText.GetVScrollBar();
            double line = _reportText.GetThemeFontSize("normal_font_size") +
                _reportText.GetThemeConstant("line_separation");
            double page = Math.Max(line, bar.Page - line);
            bar.Value = key.Keycode switch
            {
                Key.Home => 0, Key.End => bar.MaxValue,
                Key.Up => bar.Value - line, Key.Down => bar.Value + line,
                Key.Pageup => bar.Value - page, _ => bar.Value + page
            };
            return true;
        }

        private void ModPreviewButton(Panel parent, int x, int y, int width, int height)
        {
            Button? entry = null;
            entry = KeyButton(parent, "Mod 外观", x, y, width, height, () =>
            {
                OpenReport("Mod 外观 · 差异预览", BetaModPreview());
                _reportReturn = (_frame, parent, entry!);
            });
        }

        private void OpenReport(string title, string text)
        {
            _reportTitle.Text = title;
            _reportText.Text = text;
            _reportText.ScrollToLine(0);
            ShowLayer(_report);
        }

        private void OpenActorMenu(RegionPerson actor)
        {
            _inspected = actor;
            _actorMenuName.Text = actor.Name ?? "在场人物";
            ShowLayer(_actorMenu);
        }

        private void SetProfilePortrait(Texture2D? texture, MediaPicture? picture, bool owned)
        {
            var old = _profileOwned;
            _profileOwned = owned ? texture as ImageTexture : null;
            _profileArt.Texture = texture;
            _profilePicture = picture;
            _emotion.Text = picture?.Label ?? "暂无立绘";
            _monogram.Text = texture is null && _profileName.Text.Length != 0
                ? System.Globalization.StringInfo.GetNextTextElement(_profileName.Text) : "";
            if (old != texture) old?.Dispose();
        }

        private void ShowProfilePortrait(RegionPerson? person)
        {
            if (person is not null && PortraitNumber(person) is { } number)
            {
                if (ActorLayer(person) is { } layer)
                {
                    var picture = layer == Lead ? _owner._mediaPortraitChoice : _companionPictures.GetValueOrDefault(layer);
                    SetProfilePortrait(layer.Texture, picture, owned: false);
                    return;
                }
                if (!person.IsTarget && _owner._mediaPeople.TryGetValue(number, out var media))
                {
                    var preferred = _owner._mediaPreferences.GetValueOrDefault("actor:" + number);
                    foreach (var picture in media.Variants.OrderByDescending(item => item.File == preferred))
                    {
                        if (_owner.LoadMediaPicture(picture) is not { } texture) continue;
                        SetProfilePortrait(texture, picture, owned: true);
                        return;
                    }
                }
            }
            SetProfilePortrait(null, null, owned: false);
        }

        private void OpenProfile(RegionPerson? actor, bool player = false)
        {
            bool target = !player && actor is { IsTarget: true };
            var person = player ? (_frame.Region ?? UnmappedRegion).People.FirstOrDefault(p => p.Index == NativeStatus.ReadNumber(_frame, "master")) : actor;
            _questKey.Visible = player;
            SetQuestPage(false);
            _profileName.Size = new Vector2(player ? 214 : 286, 40);
            _profileName.Text = player ? ReadCharacterText(_frame, "masterCallName") ?? ReadCharacterText(_frame, "masterName") ?? "玩家"
                : actor?.Name ?? "在场人物";
            _profilePerson = player ? null : person;
            _profileClose.FocusNext = new NodePath("");
            long? Vital(int slot, string key)
            {
                if (player) return NativeStatus.ReadNumber(_frame, key);
                if (actor is null) return null;
                var field = actor.Fields.FirstOrDefault(f => f.Variable == "BASE" && f.Unit == "native-base-unit" &&
                    f.Indices.Length == 2 && f.Indices[0] == actor.Index && f.Indices[1] == slot && f.Unknown is null);
                return long.TryParse(field?.Value?.ToString(), out long value) ? value : null;
            }
            void Metric(int i, string name, long? value, long? max = null)
            {
                _metrics[i].Text = $"{name}　{value?.ToString() ?? "—"}" + (max is > 0 ? $" / {max}" : "");
                float? width = value is long current && max is > 0
                    ? 380 * Math.Clamp((float)current / max.Value, 0, 1) : null;
                _profileBars[i].GetParent<Control>().Visible = !player || width.HasValue;
                _profileBars[i].Size = new Vector2(width ?? 0, 3);
            }
            Metric(0, "体力", Vital(0, "health"), player ? NativeStatus.ReadNumber(_frame, "healthMax") : null);
            Metric(1, "气力", Vital(1, "spirit"), player ? NativeStatus.ReadNumber(_frame, "spiritMax") : null);
            if (player)
            {
                Metric(2, "金钱", ReadMetric(_frame, "money"));
                Metric(3, "精力", ReadMetric(_frame, "energy"), NativeStatus.ReadNumber(_frame, "energyMax"));
                _profileText.Text = string.Join("\n", new[] { NativeStatus.Describe(_frame), _playerState.TrimStart(' ', '·'), _interaction }
                    .Where(line => line.Length > 0));
            }
            else
            {
                var relation = actor is null ? null : ProjectObservedRelationships(actor);
                Metric(2, "好感", relation?.Affection);
                Metric(3, "信赖", relation?.Trust);
                _profileText.Text = actor is null ? "当前没有可确认的在场角色。" :
                    target ? _owner._targetInfo.Overview.Text + "\n" + _interaction : "同场人物 · 镜头焦点不会改变当前游戏对象。";
            }
            _profileText.ScrollToLine(0);
            ShowLayer(_profile, player ? _playerKey : _actorKey);
            ShowProfilePortrait(_profilePerson);
            if (_profilePerson is { } shown && _portraitRows.TryGetValue(shown, out var row))
            {
                SyncPortraitRow(shown);
                _sceneList.GetParent<ScrollContainer>().EnsureControlVisible(row.Count);
            }
        }
    }
}
