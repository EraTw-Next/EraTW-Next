#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private const float WaitDragDistance = 7;
    private (Control Area, NativeFrame Wait, Vector2 Point)? _waitPress;

    private void BindWaitClick(Control area, Func<NativeFrame, bool> enabled, Action<NativeFrame> activate)
    {
        area.Resized += () => { if (_waitPress?.Area == area) _waitPress = null; };
        area.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && _waitPress is { } drag && drag.Area == area &&
                drag.Point.DistanceTo(motion.Position) >= WaitDragDistance)
                _waitPress = null;
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
            var press = _waitPress;
            if (!mouse.Pressed) _waitPress = null;
            if (mouse.Canceled || mouse.DoubleClick || mouse.CtrlPressed || mouse.ShiftPressed ||
                mouse.AltPressed || mouse.MetaPressed || !new Rect2(Vector2.Zero, area.Size).HasPoint(mouse.Position) ||
                !area.IsVisibleInTree() || ShortcutBlocked || !_playerCanSubmit || _shown is not { } wait ||
                wait.Revision == _submittedRevision || !enabled(wait)) return;
            if (mouse.Pressed)
                _waitPress ??= (area, wait, mouse.Position);
            else if (press is { } start && start.Area == area && start.Point.DistanceTo(mouse.Position) < WaitDragDistance &&
                start.Wait.SameInput(wait))
                activate(wait);
        };
    }
}
