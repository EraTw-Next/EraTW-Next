#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EraTW.Next.KojoCore;
using static EraTW.Next.GEmuera.PackageReader;

namespace EraTW.Next.GEmuera;

// The W2 verifier takes an immutable graph. Build only a routed entry's static
// closure at run time, and hold its pages until the last frame has returned.
public sealed class PackageSession : IDisposable
{
    private readonly PackageReader reader;
    private readonly Dictionary<uint, BlockLease> held = new();
    private readonly Dictionary<uint, (byte Role, string Name)> symbols = new();
    private readonly Dictionary<uint, Signature> signatures = new();
    private readonly List<Binding> bindings = new();
    private readonly Dictionary<string, string> paths = new(StringComparer.Ordinal);
    private readonly HashSet<uint> formats = new();
    private readonly Queue<NodeRef> pending = new();
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private string location = "";
    private bool disposed;
    public PackageKey Title { get; private set; }
    public PackageIdentity Identity => reader.Identity;
    public long FirstEntryTicks { get; private set; }
    public PackageIndex Index => reader.Index;
    internal PackageSession(PackageReader reader)
    {
        this.reader = reader;
        byte previous = 0;
        byte[] last = [];
        uint domain = 0, scene = 0, title = 0;
        foreach (uint id in reader.Catalog)
        {
            if (reader.Kind(id) == 7) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
            {
                var r = new Cursor(page.Record(n), this);
                uint code = r.U();
                if (reader.Kind(id) == 5)
                {
                    byte role = r.B();
                    var name = r.Take(r.Count());
                    Check(code == symbols.Count + 1 && role is >= 1 and <= 10 &&
                        (role > previous || role == previous && name.SequenceCompareTo(last) > 0));
                    previous = role; last = name.ToArray();
                    string text = String(name);
                    symbols.Add(code, (role, text));
                    if (role == 8) signatures.Add(code, ParseSignature(code, text));
                    if (role == 9) formats.Add(code);
                    if (role == 1 && text == "system") domain = code;
                    if (role == 3 && text == "scene") scene = code;
                    if (role == 4 && text == "SYSTEM_TITLE") title = code;
                }
                else
                {
                    var b = new Binding(code, r.U(), r.U(), r.B(), r.B(), r.H(), r.U(), r.I());
                    Check(code == bindings.Count + 1 && b.Mode is >= 1 and <= 7 && b.Scope is >= 1 and <= 5 &&
                        b.Permission <= 7 && b.Limit >= 0 && signatures.ContainsKey(b.SignatureId));
                    string name = Symbol(b.NameId, 6);
                    Check((b.Mode != 3 || (reader.Caps & 16) != 0) &&
                        reader.Authorize?.Invoke(b, name, signatures[b.SignatureId]) == true, "PACK_CAPABILITY");
                    bindings.Add(b);
                }
                r.End();
            }
        }
        Check(domain != 0 && scene != 0 && title != 0, "PACK_ROUTE");
        Title = new(domain, uint.MaxValue, 0, scene, title, 0);
    }

    private static string String(ReadOnlySpan<byte> bytes)
    {
        Check(!bytes.IsEmpty && !bytes.StartsWith("\uFEFF"u8) && !bytes.Contains((byte)0));
        return Utf8.GetString(bytes);
    }
    private string Symbol(uint id, byte role) => symbols.TryGetValue(id, out var s) && s.Role == role ? s.Name :
        throw new PackageException("PACK_DECODE", $"symbol={id} role={role}");
    private static Signature ParseSignature(uint id, string name)
    {
        static byte TypeOf(string t) => t switch { "Void" => 0, "I64" => 1, "Text" => 2, "Bool" => 3,
            _ => throw new PackageException("PACK_DECODE", "signature") };
        int split = name.IndexOf(")->", StringComparison.Ordinal);
        Check(split >= 1 && name[0] == '(');
        var args = split == 1 ? ImmutableArray<byte>.Empty : name[1..split].Split(',').Select(TypeOf).ToImmutableArray();
        Check(!args.Contains((byte)0));
        return new(id, args, TypeOf(name[(split + 3)..]));
    }
    private void Source(ReadOnlySpan<byte> data)
    {
        var r = new Cursor(data, this);
        string path = Symbol(r.U(), 7);
        var digest = r.Take(32);
        string hex = Hex(digest);
        uint first = r.U(), last = r.U(), occurrence = r.U();
        ulong start = r.L(), end = r.L();
        r.End();
        location = $"source={path}:{first}-{last}";
        Check(!path.Contains('\\') && !path.Contains(':') && path.Split('/').All(p => p is not ("" or "." or "..")) &&
            digest.ContainsAnyExcept((byte)0) && (paths.TryAdd(path, hex) || paths[path] == hex) &&
            first != 0 && first <= last && occurrence != 0 && start < end);
    }
    private void Route(PackageKey key, NodeRef target)
    {
        Symbol(key.Domain, 1); Symbol(key.EventClass, 3); Symbol(key.EventKey, 4);
        if (key.Author != 0) Symbol(key.Author, 2);
        if (key.Variant != 0) Symbol(key.Variant, 5);
        Check(target.Node != 0 && reader.Kind(target.Block) == 1, "PACK_ROUTE");
    }
    private BlockLease Hold(uint id)
    {
        if (held.TryGetValue(id, out var existing)) return existing;
        var first = reader.Acquire(id);
        held.Add(id, first);
        var next = new Queue<uint>();
        reader.EnqueueDependencies(id, next);
        while (next.TryDequeue(out var dep))
        {
            if (held.ContainsKey(dep)) continue;
            held.Add(dep, reader.Acquire(dep));
            reader.EnqueueDependencies(dep, next);
        }
        return first;
    }
    private ReadOnlySpan<byte> Data(DataRef reference, ushort kind)
    {
        Check(reference.Record != 0 && reader.Kind(reference.Block) == kind);
        return Hold(reference.Block).Record(reference.Record);
    }
    internal string VerifyAll()
    {
        using var manifest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (uint id in reader.Catalog)
        {
            if (reader.Kind(id) != 7) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
            {
                var source = page.Record(n);
                Source(source); manifest.AppendData(source);
            }
        }
        var roots = new HashSet<NodeRef>();
        reader.Index.Walk((key, target) => { Route(key, target); roots.Add(target); });
        Check(Index.Resolve(Title, out var entry) && reader.Boot.Contains(entry.Block), "PACK_ROUTE");
        for (uint id = 1; id <= reader.Blocks; ++id)
        {
            ushort kind = reader.Kind(id);
            if (kind == 2) throw new PackageException("PACK_CAPABILITY", $"block={id} no approved compatibility schema");
            if (kind is not (1 or 3)) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
                if (kind == 3) String(page.Record(n)); else pending.Enqueue(new(id, n));
        }
        _ = Graph(roots);
        return Hex(manifest.GetHashAndReset());
    }
    private CoreProgram Graph(IEnumerable<NodeRef> roots)
    {
        var nodes = new Dictionary<NodeRef, Node>();
        while (pending.TryDequeue(out var key))
        {
            if (nodes.ContainsKey(key)) continue;
            location = "";
            try
            {
                Check(reader.Kind(key.Block) == 1);
                var cursor = new Cursor(Hold(key.Block).Record(key.Node), this);
                nodes.Add(key, cursor.DecodeNode());
                cursor.End();
            }
            catch (PackageException e)
            {
                throw new PackageException(e.Code, $"block={key.Block} offset={reader.Offset(key.Block)} record={key.Node} {location}", e);
            }
        }
        foreach (var root in roots)
        {
            if (!nodes.TryGetValue(root, out var node) || node.Entry is not { } entry ||
                !signatures.TryGetValue(entry.SignatureId, out var signature) || !signature.Parameters.IsEmpty)
                throw new PackageException("PACK_ROUTE", $"block={root.Block} record={root.Node} invalid route entry");
        }
        try
        {
            return new(new(Identity.PackageSha256, Identity.HostAbiAndTablesSha256, 0), nodes, roots,
                signatures.Values, bindings, (b, sig) => b == bindings[(int)b.Id - 1] && sig == signatures[b.SignatureId], formats);
        }
        catch (CoreException e) { throw new PackageException("PACK_DECODE", "W2 verifier", e); }
    }

    public CoreProgram Enter(in PackageKey route, out NodeRef entry)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (held.Count != 0) throw new InvalidOperationException("Release the active graph before switching routes");
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (!Index.Resolve(route, out entry)) throw new PackageException("PACK_ROUTE", $"event={route}");
            Route(route, entry);
            if (route == Title)
            {
                Check(reader.Boot.Contains(entry.Block), "PACK_ROUTE");
                foreach (uint id in reader.Boot) Hold(id);
            }
            pending.Enqueue(entry);
            var program = Graph([entry]);
            if (FirstEntryTicks == 0) FirstEntryTicks = Stopwatch.GetTimestamp() - start;
            return program;
        }
        catch { ReleaseGraph(); throw; }
    }
    public void ReleaseGraph()
    {
        foreach (var lease in held.Values) lease.Dispose();
        held.Clear(); pending.Clear(); paths.Clear();
    }
    public void Dispose() { ReleaseGraph(); disposed = true; }

    private ref struct Cursor(ReadOnlySpan<byte> bytes, PackageSession session)
    {
        private ReadOnlySpan<byte> rest = bytes;
        private readonly PackageSession owner = session;
        internal ReadOnlySpan<byte> Take(int n)
        {
            Check((uint)n <= (uint)rest.Length, "PACK_BOUNDS");
            var part = rest[..n]; rest = rest[n..]; return part;
        }
        internal void End() => Check(rest.IsEmpty);
        internal byte B() => Take(1)[0];
        internal ushort H() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        internal uint U() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        internal ulong L() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        internal long I() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        internal int Count(int width = 1)
        {
            uint n = U(); Check(n <= rest.Length / width, "PACK_BOUNDS"); return (int)n;
        }
        private NodeRef Edge()
        {
            var key = new NodeRef(U(), U());
            Check((key.Block == 0) == (key.Node == 0));
            if (key != default) owner.pending.Enqueue(key);
            return key;
        }
        private string Text()
        {
            var data = new DataRef(U(), U());
            return data == default ? "" : String(owner.Data(data, 3));
        }
        private Expr Expression()
        {
            var stack = new Stack<(byte Tag, uint Id, NodeRef Target, int Count, ImmutableArray<Expr>.Builder Args)>();
            Expr value;
            while (true)
            {
                byte tag = B();
                if (tag is 4 or 6 or 7 or 8)
                {
                    uint id = tag switch { 6 => B(), 8 => 0u, _ => U() };
                    NodeRef target = tag == 8 ? Edge() : default;
                    int count = Count();
                    if (count != 0)
                    {
                        // Never reserve an untrusted descendant count at each nesting level.
                        stack.Push((tag, id, target, count, ImmutableArray.CreateBuilder<Expr>(Math.Min(8, count))));
                        continue;
                    }
                    value = Apply(tag, id, target, []);
                }
                else value = tag switch
                {
                    0 => new Literal(default(Value)), 1 => new Literal(Value.I64(I())), 2 => new Literal(Value.String(Text())),
                    3 => new Literal(new Value(3, B(), null)), 5 => new Local(U()),
                    _ => throw new PackageException("PACK_DECODE", "expression tag")
                };
                while (true)
                {
                    if (!stack.TryPeek(out var frame)) return value;
                    frame.Args.Add(value);
                    if (frame.Args.Count != frame.Count) break;
                    stack.Pop();
                    value = Apply(frame.Tag, frame.Id, frame.Target, frame.Args.ToImmutable());
                }
            }
        }
        private static Expr Apply(byte tag, uint id, NodeRef target, ImmutableArray<Expr> args) => tag switch
        {
            4 => new Read(id, args), 6 => new Operator((byte)id, args),
            7 => new Pure(id, args), 8 => new CoreCall(target, args),
            _ => throw new PackageException("PACK_DECODE")
        };
        private ImmutableArray<Expr> Args()
        {
            var result = ImmutableArray.CreateBuilder<Expr>(Count());
            while (result.Count < result.Capacity) result.Add(Expression());
            return result.MoveToImmutable();
        }
        private Template TemplateValue()
        {
            var parts = ImmutableArray.CreateBuilder<Segment>(Count(5));
            while (parts.Count < parts.Capacity)
                parts.Add(B() switch { 1 => new TextSegment(Text()), 2 => new Insert(Expression(), U()),
                    3 => new Style(U()), _ => throw new PackageException("PACK_DECODE", "segment") });
            return new(parts.MoveToImmutable());
        }
        internal Node DecodeNode()
        {
            byte tag = B(), flags = B();
            int count = H();
            Check(tag is >= 1 and <= 7 && flags is 0 or 1 or 3 && count != 0 && count <= rest.Length / 8);
            var origins = ImmutableArray.CreateBuilder<DataRef>(count);
            while (origins.Count < count)
            {
                var source = new DataRef(U(), U());
                owner.Source(owner.Data(source, 7)); origins.Add(source);
            }
            Entry? entry = flags == 0 ? null : new(flags, U(), [.. Take(Count())]);
            Node node;
            switch (tag)
            {
                case 1: node = new Say(TemplateValue(), U(), B(), Edge()); break;
                case 2:
                    var arms = ImmutableArray.CreateBuilder<Arm>(Count(9));
                    while (arms.Count < arms.Capacity) arms.Add(new(Expression(), Edge()));
                    node = new Branch(arms.MoveToImmutable(), Edge()); break;
                case 3:
                    uint site = U();
                    var groups = ImmutableArray.CreateBuilder<Group>(Count(12));
                    while (groups.Count < groups.Capacity) groups.Add(new(U(), Edge()));
                    node = new Pool(site, groups.MoveToImmutable()); break;
                case 4:
                    uint wait = U(); byte kind = B(), timing = B();
                    Check(timing == 0 || (owner.reader.Caps & 8) != 0, "PACK_CAPABILITY");
                    var prompt = TemplateValue(); var deadline = Expression(); var fallback = Expression();
                    var options = ImmutableArray.CreateBuilder<Option>(Count(17));
                    while (options.Count < options.Capacity) options.Add(new(U(), Expression(), TemplateValue(), Edge()));
                    node = new Interact(wait, kind, timing, prompt, deadline, fallback, options.MoveToImmutable(), Edge(), Edge(), Edge(), Edge()); break;
                case 5: node = new Effect(U(), Args(), U(), Edge()); break;
                case 6: node = new Return(B(), Expression(), B()); break;
                case 7: node = new Call(Edge(), Args(), U(), Edge()); break;
                default: throw new PackageException("PACK_DECODE");
            }
            return node with { Entry = entry, Sources = origins.MoveToImmutable() };
        }
    }
}
