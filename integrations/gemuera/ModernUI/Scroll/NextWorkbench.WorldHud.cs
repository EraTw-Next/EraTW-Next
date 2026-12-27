#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    // A background may finish loading between two input waits. The scroll
    // already shares the texture via BindMedia. Share its reveal, too.
    private void RefreshWorldHud() => _scroll?.RefreshWorldArt();

    private sealed partial class ScrollView
    {
        private bool _worldNoticeStyled;
        private Label _worldNotice = null!;
        private Button _roleToggle = null!;
        private NextPortraitStage? _speakingPortrait;

        [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_worldNotice), nameof(_roleToggle))]
        private void BuildWorldHud()
        {
            _worldNotice = At(_betaScene, new Label
            {
                Name = "ScrollWorldNotice", Visible = false,
                MouseFilter = MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            }, 480, 82, 960, 44);
            _worldNotice.AddThemeFontOverride("font", _sans);
            _worldNotice.AddThemeFontSizeOverride("font_size", 21);
            _roleToggle = KeyButton(_reading, "角色标注", 1254, -36, 108, 36, ToggleWorldRoles);
            _roleToggle.Name = "LiveRoleToggle";
            _roleToggle.ToggleMode = true;
            _roleToggle.TooltipText = "切换原文和已核实的角色标注，不推进剧情";
            if (_owner._previewOriginalW1Portrait)
            {
                _speakingPortrait = At(_betaScene, new NextPortraitStage
                {
                    Name = "ScrollSpeakingPortrait", Assets = _owner._originalPortraitAssets,
                    Visible = false, MouseFilter = MouseFilterEnum.Ignore
                }, 660, 76, 600, 668);
            }
        }

        private void TintWorldNotice(Palette p)
        {
            if (_worldNoticeStyled || _worldNotice is not { Visible: true }) return;
            _worldNotice.AddThemeStyleboxOverride("normal", Box(new Color(p.ChromeBg, .97f),
                p.ChromeBorder, 1, BetaThemes[_themeIndex].Radius, 12, 7, p.ChromeShadow, 6));
            _worldNotice.AddThemeColorOverride("font_color", p.Ink);
            _worldNotice.Size = new Vector2(960, 44);
            _worldNoticeStyled = true;
        }

        internal void BindWorldHud(NativeFrame frame)
        {
            if (_worldNotice is null) BuildWorldHud();
            bool shop = _owner.ObserveAuthoredShopWait(frame);
            string? notice = _owner.ObservedWorldNotice(frame) ?? (shop ? "原生商店" : null);
            _worldNotice.Text = notice ?? "";
            _worldNotice.Visible = notice != null;
            if (notice != null) TintWorldNotice(CurrentLook);
            _roleToggle.Visible = !Menu && _owner.LiveRolesAvailable &&
                frame is { InputType: "EnterKey" or "AnyKey", FunctionName: "COM300", Region.Action.Function: "COM300" };
            _roleToggle.Disabled = frame.TimeoutMs > 0;
            _roleToggle.SetPressedNoSignal(_owner._showLiveRoles && _roleToggle.Visible);

            if (_roleToggle.Visible)
                ProjectWorldDialogue();
            else
            {
                _speakingPortrait?.ShowOriginal(false);
                // An authored shop's prose and the current appearance/equipment
                // observation belong on the page even when the message log is
                // collapsed. Never replay a prior menu or a previous TARGET.
                if (_original.Length != 0 || frame.Region is not { Status: "observed" } ||
                    frame.FunctionName is not ("SHOW_SHOP" or "MENU")) return;
                var prose = new List<string>();
                for (var node = _owner._screen.Last; node != null && node.Value.Sequence > _owner._scrollStart;
                    node = node.Previous)
                {
                    var line = node.Value;
                    if (line.MenuPreview != null || string.IsNullOrWhiteSpace(line.Raw)) continue;
                    if (frame.FunctionName == "SHOW_SHOP" ? line.Function == "SHOW_SHOP"
                        : line.Function is "LOOK_AT" or "SHOW_EQUIP_2") prose.Add(line.Raw);
                }
                if (prose.Count == 0) return;
                prose.Reverse();
                _original = string.Join("\n", prose);
                DisplayPassage();
            }
        }

        private void ToggleWorldRoles()
        {
            if (!_roleToggle.Visible || _roleToggle.Disabled || !_owner.LiveRolesAvailable ||
                !ReferenceEquals(_owner._shown, _frame) || !ReferenceEquals(_owner._boundScroll, _frame)) return;
            _owner._showLiveRoles = !_owner._showLiveRoles;
            _roleToggle.SetPressedNoSignal(_owner._showLiveRoles);
            ProjectWorldDialogue();
            RevealPassage();
        }

        private void ProjectWorldDialogue()
        {
            var newest = _owner._screen.Last;
            bool roles = _owner._showLiveRoles;
            string? name = roles && newest != null ? _owner.LiveSpeakerName(newest.Value) : null;
            var rows = new List<string>();
            // Use surviving screen lines, not raw append history. An empty WAIT
            // can retain the last line of dialogue, never its speaker identity.
            for (var node = newest; node != null && node.Value.Sequence > _owner._scrollStart; node = node.Previous)
            {
                var line = node.Value;
                if (line.MenuPreview != null || !StorySource(line.Function) && line.RolePreview is null) continue;
                rows.Add(roles && (node != newest || name is null) ? line.RolePreview ?? line.Raw : line.Raw);
            }
            if (rows.Count == 0 && _owner._scrollText.Length == 0 && newest is not null &&
                newest.Value.Function == _frame.FunctionName && newest.Value.MenuPreview is null &&
                newest.Value.Sequence == _owner._speakingThrough)
                rows.Add(newest.Value.Raw);
            rows.Reverse();
            _original = rows.Count > 0 ? string.Join("\n", rows) : _owner._scrollText;
            Speaker.Text = name ?? "";
            DisplayPassage();
            RefreshWorldArt();
        }

        private int _paintedTheme = -1;

        // Even the first local route can have an 80 ms deadline. Reuse
        // only the surrounding theme. Present has already rebound the
        // actions, status and input identity for this particular wait.
        private bool RefreshTimedWorldRows()
        {
            if (_paintedTheme != _themeIndex || _question != null || PaperMenu || (_veil.Visible && !_timedCatalogue) ||
                _frame.TimeoutMs <= 0 || _frame.Primitive != null || _frame.ButtonSurface != null) return false;
            bool local = _frame is { FunctionName: "COM400", Region: { Status: "observed", MapMode: "LOCAL" } }
                && !AtlasMenu(_frame);
            bool empty = _frame is { FunctionName: "COM604" or "OTHERREGIONS", Choices.Length: 0 };
            if (!local && !empty) return false;

            ApplyStageLight();
            Paper.SetScene(_locale, _emblem);
            Paper.SetLook(_night, _still, Speaker.Visible);
            var p = CurrentLook;
            _tspText.AddThemeColorOverride("font_color",
                NativeStatus.ReadNumber(_frame, "timeStopped") is > 0 ? p.AccentText : p.Ink);
            StyleActionButtons(_rows, timedRows: true);
            StyleActionButtons(_items);
            TintModernHud(timedRefresh: true);
            return true;
        }

        internal void RefreshWorldArt()
        {
            var backdrop = _owner._localBackdrop;
            var tint = backdrop?.Texture != null && ReferenceEquals(_sky.Texture, backdrop.Texture)
                ? backdrop.SelfModulate : Colors.White;
            if (_sky.SelfModulate != tint) _sky.SelfModulate = tint;
            if (_speakingPortrait is not { } stage) return;
            stage.SetReducedMotion(_still);
            stage.ShowOriginal(Speaker.Visible && _reading.Visible && _localWords.Length == 0 &&
                ReferenceEquals(_owner._shown, _frame) && _owner.CanStageOriginalSpeaker(_frame) &&
                NextBridge.Matches(_frame.SessionId, _frame.RequestId, _frame.Revision));
        }
    }
}
