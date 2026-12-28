using System;
using EraTW.Next.GEmuera;

internal static class ReadingContextChecks
{
    public static void Run()
    {
        if (ReadingContext.Moment(null, null) != "" || ReadingContext.Moment(-1, -1) != "" ||
            ReadingContext.Moment(3, 360) != "第 3 日   昼  06:00" ||
            ReadingContext.Moment(null, 1139) != "昼  18:59" ||
            ReadingContext.Moment(null, 1140) != "夜  19:00" ||
            ReadingContext.Moment(null, 1505) != "夜  01:05")
            throw new InvalidOperationException("Use the observed day and clock; never fill missing data.");
        var people = new[] { new ReadingActor("a", "甲", true, 0, false), new ReadingActor("b", "乙", false, null, true) };
        var context = new ReadingContext("昼  06:00", people);
        if (context.HeightFor(200, 500) != 0 || context.HeightFor(320, 20) != 0 ||
            context.HeightFor(320, 400) <= context.HeightFor(320, 50) ||
            new ReadingContext("", []).HeightFor(320, 400) != 0)
            throw new InvalidOperationException("Hide empty or undersized cards.");
        if (!people[0].Caption.Contains("好感 0") || people[1].Caption.Contains("好感") ||
            !people[0].Caption.Contains("当前目标") || people[1].Caption.Contains("当前目标"))
            throw new InvalidOperationException("Unknown affection, zero and target are different states.");
    }
}
