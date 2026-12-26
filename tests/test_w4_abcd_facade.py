from collections import Counter
import csv
from dataclasses import replace
from hashlib import sha256
from types import SimpleNamespace as NS

import pytest

from tools.n01 import kojo_relink as c, w4_abcd_facade as w, w4_d_pack as d
from tools.n01 import kojo_dispatch as dispatch
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import Op, Span, Unit, lower
from tools.n01.kojo_core import CoreCall, CoreExpr, CoreNode, CoreProgram, Entry, I64, NodeRef, Return, lower_unit
from tools.n01.kojo_slots import AUNN_COM
from tools.n01.scan_routes import _W3_PARAMETER_ROOT_IDS
from tools.n01.symbols import Symbols
from tools.n01.terms import BUILTINS, Call, Literal, Parameter, Slot
from tools.n01.trace_sources import TABLES, output_root, source_root

root = source_root()
out = output_root()
scope = Symbols(native=True, builtins=BUILTINS, engine_ordered=True, headers_known=True,
                methods=frozenset(), text_methods=frozenset(), macro_names=set())
public = ('public', 0xffffffff)


def test_a_and_d_tickets_preserve_w1_and_original_owner():
    from tools.n01.kojo22_t import _live_family
    records = w.wire.frozen_table('04-events-123.csv', *TABLES['04-events-123.csv'])
    links = c.Relinks()
    entries = d.admit(root, records, links)
    assert len(entries) == 32 and len({e.group for e in entries.values()}) == 13
    pins, gaps = {}, {}
    for r in records:
        if r['跳过CSV行'] in ('120','121'):
            n, end, fid = int(r['首行']), int(r['末行']), 'D6:'+r['跳过CSV行']
            pins[AUNN_COM,n,end,fid] = ('kojo',120,'阿吽海外版','event',r['入口'],'')
            gaps[AUNN_COM,n] = [(end, fid, 'Tier 1')]
    assert not {p[:2] for p in pins} & entries.keys()
    foreign = (23, 'W1:coincident', 'MISSING')
    gaps[AUNN_COM,17].append(foreign)
    pending, proven = w._a_tickets(pins, records, gaps)
    assert pending == {(AUNN_COM,17):[foreign]} and set(proven) == {(AUNN_COM,17),(AUNN_COM,24)}
    half = {(AUNN_COM,17):gaps[AUNN_COM,17]}
    assert w._a_tickets(pins, records, half) == (half, {})
    assert _live_family('CFLAG:ARG:WithChildCount + CFLAG:ARG:LatestChildCount') == 'CFLAG:ARG:9170 + CFLAG:ARG:9172'


def test_command_check_is_same_book_typed_and_minus_one_only():
    row = dict(actor=59, kind='event', implemented=True, conflict=False, status='same',
               book_type='实装候选', key='M_KOJO_MESSAGE_SCOM_K59_300')
    pri, spec, body = lower(b'@PRIORITY(ARG,ARGS)\nRETURN 0\n@SPEC\nRETURN 1\n@WRAP\nRETURN 0\n',
                            author=False, aliases={}, symbols=scope)
    declared = {u.name:{'kind':'auxiliary'} for u in (pri,spec)}
    peers = {u.name:u for u in (pri,spec)}
    present = lambda priority: 'priority' if priority else 'spec'
    command = w.project_command(row, scope, present, peers.get, declared, None)
    args = (300, Literal('SCOM'))
    index = next(i for i,o in enumerate(command.entry) if o.value == Call('priority', args))
    condition, reset, fallback, end = command.entry[index+1:index+5]
    assert condition.value.args == (Slot('RESULT',(0,)), -1) and reset.value.value == 0
    assert fallback.value == Call('spec',()) and end.kind == 'end'
    assert command.required(replace(body,ops=command.entry)) == {'priority','spec'}
    changed = [op._replace(value=Call('priority',())) if op.value == Call('priority',args) else op for op in command.entry]
    with pytest.raises(ValueError, match='bound checker'):
        command.required(replace(body,ops=tuple(changed)))
    del peers['priority']
    assert w.project_command(row,scope,present,peers.get,declared,None) is None


@pytest.mark.parametrize('kind,mode', [('COM', 'both'), ('SCOM', 'priority'), ('SCOM', 'specific'),
                                      ('COM', 'foreign'), ('SCOM', 'ambiguous'), ('COM', 'unresolved'),
                                      ('SCOM', 'duplicate-source')])
def test_command_projection_preserves_the_selected_checkers(kind, mode):
    key = f'm_kojo_message_{kind.lower()}_k59_300'
    priority = 'm_kojo_message_messagecheck_pri_general_k59'
    specific = key.replace('_message_', '_message_messagecheck_', 1)
    path = 'ERB/口上・メッセージ関連/個人口上/059 Book/A/Example.ERB'
    source = (f'@m_kojo_k59\nRETURN 1\n@{key}\nCALL TRAIN_MESSAGE\nCALL {key}_1\nRETURN RESULT\n'
              f'@{key}_1\nPRINTL body\nRETURN 19\n@m_kojo_color_k59\nRETURN 1\n'
              f'@{priority}(ARG, ARGS)\nRETURN -1\n@{specific}\nRETURN 2\n'
              '@kj98_train_message\nRETURN 0\n@display_com_image(ARG)\nRETURN 0\n'
              '@kj98_equip11(ARG)\nRETURN 0\n@kj98_equip12(ARG)\nRETURN 0\n'
              '@set_kojo_color(ARG)\nRETURN 0\n').encode()
    units = lower(source, author=False, aliases={}, symbols=scope)
    assert not any(u.issues for u in units)
    by_name = {u.name: u for u in units}
    incoming = {n: u for n, u in by_name.items() if n.startswith('m_kojo')}
    if mode == 'specific':
        del incoming[priority]
    if mode == 'priority':
        del incoming[specific]
    rows = [dict(actor=59, author='A', name=n, key=n.upper(), path=path, line=u.header.line,
                 kind='event' if n == key else 'auxiliary', implemented=True, conflict=False,
                 status='added', book_type='实装候选') for n, u in incoming.items()]
    original = rows.copy()
    if mode == 'foreign':
        rows = [dict(r, path=path.replace('/A/', '/B/'), author='B') if r['name'] == priority else r
                for r in rows]
    if mode == 'ambiguous':
        rows.append(dict(next(r for r in rows if r['name'] == priority), line=90))
    if mode == 'duplicate-source':
        original.append(dict(next(r for r in rows if r['name'] == priority), line=90))
    if mode == 'unresolved':
        del incoming[priority]
    selector = 'm_kojo_k59'
    owners = {(59, 'A'): next(r for r in rows if r['name'] == selector)}
    leaves = {n: (path, source, by_name[n]) for n in dispatch._PLUGINS}
    frozen = {path: (source, units)}
    moved = dispatch.activate({dispatch.TRAIN: (path, source, by_name[dispatch.TRAIN])}, leaves,
        NS(labels=Counter()), scope, rows, owners, {selector: ''}, {}, incoming, frozen,
        {'display_com_image': (path, by_name['display_com_image'])}, {}, {(59, 'A'): selector},
        Counter(r['name'] for r in rows), {}, original)
    if mode in ('foreign', 'ambiguous', 'unresolved', 'duplicate-source'):
        assert not moved and incoming[key] == by_name[key]
        return
    owner, paint, body, plan = moved[key]
    assert (owner, paint, body) == (selector, 'm_kojo_color_k59', key + '_1')
    adapted = incoming[key]
    assert adapted in frozen[path][1] and adapted.ops[0].value == dispatch.origin(key)
    checks = ([Call(priority, (300, Literal(kind)))] if mode != 'specific' else [])
    if mode != 'priority':
        checks.append(Call(specific, ()))
    assert plan.calls == tuple(checks) and plan.required(adapted) == {c.name for c in checks}
    assert adapted.ops[-2].value == Call(body, ()) and adapted.ops[-1].value == Slot('RESULT', (0,))
    duplicate = Op('call', Call(checks[0].name, ()), adapted.header)
    with pytest.raises(ValueError, match='bound checker'):
        plan.required(replace(adapted, ops=(*adapted.ops, duplicate)))


def test_button_generation_uses_original_wait_and_default():
    for path, (first, last, digest) in d._BUTTON_FILES.items():
        original = c.Original((root/path).read_bytes())
        assert original.sha == digest
        sites = d._button_sites(original,first,last)
        assert len(sites) == (3 if '日常系' in path else 7)
        for n, default, offered in sites:
            raw = b'@CURRENT\n' + original.lines[n-1] + b'RETURN 0\n'
            unit, = lower(raw,author=False,aliases={},symbols=replace(scope,game=True),source_path=path)
            wait, = [node.value for node in lower_unit(unit).nodes if node.tag == 4]
            assert wait.kind == 3 and wait.default_value.value == default and default in offered
            assert not wait.options and wait.timing == 0  # never synthesize stale offered buttons


@pytest.fixture(scope='module')
def linked():
    with (out/'W1/sources.csv').open(encoding='utf-8-sig', newline='') as f:
        led = [r for r in csv.DictReader(f) if r['function_id'] in _W3_PARAMETER_ROOT_IDS]
    links = c.plan(root, led)
    assert len(links.senders) == 35
    z, a = (next(k for k,(n,_) in links.senders.items() if n == ln) for ln in (498,196))
    keys = z,a
    original = c.Original((root/c.SENDER).read_bytes())
    src = NS(path=c.SENDER, digest=c.SENDER_SHA)
    def at(n):
        return Span(n,original.offsets[n-1],original.offsets[n]-len(original.lines[n-1])+len(original.lines[n-1].rstrip(b'\r\n')))
    title = Unit('system_title',at(1),(),(),source_name='SYSTEM_TITLE')
    ops, children, owners, events, scopes = [], [], {}, {}, {(c.SENDER,17):public}
    for k in keys:
        ln, loc = links.senders[k]
        row = links.rows[loc][0]
        raw = b'@KOJO_MESSAGE_SEND\n' + original.lines[21] + original.lines[ln-1]
        u, = lower(raw,author=False,aliases={},symbols=scope)
        op = next(o for o in u.ops if o.kind.startswith('try-form'))
        ops.append(op._replace(at=at(ln),routes=(('foreign_sibling',()),)))
        sig = tuple(Parameter(Slot('ARG',(i,)),0) for i in range(1 if k==z else 2))
        head = Span(loc[1],int(row['source_byte_start']),int(row['source_byte_start'])+1)
        unit = Unit(row['entry'].casefold(),head,(),(),params=sig,source_name=row['entry'])
        target = NS(path=loc[0],digest=row['source_sha256'])
        children.append((target,unit,None))
        owners[loc], events[loc], scopes[loc] = k[1:3], k, c.book(loc[0])
    sender = Unit('kojo_message_send',at(17),tuple(ops),(),source_name='KOJO_MESSAGE_SEND')
    units = [(src,title,None),(src,sender,None),*children]
    inv = w._Inventory((src,*(r[0] for r in children)),units,[],owners,events,{},{},{},True,
                       physical_count=len(units),scopes=scopes)
    return inv, links, keys


def test_c_install_preserves_finite_sender_arms_and_refuses_owner_collision(linked):
    base, links, (z,a) = linked
    child = links.rows[links.senders[a][1]][0]['entry'].casefold()
    def fresh(edge):
        return replace(base,units=base.units.copy(),events=base.events.copy(),shared_edges=edge,source_ranges={})
    inv = fresh({})
    w._install_c(inv,links)
    assert 'foreign_sibling' in dict(inv.units[1][1].ops[1].routes)
    assert dict(inv.units[1][1].ops[1].routes)[child] == ('pass','pass')
    assert inv.units[1][1].ops[1].value.args == (Slot('ARG',(3,)), Slot('ARG',(4,)))
    assert inv.shared_edges[public,child] == c.book(links.senders[a][1][0])
    with pytest.raises(ValueError, match='competing sender owner'):
        w._install_c(fresh({(public,child):('other',)}),links)


def test_registered_frames_skip_clones_unseeded_and_absent_sender(linked):
    base, links, (z,a) = linked
    loc = links.senders[z][1]
    inv = replace(base, units=base.units.copy(), events=base.events.copy(),shared_edges={},source_ranges={})
    w._install_c(inv,links)
    inv = replace(inv,units=[*inv.units, inv.units[2]])  # same path/line, later REF clone
    diag = (*loc,'ambiguous author/event or parameterized route')
    inv.blocked.append(diag)
    ps, prov = [], {}
    for i,(src,u,_) in enumerate(inv.units,1):
        sig = (I64,)*len(u.params)
        ret = Return(0,CoreExpr(0,None,(),0))
        nodes = [CoreNode(6,(u.header,),Entry(1,0,sig),ret)]
        if i==2:
            calls = [CoreCall(NodeRef(j+3,1),tuple(CoreExpr(1,x,(),I64) for x in ((0,) if j==0 else (7,8))),
                              0,NodeRef(2,j+2)) for j in range(2)]
            nodes = [CoreNode(7,(op.at,),Entry(1,0,()) if j==0 else None,calls[j]) for j,op in enumerate(u.ops)]
            nodes.append(CoreNode(6,(u.header,),None,ret))
        ps.append(CoreProgram(tuple(nodes),1,u.source_name,i,sig,0))
        prov[i] = {s:[(src.path,src.digest,s)] for n in nodes for s in n.sources}
    routes = []
    assert w._frame_layout(inv,[p for p in ps if p.block!=2],prov,routes)[3] == 0
    assert not routes and diag in inv.blocked
    metrics = dict(titleBound=True, routedEvents=2, compiledRefExtraBlocks=1)
    # Existing clone may acquire an empty signature; neither that nor a stale direct body is authority.
    blob = w.encode_layout(ps,prov,routes=[(z,5),(a,4)],inventory=inv,metrics=metrics)
    assert verify_package(blob,native=True,tables=())['packageSha256'] == sha256(blob).hexdigest()
    assert (metrics['routedEvents'],metrics['pendingRouteKeys'],metrics['w4FrameShims'],metrics['compiledRefExtraBlocks']) == (1,1,1,1)
    view,programs,_,_,_ = w._frame_layout(inv,ps,prov,routes)
    assert routes == [(z,6)] and programs[-1].nodes[0].value.target == NodeRef(3,1)
    assert view.get_owner(6) == z[1:3] and diag not in inv.blocked


def test_final_primary_published_only_with_its_f002(tmp_path):
    artifact = tmp_path/'native.etw'
    side = tmp_path/'native.etw.f002'
    artifact.write_bytes(b'old')
    with pytest.raises(FileExistsError):
        w.publish(root,artifact,b'candidate')
    assert artifact.read_bytes() == b'old' and not side.exists()
    artifact.unlink()
    side.write_bytes(b'other')
    with pytest.raises(FileExistsError):
        w.publish(root,artifact,b'candidate')
    assert side.read_bytes() == b'other' and not artifact.exists()
    side.unlink()
    w.publish(root,artifact,b'candidate')
    assert side.read_bytes()[:40] == b'F002AA01'+sha256(artifact.read_bytes()).digest()
