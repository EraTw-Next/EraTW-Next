#nullable enable
using System;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private readonly CharacterArtPopup _artPopup = new();
    private readonly WindowAvoidance _floating = new(new LayoutSafeAreaCoordinator());
    private FloatingArtWindow? _artPanel;
    private F002CharacterArtAdapter.Frame? _renderedArt;
    private Action? _dismissPage;

    private bool FloatingAllowed => !_overlays.BlocksFloating && !_privacy && !_closing && !_transitioning && !BootOwnsInput &&
        !DrawerOpen && !ReadingHistory && !EditingPalette && !MediaPanelOpen && !Exploring &&
        !_checkpointPanel.Visible && !_readingDialog.Visible && !_playerInfo.Dialog.Visible && !_targetInfo.Dialog.Visible &&
        !(_scroll?.CoversStage ?? false);

    private void BuildCharacterArt()
    {
        _artPanel = new FloatingArtWindow();
        _modernSlots.Media.AddChild(_artPanel);
        _artPanel.SetSafeArea(default);
        _artPanel.SetLayout(_preferences.Current.ArtLayout);
        _artPanel.LayoutChanged += StoreArtLayout;
        _artPanel.Dismiss.Pressed += FloatingClosed;
        // Headless hosts have no draw callback. Use exactly one layout clock.
        if (DisplayServer.GetName() == "headless") GetTree().ProcessFrame += PlaceFloatingWindows;
        else RenderingServer.FramePreDraw += PlaceFloatingWindows;
    }

    private void StoreArtLayout(WindowMediaLayout layout) =>
        _preferences.Update(_preferences.Current with { ArtLayout = layout });

    private void ReleaseFloatingWindows()
    {
        _artPopup.Dispose();
        if (_artPanel == null) return;
        if (DisplayServer.GetName() == "headless") GetTree().ProcessFrame -= PlaceFloatingWindows;
        else RenderingServer.FramePreDraw -= PlaceFloatingWindows;
        _artPanel.LayoutChanged -= StoreArtLayout;
        _artPanel.Dismiss.Pressed -= FloatingClosed;
        if (_dismissPage != null) _artPanel.Dismiss.Pressed -= _dismissPage;
    }

    private void RenderCharacterArt()
    {
        if (_artPanel == null) return;
        var current = F002CharacterArtAdapter.Visible;
        if (!ReferenceEquals(current, _renderedArt))
        {
            if (_dismissPage != null) _artPanel.Dismiss.Pressed -= _dismissPage;
            _dismissPage = null;
            _artPopup.Close(_artPopup.Generation, "event");
            _artPanel.Content.Text = "";
            _artPanel.ResetScroll();
            if (current != null && _artPopup.Show(current.Source.Generation, "F002", current.Page, current.Text))
            {
                _artPanel.Content.Text = _artPopup.Text;
                _dismissPage = () => F002CharacterArtAdapter.Skip(current);
                _artPanel.Dismiss.Pressed += _dismissPage;
            }
            _renderedArt = current;
        }
        _artPanel.SetPresented(_artPopup.IsVisible && FloatingAllowed);
    }

    // The visible window uses the final deferred Container sort on a resize.
    private void PlaceFloatingWindows()
    {
        if (_artPanel == null || _mediaWindow == null || !_artPopup.IsVisible && !_mediaWindow.NeedsSpace) return;
        bool art = _artPopup.IsVisible && FloatingAllowed;
        bool clip = _mediaWindow.NeedsSpace && FloatingAllowed;
        if (!art && !clip)
        {
            _artPanel.SetSafeArea(default);
            _mediaWindow.SetSafeArea(default);
            return;
        }
        _floating.Begin(this);
        _floating.Protect(_timedInputNotice);
        _scroll?.ProtectControls(_floating);
        var prefs = _preferences.Current;
        var free = _floating.Solve(art ? prefs.ArtLayout : null, clip ? prefs.MediaLayout : null);
        _artPanel.SetSafeArea(WindowAvoidance.Bounds(free.Art));
        _mediaWindow.SetSafeArea(WindowAvoidance.Bounds(free.Media));
    }

    private sealed partial class ScrollView
    {
        internal bool CoversStage => IsVisibleInTree() && (_veil.Visible || _intent.Visible || _notice.Visible || _atlas.Visible);

        internal void ProtectControls(WindowAvoidance layout)
        {
            if (!IsVisibleInTree()) return;
            layout.Protect(_reading);
            layout.Protect(_answerRow);
            layout.Protect(_answers);
            layout.Protect(_confirm);
            layout.Protect(_paperActions);
            layout.Protect(_historyKey);
            layout.Protect(_auto);
            layout.Protect(_showText);
            layout.Protect(_hideTextKey);
            layout.Protect(_toolsKey);
            layout.Protect(_itemLookup);
            layout.Protect(_inventoryStop);
            layout.Protect(_topPanel);
            layout.Protect(_navigationStrip);
            layout.Protect(_left);
            layout.Protect(_right);
            layout.Protect(_locPanel);
            layout.Protect(DialogueInput);
            layout.Protect(DialogueSend);
        }
    }
}
