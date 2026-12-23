using System.Collections.Immutable;
using EraTW.Next.KojoCore;

internal delegate ServiceResult TestService(uint id, ReadOnlySpan<Value> args, ulong invocation);
internal sealed class TestHost : IAtomicHost, ICorePorts
{
    public TestService? Service;
    public readonly List<Rendered> Output = [];
    public readonly List<Answer> Accepted = [];
    public ulong Invocations;
    public int Draws;
    public ulong NextInvocationId() => ++Invocations;
    public ServiceResult Invoke(uint id, ReadOnlySpan<Value> args, ulong invocation) =>
        Service == null ? throw new InvalidOperationException("Unexpected host invocation") : Service(id, args, invocation);
    public int Draw(uint site, int count)
    {
        if (site != 17 || count != 2) throw new InvalidOperationException("Wrong pool");
        Draws++;
        return 1;
    }
    public void Say(ReadOnlySpan<Rendered> parts, uint style, byte flags)
    {
        foreach (var part in parts) Output.Add(part);
    }
    public void Accept(in Answer answer) => Accepted.Add(answer);
}

internal static class Program
{
    private static readonly NodeRef Root = new(1, 1);
    private static NodeRef At(uint n, uint block = 1) => new(block, n);
    private static Literal N(long n) => new(Value.I64(n));
    private static Literal B(bool b) => new(Value.Bool(b));
    private static Literal T(string s) => new(Value.String(s));
    private static Operator Op(byte op, params Expr[] args) => new(op, [.. args]);
    private static void Assert(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
    private static void Rejected(Action action, string code)
    {
        try { action(); }
        catch (CoreException e) when (e.Code == code) { return; }
        throw new InvalidOperationException($"Expected {code}");
    }
    private static CoreProgram Image(Dictionary<NodeRef, Node> nodes, Signature[] signatures,
        Binding[]? grants = null) => new(new("package", "tables", 3),
        nodes.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with
            { Sources = [new(10, pair.Key.Node)] })), [Root], signatures, grants ?? [],
        (binding, _) => grants != null && grants.Contains(binding));

    private static void Operators()
    {
        Expr fail = Op(6, Op(4, N(1), N(0)), N(0));
        (Expr Expr, Value Expected)[] checks =
        [
            (Op(1, N(long.MaxValue), N(1)), Value.I64(long.MinValue)), (Op(2, N(2), N(7)), Value.I64(-5)),
            (Op(3, N(-3), N(7)), Value.I64(-21)), (Op(4, N(-7), N(3)), Value.I64(-2)),
            (Op(5, N(-7), N(3)), Value.I64(-1)), (Op(6, T("é"), T("e\u0301")), Value.Bool(false)),
            (Op(7, B(true), B(false)), Value.Bool(true)), (Op(8, N(-1), N(0)), Value.Bool(true)),
            (Op(9, N(5), N(5)), Value.Bool(true)), (Op(10, N(2), N(4)), Value.Bool(false)),
            (Op(11, N(5), N(5)), Value.Bool(true)), (Op(12, B(false), fail), Value.Bool(false)),
            (Op(13, B(true), fail), Value.Bool(true)), (Op(14, B(false)), Value.Bool(true)),
            (Op(15, N(2)), Value.I64(-2)),
            (Op(16, Op(6, T("字"), T("字")), Op(23, T(""), T("字\n")), new Pure(1, [])), Value.String("字\n")),
            (Op(17, N(5), N(3)), Value.I64(1)), (Op(18, N(5), N(3)), Value.I64(7)),
            (Op(19, N(5), N(3)), Value.I64(6)), (Op(20, N(0)), Value.I64(-1)),
            (Op(21, N(1), N(65)), Value.I64(2)), (Op(22, N(-9), N(-1)), Value.I64(-1)),
            (Op(21, N(3), N(64)), Value.I64(3))
        ];
        var template = new Template([.. checks.Select(x => new Insert(x.Expr))]);
        var image = Image(new()
        {
            [Root] = new Branch([new(B(true), At(2)), new(fail, At(3))], At(3)),
            [At(2)] = new Say(template, 0, 5, At(3)),
            [At(3)] = new Return(0, new Literal(default(Value)))
        }, [new(1, [], 2)], [new(1, 1, 1, 1, 1, 4)]);
        var host = new TestHost();
        var step = new Execution(image, host, host).Advance(1, Root);
        Assert(step.State == 2 && host.Invocations == 0 && host.Output.Count == checks.Length, "lazy evaluation");
        for (int i = 0; i < checks.Length; i++) Assert(host.Output[i].Value == checks[i].Expected, $"operator case {i}");
    }

    private static void DepthLimit()
    {
        // One procedure Call, then cross-block recursive expression calls. Only
        // the successful continuation may emit the callee's result.
        var recursive = At(1, 2);
        foreach (int depth in new[] { 64, 65 })
        {
            var image = Image(new()
            {
                [Root] = new Call(recursive, [N(depth - 2)], 1, At(2)) { Entry = new(1, 1, [1]) },
                [At(2)] = new Say(new([new Insert(new Local(1))]), 0, 1, At(3)),
                [At(3)] = new Return(1, new Local(1)),
                [recursive] = new Return(3, Op(16, Op(6, new Local(1), N(0)), new Read(1, []),
                    new CoreCall(recursive, [Op(2, new Local(1), N(1))]))) { Entry = new(3, 2, [1]) }
            }, [new(1, [], 1), new(2, [1], 1)], [new(1, 1, 1, 1, 1, 1)]);
            var host = new TestHost();
            var vm = new Execution(image, host, host);
            uint seen = 0;
            host.Service = (_, _, _) => { seen = vm.Depth; return new(0, Value.I64(77), "OK"); };
            var step = vm.Advance(8, Root);
            Assert(vm.Depth == 0, "depth leaked");
            if (depth == 64) Assert(step.State == 2 && step.Result.Scalar == 77 && seen == 64 &&
                host.Output.Single().Value.Scalar == 77, "legal 64th frame");
            else Assert(step.State == 3 && step.Code == "CORE_STACK_LIMIT" && seen == 0 &&
                host.Output.Count == 0 && step.Result == default, "65th frame executed or filled caller");
        }
    }

    private static void Verification()
    {
        var pure = new Entry(3, 1, []);
        var bad = new Dictionary<NodeRef, Node>
        {
            [Root] = new Return(3, new CoreCall(At(1, 2), [])) { Entry = pure },
            [At(1, 2)] = new Branch([new(B(true), At(2, 2))], At(3, 2)) { Entry = pure },
            [At(2, 2)] = new Return(3, N(5)),
            [At(3, 2)] = new Return(3, new Read(1, []))
        };
        Rejected(() => Image(bad, [new(1, [], 1)], [new(1, 1, 1, 7, 1, 1)]), "PACK_DECODE");
        Rejected(() => Image(bad, [new(1, [], 1)]), "CAPABILITY_DENIED");
        bad[At(3, 2)] = new Return(3, Op(6, T("1"), N(1)));
        Rejected(() => Image(bad, [new(1, [], 1)]), "PACK_DECODE");
        bad[At(3, 2)] = new Return(3, N(4));
        bad[At(1, 2)] = bad[At(1, 2)] with { Entry = new(2, 1, []) };
        Rejected(() => Image(bad, [new(1, [], 1)]), "PACK_DECODE");
    }

    private static void WaitAndFrames()
    {
        var wait = new Interact(6, 2, 3, Template.Empty, N(100), N(-1),
            [new(4, N(22), Template.Empty, At(5, 3))], At(5, 3), At(4, 3), At(6, 3), At(4, 3));
        var nodes = new Dictionary<NodeRef, Node>
        {
            [Root] = new Call(At(1, 2), [N(5)], 1, At(2)) { Entry = new(1, 1, [1]) },
            [At(2)] = new Return(1, new Local(1)),
            [At(1, 2)] = new Call(At(1, 3), [], 2, At(2, 2)) { Entry = new(1, 2, [1, 1]) },
            [At(2, 2)] = new Say(new([new Insert(new Local(1)), new Insert(new Local(2))]), 0, 0, At(3, 2)),
            [At(3, 2)] = new Return(1, new Local(2)),
            [At(1, 3)] = new Effect(0, [N(9)], 1, At(2, 3)) { Entry = new(1, 1, [1]) },
            [At(2, 3)] = new Effect(1, [new Local(1)], 0, At(3, 3)),
            [At(3, 3)] = new Pool(17, [new(900, At(6, 3)), new(2, At(4, 3))]),
            [At(4, 3)] = wait,
            [At(5, 3)] = new Return(1, new Local(1)),
            [At(6, 3)] = new Return(1, N(-1))
        };
        CoreProgram Build() => Image(nodes, [new(1, [], 1), new(2, [1], 1), new(3, [1], 0)], [new(1, 1, 3, 4, 1, 4)]);
        var host = new TestHost { Service = (id, args, token) => id == 1 && args[0].Scalar == 9 && token == 1
            ? new(0, default, "OK") : throw new InvalidOperationException("effect order") };
        var vm = new Execution(Build(), host, host);
        var held = vm.Advance(3, Root);
        Assert(held.State == 1 && vm.Depth == 3 && host.Invocations == 1 && host.Draws == 1, "wait depth/effects");
        var stack = new StackState(3, 0, 0, false, false, false, true);
        var checkpoint = vm.Capture(stack, [12, 9]);
        Assert(checkpoint.Frames[2].Committed.Single() == 1 && checkpoint.RandomState[0] == 12, "snapshot");
        Rejected(() => vm.Capture(stack with { CompatDepth = 1 }, []), "CHECKPOINT_MIXED_STACK");
        Rejected(() => vm.Capture(stack with { CompatDepth = 1, BridgeDepth = 2, ForeignContinuation = true, PendingInput = true }, []),
            "CHECKPOINT_MIXED_STACK");
        Assert(vm.RefreshTarget == wait.Refresh && vm.Waiting!.Key == held.Key && vm.Depth == 3 &&
            vm.Capture(stack, []).Frames[1].Locals[0].Scalar == 5,
            "mixed capture changed active VM");
        var cold = new Execution(Build(), host, host);
        var damaged = checkpoint with { Frames = checkpoint.Frames.SetItem(2, checkpoint.Frames[2] with { Destination = 1 }) };
        Assert(cold.Restore(damaged, 3, 2).State == 3 && cold.Depth == 0, "corrupt return target accepted");
        var loaded = cold.Restore(checkpoint, 3, 2);
        Assert(loaded.State == 1 && loaded.Key != held.Key && cold.Depth == 3, "fresh wait");
        var old = new Answer(held.Key, 4, Value.I64(22), 1);
        Assert(cold.Resume(old).Code == "INPUT_STALE" && host.Accepted.Count == 0, "stale button");
        var answer = old with { Key = loaded.Key };
        var done = cold.Resume(answer);
        Assert(done.State == 2 && done.Result == Value.I64(9) && cold.Depth == 0 &&
            host.Output.Select(p => p.Value.Scalar).SequenceEqual(new long[] { 5, 9 }), "parent slots");
        Assert(cold.Resume(answer).Code == "INPUT_STALE" && host.Accepted.Count == 1 &&
            host.Invocations == 1 && host.Draws == 1, "duplicate or replayed effects");
        var expired = vm.Resume(new(held.Key, 0, default, 2));
        Assert(expired.Result == Value.I64(-1) && host.Accepted[^1].Value == Value.I64(-1) &&
            vm.Resume(old).Code == "INPUT_STALE", "expiry consumed twice");
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--probe"]) { Probe.Run(); return 0; }
            if (args is ["--wait-probe"]) { Probe.RunWait(); return 0; }
            Assert(args.Length == 0, "Unknown arguments");
            Operators();
            DepthLimit();
            Verification();
            WaitAndFrames();
            Console.WriteLine("KojoCoreTests: operators, depth, verification, waits and cold frames passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
