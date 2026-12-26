"""Exercise the 34 host contracts with short test bodies, independent of PA_SOURCE."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path
import subprocess
from types import SimpleNamespace

from tools.n01 import kojo_relink as c
from tools.n01.binary_pack import encode_programs
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import Op, Span, Unit
from tools.n01.kojo_candidate import FullInventory
from tools.n01.kojo_core import (CoreExpr, CoreNode, CoreProgram, Entry, Interact, NodeRef, Return, Say, Segment)
from tools.n01.terms import Literal, Parameter, Slot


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


def _fixture():
    source = SimpleNamespace(path=c.SENDER, digest=c.SENDER_SHA)
    def at(n):
        return Span(n, n*100, n*100+20)
    title = Unit('system_title', at(1), (), (), source_name='SYSTEM_TITLE')
    ops = tuple(Op('try-form-args', None, at(ln)) for ln in (106, 194, 196))
    sender = Unit('kojo_message_send', at(17), ops, (), source_name='KOJO_MESSAGE_SEND')
    units = [(source, title, None), (source, sender, None)]
    programs, provenance, links, owners = [], {}, c.Relinks(), {}
    void = CoreExpr(0, None, (), 0)
    for block, (_, u, _) in enumerate(units, 1):
        node = CoreNode(6, (u.header,), Entry(1, 0, ()), Return(0, void))
        programs.append(CoreProgram((node,), 1, u.source_name, block, (), 0))
        provenance[block] = {u.header: [(c.SENDER, c.SENDER_SHA, u.header)]}
    for block, (line, path, header, event) in enumerate(_cases(), 3):
        actor, author, _ = c.book(path)
        name = event.replace('M_KOJO_', 'M_KOJO_OwO_') if actor == 97 else event
        key = ('kojo', actor, author, 'event', event, '')
        loc = path, header
        owners[loc] = (actor, author)
        digest = sha256(('test body ' + path).encode()).hexdigest()
        links.rows[loc] = (dict(entry=name, source_sha256=digest), 'event')
        links.senders[key] = line, loc
        params = (Parameter(Slot('ARG', (0,)), 0), Parameter(Slot('ARG', (1,)), 0))
        if line == 194:
            params = (Parameter(Slot('ARGS', (0,)), Literal('')), *params)
        unit = Unit(name.casefold(), at(header), (), (), params=params, source_name=name)
        units.append((SimpleNamespace(path=path, digest=digest), unit, None))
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
    inv = FullInventory((), units, [], owners, {}, {}, {}, {}, True)
    inv.w4_links = links
    inv.w4_sender_keys = {k: loc for k, (_, loc) in links.senders.items()}
    frames = [(k, c.SENDER_SHA, ln, c.INPUTS[ln]) for k, (ln, _) in links.senders.items()]
    routes = []
    inv, programs, provenance = c.register_frame_routes(inv, programs, provenance, routes, frames)
    assert len(routes) == 34
    return inv, programs, provenance, routes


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
    bad.append(write('digest', prov={n: {s: [(p, '1'*64 if p == c.SENDER else d, a) for p,d,a in refs]
                                           for s, refs in spans.items()} for n, spans in provenance.items()}))
    sdk = Path(__file__).resolve().parents[1] / '.local/win-wave1/sdk9/dotnet.exe'
    result = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                             'tests/kojo-core-tests', '--', '--w4-sender', abi, valid, *bad],
                            capture_output=True, text=True, timeout=90)
    assert result.returncode == 0, result.stdout + result.stderr
