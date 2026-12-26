#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Mask visuals independently of their owners' visibility and playback lifetimes.</summary>
internal sealed partial class PrivacyShield : CanvasLayer
{
    private readonly Dictionary<CanvasItem, uint> _masked = new();
    private readonly ColorRect _curtain = new()
    {
        Name = "Standby", Color = new Color("152331"), Visible = false,
        MouseFilter = Control.MouseFilterEnum.Stop, MouseForcePassScrollEvents = false
    };
    private Control _area = null!;
    private Func<CanvasItem, bool> _extra = null!;
    private bool _active;

    public bool Solid => _curtain.Visible;

    public void Bind(Control area, Func<CanvasItem, bool> extra)
    {
        Name = "PrivacyShield";
        Layer = 120;
        _area = area;
        _extra = extra;
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    public void Apply(bool hidden, bool solid)
    {
        _curtain.Visible = hidden && solid;
        if (hidden == _active) return;
        _active = hidden;
        if (hidden)
        {
            GetTree().NodeAdded += Mask;
            GetTree().NodeRemoved += Remove;
            Visit(_area);
            return;
        }
        GetTree().NodeAdded -= Mask;
        GetTree().NodeRemoved -= Remove;
        foreach (var (item, layer) in _masked)
            if (IsInstanceValid(item)) item.VisibilityLayer = layer;
        _masked.Clear();
    }

    private void Visit(Node root)
    {
        Mask(root);
        for (int i = 0; i < root.GetChildCount(); i++) Visit(root.GetChild(i));
    }

    // Some controls draw their own sprites through Button.Icon, including
    // icons loaded after the control entered the tree. Tag the owner once.
    public void ProtectImage(CanvasItem owner)
    {
        owner.SetMeta("_next_private_image", true);
        if (_active) Mask(owner);
    }

    private void Mask(Node node)
    {
        if (node is not CanvasItem item || !_area.IsAncestorOf(item)) return;
        if (item is not (TextureRect or Sprite2D or AnimatedSprite2D or VideoStreamPlayer or SubViewportContainer)
            && !_extra(item) && !item.HasMeta("_next_private_image")) return;
        if (_masked.TryAdd(item, item.VisibilityLayer)) item.VisibilityLayer = 0;
    }

    private void Remove(Node node)
    {
        if (node is CanvasItem item && _masked.Remove(item, out uint layer)) item.VisibilityLayer = layer;
    }

    public override void _ExitTree() => Apply(false, false);
}
