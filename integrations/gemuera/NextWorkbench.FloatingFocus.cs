#nullable enable
using System.Linq;
using Godot;

public partial class NextWorkbench
{
    private Control? _beforeFloating;

    private bool IsFloatingKey(Control? owner) => owner != null && IsInstanceValid(owner) &&
        (_mediaWindow?.IsAncestorOf(owner) == true || _artPanel?.IsAncestorOf(owner) == true);

    private void TrackFloatingFocus(Control owner)
    {
        if (!_privacy && !_overlays.BlocksFloating && !BootOwnsInput && !IsFloatingKey(owner))
            _beforeFloating = owner;
    }

    // Repeating Alt+V visits the other window. Tab still follows the scene tree.
    private bool FocusFloating()
    {
        if (!FloatingAllowed || _nativeMain == null) return false;
        var owner = FocusOwner;
        Control? panel = _mediaWindow is { Visible: true } media &&
            (owner == null || !media.IsAncestorOf(owner) || _artPanel is not { Visible: true })
            ? media : _artPanel;
        if (panel?.IsVisibleInTree() != true || panel.GetChildren().OfType<Button>()
            .FirstOrDefault(b => !b.Disabled && b.IsVisibleInTree()) is not { } key) return false;
        if (!IsFloatingKey(owner)) _beforeFloating = owner;
        key.GrabFocus();
        return key.HasFocus();
    }

    private void LeaveFloating()
    {
        if (_beforeFloating is { } origin) ReturnFocus(origin);
        if (FocusOwner == null || IsFloatingKey(FocusOwner))
        {
            if (_scroll is { Visible: true }) _scroll.GrabFocus();
            else if (_transcript.IsVisibleInTree()) _transcript.GrabFocus();
        }
    }

    private void FloatingClosed()
    {
        if (!_privacy && !_closing && !_overlays.BlocksFloating && (FocusOwner == null || IsFloatingKey(FocusOwner)))
            LeaveFloating();
    }
}
