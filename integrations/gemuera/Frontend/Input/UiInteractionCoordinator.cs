#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

internal enum UiLayer { Menu, Settings, History, Palette, Map, Tools, Diagnostic, Authoring, Secondary, Search, Dropdown, Confirmation }

internal interface IUiOverlayStack<T> where T : class
{
    UiLayer? Top { get; }
    bool Concealed { get; }
    bool BlocksFloating { get; }
    bool Open(UiLayer layer, T? focus, Action dismiss, Action? focusFallback = null);
    bool Back();
    void Closed(UiLayer layer);
    bool Conceal(T? focus);
    bool Reveal();
}

/// <summary>Owns only view lifetimes. A peer switch inherits the initial return
/// target, so the keyboard never visits a discarded panel between two draws.</summary>
internal sealed class UiInteractionCoordinator<T>(Func<T, bool> restore, Action focusCurrent) : IUiOverlayStack<T> where T : class
{
    private sealed record Entry(UiLayer Layer, T? Return, Action Dismiss, Action? FocusFallback);
    private readonly List<Entry> _entries = [];
    private T? _privateFocus;
    public UiLayer? Top => _entries.Count == 0 ? null : _entries[^1].Layer;
    public bool Concealed { get; private set; }
    public bool BlocksFloating => Concealed || _entries.Count != 0;

    private int Depth(UiLayer layer) => layer switch {
        // A direct author visit replaces a peer. From preferences the same
        // workspace is a child, so Back preserves the page and its scroll.
        UiLayer.Authoring when _entries.Count != 0 && _entries[0].Layer == UiLayer.Settings => 1,
        UiLayer.Secondary => 1, UiLayer.Search => 2, UiLayer.Dropdown => 3,
        UiLayer.Confirmation => 4, _ => 0
    };

    public bool Open(UiLayer layer, T? focus, Action dismiss, Action? focusFallback = null)
    {
        if (Concealed || Top == UiLayer.Confirmation || _entries.Exists(x => x.Layer == layer)) return false;
        int index = _entries.FindIndex(x => Depth(x.Layer) >= Depth(layer));
        if (index >= 0)
        {
            focus = _entries[index].Return;
            RemoveFrom(index, true, false);
        }
        _entries.Add(new(layer, focus, dismiss, focusFallback));
        return true;
    }

    public bool Back()
    {
        if (Concealed) return true;
        if (_entries.Count == 0) return false;
        RemoveFrom(_entries.Count - 1, true, true);
        return true;
    }

    // Called on external dismissal, e.g. a click on the scrim or a journal rollover.
    public void Closed(UiLayer layer)
    {
        int index = _entries.FindIndex(x => x.Layer == layer);
        if (index >= 0) RemoveFrom(index, false, true);
    }

    private void RemoveFrom(int index, bool dismiss, bool returnFocus)
    {
        var target = _entries[index].Return;
        while (_entries.Count > index)
        {
            var last = _entries[^1];
            _entries.RemoveAt(_entries.Count - 1);
            if (dismiss || _entries.Count > index) last.Dismiss();
        }
        if (!returnFocus) return;
        if (Concealed) _privateFocus = target;
        else RestoreFocus(target);
    }

    private void RestoreFocus(T? target)
    {
        if (target != null && restore(target)) return;
        // A live wait may have replaced the opener. Never send focus past a
        // surviving parent sheet, even when its own child has disappeared.
        if (_entries.Count == 0) focusCurrent();
        else _entries[^1].FocusFallback?.Invoke();
    }

    public bool Conceal(T? focus)
    {
        if (Concealed) return false;
        _privateFocus = focus;
        return Concealed = true;
    }

    public bool Reveal()
    {
        if (!Concealed) return false;
        Concealed = false;
        var target = _privateFocus;
        _privateFocus = null;
        RestoreFocus(target);
        return true;
    }
}
