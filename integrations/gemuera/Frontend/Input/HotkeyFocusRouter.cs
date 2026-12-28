#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

internal enum Hotkey
{
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    Left, Right, Up, Down, Backspace, Escape, Enter, KpEnter,
    Ctrl, RightMouse, Chord, F11, Privacy, Settings
}

internal enum HotkeyFocus { Reading, Choices, Editing, Overlay, Curtain }
internal enum HotkeyAction { Pass, Consume, Preview, Confirm, Fullscreen, Privacy, Settings }

internal interface IHotkeyFocusRouter
{
    int PreviewIndex { get; }
    int ChoiceColumns { get; set; }
    string Digits { get; }
    void BindChoices(IReadOnlyList<string> values, int pageStart = 0);
    void RefreshChoices(IReadOnlyList<string> values, int pageStart);
    HotkeyAction Route(Hotkey key, HotkeyFocus focus, long nowMs, bool pressed = true,
        bool echo = false, bool alt = false, bool modified = false, int focusedIndex = -1, int binding = 0);
    bool IsAccelerating(long nowMs);
    void Reset(bool lostFocus = false);
}

// The host maps its configured privacy key and both digit rows. Chord is a
// cancellation notice for copy, zoom, etc. The original event stays with the UI.
internal sealed class HotkeyFocusRouter : IHotkeyFocusRouter
{
    private readonly Dictionary<(Hotkey Key, int Binding), (HotkeyFocus Focus, HotkeyAction Repeat)> _held = [];
    private IReadOnlyList<string> _values = Array.Empty<string>();
    private int _pageStart;
    private long? _heldSince;

    public int PreviewIndex { get; private set; } = -1;
    public int ChoiceColumns { get; set; } = 1;
    public string Digits { get; private set; } = "";

    public void BindChoices(IReadOnlyList<string> values, int pageStart = 0)
    {
        Reset();
        RefreshChoices(values, pageStart);
    }

    // Same wait only. Re-evaluate availability without discarding a partially typed value.
    public void RefreshChoices(IReadOnlyList<string> values, int pageStart)
    {
        _values = values;
        _pageStart = Math.Clamp(pageStart, 0, Math.Max(0, values.Count - 1));
        MatchDigits();
    }

    public void Reset(bool lostFocus = false)
    {
        ResetPreview();
        _heldSince = null;
        // A wait change must not re-arm a held gesture. Only window blur can
        // lose key-up notifications altogether.
        if (lostFocus) _held.Clear();
    }

    public bool IsAccelerating(long nowMs) => _heldSince is long start && nowMs - start >= 180;

    public HotkeyAction Route(Hotkey key, HotkeyFocus focus, long nowMs, bool pressed = true,
        bool echo = false, bool alt = false, bool modified = false, int focusedIndex = -1, int binding = 0)
    {
        if (focus != HotkeyFocus.Choices) ResetPreview();
        if (focus != HotkeyFocus.Reading || key == Hotkey.Chord || modified || alt) _heldSince = null;
        // Two different physical bindings may overlap while the player
        // changes a shortcut. Their release events must stay independent.
        var identity = (key, binding);
        if (_held.TryGetValue(identity, out var down))
        {
            if (!pressed)
            {
                _held.Remove(identity);
                if (key is Hotkey.Ctrl or Hotkey.RightMouse) _heldSince = null;
            }
            return down.Focus == focus ? down.Repeat : HotkeyAction.Consume;
        }
        if (!pressed) return focus == HotkeyFocus.Curtain ? HotkeyAction.Consume : HotkeyAction.Pass;

        var action = Press(key, focus, nowMs, echo, alt, modified, focusedIndex);
        // Preserve auto-repeat in the editor but never transfer an existing
        // press into a different surface. Chord is a notice without a key-up.
        if (!echo && key != Hotkey.Chord)
            _held[identity] = (focus, action == HotkeyAction.Pass ? HotkeyAction.Pass : HotkeyAction.Consume);
        return action;
    }

    private HotkeyAction Press(Hotkey key, HotkeyFocus focus, long nowMs, bool echo, bool alt,
        bool modified, int focusedIndex)
    {
        bool enter = key is Hotkey.Enter or Hotkey.KpEnter;
        if (focus == HotkeyFocus.Editing && !modified && !alt &&
            key is Hotkey.Privacy or Hotkey.Settings or Hotkey.F11) return HotkeyAction.Consume;
        if (key == Hotkey.Privacy)
        {
            Reset();
            // A held reading gesture must never block concealment. Only an
            // unmodified new press is allowed to uncover the curtain.
            return echo || focus == HotkeyFocus.Curtain && (modified || alt)
                ? HotkeyAction.Consume : HotkeyAction.Privacy;
        }
        if (focus == HotkeyFocus.Curtain) return HotkeyAction.Consume;
        if (!modified && (key == Hotkey.F11 && !alt || alt && enter))
            return echo ? HotkeyAction.Consume : HotkeyAction.Fullscreen;
        if (focus == HotkeyFocus.Editing && key == Hotkey.Settings && modified && !alt)
            return echo ? HotkeyAction.Consume : HotkeyAction.Settings;
        if (modified || alt || key == Hotkey.Chord) return HotkeyAction.Pass;
        if (key == Hotkey.Settings) return echo ? HotkeyAction.Consume : HotkeyAction.Settings;
        if (key is Hotkey.Ctrl or Hotkey.RightMouse)
        {
            if (focus != HotkeyFocus.Reading) return HotkeyAction.Pass;
            if (!echo)
                _heldSince = _held.ContainsKey((Hotkey.Ctrl, 0)) || _held.ContainsKey((Hotkey.RightMouse, 0)) ? null : nowMs;
            return key == Hotkey.Ctrl ? HotkeyAction.Pass : HotkeyAction.Consume;
        }
        if (focus != HotkeyFocus.Choices) return HotkeyAction.Pass;
        return echo ? HotkeyAction.Consume : Choose(key, focusedIndex);
    }

    private HotkeyAction Choose(Hotkey key, int focusedIndex)
    {
        if (key is Hotkey.Enter or Hotkey.KpEnter)
        {
            if (Digits.Length == 0 && Valid(focusedIndex)) PreviewIndex = focusedIndex;
            return Valid(PreviewIndex) ? HotkeyAction.Confirm : HotkeyAction.Consume;
        }
        if (key == Hotkey.Escape)
        {
            if (Digits.Length == 0 && PreviewIndex < 0) return HotkeyAction.Pass;
            ResetPreview();
        }
        else if (key is Hotkey.Up or Hotkey.Down or Hotkey.Left or Hotkey.Right)
        {
            if (_values.Count == 0) return HotkeyAction.Consume;
            int index = Valid(focusedIndex) ? focusedIndex : PreviewIndex;
            int delta = key is Hotkey.Up or Hotkey.Left ? -1 : 1;
            int stride = key is Hotkey.Up or Hotkey.Down ? Math.Clamp(ChoiceColumns, 1, _values.Count) : 1;
            int next = index < 0 ? _pageStart : index + delta * stride;
            if (stride > 1 && next >= _values.Count && index / stride < (_values.Count - 1) / stride)
                next = _values.Count - 1;
            int step = index < 0 ? 1 : delta;
            while (next >= 0 && next < _values.Count && !Valid(next)) next += step;
            PreviewIndex = Valid(next) ? next : Valid(index) ? index : -1;
            Digits = "";
        }
        else
        {
            if (key == Hotkey.Backspace)
            {
                if (Digits.Length == 0) return HotkeyAction.Pass;
                Digits = Digits[..^1];
            }
            else if (key is >= Hotkey.D0 and <= Hotkey.D9)
            {
                if (Digits.Length >= 20) return HotkeyAction.Consume;
                Digits += (char)('0' + (key - Hotkey.D0));
            }
            else return HotkeyAction.Pass;
            MatchDigits();
        }
        return HotkeyAction.Preview;
    }

    private void MatchDigits()
    {
        PreviewIndex = -1;
        // Exact, unique values only. Retain a partial or invalid number for correction.
        for (int i = 0; Digits.Length > 0 && i < _values.Count; i++)
        {
            if (_values[i] != Digits) continue;
            if (PreviewIndex >= 0) { PreviewIndex = -1; break; }
            PreviewIndex = i;
        }
    }

    private bool Valid(int index) => index >= 0 && index < _values.Count && _values[index].Length != 0;

    private void ResetPreview()
    {
        Digits = "";
        PreviewIndex = -1;
    }
}
