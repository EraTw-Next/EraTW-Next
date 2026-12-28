#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private LoadingLandscape _landscape = null!;
        private NextWorkbench _owner = null!;
        private NativeFrame _frame = null!;
        private Panel _settings = null!;
        private Control _veil = null!, _sceneList = null!, _targetList = null!;
        private Button? _profileReturn;
        private Button _size = null!, _motion = null!, _speed = null!, _checkpointSettings = null!;
        internal bool Menu { get; private set; }
        private sealed record Option(NativeChoice Choice, string Title, bool Interaction, int Index, string Group, bool Active, bool? IsOn);
        private readonly List<Option> _options = [];
        private readonly List<Button> _buttons = [];
        private readonly List<Button> _rows = [];
        private readonly List<Button> _items = [];

        private Button KeyButton(Control parent, string label, float x, float y, float w, float h,
            Action click, int size = 17, List<Button>? group = null)
        {
            var button = AddButton(parent, label, x, y, w, h, () => {
                if (!_owner.ScrollReady() || !parent.IsVisibleInTree() || OutsideDialog ||
                    ScrollModal && !_veil.IsAncestorOf(parent)) return;
                click();
            }, size);
            button.AccessibilityName = label;
            button.MouseForcePassScrollEvents = false;
            (group ?? _buttons).Add(button);
            return button;
        }

        internal async Task<bool> BuildAsync(NextWorkbench owner, string? folder)
        {
            _owner = owner;
            ProjectionTrace? startup = owner._traceProjection ? new ProjectionTrace() : null;
            Size = new Vector2(1920, 1080);
            ClipContents = true;
            MouseForcePassScrollEvents = false;
            FocusMode = FocusModeEnum.All;
            _still = owner.ReduceMotion;
            _bold = new FontVariation { BaseFont = _song, VariationEmbolden = .6f };
            LoadScrollPreferences();
            _betaScene = At(this, new Control { Name = "BetaScene", MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
            _betaScene.AddChild(_landscape = new LoadingLandscape { Name = "UnmappedLandscape" });
            _sky = MediaLayer(-8, -8, 1936, 1096, true);
            BuildCast();
            if (!await owner.YieldBootFrame(budgeted: true)) return false;
            BuildEffects();
            BuildLocationCard();
            startup?.Part("scene");
            if (!await owner.YieldBootFrame(budgeted: true, probe: "scene")) return false;
            BuildReading();
            startup?.Part("text");
            if (!await owner.YieldBootFrame(budgeted: true, probe: "text")) return false;
            BuildSides();
            if (!await owner.YieldBootFrame(budgeted: true)) return false;
            BuildStatusTools();
            startup?.Part("sidebar");
            if (!await owner.YieldBootFrame(budgeted: true, probe: "sidebar")) return false;
            _reading.VisibilityChanged += () => { if (_shop) _allActions.Visible = _reading.Visible; };
            // The visible panel owns its rectangle. The layer itself has no hit area.
            _veil = new Control { Name = "BetaVeil", MouseFilter = MouseFilterEnum.Ignore,
                MouseForcePassScrollEvents = false, Visible = false, Size = new Vector2(1920, 1080) };
            // Inherit the live theme a page at a time, between media pumps.
            AddChild(_veil);
            _veil.VisibilityChanged += () => {
                CancelGesture();
                if (!_veil.Visible) _reportReturn = null;
                if (!_veil.IsVisibleInTree()) _profileReturn = null;
                if (AtlasMenu(_frame)) _allActions.Visible = !_veil.Visible;
                if (!_veil.Visible && _profileArt is not null) _profileArt.Texture = null;
            };
            BuildWindow();
            startup?.Part("window");
            BuildAtlas(folder);
            startup?.Part("atlas");
            if (!await owner.YieldBootFrame(budgeted: true, probe: "atlas")) return false;
            BuildQuickSettings();
            if (!await owner.YieldBootFrame(budgeted: true)) return false;
            if (!await BuildScrollSettingsAsync(owner)) return false;
            startup?.Part("settings");
            if (!await owner.YieldBootFrame(budgeted: true, probe: "settings")) return false;
            BuildBetaPanels();
            startup?.Part("panels");
            if (!await owner.YieldBootFrame(budgeted: true)) return false;
            // The launch drawer can change the theme while this hidden
            // view is being built. Do not replay unrelated audio preferences.
            _themeIndex = DrawerTheme(null, _themeIndex);
            (_locale, _night) = (BetaThemes[_themeIndex].Locale, BetaThemes[_themeIndex].Night);
            startup?.Part("mount");
            startup?.Report(0, "SCROLL_BUILD");
            _message = At(this, new Label { Name = "BetaMessage", MouseFilter = MouseFilterEnum.Ignore,
                Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, 490, 118, 940, 66);
            _message.AddThemeFontOverride("font", _sans);
            _message.AddThemeFontSizeOverride("font_size", 17);
            VisibilityChanged += () => { if (!Visible) { CancelGesture(); PlayBetaEffect("clear"); } };
            return true;
        }

        private TextureRect MediaLayer(float x, float y, float w, float h, bool backdrop) =>
            At(_betaScene, new TextureRect {
                MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = backdrop ? TextureRect.StretchModeEnum.KeepAspectCovered : TextureRect.StretchModeEnum.KeepAspectCentered
            }, x, y, w, h);

        internal void BindMedia(Texture2D? backdrop, Texture2D? target)
        {
            bool letterbox = backdrop != null && backdrop.GetWidth() < backdrop.GetHeight();
            _landscape.Visible = backdrop == null || letterbox;
            _sky.StretchMode = letterbox ? TextureRect.StretchModeEnum.KeepAspectCentered :
                TextureRect.StretchModeEnum.KeepAspectCovered;
            _sky.Texture = backdrop;
            var previous = Lead.Texture;
            if (previous == target) return;
            // A same-frame portrait edit must not reassign companions, camera or AI context.
            if (_frame is not null && ReferenceEquals(_owner._shown, _frame) &&
                previous is not null && target is not null && _cast.TryGetValue(Lead, out var actor) &&
                actor.IsTarget && PortraitNumber(actor) == _owner.MediaActorKey)
            {
                Lead.Texture = target;
                if (BetaProfileVisible && ReferenceEquals(_profilePerson, actor))
                    SetProfilePortrait(target, _owner._mediaPortraitChoice, owned: false);
                SyncPortraitRow(actor);
                return;
            }
            Lead.Texture = target;
            if (_frame is not null && ReferenceEquals(_owner._shown, _frame) && IsVisibleInTree())
            {
                BindCast(_frame);
                ApplyStageLight();
            }
        }

        private void History()
        {
            if (!_owner.ScrollReady() || _frame.TimeoutMs > 0 || !_reading.Visible) return;
            PauseDisplay();
            CancelGesture();
            CancelBetaAdvice();
            _owner.ShowHistoryPage(_owner._historyPaths.Count - 1, returnFocus: this);
        }

        internal bool TrialOpenCheckpoint()
        {
            OpenSettings();
            if (_quickCheckpoint.Disabled || !_quickCheckpoint.IsVisibleInTree()) return false;
            _quickCheckpoint.EmitSignal(BaseButton.SignalName.Pressed);
            return _owner._checkpointPanel.Visible;
        }

        private void ShowLayer(Panel page, Button? profileEntry = null)
        {
            if (!_veil.Visible && !_owner.OpenPanel(UiLayer.Menu, () => CloseOverlay(true),
                focusFallback: RestoreOverlayFocus)) return;
            CancelGesture();
            _reportReturn = null;
            _timedCatalogue = false;
            // A portrait's secondary menu has no direct toolbar entry to return to.
            _profileReturn = _veil.Visible ? null : profileEntry;
            if (_intent.Visible) ToggleIntent(false);
            foreach (var panel in new[] { _quickSettings, _settings, _windowPanel, _atlas, _actorMenu, _profile, _report })
                panel.Visible = panel == page;
            page.MouseForcePassScrollEvents = false;
            _veil.Show();
            UpdateOverlayInput();
            if (IsVisibleInTree()) FocusOverlay(false);
        }

        private void UpdateOverlayInput() => _veil.MouseFilter = ScrollModal ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;

        private void RestoreOverlayFocus()
        {
            if (!_veil.IsVisibleInTree()) return;
            // An authored "return" can be a VM choice. Recover to the local
            // dismissal control, even when the first visible pin is enabled.
            if (_atlas.IsVisibleInTree() && _atlasDismiss is { } close && ReturnFocus(close)) return;
            if (_profile.IsVisibleInTree() && ReturnFocus(_profileClose)) return;
            FocusOverlay(false);
        }

        private void FocusOverlay(bool reverse)
        {
            var keys = _veil.FindChildren("*", "Button", true, false).OfType<Button>()
                .Where(key => key.IsVisibleInTree() && !key.Disabled && key.FocusMode == FocusModeEnum.All);
            var next = reverse ? keys.LastOrDefault() : keys.FirstOrDefault();
            if (next is not null) next.GrabFocus();
            else GrabFocus();
        }

        private (NativeFrame Frame, Panel Parent, Button Entry)? _reportReturn;

        internal bool BackFromReport()
        {
            if (_reportReturn is not { } origin || !_report.IsVisibleInTree() ||
                _owner._overlays.Top != UiLayer.Menu || !ReferenceEquals(_frame, origin.Frame) ||
                !_owner.ScrollReady() || !IsInstanceValid(origin.Entry) || origin.Entry.IsQueuedForDeletion() ||
                !origin.Parent.IsAncestorOf(origin.Entry) || origin.Entry.Disabled ||
                (origin.Parent == _atlas && !_mapKeys.Contains(origin.Entry))) return false;
            _reportReturn = null;
            CancelGesture();
            _report.Hide();
            origin.Parent.Show();
            UpdateOverlayInput();
            origin.Entry.GrabFocus();
            return true;
        }

        internal void CloseOverlay()
        {
            if (!BackFromReport()) CloseOverlay(false);
        }

        private void CloseOverlay(bool restoreProfileFocus)
        {
            var actor = _actorMenu.IsVisibleInTree() ? _inspected :
                BetaProfileVisible && _profileReturn == null ? _profilePerson : null;
            var actorEntry = actor == null ? null :
                _sceneNames.Find(slot => ReferenceEquals(slot.Person, actor))?.Key;
            var entry = restoreProfileFocus && _profile.IsVisibleInTree() ? _profileReturn : null;
            var focus = GetViewport().GuiGetFocusOwner();
            _timedCatalogue = false;
            _atlas.Hide();
            _veil.Hide();
            CancelGesture();
            if (entry is not null && _owner.ScrollReady() && GodotObject.IsInstanceValid(entry) &&
                !entry.IsQueuedForDeletion() && entry.IsVisibleInTree() && !entry.Disabled &&
                entry.FocusMode == FocusModeEnum.All && (entry == _playerKey || entry == _actorKey))
                entry.GrabFocus();
            else if (actorEntry != null && _owner.ScrollReady() && CanReturnFocus(actorEntry)) ReturnFocus(actorEntry);
            else if (AtlasMenu(_frame) && _allActions.IsVisibleInTree() && _owner.ScrollReady()) _allActions.GrabFocus();
            else if (focus is null || _veil.IsAncestorOf(focus)) GrabFocus();
            _owner._overlays.Closed(UiLayer.Menu);
        }

        internal void Present(NativeFrame frame, bool menu, string speaker, string raw, ProjectionTrace? timing)
        {
            bool renewSide = menu && RenewSide(frame);
            var inspecting = BetaProfileVisible ? _profilePerson : _actorMenu.IsVisibleInTree() ? _inspected : null;
            var inspectedSlot = renewSide && inspecting != null && _owner._overlays.Top == UiLayer.Menu
                ? _sceneNames.Find(slot => ReferenceEquals(slot.Person, inspecting)) : null;
            bool keepCatalogue = _timedCatalogue && _windowPanel.IsVisibleInTree() &&
                _owner._overlays.Top == UiLayer.Menu && !_owner._privacy && menu &&
                _frame is { } prior && frame.TimeoutMs > 0 && SameMapWait(prior, frame) &&
                KeyOf(prior).SameDecision(KeyOf(frame)) && frame.RequestId > prior.RequestId &&
                frame.Revision > prior.Revision;
            int activeCard = keepCatalogue ? _items.FindIndex(card => card.HasFocus()) : -1;
            int catalogueOffset = keepCatalogue ? _port.ScrollVertical : 0;
            bool continued = SameEmptyTravelPage(_frame, frame);
            bool keepEntry = continued && _allActions.HasFocus();
            bool browsing = continued && _veil.Visible && _owner._overlays.Top == UiLayer.Menu;
            bool keepMap = browsing && _atlas.Visible;
            if (browsing && _report.Visible && _reportReturn is { } origin &&
                origin.Parent == _atlas && ReferenceEquals(_frame, origin.Frame) && _mapKeys.Contains(origin.Entry))
            {
                // Keep the text and reading position the player opened. Only
                // the local return target follows a new, still empty poll.
                _reportReturn = (frame, _atlas, origin.Entry);
                keepMap = true;
            }
            // Only the same read-only page can retain an in-flight local click.
            if (keepMap) CancelReadingGesture();
            else
            {
                CancelGesture(renewSide);
                if (!keepCatalogue && inspectedSlot is null)
                {
                    _timedCatalogue = false;
                    _veil.Hide(); _atlas.Hide();
                    _owner._overlays.Closed(UiLayer.Menu);
                }
            }
            _items.Clear();
            ClearButtons(_searchKeys);
            bool sameWait = _frame is not null && _frame.LoadEpoch == frame.LoadEpoch &&
                _frame.ContentEpoch == frame.ContentEpoch && (NativeDecision.KeepsTextDraft(_frame, frame) ||
                NativeDecision.KeepsChoicePage(_frame, frame));
            if (!sameWait || _frame!.Region?.Current?.Room != frame.Region?.Current?.Room ||
                _frame.Region?.Current?.Area != frame.Region?.Current?.Area)
            {
                CancelBetaAdvice();
                PlayBetaEffect("clear");
                _message.Hide();
                _focusPerson = null;
                _chosenPersonId = null;
                ClearButtons(_rows);
                _lastCommon = -1;
                _group = "";
                _folded = false;
                _actorActions.GetParent<ScrollContainer>().ScrollVertical = 0;
                _selfActions.GetParent<ScrollContainer>().ScrollVertical = 0;
                _targetList.GetParent<ScrollContainer>().ScrollVertical = 0;
                _manualAnswerExpanded = false;
                if (_answer.HasImeText()) _answer.CancelIme();
                if (DialogueInput.HasImeText()) DialogueInput.CancelIme();
                _answer.Clear(); DialogueInput.Clear(); _localWords = "";
                if (_intent.Visible) ToggleIntent(false, restoreFocus: false);
            }
            timing?.Part("retire");
            bool keepDirectory = sameWait && _directoryView.IsVisibleInTree() &&
                _group is ("全部" or "交流" or "日常" or "休憩") && NativeDecision.KeepsChoicePage(_frame, frame) &&
                !_intent.Visible && !_answer.HasFocus() && _inventoryStep is null;
            string page = _group;
            int offset = _directoryPort.ScrollVertical;
            int selected = keepDirectory ? _catalogue.FindIndex(key => key.HasFocus()) : -1;
            // The VM can republish an identical text prompt faster than a
            // full HUD theme pass. Rebind its controls and permits every time,
            // but keep the surrounding paper, fonts and gallery styles.
            bool repeatPrompt = sameWait && _question is { TimeoutMs: > 0, ButtonSurface: null } previous &&
                frame is { TimeoutMs: > 0, ButtonSurface: null } && KeyOf(previous).SameDecision(KeyOf(frame)) &&
                IsNativeConfirmation(frame) && !AtlasMenu(frame) && !HomeMenu(frame);
            bool resumeDigits = repeatPrompt && _question is { } priorQuestion &&
                frame.RequestId > priorQuestion.RequestId && frame.Revision > priorQuestion.Revision &&
                ReferenceEquals(_owner._choiceBinding, priorQuestion) && _owner._hotkeys.Digits.Length > 0 &&
                !_owner.PresentationOwnsInput && !_owner._privacy && IsVisibleInTree();
            // A wheel over the prompt moves the reader without moving keyboard focus.
            bool keepReading = repeatPrompt && !resumeDigits && !_owner.PresentationOwnsInput &&
                !_owner._privacy && !_veil.Visible && !OutsideDialog;
            var previousBody = keepReading ? _confirmBody : null;
            bool readingAnswer = previousBody?.HasFocus() == true;
            var previousText = keepReading ? _answerBody : null;
            var previousPreview = previousBody?.Text;
            var previousOffset = previousBody?.GetVScrollBar().Value ?? 0;
            int revealed = _revealedAnswer;
            int focusedAnswer = repeatPrompt ? _answerKeys.FindIndex(b => b.HasFocus()) : -1;
            if (HomeMenu(frame)) PrepareHomeStep(frame);
            ObserveChoice(frame);
            RecordChanges(_frame, frame);
            _frame = frame; Menu = menu; _suggestions = null; _showingAdvice = false; _searchNote = "";
            var place = (frame.Region ?? UnmappedRegion).Current;
            bool title = frame.FunctionName == "SYSTEM_TITLE" || frame.AtBuiltInTitle;
            string location = title ? _owner.MediaSceneLabel : !string.IsNullOrWhiteSpace(place?.Name)
                ? place!.Name! : _owner.MediaSceneKey.Length > 0 ? _owner.MediaSceneLabel : "";
            _emblem = ScrollPaper.ResolveEmblem(speaker);
            // Avoid resolving a retired portrait against the incoming cast.
            if (inspectedSlot != null && BetaProfileVisible) _profilePerson = null;
            timing?.Part("decision");
            BindCast(frame);
            timing?.Part("cast");
            SetLocationCard(frame, location, title);
            timing?.Mark("reset");
            BindOptions(frame);
            timing?.Part("commands");
            ResetReading(speaker, raw);
            timing?.Mark("options");
            // Rebind fresh permissions, but lay out just the reader's current
            // page on a repeated timed prompt. A different question starts over.
            if (!repeatPrompt || _answerAnchor >= frame.Choices.Length) _answerAnchor = 0;
            SyncStatusTools(frame);
            timing?.Part("tools");
            BindWorldHud(frame);
            timing?.Part("world");
            ObserveAiMemory(frame);
            ObserveAiPlan(frame);
            ObserveAiNarration(frame);
            timing?.Mark("hud");
            FillSides(renewSide, timing);
            timing?.Mark("sides");
            if (inspectedSlot != null)
            {
                if (_sceneNames.Contains(inspectedSlot))
                {
                    _inspected = inspectedSlot.Person;
                    if (BetaProfileVisible)
                    {
                        // Keep the open text and reading position. Rebind only live portrait controls.
                        _profilePerson = inspectedSlot.Person;
                        _profileClose.FocusNext = new NodePath("");
                        ShowProfilePortrait(_profilePerson);
                        SyncPortraitRow(_profilePerson);
                        if (GetViewport().GuiGetFocusOwner() is null) _profileClose.GrabFocus();
                    }
                    if (!RefreshTimedWorldRows()) Refresh();
                    return;
                }
                CloseOverlay(false);
            }
            if (keepCatalogue)
            {
                // Keep the reading position only. Old buttons are disabled and
                // queued for deletion by BindOptions, including any held press.
                EnsureCatalogue(frame);
                foreach (var card in _catalogue) card.Show();
                _items.AddRange(_catalogue);
                if (!RefreshTimedWorldRows()) Refresh();
                Zoom(0);
                _port.ScrollVertical = catalogueOffset;
                if ((uint)activeCard < (uint)_items.Count && !_items[activeCard].Disabled)
                    _items[activeCard].GrabFocus();
                else if (GetViewport().GuiGetFocusOwner() is not { } owner || !_windowPanel.IsAncestorOf(owner))
                    _dismiss.GrabFocus();
                return;
            }
            if (keepDirectory && PaperMenu && _owner.ScrollReady())
            {
                OpenList(false, page);
                _directoryPort.ScrollVertical = offset;
                if ((uint)selected < (uint)_catalogue.Count && !_catalogue[selected].Disabled &&
                    _catalogue[selected].IsVisibleInTree()) _catalogue[selected].GrabFocus();
                return;
            }
            if (keepMap)
            {
                _mode.Text = _storyMode = "地图选择" + (frame.AuthorShowsTimer ? " · 限时" : "");
                _hint.Text = _storyHint = "收起后可从「" + _allActions.Text + "」重新查看";
                return;
            }
            if (repeatPrompt && ReferenceEquals(_question, frame))
            {
                StyleActionButtons(_rows.Concat(_confirmButtons.Where(key => !UsesHudStyle(key))));
                TintModernHud(timedRefresh: true);
                if (_confirmBody == previousBody && previousText == _answerBody &&
                    _confirmBody.IsVisibleInTree() && !_owner.PresentationOwnsInput &&
                    !_veil.Visible && !_intent.Visible && !_notice.Visible && !OutsideDialog)
                {
                    // Restore focus before the offset. Focusing an abbreviated
                    // answer may reveal its full caption at the top of the paper.
                    bool onAnswer = (uint)focusedAnswer < (uint)_answerKeys.Count && !_answerKeys[focusedAnswer].Disabled;
                    if (onAnswer) _answerKeys[focusedAnswer].GrabFocus();
                    else if (readingAnswer)
                    {
                        // A caption is a preview inside the existing scroll port.
                        // Fitting the whole sheet to it changes the scroll range.
                        _revealedAnswer = revealed;
                        if (_confirmBody.Text != previousPreview)
                        {
                            _confirmBody.Text = previousPreview!;
                            _confirmBody.ScrollToParagraph(0);
                        }
                        _confirmBody.GrabFocus();
                    }
                    if (_confirmBody.Text == previousPreview)
                        _confirmBody.GetVScrollBar().Value = previousOffset;
                    if (readingAnswer || onAnswer) return;
                }
                // Only carry the typed value. Button presses belong to the retired wait.
                if (resumeDigits && _owner._hotkeys.Digits.Length > 0 && !_owner.PresentationOwnsInput &&
                    !_veil.Visible && !_intent.Visible && !_notice.Visible && !OutsideDialog)
                {
                    _owner._choiceBinding = frame;
                    _owner._hotkeys.RefreshChoices(ShortcutValues(frame), _answerStart);
                    _owner._shortcuts.RefreshPreview();
                    if (_owner._hotkeys.PreviewIndex >= 0) return;
                }
            }
            else if (!RefreshTimedWorldRows()) Refresh(timing);
            timing?.Mark("paint");
            if (keepEntry && _allActions.IsVisibleInTree() && !_allActions.Disabled && !_owner.PresentationOwnsInput &&
                !_owner._privacy)
            {
                _allActions.GrabFocus();
                return;
            }
            if (!_owner.PresentationOwnsInput && IsVisibleInTree() && !(sameWait && (DialogueInput.HasFocus() || _answer.HasFocus())))
            {
                if ((uint)focusedAnswer < (uint)_answerKeys.Count && !_answerKeys[focusedAnswer].Disabled)
                    _answerKeys[focusedAnswer].GrabFocus();
                else if (_training && !sameWait && !_readingNotice && !_notice.Visible) _categories[0].GrabFocus();
                else if (!sameWait || !_rows.Any(key => key.HasFocus())) FocusWait();
            }
        }

        private static void ClearButtons(List<Button> group, int start = 0)
        {
            for (int i = start; i < group.Count; i++)
            {
                var b = group[i];
                b.Disabled = true;
                b.Hide();
                b.QueueFree();
            }
            group.RemoveRange(start, group.Count - start);
        }

        private void StyleActionButtons(System.Collections.Generic.IEnumerable<Button> buttons, bool timedRows = false)
        {
            var p = CurrentLook;
            var token = BetaThemes[_themeIndex];
            foreach (var b in buttons)
            {
                if (!b.IsVisibleInTree() && _settings.IsAncestorOf(b)) continue;
                // TintModernHud supplies the complete style for these rows.
                // Avoid a temporary theme and layout invalidation while held.
                if (timedRows && _right.IsAncestorOf(b) && UsesHudStyle(b)) continue;
                bool? state = b == _auto ? BetaAutoEnabled :
                    b.HasMeta("native_checked") ? b.GetMeta("native_checked").AsBool() : null;
                bool marked = b == _settingTabs[_settingIndex] || b.Text == BetaThemeName || _categories.Contains(b) && b.Text == _group ||
                    state == true || b == _agent && _suggestions is { Length: > 0 } ||
                    b == _answerToggle && _manualAnswerExpanded || b.HasMeta("native_active");
                b.BeginBulkThemeOverride();
                try
                {
                    StyleButton(b, Colors.Transparent, null, marked ? p.AccentText : p.Ink, p.AccentText, 0, token.Radius, marked);
                    if (state is bool on) SwitchInk(b, p, on);
                    else if (_categories.Contains(b) || _paperActions.IsAncestorOf(b) || PaperMenu && b == _allActions)
                    {
                        Color fill = new(marked ? p.ActiveSealBg : p.ChromeBg, 1);
                        Color ink = WorkbenchSurface.Legible(marked ? p.ActiveText : p.Ink, fill, 7);
                        b.AddThemeStyleboxOverride("normal", Box(fill, marked ? p.AccentBar : p.ChromeBorder,
                            marked ? 2 : 1, token.Radius, 6, 3));
                        b.AddThemeColorOverride("font_color", ink);
                        b.AddThemeColorOverride("font_focus_color", ink);
                        b.AddThemeColorOverride("font_hover_color", WorkbenchSurface.Legible(p.AccentText, p.HoverBg));
                        b.AddThemeColorOverride("font_pressed_color", WorkbenchSurface.Legible(p.AccentText, p.PressedBg));
                    }
                }
                finally { b.EndBulkThemeOverride(); }
            }
        }

        internal void StyleGallery()
        {
            var p = CurrentLook;
            var token = BetaThemes[_themeIndex];
            _owner.TintGallery(p.Ink, p.Muted, p.ChromeBg, p.AccentBar, p.ChromeBorder,
                p.ChromeInner, p.ChromeShadow, _locale, token.CutProfile, token.Pattern, token.Radius);
        }

        private void Refresh(ProjectionTrace? timing = null)
        {
            var p = CurrentLook;
            var token = BetaThemes[_themeIndex];
            ApplyStageLight();
            _auto.Text = BetaAutoEnabled ? "自动开" : "自动关";
            Paper.SetScene(_locale, _emblem);
            Paper.UseScrim(p.AccentBar, p.AccentText, p.ChromeInner, p.ChromeShadow);
            Paper.SetLook(_night, _still, Speaker.Visible);
            if (_scrimRect?.Material is ShaderMaterial scrimMat)
            {
                var sCol = new Color(token.ScrimRgb);
                var aCol = new Color(token.Secondary);
                scrimMat.SetShaderParameter("scrim_rgb", new Vector3(sCol.R, sCol.G, sCol.B));
                scrimMat.SetShaderParameter("accent_rgb", new Vector3(aCol.R, aCol.G, aCol.B));
                scrimMat.SetShaderParameter("pattern_mode", token.Pattern);
                scrimMat.SetShaderParameter("panel_size", _scrimRect.Size);
            }
            timing?.Part("paper");
            if (_atlas.IsVisibleInTree()) TintAtlas();
            TintNoticeBar(p, _systemBody.GetVScrollBar());
            TintWorldNotice(p);
            _shopEnergyBar.Color = p.AccentBar;
            _baseBars[0].Color = p.AccentBar;
            _baseBars[1].Color = p.AccentText;
            // 保留 StyleBoxFlat 与真实 BgColor.A，确保 HudSnapshot().opacity 等测试探针兼容
            timing?.Part("tints");
            var style = Box(p.ChromeBg, p.ChromeBorder, token.Width, token.Radius, 0, 0, p.ChromeShadow, 8);
            foreach (var panel in new[] { _left, _right, _quickSettings, _settings, _windowPanel, _atlas, _actorMenu, _profile, _report, _notice, _confirm, _intent })
            {
                panel.AddThemeStyleboxOverride("panel", style);
                ApplyReliefChrome(panel, p, token);
                panel.GetChild<Control>(0).QueueRedraw();
            }
            var island = Box(p.ChromeBg, p.ChromeBorder, 0, token.Radius, 0, 0, p.ChromeShadow, 6);
            island.BorderColor = p.ChromeBorder;
            island.BorderWidthBottom = token.Width;
            _locPanel.AddThemeStyleboxOverride("panel", island);
            _topPanel.AddThemeStyleboxOverride("panel", island);
            _navigationStrip.AddThemeStyleboxOverride("panel", island);
            ApplyReliefChrome(_navigationStrip, p, token);
            _navigationDeco.QueueRedraw();
            ApplyReliefChrome(_locPanel, p, token);
            ApplyReliefChrome(_topPanel, p, token);
            _locDeco.QueueRedraw();
            _topDeco.QueueRedraw();
            _message.AddThemeStyleboxOverride("normal", Box(new Color(p.ChromeBg, .95f), p.ChromeBorder, 1, token.Radius, 12, 6, p.ChromeShadow, 6));
            _message.AddThemeColorOverride("font_color", p.Ink);
            timing?.Part("relief");
            if (_paintedTheme != _themeIndex)
            {
                foreach (var r in _rules) r.Color = p.Rule;
                foreach (var l in _inkLabels) l.AddThemeColorOverride("font_color", p.Ink);
                foreach (var l in _accentLabels) l.AddThemeColorOverride("font_color", p.AccentText);
                foreach (var l in _mutedLabels) l.AddThemeColorOverride("font_color", p.Muted);
            }
            _tspText.AddThemeColorOverride("font_color",
                NativeStatus.ReadNumber(_frame, "timeStopped") is > 0 ? p.AccentText : p.Ink);
            // A translucent paper has no fixed luminance. Outline the headings
            // against the illustration and give each tab its own opaque ink pair.
            foreach (var label in new[] { _roleTitle, _selfTitle, _shopEnergy, _directoryTitle, _emptyGroup, _noInteraction })
            {
                label.AddThemeColorOverride("font_color", Colors.White);
                label.AddThemeColorOverride("font_outline_color", Colors.Black);
                label.AddThemeConstantOverride("outline_size", 4);
            }
            // Layout is presentational. An open settings drawer blocks
            // submissions, but it must not block reflow of the current question.
            if (_question is { } ask && _confirmBody.GetThemeFontSize("normal_font_size") != PromptFont)
                SizeQuestion(ask, resizing: true);
            timing?.Part("labels");
            // TintModernHud supplies the full style for ordinary answers.
            StyleActionButtons(_buttons.Concat(_rows).Concat(_items).Concat(_directoryItems)
                .Concat(_confirmButtons.Where(key => !UsesHudStyle(key))));
            timing?.Part("buttons");
            // These controls sit over illustrated scenery rather than on a panel.
            foreach (var tab in new[] { _toolsKey, _itemLookup, _inventoryStop })
            {
                bool current = ReferenceEquals(tab, _itemLookup) && BrowsingItems;
                StyleButton(tab, new Color(current ? p.ActiveSealBg : p.ChromeBg, 1),
                    current ? p.AccentBar : p.ChromeBorder, current ? p.ActiveText : p.Ink,
                    p.AccentText, 1, token.Radius);
            }
            foreach (var input in new[] { _answer, DialogueInput, _aiUrl, _aiModel, _aiSecret, _aiLimit })
            {
                var inputNormal = Box(p.InputBg, p.InputBorder, 1, token.Radius, 12);
                inputNormal.BorderWidthTop = 2;
                inputNormal.BorderColor = p.ChromeShadow;
                input.AddThemeStyleboxOverride("normal", inputNormal);
                input.AddThemeStyleboxOverride("read_only", inputNormal);
                input.AddThemeStyleboxOverride("focus", Box(p.InputBg, p.FocusBorder, 1, token.Radius, 12));
                input.AddThemeColorOverride("font_color", p.Ink);
                input.AddThemeColorOverride("font_uneditable_color", p.Muted);
                input.AddThemeColorOverride("font_placeholder_color", p.InputPlaceholder);
                input.AddThemeColorOverride("caret_color", p.Ink);
            }
            Speaker.AddThemeColorOverride("font_color", p.SpeakerInk);
            timing?.Part("inputs");
            if (_veil.IsVisibleInTree()) RefreshSettingsLabels();
            if (_muteMaster?.IsVisibleInTree() != true) SyncMuteKey();
            timing?.Part("settings");
            var readingFont = _sansReading ? _sans : _song;
            Passage.AddThemeFontOverride("normal_font", readingFont);
            Passage.AddThemeFontSizeOverride("normal_font_size", _type);
            Passage.AddThemeConstantOverride("line_separation", Mathf.RoundToInt(_type * 1.65f - readingFont.GetHeight(_type)));
            foreach (var body in new[] { Passage, _noticeBody, _systemBody, _rolePromptBody, _reportText, _profileText })
                body.AddThemeColorOverride("default_color", p.Ink);
            timing?.Part("font");
            _owner.StyleScrollPassage(Passage);
            _noticeBody.AddThemeFontSizeOverride("normal_font_size", PromptFont);
            if (_question == null || _interactionPrompt.Visible)
                _systemBody.AddThemeFontSizeOverride("normal_font_size", PromptFont);
            timing?.Part("passage");
            TintProfile();
            if (_owner._checkpointPanel.Visible) StyleGallery();
            timing?.Part("gallery");
            TintModernHud();
            timing?.Part("chrome");
            _paintedTheme = _themeIndex;
        }
    }
}
