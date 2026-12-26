using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace EraTW.Next.KojoCore;

public sealed class Execution : IKojoExecution
{
    private readonly CoreProgram rootProgram;
    private CoreProgram program => frames.Count == 0 ? rootProgram : Current.Program;
    private int dispatchDepth;
    public bool HasDispatch => dispatchDepth != 0;
    private readonly IAtomicHost host;
    private readonly ICorePorts ports;
    private List<Frame> frames = [];
    private ulong session, currentEpoch, request;

    public Execution(CoreProgram program, IAtomicHost host, ICorePorts ports, ulong epoch = 1)
    {
        rootProgram = program;
        this.host = host;
        this.ports = ports;
        currentEpoch = epoch;
    }

    private int busy;
    private volatile bool violation;
    private Frame Current => frames[^1];
    public uint Depth => (uint)frames.Count;
    public bool HasDynamicFrame => frames.Any(f => f.Program.DynamicFrames.Contains(f.Entry));
    public (NodeRef Entry, object Activation) FrameOwner(uint capability)
    {
        Require(Depth != 0 && program.Nodes[Current.Cursor] is Effect e && e.Capability == capability,
            "CAPABILITY_DENIED");
        return (Current.Entry, Current.Activation);
    }
    // Resolve only a verified formal on the current static Call. The caller
    // stays parked on that edge until this frame returns or unwinds.
    public (NodeRef Entry, object Activation, byte Mode, long Number) BorrowOwner(uint capability, long formal)
    {
        FrameOwner(capability);
        if (frames.Count < 2 || Current.Dispatched || !program.Loans.TryGetValue(Current.Entry, out var layout) ||
            !layout.TryGetValue(formal, out var bank) || bank.Position == 0 ||
            program.Nodes[frames[^2].Cursor] is not Call edge || edge.Target != Current.Entry ||
            edge.Args[bank.Position - 1] is not Literal selector)
            throw new CoreException("CAPABILITY_DENIED");
        var parent = frames[^2];
        long number = selector.Value.Scalar;
        return (parent.Entry, parent.Activation, program.Loans[parent.Entry][number].Mode, number);
    }
    public DataRef EffectSource(uint capability)
    {
        FrameOwner(capability);
        var sources = program.Nodes[Current.Cursor].Sources;
        Require(!sources.IsDefault && sources.Length == 1, "CAPABILITY_DENIED");
        return sources[0];
    }
    public PendingWait? Waiting { get; private set; }
    // A render tick may inspect this edge but cannot consume or restart the wait.
    public NodeRef RefreshTarget => Waiting == null ? default : ((Interact)program.Nodes[Current.Cursor]).Refresh;
    public byte Disposition { get; private set; } = 255;
    public Exception? LastError { get; private set; }

    private static Step Fault(string code, NodeRef at = default) => new(3, at, default, default, code);
    private Step Suspended() => new(1, Current.Cursor, Waiting!.Key, default, "OK");
    private static void Require(bool ok, string code)
    {
        if (!ok) throw new CoreException(code);
    }
    private void CheckOwner() => Require(!violation, "BRIDGE_ATOMIC_VIOLATION");

    public CoreSnapshot Capture(in StackState stack, ImmutableArray<long> randomState)
    {
        Require(!HasDispatch, "CHECKPOINT_MIXED_STACK");
        var decision = new WaitCaptureGuard().CanCapture(stack with { DynamicOrRef = stack.DynamicOrRef || HasDynamicFrame });
        Require(decision.Allowed, decision.Code);
        Require(stack.CoreDepth == Depth && Depth != 0, "CHECKPOINT_UNKNOWN_FRAME");
        Require(!randomState.IsDefault, "CHECKPOINT_UNSUPPORTED");
        Require(Interlocked.CompareExchange(ref busy, 1, 0) == 0, "CHECKPOINT_NOT_STABLE");
        try
        {
            Require(Waiting != null && stack.CoreDepth == Depth, "CHECKPOINT_NOT_STABLE");
            Require(!frames.Any(f => f.Program.HostFrames.Contains(f.Entry)), "CHECKPOINT_UNSUPPORTED");
            return new(program.Identity, [.. frames.Select(f => f.Capture())], Waiting!, randomState);
        }
        finally { Volatile.Write(ref busy, 0); }
    }

    // Prepare on a detached execution; the owner validates and installs the matching
    // world/RNG, clock and input mailbox at its own epoch-checked commit point.
    public Step Restore(CoreSnapshot snapshot, ulong session, ulong epoch)
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return Fault("CHECKPOINT_NOT_STABLE");
        try
        {
            if (Depth != 0) return Fault("CHECKPOINT_NOT_STABLE");
            var staged = Frame.Prepare(program, snapshot);
            Require(!staged.Any(f => program.DynamicFrames.Contains(f.Entry)), "CHECKPOINT_DYNAMIC_REF");
            Require(!staged.Any(f => program.HostFrames.Contains(f.Entry)), "CHECKPOINT_UNSUPPORTED");
            var previous = snapshot.Wait.Key;
            Require(session != previous.Session || epoch > previous.Epoch, "INPUT_STALE");
            var key = new WaitKey(session, epoch, checked(Math.Max(request, previous.Request) + 1),
                                  checked(previous.Revision + 1));
            var wait = snapshot.Wait with { Key = key };
            // The snapshot already contains the complete local prefix. A
            // successful cold load cannot leave another fresh start available.
            program.Inputs?.Retire();
            this.session = session;
            currentEpoch = epoch;
            request = key.Request;
            frames = staged;
            Waiting = wait;
            LastError = null;
            Disposition = 255;
            return Suspended();
        }
        catch (CoreException ex) { return Fault(ex.Code); }
        catch (OverflowException) { return Fault("CHECKPOINT_UNSUPPORTED"); }
        finally { Volatile.Write(ref busy, 0); }
    }

    public Step Advance(ulong session, NodeRef entry) => Dispatch(session, entry, null);
    public Step Resume(in Answer answer) => Dispatch(answer.Key.Session, default, answer);
    internal Step StartRoot(ulong session, RootInputs inputs, ReadOnlySpan<Value> values) =>
        Dispatch(session, inputs.Entry, null, inputs, values);

    private Step Dispatch(ulong id, NodeRef entry, Answer? answer,
        RootInputs? inputs = null, ReadOnlySpan<Value> values = default)
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
        {
            violation = true;
            return Fault("BRIDGE_ATOMIC_VIOLATION");
        }
        try
        {
            violation = false;
            if (inputs != null && (Depth != 0 || answer != null || !ReferenceEquals(rootProgram.Inputs, inputs)))
                return Fault("CAPABILITY_DENIED", entry);
            if (answer is { } input)
            {
                if (!Accept(input)) return Fault("INPUT_STALE");
            }
            else if (Depth == 0)
            {
                if (!program.IsRoot(entry) || !ReferenceEquals(program.Inputs, inputs))
                    return Fault("CAPABILITY_DENIED", entry);
                var root = Frame.Create(program, entry, []);
                if (inputs != null && !inputs.Initialize(root.Locals, values))
                    return Fault("CAPABILITY_DENIED", entry);
                session = id;
                LastError = null;
                Disposition = 255;
                frames.Add(root);
            }
            else if (id != session || entry != Current.Cursor) return Fault("INPUT_STALE");
            else if (Waiting != null) return Suspended();
            return Run(0);
        }
        catch (Exception ex)
        {
            LastError = ex;
            string code = ex switch
            {
                CoreException fault => fault.Code,
                DivideByZeroException => "DIVIDE_BY_ZERO",
                OverflowException => "ARITHMETIC_OVERFLOW",
                _ => "HOST_FAULT"
            };
            var cursor = Depth == 0 ? entry : Current.Cursor;
            frames.Clear();
            dispatchDepth = 0;
            Waiting = null;
            return Fault(code, cursor);
        }
        finally { Volatile.Write(ref busy, 0); }
    }

    private bool Accept(Answer answer)
    {
        if (Waiting is not { } wait || answer.Key == default || answer.Key != wait.Key ||
            answer.Cause is < 1 or > 3 || wait.ExpiryOnly && answer.Cause != 2 || !CoreProgram.Valid(answer.Value)) return false;
        var node = (Interact)program.Nodes[Current.Cursor];
        var next = node.Accepted;
        if (answer.Cause == 2)
        {
            if ((wait.Timing & 1) == 0 || answer.OptionId != 0 ||
                (answer.Value != default && answer.Value != wait.DefaultValue)) return false;
            answer = answer with { Value = wait.DefaultValue };
            next = node.Expired;
        }
        else if (answer.Cause == 3)
        {
            if (answer.OptionId != 0 || answer.Value != default) return false;
            if (node.Retry != default) next = node.Retry;
        }
        else if (wait.Kind == 2)
        {
            if (answer.OptionId == 0)
            {
                // A submitted non-option retries the explicit path without a result write.
                if (answer.Value.Kind == 0) return false;
                Waiting = null;
                Current.Cursor = node.Retry;
                return true;
            }
            int i = 0;
            while (i < wait.Options.Length && wait.Options[i].Id != answer.OptionId) i++;
            if (i == wait.Options.Length || (answer.Value != default && answer.Value != wait.Options[i].Value))
                return false;
            answer = answer with { Value = wait.Options[i].Value };
            next = node.Options[i].Target;
        }
        else if (answer.OptionId != 0 || answer.Value.Kind != (wait.Kind switch { 1 => 0, 3 => 1, _ => 2 }))
            return false;
        Waiting = null;
        ports.Accept(answer);
        CheckOwner();
        Current.Cursor = next;
        return true;
    }

    private ImmutableArray<Rendered> Render(Template template)
    {
        var parts = ImmutableArray.CreateBuilder<Rendered>(template.Segments.Length);
        foreach (var part in template.Segments)
            parts.Add(part switch
            {
                TextSegment t => new(1, Value.String(t.Text), 0),
                Insert i => new(2, Eval(i.Value), i.Format),
                Style s => new(3, default, s.Binding),
                _ => throw new CoreException("PACK_DECODE")
            });
        return parts.MoveToImmutable();
    }

    private PendingWait Open(Interact w, CoreProgram.SchedulerOp mode = CoreProgram.SchedulerOp.None)
    {
        var prompt = Render(w.Prompt);
        var deadline = Eval(w.Deadline);
        Require(deadline.Scalar >= 0, "INVALID_DEADLINE");
        var fallback = Eval(w.DefaultValue);
        if (mode == CoreProgram.SchedulerOp.OneText)
        {
            fallback = PendingWait.FirstCharacter(fallback);
            Require(CoreProgram.Valid(fallback), "INVALID_TEXT");
        }
        var choices = ImmutableArray.CreateBuilder<Choice>(w.Options.Length);
        foreach (var o in w.Options) choices.Add(new(o.Id, Eval(o.Value), Render(o.Label)));
        request = checked(request + 1);
        return new(new(session, currentEpoch, request, request), w.WaitId, w.Kind, w.Timing,
                   prompt, deadline, fallback, choices.MoveToImmutable())
        {
            NoFocus = mode == CoreProgram.SchedulerOp.NoFocus,
            ExpiryOnly = mode == CoreProgram.SchedulerOp.ExpiryOnly,
            OneInput = mode == CoreProgram.SchedulerOp.OneText
        };
    }

    private Value Invoke(uint id, ReadOnlySpan<Value> args, bool effect, ReadOnlySpan<Expr> expressions)
    {
        var token = ports.NextInvocationId();
        CheckOwner();
        Require(token != 0, "BRIDGE_ATOMIC_VIOLATION");
        var reply = host is IAtomicHostWithOrigins endpoint
            ? endpoint.InvokeWithOrigins(id, args, token, new(expressions))
            : host.Invoke(id, args, token);
        CheckOwner();
        if (reply.State > 2 || reply.Code is "WAIT" or "INPUT") throw new CoreException("BRIDGE_ATOMIC_VIOLATION");
        if (reply.State != 0)
            throw new CoreException(string.IsNullOrEmpty(reply.Code) || reply.Code == "OK"
                ? (reply.State == 1 ? "CAPABILITY_DENIED" : "HOST_FAULT") : reply.Code);
        Require(reply.Code == "OK" && CoreProgram.Valid(reply.Result) &&
                reply.Result.Kind == program.Service(id).Result, "BRIDGE_ATOMIC_VIOLATION");
        if (effect) Current.Committed.Add(token);
        return reply.Result;
    }

    private Value[] Arguments(ImmutableArray<Expr> args)
    {
        var values = new Value[args.Length];
        for (int i = 0; i < args.Length; i++) values[i] = Eval(args[i]);
        return values;
    }

    private void Schedule(Effect effect, bool optional)
    {
        if (ports is not ICoreDispatch routes) throw new CoreException("CAPABILITY_DENIED");
        var signature = program.Service(effect.Capability);
        bool method = signature.Result != 3;
        // Evaluate the key, default and actuals exactly once, in source order.
        var args = Arguments(effect.Args);
        var resolved = routes.ResolveDispatch(args[0].Text!);
        CheckOwner();
        var caller = Current;
        if (resolved is not { } target)
        {
            Require(optional, "CAPABILITY_DENIED");
            if (effect.Destination != 0) caller.Locals[effect.Destination - 1] = method ? args[1] : Value.Bool(false);
            caller.Cursor = effect.Next;
            return;
        }
        Require(target.Program.Identity == rootProgram.Identity && target.Program.MatchesDispatch(target.Entry, signature),
            "CAPABILITY_DENIED");
        Require(Depth < 64, "CORE_STACK_LIMIT");
        var child = Frame.Create(target.Program, target.Entry, args.AsSpan(method ? 2 : 1), effect.Next, effect.Destination);
        child.Dispatched = true;
        frames.Add(child);
        ++dispatchDepth;
    }

    private Step Run(int boundary)
    {
        // Only yield between full statements. A pure coreCall cannot suspend.
        int budget = 4096;
        while (true)
        {
            var f = Current;
            if (boundary == 0 && budget-- == 0) return new(0, f.Cursor, default, default, "OK");
            switch (program.Nodes[f.Cursor])
            {
                case Say s:
                    ports.Say(Render(s.Template).AsSpan(), s.Style, s.OutputFlags);
                    CheckOwner();
                    f.Cursor = s.Next;
                    break;
                case Branch b:
                    var selected = b.Otherwise;
                    foreach (var arm in b.Arms)
                        if (Eval(arm.Test).Scalar != 0) { selected = arm.Target; break; }
                    f.Cursor = selected;
                    break;
                case Pool p:
                    int index = ports.Draw(p.DrawSite, p.Groups.Length);
                    CheckOwner();
                    Require((uint)index < (uint)p.Groups.Length, "HOST_FAULT");
                    f.Cursor = p.Groups[index].Target;
                    break;
                case Interact w:
                    Waiting = Open(w);
                    return Suspended();
                case Effect a:
                    var operation = program.Operation(a.Capability);
                    if (operation is CoreProgram.SchedulerOp.NoFocus or CoreProgram.SchedulerOp.OneText or
                        CoreProgram.SchedulerOp.ExpiryOnly or CoreProgram.SchedulerOp.WaitSettings or CoreProgram.SchedulerOp.MouseSettings)
                    {
                        // Evaluate settings in source order, but publish them only once the
                        // matching wait is ready. No yield or failed deadline can strand a latch.
                        bool configured = operation is CoreProgram.SchedulerOp.WaitSettings or CoreProgram.SchedulerOp.MouseSettings;
                        var settings = configured ? Arguments(a.Args) : null;
                        f.Cursor = a.Next;
                        if (configured)
                        {
                            operation = CoreProgram.SchedulerOp.None;
                            if (program.Nodes[a.Next] is Effect marker)
                            {
                                operation = program.Operation(marker.Capability);
                                f.Cursor = marker.Next;
                            }
                        }
                        var ready = Open((Interact)program.Nodes[f.Cursor], operation);
                        if (settings != null) Invoke(a.Capability, settings, true, a.Args.AsSpan());
                        Waiting = ready;
                        return Suspended();
                    }
                    if (operation is CoreProgram.SchedulerOp.Try or CoreProgram.SchedulerOp.Call)
                    {
                        Schedule(a, operation == CoreProgram.SchedulerOp.Try);
                        break;
                    }
                    Value value = a.Capability == 0 ? Eval(a.Args[0]) : Invoke(a.Capability, Arguments(a.Args), true, a.Args.AsSpan());
                    if (a.Destination != 0) f.Locals[a.Destination - 1] = value;
                    f.Cursor = a.Next;
                    break;
                case Call call:
                    Require(Depth < 64, "CORE_STACK_LIMIT");
                    var args = Arguments(call.Args);
                    // Bank selectors are edge metadata, not values visible to script locals.
                    if (program.Loans.TryGetValue(call.Target, out var layout))
                        foreach (var bank in layout.Values)
                            if (bank.Position != 0) args[bank.Position - 1] = Value.I64(0);
                    frames.Add(Frame.Create(program, call.Target, args, call.Next, call.Destination));
                    break;
                case Return r:
                    var result = Eval(r.Value);
                    Require(f.SignatureId == 0 || f.ReturnType == result.Kind, "PACK_DECODE");
                    frames.RemoveAt(frames.Count - 1);
                    if (frames.Count == boundary)
                    {
                        if (boundary == 0) Disposition = r.Disposition;
                        return new(2, default, default, result, "OK");
                    }
                    if (f.Dispatched)
                    {
                        --dispatchDepth;
                        if (r.Kind != 3) result = Value.Bool(true); // ordinary procedure reports success
                    }
                    var parent = Current;
                    if (f.Destination != 0) parent.Locals[f.Destination - 1] = result;
                    parent.Committed.AddRange(f.Committed);
                    parent.Cursor = f.Continuation;
                    break;
                default: throw new CoreException("PACK_DECODE");
            }
        }
    }

    private Value Eval(Expr root)
    {
        if (root is Literal literal) return literal.Value;
        if (root is Local local) return Current.Locals[local.Slot - 1];
        var stack = new Stack<(Expr Node, int Child, int Start)>();
        var values = new List<Value>();
        stack.Push((root, 0, 0));
        while (stack.TryPop(out var work))
        {
            var (e, child, start) = work;
            if (e is Literal l) { values.Add(l.Value); continue; }
            if (e is Local slot) { values.Add(Current.Locals[slot.Slot - 1]); continue; }
            var args = CoreProgram.Args(e);
            if (child == 0 && e is CoreCall) Require(Depth < 64, "CORE_STACK_LIMIT");
            if (child == 1 && e is Operator op)
            {
                bool flag = values[start].Scalar != 0;
                if ((op.Op == 12 && !flag) || (op.Op == 13 && flag)) continue;
                if (op.Op == 16)
                {
                    values.RemoveAt(start);
                    stack.Push((args[flag ? 1 : 2], 0, start));
                    continue;
                }
            }
            if (child < args.Length)
            {
                stack.Push((e, child + 1, start));
                stack.Push((args[child], 0, values.Count));
                continue;
            }
            var operands = CollectionsMarshal.AsSpan(values)[start..];
            Value value;
            switch (e)
            {
                case Operator o: value = Apply(o.Op, operands); break;
                case Read r: value = Invoke(r.Binding, operands, false, r.Args.AsSpan()); break;
                case Pure p: value = Invoke(p.Binding, operands, false, p.Args.AsSpan()); break;
                case CoreCall c:
                    int boundary = frames.Count;
                    frames.Add(Frame.Create(program, c.Target, operands));
                    value = Run(boundary).Result;
                    break;
                default: throw new CoreException("PACK_DECODE");
            }
            values.RemoveRange(start, args.Length);
            values.Add(value);
        }
        return values[0];
    }

    private static Value Apply(byte op, ReadOnlySpan<Value> a)
    {
        long x = a[0].Scalar, y = a.Length > 1 ? a[1].Scalar : 0;
        // Ordinal equality is byte equality for the validated, strictly encodable strings.
        unchecked
        {
            return op switch
            {
                1 => Value.I64(x + y), 2 => Value.I64(x - y), 3 => Value.I64(x * y),
                4 => Value.I64(x / y), 5 => Value.I64(x % y),
                6 => Value.Bool(a[0] == a[1]), 7 => Value.Bool(a[0] != a[1]),
                8 => Value.Bool(x < y), 9 => Value.Bool(x <= y), 10 => Value.Bool(x > y), 11 => Value.Bool(x >= y),
                12 or 13 => a[1], 14 => Value.Bool(x == 0), 15 => Value.I64(-x),
                17 => Value.I64(x & y), 18 => Value.I64(x | y), 19 => Value.I64(x ^ y), 20 => Value.I64(~x),
                21 => Value.I64(x << (int)(y & 63)), 22 => Value.I64(x >> (int)(y & 63)),
                23 => Value.String(string.Concat(a[0].Text, a[1].Text)),
                _ => throw new CoreException("PACK_DECODE")
            };
        }
    }
}
