#nullable enable
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private Button _hudAuthor = null!, _hudSettings = null!, _hudPrivacy = null!, _hudSystem = null!;
        private Button _revealText = null!;
        private Label _optionCount = null!;
        private Control _footerRule = null!;
        private Button[] _playbackKeys = [], _footerKeys = [];

        private void BuildModernHud()
        {
            // Preserve the existing buttons and their wait-specific bindings. Children
            // of the reading paper use its own origin, 786 pixels below the stage.
            _playbackKeys = [_historyKey, _auto, _revealText, _hideTextKey, _audioKey, _allActions];
            _footerKeys = [_playerKey, _actorKey, _noticeKey, _artKey, _intentKey, _answerToggle];
            // The HUD owns every state for these keys. Leave the mute switch
            // with the general switch painter, including its checked state.
            foreach (var key in _playbackKeys)
                if (key != _audioKey) _buttons.Remove(key);
            foreach (var key in _footerKeys) _buttons.Remove(key);
            foreach (var key in new[] { _showText, _sendAnswer, _directory, _changeTarget, _intentAction, _hudPrivacy })
                _buttons.Remove(key);
            _intentKey.Position = _answerToggle.Position;
            _revealText.Text = _revealText.AccessibilityName = "显文";
            _revealText.TooltipText = "立即显示本页余文";
            _historyKey.TooltipText = "正文上滚或按 Page Up 回顾 · Esc 返回";
            _hideTextKey.TooltipText = "暂时隐藏正文";
            _allActions.TooltipText = "切换行动面板或返回当前选项";
            _playerKey.TooltipText = "玩家档案";
            _actorKey.TooltipText = "当前人物档案";
            _artKey.TooltipText = "美术与场景";
            _historyKey.Name = "ScrollHistory";
            _audioKey.Name = "ScrollMute";
            _artKey.Name = "ScrollArt";
            _revealText.Name = "ScrollReveal";
            _hideTextKey.Name = "ScrollHide";
            _playerKey.Name = "ScrollPlayer";
            _actorKey.Name = "ScrollActor";
            _noticeKey.Name = "ScrollMessages";
            _intentKey.Name = "ScrollIntent";
            _directory.Name = "ActionDirectory";
            _changeTarget.Name = "ActionChangeTarget";
            _nav.Name = "ActionCategories";
            _targetList.Name = "CurrentActions";

            int x = 1254;
            foreach (var button in _playbackKeys)
            {
                int width = button == _allActions ? 162 : button == _audioKey ? 92 : 82;
                button.Position = new Vector2(x, button.GetParent() == _reading ? -42 : 744);
                button.Size = new Vector2(width, 40);
                button.AddThemeFontSizeOverride("font_size", 17);
                x += width + (button == _audioKey ? 12 : 4);
            }

            // An open rule, with a single folded-diamond mark where the footer's
            // state text starts. This control never competes with text selection.
            _footerRule = At(_reading, new Control {
                Name = "PaperFooterRule", MouseFilter = MouseFilterEnum.Ignore
            }, 211, 226, 992, 8);
            _footerRule.Draw += () => {
                var p = CurrentLook;
                var tint = new Color(p.ChromeBorder, .67f);
                _footerRule.DrawLine(new Vector2(0, 4), new Vector2(370, 4), tint);
                _footerRule.DrawLine(new Vector2(390, 4), new Vector2(992, 4), tint);
                _footerRule.DrawPolyline([new(376, 4), new(380, 0), new(384, 4), new(380, 8), new(376, 4)],
                    p.AccentText, 1.3f, true);
            };
        }

        private sealed record HudStyle(StyleBoxFlat Plain, StyleBoxFlat Selected, StyleBoxFlat Hover,
            StyleBoxFlat Pressed, StyleBoxFlat Ring, StyleBoxFlat Disabled,
            Color Paper, Color Ink, Color SealInk, Color HoverInk, Color Muted);
        private HudStyle? _hudStyle;

        private HudStyle MakeHudStyle(Palette p)
        {
            var paper = new Color(p.ChromeBg, 1f);
            var border = new Color(p.ChromeBorder, .72f);
            var ink = WorkbenchSurface.Legible(p.Ink, paper, 7);
            var muted = WorkbenchSurface.Legible(p.Muted, paper, 4.5f);
            var accent = WorkbenchSurface.Legible(p.AccentText, paper, 4.5f);
            var seal = paper.Lerp(new Color(p.AccentBar, 1f), .47f);
            var sealInk = WorkbenchSurface.Legible(p.Ink, seal, 7);
            int radius = BetaThemes[_themeIndex].Radius;

            // Reuse style resources across a menu's rows. Opaque pairs are intentional:
            // every button in these groups can sit directly over bright scene artwork.
            var plain = Box(paper, border, 1, radius, 6, 3);
            var selected = Box(seal, p.AccentText, 1, radius, 6, 3);
            selected.BorderWidthBottom = 3;
            var hoverFill = paper.Lerp(new Color(p.AccentBar, 1), .22f);
            var hover = Box(hoverFill, p.AccentText, 1, radius, 6, 3);
            var pressed = Box(seal, p.ChromeInner, 1, radius, 6, 3);
            var ring = Box(Colors.Transparent, accent, 2, radius, 6, 3);
            var disabled = Box(paper, new Color(border, .35f), 1, radius, 6, 3);
            var hoverInk = WorkbenchSurface.Legible(p.Ink, hoverFill, 7);

            return new(plain, selected, hover, pressed, ring, disabled, paper, ink, sealInk, hoverInk, muted);
        }

        private void TintModernHud()
        {
            var palette = CurrentLook;
            // CurrentLook invalidates all style resources on palette changes.
            bool samePalette = _hudStyle != null;
            var style = _hudStyle ??= MakeHudStyle(palette);
            if (!samePalette) _footerRule.QueueRedraw();

            void Paint(Button key, bool active = false)
            {
                if (key.HasMeta("native_checked") || key.HasMeta("cost_label"))
                {
                    StyleActionButton(key);
                    return;
                }
                active |= key.HasMeta("native_active");
                var normal = active ? style.Selected : style.Plain;
                // Only this painter owns these two resources. New rows and
                // changed selection states still receive all ten overrides.
                if (samePalette && key.HasThemeStyleboxOverride("normal") &&
                    key.GetThemeStylebox("normal") == normal) return;
                key.BeginBulkThemeOverride();
                try
                {
                    key.AddThemeStyleboxOverride("normal", normal);
                    key.AddThemeStyleboxOverride("hover", style.Hover);
                    key.AddThemeStyleboxOverride("pressed", style.Pressed);
                    key.AddThemeStyleboxOverride("focus", style.Ring);
                    key.AddThemeStyleboxOverride("disabled", style.Disabled);
                    key.AddThemeColorOverride("font_color", active ? style.SealInk : style.Ink);
                    key.AddThemeColorOverride("font_focus_color", active ? style.SealInk : style.Ink);
                    key.AddThemeColorOverride("font_hover_color", style.HoverInk);
                    key.AddThemeColorOverride("font_pressed_color", style.SealInk);
                    key.AddThemeColorOverride("font_disabled_color", style.Muted);
                }
                finally { key.EndBulkThemeOverride(); }
            }

            foreach (var key in _playbackKeys)
                if (key != _audioKey) Paint(key, key == _allActions || key == _auto && BetaAutoEnabled);
            foreach (var key in _footerKeys) Paint(key, key == _answerToggle && _manualAnswerExpanded);
            foreach (var key in _categories) Paint(key, key.Text == _group);
            foreach (var key in _rows)
            {
                if (_paperActions.IsAncestorOf(key) || _right.IsAncestorOf(key)) Paint(key);
                else StyleActionButton(key);
            }
            foreach (var key in _directoryItems) Paint(key);
            foreach (var key in _confirmButtons)
                if (key != _sendAnswer) Paint(key);
            Paint(_tripKey);
            Paint(_showText, true);
            Paint(_sendAnswer, true);
            Paint(_directory, _directoryView.Visible);
            Paint(_changeTarget);
            Paint(_intentAction);
            Paint(_hudPrivacy, true);

            if (samePalette) return;
            foreach (var label in new[] { _mode, _hint, _rolePromptTitle })
            {
                label.AddThemeColorOverride("font_outline_color", new Color(style.Paper, .95f));
                label.AddThemeConstantOverride("outline_size", 3);
            }
        }
    }
}
