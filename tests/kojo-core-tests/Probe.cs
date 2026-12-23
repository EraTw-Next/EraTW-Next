using System.Collections.Immutable;
using System.Text.Json;
using EraTW.Next.KojoCore;

// Fixture transport only. Every operator, branch, local and read runs in Execution.
internal static class Probe
{
    private static NodeRef Ref(uint index) => new(2, index);
    private static Expr Condition((Expr Tree, byte Kind) value) => value.Kind == 3 ? value.Tree :
        new Operator(7, [value.Tree, new Literal(Value.I64(0))]);

    private static (Expr Tree, byte Kind) Parse(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number) return (new Literal(Value.I64(value.GetInt64())), 1);
        var tag = value[0];
        if (tag.ValueKind == JsonValueKind.String)
        {
            if (tag.GetString() == "local" && value.GetArrayLength() == 2) return (new Local(value[1].GetUInt32()), 1);
            if (tag.GetString() == "read" && value.GetArrayLength() == 4)
                return (new Read(1, [new Literal(Value.String(value[1].GetString()!)), Parse(value[2]).Tree,
                                     new Literal(Value.String(value[3].GetString()!))]), 1);
            throw new InvalidDataException("Unknown expression tag");
        }
        byte op = tag.GetByte();
        var args = value.EnumerateArray().Skip(1).Select(Parse).ToArray();
        var trees = args.Select((arg, index) => (op is 12 or 13 or 14 || op == 16 && index == 0)
            ? Condition(arg) : arg.Tree).ToImmutableArray();
        byte kind = op switch { >= 6 and <= 14 => 3, 16 => args[1].Kind, 23 => 2, _ => 1 };
        return (new Operator(op, trees), kind);
    }

    private static object ObserveMap(JsonElement row)
    {
        var root = Ref(row.GetProperty("wait").GetUInt32());
        var paint = Ref(row.GetProperty("refresh").GetUInt32());
        var accepted = Ref(row.GetProperty("accepted").GetUInt32());
        byte kind = row.GetProperty("kind").GetByte();
        var value = row.GetProperty("choice");
        var choice = kind == 3 ? Value.I64(value.GetInt64()) : Value.String(value.GetString()!);
        var wait = new Interact(root.Node, kind, row.GetProperty("timing").GetByte(), Template.Empty,
            Parse(row.GetProperty("delay")).Tree, new Literal(default(Value)), [], accepted, default, default, paint);
        // Stop at the two external display/choice boundaries. No synthetic map results.
        var nodes = new Dictionary<NodeRef, Node>
        {
            [root] = wait with { Sources = [new(3, root.Node)] },
            [paint] = new Return(0, new Literal(default(Value))) { Sources = [new(3, paint.Node)] },
            [accepted] = new Return(0, new Literal(default(Value))) { Sources = [new(3, accepted.Node)] }
        };
        var host = new TestHost();
        var vm = new Execution(new CoreProgram(new("map", "fixture", 0), nodes, [root], [], []), host, host);
        var held = vm.Advance(1, root);
        if (held.State != 1 || vm.Waiting is not { } pending) throw new InvalidOperationException(held.Code, vm.LastError);
        var refresh = vm.RefreshTarget;
        int before = host.Accepted.Count;
        var answer = new Answer(held.Key, 0, choice, 1);
        var result = vm.Resume(answer);
        var duplicate = vm.Resume(answer);
        return new { refresh = refresh.Node, delay = pending.Deadline.Scalar, before, state = result.State,
            accepted = host.Accepted.Count, selected = host.Accepted.Single().Value, duplicate = duplicate.Code };
    }

    public static void RunWait()
    {
        using var document = JsonDocument.Parse(Console.OpenStandardInput());
        var source = document.RootElement;
        var maps = source.GetProperty("maps").EnumerateArray().Select(ObserveMap).ToArray();
        var nodes = new Dictionary<NodeRef, Node>();
        var root = new NodeRef(1, source.GetProperty("wait").GetUInt32());
        var accepted = Ref(source.GetProperty("accepted").GetUInt32());
        var expiredEdge = Ref(source.GetProperty("expired").GetUInt32());
        nodes.Add(root, new Interact(root.Node, source.GetProperty("input").GetByte(),
            source.GetProperty("timing").GetByte(), Template.Empty, Parse(source.GetProperty("delay")).Tree,
            new Literal(Value.String(source.GetProperty("fallback").GetString()!)), [], accepted, default, expiredEdge)
            { Sources = [new(3, root.Node)], Entry = new(1, 1, [2]) });
        uint row = 0;
        foreach (var n in source.GetProperty("nodes").EnumerateArray())
        {
            var pc = Ref(++row);
            NodeRef Edge(string name) => Ref(n.GetProperty(name).GetUInt32());
            Node node = n.GetProperty("kind").GetString() switch
            {
                "select" => new Effect(0, [new Read(1, [])], n.GetProperty("slot").GetUInt32(), Edge("next")),
                "branch" => new Branch([new(new Operator(n.GetProperty("op").GetByte(),
                    [new Local(n.GetProperty("slot").GetUInt32()), new Literal(Value.String(n.GetProperty("text").GetString()!))]),
                    Edge("yes"))], Edge("no")),
                "return" => new Return(1, Parse(n.GetProperty("value")).Tree),
                _ => throw new InvalidDataException("Unknown wait fixture node")
            };
            nodes.Add(pc, node with { Sources = [new(3, row)] });
        }
        var read = new Binding(1, 1, 2, 1, 1, 1);
        var program = new CoreProgram(new("wait-probe", "fixture", 0), nodes, [root],
            [new(1, [], 1), new(2, [], 2)], [read], (b, _) => b == read);
        var host = new TestHost();
        host.Service = (_, _, _) => new(0, host.Accepted.Single().Value, "OK");
        var vm = new Execution(program, host, host);
        var held = vm.Advance(1, root);
        if (held.State != 1 || vm.Waiting is not { } pending) throw new InvalidOperationException(held.Code, vm.LastError);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < pending.Deadline.Scalar) Thread.Sleep(1);
        var expired = vm.Resume(new(held.Key, 0, default, 2));
        if (expired.State != 2) throw new InvalidOperationException(expired.Code, vm.LastError);
        var late = vm.Resume(new(held.Key, 0, Value.String(source.GetProperty("late").GetString()!), 1));
        Console.WriteLine(JsonSerializer.Serialize(new { maps, result = expired.Result.Scalar,
            results = host.Accepted.Single().Value.Text, accepted = host.Accepted.Count,
            cause = host.Accepted.Single().Cause, late = late.Code, lateState = late.State }));
    }

    public static void Run()
    {
        using var document = JsonDocument.Parse(Console.OpenStandardInput());
        var input = document.RootElement;
        var reads = input.GetProperty("reads");
        uint entry = input.GetProperty("entry").GetUInt32();
        var nodes = new Dictionary<NodeRef, Node>();
        uint row = 0;
        foreach (var n in input.GetProperty("nodes").EnumerateArray())
        {
            row++;
            NodeRef Edge(string name) => Ref(n.GetProperty(name).GetUInt32());
            Node node = n.GetProperty("kind").GetString() switch
            {
                "branch" => new Branch([new(Condition(Parse(n.GetProperty("test"))), Edge("yes"))], Edge("no")),
                "set" => new Effect(0, [Parse(n.GetProperty("value")).Tree], n.GetProperty("slot").GetUInt32(), Edge("next")),
                "return" => new Return(3, Parse(n.GetProperty("value")).Tree),
                _ => throw new InvalidDataException("Unknown node kind")
            };
            nodes.Add(Ref(row), node with { Sources = [new(3, row)], Entry = row == entry ? new Entry(3, 2, [1]) : null });
        }
        // Observe the caller through the real presentation port, not a guessed initial value.
        var root = new NodeRef(1, 1);
        nodes.Add(root, new Effect(0, [new CoreCall(Ref(entry), [new Local(1)])], 2, new(1, 2))
            { Entry = new(1, 1, [1, 1]), Sources = [new(3, ++row)] });
        nodes.Add(new(1, 2), new Say(new([new Insert(new Local(1))]), 0, 0, new(1, 3)) { Sources = [new(3, ++row)] });
        nodes.Add(new(1, 3), new Return(1, new Local(2)) { Sources = [new(3, ++row)] });
        var binding = new Binding(1, 1, 3, 1, 1, 1);
        var program = new CoreProgram(new("probe", "fixture", 0), nodes, [root],
            [new(1, [], 1), new(2, [1], 1), new(3, [2, 1, 2], 1)], [binding], (b, _) => b == binding);
        var keys = new List<string>();
        var host = new TestHost
        {
            Service = (_, args, _) =>
            {
                string key = FormattableString.Invariant($"{args[0].Text}:{args[1].Scalar}:{args[2].Text}");
                keys.Add(key);
                return new(0, Value.I64(reads.GetProperty(key).GetInt64()), "OK");
            }
        };
        var vm = new Execution(program, host, host);
        var step = vm.Advance(1, root);
        if (step.State != 2 || step.Result.Kind != 1) throw new InvalidOperationException(step.Code, vm.LastError);
        var caller = host.Output.Single().Value;
        if (caller.Kind != 1) throw new InvalidDataException("Expected numeric caller slot");
        Console.WriteLine(JsonSerializer.Serialize(new { result = step.Result.Scalar, caller = caller.Scalar, reads = keys }));
    }
}
