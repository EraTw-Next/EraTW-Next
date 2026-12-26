#nullable enable
using System;
using System.Text;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// A selected, zero-depth host call. Never expose a route + Value[] overload
// to the frontend. The current sender owns the bank reads and the callee.
internal sealed class W4Sender
{
    private static readonly UTF8Encoding Strict = new(false, true);
    private readonly KojoSession owner;
    private readonly ulong epoch, start, stop;
    private readonly NodeRef child;
    private readonly SenderSite site;
    private Value[]? snapshot;
    internal RouteDispatch.Call Route { get; }

    private W4Sender(KojoSession session, ulong epoch, RouteDispatch.Call selected, NodeRef child, SenderSite site,
        ulong start, ulong stop, Value[] values) =>
        (owner, this.epoch, Route, this.child, this.site, this.start, this.stop, snapshot) =
            (session, epoch, selected, child, site, start, stop, values);

    internal static W4Sender? FromSender(KojoSession owner, ulong epoch, RouteDispatch.Call selected, NodeRef child,
        SenderSite arm, (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop) source,
        Func<int, long> arg, Func<int, string> args)
    {
        if (selected.IsService || selected.Entry == default || child == default || arm.Line is not (106 or 194 or 196) ||
            source.Path != SenderSite.Sender || source.Digest != SenderSite.Digest || source.Occurrence != 1 ||
            source.First != arm.Line || source.Last != arm.Line || source.Start >= source.Stop) return null;
        Value[] inputs;
        if (arm.Line == 194)
        {
            string text = args(2);
            if (text == null) return null;
            try { Strict.GetByteCount(text); }
            catch (EncoderFallbackException) { return null; }
            inputs = [Value.String(text), Value.I64(arg(3)), Value.I64(arg(4))];
        }
        else inputs = [Value.I64(arg(3)), Value.I64(arg(4))];
        return new(owner, epoch, selected, child, arm, source.Start, source.Stop, inputs);
    }

    internal bool Current(KojoSession session, ulong generation) =>
        snapshot != null && ReferenceEquals(owner, session) && epoch == generation;

    internal Value[]? Take(KojoSession session, ulong generation, in SenderRoot root)
    {
        var values = Interlocked.Exchange(ref snapshot, null);
        if (values == null || !ReferenceEquals(owner, session) || epoch != generation ||
            root.Entry != Route.Entry || root.Key != Route.Key || root.Child != child || root.Site != site ||
            root.Start != start || root.Stop != stop) return null;
        var types = root.Site.Types;
        if (values.Length != types.Length) return null;
        for (int i = 0; i < values.Length; i++)
            if (values[i].Kind != types[i]) return null;
        return values;
    }
}

public sealed partial class PackageSession
{
    static partial void MatchDailyButton((string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source, long fallback, ref bool accepted) =>
        accepted = W4AbcdFacade.DailyButton(source, fallback);
}

internal static class W4AbcdFacade
{
    internal static bool DailyButton((string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source, long fallback) =>
        source.Path == "ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB" &&
        source.Digest == "fb5ceca827c09abd9de0e74e42869a7426805bc5b07d7e3bd7fe2a16f77c314e" &&
        source.Occurrence == 1 && source.First == source.Last && fallback == 0 &&
        (source.First, source.Start, source.Stop) is (72, 3926, 3941) or (458, 26123, 26138) or (824, 52266, 52281);

    // An option identity can arrive from a rendered button, or a number can
    // arrive from the keyboard. Neither may select an unoffered business value.
    internal static uint? ButtonOption(PendingWait wait, string text)
    {
        if (wait is not { Kind: 2, Timing: 0, DefaultValue.Kind: 1, NoFocus: false, Options.IsDefaultOrEmpty: false })
            return null;
        return W4DPackAdapter.ButtonId(text, wait.DefaultValue.Scalar, id =>
        {
            foreach (var option in wait.Options)
                if (option.Id == id && option.Value == Value.I64(id - W4DPackAdapter.FirstId)) return true;
            return false;
        });
    }
}
