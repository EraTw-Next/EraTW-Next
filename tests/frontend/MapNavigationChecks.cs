using System;
using System.Linq;
using EraTW.Next.GEmuera;

internal static class MapNavigationChecks
{
    public static void Run()
    {
        var presenter = new MapNavigationPresenter();
        var here = new MapNode("here", "门廊", MapAccess.Current, Column: 7, Row: 3, People: ["舟舟"]);
        var east = new MapNode("east", "东门", MapAccess.Offered, 3, "0007", 16, 3,
            People: ["阿南", "阿南"], Connected: true);
        var west = new MapNode("west", "小径", MapAccess.Offered, 5, "43", 1, 3);
        var shut = new MapNode("locked", "后院", MapAccess.Denied, 6, "16", 7, 1, Connected: true);
        var data = new MapNavigationData("林间", "门廊", MapMode.Local, [here, east, west, shut]);
        CheckTimedRedraw(data, here, east, west, shut);
        var page = presenter.Present(data, new());
        Require(page.Mode == MapMode.Local && page.Nodes.Length == 4 &&
            page.Connections is [{ From: "here", To: "east" }], "Draw only witnessed open links.");
        Require(!shut.CanChoose && !here.CanChoose && east.CanChoose && east.Value == "0007",
            "Choice identity comes from the original input, never geometry.");
        Require(presenter.Present(data, new("阿南")).Nodes.SequenceEqual([east]), "Person search.");
        Require(presenter.Present(data, new(PeopleOnly: true)).Nodes.SequenceEqual([here, east]), "Presence filter.");
        Require(presenter.Present(data, new(" 门 ")).Nodes.SequenceEqual([here, east]), "Trimmed location search.");
        Require(presenter.Present(data, new("不存在")).Nodes.Length == 0, "Empty search.");
        presenter.ToggleFavorite(west);
        Require(presenter.Present(data, new()).Nodes[0] == west &&
            presenter.Present(data, new(FavoritesOnly: true)).Nodes.SequenceEqual([west]), "Pin and filter.");
        var ambiguous = west with { SharedName = true, Access = MapAccess.Unknown };
        presenter.ToggleFavorite(ambiguous);
        Require(!ambiguous.CanFavorite && !ambiguous.CanChoose && !presenter.IsFavorite(ambiguous) &&
            presenter.IsFavorite(west), "A repeated name inherited or changed the previous pin.");
        presenter.ToggleFavorite(west);
        Require(!presenter.IsFavorite(west), "Unpin.");
        var mod = data with { Mode = MapMode.List };
        Require(presenter.Present(mod, new()).Mode == MapMode.List, "Mod list.");
        var bad = data with { Nodes = [here, east, west with { Column = 16 }] };
        Require(presenter.Present(bad, new()).Mode == MapMode.List, "Colliding cells need a list.");
        Require(presenter.Present(data with { Nodes = [here, east with { Row = -1 }] }, new()).Mode == MapMode.List,
            "Invalid coordinates.");
        Require(MapNavigationPresenter.TravelCaption("松林渡口　单程 18 分") == ("松林渡口", "18 分") &&
            MapNavigationPresenter.TravelCaption("竹林  单程  64 TSP") == ("竹林", "64 TSP") &&
            MapNavigationPresenter.TravelCaption("测试 54") == ("测试 54", null) &&
            MapNavigationPresenter.TravelCaption("测试 单程 -3 分") == ("测试 单程 -3 分", null),
            "Never invent a time or reinterpret TSP as minutes.");
        Require(MapNavigationPresenter.Badges("渡口", "渡口  清洁度:高\r阿舟        工作中\r小路  睡眠中")
            .SequenceEqual(["阿舟", "小路"]) &&
            MapNavigationPresenter.Badges("渡口", "渡口旁  清洁度:高\r阿舟  工作中").Length == 0 &&
            MapNavigationPresenter.Badges("渡口", "渡口\r清洁度:高").Length == 0,
            "Use only the visible names in this location's tooltip.");
    }

    private static void CheckTimedRedraw(MapNavigationData data, MapNode here, MapNode east, MapNode west, MapNode shut)
    {
        var previous = new PresentationWaitKey(Guid.NewGuid(), 101, 500, 1, 2, 3, "COM400");
        var current = previous with { Request = 104, Revision = 510, Generation = 6 };
        var intermediate = previous with { Request = 102, Revision = 501, Generation = 4 };
        Require(MapNavigationData.AwaitBinding(previous, intermediate, current, true) &&
            MapNavigationData.AwaitBinding(previous, current, current, false) &&
            !MapNavigationData.AwaitBinding(previous, current, current, true),
            "The map must remain inert until the scroll and live permit agree.");
        foreach (var unrelated in new[] { previous, current with { Session = Guid.NewGuid() },
            current with { Load = 3 }, current with { Content = 4 }, current with { Decision = null },
            current with { Decision = "other" }, current with { Request = -1 } })
            Require(!MapNavigationData.AwaitBinding(previous, intermediate, unrelated, false),
                "An obsolete map survived an unrelated wait.");
        var identical = data with { Nodes = [here with { People = ["舟舟"] },
            east with { People = ["阿南", "阿南"] }, west, shut] };
        Require(data.CanKeepControls(previous, current, identical), "Transport-only redraw lost a held destination.");
        foreach (var changed in new[] {
            current with { Request = previous.Request }, current with { Revision = previous.Revision - 1 },
            current with { Session = Guid.NewGuid() }, current with { Load = 2 }, current with { Content = 3 },
            current with { Decision = null }, current with { Decision = "other" } })
            Require(!data.CanKeepControls(previous, changed, identical), "Stale or unrelated redraw retained controls.");
        foreach (var changed in new[] {
            east with { Value = "7" }, east with { ChoiceIndex = 4 }, east with { Access = MapAccess.Denied },
            east with { People = ["阿南"] }, east with { Column = 15 }, east with { Connected = false } })
            Require(!data.CanKeepControls(previous, current, data with { Nodes = [here, changed, west, shut] }),
                "Changed map retained a stale destination.");
        Require(!data.CanKeepControls(previous, current, data with { Nodes = [here, west, east, shut] }) &&
            !data.CanKeepControls(previous, current, data with { Mode = MapMode.List }),
            "Changed map layout retained a held button.");
        int sends = 0;
        var proxy = new HostCommandProxy(() => current);
        bool Send(string value) { ++sends; return value == "0007"; }
        Require(!proxy.TryDispatch(previous, east.Value!, Send) && proxy.TryDispatch(current, east.Value!, Send) &&
            sends == 1, "Keeping a control must never keep its old permit or change its exact value.");
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
