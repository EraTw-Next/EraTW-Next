using EraTW.Next.GEmuera;
using static Program;

internal static class BacklogChecks
{
    public static void Run()
    {
        IBacklogViewService view = new BacklogViewService();
        var copied = new List<string>();
        const string exact = "  [b]灯下 FRONTEND_MARKER ✨[/b]  ";
        string[] paragraphs = ["开头\r\n" + exact + "\r结尾", "frontend_marker FRONTEND_MARKER", exact + "\n"];
        bool Find(string query) => view.SearchAsync(query, _ => paragraphs).GetAwaiter().GetResult();

        Check(Find("FRONTEND_MARKER") && view.Count == 3 && view.Position == 1 &&
            view.Current == exact, "match once per logical line, including repeated rows");
        view.Move(-1);
        Check(view.Position == 3 && view.Current == exact && copied.Count == 0, "previous wraps to duplicate");
        Check(view.Copy(copied.Add) && copied.SequenceEqual([exact]), "copy exactly one unformatted line");
        view.Move(1);
        view.Move(1);
        Check(view.Position == 2 && view.Current == paragraphs[1], "next follows presentation order");
        Check(Find("灯下") && view.Count == 2 && Find("[B]") && view.Count == 2, "literal Unicode search");
        Check(Find("absent") && view.Count == 0 && view.Current == null && !view.Copy(copied.Add),
            "zero matches must clear selection");
        view.Move(1);
        Check(Find(" ") && view.Count == 0 && view.Position == 0 && copied.Count == 1, "empty search");
        Check(view.SearchAsync("word", _ => []).GetAwaiter().GetResult() && view.Count == 0, "empty history");

        foreach (bool close in new[] { false, true })
        {
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var old = view.SearchAsync("old", _ =>
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(5));
                return ["old text"];
            });
            try
            {
                Check(entered.Wait(TimeSpan.FromSeconds(5)), "old search did not start");
                Check(!view.Copy(copied.Add), "cannot copy a pending result");
                if (close) view.Clear();
                else Check(Find("灯下"), "replacement query");
            }
            finally { release.Set(); }
            Check(!old.GetAwaiter().GetResult() && view.Count == (close ? 0 : 2) &&
                view.Current == (close ? null : exact) && copied.Count == 1, "late result crossed query or close");
        }
    }
}
