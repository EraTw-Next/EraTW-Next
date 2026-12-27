#nullable enable
using System;
using System.Linq;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private readonly IHotkeyFocusRouter _hotkeys = new HotkeyFocusRouter();
    private HotkeyLayer _shortcuts = null!;
    private PrivacyShield _shield = null!;
    private NativeFrame? _choiceBinding;
    private bool _choiceRevealPending;

    private void InstallShortcuts()
    {
        _shield = new PrivacyShield();
        AddChild(_shield);
        _shield.Bind(this, item => item is NextPortraitStage or EmueraImage);
        _shortcuts = new HotkeyLayer();
        _shortcuts.Bind(_hotkeys, _preferences, ShortcutFocus, ShortcutIndex);
        _shortcuts.Privacy += TogglePrivacy;
        _shortcuts.Settings += ToggleSettings;
        _shortcuts.FullscreenChanged += _drawer.QueueDisplayRefresh;
        BindOverlayInput();
        _shortcuts.CancelPreview += CancelShortcut;
        _shortcuts.FocusLost += InterruptGesture;
        _shortcuts.Preview += PreviewShortcut;
        _shortcuts.HoldStarted += () =>
        {
            _waitPress = null;
            _scroll?.CancelPagePress();
            _scroll?.PauseForGesture();
        };
        AddChild(_shortcuts);
        _preferences.Changed += SyncCurtain;
        TreeExiting += () => _preferences.Changed -= SyncCurtain;
    }

    private void SyncCurtain(PresentationPreferences prefs)
    {
        bool solid = _privacy && prefs.PrivacyCurtain;
        if (_shortcuts.Covered != _privacy) _shortcuts.Covered = _privacy;
        _shield.Apply(_privacy, solid);
    }

    private void TogglePrivacy(bool concealOnly)
    {
        if (_privacy && concealOnly) return;
        if (!_privacy) _overlays.Conceal(FocusOwner);
        _privacy = !_privacy;
        InterruptGesture();
        _mute.SetPrivacy(_privacy);
        SyncCurtain(_preferences.Current);
        _diagnosticSheet.Suspend(_privacy);
        _tools.Suspend(_privacy);
        _confirm.Suspend(_privacy);
        _drawer.Suspend(_privacy);
        _mapNavigation?.Suspend(_privacy);
        if (_privacy) _cancelMediaPicker?.Invoke();
        if (AuthorOpen && _workbench != null)
        {
            if (_privacy) _workbench.CancelPicker();
            _workbench.Visible = !_privacy;
        }
        _checkpointPanel?.SetProcessInput(!_confirm.Visible && !_privacy);
        _diagnosticSheet.SetProcessInput(!_privacy && !_confirm.Visible);
        _tools.SetProcessInput(!_privacy && !_confirm.Visible);
        _mapNavigation?.SetProcessInput(!_confirm.Visible && !_privacy);
        _drawer.SetProcessInput(!_privacy && !_confirm.Visible);
        _boot.SetPrivacy(_privacy);
        if (!_privacy) _overlays.Reveal();
        if (_nativeMain == null) return;
        ObserveSceneMedia();
        RenderCharacterArt();
        SyncPanelInput();
        PlaceFloatingWindows();
    }

    private bool ImageInputHidden => _privacy && (_shown?.Primitive != null ||
        _shown?.ButtonSurface?.Targets.Any(t => t.Sprite != null) == true);

    private bool ShortcutBlocked => _nativeMain == null || _closing || _transitioning || PresentationOwnsInput ||
        ReadingHistory || EditingPalette || MediaPanelOpen || _readingDialog.Visible || _checkpointPanel.Visible ||
        _playerInfo.Dialog.Visible || _targetInfo.Dialog.Visible || Exploring ||
        _presentationFailure != null;

    private bool Accelerating => _hotkeys.IsAccelerating((long)Time.GetTicksMsec()) && !ShortcutBlocked &&
        GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit);

    private int ShortcutIndex(Control? owner)
    {
        if (owner is not Button button) return -1;
        if (_scroll is { Visible: true }) return _scroll.AnswerIndex(button);
        int slot = Array.IndexOf(_choiceButtons, button);
        return slot < 0 ? -1 : _choiceOffset + slot;
    }

    private HotkeyFocus ShortcutFocus(Control? owner, InputEvent input)
    {
        if (ShortcutBlocked || IsFloatingKey(owner)) return HotkeyFocus.Overlay;
        if (owner is LineEdit or TextEdit) return HotkeyFocus.Editing;
        if (input is InputEventMouseButton mouse &&
            (_mediaWindow is { Visible: true } clip && clip.GetGlobalRect().HasPoint(mouse.Position) ||
            _artPanel is { Visible: true } art && art.GetGlobalRect().HasPoint(mouse.Position)))
            return HotkeyFocus.Overlay;
        _hotkeys.ChoiceColumns = _scroll is { Visible: true } ? 1 : _choices.Columns;
        if (_scroll is { Visible: true } scroll)
            return scroll.ShortcutScope(owner, input);
        if (owner is BaseButton && ShortcutIndex(owner) < 0 && owner != _send)
            return HotkeyFocus.Overlay;
        if (_shown is { Choices.Length: > 0 } frame && _choiceScroll.IsVisibleInTree() &&
            _playerCanSubmit && _submittedRevision != frame.Revision)
        {
            if (owner == _send) return HotkeyFocus.Overlay;
            BindShortcuts(frame, _choiceOffset);
            return HotkeyFocus.Choices;
        }
        if (input is InputEventMouseButton press && !_transcript.GetGlobalRect().HasPoint(press.Position))
            return HotkeyFocus.Overlay;
        return HotkeyFocus.Reading;
    }

    private void BindShortcuts(NativeFrame frame, int start)
    {
        if (ReferenceEquals(_choiceBinding, frame)) return;
        _choiceBinding = frame;
        _hotkeys.BindChoices(frame.Choices.Select(c => c.Value).ToArray(), start);
    }

    private void InterruptGesture()
    {
        _waitPress = null;
        _routePress = null;
        _worldAtlas?.CancelInspectionPress();
        _checkpointPress = null;
        _peoplePress = null;
        CancelShortcut();
        Array.Clear(_pressedChoices);
        _inlineActivation = null;
        CancelPrimitive();
        _scroll?.CancelGesture();
        _drawer.InterruptDrag();
        _mapNavigation?.CancelGesture();
        _mediaWindow?.CancelDrag();
        _artPanel?.CancelDrag();
        _shortcuts.CancelHeldButton();
    }

    private void CancelShortcut()
    {
        _choiceBinding = null;
        // Privacy and focus loss can reset the router before this callback.
        // Clear the displayed suffix even when the numeric buffer is empty.
        _hotkeys.Reset();
        if (_nativeMain != null) UpdateChoiceReadHint();
        _scroll?.ClearAnswerHint();
    }

    private string ShortcutHint => _hotkeys.Digits.Length == 0 ? "" :
        $" · {_hotkeys.Digits} " + (_hotkeys.PreviewIndex < 0 ? "待补全" : "↵ 确认");

    private void PreviewShortcut()
    {
        int index = _hotkeys.PreviewIndex;
        if (_scroll is { Visible: true } scroll) { scroll.PreviewAnswer(index); return; }
        if (index >= 0)
        {
            int page = index / ChoicePageSize * ChoicePageSize;
            if (_choiceOffset != page)
            {
                _choiceOffset = page;
                Array.Clear(_pressedChoices);
                RenderChoices();
            }
            var button = _choiceButtons[index - _choiceOffset];
            if (button.IsVisibleInTree() && !button.Disabled)
            {
                button.GrabFocus();
                ScheduleChoiceReveal();
            }
        }
        else _actionHeading.GrabFocus();
        UpdateChoiceReadHint();
    }

    private void ScheduleChoiceReveal(bool preservePage = false)
    {
        // FollowFocus can accumulate offsets on rapid focus changes before
        // layout. Clamp now and recheck recycled rows after their reflow.
        if (!preservePage) RevealFocusedChoice(preservePage: false);
        if (_choiceRevealPending) return;
        _choiceRevealPending = true;
        GetTree().Connect(SceneTree.SignalName.ProcessFrame, Callable.From(() =>
        {
            _choiceRevealPending = false;
            RevealFocusedChoice(preservePage);
        }), (uint)ConnectFlags.OneShot);
    }

    private void RevealFocusedChoice(bool preservePage)
    {
        if (!IsInsideTree() || GetViewport().GuiGetFocusOwner() is not Button button ||
            !button.IsVisibleInTree() || button.Disabled) return;
        int slot = Array.IndexOf(_choiceButtons, button);
        if (slot < 0 || !ReferenceEquals(_visibleChoices[slot]?.Frame, _shown)) return;
        // A new preview starts at the first line. Reflow alone should not
        // send a reader back to the start of a multi-page caption.
        if (!preservePage && IsTallFocusedChoice(button))
            _choiceScroll.ScrollVertical = Mathf.RoundToInt(button.Position.Y);
        else ChoiceVisibility.Reveal(_choiceScroll, button);
    }
}
