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
        AddChild(_artPanel);
        _artPanel.SetSafeArea(default);
        _artPanel.SetLayout(_preferences.Current.ArtLayout);
        _artPanel.LayoutChanged += StoreArtLayout;
        RenderingServer.FramePreDraw += PlaceFloatingWindows;
    }

    private void StoreArtLayout(WindowMediaLayout layout) =>
        _preferences.Update(_preferences.Current with { ArtLayout = layout });

    private void ReleaseFloatingWindows()
    {
        _artPopup.Dispose();
        if (_artPanel == null) return;
        RenderingServer.FramePreDraw -= PlaceFloatingWindows;
        _artPanel.LayoutChanged -= StoreArtLayout;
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
        _artPanel.SetPresented(_artPopup.IsVisible && !_legacy && FloatingAllowed);
    }

    // FramePreDraw also covers the final deferred Container sort on a resize.
    private readonly Control _mediaBay = new() { Name = "MediaBay", MouseFilter = MouseFilterEnum.Ignore, Visible = false };

    private void PlaceFloatingWindows()
    {
        UpdateReadingContextBar();
        if (_mediaWindow != null)
        {
            bool reserve = _surfaceMode == SurfaceMode.InlineNative && _hostArea.Size.Y >= 450 &&
                _mediaWindow.NeedsSpace && FloatingAllowed;
            if (reserve) _mediaBay.CustomMinimumSize = new(0, Math.Min(296, _hostArea.Size.Y - 240));
            if (_mediaBay.Visible != reserve) _mediaBay.Visible = reserve;
        }
        if (_artPanel == null || _mediaWindow == null || !_artPopup.IsVisible && !_mediaWindow.NeedsSpace) return;
        bool art = _artPopup.IsVisible && !_legacy && FloatingAllowed;
        bool clip = _mediaWindow.NeedsSpace && FloatingAllowed;
        if (!art && !clip)
        {
            _artPanel.SetSafeArea(default);
            _mediaWindow.SetSafeArea(default);
            return;
        }
        _floating.Begin(this);
        _floating.Protect(_sceneToolbar);
        _floating.Protect(_diagnostics);
        _floating.Protect(_readingInputKind);
        _floating.Protect(_input);
        _floating.Protect(_send);
        _floating.Protect(_readingActions);
        _floating.Protect(_choiceScroll);
        _floating.Protect(_actionHeading);
        _floating.Protect(_pager);
        _floating.Protect(_timedInputNotice);
        _floating.Protect(_native);
        _floating.Protect(_tail);
        _floating.Protect(_dialoguePaper);
        _floating.Protect(_storyHeading);
        _floating.Protect(_inlineNativeNotice);
        if (_surfaceMode == SurfaceMode.Reading)
        {
            _floating.Protect(_stageCaption);
            if (_readingContextBar != null) _floating.Protect(_readingContextBar);
        }
        _floating.Protect(_newGame);
        _floating.Protect(_legacyLoad);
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
