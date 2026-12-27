"""Exercise the 34 sender contracts against 4.981 and independent v1 fixtures."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path
import subprocess
from types import SimpleNamespace

from tools.n01 import kojo_relink as c, w4_abcd_facade as w
from tools.n01.binary_pack import encode_programs
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import Op, Span, Unit, TIER_SEND
from tools.n01.kojo_core import (Branch, CoreCall, CoreExpr, CoreNode, CoreProgram, Entry, Interact,
                                 NodeRef, Return, Say, Segment)
from tools.n01.terms import Format, FormCall, Literal, Parameter, Slot


def _cases():
    # W1 declaration coordinates from the 10-w4-relink brief. No game body text.
    personal = 'ERB/口上・メッセージ関連/個人口上/'
    book = personal + '049 Satori [さとり]/天空录觉/M_KOJO_K49_'
    for i, line in enumerate((380, 418, 613), 1):
        yield (106, book+'イベント.ERB', line, f'M_KOJO_SPEVENT_K49_{i}')
    numbers = (*range(5, 9), *range(11, 17), *range(18, 31))
    for i, line in zip(numbers, (1513, 1545, 1712, 1917, 2439, 2525, 2732, 2778, 2852, 3189,
                                 4040, 4263, 4429, 4582, 4770, 5605, 5683, 5736, 5784, 6068,
                                 6213, 6512, 6558), strict=True):
        yield (196, book+'イベント.ERB', line, f'M_KOJO_EVENT_K49_{i}')
    for name, line in zip(('登下校', '食事', 'BATH', 'SLEEPING', 'OYASUMI', 'TOY', 'OTHER'),
                          (126, 137, 150, 161, 172, 177, 188), strict=True):
        yield (194, book+'育児イベント.ERB', line, 'M_KOJO_EVENT_K49_CHILD_RAISING_'+name)
    yield (196, personal+'097 Seija [正邪]/OwO自制正邪/NO.1M_KOJO_K97_OwO_事件系.ERB', 1215, 'M_KOJO_EVENT_K97_12')


def test_original_sender_signatures_buttons_and_unpublished_bodies():
    """Exercise physical source and lowering independently of W1 admission."""
    import pytest
    from tests.n01_linked import original_scripts
    from tools.n01 import w4_d_pack as daily
    from tools.n01.binary_pack import full_layout
    from tools.n01.compiler import lower
    from tools.n01.kojo_candidate import FullInventory
    from tools.n01.terms import Call, calls
    from tools.n01.trace_sources import source_root

    root = source_root()
    if not root.is_dir():
        pytest.skip('4.981 PA_SOURCE required')
    default_path = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_絶頂.ERB'
    scripts = {p for _, p, _, _ in _cases()} | {c.SENDER, default_path} | daily._BUTTON_FILES.keys()
    # Real method declarations used by the sender and these books. No route
    # manifest, replacement method, or edited copy of the source is involved.
    raw, manifest, sy, _ = original_scripts(root, scripts | {
        'ERB/COMMON.ERB', 'ERB/魔改内容/Misc.ERB', 'ERB/衣服/PANTS.ERB',
        'ERB/MOVEMENTS/物件関連/COMMON2.ERB', 'ERB/MOVEMENTS/物件関連/PLACE_拠点共通.ERB',
        'ERB/イベント関連/AFTER_AFFAIR.ERB', 'ERB/魔改内容/qol/QOL_TIMESTOP.ERB',
        'ERB/魔改内容/TRANSLATION/DISH_TASTE.ERB', 'ERB/ステータス計算関連/COUNTER/COUNTER_MESSAGE.ERB',
        'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB',
    })
    assert manifest[c.SENDER].digest == c.SENDER_SHA
    units = {(p, u.header.line): u for p in scripts
             for u in lower(raw[p], author=False, aliases={}, symbols=sy, source_path=p)}
    sender = units[c.SENDER, 17]
    assert sender.name == 'kojo_message_send' and not sender.issues
    # The 35th call sends no values. The original declaration supplies ARG.
    default = units[default_path, 1725]
    assert default.name == 'm_kojo_message_palamcng_f_k49' and not default.issues
    assert [op.kind for op in sender.ops if op.at.line == 498] == ['try-form']
    assert Call(default.name, ()).values_for(default.params) == (0,)
    sites = {o.at.line: o.value.args for o in sender.ops if o.kind == 'try-form-args'}
    for path, spans in daily._BUTTON_SPANS.items():
        choices = [o for (p, _), u in units.items() if p == path for o in u.ops if o.kind == 'w4-binput']
        assert {o.at: o.value[0] for o in choices} == spans
        assert all(daily.button_bound(manifest[path], o) for o in choices)

    rows, owners, events, scopes = [], {}, {}, {}
    for site, path, line, event in _cases():
        loc = path, line
        u, owner = units[loc], c.book(path)
        assert not u.issues and u.source_name == _source_name(owner[0], event)
        args = sites[site]
        assert args == tuple(Slot(bank, (i,)) for bank, i in c.INPUTS[site])
        assert tuple(Call(u.name, args).values_for(u.params)) == args
        if any(any(calls(op.value)) for op in u.ops):
            continue
        rows.append((manifest[path], u, None))
        owners[loc], scopes[loc] = owner[:2], owner
        events[loc] = ('kojo', *owner[:2], 'event', event, '')

    # The 13 leaves require no external calls. No parameterized body is
    # published as an unqualified event when the sender proof is absent.
    inv = FullInventory(tuple(manifest.values()), rows, [], owners, events, {}, {}, {}, True,
                        symbols=sy, scopes=scopes)
    data, metrics, _ = full_layout(inv, {'op': {}})
    assert data is None and metrics['compiledUnits'] == len(rows) == 13
    assert metrics['routedEvents'] == 0 and metrics['pendingRouteKeys'] == 13
    loc, = [k for k, v in events.items() if v[4] == 'M_KOJO_EVENT_K49_21']
    assert [o.at.line for o in units[loc].ops if o.kind == 'wait' and 4712 <= o.at.line <= 4717] == [4712, 4717]
    for change in (dict(scopes={}), dict(owners={}), dict(events={}), dict(manifest=())):
        altered = replace(inv, blocked=[], **change)
        full_layout(altered, {'op': {}})
        assert (*loc, 'SPEC_CONFLICT: unreachable core records') in altered.blocked


def _source_name(actor, event):
    return event.replace('M_KOJO_', 'M_KOJO_OwO_') if actor == 97 else event


def _physical():
    source = SimpleNamespace(path=c.SENDER, digest=c.SENDER_SHA)
    def at(n):
        return next((pin for pin in TIER_SEND if n in (194, 196) and pin.line == n), Span(n, n*100, n*100+20))
    title = Unit('system_title', at(1), (), (), source_name='SYSTEM_TITLE')
    formal = (('ARGS', 0), ('ARG', 1), ('ARG', 2), ('ARG', 3), ('ARG', 4),
              ('ARGS', 1), ('ARGS', 2), ('ARG', 5), ('ARG', 6), ('ARG', 7))
    params = tuple(Parameter(Slot(n, (i,)), Literal('') if n == 'ARGS' else 0) for n, i in formal)
    sender = Unit('kojo_message_send', at(17), (), (), params=params, source_name='KOJO_MESSAGE_SEND')
    units = [(source, title, None), (source, sender, None)]
    programs, provenance, links, owners = [], {}, c.Relinks(), {}
    void = CoreExpr(0, None, (), 0)
    selector = 'M_KOJO_EVENT_K49_CHILD_RAISING_BATH'
    initial = (selector, 3, 5, -17, 219, 'spring', '春雪', 6, 7, 8)
    inputs = tuple(CoreExpr(2, v, (), 2) if type(v) is str else CoreExpr(1, v, (), 1) for v in initial)
    invoke = CoreNode(7, (at(1),), Entry(1, 0, ()), CoreCall(NodeRef(2, 1), inputs, 0, NodeRef(1, 2)))
    programs.append(CoreProgram((invoke, CoreNode(6, (at(1),), None, Return(0, void))), 1, 'SYSTEM_TITLE', 1, (), 0))
    provenance[1] = {at(1): [(c.SENDER, c.SENDER_SHA, at(1))]}
    branches, calls, names = [], [], {106: [], 194: [], 196: []}
    ids = [*(f'F007.{n:03}' for n in (*range(12, 15), *range(18, 22), *range(24, 30), *range(31, 44))),
           *(f'F094.{n:03}' for n in range(12, 19)), 'F040.012']
    slot_types = tuple(v.type for v in inputs)
    for block, (line, path, header, event) in enumerate(_cases(), 3):
        actor, author, _ = c.book(path)
        name = _source_name(actor, event)
        key = ('kojo', actor, author, 'event', event, '')
        loc = path, header
        owners[loc] = (actor, author)
        digest = sha256(('test body ' + path).encode()).hexdigest()
        links.rows[loc] = (dict(entry=name, source_sha256=digest, function_id=ids[block-3],
                                coverage_kind='ORIGINAL_AUTHOR'), 'event')
        links.senders[key] = line, loc
        params = (Parameter(Slot('ARG', (0,)), 0), Parameter(Slot('ARG', (1,)), 0))
        if line == 194:
            params = (Parameter(Slot('ARGS', (0,)), Literal('')), *params)
        unit = Unit(name.casefold(), at(header), (), (), params=params, source_name=name)
        units.append((SimpleNamespace(path=path, digest=digest), unit, None))
        names[line].append((name.casefold(), ('pass',)*len(params)))
        condition = CoreExpr(6, 6, (CoreExpr(5, 1, (), 2), CoreExpr(2, event, (), 2)), 3)
        branches.append((condition, NodeRef(2, len(calls)+2)))
        operands = tuple(CoreExpr(5, formal.index(cell)+1, (), 2 if cell[0] == 'ARGS' else 1)
                         for cell in c.INPUTS[line])
        calls.append(CoreNode(7, (at(line),), None, CoreCall(NodeRef(block, 1), operands, 0, NodeRef(2, 36))))
        types = (2, 1, 1) if line == 194 else (1, 1)
        args = [CoreExpr(5, i, (), t) for i, t in enumerate(types, 1)]
        sites = [at(header+i) for i in (1, 2, 3)]
        nodes = (CoreNode(4, (sites[0],), Entry(1, 0, types),
                          Interact(1, 1, 0, (), void, void, (), NodeRef(block, 2), None, None, None)),
                 CoreNode(1, (sites[1],), None,
                          Say(tuple(Segment(2, a) for a in args), 0, 0, NodeRef(block, 3))),
                 CoreNode(6, (sites[2],), None, Return(1, args[-1])))
        programs.append(CoreProgram(nodes, 1, name, block, types, 1))
        provenance[block] = {s: [(path, digest, s)] for s in sites}
    ops = tuple(Op('try-form-args', FormCall(Format((Slot('ARGS', (0,)),)),
                   tuple(Slot(n, (i,)) for n,i in c.INPUTS[ln])), at(ln), routes=tuple(arms))
                for ln, arms in names.items())
    units[1] = source, replace(sender, ops=ops), None
    choose = CoreNode(2, (at(18),), Entry(1, 0, slot_types), Branch(tuple(branches), NodeRef(2, 36)))
    body = (choose, *calls, CoreNode(6, (at(197),), None, Return(0, void)))
    programs.insert(1, CoreProgram(body, 1, 'KOJO_MESSAGE_SEND', 2, slot_types, 0))
    provenance[2] = {s: [(c.SENDER, c.SENDER_SHA, s)] for n in body for s in n.sources}
    events = {loc: k for k, (_, loc) in links.senders.items()}
    public = ('public', 0xffffffff)
    inv = w._Inventory((), units, [], owners, events, {}, {}, {}, True, physical_count=len(units),
                       scopes={(c.SENDER, 17): public})
    inv.shared_edges = {(public, row['entry'].casefold()): c.book(p) for (p, _), (row, _) in links.rows.items()}
    inv.w4_links = links
    inv.w4_sender_keys = {k: loc for k, (_, loc) in links.senders.items()}
    inv.w4_sender_sites = {(c.SENDER, ln, k): loc for k, (ln, loc) in links.senders.items()}
    return inv, programs, provenance


def _fixture():
    inv, programs, provenance = _physical()
    routes = []
    inv, programs, provenance, emitted, delta = w._frame_layout(inv, programs, provenance, routes)
    assert len(routes) == emitted == delta == 34
    return inv, programs, provenance, routes


def test_only_the_original_typed_arm_can_publish():
    inv, programs, provenance = _physical()
    sender = programs[1]
    first = sender.nodes[1]
    args = first.value.args
    child = programs[first.value.target.block - 1]
    key = next(k for k in inv.events.values() if k[4] == child.source_name)
    original = len(programs)
    for replacement in (args[::-1], (CoreExpr(1, 7, (), 1), args[-1]), (args[0], args[0])):
        changed = replace(first, value=first.value._replace(args=replacement))
        altered = replace(sender, nodes=(sender.nodes[0], changed, *sender.nodes[2:]))
        routes = []
        _, _, _, extra, _ = w._frame_layout(inv, [programs[0], altered, *programs[2:]], provenance, routes)
        assert extra == 33 and key not in dict(routes)
    # A REF specialization at the same source coordinate must not take the
    # original's route. Its block is part of the shim numbering space only.
    wait, say, tail = child.nodes
    clone = replace(child, block=original+1, nodes=(
        replace(wait, value=wait.value._replace(accepted=NodeRef(original+1, 2))),
        replace(say, value=say.value._replace(next=NodeRef(original+1, 3))), tail))
    extended = replace(inv, units=[*inv.units, inv.units[child.block-1]])
    provenance[clone.block] = provenance[child.block]
    routes = [(key, clone.block)]
    _, emitted, _, extra, delta = w._frame_layout(extended, [*programs, clone], provenance, routes)
    assert extra == 34 and delta == 33 and min(dict(routes).values()) == original+2
    assert emitted[dict(routes)[key]-1].nodes[0].value.target == NodeRef(child.block, child.entry)
    routes = []
    _, _, _, extra, _ = w._frame_layout(inv, [p for p in programs if p != sender], provenance, routes)
    assert extra == 0 and not routes
    counts = dict(titleBound=True, routedEvents=0, compiledRefExtraBlocks=1)
    data = w.encode_layout([*programs, clone], provenance, routes=[], inventory=extended, metrics=counts)
    verify_package(data, native=True, tables=())
    assert counts['routedEvents'] == counts['w4FrameShims'] == 34
    assert counts['compiledRefExtraBlocks'] == 1 and counts['pendingRouteKeys'] == 0


def test_typed_sender_routes_through_v1_reader(tmp_path):
    inv, programs, provenance, routes = _fixture()
    def write(name, ps=programs, prov=provenance, keys=routes):
        data = encode_programs(ps, prov, routes=keys, inventory=inv, metrics={})
        target = tmp_path / (name + '.etw')
        target.write_bytes(data)
        return target

    valid = write('valid')
    abi = verify_package(valid.read_bytes(), native=True, tables=())['hostAbiAndTablesSha256']
    key, block = next((k, b) for k, b in routes if k[4] == 'M_KOJO_EVENT_K49_5')
    adapter = programs[block-1]
    call, end = adapter.nodes
    site, = provenance[block]
    sender, header, body = provenance[block][site]
    bad = [write('alias', keys=routes+[((*key[:4], 'alias', ''), block)]),
           write('author', keys=[(k if k != key else (*k[:2], 'other', *k[3:]), b) for k, b in routes]),
           write('line', prov=provenance|{block: {site: [(*sender[:2], site._replace(line=194)), header, body]}}),
           write('header', prov=provenance|{block: {site: [sender, (*header[:2], header[2]._replace(line=1545)), body]}})]
    def changed(name, value):
        nodes = (replace(call, value=value), end)
        return write(name, ps=[replace(p, nodes=nodes) if p.block == block else p for p in programs])
    bad.append(changed('slots', call.value._replace(args=call.value.args[::-1])))
    bad.append(changed('target', call.value._replace(target=NodeRef(call.value.target.block+1, 1))))
    # A perfectly shaped adapter is insufficient if the physical sender
    # passes a literal, reverses its two integers or lost the actual arm.
    caller = programs[1]
    arm = next(n for n in caller.nodes if n.tag == 7 and n.value.target == call.value.target)
    for name, value in (('constant', arm.value._replace(args=(CoreExpr(1, 7, (), 1), arm.value.args[-1]))),
                        ('reversed', arm.value._replace(args=arm.value.args[::-1])),
                        ('absent', arm.value._replace(target=NodeRef(arm.value.target.block+1, 1)))):
        nodes = tuple(replace(n, value=value) if n == arm else n for n in caller.nodes)
        bad.append(write(name, ps=[programs[0], replace(caller, nodes=nodes), *programs[2:]]))
    bad.append(write('digest', prov={n: {s: [(p, '1'*64 if p == c.SENDER else d, a) for p,d,a in refs]
                                           for s, refs in spans.items()} for n, spans in provenance.items()}))
    sdk = Path(__file__).resolve().parents[1] / '.local/win-wave1/sdk9/dotnet.exe'
    result = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                             'tests/kojo-core-tests', '--', '--w4-sender', abi, valid, *bad],
                            capture_output=True, text=True, timeout=90)
    assert result.returncode == 0, result.stdout + result.stderr
