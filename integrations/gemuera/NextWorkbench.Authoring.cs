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
        if (AuthorOpen || _privacy || !OpenPanel(UiLayer.Authoring, DismissAuthoring)) return;
        if (_workbench == null)
        {
            _workbench = new();
            _authorLayer.AddChild(_workbench);
            _workbench.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _workbench.Bind(new PythonAuthoringWorkbenchHost());
            _workbench.CloseRequested += () =>
            {
                DismissAuthoring();
                _overlays.Closed(UiLayer.Authoring);
            };
        }
        _authorLayer.Show();
        _scroll?.PauseForGesture();
        OnSheetChanged();
        _workbench.Activate();
    }

    private void DismissAuthoring()
    {
        _authorLayer.Hide();
        OnSheetChanged();
    }
}
