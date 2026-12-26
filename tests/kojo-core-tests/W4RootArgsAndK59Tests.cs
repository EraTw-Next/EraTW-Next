// The reader-only project links host files explicitly. Define W4_ROOT_ARGS_TESTS and link
// W4RootArgsAndK59.cs + W4AbcdFacade.cs to run the three cases against those exact host sources.
// Without modifying any csproj, set CustomAfterMicrosoftCommonTargets to a temporary .targets file:
// <Project><PropertyGroup Condition="'$(MSBuildProjectName)'=='KojoCoreTests'"><DefineConstants>$(DefineConstants);W4_ROOT_ARGS_TESTS</DefineConstants></PropertyGroup>
// <ItemGroup Condition="'$(MSBuildProjectName)'=='KojoCoreTests'"><Compile Include="$(MSBuildProjectDirectory)/../../integrations/gemuera/KojoHost/W4RootArgsAndK59.cs;$(MSBuildProjectDirectory)/../../integrations/gemuera/KojoHost/W4AbcdFacade.cs" /></ItemGroup></Project>
#if W4_ROOT_ARGS_TESTS
using System.Runtime.CompilerServices;
using EraTW.Next.GEmuera;
using EraTW.Next.KojoCore;
using W = EraTW.Next.GEmuera.W4RootArgsAndK59;

internal static class W4RootArgsAndK59Tests
{
    static void Check(bool b) { if (!b) throw new Exception("W4 sender/button assertion"); }
    static void Denied(Action action)
    {
        try { action(); } catch (CoreException e) when (e.Code == "CAPABILITY_DENIED") { return; }
        throw new Exception("W4 sender accepted mismatched admission");
    }

    static readonly object Owner = new();
    static readonly RouteDispatch.Call Selected = new(new(1, 49, 17, 3, 23, 0), new(31, 1), false);
    static W? Ticket(uint line, object owner, string? digest = null)
    {
        var arm = new W.Arm(Selected.Entry, line, 871, 914);
        return W.FromSender(owner, 9, Selected, new Dictionary<PackageKey, W.Arm> { [Selected.Key] = arm },
            (W.Sender, digest ?? W.SenderSha, line, line, 1, 871, 914),
            i => i switch { 3 => -17, 4 => long.MaxValue, _ => throw new Exception("wrong ARG") },
            i => i == 2 && line == 194 ? "觉" : throw new Exception("wrong ARGS"));
    }

    static Dictionary<PackageKey, W.Arm> Arms(uint line) => new() { [Selected.Key] = new(Selected.Entry, line, 871, 914) };
    static Call Shim(Entry e, int n = 2, uint dest = 0) => new(new NodeRef(20, 1),
        n == 2 ? [new Local(1), new Local(2)] : [new Local(1), new Local(2), new Local(3)], dest, new(31, 2)) { Entry = e };
    static void SenderLocals()
    {
        foreach (uint line in new uint[] { 106, 196, 194 })
        {
            var t = Ticket(line, Owner)!;
            var shim = Shim(new(1, 8, line == 194 ? [2, 1, 1, 1] : [1, 1, 1]), line == 194 ? 3 : 2, line == 194 ? 4u : 3u);
            var v = W.ForStart(Arms(line), t, Owner, 9, Selected, 0, shim, new(8, [], 1));
            Check(v.SequenceEqual(line == 194 ? [Value.String("觉"), Value.I64(-17), Value.I64(long.MaxValue)]
                : new[] { Value.I64(-17), Value.I64(long.MaxValue) }));
            Denied(() => W.ForStart(Arms(line), t, Owner, 9, Selected, 0, shim, new(8, [], 1)));
        }
    }

    static void RootGuards()
    {
        Check(Ticket(498, Owner) is null && Ticket(194, Owner, "changed") is null);
        var shim = Shim(new(1, 8, [1, 1]));
        Denied(() => W.ForStart(Arms(106), null, Owner, 9, Selected, 0, shim, new(8, [], 0)));
        Denied(() => W.ForStart(Arms(106), null, Owner, 9, Selected with { Key = Selected.Key with { Author = 18 } }, 0, shim, new(8, [], 0)));
        Check(W.ForStart(new Dictionary<PackageKey,W.Arm>(), null, Owner, 9, Selected, 0, shim, new(8, [], 0)).Length == 0);
        Value[] Take(uint depth = 0, object? owner = null, RouteDispatch.Call? root = null, Entry? e = null,
            Signature? s = null, ulong epoch = 9) => W.ForStart(Arms(106), Ticket(106, Owner), owner ?? Owner, epoch,
                root ?? Selected, depth, e is null ? shim : Shim(e), s ?? new(8, [], 0));
        Denied(() => Take(depth: 64)); Denied(() => Take(owner: new())); Denied(() => Take(epoch: 10));
        Denied(() => Take(root: Selected with { Key = Selected.Key with { Author = 18 } }));
        Denied(() => Take(e: new(3, 8, [1, 1]))); Denied(() => Take(e: new(1, 8, [2, 1])));
        Denied(() => Take(s: new(8, [1], 0)));
    }

    static void DailySource()
    {
        const string p = "ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB";
        const string d = "fb5ceca827c09abd9de0e74e42869a7426805bc5b07d7e3bd7fe2a16f77c314e";
        foreach (var (n, start, stop) in new (uint, ulong, ulong)[] { (72,3926,3941),(458,26123,26138),(824,52266,52281) })
        {
            Check(W4AbcdFacade.DailyButton((p,d,n,n,1,start,stop), 0));
            Check(!W4AbcdFacade.DailyButton((p,d,n,n,1,start,stop), 1));
            Check(!W4AbcdFacade.DailyButton((p,d,n,n,1,start+1,stop), 0));
        }
    }

    [ModuleInitializer] internal static void Run() { SenderLocals(); RootGuards(); DailySource();
        Console.WriteLine("W4 root arguments + K59: 3 passed"); }
}
#else
internal static class W4UnlinkedTests
{
    [System.Runtime.CompilerServices.ModuleInitializer] internal static void Report() =>
        System.Console.WriteLine("W4 root arguments + K59: UNVERIFIED (host helpers are not linked; see W4RootArgsAndK59Tests.cs)");
}
#endif
