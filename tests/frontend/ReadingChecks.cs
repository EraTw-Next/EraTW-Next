using EraTW.Next.GEmuera;
using static Program;

internal static class ReadingChecks
{
    public static void Run()
    {
        var feed = new ReadingFeed();
        var doc = ReadingPage.From([new(11, "昨日"), new(12, "灯影\n月光"), new(13, "かな　ABC")], true);
        Check(doc.Text == "〔这里只显示最近 3 条〕\n昨日\n灯影\n月光\nかな　ABC" &&
            doc.SearchText == "昨日\n灯影\n月光\nかな　ABC", "raw text or truncation warning");
        Check(doc.Keys[3] == new ParagraphKey(12, 1), "multi-line entry");
        feed.MoveTo(doc.Keys[3], 7.25);
        feed.Appended(100);
        var next = ReadingPage.From([new(12, "灯影\n月光"), new(13, "かな　ABC"), new(14, "新")], true);
        Check(feed.Unread == 100 && !feed.Following &&
            feed.Resolve(next) == (2, 7.25), "reading position jumped");
        Check(feed.Resolve(ReadingPage.From([new(15, "替换")], false)) == (0, 0d), "trimmed anchor");
        feed.Follow();
        feed.Appended(12);
        Check(feed.Following && feed.Unread == 0, "manual return");
        Check(ReadingScale.Step(18, 1) == 20 && ReadingScale.Step(36, 1) == 36 &&
            ReadingScale.Step(16, -1) == 16 && ReadingScale.Step(23, -1) == 22, "scale bounds");
    }
}
