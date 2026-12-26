#nullable enable
using System;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class ReadingContextBar : Panel
{
    private readonly Label _summary = new() { Name = "ContextTime", ClipText = true,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button[] _rows = new Button[3];
    private ReadingContext? _data;
    private ReadingContext? _pressed;
    internal event Action<ReadingContext, string>? InspectRequested;

    public ReadingContextBar()
    {
        Name = "ReadingContextBar";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        var box = new StyleBoxFlat { BgColor = new Color("102634ee"), BorderColor = new Color("436774") };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(10);
        AddThemeStyleboxOverride("panel", box);
        _summary.AddThemeFontSizeOverride("font_size", 15);
        _summary.AddThemeColorOverride("font_color", new Color("f3ce8c"));
        AddChild(_summary);
        for (int i = 0; i < _rows.Length; i++)
        {
            int index = i;
            var row = _rows[i] = new Button { Name = "ContextPerson_" + i, ClipText = true,
                Alignment = HorizontalAlignment.Left, MouseDefaultCursorShape = CursorShape.PointingHand,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
            row.AddThemeFontSizeOverride("font_size", 15);
            row.AddThemeColorOverride("font_hover_color", new Color("abeed8"));
            var background = new StyleBoxFlat { BgColor = new Color("1c3746") };
            background.SetCornerRadiusAll(6);
            background.SetContentMarginAll(5);
            row.AddThemeStyleboxOverride("normal", background);
            row.ButtonDown += () => _pressed = _data;
            row.Pressed += () =>
            {
                if (!row.Disabled && row.IsVisibleInTree() && _data != null && ReferenceEquals(_pressed, _data) &&
                    index < _data.People.Length) InspectRequested?.Invoke(_data, _data.People[index].Id);
                _pressed = null;
            };
            AddChild(row);
        }
    }

    internal void Present(ReadingContext? data, float width, float height)
    {
        int desired = data?.HeightFor(width, height) ?? 0;
        if (data == null || desired == 0)
        {
            _pressed = _data = null;
            Hide();
            return;
        }
        var size = new Vector2(MathF.Min(326, MathF.Floor(width)), desired);
        if (Visible && ReferenceEquals(_data, data) && Size == size) return;
        _pressed = null;
        _data = data;
        Size = size;
        _summary.Position = new(12, 0);
        _summary.Size = new(size.X - 24, ReadingContext.Header - 3);
        _summary.Text = data.Clock + (data.People.Length == 0 ? "" :
            (data.Clock.Length == 0 ? "" : "    ·    ") + "同场 " + data.People.Length);
        _summary.TooltipText = _summary.Text;
        int count = (desired - ReadingContext.Header) / ReadingContext.Row;
        for (int i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            row.Visible = i < count;
            if (!row.Visible) continue;
            var actor = data.People[i];
            row.Text = actor.Caption;
            row.AccessibilityName = actor.Caption;
            row.Disabled = data.Timed;
            row.MouseDefaultCursorShape = data.Timed ? CursorShape.Arrow : CursorShape.PointingHand;
            row.TooltipText = actor.Caption + "\n" +
                (data.Timed ? "限时选择期间无法打开人物手记" : actor.Hint);
            row.AddThemeColorOverride("font_color", new Color(actor.Target ? "abeed8" : "f0eee1"));
            row.Position = new(6, ReadingContext.Header + i * ReadingContext.Row - 2);
            row.Size = new(size.X - 12, ReadingContext.Row - 5);
        }
        Show();
    }
}
