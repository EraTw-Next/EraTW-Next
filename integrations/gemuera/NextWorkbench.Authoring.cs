#nullable enable
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly CanvasLayer _authorLayer = new() { Layer = 92, Name = "AuthorMode", Visible = false };
    private AuthoringWorkbench? _workbench;
    private bool AuthorOpen => _authorLayer.Visible;
    private bool AuthoringAvailable => BootOwnsInput ||
        _shown is not { Ended: false, TimeoutMs: > 0 } && NextBridge.Latest is not { Ended: false, TimeoutMs: > 0 };

    private void InstallAuthoring()
    {
        AddChild(_authorLayer);
        _boot.AuthorRequested += OpenAuthoring;
        _drawer.AuthorRequested += OpenAuthoring;
    }

    private void OpenAuthoring()
    {
        // A timer may start while the player is still inside preferences.
        // Do not disclose a hidden timer, or block a draft guard on exit.
        if (!AuthoringAvailable)
        {
            if (DrawerOpen) _drawer.SetAuthorAvailable(false);
            return;
        }
        ShowWorkspace();
    }

    private void ShowWorkspace()
    {
        if (AuthorOpen || _privacy || !OpenPanel(UiLayer.Authoring, DismissAuthoring,
            focusFallback: () => _workbench?.FocusWorkspace())) return;
        if (_workbench == null)
        {
            _workbench = new();
            _authorLayer.AddChild(_workbench);
            _workbench.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _workbench.DocumentChanged += _drawer.SetAuthorDocument;
            _workbench.Bind(_modernSlots.Authoring());
            _workbench.CloseRequested += () => { if (_overlays.Top == UiLayer.Authoring) _overlays.Back(); };
            _workbench.PrivacyRequested += () => TogglePrivacy(false);
            _workbench.RecallRequested += () =>
            {
                if (AuthoringAvailable && AuthorOpen && !_privacy && _overlays.Top == UiLayer.Authoring)
                    _scroll?.OpenAiPreview(author: true);
            };
        }
        _workbench.SetSkin(_drawer.Appearance);
        _authorLayer.Show();
        _scroll?.PauseForGesture();
        OnSheetChanged();
        _workbench.Activate(BootOwnsInput, DrawerOpen, _preferences.Current.PrivacyKey);
    }

    // Tab switches keep the draft. Closing the application must account for it
    // even if the last surface was the title or a live game.
    private bool AllowAuthorExit(int code)
    {
        if (_workbench is not { } panel) return true;
        if (panel.Saving) return false;
        if (!panel.HasDraft) return true;
        if (_privacy) return false;
        if (!AuthorOpen) ShowWorkspace();
        if (AuthorOpen)
            panel.ConfirmExit(() =>
            {
                panel.Shutdown();
                _ = _nativeMain == null ? CloseStartupAsync(code) : CloseAsync(code);
            });
        return false;
    }

    private void DismissAuthoring()
    {
        _workbench?.Suspend();
        _authorLayer.Hide();
        OnSheetChanged();
    }
}
