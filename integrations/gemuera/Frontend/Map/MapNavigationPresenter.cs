#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal enum MapMode { Local, Regions, List }
internal enum MapAccess { Current, Offered, Denied, Unknown, Tool }

internal sealed record MapNode(string Id, string Name, MapAccess Access, int? ChoiceIndex = null,
    string? Value = null, long? Column = null, long? Row = null, string? Cost = null,
    string[]? People = null, bool Connected = false, bool SharedName = false)
{
    public bool Direct => Connected && Access == MapAccess.Offered;
    public bool CanFavorite => Access != MapAccess.Tool && !SharedName;
    public bool CanChoose => Access is MapAccess.Offered or MapAccess.Tool &&
        ChoiceIndex is >= 0 && !string.IsNullOrEmpty(Value);
    public string Status => Access switch
    {
        MapAccess.Current => "当前位置",
        MapAccess.Denied => "禁止通行",
        MapAccess.Unknown when SharedName => "同名路线 · 未确认",
        MapAccess.Unknown => "未确认",
        MapAccess.Tool => "原菜单",
        _ => Connected ? "直通" : "可选择"
    };
}

internal sealed record MapNavigationData(string Title, string Location, MapMode Mode, MapNode[] Nodes)
{
    // An intermediate journal frame must not replace an open map while
    // the scroll is catching up. This is never authority to dispatch.
    internal static bool AwaitBinding(PresentationWaitKey previous, PresentationWaitKey shown,
        PresentationWaitKey live, bool bound) =>
        previous.SameDecision(shown) && shown.SameDecision(live) &&
        shown.Request > previous.Request && shown.Revision > previous.Revision &&
        (live == shown && !bound || live.Request > shown.Request && live.Revision > shown.Revision);

    // A timed redraw may replace the transport permit while a destination is held.
    // The fingerprint alone does not cover tooltip badges from the button surface.
    internal bool CanKeepControls(PresentationWaitKey previous, PresentationWaitKey current, MapNavigationData next)
    {
        if (!previous.SameDecision(current) || current.Request <= previous.Request ||
            current.Revision <= previous.Revision || Mode != next.Mode || Title != next.Title ||
            Location != next.Location || Nodes.Length != next.Nodes.Length) return false;
        for (int i = 0; i < Nodes.Length; ++i)
        {
            var before = Nodes[i];
            var after = next.Nodes[i];
            if (before with { People = after.People } != after ||
                !(before.People ?? []).SequenceEqual(after.People ?? [])) return false;
        }
        return true;
    }
}
internal readonly record struct MapFilter(string Query = "", bool PeopleOnly = false, bool FavoritesOnly = false);
internal readonly record struct MapConnection(string From, string To);
internal sealed record MapNavigationPage(MapMode Mode, MapNode[] Nodes, MapConnection[] Connections);

internal interface IMapNavigationPresenter
{
    MapNavigationPage Present(MapNavigationData data, MapFilter filter);
    bool IsFavorite(MapNode node);
    void ToggleFavorite(MapNode node);
}

internal sealed class MapNavigationPresenter : IMapNavigationPresenter
{
    // Local UI preferences only. A pin never remembers an input value or an old command.
    private readonly HashSet<string> _favorites = new(StringComparer.Ordinal);

    public bool IsFavorite(MapNode node) => node.CanFavorite && _favorites.Contains(node.Id);
    public void ToggleFavorite(MapNode node)
    {
        if (node.CanFavorite && !_favorites.Add(node.Id)) _favorites.Remove(node.Id);
    }

    public MapNavigationPage Present(MapNavigationData data, MapFilter filter)
    {
        var mode = data.Mode;
        var places = data.Nodes.Where(n => n.Access != MapAccess.Tool).ToArray();
        if (mode == MapMode.Local && (places.Length == 0 ||
            places.Any(n => n.Column is null or < 0 || n.Row is null or < 0) ||
            places.Select(n => (n.Column, n.Row)).Distinct().Count() != places.Length ||
            places.Select(n => n.Id).Distinct().Count() != places.Length ||
            places.Count(n => n.Access == MapAccess.Current) != 1))
            mode = MapMode.List;
        string query = filter.Query?.Trim() ?? "";
        var shown = places.Where(n =>
                (!filter.FavoritesOnly || IsFavorite(n)) &&
                (!filter.PeopleOnly || n.People is { Length: > 0 }) &&
                (n.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    n.People?.Any(p => p.Contains(query, StringComparison.OrdinalIgnoreCase)) == true))
            .OrderByDescending(IsFavorite).ToArray();
        var current = shown.FirstOrDefault(n => n.Access == MapAccess.Current);
        MapConnection[] connections = mode != MapMode.Local || current == null ? [] :
            shown.Where(n => n.Direct)
                .Select(n => new MapConnection(current.Id, n.Id)).ToArray();
        return new(mode, shown, connections);
    }

    // Only use status rows already exposed by the native map tooltip. Neither
    // the current target nor a person's last known position can fill a gap.
    public static string[] Badges(string name, string title)
    {
        var lines = title.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2 || !lines[0].StartsWith(name, StringComparison.Ordinal) ||
            lines[0].Length > name.Length && !char.IsWhiteSpace(lines[0][name.Length])) return [];
        var people = new List<string>();
        foreach (string line in lines.Skip(1))
        {
            int split = line.LastIndexOfAny([' ', '\t', '　']);
            if (split < 1 || line[(split + 1)..] is not ("工作中" or "睡眠中" or "自由行动中" or "什么都没在做"))
                continue;
            string person = line[..split].Trim();
            if (person.Length is > 0 and <= 64 && !person.Any(char.IsControl)) people.Add(person);
        }
        return people.ToArray();
    }

    // Preserve the original unit. TSP is a cost and cannot be interpreted as minutes.
    public static (string Name, string? Cost) TravelCaption(string caption)
    {
        int split = caption.LastIndexOf("单程", StringComparison.Ordinal);
        if (split < 1) return (caption, null);
        string name = caption[..split].Trim();
        var tail = caption.AsSpan(split + 2).Trim();
        int end = 0;
        while (end < tail.Length && char.IsAsciiDigit(tail[end])) end++;
        string unit = tail[end..].Trim().ToString();
        if (name.Length == 0 || end == 0 || unit is not ("分" or "分钟" or "TSP")) return (caption, null);
        return (name, tail[..end].ToString() + " " + unit);
    }
}
