using System.Collections.Immutable;

namespace EraTW.Next.KojoCore;

// Resolved kind-1 records. The decoder resolves kind-3 text and kind-7 source references.
public readonly record struct DataRef(uint Block, uint Record);
public sealed record Signature(uint Id, ImmutableArray<byte> Parameters, byte Result, byte Role = 8);
public sealed record Binding(uint Id, uint NameId, uint SignatureId, byte Mode, byte Scope,
    ushort Permission, uint Owner = 0, long Limit = 0);
public sealed record Entry(byte Flags, uint SignatureId, ImmutableArray<byte> LocalTypes);

public abstract record Expr(byte Tag);
public sealed record Literal(Value Value) : Expr(Value.Kind);
public sealed record Read(uint Binding, ImmutableArray<Expr> Args) : Expr(4);
public sealed record Local(uint Slot) : Expr(5);
public sealed record Operator(byte Op, ImmutableArray<Expr> Args) : Expr(6);
public sealed record Pure(uint Binding, ImmutableArray<Expr> Args) : Expr(7);
public sealed record CoreCall(NodeRef Target, ImmutableArray<Expr> Args) : Expr(8);

public abstract record Segment(byte Tag);
public sealed record TextSegment(string Text) : Segment(1);
public sealed record Insert(Expr Value, uint Format = 0) : Segment(2);
public sealed record Style(uint Binding) : Segment(3);
public sealed record Template(ImmutableArray<Segment> Segments)
{
    public static Template Empty { get; } = new([]);
}
public readonly record struct Arm(Expr Test, NodeRef Target);
public readonly record struct Group(uint Id, NodeRef Target);
public readonly record struct Option(uint Id, Expr Value, Template Label, NodeRef Target);

public abstract record Node(byte Tag)
{
    public ImmutableArray<DataRef> Sources { get; init; }
    public Entry? Entry { get; init; }
}
public sealed record Say(Template Template, uint Style, byte OutputFlags, NodeRef Next) : Node(1);
public sealed record Branch(ImmutableArray<Arm> Arms, NodeRef Otherwise) : Node(2);
public sealed record Pool(uint DrawSite, ImmutableArray<Group> Groups) : Node(3);
public sealed record Interact(uint WaitId, byte Kind, byte Timing, Template Prompt, Expr Deadline,
    Expr DefaultValue, ImmutableArray<Option> Options, NodeRef Accepted, NodeRef Retry,
    NodeRef Expired = default, NodeRef Refresh = default) : Node(4);
public sealed record Effect(uint Capability, ImmutableArray<Expr> Args, uint Destination, NodeRef Next) : Node(5);
public sealed record Return(byte Kind, Expr Value, byte Disposition = 255) : Node(6);
public sealed record Call(NodeRef Target, ImmutableArray<Expr> Args, uint Destination, NodeRef Next) : Node(7);
