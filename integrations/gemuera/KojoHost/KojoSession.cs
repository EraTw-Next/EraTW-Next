#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

internal interface IPinnedEffect : IAtomicHost
{
    bool Allows(DataRef source);
}

// SYSTEM_TITLE checks 0..19 in order, then 99 only if there was no hit.
// Validate the physical CHKDATA and its live operand before touching a slot.
internal static class TitleStartSite
{
    internal static int NextSlot(int expected, long actual, (string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source)
    {
        if (actual != expected || source.Path != TitleLoadSite.Pin.Path || source.Digest != TitleLoadSite.Pin.Digest ||
            source.Occurrence != 1 || source.First != source.Last)
            throw new CoreException("CAPABILITY_DENIED");
        return (expected, source.First, source.Start, source.Stop) switch
        {
            (>= 0 and < 20, 98, 3296, 3319) => expected == 19 ? 99 : expected + 1,
            (99, 103, 3378, 3392) => -1,
            _ => throw new CoreException("CAPABILITY_DENIED")
        };
    }
}

internal interface IArtEffect : IAtomicHost
{
    ServiceResult Present(PackageKey route, DataRef source, object activation, ReadOnlySpan<Value> args);
    void Clear();
}

internal interface IHtmlTags
{
    string[]? SplitTags(string source);
}

internal interface IQolCharacterFields
{
    ServiceResult ReadField(QolField field, bool check);
}

internal interface ITargetRoster
{
    bool TargetReady { get; }
    bool ClearTarget();
    bool ReorderTarget(IReadOnlyList<KeyValuePair<long, int>> order);
}

internal readonly record struct QolField(string Bank, long Actor, long Column)
{
    internal static bool Parse(string? text, out QolField field)
    {
        field = default;
        if (text == null) return false;
        var parts = text.Split(':', 4);
        if (parts is not ["BASE" or "ABL" or "MARK" or "TALENT" or "CFLAG", var actor, var column]
            || !Index(actor, out long a) || !Index(column, out long c)) return false;
        field = new(parts[0], a, c);
        return true;
    }

    private static bool Index(string text, out long value)
    {
        value = 0;
        var digits = text.AsSpan(text.StartsWith('-') ? 1 : 0);
        return !digits.IsEmpty && !digits.ContainsAnyExceptInRange('0', '9') &&
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}

internal static class QolPermutation
{
    // Mirror E's integer BuildSortedIndices and ApplySortedIndices. List.Sort
    // intentionally has no index tie-breaker. Only the linked REF is permuted.
    internal static ServiceResult Apply(Value[] target, Value[] keys, Value[] names, long order, long count)
        => Permute(target, null, keys, names, order, count);

    internal static ServiceResult ApplyTarget(ITargetRoster target, Value[] keys, Value[] names, long order, long count)
        => Permute(null, target, keys, names, order, count);

    private static ServiceResult Permute(Value[]? target, ITargetRoster? live, Value[] keys, Value[] names, long order, long count)
    {
        if (target == keys || target == names || keys == names || target == null && live is not { TargetReady: true } ||
            target?.Length is 0 or > 1000 || keys.Length is 0 or > 1000 || names.Length is 0 or > 1000)
            return new(1, default, "CAPABILITY_DENIED");
        if (count == 0) return new(0, Value.I64(0), "OK");
        if (count is < -1 or > int.MaxValue) return new(2, default, "HOST_FAULT");
        if (names[0] is not { Kind: 2, Text: "CHARA_LIST" } ||
            names.Length > 1 && (names[1].Kind is not (0 or 2) || !string.IsNullOrWhiteSpace(names[1].Text)))
            return new(1, default, "CAPABILITY_DENIED");
        int length = count == -1 ? keys.Length : Math.Min(keys.Length, (int)count);
        var indices = new List<KeyValuePair<long, int>>(length);
        for (int i = 0; i < length; ++i)
        {
            if (keys[i].Kind is not (0 or 1)) return new(1, default, "CAPABILITY_DENIED");
            if (count == -1 && keys[i].Scalar == 0) break;
            indices.Add(new(keys[i].Scalar, i));
        }
        if (indices.Count > (target?.Length ?? 300)) return new(0, Value.I64(0), "OK");
        indices.Sort(order != 0 ? static (a, b) => a.Key.CompareTo(b.Key) : static (a, b) => b.Key.CompareTo(a.Key));
        if (target == null) return live!.ReorderTarget(indices)
            ? new(0, Value.I64(1), "OK") : new(1, default, "CAPABILITY_DENIED");
        var prefix = target[..indices.Count];
        for (int i = 0; i < prefix.Length; ++i)
            if (prefix[i].Kind is not (0 or 1)) return new(1, default, "CAPABILITY_DENIED");
        for (int i = 0; i < prefix.Length; ++i) target[i] = prefix[indices[i].Value];
        return new(0, Value.I64(1), "OK");
    }
}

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

// The host supplies resolved, typed endpoints, not a lookup by script/builtin name.
// A scheduler wait is outside IAtomicHost: it owns input presentation until Resume.
internal sealed class KojoSession : IAtomicHostWithOrigins, ICorePorts, ICoreDispatch
{
    private const string Violation = "BRIDGE_ATOMIC_VIOLATION";
    private readonly object gate = new();
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private CoreProgram program;
    private readonly IArtEffect? art;
    private readonly Dictionary<uint, string> system = new();
    private readonly List<uint> dispatch = new();
    private bool graphReady = true;
    private PackageKey? activeRoute;
    internal PackageSession? StagePackage() => routes.Package?.Stage();
    private readonly ulong session;
    private readonly RouteDispatch routes;
    private readonly CompatDispatch compat;
    private readonly ICorePorts ports;
    private readonly Dictionary<uint, (IAtomicHost Endpoint, bool CrossesBridge)> services = new();
    private readonly Func<long> nativeRequest;
    private Execution execution;
    private ulong epoch = 1, lastInvocation, completed;
    private uint parents, executionParents, atomicDepth, bridgeDepth;
    private bool running, violated;
    private ServiceResult lastResult;
    private uint lastCapability;

    internal KojoSession(ulong session, CoreProgram program, RouteDispatch routes, CompatDispatch compat,
        ICorePorts ports, IEnumerable<KeyValuePair<Binding, IAtomicHost>> approved, Func<long> nativeRequest)
    {
        this.session = session;
        this.program = program;
        this.routes = routes;
        activeRoute = routes.Package?.Title;
        this.compat = compat;
        this.ports = ports;
        this.nativeRequest = nativeRequest;
        foreach (var (binding, endpoint) in approved)
        {
            // Mode 1 covers both Read (bit 0) and Pure (bit 2); the verifier
            // enforces the specific operation against the trusted descriptor.
            int permission = binding.Mode switch { 1 => 5, 2 or 3 => 2, 4 or 6 or 7 => 4, _ => 0 };
            if (binding.Id == 0 || (binding.Permission & permission) == 0 || endpoint is null ||
                routes.Package is { } package && (binding.Id > package.Grants.Count ||
                    package.Grants[(int)binding.Id - 1] != binding) ||
                !services.TryAdd(binding.Id, (endpoint, binding.Mode is 2 or 3 or 4)))
                throw new CoreException("CAPABILITY_DENIED");
            if (endpoint is IArtEffect display) art = display;
        }
        execution = new(program, this, this, epoch);
        if (routes.Package is { } mounted)
            foreach (var grant in mounted.Grants)
            {
                string name = mounted.Name(grant);
                if (name.StartsWith("system.", StringComparison.Ordinal))
                {
                    if (routes.Gate == null || services.ContainsKey(grant.Id)) throw new CoreException("CAPABILITY_DENIED");
                    system.Add(grant.Id, name);
                }
                if (grant.Mode == 5 && PackageSession.IsDispatch(name)) dispatch.Add(grant.Id);
                if ((name.StartsWith("frame.", StringComparison.Ordinal) || name.StartsWith("wide.", StringComparison.Ordinal)) &&
                    !services.TryAdd(grant.Id, (new FrameEndpoint(this, grant, name), false)))
                    throw new CoreException("CAPABILITY_DENIED");
            }
    }

    // A physical entry includes the record number (several functions may share a page).
    // Neither a page eviction nor a recursive call resets static storage. A dynamic
    // bank is reachable only through the opaque activation of its executing frame.
    private readonly Dictionary<NodeRef, Dictionary<long, Value[]>> statics = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<long, Value[]>> dynamics = new();

    // A shared REF carries the audited endpoints, never a cached engine array.
    // The activation owns the alias. Position zero is the original lender.
    private sealed record SharedLoan(long Number, long Position, int Size, uint Read, uint Write);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, SharedLoan> sharedLoans = new();

    private sealed class FrameEndpoint(KojoSession session, Binding grant, string name) : IAtomicHostWithOrigins
    {
        private readonly string action = name.Split('.')[3];
        private readonly byte kind = name.Split('.')[2] == "s" ? (byte)2 : (byte)1;

        private bool CurrentSystemGraph() =>
            session.parents == 0 && session.nativeParent == null && !session.execution.HasDispatch &&
            session.activeRoute is { } root && session.routes.Package is { } package &&
            package.SystemGraph(session.program, root);

        private bool CurrentSystemFrame(uint capability) =>
            CurrentSystemGraph() && session.routes.Package!.CanEnterSystem(capability);

        private ITargetRoster? Target(SharedLoan loan) =>
            loan.Size == 300 && CurrentSystemGraph() &&
            session.services[loan.Write].Endpoint is ITargetRoster { TargetReady: true } roster ? roster : null;

        private Value[]? Bank(NodeRef entry, object activation, long number, long mode) =>
            mode == 2 && session.dynamics.TryGetValue(activation, out var local) ? local.GetValueOrDefault(number) :
            mode == 3 && session.statics.TryGetValue(entry, out var saved) ? saved.GetValueOrDefault(number) : null;

        public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId) =>
            InvokeWithOrigins(capability, args, invocationId, default);

        public ServiceResult InvokeWithOrigins(uint capability, ReadOnlySpan<Value> args, ulong invocationId,
            ArgumentOrigins origins)
        {
            ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
            if (grant.Id != capability || session.Depth == 0 || args.Length < 3 ||
                args[0] is not { Kind: 1, Scalar: >= 1 and <= 512 } || args[1] is not { Kind: 1, Scalar: >= 1 } ||
                args[1].Scalar > grant.Limit)
                return denied;
            long id = args[0].Scalar;
            int size = (int)args[1].Scalar;
            if (id <= 2 && (grant.Mode != 3 || id != kind)) return denied;
            if ((size > 1000) != (grant.Limit == 2048)) return denied;
            if (size > 1000 && ((id, size) is not ((10, 1200) or (19, 1500)) || kind != 1 || grant.Mode != 2 ||
                session.parents != 0 || session.nativeParent != null ||
                session.execution.HasDispatch || session.activeRoute is not { } root || session.routes.Package is not { } mounted ||
                !mounted.SystemGraph(session.program, root) || !mounted.WideEntry(session.execution.FrameOwner(capability).Entry)))
                return denied;
            long index = args[2].Scalar;
            if (action == "qolsort")
            {
                if (grant is not { Mode: 2, Permission: 2, Limit: 1000 } || kind != 1 || id <= 2 ||
                    args.Length != 11 || index != 0 || !CurrentSystemFrame(capability)) return denied;
                var owner = session.execution.FrameOwner(capability);
                var lender = session.execution.BorrowOwner(capability, id);
                var list = Bank(owner.Entry, owner.Activation, id, 2);
                ITargetRoster? live = null;
                if (session.sharedLoans.TryGetValue(owner.Activation, out var bound) && bound.Number == id)
                {
                    if (list != null || size != 300 || bound.Position != 2 || lender.Mode != 2 || lender.Number != 512 ||
                        !session.sharedLoans.TryGetValue(lender.Activation, out var actual) ||
                        actual != (bound with { Number = 512, Position = 0 }) ||
                        (live = Target(bound)) == null) return denied;
                }
                else if (list == null || list.Length != size ||
                         list != Bank(lender.Entry, lender.Activation, lender.Number, lender.Mode)) return denied;
                // E returns before it even enumerates the links for length zero.
                if (args[10].Scalar == 0) return new(0, Value.I64(0), "OK");
                if (args[10].Scalar is < -1 or > int.MaxValue) return new(2, default, "HOST_FAULT");
                var keys = Bank(owner.Entry, owner.Activation, args[3].Scalar, args[5].Scalar);
                var links = Bank(owner.Entry, owner.Activation, args[6].Scalar, args[8].Scalar);
                if (links == null || links.Length != args[7].Scalar || args[4].Scalar is < 1 or > 1000)
                    return denied;
                // Private vectors in this host are lazy. When no character
                // supplied a value, materialize the declared bank as GET does.
                if (keys == null)
                {
                    var storage = args[5].Scalar == 2 ? session.dynamics.GetOrCreateValue(owner.Activation) :
                        session.statics.TryGetValue(owner.Entry, out var persistent) ? persistent :
                        session.statics[owner.Entry] = new();
                    storage.Add(args[3].Scalar, keys = new Value[args[4].Scalar]);
                }
                if (keys.Length != args[4].Scalar) return denied;
                return live != null ? QolPermutation.ApplyTarget(live, keys, links, args[9].Scalar, args[10].Scalar)
                                    : QolPermutation.Apply(list!, keys, links, args[9].Scalar, args[10].Scalar);
            }
            int bits = size > 1000 ? 12 : 10; // inclusive upper endpoint can be 2048
            long mask = (1L << bits) - 1;
            if (action == "offset")
            {
                if (args is not [_, _, { Kind: 1 }, { Kind: 1 }, { Kind: 1 }] || index <= 0 || size % index != 0)
                    return denied;
                long row = args[3].Scalar, col = args[4].Scalar;
                if (row < 0 || row >= size / index || col < 0 || col >= index) return new(2, default, "HOST_FAULT");
                return new(0, Value.I64(row * index + col), "OK");
            }
            // Endpoints include size; the head itself must denote a real cell.
            // Carry both endpoints and exact flag in a value, never
            // in mutable session scratch: evaluating the needle can re-enter.
            if (action == "range")
            {
                if (args is not [_, _, { Kind: 1 }, { Kind: 1 }, { Kind: 1 }, { Kind: 1 }] ||
                    index < 0 || index > size || args[3].Scalar < 0 || args[3].Scalar > size ||
                    args[5].Scalar < 0 || args[5].Scalar >= size) return denied;
                return new(0, Value.I64(index | (args[3].Scalar << bits) | (args[4].Scalar == 0 ? 0L : 1L << (2 * bits))), "OK");
            }
            bool search = action is "match" or "find" or "last";
            bool join = action is "join" or "joinrest";
            if (action is "bind" or "lend")
            {
                if (args is not [_, _, { Kind: 1 }, { Kind: 1 }] || grant.Permission != 2) return denied;
            }
            else if (search)
            {
                if (args.Length != 4 || args[2].Kind != 1 || args[3].Kind != kind ||
                    index < 0 || index >= (1L << (2 * bits + 1)) || (index & mask) > size || ((index >> bits) & mask) > size)
                    return denied;
            }
            else if (join)
            {
                if (grant.Permission != 1 || size > 1000 ||
                    (action == "join" ? args is not [_, _, { Kind: 2, Text: not null }, { Kind: 1 }, { Kind: 1 }]
                                      : args is not [_, _, { Kind: 2, Text: not null }, { Kind: 1 }])) return denied;
            }
            else if (action is "qolexists" or "qolvalue")
            {
                if (kind != 2 || id <= 2 || size != 1 || index != 0 || args.Length != 3 ||
                    grant.Permission != 1 || !CurrentSystemFrame(capability)) return denied;
            }
            else if (action == "msort")
            {
                if (grant is not { Permission: 2, Limit: 1000 } || id is <= 2 or >= 512 || id == index ||
                    args is not [_, _, { Kind: 1, Scalar: > 2 and < 512 }] ||
                    !origins.IsLiteral(0) || !origins.IsLiteral(1) || !origins.IsLiteral(2)) return denied;
            }
            else if (action is "sort" or "sortrest")
            {
                if (grant is not { Permission: 2, Limit: 1000 } || args[2] is not { Kind: 1, Scalar: 0 or 1 } ||
                    (action == "sort" ? args is not [_, _, _, { Kind: 1 }, { Kind: 1 }]
                                      : args is not [_, _, _, { Kind: 1 }])) return denied;
            }
            else if (action == "remove")
            {
                if (grant.Permission != 2 || args is not [_, _, { Kind: 1 }, { Kind: 1 }]) return denied;
                // Process.ScriptProc casts both operands before the sign checks.
                int start = unchecked((int)index), count = unchecked((int)args[3].Scalar);
                if (start < 0 || count < 0) return new(2, default, "HOST_FAULT");
                if (count == 0) return new(0, default, "OK");
                // RemoveArray checks integer start explicitly; dense strings use
                // Array.Copy for the prefix, so start == size is legal for text.
                if (start > size || start == size && kind == 1 || count > int.MaxValue - start)
                    return new(2, default, "HOST_FAULT");
                index = start;
            }
            else if (action == "html")
            {
                if (kind != 2 || session.ports is not IHtmlTags || args is not [_, _, { Kind: 2, Text: not null }])
                    return denied;
            }
            else if (action == "captures")
            {
                if (kind != 2 || grant is not { Mode: 3, Permission: 2, Limit: 1000 } || id <= 2 || index == id ||
                    args is not [_, _, { Kind: 1, Scalar: >= 3 and <= 512 }, { Kind: 2, Text: not null }, { Kind: 2, Text: not null }] ||
                    !origins.IsLiteral(0) || !origins.IsLiteral(1) || !origins.IsLiteral(2) || !origins.IsLiteral(4))
                    return denied;
            }
            else if (action == "split")
            {
                if (args is not [_, _, { Kind: 2, Text: not null }, { Kind: 2, Text: { Length: > 0 } }]) return denied;
            }
            else if (args[2].Kind != 1 || index < 0 || index >= size ||
                     action != "get" && args[^1].Kind != kind ||
                     action == "fill" && (args[3].Scalar <= 0 || args[3].Scalar > size - index)) return denied;

            var (entry, activation) = session.execution.FrameOwner(capability);
            Dictionary<long, Value[]> banks;
            if (grant.Mode == 2) banks = session.dynamics.GetOrCreateValue(activation);
            else
            {
                if (!session.statics.TryGetValue(entry, out var owned)) session.statics.Add(entry, owned = new());
                banks = owned;
            }
            if (action == "lend" && id == 512 && grant.Mode == 2 && kind == 1 && size is 1 or 300 &&
                session.routes.Package is { } package && package.ExecutedSource(session.execution.EffectSource(capability)) is
                { } site && (site is { Path: "ERB/コマンド関連/COMF/日常系/DANMAKU.ERB", First: 89 } ||
                             site is { Path: "ERB/COMMON.ERB", First: 543 }))
            {
                if (size == 300 ? !CurrentSystemGraph() || site is not
                    ("ERB/COMMON.ERB", "2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c", 543, 543, 1, 16038, 16058) :
                    site is not ("ERB/コマンド関連/COMF/日常系/DANMAKU.ERB",
                        "79c7dee36e4b399323a3d63451c0fec4e915d6d8f86fc2a8b1d2e82f79372c65", 89, 89, 1, 2690, 2727)) return denied;
                string bank = size == 300 ? "TARGET" : "erh.CARD_TRIGGER_DUMMY";
                string writer = "write." + bank;
                uint read = 0, write = 0;
                foreach (var b in package.Grants)
                {
                    if (b.Mode == 1 && b.Permission == 1 && package.Name(b) == bank) read = b.Id;
                    if (b.Mode == 3 && b.Permission == 2 && package.Name(b) == writer) write = b.Id;
                }
                var shared = new SharedLoan(id, 0, size, read, write);
                if (index != 0 || args[3].Scalar != 0 || !session.services.ContainsKey(read) || !session.services.ContainsKey(write) ||
                    banks.ContainsKey(id) || size == 300 && Target(shared) == null ||
                    !session.sharedLoans.TryAdd(activation, shared)) return denied;
                return new(0, default, "OK");
            }
            if (session.sharedLoans.TryGetValue(activation, out var loan) && loan.Number == id)
            {
                if (loan.Position == 0 || grant.Mode != 2 || kind != 1 || size != loan.Size) return denied;
                if (size == 300)
                {
                    if (Target(loan) is not { } live) return denied;
                    if (loan.Position == 3 && action == "fill" && index == 0 && args[3].Scalar == 300 && args[4].Scalar == 0)
                        return live.ClearTarget() ? new(0, default, "OK") : denied;
                    if (action != (loan.Position == 3 ? "set" : "get")) return denied;
                }
                else if (index != 0 || action is not ("get" or "set")) return denied;
                uint service = action == "get" ? loan.Read : loan.Write;
                return session.services[service].Endpoint.Invoke(service, args[2..], invocationId);
            }
            if (action == "bind")
            {
                // A weak activation key owns the alias, never a static table or a
                // return value. Forwarding reuses exactly the original array.
                var parent = session.execution.BorrowOwner(capability, id);
                if (session.sharedLoans.TryGetValue(parent.Activation, out var actual) && actual.Number == parent.Number)
                {
                    if (actual.Position != 0 || parent.Mode != 2 || parent.Number != 512 || grant.Mode != 2 || kind != 1 ||
                        size != actual.Size || index != 0 || banks.ContainsKey(id) || session.routes.Package is not { } mountedLoan)
                        return denied;
                    long position = args[3].Scalar;
                    var sourceSite = mountedLoan.ExecutedSource(session.execution.EffectSource(capability));
                    bool match = (size, position) switch
                    {
                        (1, 2) => sourceSite is ("ERB/魔改内容/qol/qol_card_effect.ERB",
                            "03c4c7dc3d4df7ddd0bb641bb095812b047f578dfddbb409a845add6340064fa", 38, 38, 1, 2043, 2061),
                        (300, 3) => sourceSite is ("ERB/CHARA_LIST.ERB",
                            "2266472faeaf88cecc85611ef57e08ac655e800135aa377136e3c2e6b8dd51f7", 10, 10, 1, 301, 334),
                        (300, 2) => sourceSite is ("ERB/ステータス表示関連/QOL_能力表示.ERB",
                            "8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc", 274, 274, 1, 8310, 8366),
                        _ => false
                    };
                    if (!match || size == 300 && Target(actual) == null ||
                        !session.sharedLoans.TryAdd(activation, actual with { Number = id, Position = position })) return denied;
                    return new(0, default, "OK");
                }
                // A missing shared lender cannot turn into an ordinary array.
                if (parent.Number == 512 && session.routes.Package?.ExecutedSource(session.execution.EffectSource(capability)) is
                    { Path: "ERB/魔改内容/qol/qol_card_effect.ERB", First: 38 } or
                    { Path: "ERB/CHARA_LIST.ERB", First: 10 } or
                    { Path: "ERB/ステータス表示関連/QOL_能力表示.ERB", First: 274 }) return denied;
                var owner = parent.Mode == 2 ? session.dynamics.GetOrCreateValue(parent.Activation)
                                             : session.statics[parent.Entry];
                if (grant.Mode != 2 || !owner.TryGetValue(parent.Number, out var source) || source.Length != size ||
                    !banks.TryAdd(id, source)) return denied;
                return new(0, default, "OK");
            }
            if (!banks.TryGetValue(id, out var cells)) banks.Add(id, cells = new Value[size]);
            if (action == "lend" && cells.Length == size) return new(0, default, "OK");
            if (cells.Length != size) return denied;
            if (search) return Search(cells, index, args[3], bits, mask, origins.IsLiteral(3));
            if (join)
            {
                long start = args[3].Scalar;
                if (start < 0 || start > size) return new(2, default, "HOST_FAULT");
                long count = action == "join" ? args[4].Scalar : size - start;
                if (count < 0 || count > size - start) return new(2, default, "HOST_FAULT");
                if (count == 0) return new(0, Value.String(""), "OK");
                var delimiter = args[2].Text!;
                var text = new System.Text.StringBuilder();
                for (int j = 0; j < count; ++j)
                {
                    if (j != 0) text.Append(delimiter);
                    var value = cells[start + j];
                    if (value.Kind != 0 && value.Kind != kind) return denied;
                    if (kind == 2) text.Append(value.Text);
                    else text.Append(value.Scalar);
                }
                return new(0, Value.String(text.ToString()), "OK");
            }
            switch (action)
            {
                case "qolexists":
                case "qolvalue":
                    if (session.ports is not IQolCharacterFields table || cells[0].Kind != 2 ||
                        !QolField.Parse(cells[0].Text, out var field)) return denied;
                    return table.ReadField(field, action == "qolexists");
                case "get":
                    var cell = cells[index];
                    return new(0, cell.Kind != 0 ? cell : kind == 2 ? Value.String("") : Value.I64(0), "OK");
                case "preinc":
                case "predec":
                case "postinc":
                case "postdec":
                    bool prefix = action is "preinc" or "predec";
                    if (kind != 1 || args.Length != 3 || grant.Permission != 2 ||
                        (prefix ? id != 1 || grant.Mode != 3 : id <= 2 || size != 1 || index != 0)) return denied;
                    // PlusValue saturates first. Only postfix undoes one step on the result.
                    long old = cells[index].Scalar;
                    long delta = action is "postinc" or "preinc" ? 1L : -1L;
                    long updated = old == (delta > 0 ? long.MaxValue : long.MinValue) ? old : old + delta;
                    cells[index] = Value.I64(updated);
                    return new(0, Value.I64(prefix ? updated : updated - delta), "OK");
                case "seed":
                    if (cells[index].Kind == 0) cells[index] = args[3];
                    break;
                case "set": cells[index] = args[3]; break;
                case "sort":
                case "sortrest":
                    return Sort(cells, args);
                case "msort":
                {
                    // ARRAYMSORT orders the nonzero key prefix and its paired
                    // vector together. Like E, use the CLR sort with no tie-breaker.
                    if (!banks.TryGetValue(index, out var keys)) return new(0, Value.I64(1), "OK");
                    if (keys.Length != size || keys == cells) return denied;
                    int length = 0;
                    for (; length < size; ++length)
                    {
                        if (keys[length].Kind is not (0 or 1)) return denied;
                        if (keys[length].Scalar == 0) break;
                        if (cells[length].Kind != 0 && cells[length].Kind != kind) return denied;
                    }
                    keys.AsSpan(0, length).Sort(cells.AsSpan(0, length),
                        static (a, b) => a.Scalar.CompareTo(b.Scalar));
                    return new(0, Value.I64(1), "OK");
                }
                case "remove":
                {
                    int start = (int)index;
                    int count = Math.Min(unchecked((int)args[3].Scalar), size - start);
                    Array.Copy(cells, start + count, cells, start, size - start - count);
                    // Not an uninitialized seed: a later entry must not re-seed it.
                    Array.Fill(cells, kind == 2 ? Value.String("") : Value.I64(0), size - count, count);
                    break;
                }
                case "fill": Array.Fill(cells, args[4], (int)index, (int)args[3].Scalar); break;
                case "html":
                    var tags = ((IHtmlTags)session.ports).SplitTags(args[2].Text!);
                    if (tags == null) return new(0, Value.I64(-1), "OK");
                    for (int i = 0; i < Math.Min(tags.Length, size); i++) cells[i] = Value.String(tags[i]);
                    return new(0, Value.I64(tags.Length), "OK");
                case "captures":
                    // Both static destinations belong to this exact entry.
                    if (banks.TryGetValue(index, out var groups) && (groups.Length != 1 || groups[0].Kind is not (0 or 1)))
                        return denied;
                    foreach (var prior in cells)
                        if (prior.Kind is not (0 or 2)) return denied;
                    try
                    {
                        var found = RegexRuntime.Captures(args[3].Text!, args[4].Text!, size, true);
                        if (groups == null) banks.Add(index, groups = new Value[1]);
                        groups[0] = Value.I64(found.Groups);
                        for (int i = 0; i < found.Values.Length; i++) cells[i] = Value.String(found.Values[i]);
                        return new(0, Value.I64(found.Count), "OK");
                    }
                    catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
                    { return new(2, default, "HOST_FAULT"); }
                case "split":
                    // The preceding split_count stored the full count. Only the
                    // clipped prefix is replaced; unused tail cells survive.
                    var fields = args[2].Text!.Split(args[3].Text!, size + 1, StringSplitOptions.None);
                    for (int i = 0; i < Math.Min(fields.Length, size); i++) cells[i] = Value.String(fields[i]);
                    break;
                default: return denied;
            }
            return new(0, default, "OK");
        }

        private ServiceResult Sort(Value[] cells, ReadOnlySpan<Value> args)
        {
            // Process.ScriptProc narrows operands before checking their sign.
            // An explicit zero returns even when start is past the last cell.
            int start = unchecked((int)args[3].Scalar);
            if (start < 0) return new(2, default, "HOST_FAULT");
            int count = args.Length == 5 ? unchecked((int)args[4].Scalar) : cells.Length - start;
            if (args.Length == 5 && count == 0) return new(0, default, "OK");
            if (count < 0 || start >= cells.Length || count > cells.Length - start)
                return new(2, default, "HOST_FAULT");
            if (count == 1) return new(0, default, "OK");
            bool back = args[2].Scalar != 0;
            // E copies back only after a successful comparison. In particular
            // its descending string comparer calls CompareTo on the right cell.
            var buffer = ArrayPool<Value>.Shared.Rent(count);
            try
            {
                var slice = cells.AsSpan(start, count);
                var values = buffer.AsSpan(0, count);
                slice.CopyTo(values);
                if (kind == 1)
                {
                    // A moved zero must not be re-seeded on the next entry.
                    for (int i = 0; i < count; i++)
                        if (values[i].Kind == 0) values[i] = Value.I64(0);
                    values.Sort(back ? static (a, b) => b.Scalar.CompareTo(a.Scalar)
                                     : static (a, b) => a.Scalar.CompareTo(b.Scalar));
                }
                else
                    values.Sort(back ? static (a, b) => b.Text!.CompareTo(a.Text)
                                     : static (a, b) => string.Compare(a.Text, b.Text, StringComparison.CurrentCulture));
                values.CopyTo(slice);
                return new(0, default, "OK");
            }
            catch (InvalidOperationException e) when (e.InnerException is NullReferenceException)
            { return new(2, default, "HOST_FAULT"); }
            finally { ArrayPool<Value>.Shared.Return(buffer, clearArray: true); }
        }

        private ServiceResult Search(Value[] cells, long range, Value needle, int bits, long mask, bool literal)
        {
            int start = (int)(range & mask), end = (int)((range >> bits) & mask);
            bool count = action == "match", reverse = action == "last", exact = (range >> (2 * bits)) != 0;
            int hits = 0;
            try
            {
                var regex = kind == 2 && !count ? RegexRuntime.Cache.Get(needle.Text!, literal) : null;
                for (int offset = 0; offset < end - start; offset++)
                {
                    int i = reverse ? end - 1 - offset : start + offset;
                    if (kind == 1)
                    {
                        if (cells[i].Scalar != needle.Scalar) continue;
                    }
                    else
                    {
                        string text = cells[i].Text ?? "";
                        if (regex is null)
                        {
                            if (text != needle.Text) continue;
                        }
                        else if (exact)
                        {
                            var first = regex.Match(text);
                            if (!first.Success || first.Length != text.Length) continue;
                        }
                        else if (!regex.IsMatch(text)) continue;
                    }
                    if (!count) return new(0, Value.I64(i), "OK");
                    hits++;
                }
                return new(0, Value.I64(count ? hits : -1), "OK");
            }
            catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
            { return new(2, default, "HOST_FAULT"); }
        }
    }

    private bool retired;
    private NodeRef waitingCursor;
    private bool IsOwner => !retired && Environment.CurrentManagedThreadId == ownerThread;
    private bool AtTitleRoot => IsOwner && !running && atomicDepth == 0 && parents == 0 && nativeParent == null &&
        Depth == 1 && !execution.HasDispatch && routes.Package is { } package && activeRoute == package.Title;
    internal bool AtTitleMenu => AtTitleRoot && Waiting is { Kind: 3 } && routes.Package!.TitleWaitAt(waitingCursor, false);
    internal bool AtTitleInput => AtTitleMenu && routes.Package!.HasTitleLoad;
    internal bool AtSystemWait => IsOwner && !running && atomicDepth == 0 && parents == 0 && nativeParent == null &&
        !execution.HasDispatch && Waiting != null && routes.Gate != null &&
        graphReady && activeRoute is { } root && routes.Package is { } package &&
        package.SystemGraph(program, root) && package.SystemWaitAt(waitingCursor);
    internal bool AtTitleCall => AtTitleRoot && Waiting is { WaitId: TitleLoadSite.Wait, Kind: 1, Timing: 0,
        NoFocus: false, Options.IsEmpty: true, Prompt.IsEmpty: true, DefaultValue.Kind: 0, Deadline.Kind: 0 } &&
        routes.Package!.TitleWaitAt(waitingCursor, true);
    // A suspended system call retains its own lease. A restored core wait,
    // an ordinary compat caller or another active route cannot inherit it.
    internal bool InTitleService => IsOwner && !running && atomicDepth == 0 && parents == 1 &&
        nativeParent != null && Depth == 1 && !execution.HasDispatch && routes.Package is { } package &&
        activeRoute == package.Title && Waiting is { WaitId: TitleLoadSite.Wait, Kind: 1, Timing: 0 } &&
        package.TitleWaitAt(waitingCursor, true);
    internal uint Depth => execution.Depth;
    internal PendingWait? Waiting => execution.Waiting;
    internal PendingWait? OwnedWait
    {
        get
        {
            lock (gate) return retired || parents > executionParents || Waiting?.WaitId is
                RestoreSite.CharacterWait or RestoreSite.MobWait or RestoreSite.LiveWait ? null : Waiting;
        }
    }
    internal ulong Epoch { get { lock (gate) return epoch; } }

    // Only for a selected call arriving from the host. Calls in this VM
    // already carry their operands and continue on the same execution stack.
    internal W4Sender? SelectSender(in KojoRoute route, NodeRef child,
        (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop) source,
        Func<int, long> arg, Func<int, string> args)
    {
        lock (gate)
        {
            if (!IsOwner || running || atomicDepth != 0 || nativeParent != null || Depth != 0 ||
                !routes.Prepare(route, out var call) || routes.Package?.SenderAt(call.Key) is not { } arm) return null;
            return W4Sender.FromSender(this, epoch, call, child, arm, source, arg, args);
        }
    }

    internal Step StartSender(W4Sender sender)
    {
        var call = sender.Route;
        if (!IsOwner || !sender.Current(this, Epoch) || routes.Package is not { } package ||
            call.IsService || package.SenderAt(call.Key) == null ||
            !package.Index.Resolve(call.Key, out var root) || root != call.Entry)
            return new(3, default, default, default, "CAPABILITY_DENIED");
        return Run(root, null, true, call.Key, System.Diagnostics.Stopwatch.GetTimestamp(), sender);
    }

    internal Step Start(in KojoRoute route) => Start(route, out _);
    internal Step Start(in KojoRoute route, out bool service)
    {
        service = false;
        if (!IsOwner) return new(3, default, default, default, "INPUT_STALE");
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!routes.Prepare(route, out var call)) return new(3, default, default, default, "CAPABILITY_DENIED");
        // Reject bare frontend routes before changing the epoch, graph or art.
        if (routes.Package?.SenderAt(call.Key) != null)
            return new(3, default, default, default, "CAPABILITY_DENIED");
        if (!call.IsService) return Run(call.Entry, null, true, call.Key, started);
        service = true;
        return RunService(call);
    }

    // Host scheduler entry for a linked source site. Never allow a forged
    // mapping to fall through to a core entry or publish a title return.
    internal Step RunNativeSite(in LegacySite site)
    {
        if (!IsOwner) return new(3, default, default, default, "INPUT_STALE");
        var route = compat.NativeRoute(site);
        if (!routes.Prepare(route, out var call) || !call.IsService)
            throw new CoreException("CAPABILITY_DENIED");
        return RunService(call, site);
    }

    private Step RunService(in RouteDispatch.Call call, LegacySite? caller = null)
    {
        var body = routes.Package!.ReadCompat(call.Key, call.Entry);
        bool suspended = compat.DispatchNative(this, call.Key, body, caller);
        return new(suspended ? (byte)1 : (byte)2, call.Entry, default, default, "OK");
    }

    // The old scheduler owns the native request, never a second core WaitKey.
    private CompatDispatch.Continuation? nativeParent;
    private LegacySite? nativeSite;
    internal long? NativeWaitRequestId { get; private set; }

    internal void BeginNativeWait(CompatDispatch.Permit permit, LegacyValue payload,
        Action<CompatDispatch.Permit, LegacyValue> begin)
    {
        if (!IsOwner || nativeParent != null) throw new CoreException(Violation);
        var parent = EnterCompat();
        nativeParent = parent;
        try
        {
            begin(permit, payload);
            long request = nativeRequest();
            if (request < 0 || request == parent.NativeParentRequest) throw new CoreException(Violation);
            nativeSite = permit.Site;
            NativeWaitRequestId = request;
        }
        catch
        {
            nativeParent = null;
            parent.Dispose();
            throw;
        }
    }

    internal void RenewTitleWait(long previous)
    {
        long next = nativeRequest();
        if (!IsOwner || nativeParent == null || NativeWaitRequestId != previous || next < 0 || next == previous ||
            Waiting?.WaitId is not (TitleLoadSite.Wait or TitleLoadSite.ManageWait)) throw new CoreException(Violation);
        NativeWaitRequestId = next;
    }

    internal bool AtSnapshot => IsOwner && !running && atomicDepth == 0 && parents == 0 && nativeParent == null &&
        Depth == 1 && !execution.HasDispatch && activeRoute is { } root &&
        Waiting is { WaitId: PhaseSite.SnapshotWait, Kind: 1, Timing: 0, NoFocus: false, Options.IsEmpty: true,
            Prompt.IsEmpty: true, DefaultValue.Kind: 0, Deadline.Kind: 0 } &&
        routes.Package?.PhaseWaitAt(waitingCursor, root, PhaseSite.Snapshot) == true;

    internal bool AtButtonInput => Waiting is { Kind: 3, Timing: 0, NoFocus: false, Options.IsEmpty: true,
        Prompt.IsEmpty: true, DefaultValue.Kind: 1 } wait && routes.Package?.ButtonInputAt(waitingCursor, wait.DefaultValue.Scalar) == true;
    internal bool AtW4ButtonInput => Waiting is { Kind: 2, Timing: 0, NoFocus: false, Options.IsEmpty: false,
        Prompt.IsEmpty: true, DefaultValue.Kind: 1 } wait && routes.Package?.ButtonInputAt(waitingCursor, wait.DefaultValue.Scalar) == true;
    internal bool AtMobChoice => Depth == 2 && AtSystemWait &&
        routes.Package!.WaitSource(waitingCursor) is ("ERB/COMMON.ERB", RestoreSite.CommonHash, 84, 84, 1, 2641, 2646);
    internal bool AtSlotChoice => Depth == 2 && AtSystemWait &&
        routes.Package!.WaitSource(waitingCursor) is (RestoreSite.SavePath, RestoreSite.SaveHash, 31, 31, 1, 1047, 1062);
    internal bool AtSaveConfirmation(int depth) => Depth == depth && AtSystemWait &&
        routes.Package!.WaitSource(waitingCursor) is ("ERB/COMMON.ERB", RestoreSite.CommonHash, 1559, 1559, 1, 49655, 49660);

    internal void SnapshotMob()
    {
        if (!AtSnapshot || !AtSystemWait || routes.Gate is not { } guard || activeRoute is not { } root)
            throw new CoreException("CAPABILITY_DENIED");
        guard.RequireRoot(this, routes.Package!, root, dispatch: false);
        using var lease = EnterCompat();
        guard.SnapshotMob();
    }

    // Not reachable through Start(route) or through a normal answer. Bind the
    // synchronous handoff to this exact wait and consume it before entering E.
    private WaitKey? restoring;
    // Real_Time_Save is replaced by an E-owned menu. Its live CALL lease,
    // not an invented HANDLE_SAVE_SLOT_ACTION frame, is the parked caller.
    private bool AtLoadMenu => graphReady && NativeWaitRequestId != null && nativeParent is { } parent &&
        parent.ParentRequest == Waiting?.Key && activeRoute is { } root && routes.Package is { } package &&
        package.SystemGraph(program, root) && package.SystemWaitAt(waitingCursor) &&
        nativeSite is { } site && (site == TitleLoadSite.Pin ? InTitleService :
            site.Route.EventKey == TitleLoadSite.Manage && AtManagement(site, true));

    internal Step RestoreAtWait()
    {
        if (restoring != null || Waiting is not { Kind: 1, Timing: 0, NoFocus: false,
                Options.IsEmpty: true, Prompt.IsEmpty: true, DefaultValue.Kind: 0, Deadline.Kind: 0 } wait)
            throw new CoreException("CAPABILITY_DENIED");
        string wire = wait.WaitId switch
        {
            RestoreSite.CharacterWait when Depth == 2 && AtSystemWait => RestoreSite.Character,
            RestoreSite.MobWait when Depth == 1 && AtSystemWait => RestoreSite.Mob,
            RestoreSite.LiveWait when Depth == 3 && AtSystemWait => RestoreSite.Live,
            TitleLoadSite.Wait or TitleLoadSite.ManageWait when AtLoadMenu => RestoreSite.Live,
            _ => throw new CoreException("CAPABILITY_DENIED")
        };
        var package = routes.Package!;
        foreach (var grant in package.Grants)
        {
            if (grant.Mode != 5 || package.Name(grant) != wire) continue;
            restoring = wait.Key;
            try
            {
                var result = RunNativeSite(RestoreSite.Pin(wire, grant.Id));
                if (result.State != 2 || restoring != null) throw new CoreException(Violation);
                return wire == RestoreSite.Live ? result : Run(default, new Answer(wait.Key, 0, default, 1), false);
            }
            finally { restoring = null; }
        }
        throw new CoreException("CAPABILITY_DENIED");
    }

    internal void AcceptRestore(LegacySite pin)
    {
        bool live = pin.Route.EventKey == RestoreSite.Live;
        long? menu = NativeWaitRequestId;
        if (restoring == null || restoring != Waiting?.Key || activeRoute is not { } root ||
            routes.Gate is not { } guard || routes.Package is not { } package ||
            !(menu != null ? live && AtLoadMenu : AtSystemWait && package.PhaseWaitAt(waitingCursor, root, pin)))
            throw new CoreException("CAPABILITY_DENIED");
        restoring = null;
        if (live) guard.ConsumeLoad(this);
        guard.RequireRoot(this, package, root, dispatch: false);
        if (menu is long request && !FinishNativeWait(request)) throw new CoreException(Violation);
        using var lease = EnterCompat();
        if (live) RetireWorld();
        else
        {
            guard.RestoreMob(pin.Route.EventKey == RestoreSite.Character);
            art?.Clear();
        }
    }

    internal bool AtManagement(LegacySite pin, bool leased) => IsOwner && !running && atomicDepth == 0 &&
        parents == (leased ? 1 : 0) && (nativeParent != null) == leased && Depth == 1 && !execution.HasDispatch &&
        activeRoute is { } root && (pin == TitleLoadSite.Shop(pin.Binding) || pin == TitleLoadSite.SaveShop(pin.Binding)) &&
        Waiting is { WaitId: TitleLoadSite.ManageWait, Kind: 1, Timing: 0, NoFocus: false, Options.IsEmpty: true,
            Prompt.IsEmpty: true, DefaultValue.Kind: 0, Deadline.Kind: 0 } &&
        routes.Package?.PhaseWaitAt(waitingCursor, root, pin) == true;

    internal bool AtPhase(LegacySite pin) => IsOwner && !running && atomicDepth == 0 && parents == 0 &&
        nativeParent == null && (pin.Route.EventKey == PhaseSite.Sleep ? Depth > 1 : Depth == 1) &&
        !execution.HasDispatch && activeRoute is { } root &&
        Waiting is { WaitId: PhaseSite.Wait, Kind: 1, Timing: 0, NoFocus: false, Options.IsEmpty: true,
            Prompt.IsEmpty: true, DefaultValue.Kind: 0, Deadline.Kind: 0 } &&
        routes.Package?.PhaseWaitAt(waitingCursor, root, pin) == true;

    internal LegacySite AfterTrainCall()
    {
        if (routes.Package is { } package)
            foreach (var binding in package.Grants)
                if (binding.Mode == 5 && PhaseSite.IsAfter(package.Name(binding)))
                {
                    var pin = PhaseSite.Pin(package.Name(binding), binding.Id);
                    if (AtPhase(pin)) return pin;
                }
        throw new CoreException("CAPABILITY_DENIED");
    }

    internal LegacySite PhaseCall(string wire)
    {
        if (routes.Package is { } package)
            foreach (var binding in package.Grants)
                if (binding.Mode == 5 && package.Name(binding) == wire)
                {
                    if (wire is TitleLoadSite.Manage or TitleLoadSite.Save)
                    {
                        var manage = wire == TitleLoadSite.Save ? TitleLoadSite.SaveShop(binding.Id) : TitleLoadSite.Shop(binding.Id);
                        if (AtManagement(manage, false)) return manage;
                        break;
                    }
                    var pin = PhaseSite.Pin(wire, binding.Id);
                    if (AtPhase(pin)) return pin;
                }
        throw new CoreException("CAPABILITY_DENIED");
    }

    internal void RetirePhase(LegacySite site)
    {
        if (!AtPhase(site)) throw new CoreException("CAPABILITY_DENIED");
        using var parent = EnterCompat();
        if (site.Route.EventKey == PhaseSite.First) ClearFrameStorage();
        // The old core wait is terminal: no answer and no execution of its
        // structural successor. Keep invocation high-water marks on this owner.
        execution = new(program, this, this, epoch);
        waitingCursor = default;
        activeRoute = null;
        graphReady = false;
        routes.Package!.ReleaseGraph();
    }

    private void RetireWorld()
    {
        retired = true;
        art?.Clear();
        routes.Gate?.Boundary(3);
        execution = new(program, this, this, checked(++epoch));
        waitingCursor = default;
        activeRoute = null;
        graphReady = false;
        routes.Package!.ReleaseGraph();
    }

    // Only after E successfully replaced the world. Never resume the wait or
    // retain the previous graph, frame banks, or dispatch stack across a load.
    internal void StartLoadedWorld()
    {
        if (!retired || Environment.CurrentManagedThreadId != ownerThread || running || parents != 0 || nativeParent != null)
            throw new CoreException(Violation);
        ClearFrameStorage();
        lastResult = default;
        lastCapability = 0;
        executionParents = 0;
        retired = false;
    }

    private void ClearFrameStorage()
    {
        statics.Clear();
        dynamics.Clear();
        sharedLoans.Clear();
    }

    // Called after native completion, timeout, cancellation or unwind, on the VM owner.
    internal bool FinishNativeWait(long request)
    {
        if (!IsOwner || NativeWaitRequestId != request || nativeParent is not { } parent) return false;
        NativeWaitRequestId = null;
        nativeSite = null;
        nativeParent = null;
        parent.Dispose();
        return true;
    }

    internal Step Continue(NodeRef cursor) => Run(cursor, null, false);

    // A full execution slice keeps its frames and leases. Only publish a
    // player wait, a return or a fault to the native scheduler.
    internal Step ToBoundary(Step step, Func<bool> stopping)
    {
        while (step.State == 0)
        {
            if (stopping()) throw new OperationCanceledException();
            Thread.Yield();
            step = Continue(step.Cursor);
        }
        return step;
    }

    internal Step Resume(in Answer answer) => Waiting?.WaitId is RestoreSite.CharacterWait or RestoreSite.MobWait or RestoreSite.LiveWait
        ? new(3, default, default, default, "INPUT_STALE") : Run(default, answer, false);

    private Step Run(NodeRef cursor, Answer? input, bool start, PackageKey route = default, long started = 0,
        W4Sender? sender = null)
    {
        Value[]? values = null;
        RootInputs? inputs = null;
        lock (gate)
        {
            if (atomicDepth != 0 || running)
            {
                violated = true;
                return new(3, cursor, default, default, Violation);
            }
            if (!IsOwner || nativeParent != null || (start ? Depth != 0 : Depth == 0) ||
                (!start && parents > executionParents) ||
                (input is { } answer && Waiting?.Key != answer.Key))
                return new(3, cursor, default, default, "INPUT_STALE");
            if (sender != null)
            {
                // The staged graph owns independent leases until all identity
                // and argument checks finish. Rejection must preserve the live root.
                if (!start || routes.Package is not { } mounted)
                    return new(3, cursor, default, default, "CAPABILITY_DENIED");
                using var staged = mounted.Stage();
                var verified = staged.EnterResolved(route, cursor, started);
                if (staged.ActiveSender is not { } root || sender.Take(this, epoch, root) is not { } copied)
                    return new(3, cursor, default, default, "CAPABILITY_DENIED");
                values = copied;
                inputs = root.Inputs;
                mounted.InstallGraph(staged);
                program = verified;
                activeRoute = route;
                graphReady = true;
            }
            if (start) { art?.Clear(); executionParents = parents; }
            running = true;
            violated = false;
            ++epoch;
        }
        try
        {
            if (inputs != null)
                execution = new(program, this, this, epoch);
            else if (start && routes.Package is { } package && (!graphReady || route != activeRoute))
            {
                // Start requires zero core depth; foreign parents remain tracked for capture.
                package.ReleaseGraph();
                graphReady = false;
                program = package.EnterResolved(route, cursor, started);
                execution = new(program, this, this, epoch);
                activeRoute = route;
                graphReady = true;
            }
            var step = inputs != null ? inputs.Start(execution, session, values) :
                input is { } a ? execution.Resume(a) : execution.Advance(session, cursor);
            if (step.State == 1 && Waiting is { WaitId: >= RefusalSite.First and <= RefusalSite.Last })
            {
                // No prompt, UI response, phase transfer or continuation. The
                // decoder has already authenticated the refusal and grant.
                step = new(3, step.Cursor, default, default, "CAPABILITY_DENIED");
                execution = new(program, this, this, epoch);
                waitingCursor = default;
                activeRoute = null;
            }
            else if (step.State == 1 && Waiting is { WaitId: SharpSite.FirstWait or SharpSite.SecondWait } sharp)
            {
                // Resolve only the sealed refusal. Never publish a prompt, resume its
                // structural successor, or enter the title/save CALL mediator.
                try
                {
                    if (!graphReady || parents != 0 || execution.HasDispatch || routes.Package is not { } mounted ||
                        activeRoute is not { } root || root.Domain != mounted.Title.Domain || root.Author != 0 ||
                        root.ActorNo != uint.MaxValue || root.EventClass != mounted.Title.EventClass ||
                        !mounted.SystemWaitAt(step.Cursor)) throw new CoreException("CAPABILITY_DENIED");
                    string wire = sharp.WaitId == SharpSite.FirstWait ? SharpSite.First : SharpSite.Second;
                    foreach (var grant in mounted.Grants)
                        if (grant.Mode == 5 && mounted.Name(grant) == wire)
                            RunNativeSite(SharpSite.Pin(wire, grant.Id));
                    throw new CoreException("CAPABILITY_DENIED");
                }
                catch (CoreException fault) { step = new(3, step.Cursor, default, default, fault.Code); }
                finally
                {
                    execution = new(program, this, this, epoch);
                    waitingCursor = default;
                    activeRoute = null;
                }
            }
            if (step.State != 0) routes.Gate?.Boundary(step.State, Waiting?.WaitId ?? 0);
            if (step.State == 1) waitingCursor = step.Cursor;
            if ((step.State == 2 || step.State == 3 && Depth == 0) && routes.Package is { } finished)
            {
                art?.Clear();
                finished.ReleaseGraph();
                graphReady = false;
            }
            return step;
        }
        catch
        {
            routes.Gate?.Boundary(3);
            throw;
        }
        finally { lock (gate) running = false; }
    }

    // Invocation IDs are minted and consumed synchronously in increasing order.
    // One terminal receipt plus the high-water mark rejects all older requests,
    // including failures and IDs retired by a cold restore, without a read cache.
    ulong ICorePorts.NextInvocationId() => checked(++lastInvocation);
    int ICorePorts.Draw(uint site, int count) => ports.Draw(site, count);
    void ICorePorts.Say(ReadOnlySpan<Rendered> text, uint style, byte flags) => ports.Say(text, style, flags);
    void ICorePorts.Accept(in Answer answer) => ports.Accept(answer);

    (CoreProgram Program, NodeRef Entry)? ICoreDispatch.ResolveDispatch(string name)
    {
        if (!IsOwner || !running || atomicDepth != 0) throw new CoreException(Violation);
        if (!graphReady || activeRoute is not { } root || routes.Package is not { } package ||
            Waiting != null || nativeParent != null) throw new CoreException("CAPABILITY_DENIED");
        // A scheduler opcode is not a grant. Verify the parked instruction
        // without imposing EffectSource's one-origin rule on ordinary calls.
        foreach (uint id in dispatch)
        {
            try { execution.FrameOwner(id); }
            catch (CoreException e) when (e.Code == "CAPABILITY_DENIED") { continue; }
            // A real system session must not switch targets in a save or tail
            // transaction. Ordinary roots never borrow this gate.
            if (parents == 0 && !execution.HasDispatch && package.SystemGraph(program, root))
            {
                if (routes.Gate is not { } guard) throw new CoreException("CAPABILITY_DENIED");
                guard.RequireRoot(this, package, root, dispatch: true);
            }
            return routes.ResolveDispatch(name);
        }
        throw new CoreException("CAPABILITY_DENIED");
    }

    private Value ApplySystem(uint capability, string operation, ReadOnlySpan<Value> args)
    {
        if (!IsOwner || !running || !graphReady || parents != 0 || nativeParent != null ||
            execution.HasDispatch || Waiting != null || routes.Gate is not { } guard ||
            routes.Package is not { } package || activeRoute is not { } root ||
            !package.SystemGraph(program, root) || !package.CanEnterSystem(capability))
            throw new CoreException("CAPABILITY_DENIED");
        var owner = execution.FrameOwner(capability);
        if ((operation == "system.title-globals" || operation == "system.check-save" && root == package.Title && Depth == 1) &&
            (root != package.Title || Depth != 1 ||
            !package.Index.Resolve(root, out var entry) || entry != owner.Entry))
            throw new CoreException("CAPABILITY_DENIED");
        guard.RequireRoot(this, package, root, dispatch: false);
        var source = operation is "system.check-save" or "system.delete-character" or
            "system.copy-character" or "system.character-no" ||
            operation == "system.add-character" && package.RouteIdentity(root).EventKey == "COM444"
            ? execution.EffectSource(capability) : default;
        if (source != default && operation is ("system.delete-character" or "system.add-character") &&
            package.ExecutedSource(source).Path == RestoreSite.GeneratorPath &&
            (Depth != 2 || !package.MobGeneratorAt(owner.Entry)))
            throw new CoreException("CAPABILITY_DENIED");
        return guard.Apply(operation, owner.Activation, source, args);
    }

    public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId) =>
        InvokeWithOrigins(capability, args, invocationId, default);

    public ServiceResult InvokeWithOrigins(uint capability, ReadOnlySpan<Value> args, ulong invocationId, ArgumentOrigins origins)
    {
        string? operation;
        (IAtomicHost Endpoint, bool CrossesBridge) service;
        lock (gate)
        {
            if (atomicDepth != 0)
            {
                violated = true;
                return new(2, default, Violation);
            }
            if (system.TryGetValue(capability, out operation)) service = (this, true);
            else if (!services.TryGetValue(capability, out service)) return new(1, default, "CAPABILITY_DENIED");
            if (!IsOwner || invocationId == 0 || invocationId != lastInvocation) return new(2, default, Violation);
            if (invocationId == completed)
                return operation == null && lastCapability == capability ? lastResult : new(2, default, Violation);
            if (!running || invocationId < completed) return new(2, default, Violation);
            ++atomicDepth;
            if (service.CrossesBridge) ++bridgeDepth;
            ++epoch;
        }
        ServiceResult result = new(2, default, "HOST_FAULT");
        try
        {
            long before = nativeRequest();
            RouteCounters.RecordParameterPreparation();
            result = operation != null
                ? new(0, ApplySystem(capability, operation, args), "OK")
                : service.Endpoint is IArtEffect display && activeRoute is { } key
                ? display.Present(key, execution.EffectSource(capability), execution.FrameOwner(capability).Activation, args)
                : service.Endpoint is IPinnedEffect pin && !pin.Allows(execution.EffectSource(capability))
                ? new(1, default, "CAPABILITY_DENIED")
                : service.Endpoint is IAtomicHostWithOrigins endpoint
                ? endpoint.InvokeWithOrigins(capability, args, invocationId, origins)
                : service.Endpoint.Invoke(capability, args, invocationId);
            if (nativeRequest() != before || result.State > 2 || result.Code is "WAIT" or "INPUT")
                result = new(2, default, Violation);
        }
        catch (CoreException error) { result = new(2, default, error.Code); }
        finally
        {
            lock (gate)
            {
                if (violated) result = new(2, default, Violation);
                completed = invocationId;
                lastCapability = capability;
                lastResult = result;
                if (service.CrossesBridge) --bridgeDepth;
                --atomicDepth;
            }
        }
        return result;
    }

    internal void Schedule(uint target, ReadOnlySpan<Value> args)
    {
        // Binary services require a checked route and site, never just an ID.
        if (routes.Package != null) throw new CoreException("CAPABILITY_DENIED");
        compat.Dispatch(this, target, args);
    }

    // Leases belong to this session, not to a ThreadStatic. A yielded public ERB
    // retains the parent across thread hops, nested callbacks and scheduler turns.
    internal CompatDispatch.Continuation EnterCompat()
    {
        lock (gate)
        {
            if (atomicDepth != 0 || running || !IsOwner || nativeParent != null)
            {
                violated = true;
                throw new CoreException(Violation);
            }
            var parent = new CompatDispatch.Continuation(this, Waiting?.Key ?? default, nativeRequest());
            ++parents;
            ++epoch;
            return parent;
        }
    }

    internal void LeaveCompat()
    {
        lock (gate) { --parents; ++epoch; }
    }

    internal StackState Stack(uint nativeDepth, bool dynamicOrRef, bool pending, bool stable)
    {
        lock (gate)
            return new(Depth, nativeDepth + parents, bridgeDepth + parents, parents != 0 || execution.HasDispatch,
                dynamicOrRef || !running && execution.HasDynamicFrame, pending, stable && !running && (Depth == 0 || Waiting != null));
    }

    internal bool CommitIfCurrent(ulong expected, Action install)
    {
        lock (gate)
        {
            if (!IsOwner || epoch != expected || running || parents != 0 || atomicDepth != 0) return false;
            install();
            return true;
        }
    }

    internal KojoCheckpoint Capture(in StackState stack, long[] randomState)
    {
        lock (gate)
        {
            var live = Stack(stack.CompatDepth, stack.DynamicOrRef, stack.PendingInput, IsOwner && stack.AtStableWait);
            var decision = new WaitCaptureGuard().CanCapture(live);
            if (!decision.Allowed) throw new CoreException(decision.Code);
            return new(execution.Capture(stack, [.. randomState]), lastInvocation, Route: activeRoute);
        }
    }

    internal Action PrepareRestore(KojoCheckpoint saved, PackageSession? stagedPackage = null)
    {
        if (saved.ContinuationKey() is null || saved.LastInvocation == ulong.MaxValue ||
            saved.Core.Wait.Key.Epoch == ulong.MaxValue) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        foreach (var frame in saved.Core.Frames)
        {
            if (frame is null || frame.Committed.IsDefault) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
            foreach (ulong id in frame.Committed)
                if (id > saved.LastInvocation) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        }
        ulong expected = Epoch;
        ulong next = checked(Math.Max(expected, saved.Core.Wait.Key.Epoch) + 1);
        var restoredProgram = program;
        if (routes.Package != null)
        {
            if (stagedPackage == null || saved.Route is not { } route || stagedPackage.Identity != routes.Package.Identity)
                throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
            restoredProgram = stagedPackage.Enter(route, out var root);
            if (root != saved.Core.Frames[0].Entry) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        }
        else if (saved.Route != null) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
        var staged = new Execution(restoredProgram, this, this, next);
        Step step = staged.Restore(saved.Core, session, next);
        if (step.State != 1) throw new CoreException(step.Code);
        if (stagedPackage != null && (staged.Waiting?.WaitId is PhaseSite.Wait or PhaseSite.SnapshotWait or TitleLoadSite.ManageWait or
            RestoreSite.CharacterWait or RestoreSite.MobWait or RestoreSite.LiveWait or SharpSite.FirstWait or SharpSite.SecondWait or
            >= RefusalSite.First and <= RefusalSite.Last ||
            staged.Waiting?.WaitId == TitleLoadSite.Wait && stagedPackage.TitleWaitAt(step.Cursor, true) ||
            staged.Waiting is { Kind: 3 } button && stagedPackage.ButtonInputAt(step.Cursor, button.DefaultValue.Scalar)))
            throw new CoreException("CHECKPOINT_MIXED_STACK");
        return () =>
        {
            if (!CommitIfCurrent(expected, () =>
            {
                routes.Gate?.Boundary(3);
                if (routes.Package is { } live) live.InstallGraph(stagedPackage!);
                art?.Clear();
                activeRoute = saved.Route;
                program = restoredProgram;
                graphReady = true;
                executionParents = 0;
                execution = staged;
                waitingCursor = step.Cursor;
                epoch = next;
                lastInvocation = completed = Math.Max(lastInvocation, saved.LastInvocation);
                lastCapability = 0;
                lastResult = default;
            })) throw new CoreException("CHECKPOINT_NOT_STABLE");
        };
    }
}
