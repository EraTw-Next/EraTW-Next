using System.Collections.Immutable;
using System.Text;

namespace EraTW.Next.KojoCore;

// Identity is supplied by the trusted loader, never by a record being checked.
public readonly record struct ProgramIdentity(string Package, string Tables, uint Owner);

public sealed class CoreProgram
{
    internal readonly Dictionary<NodeRef, Node> Nodes = [];
    private readonly Dictionary<uint, Signature> signatures = [];
    private readonly Dictionary<uint, Binding> bindings = [];
    private readonly HashSet<NodeRef> roots = [];
    internal RootInputs? Inputs { get; }
    private readonly Dictionary<uint, string> frameServices = [];
    // Only contiguous entry declarations establish lendable storage. A Call's
    // literal selector is checked against its own entry, never an ancestor ID.
    internal readonly record struct Bank(byte Mode, byte Kind, long Size, long Columns, int Position);
    internal readonly Dictionary<NodeRef, Dictionary<long, Bank>> Loans = [];
    private readonly Dictionary<NodeRef, NodeRef> loanCalls = [];
    internal readonly HashSet<NodeRef> HostFrames = [];
    internal readonly HashSet<NodeRef> DynamicFrames = [];
    private readonly HashSet<(NodeRef Entry, NodeRef Cursor)> reachable = [];
    private readonly HashSet<uint> formats;
    private readonly HashSet<NodeRef> methods = [];
    private readonly HashSet<NodeRef> dispatchRoots = [];
    private readonly Dictionary<(NodeRef Entry, NodeRef Wait), SchedulerOp> waitModes = [];
    internal enum SchedulerOp { None, Try, Call, NoFocus, OneText, ExpiryOnly, WaitSettings, MouseSettings }
    private readonly Dictionary<uint, SchedulerOp> scheduler = [];
    internal SchedulerOp Operation(uint capability) => scheduler.GetValueOrDefault(capability);
    internal bool ValidWait(NodeRef entry, NodeRef cursor, PendingWait wait) =>
        waitModes.TryGetValue((entry, cursor), out var mode) &&
        wait.NoFocus == (mode == SchedulerOp.NoFocus) && wait.ExpiryOnly == (mode == SchedulerOp.ExpiryOnly) &&
        wait.OneInput == (mode == SchedulerOp.OneText);
    public bool IsDispatchTarget(NodeRef key) => Inputs?.Entry != key && (dispatchRoots.Contains(key) || roots.Contains(key)) &&
        !methods.Contains(key) && Nodes[key].Entry is { Flags: 1 } e && signatures[e.SignatureId].Parameters.IsEmpty;

    // A dispatcher is always an effect, even if the resolved method is pure.
    public static bool DispatchSignature(string name, Signature sig)
    {
        if (name is "dispatch.try" or "dispatch.call") return sig.Parameters is [2] && sig.Result == 3;
        if (!name.StartsWith("dispatch.", StringComparison.Ordinal)) return false;
        var tail = name.AsSpan(9);
        if (tail.StartsWith("required_", StringComparison.Ordinal)) tail = tail[9..];
        if (tail.Length < 3 || tail[1] != '.' || tail[0] is not ('i' or 's') ||
            sig.Result != (tail[0] == 'i' ? 1 : 2) || sig.Parameters.Length < 2 ||
            sig.Parameters[0] != 2 || sig.Parameters[1] != sig.Result) return false;
        var args = tail[2..];
        if (args.SequenceEqual("0")) return sig.Parameters.Length == 2;
        if (args.Length > 254 || args.Length != sig.Parameters.Length - 2) return false;
        for (int i = 0; i < args.Length; i++)
            if (args[i] is not ('i' or 's') || sig.Parameters[i + 2] != (args[i] == 'i' ? 1 : 2)) return false;
        return true;
    }

    public bool MatchesDispatch(NodeRef key, Signature call)
    {
        if (call.Result == 3) return IsDispatchTarget(key);
        if (!(dispatchRoots.Contains(key) || roots.Contains(key)) || !methods.Contains(key) ||
            Nodes[key].Entry is not { } entry || call.Parameters.Length < 2) return false;
        var target = signatures[entry.SignatureId];
        return target.Result == call.Result && target.Parameters.AsSpan().SequenceEqual(call.Parameters.AsSpan()[2..]);
    }
    public ProgramIdentity Identity { get; }

    public CoreProgram(ProgramIdentity identity, IEnumerable<KeyValuePair<NodeRef, Node>> nodes,
        IEnumerable<NodeRef> routes, IEnumerable<Signature> signatures, IEnumerable<Binding> bindings,
        Func<Binding, Signature, bool>? authorize = null, IEnumerable<uint>? formatSymbols = null)
        : this(identity, nodes, routes, signatures, bindings, authorize, formatSymbols, null) { }

    public CoreProgram(ProgramIdentity identity, IEnumerable<KeyValuePair<NodeRef, Node>> nodes,
        IEnumerable<NodeRef> routes, IEnumerable<Signature> signatures, IEnumerable<Binding> bindings,
        Func<Binding, Signature, bool>? authorize, IEnumerable<uint>? formatSymbols, Func<Binding, string>? bindingName)
        : this(identity, nodes, routes, signatures, bindings, authorize, formatSymbols, bindingName, []) { }

    public CoreProgram(ProgramIdentity identity, IEnumerable<KeyValuePair<NodeRef, Node>> nodes,
        IEnumerable<NodeRef> routes, IEnumerable<Signature> signatures, IEnumerable<Binding> bindings,
        Func<Binding, Signature, bool>? authorize, IEnumerable<uint>? formatSymbols, Func<Binding, string>? bindingName,
        IEnumerable<NodeRef> dispatchTargets)
        : this(identity, nodes, routes, signatures, bindings, authorize, formatSymbols, bindingName, dispatchTargets, null) { }

    public CoreProgram(ProgramIdentity identity, IEnumerable<KeyValuePair<NodeRef, Node>> nodes,
        IEnumerable<NodeRef> routes, IEnumerable<Signature> signatures, IEnumerable<Binding> bindings,
        Func<Binding, Signature, bool>? authorize, IEnumerable<uint>? formatSymbols, Func<Binding, string>? bindingName,
        IEnumerable<NodeRef> dispatchTargets, RootInputs? inputs)
    {
        Check(!string.IsNullOrEmpty(identity.Package) && !string.IsNullOrEmpty(identity.Tables));
        Identity = identity;
        formats = formatSymbols?.ToHashSet() ?? [];
        foreach (var s in signatures)
        {
            Check(s.Id != 0 && s.Role == 8 && s.Result <= 3 && !s.Parameters.IsDefault &&
                  s.Parameters.All(IsType) && this.signatures.TryAdd(s.Id, s));
        }
        foreach (var b in bindings)
        {
            Check(b.Id != 0 && b.NameId != 0 && b.Mode is >= 1 and <= 7 && b.Scope is >= 1 and <= 5 &&
                  b.Permission <= 7 && b.Limit >= 0 && this.signatures.ContainsKey(b.SignatureId) &&
                  this.bindings.TryAdd(b.Id, b));
            var sig = this.signatures[b.SignatureId];
            if (authorize?.Invoke(b, sig) != true) throw new CoreException("CAPABILITY_DENIED");
            var name = bindingName?.Invoke(b);
            if (name != null && name.StartsWith("frame.", StringComparison.Ordinal))
            {
                Check(b is { Scope: 1, Owner: 0, Limit: 512 or 1000, Mode: 2 or 3 } &&
                      b.Permission == (name.Split('.')[^1] is "get" or "offset" or "range" or "match" or "find" or "last"
                          or "join" or "joinrest" or "qolexists" or "qolvalue" ? 1 : 2));
                frameServices.Add(b.Id, name);
            }
            var op = name switch
            {
                "dispatch.try" => SchedulerOp.Try,
                "dispatch.call" => SchedulerOp.Call,
                string key when key.StartsWith("dispatch.required_", StringComparison.Ordinal) => SchedulerOp.Call,
                string key when key.StartsWith("dispatch.", StringComparison.Ordinal) => SchedulerOp.Try,
                "host.wait_no_focus" => SchedulerOp.NoFocus,
                "host.wait_one_text" => SchedulerOp.OneText,
                "host.wait_expiry_only" => SchedulerOp.ExpiryOnly,
                "host.wait_mouse_options" => SchedulerOp.MouseSettings,
                "host.wait_options" or "host.wait_display" => SchedulerOp.WaitSettings,
                _ => SchedulerOp.None
            };
            if (op == SchedulerOp.None) continue;
            bool valid = op switch
            {
                SchedulerOp.NoFocus or SchedulerOp.OneText or SchedulerOp.ExpiryOnly =>
                    b.Mode == 6 && sig.Parameters.IsEmpty && sig.Result == 0,
                SchedulerOp.MouseSettings => b.Mode == 6 && sig.Result == 0 && sig.Parameters is [1, 2, 1],
                SchedulerOp.WaitSettings => b.Mode == 6 && sig.Result == 0 &&
                    (name == "host.wait_options" ? sig.Parameters is [1, 2] : sig.Parameters is [1]),
                _ => b.Mode == 5 && DispatchSignature(name!, sig)
            };
            if (!valid || b is not { Scope: 1, Owner: 0, Limit: 0, Permission: 4 })
                throw new CoreException("CAPABILITY_DENIED");
            scheduler.Add(b.Id, op);
        }
        foreach (var (key, n) in nodes)
        {
            Check(key.Block != 0 && key.Node != 0 && Nodes.TryAdd(key, n));
            Check(!n.Sources.IsDefaultOrEmpty && n.Sources.Length <= ushort.MaxValue &&
                  n.Sources.All(s => s.Block != 0 && s.Record != 0));
            if (n.Entry is not { } e) continue;
            Check(e.Flags is 1 or 3 && this.signatures.ContainsKey(e.SignatureId));
            var sig = this.signatures[e.SignatureId];
            Check(!e.LocalTypes.IsDefault && e.LocalTypes.All(IsType) &&
                  e.LocalTypes.AsSpan().StartsWith(sig.Parameters.AsSpan()) && (e.Flags == 1 || sig.Result != 0));
        }
        foreach (var route in routes)
        {
            Check(Nodes.ContainsKey(route) && (Nodes[route].Entry is not { } e ||
                  this.signatures[e.SignatureId].Parameters.IsEmpty));
            roots.Add(route);
        }
        foreach (var key in dispatchTargets)
            Check(!roots.Contains(key) && Nodes.TryGetValue(key, out var target) && target.Entry != null && dispatchRoots.Add(key));
        if (inputs != null)
        {
            Inputs = inputs;
            // A protected root is a zero-parameter adapter. Its local prefix is
            // forwarded once in order and its only other slot is the result.
            var types = inputs.Types;
            if (roots.Count != 1 || !roots.Contains(inputs.Entry) || types.IsDefaultOrEmpty ||
                Nodes[inputs.Entry] is not Call { Entry: { Flags: 1 } layout } call)
                throw new CoreException("PACK_DECODE");
            var signature = this.signatures[layout.SignatureId];
            Check(signature.Parameters.IsEmpty && signature.Result <= 1 &&
                  layout.LocalTypes.Length == types.Length + signature.Result &&
                  layout.LocalTypes.AsSpan().StartsWith(types.AsSpan()) && types.All(t => t is 1 or 2) &&
                  call.Destination == (signature.Result == 0 ? 0 : types.Length + 1) &&
                  (signature.Result == 0 || layout.LocalTypes[^1] == 1) && !call.Args.IsDefault &&
                  call.Args.Length >= types.Length && Nodes.GetValueOrDefault(call.Next) is Return tail &&
                  (signature.Result == 0 ? tail.Value is Literal { Value.Kind: 0 } :
                      tail.Value is Local result && result.Slot == call.Destination));
            for (int i = 0; i < call.Args.Length; i++)
                Check(i < types.Length ? call.Args[i] is Local slot && slot.Slot == i + 1 : call.Args[i] is Literal);
        }
        // Verify every entry, not only the routed ones. A pure-to-pure cycle is
        // safe iff each member's full CFG satisfies the same local restrictions.
        var covered = new HashSet<NodeRef>();
        foreach (var (key, n) in Nodes)
            if (n.Entry != null || roots.Contains(key)) VerifyBody(key, n.Entry, covered);
        Check(Nodes.Count > 0 && covered.Count == Nodes.Count);
        foreach (var (site, caller) in loanCalls)
        {
            var call = (Call)Nodes[site];
            foreach (var formal in Loans[call.Target].Values)
            {
                if (formal.Position == 0) continue;
                Check(call.Args[formal.Position - 1] is Literal { Value.Kind: 1 } selector &&
                      Loans.TryGetValue(caller, out var owned) && owned.TryGetValue(selector.Value.Scalar, out var source) &&
                      (source.Kind, source.Size, source.Columns) == (formal.Kind, formal.Size, formal.Columns));
            }
        }
    }

    internal bool IsRoot(NodeRef key) => roots.Contains(key);
    internal bool Contains(NodeRef entry, NodeRef cursor) => reachable.Contains((entry, cursor));
    internal Signature SignatureOf(uint id) => signatures[id];
    internal Signature Service(uint id) => signatures[bindings[id].SignatureId];
    private static bool IsType(byte k) => k is >= 1 and <= 3;
    private static void Check(bool ok)
    {
        if (!ok) throw new CoreException("PACK_DECODE");
    }
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static bool Valid(Value value)
    {
        if (value.Kind == 2)
        {
            if (value.Scalar != 0 || value.Text is null) return false;
            try { Utf8.GetByteCount(value.Text); return true; }
            catch (EncoderFallbackException) { return false; }
        }
        return value.Text is null && (value.Kind switch
        {
            0 => value.Scalar == 0, 1 => true, 3 => value.Scalar is 0 or 1, _ => false
        });
    }

    private Signature Target(NodeRef key, bool pure)
    {
        if (Inputs?.Entry == key || !Nodes.TryGetValue(key, out var node) || node.Entry is not { } e || (pure && e.Flags != 3))
            throw new CoreException("PACK_DECODE");
        return signatures[e.SignatureId];
    }

    private Binding Require(uint id, int permission)
    {
        if (!bindings.TryGetValue(id, out var b) || (b.Permission & permission) == 0)
            throw new CoreException("CAPABILITY_DENIED");
        return b;
    }

    private static byte Slot(Entry? entry, uint slot)
    {
        if (entry is null || slot == 0 || slot > entry.LocalTypes.Length) throw new CoreException("PACK_DECODE");
        return entry.LocalTypes[(int)slot - 1];
    }

    private static byte OpType(byte op, ReadOnlySpan<byte> a)
    {
        Check(op is >= 1 and <= 23 && a.Length == (op is 14 or 15 or 20 ? 1 : op == 16 ? 3 : 2));
        switch (op)
        {
            case 6 or 7: Check(IsType(a[0]) && a[0] == a[1]); return 3;
            case 12 or 13: Check(a[0] == 3 && a[1] == 3); return 3;
            case 14: Check(a[0] == 3); return 3;
            case 16: Check(a[0] == 3 && IsType(a[1]) && a[1] == a[2]); return a[1];
            case 23: Check(a[0] == 2 && a[1] == 2); return 2;
            default:
                Check(a[0] == 1 && (a.Length == 1 || a[1] == 1));
                return op is >= 8 and <= 11 ? (byte)3 : (byte)1;
        }
    }

    internal static ImmutableArray<Expr> Args(Expr e) => e switch
    {
        Operator o => o.Args, Read r => r.Args, Pure p => p.Args, CoreCall c => c.Args,
        _ => []
    };

    // No CLR recursion on the prefix tree. Both lazy branches are checked here,
    // even though only the selected arm will run.
    internal byte TypeOf(Expr root, Entry? entry)
    {
        var pending = new Stack<(Expr, bool)>();
        var values = new List<byte>();
        pending.Push((root, false));
        while (pending.TryPop(out var item))
        {
            var (e, done) = item;
            var args = Args(e);
            Check(!args.IsDefault);
            if (!done && args.Length != 0)
            {
                pending.Push((e, true));
                for (int i = args.Length - 1; i >= 0; i--) pending.Push((args[i], false));
                continue;
            }
            int start = values.Count - args.Length;
            var types = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values)[start..];
            byte kind;
            switch (e)
            {
                case Literal l when e.Tag == l.Value.Kind && Valid(l.Value): kind = l.Value.Kind; break;
                case Local l when e.Tag == 5: kind = Slot(entry, l.Slot); break;
                case Operator o when e.Tag == 6: kind = OpType(o.Op, types); break;
                case Read { Tag: 4 } or Pure { Tag: 7 } or CoreCall { Tag: 8 }:
                    Signature sig;
                    if (e is CoreCall c) sig = Target(c.Target, true);
                    else
                    {
                        var b = e is Read r ? Require(r.Binding, 1) : Require(((Pure)e).Binding, 4);
                        Check(b.Mode == 1);
                        sig = signatures[b.SignatureId];
                    }
                    Check(sig.Result != 0 && types.SequenceEqual(sig.Parameters.AsSpan()));
                    kind = sig.Result;
                    break;
                default: throw new CoreException("PACK_DECODE");
            }
            values.RemoveRange(start, args.Length);
            values.Add(kind);
        }
        return values[0];
    }

    private void VerifyBody(NodeRef root, Entry? entry, HashSet<NodeRef> covered)
    {
        bool pure = entry?.Flags == 3;
        byte? result = entry == null ? null : signatures[entry.SignatureId].Result;
        bool? methodReturn = null;
        Dictionary<long, (byte Mode, byte Kind, long Size)>? banks = null;
        var work = new Stack<NodeRef>();
        void Edge(NodeRef key, SchedulerOp mode = SchedulerOp.None)
        {
            Check(Nodes.TryGetValue(key, out var next));
            if (mode != SchedulerOp.None) Check(next is Interact);
            if (next is Interact w)
            {
                if (mode == SchedulerOp.ExpiryOnly) Check(w is { Kind: 1, Timing: 1 });
                if (mode == SchedulerOp.OneText) Check(w is { Kind: 4, Timing: 1 });
                // A second path must not bypass a mode or make a checkpoint ambiguous.
                Check(waitModes.TryAdd((root, key), mode) || waitModes[(root, key)] == mode);
            }
            if (reachable.Add((root, key))) work.Push(key);
        }
        void Invoke(Signature sig, ImmutableArray<Expr> args, uint destination)
        {
            Check(!args.IsDefault && args.Length == sig.Parameters.Length);
            for (int i = 0; i < args.Length; i++) Check(TypeOf(args[i], entry) == sig.Parameters[i]);
            Check(destination == 0 || Slot(entry, destination) == sig.Result);
        }
        void StyleId(uint id) => Check(Require(id, 4).Mode == 6 && Operation(id) == SchedulerOp.None);
        void TemplateOf(Template template)
        {
            Check(!template.Segments.IsDefault);
            foreach (var part in template.Segments)
                switch (part)
                {
                    case TextSegment { Tag: 1 } t: Check(Valid(Value.String(t.Text))); break;
                    case Insert { Tag: 2 } i:
                        Check(TypeOf(i.Value, entry) != 0 && (i.Format == 0 || formats.Contains(i.Format))); break;
                    case Style { Tag: 3 } s: StyleId(s.Binding); break;
                    default: throw new CoreException("PACK_DECODE");
                }
        }
        NodeRef declaration = root;
        Edge(root);
        while (work.TryPop(out var key))
        {
            Check(covered.Add(key)); // an ordinary edge cannot borrow another frame
            var node = Nodes[key];
            switch (node)
            {
                case Say { Tag: 1 } s when !pure:
                    Check(s.OutputFlags <= 7);
                    if (s.Style != 0) StyleId(s.Style);
                    TemplateOf(s.Template); Edge(s.Next); break;
                case Branch { Tag: 2 } b:
                    Check(!b.Arms.IsDefault);
                    foreach (var arm in b.Arms) { Check(TypeOf(arm.Test, entry) == 3); Edge(arm.Target); }
                    Edge(b.Otherwise); break;
                case Pool { Tag: 3 } p when !pure:
                    Check(p.DrawSite != 0 && !p.Groups.IsDefaultOrEmpty);
                    var groups = new HashSet<uint>();
                    foreach (var g in p.Groups) { Check(groups.Add(g.Id)); Edge(g.Target); }
                    break;
                case Interact { Tag: 4 } w when !pure:
                    Check(w.WaitId != 0 && w.Kind is >= 1 and <= 4 && w.Timing <= 3 && !w.Options.IsDefault);
                    TemplateOf(w.Prompt);
                    bool timed = (w.Timing & 1) != 0;
                    var deadline = TypeOf(w.Deadline, entry);
                    Check((timed ? deadline == 1 : deadline == 0 || w.Timing == 2 && deadline == 1) &&
                          w.Deadline is not Literal { Value.Scalar: < 0 });
                    var fallback = TypeOf(w.DefaultValue, entry);
                    Check(fallback == 0 || w.Kind == 2 || (w.Kind == 3 && fallback == 1) || (w.Kind == 4 && fallback == 2));
                    Check(!timed || w.Kind == 1 || fallback != 0);
                    Check((w.Kind == 2) == (w.Options.Length > 0));
                    var options = new HashSet<uint>();
                    foreach (var o in w.Options)
                    {
                        Check(o.Id != 0 && options.Add(o.Id) && TypeOf(o.Value, entry) != 0);
                        TemplateOf(o.Label); Edge(o.Target);
                    }
                    if (w.Kind != 2 || w.Accepted != default) Edge(w.Accepted);
                    if (w.Kind == 2 || w.Retry != default) Edge(w.Retry);
                    if (timed) Edge(w.Expired); else Check(w.Expired == default);
                    if ((w.Timing & 2) != 0) Edge(w.Refresh); else Check(w.Refresh == default);
                    break;
                case Effect { Tag: 5, Capability: 0 } a:
                    Check(!a.Args.IsDefault && a.Args.Length == 1 && Slot(entry, a.Destination) == TypeOf(a.Args[0], entry));
                    Edge(a.Next); break;
                case Effect { Tag: 5 } a when !pure:
                    if (!bindings.TryGetValue(a.Capability, out var binding) || binding.Mode == 1 ||
                        binding.Mode == 5 && Operation(a.Capability) is not (SchedulerOp.Try or SchedulerOp.Call))
                        throw new CoreException("CAPABILITY_DENIED");
                    Invoke(Service(a.Capability), a.Args, a.Destination);
                    if (frameServices.TryGetValue(a.Capability, out var service))
                    {
                        if (entry == null || a.Args.Length < 3 || a.Args[0] is not Literal id || a.Args[1] is not Literal length)
                            throw new CoreException("CAPABILITY_DENIED");
                        long number = id.Value.Scalar, size = length.Value.Scalar;
                        var parts = service.Split('.');
                        Check(parts.Length == 4 && parts[2] is "s" or "i");
                        byte kind = parts[2] == "s" ? (byte)2 : (byte)1;
                        Check(number is >= 1 and <= 512 && size >= 1 && size <= binding.Limit &&
                              (number > 2 || binding.Mode == 3 && number == kind));
                        banks ??= [];
                        var shape = (binding.Mode, kind, size);
                        Check(banks.TryAdd(number, shape) || banks[number] == shape);
                        if (parts[3] is "lend" or "bind")
                        {
                            Check(key == declaration && binding.Limit == 1000 && a.Destination == 0 &&
                                  Service(a.Capability) is { Parameters: [1, 1, 1, 1], Result: 0 } &&
                                  a.Args is [_, _, Literal, Literal]);
                            long columns = ((Literal)a.Args[2]).Value.Scalar;
                            long position = ((Literal)a.Args[3]).Value.Scalar;
                            Check(columns == 0 || kind == 1 && columns > 0 && size % columns == 0);
                            if (!Loans.TryGetValue(root, out var owned)) Loans.Add(root, owned = []);
                            if (parts[3] == "bind")
                            {
                                var parameters = signatures[entry.SignatureId].Parameters;
                                Check(!roots.Contains(root) && !dispatchRoots.Contains(root) && binding.Mode == 2 &&
                                      number > 2 && position > 0 && position <= parameters.Length &&
                                      parameters[(int)position - 1] == 1 && owned.Values.All(x => x.Position != position));
                            }
                            else Check(position == 0);
                            Check(owned.TryAdd(number, new(binding.Mode, kind, size, columns, (int)position)));
                            declaration = a.Next;
                        }
                        else if (parts[3] == "offset")
                        {
                            Check(kind == 1 && a.Args is [_, _, Literal width, _, _] &&
                                  width.Value.Scalar > 0 && size % width.Value.Scalar == 0 &&
                                  (!Loans.TryGetValue(root, out var declared) || !declared.TryGetValue(number, out var bank) ||
                                   bank.Columns == width.Value.Scalar));
                        }
                        else if (parts[3] == "range")
                        {
                            Check(a.Args.Length == 6);
                            for (int j = 2; j <= 3; ++j)
                                if (a.Args[j] is Literal bound) Check(bound.Value.Scalar >= 0 && bound.Value.Scalar <= size);
                            if (a.Args[5] is Literal head) Check(head.Value.Scalar >= 0 && head.Value.Scalar < size);
                        }
                        else if (parts[3] is "match" or "find" or "last")
                            Check(a.Args.Length == 4 && a.Args[2] is not Literal);
                        else if (parts[3] is "join" or "joinrest")
                        {
                            var signature = Service(a.Capability);
                            Check(signature.Result == 2 && (parts[3] == "join"
                                ? signature.Parameters is [1, 1, 2, 1, 1] : signature.Parameters is [1, 1, 2, 1]));
                            Check(!Loans.TryGetValue(root, out var available) ||
                                  !available.TryGetValue(number, out var vector) || vector.Columns == 0);
                            long remaining = size;
                            for (int j = 3; j < a.Args.Length; j++)
                                if (a.Args[j] is Literal bound)
                                {
                                    Check(bound.Value.Scalar >= 0 && bound.Value.Scalar <= remaining);
                                    remaining -= bound.Value.Scalar;
                                }
                        }
                        else if (parts[3] == "captures")
                        {
                            if (number <= 2 || kind != 2 || binding is not { Mode: 3, Permission: 2, Limit: 1000 } ||
                                Service(a.Capability) is not { Parameters: [1, 1, 1, 2, 2], Result: 1 } ||
                                a.Args is not [_, _, Literal counter, _, Literal])
                                throw new CoreException("CAPABILITY_DENIED");
                            long counterBank = counter.Value.Scalar;
                            var scalar = (binding.Mode, (byte)1, 1L);
                            Check(counterBank is > 2 and <= 512 && counterBank != number &&
                                  (banks.TryAdd(counterBank, scalar) || banks[counterBank] == scalar));
                        }
                        else if (parts[3] == "msort")
                        {
                            if (binding is not { Mode: 2 or 3, Permission: 2, Limit: 1000 } ||
                                Service(a.Capability) is not { Parameters: [1, 1, 1], Result: 1 } ||
                                a.Args is not [_, _, Literal keys]) throw new CoreException("CAPABILITY_DENIED");
                            long other = keys.Value.Scalar;
                            var keyShape = (binding.Mode, (byte)1, size);
                            Check(number is > 2 and < 512 && other is > 2 and < 512 && other != number &&
                                  (banks.TryAdd(other, keyShape) || banks[other] == keyShape));
                            // Both vectors may have been lent, never borrowed.
                            if (Loans.TryGetValue(root, out var owned))
                                Check((!owned.TryGetValue(number, out var values) || values is { Position: 0, Columns: 0 }) &&
                                      (!owned.TryGetValue(other, out var source) || source is { Position: 0, Columns: 0 }));
                        }
                        else if (parts[3] is "sort" or "sortrest")
                        {
                            var signature = Service(a.Capability);
                            Check(binding is { Permission: 2, Limit: 1000 } && signature.Result == 0 &&
                                  a.Destination == 0 && a.Args[2] is Literal { Value.Scalar: 0 or 1 } &&
                                  (parts[3] == "sort" ? signature.Parameters is [1, 1, 1, 1, 1]
                                                      : signature.Parameters is [1, 1, 1, 1]));
                            Check(!Loans.TryGetValue(root, out var available) ||
                                  !available.TryGetValue(number, out var vector) || vector.Columns == 0);
                        }
                        else if (parts[3] == "remove")
                            // E validates the pair after narrowing; zero count has no cell access.
                            Check(binding.Permission == 2 && a.Args.Length == 4 && a.Destination == 0 &&
                                  Service(a.Capability).Parameters is [1, 1, 1, 1]);
                        else if (parts[3] == "qolsort")
                        {
                            if (kind != 1 || binding is not { Mode: 2, Permission: 2, Limit: 1000 } ||
                                a.Sources.Length != 1 || a.Args is not [_, _, Literal { Value.Scalar: 0 },
                                    Literal keys, Literal keySize, Literal keyMode,
                                    Literal links, Literal linkSize, Literal linkMode, _, _] ||
                                keys.Value.Scalar == links.Value.Scalar || !Loans.TryGetValue(root, out var layout) ||
                                !layout.TryGetValue(number, out var list) || list.Position == 0 || list.Columns != 0)
                                throw new CoreException("CAPABILITY_DENIED");
                            void Vector(long id, long length, long mode, byte element)
                            {
                                Check(id is > 2 and <= 512 && length is >= 1 and <= 1000 && mode is 2 or 3 &&
                                    !layout.ContainsKey(id));
                                var vector = ((byte)mode, element, length);
                                Check(banks.TryAdd(id, vector) || banks[id] == vector);
                            }
                            Vector(keys.Value.Scalar, keySize.Value.Scalar, keyMode.Value.Scalar, 1);
                            Vector(links.Value.Scalar, linkSize.Value.Scalar, linkMode.Value.Scalar, 2);
                        }
                        else if (parts[3] is "qolexists" or "qolvalue")
                            Check(number > 2 && size == 1 && kind == 2 && binding.Limit == 1000 &&
                                  a.Args is [_, _, Literal { Value.Scalar: 0 }] && a.Sources.Length == 1);
                        else if (parts[3] is "postinc" or "postdec")
                            Check(number > 2 && size == 1 && kind == 1 && a.Args[2] is Literal { Value.Scalar: 0 });
                        else if (a.Args[2] is Literal { Value.Kind: 1 } index)
                            Check(index.Value.Scalar >= 0 && index.Value.Scalar < size);
                        if (service.EndsWith(".fill", StringComparison.Ordinal))
                            Check(a.Args is [_, _, Literal start, Literal count, _] && count.Value.Scalar > 0 &&
                                  count.Value.Scalar <= size - start.Value.Scalar);
                        HostFrames.Add(root);
                        if (binding.Mode == 2) DynamicFrames.Add(root);
                    }
                    else Require(a.Capability, binding.Mode is 2 or 3 ? 2 : 4);
                    var operation = Operation(a.Capability);
                    if (operation is SchedulerOp.WaitSettings or SchedulerOp.MouseSettings)
                    {
                        var next = Nodes.GetValueOrDefault(a.Next);
                        bool noFocus = false;
                        if (next is Effect marker && Operation(marker.Capability) is SchedulerOp.NoFocus or SchedulerOp.OneText)
                        {
                            noFocus = Operation(marker.Capability) == SchedulerOp.NoFocus;
                            next = Nodes.GetValueOrDefault(marker.Next);
                        }
                        if (next is not Interact { Kind: 2 or 3 or 4, Timing: 1 } input ||
                            operation == SchedulerOp.MouseSettings && (!noFocus || input.Kind != 4))
                            throw new CoreException("CAPABILITY_DENIED");
                    }
                    Edge(a.Next, operation is SchedulerOp.NoFocus or SchedulerOp.OneText or SchedulerOp.ExpiryOnly
                        ? operation : SchedulerOp.None); break;
                case Return { Tag: 6 } r:
                    methodReturn ??= r.Kind == 3;
                    Check(methodReturn == (r.Kind == 3));
                    if (r.Kind == 3) methods.Add(root);
                    var type = TypeOf(r.Value, entry);
                    Check((r.Kind <= 2 ? type == r.Kind : r.Kind == 3 && type != 0) &&
                          (r.Disposition <= 3 || r.Disposition == 255));
                    result ??= type;
                    Check(type == result); break;
                case Call { Tag: 7 } c:
                    Invoke(Target(c.Target, pure), c.Args, c.Destination);
                    if (Nodes[c.Target] is Effect first && frameServices.TryGetValue(first.Capability, out var firstService)
                        && firstService.Split('.')[^1] is "bind" or "lend") loanCalls.Add(key, root);
                    Edge(c.Next); break;
                default: throw new CoreException("PACK_DECODE");
            }
        }
    }
}
