#nullable enable
using Godot;
using System;
using EraTW.Next.GEmuera;

// The host owns authority and lifetime. Services receive only the surface they can mount.
internal sealed record ModernSlots(
    Control Play, Control Hud, Control Media, Control Panels, Control Privacy,
    IHostCommandProxy Commands, IUiOverlayStack<Control> Overlays,
    IMapNavigationPresenter Map, Func<IBackendSettingsBridge> Settings,
    Func<IAuthoringWorkbenchHost> Authoring, Func<IWindowMediaPlayer<SnakeMedia>> Movie);
