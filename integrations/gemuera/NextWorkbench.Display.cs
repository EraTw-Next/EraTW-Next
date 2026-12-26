#nullable enable
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private readonly PresentationDrawer _drawer = new();
    private readonly WindowScaling _scaling = new();
    private Button _openSettings = null!;
    private bool DrawerOpen => _drawer.Visible;
    private bool PresentationOwnsInput => BootOwnsInput || DrawerOpen || _shortcuts.Covered || ImageInputHidden;

    private void InstallDisplayControls()
    {
        AddChild(_scaling);
        _scaling.Bind(_preferences);
        AddChild(_drawer);
        _drawer.Bind(_preferences);
        _drawer.OpenChanged += OnDrawerChanged;
        _boot.SettingsRequested += ToggleSettings;
    }

    private void ToggleSettings()
    {
        if (!_closing && !_shortcuts.Covered) _drawer.Toggle();
    }

    private void OnDrawerChanged(bool open)
    {
        _boot.SetDrawerOpen(open);
        InterruptGesture();
        if (open) _scroll?.PauseForGesture();
        else _scroll?.RefreshVolumeLabel();
        if (_nativeMain == null) return;
        ApplyNativeInputOwner();
        ObserveSceneMedia();
        PlaceFloatingWindows();
    }
}
