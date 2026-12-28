#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class NextWorkbench
{
    private int _rectChecks, _uiImages, _pairs;
    private readonly List<string> _uiBoxes = ["scene\tcontrol\tx\ty\tw\th\tviewport\tscale\ttext"];
    private static readonly Vector2I[] UiSizes = [new(1280,720), new(1920,1080), new(3840,2160)];
    private async Task UiResize(Vector2I size)
    {
        GetWindow().Size = size;
        _preferences.Update(_preferences.Current with { ScalePercent = size.X == 3840 ? 200 : 100 });
        await WaitForLayout(7);
        AssertNative(GetWindow().Size == size, $"Window {GetWindow().Size} instead of {size}");
    }

    private void UiGeometry(string scene, params Control[] controls)
    {
        var rects = new List<(Control Owner, Rect2 Box)>();
        var bounds = GetViewportRect().Grow(.6f);
        foreach (var c in controls.Distinct())
        {
            if (!c.IsVisibleInTree()) continue;
            var r = c.GetGlobalRect();
            string caption = (c switch { Label l => l.Text, Button b => b.Text, _ => "" }).Replace('\n', ' ').Replace('\t', ' ');
            string key = $"{scene} {c.Name} {caption}";
            AssertNative(r.HasArea() && bounds.Encloses(r), $"Clip {key} {r} outside {bounds}");
            foreach (var (other, rect) in rects)
            {
                if (other.IsAncestorOf(c) || c.IsAncestorOf(other)) continue;
                AssertNative(!r.Intersects(rect), $"Overlap {key} {r} with {other.Name} {rect}");
                _pairs++;
            }
            if (c is Label { AutowrapMode: TextServer.AutowrapMode.Off } or
                Button { AutowrapMode: TextServer.AutowrapMode.Off } && caption.Length != 0)
            {
                var font = c.GetThemeFont("font");
                var lines = (c is Label label ? label.Text : ((Button)c).Text).Split('\n');
                var glyphs = lines.Select(line => font.GetStringSize(line, fontSize: c.GetThemeFontSize("font_size"))).ToArray();
                var text = new Vector2(glyphs.Max(m => m.X), glyphs.Sum(m => m.Y) +
                    Math.Max(0, glyphs.Length - 1) * c.GetThemeConstant("line_spacing"));
                var inset = c is Button ? c.GetThemeStylebox("normal").GetMinimumSize() : Vector2.Zero;
                var scale = c.GetGlobalTransform().Scale.Abs();
                inset *= scale;
                text *= scale;
                AssertNative(text.X + inset.X <= r.Size.X + 1 && text.Y + inset.Y <= r.Size.Y + 1,
                    $"Text clip {key} {text} + {inset} in {r}");
            }
            _uiBoxes.Add(FormattableString.Invariant(
                $"{scene}\t{c.Name}\t{r.Position.X}\t{r.Position.Y}\t{r.Size.X}\t{r.Size.Y}\t{GetWindow().Size}\t{GetWindow().ContentScaleFactor}\t{caption}"));
            rects.Add((c,r));
            _rectChecks++;
        }
    }

    private static Control[] UiLeaves(Node node) => node.FindChildren("*", "Control", true, false)
        .OfType<Control>().Where(c => c is BaseButton or Label or LineEdit or Slider or TextEdit or ItemList or Tree)
        .Where(c => c.IsVisibleInTree()).ToArray();

    private async Task UiShot(string name, params Control[] controls)
    {
        var dir = CapturePath!;
        await CaptureDisplay(dir, name);
        _uiImages++;
        UiGeometry(name, controls);
        File.WriteAllLines(Path.Combine(dir, "rects.tsv"), _uiBoxes);
    }

    private async Task UiWait(Func<bool> ready, string failure, double timeout = 8)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && sw.Elapsed.TotalSeconds < timeout) await WaitForLayout(1);
        AssertNative(ready(), failure);
    }
}
