namespace EraTW.Next.GEmuera;

// Extend PackageSession.ButtonInputAt after WaitSource and before its existing seven event pins.
// This recognizes provenance only: the normal foreground generation/WaitKey still owns acceptance.
internal static class W4AbcdFacade
{
    internal static bool DailyButton((string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source, long fallback) =>
        source.Path == "ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB" &&
        source.Digest == "fb5ceca827c09abd9de0e74e42869a7426805bc5b07d7e3bd7fe2a16f77c314e" &&
        source.Occurrence == 1 && source.First == source.Last && fallback == 0 &&
        (source.First, source.Start, source.Stop) is (72, 3926, 3941) or (458, 26123, 26138) or (824, 52266, 52281);
}
