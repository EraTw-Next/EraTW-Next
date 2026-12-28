#nullable enable
using System;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class MapNavigationOverlay
{
    private static void Place(Control item, float x, float y, float width, float height)
    {
        item.Position = new Vector2(MathF.Round(x), MathF.Round(y));
        item.Size = new Vector2(MathF.Max(1, MathF.Floor(width)), MathF.Max(1, MathF.Floor(height)));
    }

    private void LayoutControls()
    {
        if (Data == null || Size.X < 1 || Size.Y < 1) return;
        _small = Size.X < 800 || Size.Y < 590;
        float margin = _small ? 6 : 26;
        float w = Math.Min(1480, Size.X - margin * 2);
        float h = Math.Min(960, Size.Y - margin * 2);
        Place(_paper, (Size.X - w) / 2, (Size.Y - h) / 2, w, h);
        float pad = _small ? 10 : 24;
        float header = _small ? 48 : 78, row = _small ? 36 : 42;
        float bottom = _small ? 65 : 81;
        float key = _small ? 54 : 84;
        float right = w - pad;
        _heading.AddThemeFontSizeOverride("font_size", _small ? 18 : 23);
        float stamp = _small ? 30 : 36;
        Place(_seal, pad, _small ? 9 : 18, stamp, stamp);
        Place(_heading, pad + stamp + 12, _small ? 4 : 8, right - pad - stamp - key - 28, _small ? 38 : 34);
        _summary.Visible = !_small;
        Place(_summary, right - key - 285, 43, 265, 25);
        _paper.QueueRedraw();
        _location.Visible = !_small;
        Place(_location, pad + stamp + 12, 43, right - pad - key - stamp - 306, 25);
        Place(_close, right - key, _small ? 6 : 17, key, row);
        Place(_search, pad, header, right - pad - 3 * (key + 6), row);
        Place(_people, right - 3 * key - 12, header, key, row);
        Place(_pinned, right - 2 * key - 6, header, key, row);
        Place(_switch, right - key, header, key, row);
        float top = header + row + (_small ? 8 : 14);
        Place(_scroll, pad, top, right - pad, h - top - bottom);
        Place(_selected, pad, h - bottom + 5, right - pad - 110, 26);
        Place(_detail, pad, h - bottom + 33, right - pad - 110, 24);
        Place(_favorite, right - 96, h - bottom + 12, 96, row);
        LayoutBoard();
    }

    private void LayoutBoard()
    {
        var entries = _cards.ToArray();
        float width = Math.Max(150, _scroll.Size.X - Math.Max(16, _scroll.GetVScrollBar().Size.X));
        float tools = _tools.Count > 0 ? 50 : 0;
        float height = Math.Max(100, _scroll.Size.Y - Math.Max(16, _scroll.GetHScrollBar().Size.Y) - tools);
        float gap = _small ? 10 : 20;
        if (entries.Length == 0 && _tools.Count > 0) height = 0;
        if (_page.Mode == MapMode.Local && entries.Length > 0)
        {
            // Preserve the real order of both axes and allocate enough space for every
            // occupied row/column. Large maps scroll instead of overlapping buttons.
            var columns = entries.Select(p => p.Value.Column!.Value).Distinct().Order().ToArray();
            var rows = entries.Select(p => p.Value.Row!.Value).Distinct().Order().ToArray();
            float card = _small ? 148 : 182, tall = _small ? 86 : 96;
            width = Math.Max(width, columns.Length * (card + gap));
            height = Math.Max(height, rows.Length * (tall + gap));
            float stepX = width / columns.Length, stepY = height / rows.Length;
            foreach (var (button, node) in entries)
            {
                int x = Array.IndexOf(columns, node.Column!.Value);
                int y = Array.IndexOf(rows, node.Row!.Value);
                Place(button, (x + .5f) * stepX - card / 2, (y + .5f) * stepY - tall / 2, card, tall);
                LayoutCard(button, false);
            }
        }
        else if (_page.Mode == MapMode.Regions && entries.Length > 0)
        {
            int columns = Math.Clamp((int)(width / (_small ? 166 : 264)), 1, 3);
            int rows = (entries.Length + columns - 1) / columns;
            float tall = _small ? 90 : 120;
            float cell = (width - gap) / columns;
            height = Math.Max(height, rows * (tall + gap) + gap);
            for (int i = 0; i < entries.Length; i++)
            {
                var button = entries[i].Key;
                Place(button, gap + cell * (i % columns), gap + (tall + gap) * (i / columns), cell - gap, tall);
                LayoutCard(button, false);
            }
        }
        else
        {
            float y = 5;
            for (int i = 0; i <= entries.Length; i++)
            {
                foreach (var group in _groups.Where(g => g.Start == i))
                {
                    Place(group.Label, 12, y, width - 24, 25);
                    y += 30;
                }
                if (i == entries.Length) break;
                var button = entries[i].Key;
                Place(button, 8, y, width - 16, _small ? 64 : 52);
                LayoutCard(button, true);
                y += button.Size.Y + 7;
            }
            height = Math.Max(y, height);
        }
        float at = 8, toolY = height + 4;
        foreach (var tool in _tools.Keys)
        {
            float toolW = Math.Min(width - 16, Math.Clamp(tool.Text.Length * 16 + 32, 92, 188));
            if (at + toolW > width) { at = 8; toolY += 44; }
            Place(tool, at, toolY, toolW, 36);
            at += toolW + 8;
        }
        _board.CustomMinimumSize = new Vector2(width, tools > 0 ? toolY + 44 : height);
        _board.Size = _board.CustomMinimumSize;
        _board.QueueRedraw();
    }

    private void LayoutCard(Button button, bool list)
    {
        var title = button.GetNode<Label>("PlaceName");
        var state = button.GetNode<Label>("PlaceStatus");
        var people = button.GetNode<Label>("PeopleBadge");
        float w = button.Size.X, h = button.Size.Y;
        if (list)
        {
            if (_small)
            {
                Place(title, 10, 5, w / 2 - 14, 26);
                Place(state, 10, 31, w - 20, 24);
                Place(people, w / 2, 5, w / 2 - 9, 26);
            }
            else
            {
                Place(title, 16, 5, w * .36f - 18, h - 10);
                Place(state, w * .36f, 5, w * .36f - 2, h - 10);
                Place(people, w * .72f, 5, w * .28f - 12, h - 10);
            }
            return;
        }
        float pad = _small ? 8 : 13;
        float start = (h - (people.Visible ? 72 : 48)) / 2;
        Place(title, pad, start, w - 2 * pad, 26);
        Place(state, pad, start + 26, w - 2 * pad, 22);
        Place(people, pad, start + 48, w - 2 * pad, 23);
    }

    private void DrawScrollFrame()
    {
        var rim = new Rect2(new Vector2(5, 5), _paper.Size - new Vector2(10, 10));
        _paper.DrawRect(rim, new Color("bda37858"), false);
        var stamp = _seal.GetRect();
        _paper.DrawRect(stamp, new Color("9d3c32"));
        _paper.DrawRect(stamp.Grow(-3), new Color("f8d59cc0"), false);
        float y = _scroll.Position.Y + _scroll.Size.Y + 1;
        _paper.DrawLine(new(_scroll.Position.X, y), new(_scroll.Position.X + _scroll.Size.X, y),
            new Color("bda3789e"), 1);
    }

    // Decorative ridges stay below the nodes. Only witnessed edges receive a
    // route stroke. The decoration has no coordinates, hit targets or RNG.
    private void DrawLandscape(Vector2 size)
    {
        var sun = new Vector2(size.X * .84f, size.Y * .22f);
        _board.DrawCircle(sun, Math.Min(46, size.Y * .12f), new Color("bd705443"));
        for (int layer = 0; layer < 3; layer++)
        {
            const int count = 96;
            var ridge = new Vector2[count + 3];
            for (int i = 0; i <= count; i++)
            {
                float t = (float)i / count;
                float wave = MathF.Sin(t * 14 + layer * 3) * .09f + MathF.Sin(t * 31 + layer) * .04f +
                    MathF.Sin(t * 68 - layer * 4) * .012f;
                ridge[i] = new(size.X * t, size.Y * (.59f + .13f * layer + wave));
            }
            ridge[^2] = size;
            ridge[^1] = new(0, size.Y);
            _board.DrawColoredPolygon(ridge, layer switch
            {
                0 => new Color("193735"), 1 => new Color("142f2e"), _ => new Color("102929")
            });
        }
    }

    private void DrawBoard()
    {
        var size = _board.Size;
        _board.DrawRect(new Rect2(Vector2.Zero, size), new Color("0e2223"));
        if (Data == null || _page.Mode == MapMode.List) return;
        DrawLandscape(size);
        foreach (var edge in _page.Connections)
        {
            var from = _cards.First(p => p.Value.Id == edge.From).Key.GetRect().GetCenter();
            var to = _cards.First(p => p.Value.Id == edge.To).Key.GetRect().GetCenter();
            bool lit = _preview?.Id == edge.To;
            _board.DrawLine(from, to, new Color("0b2424"), 7, true);
            _board.DrawLine(from, to, lit ? Gold : new Color("63a797"), lit ? 3 : 2, true);
            var middle = (from + to) / 2;
            _board.DrawCircle(middle, 5, new Color("0a1a22"));
            _board.DrawCircle(middle, 3, lit ? Gold : Jade);
        }
    }
}
