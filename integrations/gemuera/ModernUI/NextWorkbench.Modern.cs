#nullable enable
using System;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private ModernSlots _modernSlots = null!;
    private static readonly NativeRegionFrame UnmappedRegion = new("unmapped", null, null, null,
        [], [], [], [], [], [], null, null);

    private void InstallModernSlots()
    {
        Control Slot(string name, int layer = 0)
        {
            Node parent = this;
            if (layer > 0)
            {
                parent = new CanvasLayer { Name = name + "Canvas", Layer = layer };
                AddChild(parent);
            }
            var slot = new Control { Name = name, MouseFilter = MouseFilterEnum.Ignore };
            parent.AddChild(slot);
            slot.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            return slot;
        }
        // Only the illustrated stage uses design coordinates. Panels, media,
        // and title input stay in the window's DPI-aware coordinate space.
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        _modernSlots = new(Slot("Play"), Slot("Hud"), Slot("Media"), Slot("Panels", 84), Slot("Privacy", 120),
            new HostCommandProxy(CurrentCommandWait), _overlays, new MapNavigationPresenter(),
            CreateBackendSettings, () => new PythonAuthoringWorkbenchHost(), MountSceneMediaWindow);
        // Resolve one system face for the map and both floating windows.
        // Their colors and sizes stay independent of the reading palette.
        _readingTheme = CreateReadingTheme();
        _modernSlots.Media.Theme = _modernSlots.Panels.Theme = new Theme { DefaultFont = _readingTheme.DefaultFont };
        _commands = _modernSlots.Commands;
        _modernSlots.Play.Resized += FitScroll;
    }

    private void MountTimedNotice()
    {
        _modernSlots.Hud.AddChild(_timedInputNotice);
        _timedInputNotice.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        _timedInputNotice.GrowHorizontal = GrowDirection.Both;
        _timedInputNotice.HorizontalAlignment = HorizontalAlignment.Center;
        _timedInputNotice.OffsetTop = 52;
        _timedInputNotice.AddThemeFontSizeOverride("font_size", 16);
        _timedInputNotice.AddThemeColorOverride("font_color", new Color("fff0ce"));
        _timedInputNotice.AddThemeStyleboxOverride("normal", UiButtons.Box("351818f6", "dcab74", 14, 4, 2));
    }

    private void FitScroll()
    {
        if (_scroll is not { } view) return;
        Vector2 area = _modernSlots.Play.Size;
        Vector2 design = ModernCanvasSize;
        float scale = Math.Min(area.X / design.X, area.Y / design.Y);
        if (scale <= 0) return;
        view.Scale = Vector2.One * scale;
        view.Position = ((area - design * scale) / 2f).Round();
        view.CancelGesture();
    }

    private void StartSessionServices()
    {
        _nativeMain = new EmueraMain { Name = "SessionHost", enable_sprite_debug_viewer = false };
        _nativeMain.AddChild(new EmueraLifecycleComponent { Name = "EmueraLifecycle" });
        _nativeMain.AddChild(new EmueraGpuRenderComponent { Name = "EmueraGpuRender" });
        _nativeMain.AddChild(new EmueraTextRenderComponent { Name = "EmueraTextRender" });
        _nativeMain.AddChild(new ModernGameAudio { Name = "GameAudio" });
        AddChild(_nativeMain);
    }

    private void ApplyModernCanvas()
    {
        FitScroll();
        if (ReadingHistory) ReflowHistory();
        ReflowAppearancePreview();
        _modern.Hide();
        _worldShell.Visible = Exploring;
        _hostArea.GetParent<Control>().Visible = Exploring;
        RefreshExploreEntry();
        SyncPanelInput();
    }

    private void SyncPanelInput()
    {
        if (PresentationOwnsInput || _privacy || ReadingHistory || Exploring || _closing)
            _scroll?.CancelGesture();
    }

    private Action? _showArt;
    private void OpenModernArt()
    {
        if (_showArt != null) _showArt();
        else _scroll?.ShowBetaMessage("未挂载场景美术库");
    }
}
