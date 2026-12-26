#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace EraTW.Next.GEmuera;

internal readonly record struct ReadingLine(long Sequence, string Text);
internal readonly record struct ParagraphKey(long Sequence, int Part);

/// <summary>One bounded presentation, with a stable identity for each logical paragraph.</summary>
internal sealed record ReadingPage(string Text, ParagraphKey[] Keys)
{
    internal string SearchText => Keys is [{ Sequence: -1 }, ..] ? Text[(Text.IndexOf('\n') + 1)..] : Text;

    internal static ReadingPage From(IReadOnlyList<ReadingLine> lines, bool truncated)
    {
        var text = new StringBuilder();
        var keys = new List<ParagraphKey>(lines.Count + 1);
        if (truncated)
        {
            text.Append("〔这里只显示最近 ").Append(lines.Count).Append(" 条〕\n");
            keys.Add(new(-1, 0));
        }
        for (int i = 0; i < lines.Count; i++)
        {
            if (i != 0) text.Append('\n');
            var line = lines[i];
            int part = 0;
            keys.Add(new(line.Sequence, part));
            foreach (var ch in line.Text)
                if (ch == '\n') keys.Add(new(line.Sequence, ++part));
            text.Append(line.Text);
        }
        return new(text.ToString(), keys.ToArray());
    }
}

internal sealed class ReadingFeed
{
    private ParagraphKey? _anchor;
    private double _offset;
    public int Unread { get; private set; }
    public bool Following => !_anchor.HasValue;

    public void Appended(int count)
    {
        if (!Following) Unread = (int)Math.Min(int.MaxValue, (long)Unread + count);
    }

    public void MoveTo(ParagraphKey key, double offset) => (_anchor, _offset) = (key, offset);
    public void Follow() { _anchor = null; Unread = 0; }

    public (int Paragraph, double Offset) Resolve(ReadingPage page)
    {
        int index = _anchor is { } key ? Array.IndexOf(page.Keys, key) : -1;
        return index < 0 ? (0, 0) : (index, _offset);
    }
}

internal static class ReadingScale
{
    internal static readonly int[] Sizes = [16, 18, 20, 22, 23, 24, 26, 28, 30, 32, 34, 36];
    internal static int Step(int value, int direction)
    {
        int index = Array.BinarySearch(Sizes, value);
        index = index < 0 ? ~index + (direction > 0 ? 0 : -1) : index + Math.Sign(direction);
        return Sizes[Math.Clamp(index, 0, Sizes.Length - 1)];
    }
}
