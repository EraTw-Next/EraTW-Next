using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeContextBar(SubViewport port)
    {
        var card = new ReadingContextBar();
        port.AddChild(card);
        var data = new ReadingContext("昼", [new("one", "一", false, null, false),
            new("two", "二", false, null, false)]);
        card.Present(data, 326, ReadingContext.Header + ReadingContext.Row);
        await Frame();
        var visits = new List<string>();
        card.InspectRequested += (_, id) => visits.Add(id);
        foreach (var id in new[] { "one", "" })
        {
            var point = card.Entry(id)!.GetGlobalRect().GetCenter();
            void Click(bool down)
            {
                using var edge = new InputEventMouseButton { Position = point, GlobalPosition = point,
                    ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 };
                port.PushInput(edge, true);
            }
            Click(true);
            foreach (var pos in new[] { point + Vector2.Right * 16, point })
            {
                using var drag = new InputEventMouseMotion { Position = pos, GlobalPosition = pos,
                    Relative = pos - point, ButtonMask = MouseButtonMask.Left };
                port.PushInput(drag, true);
            }
            Click(false);
            Require(visits.Count == 0, "Returning drag opened the roster");
            Click(true);
            Click(false);
            Require(visits.SequenceEqual([id]), "Fresh roster click lost the original actor");
            visits.Clear();
        }
        card.QueueFree();
        await Frame();
    }

    private async Task ProbeReading()
    {
        var port = new SubViewport { Size = new(960, 540), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(port);
        await ProbeContextBar(port);
        var label = new RichTextLabel { Size = new(640, 320), Threaded = true, BbcodeEnabled = false };
        // Match the modern shell instead of resolving a fallback font for every CJK glyph.
        label.AddThemeFontOverride("normal_font", FolioSkin.Body());
        var group = new Control { Size = port.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        port.AddChild(group);
        group.AddChild(label);
        var follow = new TranscriptFollower { Passage = label, Position = new Vector2(665, 16) };
        group.AddChild(follow);
        var bar = label.GetVScrollBar();
        ReadingPage Page(int last) => ReadingPage.From(Enumerable.Range(last - 199, 200)
            .Select(i => new ReadingLine(i, $"〔{i:D3}〕山月照衣，かな と カナ。  [１０]　読む / 12")).ToList(), true);
        long peakMs = 0;
        async Task Settle([System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            // Headless rendering can outrun the threaded CJK font layout.
            // Bound the actual wait independently of the render frame rate.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int frames = 0;
            while (clock.Elapsed.TotalSeconds < 5)
            {
                await Frame();
                ++frames;
                if (label.IsFinished() && !follow.Restoring && frames >= 5)
                {
                    peakMs = Math.Max(peakMs, clock.ElapsedMilliseconds);
                    if (clock.ElapsedMilliseconds > 1500) GD.Print($"Reading layout line={line} ms={clock.ElapsedMilliseconds} frames={frames}");
                    return;
                }
            }
            throw new TimeoutException($"Text layout at line {line} still pending after {clock.ElapsedMilliseconds} ms " +
                $"({frames} frames): finished={label.IsFinished()} restoring={follow.Restoring} " +
                $"visible={label.IsVisibleInTree()} processing={follow.IsProcessing()}.");
        }
        follow.Present(Page(500));
        await Settle();
        Require(bar.Value > 1000 && Math.Abs(bar.Value - (bar.MaxValue - bar.Page)) <= 1, "initial bottom");
        bar.Value -= 2 * bar.Page;
        var offset = bar.Value - label.GetParagraphOffset(175);
        Require(follow.Visible && !follow.Following, "unlocked");
        for (int i = 1; i <= 100; i++)
        {
            follow.Appended();
            if (i % 10 == 0) { follow.Present(Page(500 + i)); await Frame(); }
        }
        await Settle();
        double drift = Math.Abs(bar.Value - label.GetParagraphOffset(75) - offset);
        Require(drift <= 1 && follow.Visible && follow.Unread == 100, $"anchor drift={drift} unread={follow.Unread}");
        void Mouse(Vector2 point, MouseButton button)
        {
            foreach (bool down in new[] { true, false })
            {
                using var click = new InputEventMouseButton { Position = point, GlobalPosition = point, Factor = 1,
                    ButtonIndex = button, Pressed = down, ButtonMask = down && button == MouseButton.Left ? MouseButtonMask.Left : 0 };
                port.PushInput(click, true);
            }
        }
        Mouse(follow.GetGlobalRect().GetCenter(), MouseButton.Left);
        await Settle();
        Require(follow.Following && !follow.Visible && bar.Value + bar.Page >= bar.MaxValue - 1, "capsule");
        bar.Value = 40;
        follow.Appended();
        follow.Present(Page(810));
        await Settle();
        Require(bar.Value < 1 && !follow.Following, "evicted anchor");
        bar.Value = bar.MaxValue;
        follow.Appended();
        follow.Present(Page(811));
        await Settle();
        Require(follow.Following && follow.Unread == 0 && bar.Value + bar.Page >= bar.MaxValue - 1, "bottom relock");
        label.FocusMode = Control.FocusModeEnum.All;
        label.GrabFocus();
        int clamped = 0;
        foreach (var key in new[] { Key.None, Key.End, Key.Pagedown, Key.Down })
        {
            label.Size = new(640, 160);
            await Settle();
            Mouse(new Vector2(165, 100), MouseButton.WheelUp);
            await Settle();
            Require(!follow.Following && follow.Visible && bar.Value + bar.Page < bar.MaxValue - 1,
                "reading near the bottom should unlock");
            label.Size = new(640, 420);
            await Settle();
            Require(bar.Value + bar.Page >= bar.MaxValue - 1 && !follow.Following && follow.Visible,
                "resizing alone should clamp without overriding a manual anchor");
            if (key == Key.None) Mouse(new Vector2(165, 100), MouseButton.WheelDown);
            else foreach (bool down in new[] { true, false })
            {
                using var input = new InputEventKey { Keycode = key, Pressed = down };
                port.PushInput(input, true);
            }
            await Settle();
            Require(follow.Following && !follow.Visible, $"clamped bottom lost {key} relock");
            follow.Appended();
            follow.Present(Page(812 + clamped++));
            await Settle();
            Require(follow.Following && follow.Unread == 0 && bar.Value + bar.Page >= bar.MaxValue - 1,
                $"clamped {key} did not follow the next line");
        }
        label.Size = new(640, 320);
        await Settle();
        GD.Print($"ERATW_RELOCK:PASS clamped={clamped} wheel=true keys=3 unread=0");
        follow.Present(Page(816));
        await Frame();
        bool received = false;
        label.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) received = true; };
        string State() => $"finished={label.IsFinished()} restoring={follow.Restoring} following={follow.Following} pos={bar.Value} max={bar.MaxValue} page={bar.Page}";
        string before = State();
        Mouse(new Vector2(165, 100), MouseButton.WheelUp);
        string after = State();
        await Settle();
        Require(received && !follow.Following && follow.Visible && bar.Value + bar.Page < bar.MaxValue - 1,
            $"wheel lost during layout input={received} before={before} after={after} settled={State()}");
        var rail = new Control { Size = port.Size };
        port.AddChild(rail);
        for (int cycle = 0; cycle < 3; cycle++)
        {
            group.Reparent(rail, false);
            group.Reparent(port, false);
            await Settle();
            Require(!follow.Following && follow.Visible, "remount lost reading position");
            Mouse(follow.GetGlobalRect().GetCenter(), MouseButton.Left);
            await Settle();
            Require(follow.Following && !follow.Visible, "remount lost capsule signal");
            bar.Value -= bar.Page;
            Require(!follow.Following && follow.Visible, "remount lost scroll signal");
        }
        ReadingPage Repeated(int first) => ReadingPage.From(Enumerable.Range(first, 200)
            .Select(i => new ReadingLine(i, "……")).ToList(), false);
        follow.Reset();
        follow.Present(Repeated(1000));
        await Settle();
        bar.Value = label.GetParagraphOffset(120) + 3;
        follow.Appended();
        follow.Present(Repeated(1001));
        await Settle();
        Require(Math.Abs(bar.Value - label.GetParagraphOffset(119) - 3) <= 1,
            "identical text hid a change in paragraph identity");
        GD.Print($"ERATW_READING:PASS mixed=500 appended=100 drift={drift:F2} capsule=true eviction=true relock=true wheel=true remount=3 repeated=true peakMs={peakMs}");
        port.QueueFree();
        await Frame();
    }
}
