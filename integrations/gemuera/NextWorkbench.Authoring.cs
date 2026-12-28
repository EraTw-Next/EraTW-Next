#nullable enable
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly CanvasLayer _authorLayer = new() { Layer = 92, Name = "AuthorMode", Visible = false };
    private AuthoringWorkbench? _workbench;
    private bool AuthorOpen => _authorLayer.Visible;

    private void InstallAuthoring()
    {
        AddChild(_authorLayer);
        _boot.AuthorRequested += OpenAuthoring;
        _drawer.AuthorRequested += OpenAuthoring;
    }

    private void OpenAuthoring()
    {
        if (AuthorOpen || _privacy || !OpenPanel(UiLayer.Authoring, DismissAuthoring,
            focusFallback: () => _workbench?.FocusWorkspace())) return;
        if (_workbench == null)
        {
            _workbench = new();
            _authorLayer.AddChild(_workbench);
            _workbench.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _workbench.Bind(_modernSlots.Authoring());
            _workbench.CloseRequested += () => { if (_overlays.Top == UiLayer.Authoring) _overlays.Back(); };
            _workbench.PrivacyRequested += () => TogglePrivacy(false);
        }
        _workbench.SetSkin(ScrollView.DrawerSkins[ScrollView.DrawerTheme(_scroll)]);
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
        if (!AuthorOpen) OpenAuthoring();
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
        if (_workbench != null) _drawer.SetAuthorDocument(_workbench.Document, _workbench.HasDraft);
        OnSheetChanged();
    }
}
