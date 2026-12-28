using System.Collections.Immutable;

namespace EraTW.Next.KojoCore;

// A continuation belongs to the incoming call. While the child runs, the
// parent's cursor remains on that Call, not on its success edge.
public sealed record FrameSnapshot(NodeRef Entry, NodeRef Cursor, NodeRef Continuation,
    uint Destination, byte ReturnType, uint SignatureId, ImmutableArray<Value> Locals,
    ImmutableArray<ulong> Committed);
public sealed record CoreSnapshot(ProgramIdentity Identity, ImmutableArray<FrameSnapshot> Frames,
    PendingWait Wait, ImmutableArray<long> RandomState);

// The trusted loader keeps the only reference to this one-shot handle. There
// is no operand, route flag or serialized field that can supply a handle.
public sealed class RootInputs(NodeRef entry, ImmutableArray<byte> types)
{
    internal NodeRef Entry { get; } = entry;
    internal ImmutableArray<byte> Types { get; } = types;
    private int consumed;

    public Step Start(Execution execution, ulong session, ReadOnlySpan<Value> values) =>
        execution.StartRoot(session, this, values);

    internal bool Retire() => Interlocked.Exchange(ref consumed, 1) == 0;

    internal bool Initialize(Span<Value> locals, ReadOnlySpan<Value> values)
    {
        if (!Retire() || values.Length != Types.Length || locals.Length < values.Length) return false;
        values.CopyTo(locals);
        for (int i = 0; i < Types.Length; i++)
            if (locals[i].Kind != Types[i] || !CoreProgram.Valid(locals[i])) return false;
        return true;
    }
}

internal sealed class Frame(CoreProgram program, NodeRef entry, NodeRef cursor, NodeRef continuation,
    uint destination, byte returnType, uint signatureId, Value[] locals)
{
    internal readonly CoreProgram Program = program;
    internal bool Dispatched;
    internal readonly NodeRef Entry = entry;
    // Identity only; no host access to locals, continuations or other frames.
    private object? activation;
    internal object Activation => activation ??= new object();
    internal NodeRef Cursor = cursor;
    internal readonly NodeRef Continuation = continuation;
    internal readonly uint Destination = destination;
    internal readonly byte ReturnType = returnType;
    internal readonly uint SignatureId = signatureId;
    internal readonly Value[] Locals = locals;
    internal readonly List<ulong> Committed = [];

    internal static Frame Create(CoreProgram program, NodeRef target, ReadOnlySpan<Value> args,
        NodeRef next = default, uint destination = 0)
    {
        if (program.Nodes[target].Entry is not { } e)
            return new(program, target, target, next, destination, 0, 0, []);
        var locals = new Value[e.LocalTypes.Length];
        args.CopyTo(locals);
        for (int i = args.Length; i < locals.Length; i++)
            locals[i] = e.LocalTypes[i] == 2 ? Value.String("") : new(e.LocalTypes[i], 0, null);
        return new(program, target, target, next, destination, program.SignatureOf(e.SignatureId).Result, e.SignatureId, locals);
    }

    internal FrameSnapshot Capture() => new(Entry, Cursor, Continuation, Destination,
        ReturnType, SignatureId, [.. Locals], [.. Committed]);

    private static void Require(bool ok)
    {
        if (!ok) throw new CoreException("CHECKPOINT_UNKNOWN_FRAME");
    }

    // Construct an isolated stack. No host calls, input commits or re-evaluation.
    internal static List<Frame> Prepare(CoreProgram program, CoreSnapshot saved)
    {
        Require(saved.Identity == program.Identity && !saved.Frames.IsDefaultOrEmpty &&
                saved.Frames.Length <= 64 && !saved.RandomState.IsDefault);
        if (saved.Wait is null) throw new CoreException("CHECKPOINT_NOT_STABLE");
        var result = new List<Frame>(saved.Frames.Length);
        var invoked = new HashSet<ulong>();
        foreach (var item in saved.Frames)
        {
            Require(program.Contains(item.Entry, item.Cursor) && !item.Locals.IsDefault && !item.Committed.IsDefault);
            var layout = program.Nodes[item.Entry].Entry;
            Require(item.SignatureId == (layout?.SignatureId ?? 0) &&
                    item.ReturnType == (layout == null ? 0 : program.SignatureOf(layout.SignatureId).Result) &&
                    item.Locals.Length == (layout?.LocalTypes.Length ?? 0));
            for (int i = 0; i < item.Locals.Length; i++)
                Require(CoreProgram.Valid(item.Locals[i]) && item.Locals[i].Kind == layout!.LocalTypes[i]);
            if (result.Count == 0)
                Require(program.IsRoot(item.Entry) && item.Continuation == default && item.Destination == 0);
            else
                Require(program.Nodes[result[^1].Cursor] is Call call && call.Target == item.Entry &&
                        call.Next == item.Continuation && call.Destination == item.Destination);
            var frame = new Frame(program, item.Entry, item.Cursor, item.Continuation, item.Destination,
                item.ReturnType, item.SignatureId, item.Locals.ToArray());
            foreach (ulong id in item.Committed)
            {
                Require(id != 0 && invoked.Add(id));
                frame.Committed.Add(id);
            }
            result.Add(frame);
        }
        var top = result[^1];
        if (program.Nodes[top.Cursor] is not Interact node) throw new CoreException("CHECKPOINT_NOT_STABLE");
        var wait = saved.Wait;
        var entry = program.Nodes[top.Entry].Entry;
        bool Matches(Expr expression, Value value) => CoreProgram.Valid(value) &&
            program.TypeOf(expression, entry) == value.Kind && (expression is not Literal l || l.Value == value);
        void CheckTemplate(Template template, ImmutableArray<Rendered> parts)
        {
            Require(!parts.IsDefault && parts.Length == template.Segments.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                Require(template.Segments[i] switch
                {
                    TextSegment t => p == new Rendered(1, Value.String(t.Text), 0),
                    Insert v => p.Tag == 2 && p.Symbol == v.Format && Matches(v.Value, p.Value),
                    Style s => p == new Rendered(3, default, s.Binding),
                    _ => false
                });
            }
        }
        Require(program.ValidWait(top.Entry, top.Cursor, wait));
        var fallback = node.DefaultValue;
        if (wait.OneInput)
        {
            Require(wait.DefaultValue.Text is { Length: <= 1 });
            if (fallback is Literal l) fallback = new Literal(PendingWait.FirstCharacter(l.Value));
        }
        Require(wait.Key != default && wait.WaitId == node.WaitId && wait.Kind == node.Kind &&
                wait.Timing == node.Timing && Matches(node.Deadline, wait.Deadline) && wait.Deadline.Scalar >= 0 &&
                Matches(fallback, wait.DefaultValue) && !wait.Options.IsDefault &&
                wait.Options.Length == node.Options.Length);
        CheckTemplate(node.Prompt, wait.Prompt);
        for (int i = 0; i < wait.Options.Length; i++)
        {
            var option = node.Options[i];
            var choice = wait.Options[i];
            Require(option.Id == choice.Id && Matches(option.Value, choice.Value));
            CheckTemplate(option.Label, choice.Label);
        }
        return result;
    }
}
