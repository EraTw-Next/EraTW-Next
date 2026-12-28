#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal sealed record ReadingActor(string Id, string Name, bool Target, long? Affection, bool Selectable)
{
    public string Caption => Name + (Target ? "  ·  当前目标" : "") +
        (Affection is long amount ? $"  ·  好感 {amount}" : "");

    public string Hint => Target ? "查看人物手记，当前已是互动目标" :
        Selectable ? "打开人物手记，可在手记中确认切换目标" : "仅查看人物手记，当前没有唯一可用的切换选项";
}

internal sealed record ReadingContext(string Clock, ReadingActor[] People, bool Timed = false)
{
    public const int Header = 38, Row = 38;

    public static string Moment(long? day, long? time)
    {
        string date = day >= 0 ? $"第 {day} 日" : "";
        if (time is not >= 0) return date;
        long minutes = time.Value % 1440;
        string period = minutes is >= 360 and < 1140 ? "昼" : "夜";
        return (date.Length > 0 ? date + "   " : "") + $"{period}  {minutes / 60:00}:{minutes % 60:00}";
    }

    public int HeightFor(float width, float height)
    {
        if (width < 224 || height < Header || Clock.Length == 0 && People.Length == 0) return 0;
        int rows = Math.Min(Math.Min(3, People.Length), (int)((height - Header) / Row));
        if (rows == 0 && Clock.Length == 0) return 0;
        return Header + Row * rows;
    }
}
