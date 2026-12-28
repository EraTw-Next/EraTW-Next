using Godot;
using EraTW.Next.GEmuera;

public partial class FrontendProbe
{
    private async Task ProbeMapInput()
    {
        var presenter = new MapNavigationPresenter();
        var overlay = new MapNavigationOverlay { Presenter = presenter };
        var port = new SubViewport { Size = new(960, 540), HandleInputLocally = true };
        AddChild(port);
        port.AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        int sent = 0;
        string? value = null;
        overlay.Navigate += (_, node) => { ++sent; value = node.Value; };
        var map = new MapNavigationData("青岚乡", "林间驿站", MapMode.List,
            [new("river", "渡口", MapAccess.Offered, 0, "022"),
             new("gate", "山门", MapAccess.Denied), new("tea", "山岚亭", MapAccess.Offered, 1, "65"),
             new("back", "返回", MapAccess.Tool, 2, "100")]);
        overlay.Bind(map);
        for (int i = 0; i < 4; ++i) await Frame();
        Button Card(int index) => (Button)overlay.FindChild("MapDestination_" + index, true, false);
        var search = (LineEdit)overlay.FindChild("MapSearch", true, false);
        void Click(Vector2 position, bool down, bool twice = false)
        {
            using var edge = new InputEventMouseButton { Position = position, GlobalPosition = position,
                ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0,
                Pressed = down, DoubleClick = twice };
            port.PushInput(edge, true);
        }
        void Enter(bool down, bool echo = false)
        {
            using var key = new InputEventKey { Keycode = Key.Enter, Pressed = down, Echo = echo };
            port.PushInput(key, true);
        }
        void Filter(string query)
        {
            search.Text = query;
            search.EmitSignal(LineEdit.SignalName.TextChanged, query);
        }
        var hit = Card(0).GetGlobalRect().GetCenter();
        Click(hit, true);
        foreach (var point in new[] { hit + new Vector2(16, 0), hit })
        {
            using var move = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                ButtonMask = MouseButtonMask.Left, Relative = point - hit };
            port.PushInput(move, true);
        }
        Click(hit, false);
        Require(sent == 0, "Map drag returning to a destination caused travel");
        Click(hit, true, true);
        Click(hit, false);
        Require(sent == 0, "A double click repeated travel");
        Click(hit, true);
        overlay.CancelGesture();
        Click(hit, false);
        Require(sent == 0, "Focus loss did not cancel travel");
        Enter(true);
        overlay.Suspend(true);
        Require(!Card(0).IsVisibleInTree() && !search.IsVisibleInTree(), "Map controls exposed under privacy");
        overlay.Suspend(false);
        Card(0).GrabFocus();
        Enter(false);
        Require(sent == 0, "A pre-privacy press travelled after reveal");
        Click(hit, true);
        Click(hit, false);
        Require(sent == 1 && value == "022", "Map changed the native destination");
        search.GrabFocus();
        Filter("山");
        Enter(true);
        Enter(true, true);
        Require(search.HasFocus() && sent == 1, "Held Enter moved focus off the map filter");
        Filter("渡");
        Enter(false);
        Require(search.HasFocus() && sent == 1, "Changing the map filter transferred a held key");
        Filter("山");
        await Frame();
        Enter(true);
        overlay.Bind(map with { Title = "新地图" }, retainView: true);
        Enter(false);
        Require(search.HasFocus() && sent == 1, "A new map inherited the old search gesture");
        Filter("山门");
        Enter(true);
        Enter(false);
        Require(search.HasFocus() && sent == 1, "A denied location became a destination");
        Filter("山");
        await Frame();
        Enter(true);
        Enter(false);
        await Frame();
        Require(Card(1).HasFocus() && sent == 1, "Map filter release failed to focus the offered destination");
        Enter(true);
        Enter(false);
        Require(sent == 2 && value == "65", "A fresh Enter did not navigate exactly once");
        void Tap(Key code, bool shift = false)
        {
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = code, ShiftPressed = shift, Pressed = down };
                port.PushInput(key, true);
            }
        }
        Card(1).ReleaseFocus();
        Tap(Key.Tab, true);
        Require(((Button)overlay.FindChild("MapClose", true, false)).HasFocus() && sent == 2,
            "Reverse tab from no focus skipped close");
        Card(1).GrabFocus();
        Tap(Key.Tab);
        await Frame();
        var tool = (Button)overlay.FindChild("MapTool_2", true, false);
        var selected = (Label)overlay.FindChild("MapSelection", true, false);
        var detail = (Label)overlay.FindChild("MapDetail", true, false);
        var favorite = (Button)overlay.FindChild("MapFavorite", true, false);
        Require(tool.HasFocus() && selected.Text.StartsWith("返回") && favorite.Disabled &&
            !detail.Text.Contains("前往"), $"Map tool still previewed a place: {selected.Text} {detail.Text}");
        Tap(Key.F);
        Require(tool.HasFocus() && sent == 2, "Map tool changed favorites");
        Tap(Key.Tab, true);
        Require(Card(1).HasFocus() && selected.Text.StartsWith("山岚亭") && !favorite.Disabled,
            "Returning from the tool did not restore destination preview");
        Tap(Key.Tab);
        Enter(true);
        overlay.Bind(map with { Title = "重绘" }, retainView: true);
        Enter(false);
        await Frame();
        tool = (Button)overlay.FindChild("MapTool_2", true, false);
        Require(tool.HasFocus() && selected.Text.StartsWith("返回") && sent == 2,
            "Map redraw lost tool focus or inherited the earlier press");
        search.GrabFocus();
        Require(!detail.Text.Contains("Enter 执行"), "Search kept the old execution cue");
        tool.GrabFocus();
        Tap(Key.Enter);
        Require(sent == 3 && value == "100", "Tool Enter did not submit the original command");
        overlay.Bind(map with { Nodes = Enumerable.Range(0, 48).Select(i =>
            new MapNode($"id{i}", $"驿站{i}", MapAccess.Offered, i, $"{i}")).ToArray() });
        for (int i = 0; i < 4; ++i) await Frame();
        var viewport = (ScrollContainer)overlay.FindChild("MapViewport", true, false);
        Enter(true);
        viewport.ScrollVertical = 440;
        Require(viewport.ScrollVertical > 0, "Map did not scroll");
        viewport.ScrollVertical = 0;
        Enter(false);
        Require(sent == 3, "Scroll round trip retained a held Enter");
        Tap(Key.Enter);
        Require(sent == 4 && value == "0", "Fresh Enter after scrolling was lost");
        var rows = new MapNode[] {
            new("10", "驿站10", MapAccess.Offered, 10, "10"), new("1", "驿站1", MapAccess.Offered, 1, "01") };
        presenter.ToggleFavorite(rows[0]);
        overlay.Bind(map with { Nodes = rows });
        search.GrabFocus();
        Filter(" 驿站1 ");
        await Frame();
        Tap(Key.Enter);
        Require(Card(1).HasFocus() && selected.Text.StartsWith("驿站1 ") && sent == 4,
            "Exact destination lost to the favorite prefix match");
        search.GrabFocus();
        Enter(true);
        rows[1] = rows[1] with { Access = MapAccess.Denied };
        overlay.Bind(map with { Nodes = rows }, retainView: true);
        Enter(false);
        Require(search.HasFocus() && sent == 4, "Refresh transferred a held search");
        Tap(Key.Enter);
        Require(search.HasFocus() && selected.Text.Contains("禁止通行") && sent == 4,
            "Denied exact destination selected a prefix match");
        overlay.Bind(map with { Nodes = [..rows, rows[0] with { Name = rows[1].Name, Id = "dup", ChoiceIndex = 2 }] },
            retainView: true);
        search.EmitSignal(LineEdit.SignalName.TextSubmitted, search.Text);
        Require(search.HasFocus() && selected.Text.Contains("同名") && sent == 4,
            "Ambiguous exact destination selected a route");
        var distant = Enumerable.Range(100, 40).Select(i =>
            new MapNode($"id{i}", $"驿站{i}", MapAccess.Offered, i, $"{i}")).Append(rows[1]).ToArray();
        overlay.Bind(map with { Nodes = distant });
        search.GrabFocus();
        Filter("驿站1");
        for (int i = 0; i < 4; ++i) await Frame();
        viewport.ScrollVertical = 0;
        var blocked = (Button)overlay.FindChild("MapPlace_40", true, false);
        Require(blocked.Disabled && !ChoiceVisibility.Readable(viewport, blocked),
            "Denied exact result fixture started in view");
        Tap(Key.Enter);
        await Frame();
        Require(search.HasFocus() && selected.Text.Contains("禁止通行") &&
            ChoiceVisibility.Readable(viewport, blocked) && sent == 4,
            "Denied exact result stayed offscreen or armed a route");
        Tap(Key.Enter);
        Require(search.HasFocus() && sent == 4, "Repeated search submitted a denied destination");
        var plain = map with { Nodes = [
            new("first", "渡口", MapAccess.Tool, 0, "23"), new("second", "回去", MapAccess.Tool, 1, "100")] };
        overlay.Bind(plain);
        await Frame();
        var summary = (Label)overlay.FindChild("MapSummary", true, false);
        Require(summary.Text.Contains("2 / 2"), "Plain commands reported no usable choices");
        search.GrabFocus();
        Filter("回");
        await Frame();
        Require(summary.Text.Contains("1 / 2") && overlay.FindChild("MapTool_0", true, false) == null,
            "Plain commands ignored the filter");
        Tap(Key.Enter);
        await Frame();
        Require(sent == 4 && ((Button)overlay.FindChild("MapTool_1", true, false)).HasFocus(),
            "First Enter must only locate the matching command");
        Tap(Key.Enter);
        Require(sent == 5 && value == "100", "Fresh Enter lost the filtered command");
        overlay.Bind(plain with { Nodes = [plain.Nodes[1] with { Value = "101" }] }, retainView: true);
        Require(((Button)overlay.FindChild("MapClose", true, false)).HasFocus(),
            "A replacement command inherited focus by index");
        overlay.Bind(plain with { Nodes = [plain.Nodes[0] with { Name = "回去休息" }, plain.Nodes[1]] });
        search.GrabFocus();
        Filter("回去");
        search.EmitSignal(LineEdit.SignalName.TextSubmitted, search.Text);
        Require(((Button)overlay.FindChild("MapTool_1", true, false)).HasFocus() && sent == 5,
            "Exact command lost to a prefix match");
        var pier = rows[0] with { Name = "渡口", People = ["小铃儿"] };
        var tea = rows[1] with { Name = "茶屋", Access = MapAccess.Offered, People = ["小铃"] };
        overlay.Bind(map with { Nodes = [pier, tea] });
        search.GrabFocus();
        Filter(" 小铃 ");
        await Frame();
        Tap(Key.Enter);
        Require(Card(1).HasFocus() && sent == 5, "Favorite prefix displaced an exact person match");
        Tap(Key.Enter);
        Require(sent == 6 && value == "01", "Person lookup changed the original route value");
        search.GrabFocus();
        overlay.Bind(map with { Nodes = [pier, tea with { Access = MapAccess.Denied }] }, retainView: true);
        Tap(Key.Enter);
        Require(search.HasFocus() && selected.Text.Contains("禁止通行") && sent == 6,
            "Denied exact person match focused an unrelated route");
        overlay.Bind(map with { Nodes = [pier with { People = ["小铃"] }, tea] }, retainView: true);
        Tap(Key.Enter);
        Require(search.HasFocus() && selected.Text.Contains("同名人物") && sent == 6,
            "Ambiguous person match picked a destination");
        overlay.Bind(map with { Nodes = [pier with { Name = "小铃" }, tea] }, retainView: true);
        Tap(Key.Enter);
        Require(Card(10).HasFocus() && sent == 6, "Person match displaced the exact place name");
        // COM604 can supply a current location even without any destinations.
        overlay.Bind(plain with { Nodes = [new("here", "林间驿站", MapAccess.Current), ..plain.Nodes] });
        search.GrabFocus();
        Filter("回去");
        await Frame();
        Require(summary.Text.Contains("1 / 2") && overlay.FindChild("MapTool_0", true, false) == null,
            "Current location prevented command filtering");
        Tap(Key.Enter);
        await Frame();
        Require(((Button)overlay.FindChild("MapTool_1", true, false)).HasFocus() &&
            selected.Text.StartsWith("回去") && sent == 6, "Current location displaced exact command focus");
        Tap(Key.Enter);
        Require(sent == 7 && value == "100", "Location context changed the selected command");
        port.Size = new(1280, 720);
        var local = map with { Mode = MapMode.Local, Nodes = [
            new("here", "林间驿站", MapAccess.Current, Column: 0, Row: 0),
            map.Nodes[0] with { Column = 1, Row = 0, Connected = true }] };
        overlay.Bind(local);
        Filter("渡口");
        await Frame();
        var status = (Label)Card(0).FindChild("PlaceStatus", true, false);
        Require(summary.IsVisibleInTree() && summary.Text.Contains("直通 1 处") && status.Text == "直通" &&
            presenter.Present(local, new("渡口", false, false)).Connections.Length == 0 && sent == 7,
            "Filtering out the origin hid a direct route or drew a dangling line");
        overlay.Dismiss();
        port.QueueFree();
        await Frame();
        GD.Print("ERATW_MAP_INPUT:PASS drag=true double=true privacy=true searchRelease=true exactValue=true");
    }
}
