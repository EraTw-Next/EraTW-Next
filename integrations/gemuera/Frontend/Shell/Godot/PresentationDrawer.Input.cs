#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private readonly List<Control> _order = [];
    private readonly Dictionary<Control, Action<int>> _steps = [];
    private readonly HashSet<Key> _revealKeys = [];
    private HSlider? _drag;

    private void OnBackdrop(InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return;
        bool outside = !_panel.GetGlobalRect().HasPoint(click.Position);
        if (click.Pressed) _outsidePress = outside;
        else
        {
            if (_outsidePress && outside) Back();
            _outsidePress = false;
        }
    }

    private void RevealFocus()
    {
        var owner = GetViewport().GuiGetFocusOwner();
        if (Visible && owner != null && _port.IsAncestorOf(owner) && owner.IsVisibleInTree())
            ChoiceVisibility.Reveal(_port, owner);
    }

    private bool ReadyToChange(Control target) => Visible && target.IsVisibleInTree() &&
        (!_port.IsAncestorOf(target) || ChoiceVisibility.EnsureReadable(_port, target));

    private void FocusPage()
    {
        foreach (var target in _order)
            if (_pages[CurrentPage].IsAncestorOf(target) && target.IsVisibleInTree() && target is not BaseButton { Disabled: true })
            {
                target.GrabFocus();
                return;
            }
    }

    private void MoveFocus(Control? owner, int step)
    {
        int i = owner == null ? -1 : _order.IndexOf(owner);
        for (int n = 0; n < _order.Count; ++n)
        {
            i = (i + step + _order.Count) % _order.Count;
            if (!_order[i].IsVisibleInTree() || _order[i] is BaseButton { Disabled: true }) continue;
            _order[i].GrabFocus();
            return;
        }
    }

    internal void InterruptDrag()
    {
        _outsidePress = false;
        if (_drag is not { } slider) return;
        _drag = null;
        // The privacy curtain can consume the native mouse-up.
        if (slider.IsVisibleInTree())
        {
            bool focused = slider.HasFocus();
            slider.Hide();
            slider.Show();
            if (focused) slider.GrabFocus();
        }
        Save();
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible || !_scrim.Visible) return;
        var viewport = GetViewport();
        var owner = viewport.GuiGetFocusOwner();
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right })
        {
            viewport.SetInputAsHandled();
            return;
        }
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
        {
            _outsidePress = false;
            if (!_port.GetGlobalRect().HasPoint(click.Position)) return;
            foreach (var target in _order)
            {
                if (!target.IsVisibleInTree() || !target.GetGlobalRect().HasPoint(click.Position)) continue;
                if (!ReadyToChange(target)) { target.GrabFocus(); viewport.SetInputAsHandled(); }
                return;
            }
        }
        if (input is not InputEventKey key)
        {
            if (input is InputEventAction or InputEventJoypadButton && input.IsActionPressed("ui_accept") &&
                (owner == null || !_panel.IsAncestorOf(owner) || !ReadyToChange(owner))) viewport.SetInputAsHandled();
            return;
        }
        var code = key.Keycode;
        if (code == Key.Escape) return; // The overlay stack arbitrates Back.
        // A hidden target consumes the entire stroke, even when layout has caught up by the next repeat.
        if ((!key.Pressed || key.Echo) && _revealKeys.Contains(code))
        {
            if (!key.Pressed) _revealKeys.Remove(code);
            viewport.SetInputAsHandled();
            return;
        }
        if (key.Pressed && !key.Echo) _revealKeys.Remove(code);
        if (code is Key.Pageup or Key.Pagedown)
        {
            viewport.SetInputAsHandled();
            if (key.Pressed) _port.ScrollVertical += Mathf.RoundToInt(_port.Size.Y * .8f) * (code == Key.Pageup ? -1 : 1);
            return;
        }
        if (code is Key.Tab or Key.Up or Key.Down || owner is not HSlider && code is Key.Left or Key.Right)
        {
            viewport.SetInputAsHandled();
            if (!key.Pressed) return;
            int step = code is Key.Up or Key.Left || code == Key.Tab && key.ShiftPressed ? -1 : 1;
            int tab = owner is Button button ? Array.IndexOf(_tabs, button) : -1;
            if (tab >= 0 && code is Key.Up or Key.Down)
                SelectPage((tab + step + _tabs.Length) % _tabs.Length);
            else if (code is Key.Left or Key.Right && owner != null && _steps.TryGetValue(owner, out var change))
            {
                if (ReadyToChange(owner)) change(step);
                else _revealKeys.Add(code);
            }
            else if (tab >= 0 && code == Key.Right) { SelectPage(tab); FocusPage(); }
            else if (code == Key.Left) _tabs[CurrentPage].GrabFocus();
            else MoveFocus(owner, step);
            return;
        }
        // Leave native button releases intact. Their handlers re-check visibility before applying.
        if (owner == null || !_panel.IsAncestorOf(owner) || key.Echo && owner is BaseButton ||
            code is not (Key.Enter or Key.KpEnter or Key.Space or Key.Left or Key.Right or Key.Home or Key.End))
            viewport.SetInputAsHandled();
        else if (key.Pressed && !ReadyToChange(owner))
        {
            _revealKeys.Add(code);
            viewport.SetInputAsHandled();
        }
    }
}
