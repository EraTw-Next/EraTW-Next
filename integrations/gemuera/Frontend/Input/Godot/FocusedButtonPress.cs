#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

// Track only the focused button in each viewport. Dragging outside
// resets a toggle's visual state even though the press is still live.
internal sealed class FocusedButtonPress
{
    private Viewport _viewport = null!;
    private BaseButton? _button;
    private bool _held;

    public void Bind(Viewport viewport)
    {
        _viewport = viewport;
        viewport.GuiFocusChanged += Watch;
        Watch(viewport.GuiGetFocusOwner());
    }

    public void Unbind()
    {
        _viewport.GuiFocusChanged -= Watch;
        Release();
    }

    private void Watch(Control? owner)
    {
        if (_button == owner) return;
        Release();
        if (owner is not BaseButton button) return;
        _button = button;
        button.ButtonDown += Down;
        button.ButtonUp += Up;
        button.FocusExited += Release;
        button.TreeExiting += Release;
    }

    private void Release()
    {
        if (_button is not { } button) return;
        _button = null;
        _held = false;
        button.ButtonDown -= Down;
        button.ButtonUp -= Up;
        button.FocusExited -= Release;
        button.TreeExiting -= Release;
    }

    private void Down() => _held = true;
    private void Up() => _held = false;

    public void Cancel()
    {
        if (!_held || _button is not { Disabled: false } button) return;
        _held = false;
        // Disabling cancels the native press without synthesizing a click
        // or changing a toggle. The button may lose focus during cancellation.
        button.Disabled = true;
        button.Disabled = false;
        if (button.IsVisibleInTree() && !button.HasFocus()) button.GrabFocus();
    }
}
