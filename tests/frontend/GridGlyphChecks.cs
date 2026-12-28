using EraTW.Next.GEmuera;
using static Program;

internal static class GridGlyphChecks
{
    public static void Run()
    {
        string[] singles = new string[char.MaxValue + 1];
        const string text = "A 𠮷B🙂Z";
        string[] expected = ["A", " ", "𠮷", "", "B", "🙂", "", "Z"];
        for (int i = 0; i < text.Length; ++i)
            Check(GridGlyphs.At(text, i, singles) == expected[i], $"grid cell {i} split a scalar");
        Check(GridGlyphs.At("\udc00", 0, singles) == "\ufffd" &&
            GridGlyphs.At("\ud800x", 0, singles) == "\ufffd" &&
            GridGlyphs.At("x\ud800", 1, singles) == "\ufffd", "malformed glyph was submitted to Godot");
        Check(GridGlyphs.At("𠀀", 0, singles) == "𠀀" && GridGlyphs.At("𠄀", 0, singles) == "𠄀" &&
            GridGlyphs.At("𠀀", 0, singles) == "𠀀", "glyph cache collision");
        foreach (int i in Enumerable.Range(0, text.Length)) _ = GridGlyphs.At(text, i, singles);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int j = 0; j < 1000; j++)
        for (int i = 0; i < text.Length; ++i)
            Check(GridGlyphs.At(text, i, singles) == expected[i], "repaint");
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "steady grid repaint allocated");
    }
}
