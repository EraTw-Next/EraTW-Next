using System.Collections.Immutable;
using EraTW.Next.KojoCore;
using EraTW.Next.GEmuera;

internal delegate ServiceResult TestService(uint id, ReadOnlySpan<Value> args, ulong invocation);
internal sealed class TestHost : IAtomicHost, ICorePorts, ICoreDispatch
{
    public TestService? Service;
    public Func<string, (CoreProgram Program, NodeRef Entry)?>? Resolve;
    public (CoreProgram Program, NodeRef Entry)? ResolveDispatch(string name) =>
        Resolve is null ? throw new InvalidOperationException("unexpected dispatch") : Resolve(name);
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

internal static partial class Program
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

    private sealed class PatternProbe : IAtomicHostWithOrigins
    {
        public readonly PatternCache Cache = new();
        public ServiceResult Invoke(uint id, ReadOnlySpan<Value> args, ulong invocation) =>
            throw new InvalidOperationException("missing expression origins");
        public ServiceResult InvokeWithOrigins(uint id, ReadOnlySpan<Value> args, ulong invocation,
            ArgumentOrigins origins)
        {
            Assert(args is [{ Kind: 2 }, { Kind: 2 }] && origins.IsLiteral(0) &&
                !origins.IsLiteral(-1) && !origins.IsLiteral(2), "incorrect operand tags");
            var regex = Cache.Get(args[1].Text!, origins.IsLiteral(1));
            return new(0, Value.I64(regex.Matches(args[0].Text!).Count), "OK");
        }
    }

    private static void PatternOrigins()
    {
        var grant = new Binding(1, 1, 2, 1, 1, 4);
        var probe = new PatternProbe();
        var both = Op(1, new Pure(1, [T("snow"), T("^s")]),
            new Pure(1, [T("snow"), Op(23, T("^"), T("s"))]));
        var program = Image(new()
        {
            [Root] = new Return(1, Op(16, B(true), both, new Pure(1, [T("snow"), T("[")])))
                { Entry = new(1, 1, []) }
        }, [new(1, [], 1), new(2, [2, 2], 1)], [grant]);
        var route = new KojoRoute(1, uint.MaxValue, 0, 2, 3, 0);
        var owner = new KojoSession(1, program, new RouteDispatch([new(route, Root)]),
            new CompatDispatch([]), new TestHost(), [new(grant, probe)], () => 1);
        for (int i = 0; i < 2; ++i)
            Assert(owner.Start(route).Result == Value.I64(2), "pattern route failed");
        Assert(probe.Cache.Snapshot() is { ConstantRequests: 2, ConstantHits: 1, ConstantRegexConstructions: 1,
            DynamicRequests: 2, DynamicHits: 2, DynamicRegexConstructions: 0 }, "literal and dynamic cache counts");
    }

    private static void ExecutionSlices()
    {
        var counter = new Local(1);
        var image = Image(new()
        {
            [Root] = new Effect(0, [N(0)], 1, At(2)) { Entry = new(1, 1, [1]) },
            [At(2)] = new Effect(0, [Op(1, counter, N(1))], 1, At(3)),
            [At(3)] = new Branch([new(Op(6, counter, N(5000)), At(4)),
                new(Op(6, counter, N(10000)), At(5))], At(2)),
            [At(4)] = new Interact(7, 1, 0, Template.Empty, new Literal(default(Value)),
                new Literal(default(Value)), [], At(2), default),
            [At(5)] = new Return(1, counter)
        }, [new(1, [], 1)]);
        var route = new KojoRoute(1, uint.MaxValue, 0, 2, 3, 0);
        var host = new TestHost();
        var owner = new KojoSession(1, image, new RouteDispatch([new(route, Root)]),
            new CompatDispatch([]), host, [], () => 1);
        int slices = 0;
        bool Stop() => ++slices > 4;
        var start = owner.Start(route);
        Assert(start.State == 0 && owner.Depth == 1 && owner.Waiting == null, "lost the first slice");
        try { owner.ToBoundary(start, static () => true); throw new InvalidOperationException("ignored stop"); }
        catch (OperationCanceledException) { }
        var wait = owner.ToBoundary(start, Stop);
        Assert(slices == 2 && wait.State == 1 && wait.Key == owner.Waiting?.Key &&
            host.Accepted.Count == 0, "passed or replayed the player wait");
        var done = owner.ToBoundary(owner.Resume(new(wait.Key, 0, default, 1)), Stop);
        Assert(slices == 4 && done.State == 2 && done.Result == Value.I64(10000) &&
            owner.Depth == 0 && host.Accepted.Count == 1, "resumed the wrong execution slice");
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

    private static void ButtonSources()
    {
        const string root = "ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_";
        const string daily = "fb5ceca827c09abd9de0e74e42869a7426805bc5b07d7e3bd7fe2a16f77c314e";
        const string events = "ef0eeb7ec3386787ea3a40a5361e9715ba23877bf4e59d73eee9684f3504c157";
        (uint Line, ulong Start, ulong Stop, long Default)[] pins = [
            (72, 3926, 3941, 0), (458, 26123, 26138, 0), (824, 52266, 52281, 0),
            (974, 52814, 52832, 1), (1158, 67202, 67223, 1), (1324, 79918, 79939, 0),
            (2030, 126914, 126931, 1), (2595, 170879, 170896, 1), (3030, 208304, 208323, 1),
            (4075, 284802, 284819, 1)];
        foreach (var (line, start, stop, fallback) in pins)
        {
            var path = root + (line <= 824 ? "日常系.ERB" : "事件系.ERB");
            var digest = line <= 824 ? daily : events;
            var source = (path, digest, line, line, 1u, start, stop);
            Assert(PackageSession.ButtonInputSource(source, fallback) &&
                !PackageSession.ButtonInputSource(source, 1 - fallback) &&
                !PackageSession.ButtonInputSource((path, digest, line, line, 2u, start, stop), fallback) &&
                !PackageSession.ButtonInputSource((path, digest, line, line, 1u, start, stop + 1), fallback) &&
                !PackageSession.ButtonInputSource((path, digest + "0", line, line, 1u, start, stop), fallback),
                $"K59 source {line}");
        }
    }

    private static void RunProcedureResults(string abi, string path)
    {
        using var reader = PackageReader.Import(path, abi, CompatDispatch.Authorize);
        using var session = reader.OpenSession();
        var program = session.Enter(session.Title, out var entry);
        var writes = new List<long>();
        var lookups = new List<string>();
        var host = new TestHost { Resolve = name => { lookups.Add(name); return session.ResolveDispatch(name); } };
        host.Service = (id, args, _) =>
        {
            string wire = session.Name(session.Grants[(int)id - 1]);
            if (wire == "write.RESULT" && args is [{ Kind: 1, Scalar: 0 }, { Kind: 1 }])
            {
                writes.Add(args[1].Scalar);
                return new(0, default, "OK");
            }
            if (wire == "RESULT" && args is [{ Kind: 1, Scalar: 0 }])
                return new(0, Value.I64(writes[^1]), "OK");
            if (wire == "TOSTR" && args is [{ Kind: 1 }])
                return new(0, Value.String(args[0].Scalar.ToString()), "OK");
            throw new InvalidOperationException("unexpected return service " + wire);
        };
        var step = new Execution(program, host, host).Advance(1, entry);
        Assert(step.State == 2 && step.Result == Value.I64(8) && writes.SequenceEqual([7L, 8L]) &&
            lookups.SequenceEqual(["MENU_7", "ABSENT_8"]), "wrong RESULT after CALL, RETURNF or TRYCALLFORM");
    }

    private static void RunButtonPackage(string abi, string path)
    {
        using var reader = PackageReader.Import(path, abi, CompatDispatch.Authorize);
        using var session = reader.OpenSession();
        var program = session.Enter(session.Title, out var entry);
        var host = new TestHost();
        host.Service = (id, args, _) => session.Name(session.Grants[(int)id - 1]) == "RESULT" &&
            args is [{ Kind: 1, Scalar: 0 }] && host.Accepted.Count == 1 ? new(0, host.Accepted[0].Value, "OK")
                : throw new InvalidOperationException("unexpected button service");
        var vm = new Execution(program, host, host);
        var first = vm.Advance(1, entry);
        var wait = vm.Waiting!;
        const uint zero = W4DPackAdapter.FirstId;
        Assert(first.State == 1 && wait is { Kind: 2, Timing: 0, Options.Length: 2 } &&
               W4AbcdFacade.ButtonOption(wait, "") == zero && W4AbcdFacade.ButtonOption(wait, "0") == zero &&
               W4AbcdFacade.ButtonOption(wait, "1") == zero + 1 &&
               W4AbcdFacade.ButtonOption(wait, (zero + 1).ToString()) == zero + 1 &&
               W4AbcdFacade.ButtonOption(wait, "-1") == null && W4AbcdFacade.ButtonOption(wait, "2") == null &&
               W4AbcdFacade.ButtonOption(wait with { Timing = 1 }, "0") == null &&
               W4AbcdFacade.ButtonOption(wait with { Kind = 3 }, "0") == null &&
               W4AbcdFacade.ButtonOption(wait with { Options = [new(zero, Value.I64(1), [])] }, "0") == null,
               "K59 option and business value");
        int displayed = host.Output.Count;
        var retry = vm.Resume(new(wait.Key, 0, Value.String("unknown"), 1));
        Assert(retry.State == 1 && retry.Cursor == first.Cursor && retry.Key != first.Key &&
               displayed > 0 && host.Output.Count == displayed && host.Accepted.Count == 0 &&
               vm.Resume(new(first.Key, zero, default, 1)).Code == "INPUT_STALE" &&
               vm.Resume(new(retry.Key, zero + 2, default, 1)).Code == "INPUT_STALE", "K59 retry");
        var done = vm.Resume(new(retry.Key, zero, default, 1));
        Assert(done.State == 2 && done.Result == Value.I64(11) && host.Accepted.Single().Value == Value.I64(0),
               $"K59 zero option lost: {done}");
    }

    private static void FrameJoin()
    {
        const string name = "frame.d.i.join";
        var grant = new Binding(1, 1, 2, 2, 1, 1, 0, 1000);
        var signature = new Signature(2, [1, 1, 2, 1, 1], 2);
        Assert(CompatDispatch.Authorize(grant, name, signature) &&
               !CompatDispatch.Authorize(grant, name, signature with { Result = 1 }) &&
               !CompatDispatch.Authorize(grant, "frame.d.i.joinrest", signature) &&
               !CompatDispatch.Authorize(grant with { Permission = 2 }, name, signature) &&
               !CompatDispatch.Authorize(grant with { Permission = 2, Limit = 2048 }, "wide.d.i.join", signature),
               "join requires a read-only frame and the correct count signature");
        CoreProgram Read(long start, long count) => new(new("package", "tables", 1),
            [new(Root, new Effect(1, [N(3), N(4), T(","), N(start), N(count)], 1, At(2))
                { Entry = new(1, 1, [2]), Sources = [new(10, 1)] }),
             new(At(2), new Return(1, N(0)) { Sources = [new(10, 2)] })],
            [Root], [new(1, [], 1), signature], [grant],
            (b, sig) => CompatDispatch.Authorize(b, name, sig), null, _ => name);
        Read(4, 0);
        Rejected(() => Read(-1, 0), "PACK_DECODE");
        Rejected(() => Read(2, 3), "PACK_DECODE");
        Rejected(() => Read(1, long.MaxValue), "PACK_DECODE");
    }

    private static void FrameCaptures()
    {
        const string name = "frame.s.s.captures";
        var grant = new Binding(1, 1, 2, 3, 1, 2, 0, 1000);
        var signature = new Signature(2, [1, 1, 1, 2, 2], 1);
        Assert(CompatDispatch.Authorize(grant, name, signature) &&
            !CompatDispatch.Authorize(grant with { Mode = 2 }, "frame.d.s.captures", signature) &&
            !CompatDispatch.Authorize(grant with { Permission = 1 }, name, signature) &&
            !CompatDispatch.Authorize(grant with { Limit = 512 }, name, signature), "private regex write scope");
        CoreProgram Capture(Expr groups, Expr pattern) => new(new("package", "tables", 1),
            [new(Root, new Effect(1, [N(3), N(2), groups, T("a1a2"), pattern], 1, At(2))
                { Entry = new(1, 1, [1, 2]), Sources = [new(10, 1)] }),
             new(At(2), new Return(1, N(0)) { Sources = [new(10, 2)] })],
            [Root], [new(1, [], 1), signature], [grant],
            (b, sig) => CompatDispatch.Authorize(b, name, sig), null, _ => name);
        Capture(N(4), T("a(.)"));
        foreach (var bank in new[] { 0, 1, 2, 3, 513 })
            Rejected(() => Capture(N(bank), T("a(.)")), "PACK_DECODE");
        Rejected(() => Capture(new Local(1), T("a(.)")), "CAPABILITY_DENIED");
        Rejected(() => Capture(N(4), new Local(2)), "CAPABILITY_DENIED");
        var hits = RegexRuntime.Captures("a1a2", "a(?<digit>.)", 3, true);
        Assert(hits.Count == 2 && hits.Groups == 2 && hits.Values.SequenceEqual(["a1", "1", "a2"]),
            "capture prefix clips inside a match without clipping the count");
        Assert(RegexRuntime.Captures("b", "a(.)", 2, false) is { Count: 0, Groups: 2, Values.Length: 0 },
            "no match preserves the array and still reports the group count");
    }

    private static void QolSort()
    {
        var grant = new Binding(1, 1, 1, 2, 1, 2, 0, 1000);
        var signature = new Signature(1, [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], 1);
        const string service = "frame.d.i.qolsort";
        Assert(CompatDispatch.Authorize(grant, service, signature) &&
               !CompatDispatch.Authorize(grant with { Mode = 3 }, "frame.s.i.qolsort", signature) &&
               !CompatDispatch.Authorize(grant with { Permission = 1 }, service, signature) &&
               !CompatDispatch.Authorize(grant with { Limit = 2048 }, service, signature) &&
               !CompatDispatch.Authorize(grant, service, signature with { Result = 0 }), "QOL writable REF grant");
        static Value[] Cells(params long[] data) => data.Select(Value.I64).ToArray();
        var target = Cells(10, 20, 30, 40, 50);
        var keys = Cells(3, 1, 2, 0, -9);
        Value[] links = [Value.String("CHARA_LIST")];
        Assert(QolPermutation.Apply(target, keys, links, 1, -1).Result == Value.I64(1) &&
               target.SequenceEqual(Cells(20, 30, 10, 40, 50)) && keys.SequenceEqual(Cells(3, 1, 2, 0, -9)),
               "automatic length, linked prefix and immutable sort keys");
        Assert(QolPermutation.Apply(target, keys, links, 0, 4).Result == Value.I64(1) &&
               target.SequenceEqual(Cells(20, 10, 30, 40, 50)), "descending fixed prefix");
        var before = target.ToArray();
        Assert(QolPermutation.Apply(target, keys, links, 0, 0).Result == Value.I64(0) &&
               QolPermutation.Apply(target, keys, links, 1, -2).Code == "HOST_FAULT" &&
               QolPermutation.Apply(target, keys, links, 1, long.MaxValue).Code == "HOST_FAULT" &&
               QolPermutation.Apply(target, keys, [Value.String("OTHER")], 1, 3).Code == "CAPABILITY_DENIED" &&
               QolPermutation.Apply(target, keys, [links[0], links[0]], 1, 3).Code == "CAPABILITY_DENIED" &&
               QolPermutation.Apply(target, target, links, 1, 3).Code == "CAPABILITY_DENIED" &&
               QolPermutation.Apply(target, Cells(2, 3, 4, 5, 6, 1), links, 1, 6).Result == Value.I64(0) &&
               target.SequenceEqual(before), "failed permutation mutated caller");
    }

    private static void Verification()
    {
        foreach (var bank in new[] { "BASE", "ABL", "MARK", "TALENT", "CFLAG" })
            Assert(QolField.Parse(bank + ":7:-312", out var field) && field == new QolField(bank, 7, -312),
                   "QOL character indices");
        foreach (var input in new[] { null, "CFLAG:7", "TALENT::3", "CFLAG:1:+2", "CFLAG: 7:3", "CFLAG:2:3:4",
            "CFLAG:٠:1", "MARK:1:2\0", "ABL:-:2", "BASE:1:9223372036854775808", "FLAG:2:3",
            "CFLAG:2:3+1", "TALENT:GETVAR(ARGS):0", "CFLAG:1:2\n" })
            Assert(!QolField.Parse(input, out _), "QOL accepted a nonliteral axis");
        var fieldRead = new Binding(1, 1, 1, 2, 1, 1, 0, 1000);
        var fieldSig = new Signature(1, [1, 1, 1], 1);
        Assert(CompatDispatch.Authorize(fieldRead, "frame.d.s.qolexists", fieldSig) &&
               CompatDispatch.Authorize(fieldRead with { Mode = 3 }, "frame.s.s.qolvalue", fieldSig) &&
               !CompatDispatch.Authorize(fieldRead, "frame.d.i.qolvalue", fieldSig) &&
               !CompatDispatch.Authorize(fieldRead with { Permission = 2 }, "frame.d.s.qolvalue", fieldSig) &&
               !CompatDispatch.Authorize(fieldRead with { Limit = 512 }, "frame.d.s.qolvalue", fieldSig) &&
               !CompatDispatch.Authorize(fieldRead, "frame.d.s.qolexists", fieldSig with { Parameters = [2] }),
               "QOL field role");
        var query = new Binding(1, 1, 1, 1, 1, 4);
        var translation = new Signature(1, [2], 2);
        foreach (string wire in new[] { "tr.csv", "tr.taste" })
            Assert(CompatDispatch.Authorize(query, wire, translation) &&
                   !CompatDispatch.Authorize(query with { Mode = 4 }, wire, translation) &&
                   !CompatDispatch.Authorize(query, wire, translation with { Parameters = [1] }) &&
                   !CompatDispatch.Authorize(query, wire, translation with { Parameters = [2, 2] }) &&
                   !CompatDispatch.Authorize(query, wire, translation with { Result = 1 }), "translation signature");
        Assert(!CompatDispatch.Authorize(query, "tr.sql", translation), "closed translation tables");
        var cell = query with { Permission = 1 };
        var text = new Signature(1, [1], 2);
        var titleWrite = cell with { Mode = 3, Scope = 4, Permission = 2 };
        var childRow = titleWrite with { Scope = 2 };
        var clearNames = new Signature(1, [1, 1, 2], 0);
        Assert(CompatDispatch.Authorize(childRow, "bulk.set0.CHILDNAME", clearNames) &&
               !CompatDispatch.Authorize(titleWrite, "bulk.set0.CHILDNAME", clearNames) &&
               !CompatDispatch.Authorize(childRow, "bulk.set0.CHILDNAME", clearNames with { Parameters = [1, 1, 1] }) &&
               !CompatDispatch.Authorize(childRow, "bulk.set1.CHILDNAME", clearNames with { Parameters = [1, 1, 1, 2] }) &&
               !CompatDispatch.Authorize(childRow, "bulk.shift0.CHILDNAME", clearNames with { Parameters = [1, 1, 1, 2] }) &&
               !CompatDispatch.Authorize(childRow, "bulk.column0.CHILDNAME", clearNames with { Parameters = [1, 2] }),
               "CHILDNAME only allows a complete character row reset");
        var singleText = new Signature(1, [2], 0);
        foreach (string bank in new[] { "GAMEBASE_TITLE", "GAMEBASE_YEAR", "GAMEBASE_INFO", "GAMEBASE_VERSION" })
        {
            byte kind = bank == "GAMEBASE_VERSION" ? (byte)1 : (byte)2;
            Assert(CompatDispatch.Authorize(cell, bank, new Signature(1, [], kind)) &&
                   !CompatDispatch.Authorize(cell, bank, new Signature(1, [], (byte)(3-kind))) &&
                   !CompatDispatch.Authorize(cell, bank, new Signature(1, [1], kind)) &&
                   !CompatDispatch.Authorize(titleWrite, "write." + bank, new Signature(1, [kind], 0)),
                   "read-only game metadata");
        }
        Assert(CompatDispatch.Authorize(titleWrite, "write.WINDOW_TITLE", singleText) &&
               !CompatDispatch.Authorize(titleWrite with { Scope = 2 }, "write.WINDOW_TITLE", singleText) &&
               !CompatDispatch.Authorize(titleWrite, "write.WINDOW_TITLE", new Signature(1, [1, 2], 0)) &&
               !CompatDispatch.Authorize(titleWrite, "fill.0.WINDOW_TITLE", singleText) &&
               !CompatDispatch.Authorize(cell, "WINDOW_TITLE", new Signature(1, [], 2)), "title write only");
        foreach (string bank in new[] { "TCVARNAME", "SOURCENAME", "TEQUIPNAME", "CSTRNAME",
            "CDFLAGNAME1", "CDFLAGNAME2", "STRNAME", "TSTRNAME", "SAVESTRNAME", "GLOBALNAME",
            "GLOBALSNAME", "DAYNAME", "TIMENAME", "MONEYNAME" })
        {
            Assert(CompatDispatch.Authorize(cell, bank, text) &&
                   CompatDispatch.Authorize(query, $"query.VARSIZE.{bank}.0", new Signature(1, [], 1)) &&
                   !CompatDispatch.Authorize(cell, bank, text with { Result = 1 }) &&
                   !CompatDispatch.Authorize(cell, bank, text with { Parameters = [1, 1] }) &&
                   !CompatDispatch.Authorize(cell with { Mode = 3, Permission = 2 }, "write." + bank,
                       new Signature(1, [1, 2], 0)), "name table " + bank);
        }
        Assert(!CompatDispatch.Authorize(cell, "TCVARNAME2", text) &&
               !CompatDispatch.Authorize(cell, "OTHERNAME", text), "closed name table list");
        var search = new Signature(1, [1, 1, 1, 1, 2], 1);
        Assert(CompatDispatch.Authorize(query, "query.FINDELEMENT.RESULTS.3", search) &&
               CompatDispatch.Authorize(query, "query.VARSIZE.RESULTS.0", search with { Parameters = [] }) &&
               !CompatDispatch.Authorize(query, "query.FINDELEMENT.RESULTS.3", search with { Parameters = [1, 1, 1, 1, 1] }) &&
               !CompatDispatch.Authorize(query, "query.MATCH.RESULTS.3", search) &&
               !CompatDispatch.Authorize(query, "query.SUMARRAY.RESULTS.0", search with { Parameters = [1] }),
               "RESULTS search uses live text storage");
        Assert(CompatDispatch.Authorize(query, "query.FINDELEMENT.TCVARNAME.3", search) &&
               CompatDispatch.Authorize(query, "query.FINDLASTELEMENT.EXPNAME.3", search) &&
               CompatDispatch.Authorize(query, "query.MATCH.ABLNAME.0", search with { Parameters = [1, 2] }) &&
               !CompatDispatch.Authorize(query, "query.MATCH.TCVARNAME.3", search) &&
               !CompatDispatch.Authorize(query, "query.FINDELEMENT.TCVARNAME.3", search with { Parameters = [1, 1, 1, 1, 1] }) &&
               !CompatDispatch.Authorize(query, "query.FINDELEMENT.FLAG.3", search with { Parameters = [1, 1, 1, 1, 1] }) &&
               !CompatDispatch.Authorize(query, "query.FINDELEMENT.OTHERNAME.3", search) &&
               !CompatDispatch.Authorize(query, "query.CMATCH.CSTRNAME.0", search with { Parameters = [1, 2] }),
               "name search permission or shape");
        var sum = new Signature(1, [1, 1, 1, 1], 1);
        var sharedSum = sum with { Parameters = [1, 1] };
        Assert(CompatDispatch.Authorize(query, "query.SUMCARRAY.初期貞操.0", sharedSum) &&
               !CompatDispatch.Authorize(query, "query.MAXCARRAY.初期貞操.0", sharedSum) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.初期貞操.2", sum) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.初期貞操.0", sharedSum with { Parameters = [1, 2] }) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.M_CFLAG.0", sharedSum) &&
               !CompatDispatch.Authorize(query with { Permission = 2 }, "query.SUMCARRAY.初期貞操.0", sharedSum),
               "ERH character sum is read-only and shape-bound");
        Assert(CompatDispatch.Authorize(query, "query.SUMCARRAY.CFLAG.2", sum) &&
               CompatDispatch.Authorize(query, "query.MAXCARRAY.ABL.2", sum) &&
               CompatDispatch.Authorize(query, "query.INRANGECARRAY.TALENT.2", sum with { Parameters = [1, 1, 1, 1, 1, 1] }) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.FLAG.2", sum) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.CSTR.2", sum) &&
               !CompatDispatch.Authorize(query, "query.SUMCARRAY.CFLAG.1", sum) &&
               !CompatDispatch.Authorize(query with { Mode = 3 }, "query.SUMCARRAY.CFLAG.2", sum) &&
               !CompatDispatch.Authorize(query, "query.SQL_P_EXECUTE_SCALAR_STRING.CFLAG.2", sum), "query authority");
        var wide = new Binding(1, 1, 1, 2, 1, 2, Limit: 2048);
        var read = new Signature(1, [1, 1, 1], 1);
        Assert(CompatDispatch.Authorize(wide, "wide.d.i.get", read) &&
            !CompatDispatch.Authorize(wide with { Mode = 3 }, "wide.s.i.get", read) &&
            !CompatDispatch.Authorize(wide, "wide.d.s.get", read with { Result = 2 }) &&
            !CompatDispatch.Authorize(wide with { Limit = 2049 }, "wide.d.i.get", read), "wide layout scope");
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
        ExerciseOwner(Build(), wait);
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

    private static void CheckNativeClock(Binding grant, LegacyItem unrelated)
    {
        var site = CompatDispatch.NativeSites().Single(p => p.Operation == 89 && p.Site.Binding == grant.Id).Site;
        var alias = site with { Route = site.Route with { EventKey = "clock" } };
        var item = new LegacyItem(89, new(3, 1), new(0), site);
        var approve = CompatDispatch.Policy([new(site, 89), new(alias, 89)]);
        Assert(CompatDispatch.Authorize(grant, "get-millisecond", new(1, [], 0)) &&
            approve(grant, "get-millisecond", item) &&
            !approve(grant, "get-millisecond", item with { Site = alias }) &&
            !approve(grant, "get-millisecond", item with { Site = site with { Line = 3 } }) &&
            !approve(grant, "get-millisecond", item with { Operation = 56 }) &&
            !approve(grant, "get-millisecond", item with { Payload = new(1, 9) }), "service widened");
        Assert(!approve(grant, "get-millisecond", unrelated), "fixture authorized by native site table");
    }

    private static void ExerciseOwner(CoreProgram image, Interact node)
    {
        var route = new KojoRoute(1, uint.MaxValue, 0, 2, 3, 0);
        var host = new TestHost { Service = (_, _, _) => new(0, default, "OK") };
        CompatDispatch.Continuation? parent = null;
        var grant = new Binding(2, 2, 1, 5, 1, 4);
        var site = new LegacySite(new("system", uint.MaxValue, "", "compat", "get-millisecond", "clock"),
            grant.Id, 0, 1, "clock.erb", new string('a', 64), 2, 7, 21);
        var item = new LegacyItem(89, new(3, 1), new(0), site);
        // Even an explicitly listed site must match the requested service key.
        var alias = site with { Route = site.Route with { EventKey = "clock" } };
        var approve = CompatDispatch.Policy([new(site, 89), new(alias, 89)]);
        Assert(CompatDispatch.Authorize(grant, "get-millisecond", new(1, [], 0)) &&
            approve(grant, "get-millisecond", item) &&
            !approve(grant, "get-millisecond", item with { Site = alias }) &&
            !approve(grant, "get-millisecond", item with { Site = site with { Line = 3 } }) &&
            !approve(grant, "get-millisecond", item with { Operation = 56 }) &&
            !approve(grant, "get-millisecond", item with { Payload = new(1, 9) }), "service widened");
        CheckNativeClock(grant, item);
        var compat = new CompatDispatch([new(grant, (_, lease) => parent = lease)]);
        KojoSession New(ulong id) => new(id, image, new RouteDispatch([new(route, Root)]), compat,
            host, [new(new(1, 1, 3, 4, 1, 4), host)], () => 71);
        var owner = New(21);
        var held = owner.Start(route);
        var current = owner.Waiting!;
        var stack = owner.Stack(0, false, false, true);
        Assert(stack == new StackState(3, 0, 0, false, false, false, true), "host depth");
        var clock = new WaitClock();
        var stamp = new WaitStamp(Guid.NewGuid(), 1, 2, 71, 1);
        clock.Bind(stamp, 10, null, current);
        Assert(clock.RefreshRevision(stamp, 4) == 4 && clock.RefreshRevision(stamp, 5) == 5 &&
            clock.Tick(stamp, 40) == default && owner.Waiting?.Key == held.Key, "paint changed input");
        stamp = stamp with { Revision = 2 };
        clock.Bind(stamp, 50, null, current);
        var saved = owner.Capture(stack, [12, 9]) with { Clock = clock.Capture(held.Key, 50) };
        Assert(saved.Clock?.Remaining == 60 && clock.Due(stamp, 110) == held.Key, "renewed deadline");
        var epoch = owner.Epoch;
        owner.Schedule(grant.Id, []);
        Assert(parent!.ParentRequest == held.Key && parent.NativeParentRequest == 71, "lost parent");
        Rejected(() => owner.Capture(stack, []), "CHECKPOINT_MIXED_STACK");
        Task.Run(() => { Assert(WaitCapture.Check(owner, 1, true, true, true, true, out _).Code ==
            "CHECKPOINT_MIXED_STACK", "cross-thread parent"); parent.Dispose(); }).GetAwaiter().GetResult();
        Assert(!owner.CommitIfCurrent(epoch, () => throw new Exception("stale slot write")) &&
            owner.Waiting!.Key == held.Key, "epoch or session lost");
        var callback = New(22);
        callback.Schedule(grant.Id, []);
        Assert(callback.Start(route).State == 1 && WaitCapture.Check(callback, 1, false, false, false, true, out _).Code ==
            "CHECKPOINT_MIXED_STACK", "callback lost foreign continuation");
        parent.Dispose();
        var cold = New(23);
        cold.PrepareRestore(saved)();
        var restored = cold.Waiting!;
        clock.Clear();
        clock.Restore(saved.Clock!, 500);
        clock.Bind(stamp, 500, null, restored);
        Assert(clock.Tick(stamp, 559) == default && clock.Tick(stamp, 560) == restored.Key &&
            cold.Resume(new(held.Key, 4, default, 1)).Code == "INPUT_STALE" &&
            cold.Resume(new(restored.Key, node.Options[0].Id, default, 1)).Result == Value.I64(9) &&
            host.Draws == 2 && host.Accepted.Count == 1, "restore replay or wrong wait");
        Console.WriteLine("KojoSession: mixed parents, epoch, restore and dual clock passed");
    }

    private static void DispatchAndFocus()
    {
        var host = new TestHost(); // no atomic services: even a single invocation must fail
        var policy = new Binding(1, 1, 2, 5, 1, 4);
        var marker = new Binding(2, 2, 3, 6, 1, 4);
        CoreProgram Build(Dictionary<NodeRef, Node> nodes, Binding grant, string name) => new(
            new("package", "tables", 3), nodes.Select(p => KeyValuePair.Create(p.Key,
                p.Value with { Sources = [new(10, p.Key.Node)] })), [Root],
            [new(1, [], 1), new(2, [2], 3), new(3, [], 0)], [grant],
            (b, _) => b == grant, null, _ => name);
        CoreProgram Caller(string name, string key) => Build(new()
        {
            [Root] = new Effect(1, [T(key)], 1, At(2)) { Entry = new(1, 1, [3]) },
            [At(2)] = new Branch([new(new Local(1), At(3))], At(4)),
            [At(3)] = new Return(1, N(41)), [At(4)] = new Return(1, N(-1))
        }, policy, name);
        Interact Wait(uint n) => new(n, 1, 0, Template.Empty, new Literal(default(Value)),
            new Literal(default(Value)), [], At(n + 1), default);
        var child = Build(new()
        {
            [Root] = new Effect(2, [], 0, At(2)) { Entry = new(1, 1, []) },
            [At(2)] = Wait(2), [At(3)] = Wait(3), [At(4)] = new Return(1, N(0))
        }, marker, "host.wait_no_focus");
        var caller = Caller("dispatch.try", "Safe");
        var unmounted = new RouteDispatch(Array.Empty<KeyValuePair<KojoRoute, NodeRef>>());
        Rejected(() => unmounted.ResolveDispatch("Safe"), "CAPABILITY_DENIED");
        host.Resolve = name => name switch
        {
            "Safe" => (child, Root), "safe" => null,
            _ => throw new CoreException("CAPABILITY_DENIED")
        };
        var vm = new Execution(caller, host, host);
        var first = vm.Advance(7, Root);
        Assert(first.State == 1 && vm.Waiting!.NoFocus && vm.Depth == 2 && vm.HasDispatch, "lost child wait");
        var stack = new StackState(2, 0, 0, false, false, false, true);
        Rejected(() => vm.Capture(stack, []), "CHECKPOINT_MIXED_STACK");
        var second = vm.Resume(new(first.Key, 0, default, 1));
        Assert(second.State == 1 && !vm.Waiting!.NoFocus && vm.HasDispatch, "NF leaked or parent lost");
        var done = vm.Resume(new(second.Key, 0, default, 1));
        Assert(done.State == 2 && done.Result == Value.I64(41) && !vm.HasDispatch && vm.Depth == 0,
            "dispatch success must be true even for RETURN 0");
        Step Start(CoreProgram image) => new Execution(image, host, host).Advance(8, Root);
        Assert(Start(Caller("dispatch.try", "safe")).Result == Value.I64(-1), "missing TRY must take CATCH");
        Assert(Start(Caller("dispatch.call", "safe")).Code == "CAPABILITY_DENIED" &&
            Start(Caller("dispatch.try", "forbidden")).Code == "CAPABILITY_DENIED", "denied dispatch");
        Rejected(() => Caller("get-millisecond", "Safe"), "CAPABILITY_DENIED");
        var method = Image(new() { [Root] = new Return(3, N(1)) { Entry = new(1, 1, []) } }, [new(1, [], 1)]);
        host.Resolve = _ => (method, Root);
        Assert(Start(caller).Code == "CAPABILITY_DENIED", "method exposed as procedure");
        int lookups = 0;
        host.Resolve = _ => { ++lookups; return (caller, Root); };
        Assert(Start(caller).Code == "CORE_STACK_LIMIT" && lookups == 64, "recursive dispatch reset depth");

        var plain = new Execution(child, host, host);
        var held = plain.Advance(9, Root);
        var saved = plain.Capture(stack with { CoreDepth = 1 }, [1]);
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(saved);
        saved = System.Text.Json.JsonSerializer.Deserialize<CoreSnapshot>(bytes)!;
        Assert(saved.Wait.NoFocus, "NF lost on checkpoint serialization");
        var cold = new Execution(child, host, host);
        Assert(cold.Restore(saved with { Wait = saved.Wait with { NoFocus = false } }, 9, 2).State == 3,
            "lost NF bit accepted");
        var fresh = cold.Restore(saved, 9, 2);
        Assert(fresh.State == 1 && fresh.Key != held.Key && cold.Waiting!.NoFocus &&
            cold.Resume(new(fresh.Key, 0, default, 1)).State == 1 && !cold.Waiting!.NoFocus &&
            host.Invocations == 0, "NF restore, consumption or atomic bypass");
        Rejected(() => Build(new()
        {
            [Root] = new Effect(2, [], 0, At(2)) { Entry = new(1, 1, []) },
            [At(2)] = new Return(1, N(0))
        }, marker, "host.wait_no_focus"), "PACK_DECODE");
        CoreProgram Typed(string name) => new(new("package", "tables", 3),
            new Dictionary<NodeRef, Node>
            {
                [Root] = new Effect(1, [T("Lookup"), T("fallback"), N(12), T("actual")], 1, At(2))
                    { Entry = new(1, 1, [2]), Sources = [new(10, 1)] },
                [At(2)] = new Return(2, new Local(1)) { Sources = [new(10, 2)] }
            }, [Root], [new(1, [], 2), new(2, [2, 2, 1, 2], 2)], [policy],
            (b, _) => b == policy, null, _ => name);
        var typed = Typed("dispatch.s.is");
        var target = new CoreProgram(new("package", "tables", 3), new Dictionary<NodeRef, Node>
        {
            [Root] = new Return(3, new Local(2)) { Entry = new(1, 1, [1, 2]), Sources = [new(10, 1)] }
        }, [], [new(1, [1, 2], 2)], [], null, null, null, [Root]);
        host.Resolve = _ => (target, Root);
        Assert(Start(typed).Result == Value.String("actual"), "method actuals or return lost");
        host.Resolve = _ => (method, Root);
        Assert(Start(typed).Code == "CAPABILITY_DENIED", "signature mismatch treated as absence");
        host.Resolve = _ => null;
        Assert(Start(typed).Result == Value.String("fallback") &&
            Start(Typed("dispatch.required_s.is")).Code == "CAPABILITY_DENIED", "method miss contract");
        Rejected(() => Typed("dispatch.s.si"), "CAPABILITY_DENIED");

        var pin = CompatDispatch.TimedPermits().First();
        var payload = new LegacyValue(4, Values: [new(1, 20000), new(1, 2), new(1), new(2, Text: "开始播放DEMO")]);
        var item = new LegacyItem(192, new(7, 1), payload, pin.Site);
        var approve = CompatDispatch.Policy([pin]);
        Assert(approve(policy, pin.Site.Route.EventKey, item) &&
            !approve(policy, pin.Site.Route.EventKey, item with { Site = pin.Site with { Stop = 3152 } }) &&
            !approve(policy, pin.Site.Route.EventKey, item with { Payload = payload with { Values = [] } }),
            "native timer site or payload drift");
        long request = 90;
        var owner = new KojoSession(12, child, unmounted, new CompatDispatch([]), host, [], () => request);
        owner.BeginNativeWait(pin, payload, (_, _) => ++request);
        Assert(WaitCapture.Check(owner, 1, false, false, false, true, out _).Code == "CHECKPOINT_MIXED_STACK" &&
            !owner.FinishNativeWait(90) && owner.FinishNativeWait(91) && !owner.FinishNativeWait(91), "timer lease");
        Rejected(() => owner.BeginNativeWait(pin, payload, (_, _) => throw new CoreException("INPUT_STALE")), "INPUT_STALE");
        Assert(WaitCapture.Check(owner, 1, false, false, false, true, out _).Allowed, "failed timer leaked parent");
        Console.WriteLine("KojoCore: closed dispatch, suspended continuations and NF restore passed");
    }

    private static void TitleSaveSlots()
    {
        var pin = TitleLoadSite.Pin;
        var loop = (pin.Path, pin.Digest, 98u, 98u, 1u, 3296UL, 3319UL);
        var last = (pin.Path, pin.Digest, 103u, 103u, 1u, 3378UL, 3392UL);
        int slot = 0;
        for (int i = 0; i < 20; ++i)
        {
            Rejected(() => TitleStartSite.NextSlot(slot, i + 1, loop), "CAPABILITY_DENIED");
            Rejected(() => TitleStartSite.NextSlot(slot, i, last), "CAPABILITY_DENIED");
            slot = TitleStartSite.NextSlot(slot, i, loop);
        }
        Assert(slot == 99 && TitleStartSite.NextSlot(slot, 99, last) == -1, "title CHKDATA fallback");
        Rejected(() => TitleStartSite.NextSlot(99, 99, loop), "CAPABILITY_DENIED");
        Rejected(() => TitleStartSite.NextSlot(-1, -1, last), "CAPABILITY_DENIED");
        Rejected(() => TitleStartSite.NextSlot(0, 1L << 32, loop), "CAPABILITY_DENIED");
        Rejected(() => TitleStartSite.NextSlot(0, 0, loop with { Item5 = 2u }), "CAPABILITY_DENIED");
        Rejected(() => TitleStartSite.NextSlot(0, 0, loop with { Digest = RestoreSite.CommonHash }), "CAPABILITY_DENIED");
        Rejected(() => TitleStartSite.NextSlot(99, 99, last with { Item7 = 3391UL }), "CAPABILITY_DENIED");
    }

    private static void LiveRandomRange()
    {
        var grant = new Binding(1, 1, 2, 7, 1, 4);
        var signature = new Signature(2, [1, 1], 1);
        Assert(CompatDispatch.Authorize(grant, "host.random_range", signature) &&
               !CompatDispatch.Authorize(grant with { Mode = 1 }, "host.random_range", signature) &&
               !CompatDispatch.Authorize(grant, "host.random_range", signature with { Parameters = [1] }),
               "ranged draw requires an effect with two integer bounds");
        var source = new Random(761);
        var reference = new Random(761);
        int draws = 0;
        long Draw(long width) { ++draws; return source.NextInt64(width); }
        foreach (var (low, high) in new[] { (7L, 7L), (4L, -1L), (long.MinValue, 0L), (long.MinValue, long.MaxValue) })
            Assert(CompatDispatch.RandomRange([Value.I64(low), Value.I64(high)], Draw).Code == "HOST_FAULT" &&
                   draws == 0, "invalid range consumed RNG");
        var host = new TestHost { Service = (_, args, _) => CompatDispatch.RandomRange(args, Draw) };
        CoreProgram ImageFor(bool selected) => Image(new()
        {
            [Root] = new Branch([new(B(selected), At(2))], At(4)) { Entry = new(1, 1, [1]) },
            [At(2)] = new Effect(1, [N(-12), N(6)], 1, At(3)),
            [At(3)] = new Return(1, new Local(1)),
            [At(4)] = new Return(1, N(99))
        }, [new(1, [], 1), signature], [grant]);
        Assert(new Execution(ImageFor(false), host, host).Advance(1, Root).Result == Value.I64(99) &&
               draws == 0 && host.Invocations == 0, "skipped arm consumed RNG");
        Assert(new Execution(ImageFor(true), host, host).Advance(2, Root).Result == Value.I64(reference.NextInt64(18) - 12) &&
               draws == 1 && host.Invocations == 1 && source.NextInt64() == reference.NextInt64(), "RNG order changed");
    }

    private static void TimedInputModes()
    {
        var names = new[] { "", "host.wait_options", "host.wait_expiry_only", "host.wait_one_text",
                            "host.wait_display", "host.wait_mouse_options", "host.wait_no_focus" };
        Interact Wait(uint id, byte kind, Literal value) => new(id, kind, 1, Template.Empty, N(25),
            value, [], At(id + 1), default, At(id + 1));
        var nodes = new Dictionary<NodeRef, Node>
        {
            [Root] = new Effect(1, [N(0), T("time")], 0, At(2)) { Entry = new(1, 1, []) },
            [At(2)] = Wait(2, 3, N(-7)),
            [At(3)] = new Effect(2, [], 0, At(4)),
            [At(4)] = Wait(4, 1, new Literal(default(Value))),
            [At(5)] = new Effect(4, [N(1)], 0, At(6)),
            [At(6)] = new Effect(3, [], 0, At(7)),
            [At(7)] = Wait(7, 4, T("pqr")),
            [At(8)] = new Effect(5, [N(0), T(""), N(1)], 0, At(9)),
            [At(9)] = new Effect(6, [], 0, At(10)),
            [At(10)] = Wait(10, 4, T("UPDATE")),
            [At(11)] = new Return(1, N(42))
        };
        CoreProgram Build() => new(new("package", "tables", 3), nodes.Select(p => KeyValuePair.Create(p.Key,
            p.Value with { Sources = [new(10, p.Key.Node)] })), [Root],
            [new(1, [], 1), new(2, [1, 2], 0), new(3, [], 0), new(4, [1], 0), new(5, [1, 2, 1], 0)],
            [new(1, 1, 2, 6, 1, 4), new(2, 2, 3, 6, 1, 4), new(3, 3, 3, 6, 1, 4),
             new(4, 4, 4, 6, 1, 4), new(5, 5, 5, 6, 1, 4), new(6, 6, 3, 6, 1, 4)],
            (b, s) => CompatDispatch.Authorize(b, names[b.NameId], s), null, b => names[b.NameId]);
        var host = new TestHost();
        host.Service = (id, args, invocation) =>
        {
            Assert((invocation, id) switch
            {
                (1, 1) => args is [{ Scalar: 0 }, { Text: "time" }],
                (2, 4) => args is [{ Scalar: 1 }],
                (3, 5) => args is [{ Scalar: 0 }, { Text: "" }, { Scalar: 1 }],
                _ => false
            }, "settings replay, wrong order or scheduler marker sent to host");
            return new(0, default, "OK");
        };
        var program = Build();
        var vm = new Execution(program, host, host);
        var first = vm.Advance(12, Root);
        Assert(first.State == 1 && vm.Waiting is { Kind: 3, NoFocus: false, DefaultValue.Scalar: -7 },
               "configured numeric input");
        var locked = vm.Resume(new(first.Key, 0, default, 2));
        Assert(host.Accepted.Single().Value == Value.I64(-7) && vm.Waiting!.ExpiryOnly &&
               vm.Resume(new(first.Key, 0, default, 2)).Code == "INPUT_STALE" &&
               vm.Resume(new(locked.Key, 0, default, 1)).Code == "INPUT_STALE" &&
               vm.Resume(new(locked.Key, 0, default, 3)).Code == "INPUT_STALE" &&
               vm.Waiting.Key == locked.Key && host.Accepted.Count == 1, "expiry-only input consumed a key");
        var stack = new StackState(1, 0, 0, false, false, false, true);
        var saved = vm.Capture(stack, [1]);
        var cold = new Execution(program, host, host);
        Assert(cold.Restore(saved with { Wait = saved.Wait with { ExpiryOnly = false } }, 12, 2).State == 3,
               "checkpoint downgraded expiry-only wait");
        var restored = cold.Restore(saved, 12, 2);
        var single = cold.Resume(new(restored.Key, 0, default, 2));
        Assert(single.State == 1 && cold.Waiting is { OneInput: true, NoFocus: false, DefaultValue.Text: "p" } &&
               host.Accepted[1].Value == default, "TWAIT wrote a result or single text lost its default");
        var next = new Execution(program, host, host);
        var one = next.Restore(cold.Capture(stack, [1]), 12, 3);
        var nf = next.Resume(new(one.Key, 0, default, 2));
        Assert(next.Waiting is { OneInput: false, NoFocus: true, DefaultValue.Text: "UPDATE" } &&
               host.Accepted[2].Value == Value.String("p") && host.Invocations == 3, "single default or NF settings");
        Assert(next.Resume(new(nf.Key, 0, Value.String("player"), 1)).Result == Value.I64(42) &&
               host.Accepted[3].Value == Value.String("player"), "focused result leaked across waits");
        nodes[At(3)] = new Effect(3, [], 0, At(4));
        Rejected(() => Build(), "PACK_DECODE");
        nodes[At(3)] = new Effect(2, [], 0, At(4));
        nodes[At(8)] = new Effect(5, [N(0), T(""), N(1)], 0, At(10));
        Rejected(() => Build(), "CAPABILITY_DENIED");
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--probe"]) { Probe.Run(); return 0; }
            if (args is ["--wait-probe"]) { Probe.RunWait(); return 0; }
            if (args is ["--w4-sender"]) { SenderRoots(); return 0; }
            if (args is ["--w4-sender", var senderAbi, var senderPath, .. var invalidSenders])
            {
                SenderPackages(senderAbi, senderPath, invalidSenders);
                return 0;
            }
            if (args is ["--title-sites", var titleAbi, var titlePath, .. var badTitles] && badTitles.Length > 0)
            {
                using var valid = PackageReader.Import(titlePath, titleAbi, CompatDispatch.Authorize);
                foreach (var badTitle in badTitles)
                {
                    try { using var invalid = PackageReader.Import(badTitle, titleAbi, CompatDispatch.Authorize); }
                    catch (PackageException e) when (e.Code == "PACK_CAPABILITY") { continue; }
                    throw new InvalidOperationException($"altered title operation accepted in {badTitle}");
                }
                return 0;
            }
            if (args is ["--reject-site", var rejectAbi, var rejectedPath])
            {
                try { using var rejected = PackageReader.Import(rejectedPath, rejectAbi, CompatDispatch.Authorize); }
                catch (PackageException e) when (e.Code == "PACK_CAPABILITY" &&
                    e.Message.Contains("QOL sort source", StringComparison.Ordinal)) { return 0; }
                throw new InvalidOperationException("unauthenticated source entered the native graph");
            }
            if (args is ["--procedure-results", var procAbi, var procFile])
            {
                RunProcedureResults(procAbi, procFile);
                return 0;
            }
            if (args is ["--w4-button", var buttonAbi, var buttonFile])
            {
                RunButtonPackage(buttonAbi, buttonFile);
                return 0;
            }
            if (args is ["--frame-output", ..] && args.Length >= 3 && args.Length % 2 == 1)
            {
                for (int i = 1; i < args.Length; i += 2)
                {
                    using var reader = PackageReader.Import(args[i+1], args[i], CompatDispatch.Authorize);
                    using var session = reader.OpenSession();
                    var host = new TestHost();
                    // Commands such as ARRAYMSORT publish their return through
                    // RESULT:0. Exercise both the call and the following store.
                    Value cell = Value.I64(0);
                    host.Service = (id, args, _) =>
                    {
                        string bank = session.Name(session.Grants[(int)id - 1]);
                        if (bank == "write.RESULT" && args is [{ Kind: 1, Scalar: 0 }, { Kind: 1 } value])
                        {
                            cell = value;
                            return new(0, default, "OK");
                        }
                        if (bank == "RESULT" && args is [{ Kind: 1, Scalar: 0 }]) return new(0, cell, "OK");
                        throw new InvalidOperationException("unexpected frame service " + bank);
                    };
                    var resultCell = session.Grants.Where(g => session.Name(g) is "RESULT" or "write.RESULT")
                        .Select(g => new KeyValuePair<Binding, IAtomicHost>(g, host));
                    var vm = new KojoSession(1, session.Enter(session.Title, out _), new RouteDispatch(session),
                        new CompatDispatch([]), host, resultCell, () => 1);
                    var k = session.Title;
                    var start = vm.Start(new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant));
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    var result = vm.ToBoundary(start, () => deadline.IsCancellationRequested);
                    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {
                        result.State, result.Code, result.Result.Scalar,
                        Text = string.Concat(host.Output.Select(t => t.Value.Text))
                    }));
                }
                return 0;
            }
            if (args is ["--frame-pattern", var cacheAbi, var path])
            {
                using var reader = PackageReader.Import(path, cacheAbi, CompatDispatch.Authorize);
                using var session = reader.OpenSession();
                var vm = new KojoSession(1, session.Enter(session.Title, out _), new RouteDispatch(session),
                    new CompatDispatch([]), new TestHost(), [], () => 1);
                for (int i = 0; i < 2; i++)
                {
                    var k = session.Title;
                    var result = vm.Start(new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant));
                    Assert(result.State == 2 && result.Result == Value.I64(4), "search result " + result.Code);
                }
                var cache = RegexRuntime.Cache.Snapshot();
                Assert(cache is { ConstantRequests: 2, ConstantHits: 1, ConstantRegexConstructions: 1,
                    DynamicRequests: 2, DynamicHits: 2, DynamicRegexConstructions: 0 }, cache.ToString());
                return 0;
            }
            if (args is ["--form-packs", var formAbi, ..] && args.Length > 2)
            {
                foreach (string file in args.Skip(2))
                {
                    using var reader = PackageReader.Import(file, formAbi, CompatDispatch.Authorize);
                    using var session = reader.OpenSession();
                    var program = session.Enter(session.Title, out var entry);
                    var host = new TestHost();
                    host.Service = (id, values, _) => session.Name(session.Grants[(int)id - 1]) switch
                    {
                        "TOSTR" when values is [{ Kind: 1 }] =>
                            new(0, Value.String(values[0].Scalar.ToString()), "OK"),
                        "TOUPPER" when values is [{ Kind: 2 }] =>
                            new(0, Value.String(values[0].Text!.ToUpper()), "OK"),
                        _ => throw new InvalidOperationException("unexpected FORM service")
                    };
                    var step = new Execution(program, host, host).Advance(1, entry);
                    Assert(step.State == 2, step.Code);
                    Console.WriteLine("FORM " + string.Concat(host.Output.Select(v => v.Value.Kind == 1
                        ? v.Value.Scalar.ToString() : v.Value.Text)));
                }
                return 0;
            }
            if (args is ["--integer-packs", var abi, ..] && args.Length > 2)
            {
                foreach (string file in args.Skip(2))
                {
                    using var reader = PackageReader.Import(file, abi);
                    using var session = reader.OpenSession();
                    var program = session.Enter(session.Title, out var entry);
                    var host = new TestHost();
                    var step = new Execution(program, host, host).Advance(1, entry);
                    Assert(step.State == 2 && step.Result.Kind == 1 && host.Invocations == 0, step.Code);
                    Console.WriteLine($"I64 {step.Result.Scalar}");
                }
                return 0;
            }
            Assert(args.Length == 0, "Unknown arguments");
            Operators();
            PatternOrigins();
            ExecutionSlices();
            ButtonSources();
            SenderRoots();
            FrameJoin();
            FrameCaptures();
            QolSort();
            DepthLimit();
            Verification();
            WaitAndFrames();
            DispatchAndFocus();
            TimedInputModes();
            TitleSaveSlots();
            LiveRandomRange();
            Console.WriteLine("KojoCoreTests: operators, depth, verification, waits and cold frames passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
