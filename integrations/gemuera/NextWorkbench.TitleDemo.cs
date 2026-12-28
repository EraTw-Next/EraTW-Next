#nullable enable
using System;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly CharacterArtPopup _demo = new();
    private ColorRect? _demoBackdrop;
    private Label? _demoGrid;

    private void RenderTitleDemo()
    {
        var frame = TitleDemo.Visible;
        if (frame == null)
        {
            if (_demo.IsVisible) _demo.Close(_demo.Generation, "event");
            if (_demoBackdrop is { Visible: true }) _demoBackdrop.Hide();
            return;
        }
        if (_demoBackdrop == null)
        {
            _demoBackdrop = new ColorRect { Name = "TitleDemo", Color = Colors.Black, ZIndex = 30,
                MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_demoBackdrop);
            _demoBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _demoGrid = new Label { Name = "Grid", AutowrapMode = TextServer.AutowrapMode.Off,
                MouseFilter = MouseFilterEnum.Ignore, AccessibilityName = "标题字符画" };
            _demoGrid.AddThemeFontOverride("font", new SystemFont { FontNames = ["Consolas", "DejaVu Sans Mono", "monospace"] });
            _demoGrid.AddThemeFontSizeOverride("font_size", 18);
            _demoGrid.AddThemeColorOverride("font_color", Colors.White);
            _demoGrid.AddThemeConstantOverride("line_spacing", 0);
            _demoBackdrop.AddChild(_demoGrid);
        }
        if (frame.Failed ? _demoGrid!.Text != frame.Text : (_demo.Generation != frame.Generation
            ? _demo.Show(frame.Generation, "BADAPPLE", frame.Number, frame.Text)
            : _demo.AdvanceFrame(frame.Generation, frame.Number, frame.Text)))
            _demoGrid!.Text = frame.Text;
        _demoBackdrop.Visible = !_transitioning && !_closing && !_historyWindow.Visible;
        // Keep the original 150 columns and all 45 rows even on narrow windows.
        var grid = _demoGrid!.GetMinimumSize();
        if (grid.X <= 0 || grid.Y <= 0) return;
        float scale = Math.Min(Size.X / grid.X, Size.Y / grid.Y);
        _demoGrid.Scale = Vector2.One * scale;
        _demoGrid.Position = (Size - grid * scale) / 2;
    }
}
