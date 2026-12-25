"""Real 4.981 source operands, independently bound by existing provisioned services."""
import os
import re
import sys
from hashlib import sha256
from pathlib import Path
from types import SimpleNamespace as N

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import terms as t, w3_tail_15ab as tail
from tools.n01.compiler import Call, Op, Span, Unit, lower
from tools.n01.symbols import BUILTINS, Shared, Symbols
from tools.n01.w3_batch_caps_funcs import CSV_HASH

P = Path(os.environ.get('PA_SOURCE', 'D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))


def read(path):
    return (P/path).read_text(encoding='utf-8-sig').splitlines()


def source(path):
    return N(path=path, digest=sha256((P/path).read_bytes()).hexdigest(), kind='erb')


def symbols():
    return Symbols(native=True, game=True, engine_ordered=True, headers_known=True, macro_names=set(),
                   builtins=BUILTINS, system_no_target=False)


def primary(text, s):
    return tail.primary(t._expression_tokens(text, s) + [''], 0, s)[0]


def test_compound_rhs_changes_write_axis_and_private_argument_evidence():
    p = 'ERB/DLC/MEDICINE/Drug_Calculation.ERB'
    lhs, expr = read(p)[126].strip().split(' += ')
    s = symbols()
    s.methods = {'drug_hp'}
    value = t.expression(expr, s)
    bank, actor, column = lhs.split(':')
    at = Span(127, 0, 1)
    dest = t.Slot(bank, (actor, column))
    unit = Unit('drug', at, (Op('store', t.Store(dest, value, '+='), at),), ())
    projected = tail.project(unit, source=source(p))
    from tools.n01.binary_pack import _frame_unit
    framed = _frame_unit(projected, defaults={'LOCAL': 200, 'LOCALS': 100}, symbols=s)
    assert not framed.private and not any(getattr(o.value, 'dest', None) == t.Slot('$15ab', (0,)) for o in framed.ops)
    read_old, write_back = projected.ops
    cells, state = [40, 200], {'row': 0}

    def evaluate(x):
        if x == dest:
            return cells[state['row']]
        if x == value:
            state['row'] += 1
            return 3
        if isinstance(x, t.Expr) and x.op == '+':
            return evaluate(x.args[0]) + evaluate(x.args[1])
        return state[x]
    for op in (read_old, write_back):
        result = evaluate(op.value.value)
        if op.value.dest == dest:
            cells[state['row']] = result
        else:
            state[op.value.dest] = result
    assert cells == [40, 43] and write_back.at == read_old.at == at
    text = read('ERB/NEWGAME/NEWGAME_CUSTOM.ERB')[1022].strip().removeprefix('SIF ')
    s.methods.add('custom_選べない経験')
    s.private['DEBUG'] = 1
    call = t.expression(text, s)
    args = tail.actuals(call.args, (call.args[0], call.args[1], t.Slot('LOCAL', (2,))))
    assert type(args) is type(call.args) and args.bare == call.args.bare and args.indexed == call.args.indexed
    variant = t.BareActuals((args[0], None, args[2]), {0}, {(2, 0)})
    new = tail.actuals(variant, (args[0], None, 3))
    assert new.bare == {0} and new.indexed == {(2, 0)} and new[1] is None


def test_real_builtin_overloads_and_ordered_array_query():
    s = symbols()
    header = next(l for l in read('ERB/DLC/DLC.ERH') if re.match(r'#DIM SAVEDATA DLC_Toggle,', l))
    dims = [int(n) for n in header.split(',')[1:]]
    s.shared['DLC_Toggle'] = Shared('DLC_Toggle', 'int', dims[0], True, 1, 1, second=dims[1])
    raw = read('ERB/DLC/DLCCHIOSEMENU.ERB')[3]
    assert primary(raw[raw.index('VARSIZE'):], s) == 200
    s.table('CSV/Talent.csv', (P/'CSV/Talent.csv').read_bytes())
    row = read('ERB/fromEN/Addition/ADD_EXTENDED_TRAITS.ERB')[36]
    call = primary(row[row.index('CSVTALENT'):].strip(), s)
    assert call.name == 'CSVTALENT' and call.args[0].bank == 'NO' and call.args[1].bank == 'TALENT'
    s.shared['PAIR_COLUMN_TYPE'] = Shared('PAIR_COLUMN_TYPE', 'int', 2, False, 0, 1, const_values=(1, 14))
    s.private['ARG_COLUMN_TYPE'] = 1
    row = read('ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB')[2193]
    found = primary(row[row.index('MATCH'):], s)
    assert found == t.Builtin('GROUPMATCH', (t.Slot('ARG_COLUMN_TYPE', (0,)), 1, 14))
    row = read('ERB/魔改内容/DokuToolLib/DOKU_DCCS.ERB')[167].strip().split(' ', 1)[1]
    s.sum_sizes['TARGET'] = 300
    s.methods = {'dokudim_real_target'}
    found = primary('FINDELEMENT(' + row + ')', s)
    assert found.name == 'query.FINDELEMENT.TARGET.2' and found.args[1].name == 'TOINT'
    assert found.args[-1].name == 'dokudim_real_target'
    s.private['LSUB_特殊効果_参照受取変数'] = None
    assert tail.operand('FINDELEMENT', (t.Slot('LSUB_特殊効果_参照受取変数', (0,)), 7), s).name == 'FINDELEMENT'


def test_pose_uses_actual_tequip_and_both_const_tables():
    s = symbols()
    s.table('CSV/Tequip.csv', (P/'CSV/Tequip.csv').read_bytes())
    rows = read('ERB/fromEN/SEX_CONSTANTS.ERH')
    const = dict(re.findall(r'#DIM CONST (\S+)\s*=\s*(\d+)', '\n'.join(read('ERB/Headers/AutoConst_TRAIN.ERH'))))
    for i, row in ((31, 666), (54, 695)):
        name = rows[i].split()[2].split(',')[0]
        values = tuple(0 if a == '0' else int(const[a]) for x in rows[i+1:i+15] if (a := x.strip()[:-1]))
        s.shared[name] = Shared(name, 'int', len(values), False, 0, i+1, const_values=values)
        s._shared_folded = None
        src = read('ERB/DLC/实用设置补丁/实用设置.ERB')[row]
        term = src[src.index(name):].split('}')[0]
        checked = primary(term, s).args[0]
        assert checked.name == 'SPLIT_ITEM' and checked.args[3] == 14
        assert tuple(map(int, checked.args[0].text.split('/'))) == values
        assert checked.args[2].bank == 'TEQUIP' and checked.args[2].indices == ('TARGET', 110)
        assert values[0] == values[13] == 0 and values[1] == (60 if i == 31 else 62)


def test_five_mark_bodies_share_one_host_cell_not_an_author_grant():
    s = symbols()
    s.sum_sizes['M'] = 200
    src = source(tail.MARK[0])
    units, targets = [], {}
    lines = read(src.path)
    for head in (4, 20, 114, 158, 211):
        name = lines[head-1][1:].lower()
        ops = []
        for n in range(head+1, len(lines)):
            row = lines[n-1].strip()
            if row.startswith('@'):
                break
            if 'M:1' in row:
                at = Span(n, 0, 1)
                k, val = ('store', t.Store(t.Slot('M', (1,)), int(row[-1]))) if row.startswith('M:1 =') else ('if', t.Slot('M', (1,)))
                ops.append(Op(k, val, at))
        u = Unit(name, Span(head, 0, 1), tuple(ops), ())
        units.append((src, u, None))
        targets[len(units)] = N(unit=u)
    inv = N(linked=True, symbols=s, manifest=[N(path='CSV/VariableSize.csv', digest=CSV_HASH)], units=units)
    grants = tail.link_marks(inv, targets, ())
    assert {g.name for g in grants} == {'w52.M', 'write.w52.M'}
    assert all((o.value.dest if o.kind == 'store' else o.value) == t.Slot('w52.M', (1,))
               for x in targets.values() for o in x.unit.ops)
    wrong = N(path=src.path, digest='wrong', kind='erb')
    inv.units = [(wrong, u, reason) for _,u,reason in units]
    assert tail.link_marks(inv, targets, ()) == ()


def test_cevent_uses_real_history_and_recover_forwards_procedure_result():
    src, s = source(tail.MISC[0]), symbols()
    s.methods = {'cevent', 'split_check_c'}
    s.reserved = {'CEVENT'}
    s.shared['cEvent'] = Shared('cEvent', 'str', 1, True, 0, 1, chara=True)
    raw = (P/src.path).read_bytes()
    before = lower(raw, author=False, aliases={}, symbols=s, source_path=src.path)
    u = next(u for u in tail.groups_for_source(src, raw, before, s, {}) if u.header.line == 855)
    assert any(x.code == 'method-policy' for original in before if original.header == u.header for x in original.issues)
    assert not u.issues and u.returns == 'int'
    assert any(o.kind == 'store' and o.value.value.bank == 'TARGET' for o in u.ops)
    ret = next(o.value for o in u.ops if o.kind == 'return-method' and isinstance(o.value, t.Method))
    assert ret.name == 'split_check_c' and ret.args[0].bank == 'cEvent' and ret.args[1] == t.Literal('/')
    src = source(tail.COMMON[0])
    name = read(src.path)[601].split('JUMP ')[1].split('(')[0]
    args = (t.Slot('ARG', (0,)), t.GetNum('BASE', t.Slot('ARGS', (0,))), t.Slot('回復量', (0,)), 1, t.Slot('ARGS', (1,)))
    jump = Op('jump', Call(name.lower(), args), Span(602, 0, 1))
    u = Unit('recover', Span(593, 0, 1), (jump,), ())
    target, = tail.project(u, source=src).ops
    assert target.kind == 'form-jump' and target.value.args == args and target.at == jump.at


def test_shadow_keeps_story_error_and_copy_is_system_only():
    p = 'ERB/口上・メッセージ関連/個人口上/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_(2)セクハラコマンド.ERB'
    src = source(p)
    assert '<' in read(p)[238] and '<' in read(p)[242]
    d = dict(path=p, line=243, code='branch-shadowed')
    assert tail.blocking(dict(d, line=239), src, P)
    assert not tail.blocking(d, src, P)
    assert tail.blocking(dict(d, code='branch-invalid'), src, P)
    src.kind = 'story'
    assert tail.blocking(d, src, P)
    from tools.authoring.validation import analyze, DiagnosticReport
    import json
    story = '场景 SYSTEM_TITLE\n若式 FLAG:1 >= 1\n说 A\n另若式 FLAG:1 >= 2\n说 B\n结束\n'.encode()
    out = lower(story, author=True, aliases={}, symbols=symbols())
    doc = 'ERB/editor.story'
    result = analyze(N(files={doc: out}), DiagnosticReport())['diagnostics']
    assert any(x['code'] == 'branch-shadowed' for x in tail.ledger(result, [N(path=doc, kind='story')], P))
    snap = Path(os.environ.get('PA_OUT', 'D:/AI_studio/ERATW-NEXT-work/phase-a'))/'W3/wave55-fresh/native.etw.report.json'
    report = json.loads(snap.read_bytes())
    targets = {p for p,h,err in report['exclusions'] if err == 'PA-1: branch-shadowed'}
    rows = [x for x in report['diagnostics'] if x['path'] in targets and x['code'] == 'branch-shadowed']
    assert len(targets) == 22 and len({x['path'] for x in rows if not tail.blocking(x, source(x['path']), P)}) == 22
    src = source(tail.RESET[0])
    raw = (P/src.path).read_bytes()
    at = Span(12, raw.index(b'COPYCHARA '), raw.index(b'\r\n', raw.index(b'COPYCHARA ')))
    assert raw[at.start:at.stop] == b'COPYCHARA SOURCE_SLOT, CHARACTER'
    assert tail.csv_reset_site('system-compat', src, 'CA_RESET_CSV_SLOT', at)
    assert not tail.csv_reset_site('kojo-core', src, 'CA_RESET_CSV_SLOT', at)
    assert not tail.csv_reset_site('system-compat', src, 'CA_LOAD_CSV_SLOT', at)
