"""Focused business fixtures. The two hot-file integration calls are made in memory."""
import json
from collections import Counter
from dataclasses import replace
from hashlib import sha256
from functools import lru_cache
from pathlib import Path
import sys
import re
from types import SimpleNamespace as NS

import pytest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01.trace_sources import output_root, source_root
from tools.n01 import terms as t
from tools.n01.compiler import Op, Span, Unit
from tools.n01.kojo_core import CoreLoweringError, lower_unit
from tools.n01.symbols import BUILTINS, Symbols
from tools.n01.w3_batch_caps_funcs import CSV_HASH, SQL, SYNTAX, link_batch

ROOT = source_root()
REPORT = output_root() / 'W3/wave52-fresh/native.etw.report.json'


def bind(value, *, name='test', path='ERB/test.ERB', row=1, digest='', op='store', author=False, private=()):
    at = Span(row, 0, 8)
    u = Unit(name, at, (Op(op, value, at), Op('return', 0, at)), (), private=private, author=author)
    target = NS(unit=u)
    src = NS(path=path, digest=digest, kind='erb')
    sym = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
    sym.sum_sizes.update(dict.fromkeys('ACIKMNPRSTYZ', 200))
    inv = NS(linked=True, symbols=sym, manifest=[NS(path='CSV/VariableSize.csv', digest=CSV_HASH)], units=[(src,u,None)])
    grants = link_batch(inv, {1:target}, ())
    return target.unit, grants


def test_real_write_rejections_single_cells_and_loop_counters():
    if not (ROOT.is_dir() and REPORT.is_file()): pytest.skip('Wave52 and 4.981 originals required')
    @lru_cache(None)
    def source(p): return (ROOT/p).read_text(encoding='utf-8-sig').splitlines()
    counts = Counter()
    for p,head,error in json.loads(REPORT.read_bytes())['exclusions']:
        if not error.startswith('CAPABILITY_DENIED: write '): continue
        bank = error.split()[-1]
        doc = source(p)
        end = next((i for i in range(head,len(doc)) if doc[i].startswith('@')),len(doc))
        row, text = next((i+1,doc[i].strip()) for i in range(head,end) if
                         re.match(r'^\s*(?:FOR\s+)?'+bank+r'(?=[:, =+\-\t]|$)',doc[i],re.I))
        cell = t.Slot(bank,(0,))
        # Validate the same destination dialect as the real statement, not a blanket bank permission.
        kind = 'for' if text.startswith('FOR ') else 'string-store' if bank in ('NAME','NICKNAME') else 'store'
        val = (t.Counted(cell,0,8,1) if kind=='for' else t.TextStore(cell,t.Literal('name')) if kind=='string-store'
               else t.Store(cell,0))
        u, g = bind(val, path=p, row=row, digest=sha256((ROOT/p).read_bytes()).hexdigest(), op=kind)
        grant = next(x for x in g if x.name=='write.w52.'+bank)
        assert grant.mode==3 and grant.permission==2 and grant.scope==(2 if bank in ('NAME','NICKNAME','NO') else 4)
        if kind!='for': assert any(n.value.capability==grant.id for n in lower_unit(u,bindings=g).nodes if n.tag==5)
        counts[bank]+=1
    assert sum(counts.values())==90 and counts['S']==42 and counts['A']==16 and counts['I']==10


def test_readonly_cross_profile_and_shape_denied():
    for u, g in [bind(t.Store(t.Slot('ITEMNAME',(0,)),1)),
                 bind(t.Store(t.Slot('NO',(0,)),0)), bind(t.Store(t.Slot('S',(0,0)),1)),
                 bind(t.Store(t.Slot('S',(0,)),1),author=True)]:
        assert not any(x.access=='write' for x in g)
        with pytest.raises(CoreLoweringError): lower_unit(u,bindings=g)
    for name in ('DELETE_SAVE','SAVEDATA','LOADDATA','DO_TRAIN','GCREATE','RANDOMIZE','LOADTEXT','GETVARS','EVAL'):
        u,g=bind(t.Store(t.Slot('LOCAL',(0,)),t.Builtin(name,())))
        with pytest.raises((ValueError,IndexError)): lower_unit(u,bindings=g)
        assert not g


def test_live_sprite_query_audio_overload_and_ordered_ui(monkeypatch):
    monkeypatch.setattr(t,'SCALARS',t.SCALARS|SYNTAX)
    symbols=Symbols(native=True,game=True,engine_ordered=True,macro_names=set())
    node=t._builtin('SPRITEPOSX',(t.Literal('汎用モブ子_顏繪區域_顏繪區域'),),symbols)
    unit, grants=bind(t.Store(t.Slot('LOCAL',(0,)),node))
    assert t.is_text(unit.ops[0].value.value) is False and lower_unit(unit,bindings=grants).nodes[0].value.args[0].tag==7
    for name,args,mode in [('GETSOUNDORBGMINFO',(-1,1),1),('HTML_POPPRINTINGSTR',(),6),
                           ('HTML_SUBSTRING',(t.Literal('明日'),8),4),('HTML_STRINGLINES',(t.Literal('明日'),8),1)]:
        _, g=bind(t.Builtin(name,args),op='text')
        assert len(g)==1 and (g[0].mode,g[0].result)==(mode,2 if name in ('HTML_POPPRINTINGSTR','HTML_SUBSTRING') else 1)
    assert not bind(t.Builtin('GETSOUNDORBGMINFO',(-1,)),op='text')[1]


def test_closed_memory_query_binds_values_but_not_sql_or_identifiers():
    (p,row),(digest,n,kinds,typ,*_)=next((k,v) for k,v in SQL.items() if k[1]==385)
    sql=t.Format(('SELECT ingredients FROM QOL_CRAFT_RECIPE WHERE product_id = ',t.Slot('LOCAL',(0,)),
                  ' AND recipe_num = ',t.Slot('LOCAL',(1,))))
    req=t.Builtin('SQL_P_EXECUTE_SCALAR_STRING',(t.Literal('QOL_DISH_DB'),sql))
    val=t.TextStore(t.Slot('LOCALS',(0,)),req)
    u,g=bind(val,op='string-store',path=p,row=row,digest=digest)
    assert u.ops[0].value.value.args==(t.Slot('LOCAL',(0,)),t.Slot('LOCAL',(1,))) and g[0].parameters==(1,1)
    assert (g[0].mode,g[0].result)==(4,2)
    assert not bind(val,op='string-store',path=p,row=row,digest='drift')[1]
    assert not bind(val,op='string-store',path=p,row=row+1,digest=digest)[1]
    other=t.Builtin(req.name,(req.args[0],t.Format(('SELECT DROP TABLE ',*sql.fragments[1:]))))
    assert not bind(val._replace(value=other),op='string-store',path=p,row=row,digest=digest)[1]


@pytest.mark.parametrize('row,column', [(143, '%COL_NAME%'), (170, 'sales_mode'),
                                        (211, 'sales_cond'), (445, 'shop_cond'), (478, 'types_cond')])
def test_item_query_keeps_typed_fields_until_the_pinned_site_is_linked(row, column):
    path = 'ERB/魔改内容/qol/qol_item.ERB'
    digest, number, *_ = SQL[path, row]
    symbols = Symbols(native=True, game=True, engine_ordered=True, builtins=BUILTINS, macro_names=set(),
                      private={'COL_NAME': 1}, private_text={'COL_NAME': 'COL_NAME'})
    template = f'@"SELECT {column} FROM QOL_ITEM_DB WHERE item_id = {{ARG}}"'

    def link(query, **kw):
        request = t.expression(f'SQL_P_EXECUTE_SCALAR_STRING("QOL_DISH_DB", {query})', symbols, actual=True)
        return bind(request, op='text', path=path, row=row, digest=digest, **kw)

    u, grants = link(template)
    args = (t.Slot('ARG', (0,)),)
    if row == 143:
        args = (t.SharedTextSlot('COL_NAME', (0,)), *args)
    name = f'qol.w52.sql{number}'
    assert u.ops[0].value == t.Builtin(name, args)
    assert [(g.name, g.parameters) for g in grants] == [(name, (2, 1) if row == 143 else (1,))]
    assert not link(template, author=True)[1]
    assert not link(template + ' + ""')[1]
    assert not link(template.replace('{ARG}', '%ARGS%'))[1]
    assert not link(template.replace(column, 'other_column'))[1]


def test_map_reader_pins_the_opener_slot_operation_and_column():
    from tools.n01.w3_batch_caps_funcs import SQL_PINS

    path, digest, *opening = SQL_PINS['qol.w52.sql15']
    start = Span(*opening)
    at = Span(153, 5515, 5561)
    slot = t.Slot('LOCAL', (6,))
    query = t.Builtin('SQL_P_EXECUTE_READER', (
        t.Literal('QOL_DISH_DB'),
        t.Literal('SELECT safe_time, danger_time FROM GRAPH_CROSS_MAP_EDGE WHERE from_map = @0 AND to_map = @1'),
        t.Literal('0'), t.Literal('1')))
    begin = Op('store', t.Store(slot, query), start)
    get = t.Builtin('SQL_READER_GET_LONG', (slot, 0))
    src = NS(path=path, digest=digest, kind='erb')
    symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())

    def link(value=get, *, site=at, opener=begin, author=False):
        step = Op('store', t.Store(t.Slot('LOCAL', (4,)), value), site)
        u = Unit('movement_cross_map_distance', start, (opener, step), (), author=author)
        target = NS(unit=u)
        inv = NS(linked=True, symbols=symbols, manifest=[], units=[(src, u, None)])
        grants = link_batch(inv, {1: target}, ())
        return target.unit.ops[1].value.value, [g for g in grants if 'reader' in g.name]

    call, (grant,) = link()
    assert call == t.Builtin('qol.w52.reader15.153', (slot,))
    assert (grant.name, grant.mode, grant.parameters, grant.result) == (call.name, 4, (1,), 1)
    assert not link(site=at._replace(stop=at.stop + 1))[1]
    assert not link(opener=begin._replace(at=start._replace(start=start.start + 1)))[1]
    assert not link(author=True)[1]
    assert not link(t.Builtin('SQL_READER_GET_STRING', (slot, 0)))[1]
    assert not link(replace(get, args=(slot, 1)))[1]
    assert not link(replace(get, args=(slot, slot)))[1]
    assert not link(replace(get, args=(t.Slot('LOCAL', (2,)), 0)))[1]


def test_original_readers_only_pass_the_handle_and_return_the_selected_column_type():
    from tools.n01 import batch

    if not ROOT.is_dir():
        pytest.skip('4.981 originals required')
    routes = {
        'get_index': (0, (299, 300, 301, 309)),
        'qol_dishtaste_search': (2, (32, 33, 34, 51)),
        'qol_dish_snap_build': (12, (840, 846, 849)),
        'movement_next_locations': (14, (94, 95, 96, 97, 99)),
        'movement_cross_map_distance': (15, (147, 148, 153, 154, 155)),
        'movement_nearest_valid': (16, (196, 197, 199, 201)),
        'graph_visible_from': (17, (273, 274, 277)),
        'graph_can_see_from': (18, (310, 311, 314)),
        'qol_mushi_load': (27, (*range(303, 314), 315)),
        'img_sql_get_names': (33, (77, 78, 79, 81)),
        'img_sql_find_by_name': (34, (163, 164, 167)),
        'img_sql_batch_set_diff': (35, (183, 184, 185, 192)),
        'img_sql_list': (36, (209, 210, 211, 212, 215)),
        'img_sql_list_names': (37, (239, 240, 253, 254, 264)),
    }
    # Read actual ERH constants (including the gap between MUSHI_FIELD and
    # MUSHI_SIZE) and declarations for methods nested in the query bodies.
    queries = {q for q, _ in routes.values()}
    paths = {p for (p, _), (_, query, *_) in SQL.items() if query in queries}
    dependencies = {'ERB/COMMON.ERB', 'ERB/MOVEMENTS/物件関連/COMMON2.ERB', 'ERB/fromEN/MISC.ERB',
                    'ERB/魔改内容/TRANSLATION/DISH_TASTE.ERB', 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'}
    files = {}
    for item in batch.game_inputs(ROOT):
        path = item.relative_to(ROOT).as_posix()
        if path.lower().endswith('.erb') and path not in paths and path not in dependencies:
            continue
        raw = item.read_bytes()
        encoding = 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
        files[batch.Source(path, sha256(raw).hexdigest(), encoding)] = raw
    profile = replace(batch.Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    sym, _ = batch.scan_game_symbols(files, files.__getitem__, profile)
    found = set()
    for src, raw in files.items():
        if src.path not in paths:
            continue
        doc = raw.splitlines()
        for u in batch.lower(raw, author=False, aliases={}, symbols=sym, source_path=src.path):
            if u.name not in routes:
                continue
            assert not u.issues, (u.name, u.issues)
            found.add(u.name)
            query, lines = routes[u.name]
            target = NS(unit=u)
            inv = NS(linked=True, symbols=sym, manifest=files, units=[(src, u, None)])
            grants = link_batch(inv, {1: target}, ())
            assert {g.name for g in grants} == {f'qol.w52.sql{query}', *(f'qol.w52.reader{query}.{n}' for n in lines)}
            for g in grants:
                if g.name.startswith('qol.w52.reader'):
                    line = int(g.name.rsplit('.', 1)[1])
                    kind = 2 if b'SQL_READER_GET_STRING' in doc[line - 1] else 1
                    assert (g.parameters, g.result, g.mode) == ((1,), kind, 4)
            if query == 15:
                for close in (148, 155):
                    op, = (o for o in target.unit.ops if o.at.line == close)
                    assert op.value == t.Store(t.Slot('RESULT', (0,)), t.Builtin(
                        f'qol.w52.reader15.{close}', (t.Slot('L_READER', (0,)),)))
    assert found == routes.keys()


def test_sender_does_not_claim_unregistered_author_or_unknown_method():
    # KOJO_MESSAGE_SEND:265 -> SET_逆推口上找补:667 -> dynamic target, not engine method.
    for n in ('SET_逆推口上找补','EXISTFUNCTION','TRYCALLFORM','SQL_P_EXECUTE_READER'):
        _,g=bind(t.Builtin(n,(t.Literal('M_KOJO_other_MESSAGE_COM_K49_300'),)),op='text')
        assert not g

def test_real_w52_closed_query_sites_include_bounded_columns_and_connection_owned_readers():
    if not ROOT.is_dir(): pytest.skip('4.981 originals required')
    from functools import cache
    @cache
    def original(p):
        raw=(ROOT/p).read_bytes()
        return sha256(raw).hexdigest(),raw.decode('utf-8-sig').splitlines()
    observed=Counter()
    for (p,row),_ in SQL.items():
        digest,doc=original(p)
        method,db,sql,tail=re.search(r'(SQL_(?:P_)?EXECUTE_\w+)\(\s*("[^"]+"|GRAPH_DB_NAME)\s*,\s*@?"([^"]*)"(.*)\)',doc[row-1],re.I).groups()
        db='QOL_DISH_DB' if db=='GRAPH_DB_NAME' else db.strip('"')
        fragments=tuple(t.Slot('LOCAL',(0,)) if s.startswith('{') else t.Literal('types') if s.startswith('%') else s
                        for s in re.split(r'(%\w+%|\{[^}]+\})',sql) if s)
        val=t.Format(fragments) if any(not isinstance(x,str) for x in fragments) else t.Literal(sql)
        depth=0; params=[]
        for c in tail:
            if c==',' and depth==0: params.append(t.Literal('5'))
            if c=='(': depth+=1
            if c==')': depth-=1
        obj=t.Builtin(method,(t.Literal(db),val,*params))
        u,g=bind(obj,op='text',path=p,row=row,digest=digest)
        assert len(g)==1 and g[0].mode==4 and g[0].result==(2 if method.endswith('STRING') else 1),(p,row)
        assert not any(isinstance(x,t.Literal) and 'SELECT ' in x.text for x in u.ops[0].value.args)
        observed['reader' if method.endswith('READER') else 'scalar']+=1
    assert observed=={'scalar':22,'reader':20}


def test_effect_signature_roundtrip_does_not_mutate_global_qol_or_text_results():
    from tools.n01.binary_pack import native_policy

    before = dict(t._QOL_SIGNATURES), t._TEXT_RESULTS
    expr = t.Builtin('HTML_SUBSTRING', (t.Builtin('GETTEXTBOX', ()), 8))
    unit, grants = bind(t.TextStore(t.Slot('LOCALS', (0,)), expr), op='string-store')
    assert (t._QOL_SIGNATURES, t._TEXT_RESULTS) == before
    assert native_policy(g.name for g in reversed(grants)) == (grants, ())
    program = lower_unit(unit, bindings=grants)
    assert grants[program.nodes[0].value.capability - 1].name == 'qol.w52.HTML_SUBSTRING'


def test_Stage13Wave2_aftertrain_physical_pin_and_terminal_rendezvous():
    from tools.n01.binary_pack import _AFTERTRAIN, _legacy_op, native_policy
    from tools.n01.kojo_core import _Target, _compile

    grants, sites = native_policy(('begin.aftertrain', 'begin.train'))
    assert [g.name for g in grants] == ['begin.train', 'begin.aftertrain']
    assert sites[1].route[5] == 'COM403:35'
    assert _legacy_op(grants[1].name, {'op': {'begin': (11, True)}}) == 11
    owner, path, digest, pin, start = _AFTERTRAIN[grants[1].name]
    raw = (ROOT / path).read_bytes()
    assert sha256(raw).hexdigest() == digest and raw[start:pin.stop] == b'\tBEGIN AFTERTRAIN'
    at = Span(pin.line, start, pin.stop)
    unit = Unit(owner.lower(), at, (Op('begin', 'AFTERTRAIN', at), Op('return', 1, at)), (), author=False)
    target = _Target(unit, 1, 1, (), 1)
    with pytest.raises(CoreLoweringError, match='unbound system phase'):
        _compile(target, {}, {}, phase_sites={at: 'TRAIN'})
    nodes = _compile(target, {}, {}, phase_sites={at: 'AFTERTRAIN'}).nodes
    assert nodes[0].tag == 4 and nodes[0].value.wait_id == 0xfffffffe
    assert not any(n.tag in (5, 7) for n in nodes)


def test_Stage13Wave2_background_is_a_presentation_effect():
    from tools.n01.binary_pack import read_requirements

    unit, _ = bind(0x112233, op='background')
    grants = read_requirements([(1, unit)])
    node = lower_unit(unit, bindings=grants).nodes[0]
    grant = grants[node.value.capability - 1]
    assert (node.tag, grant.name, grant.mode, grant.parameters, grant.result) == (5, 'background', 6, (1,), 0)


def test_Stage13Wave2_readonly_abi_and_no_world_grants():
    from tools.n01.binary_pack import native_policy

    grants, sites = native_policy(['CSVTALENT', 'W52_ERD_TALENT', 'MOUSEB'])
    assert not sites and {g.name: (g.parameters, g.result, g.mode) for g in grants} == {
        'CSVTALENT': ((1, 1), 1, 1), 'W52_ERD_TALENT': ((1,), 2, 1), 'MOUSEB': ((), 2, 1)}
    for name in ('CHKDATA', 'ADDVOIDCHARA', 'COPYCHARA'):
        with pytest.raises(ValueError, match='PACK_CAPABILITY'):
            native_policy([name])


def test_Stage13Wave3_compound_address_uses_one_linked_projection():
    from tools.n01.binary_pack import _frame_unit, read_requirements
    from tools.n01.compiler import Private
    from tools.n01.kojo_core import lower_units

    at = Span(88, 0, 8)
    arg = t.Slot('ARG', (0,))
    method = Unit('get_mapid', at, (Op('return-method', t.Expr('/', (arg, 100)), at),), (),
                  params=(t.Parameter(arg, 0),), method=at, returns='int')
    axis = t.Index(t.Method(method.name, (t.Slot('SWEEPID', (0,)),)))
    update = t.Store(t.Slot('GMF_MAP_SWEEP_VALUE', (axis,)), t.Slot('SWEEP_YOGORE', (0,)), '+=')
    caller = Unit('com410', at, (Op('store', update, at), Op('return', 0, at)), (),
                  private=tuple(Private(n, 1, False, at) for n in ('SWEEPID', 'SWEEP_YOGORE')))
    caller = _frame_unit(caller, defaults={'LOCAL': 1, 'LOCALS': 1})
    grants = read_requirements([(1, caller), (2, method)])
    program, _ = lower_units((caller, method), bindings=grants)
    effects = [n.value for n in program.nodes if n.tag == 5]
    projection, = [e for e in effects if not e.capability and e.args[0].tag == 8]
    old, = [e.args[0] for e in effects if not e.capability and e.args[0].tag == 4]
    write, = [e for e in effects if e.capability and grants[e.capability-1].name == 'write.erh.GMF_MAP_SWEEP_VALUE']
    assert grants[old.value-1].name == 'erh.GMF_MAP_SWEEP_VALUE'
    assert old.args == write.args[:1] and (old.args[0].tag, old.args[0].value) == (5, projection.destination)
    live = replace(method, ops=(Op('return-method', t.Slot('FLAG', (0,)), at),))
    with pytest.raises(CoreLoweringError, match='unproven compound write axes'):
        lower_units((caller, live), bindings=read_requirements([(1, caller), (2, live)]))


def test_Stage13Wave3_varset_reads_live_head_before_whole_dynamic_fill():
    from tools.n01.binary_pack import _frame_unit, read_requirements
    from tools.n01.compiler import Private, RowFill

    at = Span(112, 0, 8)
    dest = t.Slot('SEMEN_POISON_PLUS', (t.Index(t.Slot('LOCAL', (0,))),))
    unit = Unit('eventend', at, (Op('fill-row', RowFill(dest, 0, None, None), at), Op('return', 0, at)), (),
                private=(Private(dest.bank, 12, True, at),))
    unit = _frame_unit(unit, defaults={'LOCAL': 3, 'LOCALS': 1})
    grants = read_requirements([(1, unit)])
    nodes = lower_unit(unit, bindings=grants).nodes
    read = nodes[0].value
    assert grants[read.capability-1].name == 'frame.s.i.get' and tuple(a.value for a in read.args) == (1, 3, 0)
    saved = nodes[read.next.node-1].value
    assert not saved.capability and saved.args[0].value == read.destination
    fill = nodes[saved.next.node-1].value
    assert grants[fill.capability-1].name == 'frame.d.i.fill'
    assert tuple(a.value for a in fill.args) == (3, 12, 0, 12, 0)
