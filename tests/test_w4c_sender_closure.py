"""These are slices of the local 4.981 original. No synthetic sign-off when it is absent."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path
import re
from types import SimpleNamespace

import pytest

from tools.n01 import terms as t, w4c_sender_closure as c
from tools.n01.batch import Source
from tools.n01.binary_pack import _native_descriptors, _private_terms
from tools.n01.compiler import Op, Span, Unit, lower
from tools.n01.symbols import Definition, Shared, Symbols


@pytest.fixture(scope='module')
def root():
    paths = ([Path(os.environ['PA_SOURCE'])] if os.environ.get('PA_SOURCE') else []) + [
        Path(__file__).resolve().parents[2] / 'ERATW-NEXT' / 'eraTW4.981-261127-SHISHASOSEI-ref',
        Path(__file__).resolve().parents[1] / 'eraTW4.981-261127-SHISHASOSEI-ref']
    for p in paths:
        if (p / c.MISC[0]).is_file():
            return p
    pytest.skip('PA_SOURCE: licensed 4.981 original unavailable')


def original(root, path):
    raw = (root / path).read_bytes()
    return Source(path, sha256(raw).hexdigest(), 'utf-8'), raw


def span(raw, n):
    rows = raw.splitlines(keepends=True)
    start = sum(map(len, rows[:n-1]))
    return Span(n, start, start + len(rows[n-1].rstrip(b'\r\n')))


def native(**kwargs):
    return Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), **kwargs)


def test_both_live_pose_tables_for_retry_and_image(root):
    header, raw = original(root, c.POSTURE[0])
    defs = dict(re.findall(r'#DIM CONST (\S+) = (\d+)', (root/'ERB/Headers/AutoConst_TRAIN.ERH').read_text('utf-8-sig')))
    csv = (root/'CSV/TEQUIP.csv').read_text('utf-8-sig').splitlines()
    index, number = next((i, int(row.split(',')[0])) for i, row in enumerate(csv, 1) if row.endswith(',体位'))
    symbols = native(names={('TEQUIP', '体位'): Definition('CSV/TEQUIP.csv', index, number)}, builtins={'TOSTR'},
                     private={'表示形式':1,'服装':1}, private_text={'表示形式':'表示形式','服装':'服装'})
    lines = raw.decode('utf-8-sig').splitlines()
    for n in (32, 55):
        name = lines[n-1].split()[2].split(',')[0]
        tokens = (v.strip().removesuffix(',') for v in lines[n:n+14])
        values = tuple(int(defs.get(x, x)) for x in tokens)
        symbols.shared[name] = Shared(name, 'int', 14, False, 0, n, const_values=values)
    inv = SimpleNamespace(linked=True, symbols=symbols, manifest=[header])
    for key, sites in c.POSE_SITES.items():
        src, raw = original(root, key[0])
        for n, name in sites.items():
            line = raw.decode('utf-8-sig').splitlines()[n-1]
            field = re.search(r'\{POSE_(?:A_)?TO_COMNO:[^}]+\}', line)[0]
            quoted = re.search(r'@"[^"\n]+"', line)
            fmt = t.expression(quoted[0],symbols,actual=True) if quoted else t.formatted(field,symbols)
            op = Op('print-values', (fmt,), span(raw,n))
            u = Unit('sample', op.at, (op,), ())
            out, grants = c.prepare_sender(inv,src,u,public_system=True)
            got, = (v for v in _private_terms(out.ops[0].value) if isinstance(v,t.Builtin) and v.name == 'SPLIT_ITEM')
            assert got.name == 'SPLIT_ITEM' and not grants
            table, delim, axis, limit = got.args
            assert axis == t.Slot('TEQUIP', ('TARGET', number)) and (delim.text, limit) == ('/', 14)
            cells = tuple(map(int, table.text.split('/')))
            assert cells == symbols.shared[name].const_values and cells[0] == cells[-1] == 0
            assert cells[1] == (62 if name == 'POSE_A_TO_COMNO' else 60)
            assert c.prepare_sender(inv,src,u,public_system=False) == (u, ())
            assert c.prepare_sender(replace_inv(inv, manifest=[]),src,u,public_system=True) == (u, ())


def replace_inv(inv, **changes):
    return SimpleNamespace(**(vars(inv) | changes))


def test_shared_mark_reset_and_children(root):
    source, raw = original(root, c.MARK[0])
    size, csv = original(root, 'CSV/VariableSize.csv')
    symbols = native()
    symbols.sum_sizes['M'] = int(re.search(r'(?m)^M,(\d+)', csv.decode('utf-8-sig'))[1])
    inv = SimpleNamespace(linked=True, symbols=symbols, manifest=(source,size))
    lines = raw.decode('utf-8-sig').splitlines()
    grants = set()
    shared = t.Slot('w52.M', (1,))
    for owner, header in c.MARKS.items():
        assert lines[header-1].split()[0][1:].casefold() == owner
        end = next((i for i in range(header+1, len(lines)+1) if lines[i-1].startswith('@')), len(lines)+1)
        ops = []
        for n in range(header+1,end):
            line = lines[n-1].strip()
            if line.startswith('M:1 = '):
                lhs, rhs = line.split(' = ')
                ops.append(Op('store',t.Store(t.expression(lhs,symbols), t.expression(rhs,symbols)),span(raw,n)))
            elif '&& M:1 == 0' in line:
                ops.append(Op('if',t.expression(line.rsplit('&&',1)[1].strip(),symbols),span(raw,n)))
        u = Unit(owner,span(raw,header),tuple(ops),())
        out, wires = c.prepare_sender(inv,source,u,public_system=True)
        grants.update(wires)
        assert out.ops
        for op in out.ops:
            if op.kind == 'store':
                assert op.value.dest == shared and op.value.value == (0 if owner == 'mark_message' else 1)
            else:
                assert op.value == t.Expr('==',(shared,0))
        assert c.prepare_sender(inv,source,replace(u,author=True),public_system=True)[1] == ()
        assert c.prepare_sender(replace_inv(inv,manifest=(source,)),source,u,public_system=True) == (u, ())
    bindings = _native_descriptors(grants)[0]
    assert [(b.name,b.mode) for b in bindings] == [('w52.M',1),('write.w52.M',3)]


def test_cevent_preserves_target_fallback_and_regex_defaults(root):
    src, raw = original(root, c.MISC[0])
    hdr, erh = original(root, c.EVENT[0])
    assert erh.decode('utf-8-sig').splitlines()[30] == '#DIMS SAVEDATA CHARADATA cEvent'
    s = native(builtins={'STRCOUNT'}, methods={'cevent','split_check_c'}, reserved={'CEVENT'},
               shared={'cEvent':Shared('cEvent','str',1,True,1,31,chara=True)})
    units = {u.name:u for u in lower(raw,author=False,aliases={},symbols=s,source_path=src.path)}
    method, split = units['cevent'], units['split_check_c']
    assert not method.issues and not split.issues and split.ops[0].value.name == 'STRCOUNT'
    inv = SimpleNamespace(linked=True,symbols=s,manifest=(src,hdr),units=[(src,split,None)])
    out, grants = c.prepare_sender(inv,src,method,public_system=True)
    assert not grants and out.ops[:-1] == method.ops[:-1]
    assert [o.kind for o in out.ops[:-1]] == ['if','store','end']
    assert out.ops[1].value == t.Store(t.Slot('ARG',(0,)), t.Slot('TARGET',(0,)))
    call = out.ops[-1].value
    assert call.name == 'split_check_c' and call.args[0] == t.SharedTextSlot('cEvent',(t.Index(t.Slot('ARG',(0,))),0))
    assert call.args[1:] == (t.Literal('/'),t.Slot('ARGS',(0,))) + (t.Literal('NULL'),)*8
    assert c.prepare_sender(replace_inv(inv,units=inv.units*2),src,method,public_system=True)[0] is method


def test_copychara_only_original_system_transaction(root):
    src, raw = original(root, c.RESET[0])
    hdr = (root/'ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH').read_text('utf-8-sig').splitlines()
    assert hdr[5].strip() == '#DIM SAVEDATA CA_ENABLED'
    maxline = (root/'ERB/DIM.ERH').read_text('utf-8-sig').splitlines()[211]
    cap = int(maxline.partition('=')[2].strip())
    s = native(builtins={'INRANGE','EXISTCSV'}, methods={'ca_entity_valid'},
               shared={'CA_ENABLED':Shared('CA_ENABLED','int',1,True,1,6)},
               constants={'人物数量上限':Definition('ERB/DIM.ERH',212,cap)})
    unit = lower(raw,author=False,aliases={},symbols=s,source_path=src.path)[0]
    assert not unit.issues and c.reset_port(src,unit,public_system=True) == 'system.copy-character'
    assert not c.reset_port(src,unit,public_system=False)
    assert not c.reset_port(src,replace(unit,author=True),public_system=True)
    assert not c.reset_port(replace(src,digest='0'*64),unit,public_system=True)
    i = next(i for i,o in enumerate(unit.ops) if o.kind == 'copy-character')
    ops = list(unit.ops)
    ops[i] = ops[i]._replace(value=tuple(reversed(ops[i].value)))
    altered = replace(unit,ops=tuple(ops))
    inv = SimpleNamespace(linked=True,symbols=s)
    with pytest.raises(ValueError,match='unproved CSV reset'):
        c.prepare_sender(inv,src,altered,public_system=True)
    assert c.prepare_sender(inv,src,unit,public_system=True) == (unit, ())
