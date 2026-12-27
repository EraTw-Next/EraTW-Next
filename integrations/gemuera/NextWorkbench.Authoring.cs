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
            _workbench.CloseRequested += () =>
            {
                DismissAuthoring();
                _overlays.Closed(UiLayer.Authoring);
            };
        }
        _authorLayer.Show();
        _scroll?.PauseForGesture();
        OnSheetChanged();
        _workbench.Activate(BootOwnsInput);
    }

    // Tab switches keep the draft. Closing the application must account for it
    // even if the last surface was the title or a live game.
    private bool AllowAuthorExit(int code)
    {
        if (code != 0 || _workbench is not { } panel) return true;
        if (panel.Saving) return false;
        if (!panel.HasDraft) return true;
        if (_privacy) return false;
        if (!AuthorOpen) OpenAuthoring();
        if (AuthorOpen)
            panel.ConfirmExit(() =>
            {
                panel.Shutdown();
                _ = _nativeMain == null ? CloseStartupAsync(0) : CloseAsync(0);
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
