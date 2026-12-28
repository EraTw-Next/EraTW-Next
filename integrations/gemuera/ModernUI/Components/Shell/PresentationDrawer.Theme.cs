#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private FolioSkin[] _skins = [];
    private Func<int> _readSkin = null!;
    private BackendSetting? _skinSetting;
    private FolioSkin _skin;
    private readonly List<ColorRect> _rules = [];
    private readonly List<Button> _swatches = [];
    private readonly Font _bodyFont = FolioSkin.Body(), _titleFont = FolioSkin.Heading();
    private Control _emblem = null!;

    // Share the mounted theme and its font resources across settings, sheets
    // and the workspace. The scroll can also change themes outside the drawer.
    internal (FolioSkin Skin, Theme Theme) Appearance
    {
        get
        {
            if (_skin != _skins[_readSkin()]) UpdateSkin();
            return (_skin, _panel.Theme);
        }
    }

    private void UpdateSkin()
    {
        int index = _readSkin();
        if (_skin != _skins[index])
        {
            _skin = _skins[index];
            _panel.Theme = _skin.Create(_bodyFont, _titleFont);
            _scrim.Color = new Color(_skin.Shade, .78f);
            _paper.ShadowColor = new Color(_skin.Shade, .85f);
            _paper.BorderColor = _skin.Line;
            _paper.BgColor = new Color(_skin.Paper, _settings.Current.PanelOpacity / 100f);
            _paper.SetCornerRadiusAll(_skin.Radius);
            _chapter.Text = "    ·    " + _skin.Name;
            foreach (var rule in _rules) rule.Color = new Color(_skin.Gold, .29f);
            foreach (var tab in _tabs) tab?.QueueRedraw();
            _emblem?.QueueRedraw();
            _panel.QueueRedraw();
        }
        for (int i = 0; i < _swatches.Count; i++)
        {
            var key = _swatches[i];
            key.SetPressedNoSignal(i == index);
            key.Disabled = _skinSetting?.Editable != true;
            key.QueueRedraw();
        }
    }

    private void BuildThemeGallery()
    {
        var group = Card(0, "绘卷主题");
        var row = Row(group);
        Fit += compact => row.AddThemeConstantOverride("separation", compact ? 3 : 10);
        for (int i = 0; i < _skins.Length; i++)
        {
            int index = i;
            var swatch = _skins[i];
            var key = ActionButton(row, "Theme_" + swatch.Id, swatch.Name, () =>
            {
                if (_skinSetting == null || _backend == null) return;
                bool ok = _backend.Select(_skinSetting, index);
                RefreshBackend();
                ShowReading();
                Status(ok ? "已切换至" + _skin.Name : _readSkin() == index ? Unsaved : "未能保存主题");
            }, toggle: true);
            _swatches.Add(key);
            key.AccessibilityName = key.TooltipText = "绘卷主题 · " + swatch.Name;
            key.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            key.AddThemeFontOverride("font", _titleFont);
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            {
                bool active = state is "pressed" or "hover_pressed";
                bool hover = state is "hover" or "hover_pressed";
                bool focus = state == "focus";
                var baseColor = swatch.Solid.Lerp(swatch.Accent, active ? .31f : .085f);
                var plate = swatch.Plate(focus ? Colors.Transparent : hover ? baseColor.Lerp(swatch.Gold, .11f) : baseColor,
                    active || hover || focus ? swatch.Gold : swatch.Line, focus ? 2 : 1, 1, 3);
                if (active) plate.BorderWidthBottom = 3;
                key.AddThemeStyleboxOverride(state, plate);
                key.AddThemeColorOverride(state == "normal" ? "font_color" : "font_" + state + "_color", swatch.Ink);
                Fit += small => plate.ContentMarginTop = small ? 3 : 35;
            }
            Fit += small =>
            {
                key.CustomMinimumSize = new(0, small ? 36 : 74);
                key.AddThemeFontSizeOverride("font_size", small ? 13 : 18);
                key.QueueRedraw();
            };
            key.Draw += () =>
            {
                if (_compact != true) DrawCrest(key, swatch, new Vector2(key.Size.X / 2, 21), 1);
                if (key.ButtonPressed && _compact != true)
                    Diamond(key, new Vector2(key.Size.X - 11, 11), 4, swatch.Gold);
            };
        }
    }

    private void AddEmblem(Container parent)
    {
        _emblem = new Control { MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new(36, 36), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        _emblem.Draw += () => DrawCrest(_emblem, _skin, _emblem.Size / 2, .9f);
        parent.AddChild(_emblem);
    }

    private static void Diamond(Control c, Vector2 center, float d, Color color) =>
        c.DrawColoredPolygon([center + Vector2.Up * d, center + Vector2.Right * d,
            center + Vector2.Down * d, center + Vector2.Left * d], color);

    private void DrawCorners()
    {
        Vector2 size = _panel.Size;
        foreach (float x in new[] { 1f, -1f })
        foreach (float y in new[] { 1f, -1f })
        {
            var p = new Vector2(x > 0 ? 7 : size.X - 7, y > 0 ? 7 : size.Y - 7);
            _panel.DrawPolyline([p + new Vector2(23 * x, 0), p, p + new Vector2(0, 23 * y)], _skin.Gold, 1);
            Diamond(_panel, p, 3, _skin.Gold);
            Diamond(_panel, p + new Vector2(6 * x, 6 * y), 2.5f, _skin.Accent);
        }
    }

    private void DrawTab(Button key, string mark)
    {
        if (_compact == true) return;
        var center = new Vector2(28, key.Size.Y * .5f);
        var c = key.ButtonPressed || key == _tabs[^1] ? _skin.Gold : _skin.Muted;
        key.DrawString(_titleFont, center + new Vector2(-9, 6), mark,
            HorizontalAlignment.Center, 18, 16, c);
        if (key.ButtonPressed)
        {
            key.DrawRect(new Rect2(center - Vector2.One * 12, Vector2.One * 24), new Color(c, .7f), false, 1);
            Diamond(key, new Vector2(key.Size.X - 18, center.Y), 4, c);
        }
    }

    // Small vector crests use the same motif index as the reading surface.
    private static void DrawCrest(Control control, FolioSkin skin, Vector2 p, float scale)
    {
        Color color = skin.Gold;
        void Line(float x, float y, float u, float v, float w = 1.5f) =>
            control.DrawLine(p + new Vector2(x, y) * scale, p + new Vector2(u, v) * scale, color, w, true);
        void Arc(float radius, float start, float end) =>
            control.DrawArc(p, radius * scale, start, end, 40, color, 1.4f, true);
        switch (skin.Pattern)
        {
            case 0:
                Line(-14,-9,0,-7,2.6f); Line(0,-7,14,-9,2.6f);
                Line(-12,-1,12,-1,2); Line(-7,-7,-8,11,2.5f); Line(7,-7,8,11,2.5f);
                Line(0,-7,0,-2); Diamond(control,p + new Vector2(0,5)*scale,3*scale,skin.Ink);
                break;
            case 1:
                Arc(11,0,Mathf.Tau);
                for (int i = 0; i < 4; i++)
                {
                    var a = Vector2.Up.Rotated(i * Mathf.Pi / 2);
                    var b = a.Rotated(Mathf.Pi / 2);
                    control.DrawPolyline([p + a*14*scale, p + (a+b)*4*scale, p + b*14*scale],color,1.4f,true);
                }
                Diamond(control,p,3*scale,skin.Ink);
                break;
            case 2:
                Arc(12,-1.3f,2.65f); Line(-7,11,-2,-12,2); Line(-5,1,-13,-6);
                Line(-5,1,-14,-1); Line(-3,-6,5,-10); Line(-3,-6,6,-5); Line(-5,5,4,1);
                break;
            case 3:
                Arc(11,-Mathf.Pi,0); Line(-15,8,-3,-5); Line(-3,-5,8,8);
                Line(2,1,7,-3); Line(7,-3,15,8); Line(-10,11,11,11);
                break;
            default:
                Arc(7,0,Mathf.Tau); Diamond(control,p,3*scale,skin.Ink);
                Line(-16,0,0,-11); Line(0,-11,16,0); Line(-16,0,0,11); Line(0,11,16,0);
                break;
        }
    }
}
