#nullable enable
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private readonly PresentationDrawer _drawer = new();
    private readonly WindowScaling _scaling = new();
    private Button _openSettings = null!;
    private bool DrawerOpen => _drawer.Visible;
    private bool PresentationOwnsInput => MapNavigationOpen || OtherPanelOwnsInput;
    private bool OtherPanelOwnsInput => BootOwnsInput || AuthorOpen || DrawerOpen || SheetOpen ||
        _shortcuts.Covered || ImageInputHidden;

    private void InstallDisplayControls()
    {
        AddChild(_scaling);
        _scaling.Bind(_preferences);
        AddChild(_drawer);
        _drawer.Bind(_preferences, ScrollView.DrawerSkins, () => ScrollView.DrawerTheme(_scroll));
        BindSettingsPreview();
        _drawer.BackRequested += () => _overlays.Back();
        _drawer.ConfirmRequested += ConfirmUi;
        _drawer.OpenChanged += OnDrawerChanged;
        _drawer.AiRequested += () =>
        {
            if (_privacy || _overlays.Top != UiLayer.Settings || _scroll == null) return;
            if (BootOwnsInput || _shown is not { TimeoutMs: <= 0 } || !_scroll.IsVisibleInTree())
            {
                _scroll.OpenAiPreview();
                return;
            }
            _overlays.Back();
            if (ScrollReady()) _scroll.OpenAiSettings();
        };
        _boot.SettingsRequested += ToggleSettings;
        BuildCommandSheets();
        InstallAuthoring();
    }

    private void ToggleSettings()
    {
        if (_closing || AuthorOpen || _shortcuts.Covered || _overlays.Top == UiLayer.Confirmation) return;
        if (DrawerOpen) { _overlays.Back(); return; }
        if (_readingDialog is { Visible: true } || MediaPanelOpen) return;
        if (OpenPanel(UiLayer.Settings, _drawer.Dismiss, focusFallback: _drawer.FocusCurrentTab)) _drawer.Toggle();
    }

    private void OnDrawerChanged(bool open)
    {
        if (!open) _overlays.Closed(UiLayer.Settings);
        _boot.SetDrawerOpen(open);
        InterruptGesture();
        if (open)
        {
            _drawer.SetAuthorAvailable(AuthoringAvailable);
            _scroll?.PauseForGesture();
        }
        else _scroll?.RefreshVolumeLabel();
        if (_nativeMain == null) return;
        SyncPanelInput();
        ObserveSceneMedia();
        PlaceFloatingWindows();
    }
}
