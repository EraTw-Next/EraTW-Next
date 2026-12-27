#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly IUiOverlayStack<Control> _overlays;

    public NextWorkbench() =>
        _overlays = new UiInteractionCoordinator<Control>(ReturnFocus, FocusCurrentWait);

    private Control? FocusOwner => GetViewport().GuiGetFocusOwner();

    private static bool CanReturnFocus(Control? target) =>
        target != null && IsInstanceValid(target) && target.IsInsideTree() && !target.IsQueuedForDeletion() &&
        target.IsVisibleInTree() && target.FocusMode != Control.FocusModeEnum.None &&
        target is not BaseButton { Disabled: true } &&
        // A read-only project path still supports selection and copying.
        (target is not LineEdit { Editable: false } field || field.SelectingEnabled && field.Text.Length > 0);

    private static bool ReturnFocus(Control target)
    {
        if (!CanReturnFocus(target)) return false;
        target.GrabFocus();
        if (!target.HasFocus()) return false;
        // Concealing a surface can leave keyboard focus on a scrolled-out
        // row. GrabFocus on the same node emits no new FollowFocus signal.
        if (target is BaseButton)
        {
            for (var parent = target.GetParentControl(); parent != null; parent = parent.GetParentControl())
                if (parent is ScrollContainer { FollowFocus: true } port)
                    ChoiceVisibility.EnsureReadable(port, target);
        }
        return true;
    }

    private void FocusCurrentWait()
    {
        if (_privacy || _closing || !IsInsideTree() || CanReturnFocus(FocusOwner) ||
            _scroll is not { } view || !view.IsVisibleInTree() || !ScrollReady()) return;
        view.FocusWait();
    }

    private bool OpenPanel(UiLayer layer, Action dismiss, Control? origin = null, Action? focusFallback = null)
    {
        if (_closing || !_overlays.Open(layer, origin ?? FocusOwner, dismiss, focusFallback)) return false;
        InterruptGesture();
        return true;
    }

    private void BindOverlayInput()
    {
        _shortcuts.Back = BackFromPresentation;
        _shortcuts.FocusFloating = FocusFloating;
        GetViewport().GuiFocusChanged += TrackFloatingFocus;
        TreeExiting += () => GetViewport().GuiFocusChanged -= TrackFloatingFocus;
        // Embedded popups own their own viewport and receive Escape first.
        // If a peer replaces their owner, the same stack closes them before it.
        _shortcuts.PopupChanged += (popup, visible) =>
        {
            if (visible)
            {
                if (!_overlays.Open(UiLayer.Dropdown, FocusOwner, () =>
                    { if (IsInstanceValid(popup)) popup.Hide(); })) popup.Hide();
            }
            else _overlays.Closed(UiLayer.Dropdown);
        };
    }

    private bool BackFromOverlay()
    {
        if (FocusOwner is LineEdit edit && edit.HasImeText()) { edit.CancelIme(); return true; }
        if (FocusOwner is TextEdit text && text.HasImeText()) { text.CancelIme(); return true; }
        if (_overlays.Top == UiLayer.Menu &&
            (_scroll?.CloseQuestPage() == true || _scroll?.BackFromReport() == true)) return true;
        if (_overlays.Top == UiLayer.Authoring) { _workbench?.RequestClose(); return true; }
        if (_overlays.Top == UiLayer.Settings && _drawer.CloseDirectory()) return true;
        return _overlays.Back();
    }

    private void BackFromPresentation(InputEventKey key)
    {
        if (BackFromOverlay()) return;
        if (IsFloatingKey(FocusOwner)) { LeaveFloating(); return; }
        if (BootOwnsInput) { _boot.Back(); return; }
        if (_nativeMain == null || _closing) return;
        if (_hotkeys.PreviewIndex >= 0 || _hotkeys.Digits.Length > 0) { InterruptGesture(); return; }
        if (_scroll?.RouteBetaInput(key) == true) return;
        if (Exploring && !DismissOtherNativeOptions() && !CancelObservedExit()) BackFromWorld();
    }

    private void ProtectOverlays()
    {
        foreach (var control in new Control[] { _toolbarShell, _diagnostics, _themeDrawer, _historyWindow, _checkpointPanel })
            _shield.ProtectImage(control);
        _shield.ProtectImage(_readingActions);
        _scroll?.ProtectMenus(_shield);
    }

    private sealed partial class ScrollView
    {
        internal bool CloseQuestPage()
        {
            if (!_questPage.IsVisibleInTree()) return false;
            SetQuestPage(false);
            return true;
        }

        internal void ProtectMenus(PrivacyShield shield)
        {
            shield.ProtectImage(_navigationStrip);
            shield.ProtectImage(_veil);
            shield.ProtectImage(_intent);
            shield.ProtectImage(_notice);
        }
    }
}
