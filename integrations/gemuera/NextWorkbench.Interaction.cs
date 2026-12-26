#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly IUiOverlayStack<Control> _overlays = new UiInteractionCoordinator<Control>(ReturnFocus);
    private Control? FocusOwner => GetViewport().GuiGetFocusOwner();

    private static void ReturnFocus(Control target)
    {
        if (IsInstanceValid(target) && target.IsInsideTree() && !target.IsQueuedForDeletion() &&
            target.IsVisibleInTree() && target.FocusMode != Control.FocusModeEnum.None &&
            target is not BaseButton { Disabled: true } && target is not LineEdit { Editable: false })
            target.GrabFocus();
    }

    private bool OpenPanel(UiLayer layer, Action dismiss, Control? origin = null)
    {
        if (_closing || !_overlays.Open(layer, origin ?? FocusOwner, dismiss)) return false;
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

    private void BackFromPresentation(InputEventKey key)
    {
        if (FocusOwner is LineEdit edit && edit.HasImeText()) { edit.CancelIme(); return; }
        if (FocusOwner is TextEdit text && text.HasImeText()) { text.CancelIme(); return; }
        if (_overlays.Top == UiLayer.Menu && _scroll?.CloseQuestPage() == true) return;
        if (_overlays.Top == UiLayer.Authoring) { _workbench?.RequestClose(); return; }
        if (_overlays.Top == UiLayer.Settings && _drawer.CloseDirectory()) return;
        if (_overlays.Back()) return;
        if (IsFloatingKey(FocusOwner)) { LeaveFloating(); return; }
        if (BootOwnsInput) { _boot.Skip(); return; }
        if (_nativeMain == null || _closing) return;
        if (_hotkeys.PreviewIndex >= 0 || _hotkeys.Digits.Length > 0) { CancelShortcut(); return; }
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
