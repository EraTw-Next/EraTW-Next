using System.Collections.Immutable;
using EraTW.Next.GEmuera;
using EraTW.Next.KojoCore;

internal static partial class Program
{
    private static void SenderPackages(string abi, string path, string[] bad)
    {
        using var reader = PackageReader.Import(path, abi);
        using var package = reader.OpenSession();
        using var live = reader.OpenSession();
        var ports = new TestHost();
        var session = new KojoSession(12, live.Enter(live.Title, out _), new RouteDispatch(live),
            new CompatDispatch([]), ports, [], () => 1);
        var title = live.Title;
        var inStack = session.Start(new(title.Domain, title.ActorNo, title.Author, title.EventClass,
            title.EventKey, title.Variant));
        Assert(inStack.State == 1 && session.Depth == 3 && live.ActiveSender == null &&
            ports.Output.Count == 0, "in-stack sender started a second root");
        Assert(session.Resume(new(inStack.Key, 0, default, 1)).State == 2 &&
            ports.Output.Select(x => x.Value).SequenceEqual([Value.String("春雪"), Value.I64(-17), Value.I64(219)]),
            "selector fell through, replayed or lost operands");
        int pairs = 0, mixed = 0, relocated = 0;
        package.Index.Walk((key, target) =>
        {
            if (key == package.Title) return;
            ulong epoch = session.Epoch;
            var route = new KojoRoute(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant);
            Assert(session.Start(route).Code == "CAPABILITY_DENIED" && session.Epoch == epoch &&
                session.Depth == 0 && live.ActiveSender == null, "frontend route mutated the live session");
            var program = package.Enter(key, out var entry);
            var sender = package.ActiveSender ?? throw new InvalidOperationException("missing sender");
            Assert(target == entry && sender.Entry == entry && sender.Key == key, "sender identity");
            if (entry.Node != 1) relocated++;
            var host = new TestHost();
            var vm = new Execution(program, host, host);
            Assert(vm.Advance(12, entry).Code == "CAPABILITY_DENIED" && vm.Depth == 0, "ordinary sender start");
            Value[] values;
            if (sender.Site.Line == 194)
            {
                values = [Value.String("春雪"), Value.I64(-17), Value.I64(219)];
                mixed++;
            }
            else
            {
                values = [Value.I64(-17), Value.I64(219)];
                pairs++;
            }
            var step = sender.Inputs.Start(vm, 12, values);
            Assert(step.State == 1 && vm.Depth == 2, "sender wait");
            var done = vm.Resume(new(step.Key, 0, default, 1));
            Assert(done.State == 2 && done.Result == values[^1] &&
                host.Output.Select(v => v.Value).SequenceEqual(values), "wrong sender arguments");
            ExerciseSelected(reader, route, session, ports, sender, values);
            package.ReleaseGraph();
            Assert(package.ActiveSender == null, "sender outlived graph");
        });
        Assert((pairs, mixed) == (27, 7) && relocated != 0, "missing relocated sender");
        foreach (string file in bad)
        {
            try { using var wrong = PackageReader.Import(file, abi); }
            catch (PackageException error) when (error.Code == "PACK_CAPABILITY") { continue; }
            throw new InvalidOperationException("unverified sender accepted: " + Path.GetFileName(file));
        }
        Console.WriteLine($"W4: {pairs + mixed} typed sender routes, {bad.Length} malformed packages refused");
    }

    private static void ExerciseSelected(PackageReader reader, KojoRoute route, KojoSession session,
        TestHost ports, SenderRoot sender, Value[] expected)
    {
        long a = -17, b = 219;
        string text = "春雪";
        var site = sender.Site;
        long Arg(int i) => i == 3 ? a : i == 4 ? b : throw new Exception("unrelated ARG");
        string Args(int i) => site.Line == 194 && i == 2 ? text : throw new Exception("unrelated ARGS");
        W4Sender? Select(NodeRef? child = null, ulong? start = null, string sha = SenderSite.Digest,
                         uint occurrence = 1, uint? line = null) => session.SelectSender(route, child ?? sender.Child,
            (SenderSite.Sender, sha, line ?? site.Line, line ?? site.Line, occurrence, start ?? sender.Start, sender.Stop),
            Arg, Args);
        ports.Output.Clear();
        ulong before = session.Epoch;
        Assert(Select(sha: "bad") == null && Select(occurrence: 2) == null && Select(line: 498) == null,
               "unverified sender source");
        if (site.Line == 194)
        {
            text = "\ud800";
            Assert(Select() == null, "invalid sender text");
            text = "春雪";
        }
        Assert(session.StartSender(Select(sender.Entry)!).Code == "CAPABILITY_DENIED" &&
               session.StartSender(Select(start: sender.Start + 1)!).Code == "CAPABILITY_DENIED" &&
               session.Epoch == before && session.Depth == 0 && ports.Output.Count == 0,
               "bad target or range changed session");
        var stale = Select()!;
        using (session.EnterCompat()) { }
        Assert(session.StartSender(stale).Code == "CAPABILITY_DENIED", "stale sender accepted");
        using var other = reader.OpenSession();
        var restoredPorts = new TestHost();
        var otherSession = new KojoSession(98, other.Enter(other.Title, out _), new RouteDispatch(other),
            new CompatDispatch([]), restoredPorts, [], () => 1);
        var ticket = Select()!;
        Assert(otherSession.StartSender(ticket).Code == "CAPABILITY_DENIED", "foreign sender accepted");
        a = b = 0;
        text = "changed";
        var wait = session.StartSender(ticket);
        Assert(wait.State == 1 && session.Depth == 2 && Select() == null && ports.Output.Count == 0,
               "depth or wait mismatch");
        Assert(session.Continue(wait.Cursor).Key == wait.Key && session.StartSender(ticket).State == 3,
               "continue injected a second sender");
        var stack = session.Stack(0, false, false, true);
        var saved = session.Capture(stack, [42]);
        Assert(saved.Route == sender.Key, "wrong saved sender");
        using (var stage = otherSession.StagePackage()) otherSession.PrepareRestore(saved, stage)();
        var fresh = otherSession.Waiting!.Key;
        Assert(otherSession.Resume(new(wait.Key, 0, default, 1)).Code == "INPUT_STALE" &&
            otherSession.Resume(new(fresh, 0, default, 1)).Result == expected[^1] &&
            restoredPorts.Output.Select(v => v.Value).SequenceEqual(expected), "lost cold sender locals");
        using (session.EnterCompat())
            Rejected(() => session.Capture(stack, [42]), "CHECKPOINT_MIXED_STACK");
        Assert(session.Resume(new(wait.Key, 0, default, 1)).Result == expected[^1] &&
               ports.Output.Select(v => v.Value).SequenceEqual(expected) &&
               session.StartSender(ticket).Code == "CAPABILITY_DENIED", "sender replay or argument drift");
    }

    private static CoreProgram Adapter(RootInputs gate, ImmutableArray<byte> types, bool swapped = false)
    {
        var args = types.Select((_, i) => (Expr)new Local((uint)(i + 1))).ToImmutableArray();
        if (swapped) args = args.SetItem(0, new Local(2));
        uint dest = (uint)types.Length + 1;
        var nodes = new Dictionary<NodeRef, Node>
        {
            [Root] = new Call(At(1, 2), args, dest, At(2)) { Entry = new(1, 1, types.Add(1)) },
            [At(2)] = new Return(1, new Local(dest)),
            [At(1, 2)] = new Interact(1, 1, 0, Template.Empty, new Literal(default), new Literal(default),
                [], At(2, 2), default) { Entry = new(1, 2, types) },
            [At(2, 2)] = new Say(new([.. args.Select(a => new Insert(a))]), 0, 0, At(3, 2)),
            [At(3, 2)] = new Return(1, Op(1, args[^2], args[^1]))
        };
        return new(new("adapter", "tables", 3),
            nodes.Select(p => KeyValuePair.Create(p.Key, p.Value with { Sources = [new(10, p.Key.Node)] })),
            [Root], [new(1, [], 1), new(2, types, 1)], [], null, null, null, [], gate);
    }

    private static void SenderRoots()
    {
        foreach (ImmutableArray<byte> types in new ImmutableArray<byte>[] { [1, 1], [2, 1, 1] })
        {
            var host = new TestHost();
            Value[] actual = types.Length == 2
                ? [Value.I64(-17), Value.I64(42)] : [Value.String("食事"), Value.I64(-17), Value.I64(42)];
            var gate = new RootInputs(Root, types);
            var program = Adapter(gate, types);
            var vm = new Execution(program, host, host);
            Assert(vm.Advance(7, Root).Code == "CAPABILITY_DENIED" && !program.IsDispatchTarget(Root) &&
                new RootInputs(Root, types).Start(vm, 7, actual).Code == "CAPABILITY_DENIED" &&
                vm.Depth == 0, "unprotected route or foreign gate");
            var expected = actual.ToArray();
            var held = gate.Start(vm, 7, actual);
            Array.Clear(actual);
            Assert(held.State == 1 && vm.Depth == 2 && host.Output.Count == 0 &&
                gate.Start(vm, 7, expected).Code == "CAPABILITY_DENIED", "root initialization at nonzero depth");
            var stack = new StackState(2, 0, 0, false, false, false, true);
            Rejected(() => vm.Capture(stack with { CompatDepth = 1 }, []), "CHECKPOINT_MIXED_STACK");
            var snapshot = vm.Capture(stack, [4]);
            Assert(snapshot.Frames[0].Locals.Take(types.Length).SequenceEqual(expected) &&
                   snapshot.Frames[1].Locals.SequenceEqual(expected), "sender to child lost values");
            var coldGate = new RootInputs(Root, types);
            var cold = new Execution(Adapter(coldGate, types), host, host);
            var fresh = cold.Restore(snapshot, 7, 2);
            Assert(fresh.State == 1 && fresh.Key != held.Key &&
                cold.Resume(new(held.Key, 0, default, 1)).Code == "INPUT_STALE", "stale sender generation");
            var done = cold.Resume(new(fresh.Key, 0, default, 1));
            Assert(done.State == 2 && done.Result == Value.I64(25) &&
                   coldGate.Start(cold, 7, expected).Code == "CAPABILITY_DENIED" &&
                   host.Output.Select(x => x.Value).SequenceEqual(expected), "cold sender value replay");
            Assert(vm.Resume(new(held.Key, 0, default, 1)).Result == Value.I64(25) &&
                   gate.Start(vm, 7, expected).Code == "CAPABILITY_DENIED", "reused sender");
            foreach (var invalid in new[] { expected[1..], actual, expected.Append(Value.I64(0)).ToArray() })
            {
                var other = new RootInputs(Root, types);
                var target = new Execution(Adapter(other, types), host, host);
                Assert(other.Start(target, 7, invalid).Code == "CAPABILITY_DENIED" && target.Depth == 0 &&
                       other.Start(target, 7, expected).Code == "CAPABILITY_DENIED",
                       "invalid sender argument count or type");
            }
            Rejected(() => Adapter(new RootInputs(Root, types), types, true), "PACK_DECODE");
            Rejected(() => Adapter(new RootInputs(Root, [1, 2]), types), "PACK_DECODE");
        }
        Console.WriteLine("W4: typed root inputs, argument copy, mixed capture and cold return passed");
    }
}
