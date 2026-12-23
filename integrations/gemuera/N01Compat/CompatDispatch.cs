#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// Only the native scheduler installs these already resolved endpoints. No script text,
// reflection or operation name crosses this boundary. Mode 5 is never an atomic call.
internal sealed class CompatDispatch
{
    // Fixed D1 operation ordinals (6f8104ec…); no package-defined endpoints.
    internal static ushort Operation(string name) => name switch
    {
        "current-redraw" => 36, "get-millisecond" => 89, "stop-sound" => 179, _ => 0
    };

    internal static int ReadArity(string name) =>
        name is "ABL" or "BASE" or "CFLAG" or "CSTR" or "EQUIP" or "EXP" or "MARK" or "MAXBASE" or "PALAM" or "NOWEX" or "TALENT" or "TCVAR" or "TEQUIP" ? 2 : 1;

    internal static bool Authorize(Binding b, string name, Signature sig)
    {
        if (b is not { Scope: 1, Owner: 0, Limit: 0 } || sig.Id != b.SignatureId || sig.Role != 8) return false;
        if (b is { Mode: 5, Permission: 4 })
            return Operation(name) != 0 && sig.Parameters.IsEmpty && sig.Result == 0;
        if (b is { Mode: 3, Permission: 2 })
            return name == "kojo.com-result" && sig.Parameters is [1] && sig.Result == 0;
        if (b.Permission == 4 && sig.Parameters.IsEmpty && sig.Result == 0)
            return (b.Mode, name) is (4, "host.clear_memory" or "host.stop_bgm") or (6, "style.default");
        if (b is { Mode: 4, Permission: 4 })
            return name switch {
                "host.firsttime" or "host.once" => sig.Parameters is [2, 1, 1] && sig.Result == 1,
                "host.sound_volume" => sig.Parameters is [1] && sig.Result == 0,
                _ => false
            };
        if (b is { Mode: 7, Permission: 4 })
            return name == "host.random" && sig.Parameters is [1] && sig.Result == 1;
        if (b is { Mode: 6, Permission: 4 })
            return name is "clear-lines" or "font-style" or "foreground" && sig.Parameters is [1] && sig.Result == 0;
        if (b is { Mode: 1, Permission: 4 })
            return name switch {
                "TOSTR" => sig.Parameters is [1] && sig.Result == 2,
                "GETBIT" => sig.Parameters is [1, 1] && sig.Result == 1,
                _ => false
            };
        if (b is not { Mode: 1, Permission: 1 }) return false;
        return name switch
        {
            "DAY" or "PALAMLV" or "SELECTCOM" or "TIME" or "ASSI" or "NO" or "PLAYER" or "FLAG" or "GLOBAL" or "MASTER" or "PREVCOM" or "RESULT" or "TARGET" or "TFLAG"
                => sig.Result == 1 && sig.Parameters is [1],
            "MAXBASE" or "EQUIP" or "EXP" or "MARK" or "PALAM" or "ABL" or "BASE" or "CFLAG" or "NOWEX" or "TALENT" or "TCVAR" or "TEQUIP"
                => sig.Result == 1 && sig.Parameters is [1, 1],
            "CALLNAME" or "MASTERNAME" or "NAME" or "NICKNAME" or "TSTR" => sig.Result == 2 && sig.Parameters is [1],
            "CSTR" => sig.Result == 2 && sig.Parameters is [1, 1],
            _ => false
        };
    }

    // Supplied only by the trusted mount, never from the package, its receipt
    // or the environment. A binding grant alone does not grant any call site.
    internal readonly record struct Permit(LegacySite Site, ushort Operation);
    // Trusted 4.981 source pins. These are single instruction endpoints, not
    // grants for the containing procedure. IDs are dense in the selected D1
    // subset; GrantDigest checks that exact order before any dispatch.
    internal static IEnumerable<Permit> NativeSites()
    {
        static Permit Pin(uint id, string name, string variant, string path, string digest,
                          uint line, ulong start, ulong stop) =>
            new(new(new("system", uint.MaxValue, "", "compat", name, variant),
                    id, 0, 1, path, digest, line, start, stop), Operation(name));
        yield return Pin(1, "current-redraw", "QOL_KOJO_SELECTION:20", "ERB/魔改内容/qol/qol_update.ERB",
            "1f42e2289abc9258ed11aba9babe016a5bffe0be9b8ebebbec60f2e6a225bacd", 20, 784, 797);
        for (uint id = 1; id <= 2; ++id)
            yield return Pin(id, "get-millisecond", "BATTLE_ATK:86", "ERB/BATTLE.ERB",
                "b167899aafca64cd823d6708d44263d3456f8ea3ec7f98a7187908cbe648fa2c", 86, 2439, 2453);
        for (uint id = 1; id <= 3; ++id)
            yield return Pin(id, "stop-sound", "EVENTLOAD:42", "ERB/SYSTEM.ERB",
                "406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825", 42, 920, 929);
    }

    internal static Func<Binding, string, LegacyItem, bool> Policy(IEnumerable<Permit> permits)
    {
        var sites = new Dictionary<LegacySite, ushort>();
        foreach (var permit in permits)
            if (!sites.TryAdd(permit.Site, permit.Operation)) throw new PackageException("PACK_CAPABILITY", "duplicate permit");
        return (b, name, item) => b is { Mode: 5, Scope: 1, Permission: 4, Owner: 0, Limit: 0 } &&
            item.Site.Binding == b.Id && sites.TryGetValue(item.Site, out var op) && op == item.Operation &&
            op != 0 && op == Operation(name) && item.Payload.Tag == 0;
    }

    // Reconstruct only descriptors already admitted by the trusted schema.
    internal static byte[] GrantDigest(PackageSession session)
    {
        using var data = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(data);
        int previous = 0;
        string lastName = "";
        uint next = 1;
        void Part(string text)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
            writer.Write(bytes.Length); writer.Write(bytes);
        }
        foreach (var b in session.Grants)
        {
            string name = session.Name(b);
            // The writer orders compatibility pins by D1 ordinal, then
            // reads, the fixed write, and effects by ordinal ASCII name.
            int rank = b.Mode switch { 5 => Operation(name), 1 => b.Permission == 1 ? 211 : 212, 3 => 213, _ => 214 };
            if (b.Id != next++ || rank == 0 || rank < previous ||
                (rank == previous && string.CompareOrdinal(lastName, name) >= 0))
                throw new PackageException("PACK_CAPABILITY", $"noncanonical grant={name}");
            previous = rank;
            lastName = name;
            Part(name);
            Part(b.Mode switch { 5 => "compat", 3 => "write", 1 => b.Permission == 1 ? "read" : "pure", _ => "effect" });
            Part(b.Mode switch {
                1 when name == "GETBIT" => "(I64,I64)->I64", 1 when name == "TOSTR" => "(I64)->Text",
                6 when name != "style.default" => "(I64)->Void",
                4 when name is "host.firsttime" or "host.once" => "(Text,I64,I64)->I64",
                4 when name == "host.sound_volume" => "(I64)->Void", 7 => "(I64)->I64",
                3 => "(I64)->Void", 1 when name is "CALLNAME" or "MASTERNAME" or "NAME" or "NICKNAME" or "TSTR" => "(I64)->Text",
                1 when name == "CSTR" => "(I64,I64)->Text",
                1 when ReadArity(name) == 2 => "(I64,I64)->I64", 1 => "(I64)->I64", _ => "()->Void"
            });
            writer.Write(b.Id); writer.Write(b.Mode); writer.Write(b.Scope); writer.Write(b.Permission);
        }
        return System.Security.Cryptography.SHA256.HashData(data.GetBuffer().AsSpan(0, (int)data.Length));
    }

    // Native single-instruction sites have no argument payload and always
    // complete synchronously. Keep these separate from ID-only ERB schedules.
    private readonly Dictionary<LegacySite, (PackageKey Key, ushort Op, Action Execute)> native = new();

    internal static CompatDispatch BindNative(PackageSession package, Func<Permit, Action> bind)
    {
        var dispatch = new CompatDispatch([]);
        foreach (var grant in package.Grants)
        {
            if (grant.Mode != 5) continue;
            ushort operation = Operation(package.Name(grant));
            bool found = false;
            foreach (var permit in NativeSites())
            {
                if (permit.Site.Binding != grant.Id || permit.Operation != operation) continue;
                var key = package.BindSite(permit.Site.Route);
                var execute = bind(permit) ?? throw new CoreException("CAPABILITY_DENIED");
                dispatch.native.Add(permit.Site, (key, operation, execute));
                found = true;
            }
            if (!found) throw new PackageException("PACK_CAPABILITY", $"binding={grant.Id}");
        }
        return dispatch;
    }

    internal KojoRoute NativeRoute(in LegacySite site)
    {
        if (!native.TryGetValue(site, out var target)) throw new CoreException("CAPABILITY_DENIED");
        var k = target.Key;
        return new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant);
    }

    internal void DispatchNative(KojoSession owner, PackageKey route, LegacyEntry body)
    {
        if (body.Items.Length != 1) throw new CoreException("CAPABILITY_DENIED");
        var item = body.Items[0];
        if (item.Site.Binding != body.Binding.Id || item.Payload.Tag != 0 ||
            !native.TryGetValue(item.Site, out var target) || target.Key != route || target.Op != item.Operation)
            throw new CoreException("CAPABILITY_DENIED");
        using var parent = owner.EnterCompat();
        target.Execute();
    }

    internal delegate void Schedule(ReadOnlySpan<Value> arguments, Continuation parent);
    private readonly Dictionary<uint, Schedule> targets = new();

    internal CompatDispatch(IEnumerable<KeyValuePair<Binding, Schedule>> allowed)
    {
        foreach (var (binding, target) in allowed)
            if (binding.Id == 0 || binding is not { Mode: 5, Scope: 1, Permission: 4, Owner: 0, Limit: 0 } ||
                target is null || !targets.TryAdd(binding.Id, target))
                throw new CoreException("CAPABILITY_DENIED");
    }

    // A successful dispatch transfers the lease to the old scheduler. Public ERB may
    // wait or callback before completing, even on another thread. Never pop on yield.
    internal void Dispatch(KojoSession owner, uint target, ReadOnlySpan<Value> arguments)
    {
        if (!targets.TryGetValue(target, out var schedule)) throw new CoreException("CAPABILITY_DENIED");
        RouteCounters.RecordParameterPreparation();
        var parent = owner.EnterCompat();
        try { schedule(arguments, parent); }
        catch { parent.Dispose(); throw; }
    }

    internal sealed class Continuation(KojoSession owner, WaitKey request, long nativeRequest) : IDisposable
    {
        private KojoSession? active = owner;
        internal WaitKey ParentRequest { get; } = request;
        internal long NativeParentRequest { get; } = nativeRequest;
        public void Dispose() => Interlocked.Exchange(ref active, null)?.LeaveCompat();
    }
}
