"""Launcher boundary only. Real packs, native saves and VM runs: tools.ci.n01_runtime."""
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

from tools.n01 import launch
from tools.run_player import ROOT, host_command


def test_same_candidate(tmp_path):
    """Exercise both real selectors and the native decoder/VM, not a Godot or UI claim."""
    from xml.sax.saxutils import quoteattr
    from tools.n01.batch import Profile, Session as Compiler
    from tools.n01.pack import compile_pack
    from tools.n01.binary_pack import encode_programs, grant_digest, native_policy, runtime_tables
    from tools.n01.binary_verify import verify_package
    from tools.n01.kojo_core import lower_unit
    from tools.run_mounted_trial import register_candidate, mounted_session
    from tools.run_player import player_session

    game, source, draft, bundle = (tmp_path / name for name in ('game', 'source', 'draft', 'bundle'))
    for folder in (game, source, draft):
        (folder / 'CSV').mkdir(parents=True)
        (folder / 'CSV/GAMEBASE.CSV').write_bytes(b'Code,1234\n')
    entry = source / 'winter.erb'
    entry.write_bytes(b'@SYSTEM_TITLE\nPRINTBUTTON @"snow", 73\nINPUT\nRETURN 17\n@Frost\nRETURN 29\n')
    profile = Profile.native_rules()
    build = Compiler().build(source, profile)
    (draft / 'winter.story').write_text(build.draft(entry.name), encoding='utf-8')
    routes = ((('kojo', 42, 'east', 'scene', 'snow', ''), 'SYSTEM_TITLE'),
              (('kojo', 42, 'west', 'scene', 'snow', ''), 'Frost'))
    raw = compile_pack(draft, drafts=True, profile=profile, routes=routes)
    assert raw[:8] == b'ETWKJ001' and raw == compile_pack(draft, drafts=True, profile=profile, routes=routes)
    pack = tmp_path / 'native.etw'
    pack.write_bytes(raw)
    # Separate positive authority probe; never replace the two selector inputs.
    grants, sites = native_policy(('current-redraw', 'get-millisecond', 'stop-sound',
                                   'CFLAG', 'FLAG', 'MASTER', 'RESULT', 'TALENT', 'TARGET', 'TFLAG', 'kojo.com-result',
                                   'CALLNAME', 'CSTR', 'ABL', 'TSTR', 'GLOBAL', 'host.clear_memory', 'style.default'))
    assert [(b.name, b.mode, b.parameters, b.result, b.permission) for b in grants if b.access == 'effect'] == [
        ('host.clear_memory', 4, (), 0, 4), ('style.default', 6, (), 0, 4)]
    write, = (b for b in grants if b.mode == 3)
    assert (write.name, write.parameters, write.result, write.permission) == ('kojo.com-result', (1,), 0, 2)
    grants, sites = native_policy([b.name for b in grants] + ['host.random', 'host.once', 'host.firsttime',
                                                             'host.stop_bgm', 'host.sound_volume', 'PLAYER', 'EXP',
                                                             'MASTERNAME', 'MAXBASE', 'SELECTCOM', 'TIME', 'TOSTR',
                                                             'GETBIT', 'foreground', 'font-style', 'clear-lines'])
    assert {b.name for b in grants if b.mode == 1 and b.permission == 4} == {'GETBIT', 'TOSTR'}
    assert {b.name: (b.mode, b.parameters, b.result) for b in grants if b.mode in (4, 7) and b.result} == {
        'host.random': (7, (1,), 1), 'host.firsttime': (4, (2, 1, 1), 1), 'host.once': (4, (2, 1, 1), 1)}
    grants, sites = native_policy([b.name for b in grants] + ['write.CFLAG', 'write.STR', 'host.stop_sound',
        'host.regex', 'host.regex_photo', 'host.regex_results', 'host.wait_options', 'reset-foreground',
        'GETDISPLAYLINE', 'GETSTYLE', 'GETCOLOR', 'SPLIT_ITEM', 'TOLOWER', 'separator-line', 'host.play_sound',
        'CHILDNAME', 'CHECK_PHOTO', 'Activity_Duration', 'MAIN_MAP'])
    assert {(b.name, b.scope, b.permission) for b in grants if b.name.startswith('write.')} == {
        ('write.CFLAG', 2, 2), ('write.STR', 4, 2)}
    with unittest.TestCase().assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
        native_policy(['write.CHARANUM'])
    original = ROOT / 'eraTW4.981-261127-SHISHASOSEI-ref'
    for site in sites:
        data = (original / site.path).read_bytes()
        (span, name, payload), = site.items
        assert sha256(data).hexdigest() == site.digest and payload == (0, None)
        assert data[span.start:span.stop] == name.replace('-', '').upper().encode('ascii')
        assert data[:span.start].count(b'\n') + 1 == span.line
    title, = (u for group in build.files.values() for u in group if u.name.casefold() == 'system_title')
    program = lower_unit(title)
    provenance = {program.block: {op.at: [(entry.name, sha256(entry.read_bytes()).hexdigest(), op.at)]
                                  for op in title.ops}}
    services = encode_programs([program], provenance, grants=grants, compat=sites, tables=runtime_tables(build))
    identity = verify_package(services, tables=runtime_tables(build), native=True)
    service_pack = tmp_path / 'services.etw'
    service_pack.write_bytes(services)

    # Compile a closed ERB separately: the selector inputs above stay identical.
    # CLEARMEMORY writes RESULT; sample that register on both sides of the call.
    from tools.n01.compiler import lower_core
    from tools.n01.symbols import Symbols
    effects_source = b'''@SYSTEM_TITLE
RETURN RESULT:0 + (((0 && WRAP(9)) || (1 || WRAP(8))) ? WRAP(4) # WRAP(7)) + RESULT:0
@WRAP(ARG)
#FUNCTION
RETURNF TOUCH(ARG) + ARG
@TOUCH(ARG)
#FUNCTION
CLEARMEMORY
RETURNF ARG + RAND:11
'''
    effects_grants, _ = native_policy(('RESULT', 'host.clear_memory', 'host.random'))
    programs = lower_core(effects_source, author=False, aliases={}, bindings=effects_grants,
                          symbols=Symbols(native=True, compati_rand=False, macro_names=set(),
                                          methods=frozenset({'wrap', 'touch'})))
    digest = sha256(effects_source).hexdigest()
    origins = {p.block: {at: [('effects.erb', digest, at)] for n in p.nodes for at in n.sources}
               for p in programs}
    effects = encode_programs(programs, origins, grants=effects_grants, tables=runtime_tables(build))
    assert effects[:8] == b'ETWKJ001'
    effect_identity = verify_package(effects, tables=runtime_tables(build), native=True)
    effect_pack = tmp_path / 'effects.etw'
    effect_pack.write_bytes(effects)
    dispatch_source = b"""@SYSTEM_TITLE
TRYCCALLSTR RESULTS
LOCAL = 7
CATCH
LOCAL = 8
ENDCATCH
RETURN LOCAL
@PUBLIC_PROC
TINPUTNF 20,2
RETURN 1
"""
    scheduler, _ = native_policy(('dispatch.try', 'RESULTS', 'host.wait_no_focus'))
    bodies = lower_core(dispatch_source, author=False, aliases={}, bindings=scheduler,
                        symbols=Symbols(native=True, game=True, engine_ordered=True, macro_names=set()))
    digest = sha256(dispatch_source).hexdigest()
    locations = {p.block: {at: [('dispatch.erb', digest, at)] for n in p.nodes for at in n.sources} for p in bodies}
    blob = encode_programs(bodies, locations, grants=scheduler,
                           routes=[(('system', 0xffffffff, '', 'dispatch', 'PUBLIC_PROC', ''), 'PUBLIC_PROC')])
    dispatch_id = verify_package(blob, tables=(), native=True)
    dispatch_pack = tmp_path / 'dispatch.etw'
    dispatch_pack.write_bytes(blob)
    stamp = register_candidate(bundle, game, pack)
    assert stamp['pack_sha256'] == sha256(raw).hexdigest()
    with (player_session(game, pack, tmp_path / 'dev') as dev,
          mounted_session(bundle, stamp, tmp_path / 'mounted/n01-saves') as mounted):
        dev.verify()
        mounted.verify()
        assert dev.vault != mounted.vault and dev.vault.name == mounted.vault.name
        assert dev.env['ERATW_N01_IDENTITY'] == mounted.env['ERATW_N01_IDENTITY']
        paths = [Path(s.env['ERATW_N01_PACK']) for s in (dev, mounted)]
        assert paths == [pack, bundle / 'mount/n01/native.etw']
        assert all(not list(p.parent.glob('native*.json')) for p in paths)
        core = ROOT / 'packages/kojo-core'
        host = ROOT / 'integrations/gemuera/KojoHost'
        files = [host / f'{name}.cs' for name in ('PackageReader', 'BlockLease', 'PackageIndex', 'PackageSession')]
        files += [host / f'{name}.cs' for name in ('KojoSession', 'RouteDispatch', 'WaitClock', 'WaitCapture', 'RouteCounters', 'PatternCache')]
        files.append(host.parent / 'N01Compat/CompatDispatch.cs')
        files += [core / f'{name}.cs' for name in ('Contracts', 'Nodes', 'Verifier', 'Execution', 'Frames')]
        links = ''.join(f'<Compile Include={quoteattr(str(path))}/>' for path in files)
        project = tmp_path / 'Choice.csproj'
        project.write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
          <OutputType>Exe</OutputType><TargetFramework>net9.0</TargetFramework><UseAppHost>false</UseAppHost>
          <Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><NuGetAudit>false</NuGetAudit>
          <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources></PropertyGroup>
          <ItemGroup>{links}</ItemGroup></Project>''', encoding='utf-8')
        (tmp_path / 'Program.cs').write_text(r'''
using EraTW.Next.GEmuera;
using EraTW.Next.KojoCore;
// Observe the real dispatch boundary, not a simulated console or save slot.
using (var reader = PackageReader.Import(args[2], args[3], CompatDispatch.Authorize,
    approveItem: CompatDispatch.Policy(CompatDispatch.NativeSites())))
using (var package = reader.OpenSession())
{
    if (Convert.ToHexString(CompatDispatch.GrantDigest(package)).ToLowerInvariant() != args[4])
        throw new Exception("host grant mismatch");
    var calls = new List<ushort>();
    KojoSession? owner = null;
    var dispatch = CompatDispatch.BindNative(package, permit => () => {
        if (owner!.OwnedWait != null || !owner.Stack(0, false, false, true).ForeignContinuation)
            throw new Exception("missing compat lease");
        calls.Add(permit.Operation);
    });
    owner = new KojoSession(3, package.Enter(package.Title, out _), new RouteDispatch(package),
        dispatch, new Ports(), [], () => 3);
    var held = owner.Start(new(package.Title.Domain, package.Title.ActorNo, package.Title.Author,
        package.Title.EventClass, package.Title.EventKey, package.Title.Variant));
    if (held.State != 1) throw new Exception("parent not waiting");
    foreach (var pin in CompatDispatch.NativeSites().Where(p => p.Site.Binding ==
        package.Grants.Single(b => b.Mode == 5 && package.Name(b) == p.Site.Route.EventKey).Id))
    {
        var result = owner.RunNativeSite(pin.Site);
        if (result.State != 2 || owner.OwnedWait?.Key != held.Key) throw new Exception("parent changed");
    }
    if (!calls.SequenceEqual(new ushort[] { 36, 89, 179 })) throw new Exception("wrong dispatch");
    Console.WriteLine("SITES " + reader.Identity.PackageSha256);
}
using (var reader = PackageReader.Import(args[5], args[6], CompatDispatch.Authorize))
using (var package = reader.OpenSession())
{
    var graph = package.Enter(package.Title, out var entry);
    var calls = graph.Nodes.Values.OfType<Call>().ToArray();
    if (calls.Length != 5 || calls.Any(c => c.Destination == 0 || graph.Nodes[c.Target].Entry?.Flags != 1) ||
        graph.Nodes.Values.OfType<Return>().Count(r => r.Kind == 3) != 2)
        throw new Exception("impure calls or RETURNF not preserved");
    var probe = new EffectPorts(package.Grants.ToDictionary(b => b.Id, b => package.Name(b)));
    var step = new Execution(graph, probe, probe).Advance(4, entry);
    // 10 + ((4 + 3) + 4) + 20, with exactly one write and one draw.
    if (step.State != 2 || step.Result != Value.I64(41) ||
        !probe.Trace.SequenceEqual(new[] { "RESULT", "host.clear_memory", "host.random", "RESULT" }))
        throw new Exception($"bad order or writeback: {step} {string.Join(",", probe.Trace)}");
    Console.WriteLine("EFFECTS " + reader.Identity.PackageSha256);
}
using (var reader = PackageReader.Import(args[7], args[8], CompatDispatch.Authorize))
using (var package = reader.OpenSession())
{
    if (CompatDispatch.DispatchAllowed("DELETE_SAVE") || CompatDispatch.DispatchAllowed("PUBLIC_PROC()"))
        throw new Exception("dispatch policy");
    foreach (var name in new[] { "PUBLIC_PROC", "public_proc", "SYSTEM_TITLE" })
    {
        var graph = package.Enter(package.Title, out var entry);
        var read = package.Grants.Single(b => package.Name(b) == "RESULTS");
        var vm = new KojoSession(4, graph, new RouteDispatch(package, CompatDispatch.DispatchAllowed),
            new CompatDispatch([]), new Ports(), [new(read, new KeyPort(name))], () => 1);
        var k = package.Title;
        var step = vm.Start(new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant));
        if (name == "PUBLIC_PROC")
        {
            if (step.State != 1 || !vm.OwnedWait!.NoFocus) throw new Exception("child NF dispatch");
            step = vm.Resume(new(step.Key, 0, default, 2));
        }
        if (name == "SYSTEM_TITLE" ? step.Code != "CAPABILITY_DENIED" :
            step.State != 2 || step.Result != Value.I64(name == "PUBLIC_PROC" ? 7 : 8))
            throw new Exception($"dispatch result {step}");
        package.ReleaseGraph();
    }
}
foreach (var path in args.Skip(9))
{
    using var reader = PackageReader.Import(path, args[0]);
    if (reader.Identity.PackageSha256 != args[1]) throw new Exception("wrong version");
    using var session = reader.OpenSession();
    var program = session.Enter(session.Title, out var entry);
    var ports = new Ports();
    var key = session.Title;
    var route = new KojoRoute(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant);
    var vm = new KojoSession(1, program, new RouteDispatch(session), new CompatDispatch([]), ports, [], () => 1);
    var step = vm.Start(route);
    if (step.State != 1 || vm.Waiting is not { Kind: 2 } wait || reader.PinnedPages == 0)
        throw new Exception($"not a choice: {step}");
    var choice = wait.Options.Single();
    if (choice.Label.Single().Value.Text != "snow") throw new Exception("label");
    var snapshot = vm.Capture(vm.Stack(0, false, false, true), [9]);
    using (var staged = vm.StagePackage()) vm.PrepareRestore(snapshot, staged)();
    if (vm.Resume(new Answer(step.Key, choice.Id, default, 1)).Code != "INPUT_STALE")
        throw new Exception("old key accepted");
    step = step with { Key = vm.Waiting!.Key };
    var result = vm.Resume(new Answer(step.Key, choice.Id, default, 1));
    if (reader.PinnedPages != 0) throw new Exception("graph not released");
    if (result.State != 2 || result.Result != Value.I64(17) || ports.Accepted.Single().Value != Value.I64(73))
        throw new Exception($"wrong result: {result}");
    var authors = new List<KojoRoute>();
    session.Index.Walk((k, _) => {
        if (k.ActorNo == 42) authors.Add(new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant));
    });
    if (authors.Count != 2 || authors[0].Author == authors[1].Author) throw new Exception("authors");
    var cache = RegexRuntime.Cache;
    var constant = cache.Get("^snow$", true);
    var label = choice.Label.Single().Value.Text!;
    if (!cache.IsMatch("^s", label, false) || cache.IsMatch("^z", label, false)) throw new Exception("dynamic");
    if (vm.Start(authors[0] with { Author = 0 }).Code != "CAPABILITY_DENIED") throw new Exception("fallback");
    void Replay()
    {
        var outer = vm.Start(authors[0]);
        if (outer.State != 1 || vm.Waiting is not { } pending) throw new Exception("outer");
        using var child = session.Stage();
        var sibling = new KojoSession(2, child.Enter(child.Title, out _), new RouteDispatch(child),
            new CompatDispatch([]), ports, [], () => 2);
        var inner = sibling.Start(authors[1]);
        if (inner.State != 2 || inner.Result != Value.I64(29) || vm.Waiting?.Key != outer.Key)
            throw new Exception("nested author overwrote caller");
        var option = pending.Options.Single();
        if (!ReferenceEquals(constant, cache.Get("^snow$", true)) || !constant.IsMatch(option.Label.Single().Value.Text!))
            throw new Exception("pattern reuse");
        var done = vm.Resume(new Answer(outer.Key, option.Id, default, 1));
        if (done.State != 2 || done.Result != Value.I64(17) || ports.Accepted.Last().Value != Value.I64(73))
            throw new Exception("reentry");
    }
    Replay();
    RouteCounters.BeginSteady();
    Replay();
    Task.Run(() => {
        if (!ReferenceEquals(constant, cache.Get("^snow$", true))) throw new Exception("worker cache");
    }).GetAwaiter().GetResult();
    var stats = cache.Snapshot();
    var measured = RouteCounters.EndSteady(stats.ConstantFirstUses, stats.ConstantEvictionReentries,
        stats.HistoryEvictions, stats.DynamicRequests, stats.DynamicChanges, 0);
    Console.WriteLine("HOT " + System.Text.Json.JsonSerializer.Serialize(measured));
    Console.WriteLine("CHOICE " + reader.Identity.PackageSha256);
}
// Deterministic service boundary only. The real decoder and VM own all control flow.
sealed class KeyPort(string name) : IAtomicHost
{
    public ServiceResult Invoke(uint id, ReadOnlySpan<Value> args, ulong invocation) =>
        args is [{ Kind: 1, Scalar: 0 }] ? new(0, Value.String(name), "OK") : throw new Exception("not RESULTS:0");
}
sealed class EffectPorts(Dictionary<uint, string> names) : ICorePorts, IAtomicHost
{
    public readonly List<string> Trace = [];
    private ulong token;
    private long result = 10;
    public ulong NextInvocationId() => ++token;
    public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong id)
    {
        if (id != (ulong)Trace.Count + 1) throw new Exception("invocation id");
        string name = names[capability];
        Trace.Add(name);
        switch (name)
        {
            case "RESULT" when args is [{ Kind: 1, Scalar: 0 }]: return new(0, Value.I64(result), "OK");
            case "host.clear_memory" when args.IsEmpty:
                result = 20;
                return new(0, default, "OK");
            case "host.random" when args is [{ Kind: 1, Scalar: 11 }]: return new(0, Value.I64(3), "OK");
            default: throw new Exception(name);
        }
    }
    public void Accept(in Answer answer) => throw new Exception();
    public int Draw(uint site, int count) => throw new Exception();
    public void Say(ReadOnlySpan<Rendered> text, uint style, byte flags) => throw new Exception();
}
sealed class Ports : ICorePorts, IAtomicHost
{
    public readonly List<Answer> Accepted = [];
    public void Accept(in Answer answer) => Accepted.Add(answer);
    public int Draw(uint site, int count) => throw new Exception();
    public ulong NextInvocationId() => throw new Exception();
    public void Say(ReadOnlySpan<Rendered> text, uint style, byte flags) => throw new Exception();
    public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong id) => throw new Exception();
}
''', encoding='utf-8')
        sdk = ROOT / '.local/win-wave1/sdk9/dotnet.exe'
        abi = launch._receipt(dev.env['ERATW_N01_IDENTITY'])['hostAbiAndTablesSha256']
        result = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project', str(project), '--',
                                 abi, stamp['pack_sha256'], str(service_pack), identity['hostAbiAndTablesSha256'],
                                 grant_digest(grants).hex(), str(effect_pack), effect_identity['hostAbiAndTablesSha256'],
                                 str(dispatch_pack), dispatch_id['hostAbiAndTablesSha256'], *map(str, paths)], cwd=tmp_path,
                                env={**os.environ, 'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                                     'DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE': '1'},
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, encoding='utf-8', errors='replace')
        assert result.returncode == 0, result.stdout
        assert result.stdout.splitlines().count('SITES ' + identity['packageSha256']) == 1, result.stdout
        assert result.stdout.splitlines().count('EFFECTS ' + effect_identity['packageSha256']) == 1, result.stdout
        assert result.stdout.splitlines().count('CHOICE ' + stamp['pack_sha256']) == 2, result.stdout
        samples = [json.loads(line[4:]) for line in result.stdout.splitlines() if line.startswith('HOT ')]
        assert len(samples) == len(paths), result.stdout
        for row in samples:
            assert row['status'] == 'PASS' and row['complete'] and not row['dropped'], json.dumps(row)
            assert row['constant_hits'] == row['constant_requests'] == 2 and row['constant_regex_constructions'] == 0
            assert row['route_hits'] == row['route_preparations'] == row['route_reused'] == len(routes)
            assert row['route_bytes'] == 0
            assert row['dynamic_changes'] > 0 and row['route_misses'] > 0 and row['steady_misses'] == 0
            assert row['probePoints'] and row['unexpectedStacks'] == [] and row['unclassifiedRouteStacks'] == []
            for name in ('temp_dictionary', 'temp_array', 'concat_key'):
                assert row[f'route_{name}_allocations'] == row[f'route_{name}_bytes'] == 0


class LaunchTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.game, self.pack, self.store = (self.root / name for name in ('base', 'pack.json', 'saves'))
        self.base = self.game / 'CSV/GAMEBASE.CSV'
        self.base.parent.mkdir(parents=True)
        self.base.write_bytes(b'original')
        self.envelope = dict(format='n01-native-1', ir=66, compiler='n01.77', shared=[],
                             sources=[{'path': 'garden.story', 'digest': '0' * 64, 'encoding': 'utf-8'}],
                             units=[{'name': 'SYSTEM_TITLE'}])
        self.pack.write_text(json.dumps(self.envelope), encoding='utf-8')

    def select(self):
        return launch.prepare(self.game, self.pack, self.store)

    def test_sound_capability_is_derived_only_from_explicit_content(self):
        from unittest.mock import patch
        with patch.dict(os.environ, {'ERATW_N01_SOUND_ROOT': str(self.root / 'other')}):
            self.assertIsNone(launch.sound_directory(self.game))
            with self.select() as session:
                self.assertNotIn('ERATW_N01_SOUND_ROOT', session.env)
            sound = self.root / 'sound'
            sound.mkdir()
            self.assertEqual(launch.sound_directory(self.root), sound)
            with launch.prepare(self.game, self.pack, self.store, sound_root=sound) as session:
                self.assertEqual(session.env['ERATW_N01_SOUND_ROOT'], str(sound))
                self.assertEqual(os.environ['ERATW_N01_SOUND_ROOT'], str(self.root / 'other'))
            with self.assertRaisesRegex(ValueError, 'sound directory'):
                with launch.prepare(self.game, self.pack, self.store, sound_root=self.root):
                    pass

    def test_cli_requires_explicit_choice_and_base(self):
        for args, reason in ((['--n01-pack', str(self.pack)], 'CSV-only'),
                             (['--n01-save-root', str(self.store)], 'requires --n01-pack')):
            run = subprocess.run([sys.executable, '-B', 'tools/run_player.py', '--upstream', str(self.root), *args],
                                 cwd=ROOT, capture_output=True, text=True)
            self.assertEqual(run.returncode, 2)
            self.assertIn(reason, run.stderr)
        self.assertFalse(self.store.exists())

    def test_child_only_selection_and_frozen_inputs(self):
        before = self.pack.read_bytes()
        probe = ('import os,json; print(json.dumps({k:v for k,v in os.environ.items() '
                 'if k.upper().startswith("ERATW_N01_")}))')
        def read_child(env):
            return json.loads(subprocess.check_output([sys.executable, '-I', '-B', '-c', probe], env=env))
        prior = os.environ.copy()
        try:
            os.environ.update(ERATW_N01_PACK='old', ERATW_N01_SHA256='stale', eratw_n01_other='junk')
            self.assertEqual(read_child(launch.clean_environment()), {})
            with self.select() as session:
                selected = Path(session.env['ERATW_N01_PACK'])
                self.assertTrue(selected.is_absolute())
                self.assertEqual(read_child(session.env), {'ERATW_N01_PACK': str(selected),
                                                          'ERATW_N01_SHA256': sha256(before).hexdigest()})
                self.assertEqual(os.environ['ERATW_N01_PACK'], 'old')
                self.assertFalse(selected.is_relative_to(session.game))
                self.assertNotIn(str(self.pack), host_command(self.root, 'godot', session.game, [], []))
                self.pack.write_bytes(b'replaced')
                self.base.write_bytes(b'changed')
                self.assertEqual(selected.read_bytes(), before)
                self.assertEqual((session.game / 'CSV/GAMEBASE.CSV').read_bytes(), b'original')
                session.verify()
                selected.write_bytes(b'changed during build')
                with self.assertRaisesRegex(ValueError, 'snapshot'):
                    session.verify()
            self.assertFalse(selected.exists())
        finally:
            for key in ('ERATW_N01_PACK', 'ERATW_N01_SHA256', 'eratw_n01_other'):
                if key in prior:
                    os.environ[key] = prior[key]
                else:
                    os.environ.pop(key, None)

    def test_no_scripts_saves_or_links_in_base(self):
        for name in ('ERB', 'CSV/injected.ErH', 'CSV/old.ERB', 'CSV/input.story', 'save00.sav'):
            bad = self.game / name
            bad.write_bytes(b'not data')
            with self.subTest(name=name), self.assertRaises(ValueError), self.select():
                self.fail('Unexpected file accepted')
            bad.unlink()
        os.link(self.base, self.root / 'other.csv')
        with self.assertRaises(ValueError), self.select():
            self.fail('Hardlink accepted')
        self.assertFalse(self.store.exists())

    def test_csv_bound_slot_requires_exact_runtime_table(self):
        from tools.authoring.validation import inspect_tree
        from tools.n01.pack import _encode, compile_pack
        author = self.root / 'author'
        (author / 'CSV').mkdir(parents=True)
        table = b'7,GardenSeed\r\n'
        (author / 'CSV/FLAG.CSV').write_bytes(table)
        (author / 'CSV/GAMEBASE.CSV').write_bytes(self.base.read_bytes())
        (author / 'garden.erb').write_bytes(b'@SYSTEM_TITLE\nFLAG:GardenSeed = 1\nRETURN 0\n')

        # The legacy envelope matches table names case-insensitively. Build its
        # fixture from the same IR and source digests as the binary candidate.
        build, _ = inspect_tree(author)
        unit, = build.files['garden.erb']
        self.envelope['sources'] = [dict(path=s.path, digest=s.digest, encoding=s.encoding)
                                    for s in build.manifest]
        self.envelope['units'][0]['ops'] = _encode(unit.ops, {}, 'garden.erb')
        self.pack.write_text(json.dumps(self.envelope), encoding='utf-8')
        op = json.loads(self.pack.read_bytes())['units'][0]['ops'][0]
        self.assertEqual(op['value']['dest']['indices'], [7])

        binary = self.root / 'native.etw'
        binary.write_bytes(compile_pack(author))
        self.assertEqual(binary.read_bytes()[:8], b'ETWKJ001')
        for pack, name, error in ((self.pack, 'flag.csv', 'CSV dependency'),
                                  (binary, 'FLAG.CSV', 'PACK_CAPABILITY.*CSV mismatch')):
            runtime = self.base.with_name(name)
            store = self.root / ('saves-' + pack.suffix[1:])
            for data in (None, b'8,GardenSeed\r\n', b'7,GardenSeed\n'):
                if data is not None:
                    runtime.write_bytes(data)
                with self.subTest(pack=pack.name, data=data), self.assertRaisesRegex(ValueError, error):
                    with launch.prepare(self.game, pack, store):
                        self.fail('Missing or different FLAG table admitted')
                self.assertFalse(store.exists())
            runtime.write_bytes(table)
            with launch.prepare(self.game, pack, store) as session:
                session.verify()
            if pack == self.pack:
                # Same bytes with a different filename must fail the binary ABI check.
                with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY.*CSV mismatch'):
                    with launch.prepare(self.game, binary, self.store):
                        self.fail('Unbound binary table name admitted')
                self.assertFalse(self.store.exists())
            runtime.unlink()

    def test_csv_manifest_must_map_one_to_one_without_flattening(self):
        entry = dict(path='CSV/GAMEBASE.CSV', digest=sha256(self.base.read_bytes()).hexdigest(), encoding='utf-8')
        for names in (['CSV/gamebase.csv', 'csv/GAMEBASE.CSV'], ['other/GAMEBASE.CSV'],
                      ['GAMEBASE.CSV'], ['CSV/sub/GAMEBASE.CSV'], ['CSV/../GAMEBASE.CSV']):
            manifest = self.envelope['sources'] + [dict(entry, path=name) for name in names]
            self.pack.write_text(json.dumps(dict(self.envelope, sources=manifest)), encoding='utf-8')
            with self.subTest(names=names), self.assertRaisesRegex(ValueError, 'CSV dependency'), self.select():
                self.fail('Invalid CSV manifest admitted')
        self.assertFalse(self.store.exists())

    def test_preserves_native_chara_subdirectory_and_snapshot(self):
        chara = self.game / 'CSV/Chara/Chara0.csv'
        chara.parent.mkdir()
        chara.write_bytes(b'NO,0\r\n')
        manifest = self.envelope['sources'] + [dict(path='CSV/Chara/Chara0.csv',
            digest=sha256(chara.read_bytes()).hexdigest(), encoding='utf-8'),
            dict(path='resources/portrait/Face.csv', digest='1'*64, encoding='utf-8'),
            dict(path='ERB/author/Face.csv', digest='2'*64, encoding='utf-8')]
        self.pack.write_text(json.dumps(dict(self.envelope, sources=manifest)), encoding='utf-8')
        with self.select() as session:
            self.assertEqual((session.game / 'CSV/Chara/Chara0.csv').read_bytes(), b'NO,0\r\n')
            session.verify()
        (chara.parent / 'unwanted.ERB').write_bytes(b'no')
        with self.assertRaisesRegex(ValueError, 'CSV files only'), self.select():
            self.fail('An ERB inside CSV/Chara was admitted')

    def test_never_adopt_loose_legacy_slots(self):
        self.store.mkdir()
        old = self.store / 'save00.sav'
        old.write_bytes(b'not a managed slot')
        with self.assertRaisesRegex(ValueError, 'save store'), self.select():
            self.fail('Legacy slot admitted')
        self.assertEqual(list(self.store.iterdir()), [old])
        self.assertEqual(old.read_bytes(), b'not a managed slot')

    def test_bad_version_or_ambiguous_title(self):
        for changes in ({'ir': 65}, {'ir': 66.0}, {'compiler': 'n01.76'}, {'shared': None},
                        {'shared': [{}]}, {'shared': [{'chara': 1}]}, {'format': 'unknown'},
                        {'units': []}, {'units': self.envelope['units'] * 2}):
            self.pack.write_text(json.dumps(self.envelope | changes), encoding='utf-8')
            with self.subTest(changes=changes), self.assertRaises(ValueError), self.select():
                self.fail('Invalid envelope accepted')
        self.pack.write_bytes(b'{"ir":65,"ir":66}')
        with self.assertRaisesRegex(ValueError, 'Duplicate'), self.select():
            self.fail('Duplicate field accepted')
        self.assertFalse(self.store.exists())

    def test_locked_until_exit_and_unpublished_writes_are_not_restored(self):
        with self.select() as session:
            (session.game / 'save00.sav').write_bytes(b'unpublished')
            command = ('from pathlib import Path; from tools.n01.launch import exclusive; import sys\n'
                       'try:\n with exclusive(Path(sys.argv[1])): sys.exit(1)\n'
                       'except ValueError as e: sys.exit(0 if "busy" in str(e) else 2)')
            subprocess.run([sys.executable, '-B', '-c', command, str(self.store / 'session.lock')],
                           cwd=ROOT, check=True)
        with self.select() as session:
            self.assertFalse((session.game / 'save00.sav').exists())

    def test_first_publish_interrupted_before_rename_then_retried(self):
        from unittest.mock import patch
        with self.select() as session:
            (session.game / 'save00.sav').write_bytes(b'first')
            with patch.object(Path, 'rename', autospec=True, side_effect=OSError('interrupted')) as rename:
                with self.assertRaisesRegex(OSError, 'interrupted'):
                    session.publish()
            rename.assert_called_once()
            staged, destination = rename.call_args.args
            self.assertEqual(destination, session.vault)
            self.assertFalse(destination.exists())
            generation = (staged / 'current').read_text(encoding='ascii')
            self.assertEqual((staged / generation / 'save00.sav').read_bytes(), b'first')
        with self.select() as retry:
            self.assertFalse((retry.game / 'save00.sav').exists())
            (retry.game / 'save00.sav').write_bytes(b'retry')
            retry.publish()
        with self.select() as reopened:
            self.assertEqual((reopened.game / 'save00.sav').read_bytes(), b'retry')

    def test_first_publish_never_adopts_a_partition_without_current(self):
        with self.select() as session:
            (session.game / 'save00.sav').write_bytes(b'first')
            session.vault.mkdir()
            with self.assertRaisesRegex(ValueError, 'no current'):
                session.publish()
        with self.assertRaisesRegex(ValueError, 'no current'), self.select():
            self.fail('Unknown partition admitted')
        self.assertEqual(list(session.vault.iterdir()), [])

    def test_interrupted_session_cannot_block_or_publish_over_current(self):
        with self.select() as session:
            (session.game / 'save00.sav').write_bytes(b'published')
            session.publish()
            pointer = session.vault / 'current'
            original = pointer.read_bytes()
        # Exit only our disposable child without unwinding the temporary directory.
        command = ('import os, sys\nfrom pathlib import Path\nfrom tools.n01.launch import prepare\n'
                   'with prepare(*map(Path, sys.argv[1:])) as session:\n'
                   ' (session.game / "save00.sav").write_bytes(b"unpublished")\n'
                   ' os._exit(17)')
        proc = subprocess.run([sys.executable, '-B', '-c', command, self.game, self.pack, self.store], cwd=ROOT)
        self.assertEqual(proc.returncode, 17)
        abandoned, = self.store.glob('session-*')
        with self.select() as fresh:
            self.assertNotEqual(fresh.game.parent, abandoned)
            fresh.verify()
            self.assertEqual((fresh.game / 'save00.sav').read_bytes(), b'published')
            fresh.publish()
        self.assertEqual(pointer.read_bytes(), original)
        self.assertEqual((abandoned / 'game/save00.sav').read_bytes(), b'unpublished')
        impostor = self.store / 'session-12345678'
        impostor.write_bytes(b'not a directory')
        with self.assertRaisesRegex(ValueError, 'save store'), self.select():
            self.fail('Unexpected file accepted as workspace')

    def test_generation_ledger_rejects_copy_and_preserves_previous_slot(self):
        # Opaque bytes exercise the store; no attempt to interpret them as a native save.
        with self.select() as session:
            vault = session.vault
            (session.game / 'sav').mkdir()
            (session.game / 'sav/save00.sav').write_bytes(b'first')
            session.publish()
        with self.select() as session:
            slot = session.game / 'sav/save00.sav'
            self.assertEqual(slot.read_bytes(), b'first')
            slot.write_bytes(b'second')
            session.publish()
        self.assertEqual({p.read_bytes() for p in vault.rglob('*.sav')}, {b'first', b'second'})
        self.base.write_bytes(b'another game')
        with self.select() as session:
            self.assertNotEqual(vault, session.vault)
            self.assertFalse(list(session.game.rglob('*.sav')))
        self.base.write_bytes(b'original')
        self.pack.write_bytes(self.pack.read_bytes() + b'\n')
        with self.select() as session:
            self.assertNotEqual(vault, session.vault)
            other = session.vault
        shutil.copytree(vault, other)
        with self.assertRaisesRegex(ValueError, 'Foreign'), self.select():
            self.fail('Foreign generation accepted')
        self.pack.write_bytes(self.pack.read_bytes().rstrip())
        active = vault / (vault / 'current').read_text(encoding='ascii')
        (active / 'sav/save00.sav').write_bytes(b'substituted')
        with self.assertRaisesRegex(ValueError, 'Foreign'), self.select():
            self.fail('Substituted slot accepted')

    def test_recovery_nonzero_keeps_session_and_exports_only_explicit_choice(self):
        inputs = self.game, self.pack, self.store
        with self.select() as first:
            (first.game / 'save00.sav').write_bytes(b'published')
            first.publish()
        with self.select() as session:
            (session.game / 'setting.json').write_bytes(b'{}')
            command = [sys.executable, '-B', '-c',
                       'from pathlib import Path; Path("save00.sav").write_bytes(b"interrupted"); raise SystemExit(17)']
            self.assertEqual(session.run(command, cwd=session.game, env=session.env), 17)
        sources = json.loads(json.dumps(launch.recovery_sources(*inputs)))
        source, = (s for s in sources if s['id'] == session.game.parent.name)
        self.assertEqual(source['slots'], ['save00.sav'])
        destination = self.root / 'copy/n01-saves'
        launch.recover_to(*inputs, source['id'], destination)
        with launch.prepare(self.game, self.pack, destination) as recovered:
            recovered.verify()
            self.assertEqual((recovered.game / 'save00.sav').read_bytes(), b'interrupted')
        with self.assertRaises(ValueError):
            launch.recover_to(*inputs, source['id'], destination)
        with self.select() as fresh:
            self.assertEqual((fresh.game / 'save00.sav').read_bytes(), b'published')
        self.assertEqual((session.game / 'save00.sav').read_bytes(), b'interrupted')

    def test_recovery_publish_failure_retains_but_rechecks_snapshot_under_lock(self):
        from unittest.mock import patch
        inputs = self.game, self.pack, self.store
        with self.select() as session:
            (session.game / 'save00.sav').write_bytes(b'candidate')
            with patch.object(Path, 'rename', side_effect=OSError('interrupted')):
                with self.assertRaisesRegex(OSError, 'interrupted'):
                    session.run([sys.executable, '-B', '-c', 'pass'], cwd=self.root, env=session.env)
        self.assertFalse(session.vault.exists())
        source, = launch.recovery_sources(*inputs)
        destination = self.root / 'n01-saves'
        with self.select(), self.assertRaisesRegex(ValueError, 'busy'):
            launch.recover_to(*inputs, source['id'], destination)
        (session.game / 'CSV/GAMEBASE.CSV').write_bytes(b'foreign')
        with self.assertRaises(ValueError):
            launch.recover_to(*inputs, source['id'], destination)
        self.assertFalse(destination.exists())

    def test_recovery_valid_history_survives_broken_current(self):
        inputs = self.game, self.pack, self.store
        with self.select() as first:
            (first.game / 'sav').mkdir()
            (first.game / 'sav/save01.sav').write_bytes(b'first')
            first.publish()
        pointer = first.vault / 'current'
        previous = pointer.read_text(encoding='ascii')
        with self.select() as second:
            (second.game / 'sav/save01.sav').write_bytes(b'second')
            self.assertEqual(second.run([sys.executable, '-B', '-c', 'pass'], cwd=self.root, env=second.env), 0)
        self.assertFalse(second.game.parent.exists())
        self.assertEqual({s['id']: s['current'] for s in launch.recovery_sources(*inputs)},
                         {previous: False, pointer.read_text(encoding='ascii'): True})
        pointer.write_bytes(b'broken')
        self.assertIn(previous, [s['id'] for s in launch.recovery_sources(*inputs)])
        destination = self.root / 'n01-saves'
        launch.recover_to(*inputs, previous, destination)
        with launch.prepare(self.game, self.pack, destination) as recovered:
            self.assertEqual((recovered.game / 'sav/save01.sav').read_bytes(), b'first')
        self.assertEqual(pointer.read_bytes(), b'broken')


if __name__ == '__main__':
    unittest.main()
