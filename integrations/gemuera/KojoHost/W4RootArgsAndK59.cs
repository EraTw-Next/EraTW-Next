using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// One selected, verified W1 sender arm, not an alternate public Start(route) API.
internal sealed class W4RootArgsAndK59
{
    internal const string Sender = "ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB";
    internal const string SenderSha = "a6c1adb407d491797540f31e75492b0e9ef141d61715c1e6087ffde3a18d59c5";
    // Install from the host's independently source-verified W4C receipt, never from route data alone.
    internal readonly record struct Arm(NodeRef Root, uint Line, ulong Start, ulong Stop);
    private readonly object owner;
    private readonly ulong epoch;
    private readonly RouteDispatch.Call call;
    private readonly Arm arm;
    private Value[]? values;

    private W4RootArgsAndK59(object owner, ulong epoch, RouteDispatch.Call call, Arm arm, Value[] values)
        => (this.owner, this.epoch, this.call, this.arm, this.values) = (owner, epoch, call, arm, values);

    // Call only on the live sender's *selected* arm; the readers are its ARG and ARGS banks.
    internal static W4RootArgsAndK59? FromSender(object owner, ulong epoch, RouteDispatch.Call selected,
        IReadOnlyDictionary<PackageKey, Arm> admitted,
        (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop) site,
        Func<int, long> readArg, Func<int, string> readArgs)
    {
        if (owner is null || selected.IsService || selected.Entry == default ||
            !admitted.TryGetValue(selected.Key, out var arm) || arm.Root != selected.Entry ||
            arm.Line is not (106 or 194 or 196) || arm.Start >= arm.Stop ||
            site != (Sender, SenderSha, arm.Line, arm.Line, 1u, arm.Start, arm.Stop)) return null;
        Value[] inputs;
        if (arm.Line == 194)
        {
            string text = readArgs(2);
            if (text is null) return null;
            try { StrictUtf8.GetByteCount(text); }
            catch (EncoderFallbackException) { return null; }
            inputs = [Value.String(text), Value.I64(readArg(3)), Value.I64(readArg(4))];
        }
        else inputs = [Value.I64(readArg(3)), Value.I64(readArg(4))];
        return new(owner, epoch, selected, arm, inputs);
    }

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Ordinary roots keep their original empty initial frame. A frame-backed root can NEVER use
    // the ordinary Start path, even when the dispatcher has already published its package key.
    internal static Value[] ForStart(IReadOnlyDictionary<PackageKey, Arm> admitted, W4RootArgsAndK59? ticket,
        object owner, ulong senderEpoch, RouteDispatch.Call root, uint depth, Node node, Signature signature)
    {
        if (!admitted.TryGetValue(root.Key, out var arm))
        {
            if (ticket != null) throw new CoreException("CAPABILITY_DENIED");
            foreach (var other in admitted.Values)
                if (other.Root == root.Entry) throw new CoreException("CAPABILITY_DENIED");
            return [];
        }
        if (ticket == null || node is not Call shim || arm.Root != root.Entry || arm != ticket.arm)
            throw new CoreException("CAPABILITY_DENIED");
        return ticket.Take(owner, senderEpoch, root, depth, shim, signature);
    }

    // On the sender-only Start path, *after* IsRoot and graph verification, before Frame.Create.
    // Never offer this ticket to Continue/Resume or a nested CALL. Fail closed, never seed zeros.
    private Value[] Take(object session, ulong senderEpoch, RouteDispatch.Call root, uint depth,
        Call shim, Signature signature)
    {
        var v = Interlocked.Exchange(ref values, null);
        if (v is null || !ReferenceEquals(session, owner) || senderEpoch != epoch || root != call || depth != 0 ||
            shim.Entry is not { Flags: 1 } e || e.SignatureId != signature.Id ||
            !signature.Parameters.IsEmpty || signature.Result > 1 || e.LocalTypes.Length != v.Length + signature.Result ||
            (signature.Result == 1 && e.LocalTypes[^1] != 1) || root.Entry.Node != 1 ||
            shim.Destination != (signature.Result == 1 ? v.Length + 1 : 0) ||
            shim.Next != new NodeRef(root.Entry.Block, 2) || shim.Args.Length < v.Length)
            throw new CoreException("CAPABILITY_DENIED");
        for (int i = 0; i < v.Length; ++i)
            if (e.LocalTypes[i] != v[i].Kind || shim.Args[i] is not Local l || l.Slot != i + 1)
                throw new CoreException("CAPABILITY_DENIED");
        for (int i = v.Length; i < shim.Args.Length; ++i)
            if (shim.Args[i] is not Literal) throw new CoreException("CAPABILITY_DENIED");
        return v;
    }

    // K59 already has a byte-exact classifier. Insert W4AbcdFacade.DailyButton(source, fallback)
    // directly after ButtonInputAt's WaitSource, before its seven event pins; keep WaitKey validation.
}
