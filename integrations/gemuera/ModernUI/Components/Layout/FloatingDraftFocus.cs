#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Mouse tools are transient while a draft owns the keyboard. Explicit
/// Tab or Alt+V navigation stays in the toolbar until the user leaves it.</summary>
internal sealed class FloatingDraftFocus
{
    private Control? _editor;

    internal void Bind(Control panel)
    {
        var viewport = panel.GetViewport();
        _editor = viewport.GuiGetFocusOwner() is LineEdit or TextEdit ? viewport.GuiGetFocusOwner() : null;
        void Track(Control next)
        {
            if (!panel.IsAncestorOf(next)) _editor = next is LineEdit or TextEdit ? next : null;
        }
        viewport.GuiFocusChanged += Track;
        panel.TreeExiting += () => viewport.GuiFocusChanged -= Track;
        foreach (var child in panel.GetChildren())
        {
            if (child is not Button button) continue;
            bool pointer = false;
            button.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) pointer = true;
                if (input is InputEventKey { Pressed: true }) pointer = false;
            };
            // Hiding a tool during its own Pressed signal can emit ButtonUp
            // before later listeners run. Clear this latch at the next input.
            button.Pressed += () =>
            {
                bool fromPointer = pointer;
                pointer = false;
                if (!fromPointer || _editor is not { } draft || !GodotObject.IsInstanceValid(draft) ||
                    !draft.IsVisibleInTree() || draft.FocusMode == Control.FocusModeEnum.None) return;
                var current = viewport.GuiGetFocusOwner();
                if (current == null || current == button) draft.GrabFocus();
            };
        }
    }
}
