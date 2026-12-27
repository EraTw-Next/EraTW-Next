from dataclasses import replace
from hashlib import sha256
from itertools import count

import pytest

from tools.n01.binary_pack import _ERH, read_requirements
from tools.n01.compiler import Op, Private, PrivateText, Span, Unit
from tools.n01.kojo_core import _AxisTest, lower_unit
from tools.n01.symbols import BUILTINS, Symbols
from tools.n01.terms import (Builtin, Choice, CopyArray, Expr, Fill, Index, Literal, Method,
                             SharedTextSlot, Slot, SplitText, Store, TextStore, _resolve_slot, is_text)
from tools.n01.w3_boot22_arrays import const_cell, const_operand, emit, spell_axis, syntax

AT = Span(1, 0, 1)


def syms(*fields, **kwargs):
    return Symbols(native=True, game=True, engine_ordered=True, compati_rand=False, system_no_target=False,
                   macro_names=set(), builtins=BUILTINS,
                   shared={n: replace(_ERH['erh.' + n], source=2) for n in fields}, **kwargs)


def compile_ops(ops):
    u = Unit('sample', AT, (*ops, Op('return', 0, AT)), (), author=False)
    caps = read_requirements([(1, u)])
    return lower_unit(u, bindings=caps), {b.name for b in caps}


def lower_op(op, symbols, vecs=None, hosted=None):
    vecs = vecs or {}
    ops, ids = [], count(20)
    def fresh(bank='LOCAL'):
        return Slot(bank, (next(ids),))
    def put(cell, v):
        ops.append(Op('string-store', TextStore(cell, v), AT) if is_text(cell) else Op('store', Store(cell, v), AT))
    def save(v):
        temp = fresh('LOCALS' if is_text(v) else 'LOCAL')
        put(temp, v)
        return temp
    ok = emit(op, sym=symbols, defaults={'RESULTS': 200, 'TARGET': 300}, declarations=vecs, hosted=hosted or {},
              vector=vecs.__getitem__, checked_erh=lambda w: symbols.shared_decl(w[4:]) == replace(_ERH[w], source=2),
              rewrite=lambda v: v, save=save, fresh=fresh, put=put, ops=ops)
    return ok, ops


def test_spell_csv_dimensions_keep_row_and_column_names_distinct():
    # CSV/M_SPELL@1.csv:3 and @2.csv:1–3; SPELL_LEVEL_RESET:134 / SPELL_USE:12.
    sym = syms('M_SPELL')
    for stem, rows in [('M_SPELL@1', '1,恢复符咒,;50,lv1\n2,追踪符咒'), ('M_SPELL@2', '0,符咒数量\n1,符咒等级\n2,符咒配方')]:
        assert spell_axis(sym, 'CSV/' + stem + '.csv', stem, rows.encode())
    assert _resolve_slot('M_SPELL', ['恢复符咒', '符咒等级'], sym, False) == Slot('M_SPELL', (1, 1))
    assert _resolve_slot('M_SPELL', ['2', '符咒数量'], sym, False) == Slot('M_SPELL', (2, 0))
    assert ('M_SPELL@1', '符咒等级') not in sym.names
    drift = syms('M_SPELL')
    drift.shared['M_SPELL'] = replace(drift.shared['M_SPELL'], second=4)
    assert not spell_axis(drift, 'CSV/M_SPELL@2.csv', 'M_SPELL@2', b'0,x')


def test_const_arrays_read_once_and_find_the_first_matching_element():
    samples = (('STAIN_NAME', PrivateText, ('爱液','阴茎','精液','肛门','母乳','黏液','破瓜之血','巧克力')),
               ('AREAS', Private, (100, 101, 200, 100)), ('SORT_CSV_NO', Private, tuple(range(128, 0, -1))))
    ds = {k: (d(k, len(items), False, AT, items, True), (len(items),), d is PrivateText) for k,d,items in samples}
    src = Slot('LOCAL', (1,))
    def lower(v): return const_operand(v, ds, lambda x: x, lambda: Slot('LOCAL', (7,)))
    def find(head, needle): return lower(Builtin('FINDELEMENT', (head, needle)))
    head = SharedTextSlot('STAIN_NAME', (0,))
    assert find(head, Literal('巧克力')) == 7 and find(head, Literal('乳')) == 4
    assert find(head, Literal('.*')) is None
    numeric = Slot('AREAS', (0,))
    assert find(numeric, 100) == 0 and find(numeric, -5) == -1
    w = find(numeric, Method('CA_WORK_AREA', (src,)))
    calls = []
    def value(x, n):
        if type(x) is int: return x
        if type(x) is Choice: return value(x.yes if value(x.test,n) else x.no, n)
        if type(x) is _AxisTest: calls.append(x.source); return value(x.test,n)
        if type(x) is Expr:
            a,b = x.args
            return n == b if x.op == '==' else n < b
        raise AssertionError(x)
    assert [value(w, n) for n in (100, 200, 700)] == [0,2,-1]
    assert calls == [Method('CA_WORK_AREA', (src,))] * 3
    v = lower(Slot('SORT_CSV_NO', (Index(src),)))
    program, caps = compile_ops([Op('store', Store(Slot('LOCAL',(0,)), v), AT)])
    assert len(program.nodes) and {'TOINT', 'SPLIT_ITEM'} <= caps and v.args[0].args[3] == 128


def test_const_text_find_samples_start_once_and_keeps_the_empty_suffix():
    cells = ('---abc', '---', 'a', '---')
    table = PrivateText('PAGES', 4, False, AT, cells, True)
    axis = Method('GET_START', ())
    def find(pattern, start, end, exact):
        query = Builtin('FINDELEMENT', (SharedTextSlot('PAGES', (0,)), Literal(pattern), start, end, exact))
        return const_operand(query, {'PAGES': (table, (4,), True)}, lambda x: x, None)
    assert find('---', axis, None, 1) == Builtin('TOINT', (
        Builtin('SPLIT_ITEM', (Literal('1/1/3/3/-1'), Literal('/'), axis, 5)),))
    assert find('---', 0, 4, 0) == 0
    assert find('---', 2, 3, 1) == find('---', 4, 4, 1) == -1
    assert find('---|a', 0, 4, 1) is None
    with pytest.raises(ValueError, match='CONST selector'):
        find('---', -1, 4, 1)


def test_live_const_text_lookup_preserves_slashes_and_empty_fields():
    axis = Slot('LOCAL', (0,))
    # Trait descriptions contain literal slashes. An escaped delimiter or
    # several adjacent delimiters must never be mistaken for table entries.
    cells = ('', 'A/B', '/末尾/', ''.join(map(chr, range(33, 127))), '', '雪', '')
    expr = const_cell(cells, True, axis)
    assert expr.name == 'SPLIT_ITEM'
    data, sep, index, size = expr.args
    assert index == axis and size == len(cells)
    assert len(sep.text) == 1 and data.text.split(sep.text) == list(cells)
    assert const_cell(cells, True, 1) == Literal('A/B')
    assert const_cell(('A', 'B'), True, axis).args[0:2] == (Literal('A/B'), Literal('/'))
    for invalid in (-1, len(cells), Literal('1')):
        with pytest.raises(ValueError, match='CONST selector'):
            const_cell(cells, True, invalid)


def test_matrix_varset_and_shift_obey_shape_and_original_boundary():
    sym = syms('COLUMN_NAME', '自设套装', private={'自设套装栏位选择':1, 'CNT':1, 'ARG_FILTER_TARGET':None},
               private_text={'ARG_FILTER_TARGET':'ARG_FILTER_TARGET'}, private_parameters=('ARG_FILTER_TARGET',))
    assert syntax('VARSET', 'COLUMN_NAME:0:0', sym, AT).value == Fill('COLUMN_NAME', Literal(''))
    assert syntax('VARSET', '自设套装:自设套装栏位选择:0', sym, AT).value == Fill('自设套装', 0)
    assert syntax('VARSET', 'COLUMN_NAME:(RAND:9):0', sym, AT) is None
    sh = syntax('ARRAYSHIFT', 'ARG_FILTER_TARGET, -1, "", CNT', sym, AT)
    assert sh and is_text(sh.value[0]) and sh.value[3] == Slot('CNT', (0,))
    sh = sh._replace(value=(*sh.value[:3], Slot('LOCAL',(0,))))
    ok, ops = lower_op(sh, sym, {'ARG_FILTER_TARGET':()}, {'ARG_FILTER_TARGET':('frame.d.s',3,(10,))})
    assert ok and ops[0].kind == 'frame.d.s.remove' and ops[0].value[:2] == (3,10)
    axis = ops[0].value[2].args[0]
    assert axis.name == 'SPLIT_ITEM' and axis.args[0].text == '0/1/2/3/4/5/6/7/8/9'
    _, caps = compile_ops(ops)
    assert 'frame.d.s.remove' in caps and 'SPLIT_ITEM' in caps
    assert not lower_op(sh, sym, {'ARG_FILTER_TARGET':()}, {'ARG_FILTER_TARGET':('frame.d.s',3,(1001,))})[0]
    numeric = sh._replace(value=(Slot('V', (0,)), -1, 0, Slot('LOCAL', (0,))))
    assert lower_op(numeric, sym, {'V':()}, {'V':('frame.d.i', 10, (1200,))})[0]
    for bank, number, size in [('frame.s.i', 10, 1200), ('frame.d.i', 19, 1500),
                               ('frame.d.i', 3, 1200), ('frame.d.i', 10, 2049)]:
        assert not lower_op(numeric, sym, {'V':()}, {'V':(bank, number, (size,))})[0]
    shared = syms('SORT_TARGET','FILTER_TARGET','COLUMN_NAME', private={'ARG_COLG':1,'L_RS':1}, private_text={'L_RS':'L_RS'})
    live = syntax('ARRAYSHIFT','FILTER_TARGET,-1,"",FINDELEMENT(SORT_TARGET,COLUMN_NAME:ARG_COLG:TOINT(L_RS))',shared,AT)
    query = const_operand(live.value[3], {}, lambda x: x, None, lambda w: w[4:] in shared.shared)
    assert query.name == 'bulk.FINDELEMENT0.SORT_TARGET' and query.args[0] == live.value[3].args[1]
    assert const_operand(live.value[3], {}, lambda x: x, None, lambda w: False) is None


def test_copy_preserves_destination_tail_and_swap_pins_both_addresses():
    sym = syms('ADD_SEX_MODULE_CHARA','局_庄家道具')
    dst = tuple(Slot('LOCAL',(n,)) for n in range(8))
    ok, emitted = lower_op(Op('copy-array', CopyArray('ADD_SEX_MODULE_CHARA','CHARAS'),AT),sym,{'CHARAS':dst})
    assert ok
    assert [(o.value.dest, o.value.value) for o in emitted] == [(dst[i], Slot('erh.ADD_SEX_MODULE_CHARA',(i,))) for i in range(5)]
    ok, _ = lower_op(Op('copy-array', CopyArray('CHARAS','局_庄家道具'),AT), sym, {'CHARAS':dst})
    assert not ok
    bank, idx = '局_庄家道具', Slot('LOCAL',(0,))
    ok, ops = lower_op(Op('swap-int', (Slot(bank,(Index(idx),)), Slot(bank,(Index(Expr('+',(idx,1))),))),AT),sym)
    assert ok and len(ops) == 6
    l,r,old_l,old_r,w_l,w_r = [o.value for o in ops]
    assert l.value == idx and r.value == Expr('+',(idx,1))
    assert w_l == Store(old_l.value,old_r.dest) and w_r == Store(old_r.value,old_l.dest)
    assert {'erh.局_庄家道具','write.erh.局_庄家道具'} <= compile_ops(ops)[1]


def test_results_swap_captures_both_text_cells_before_either_write():
    left, right = Slot('RESULTS', (0,)), Slot('RESULTS', (199,))
    swap = Op('swap-text', (left, right), AT)
    ok, ops = lower_op(swap, syms())
    assert ok and all(op.kind == 'string-store' and op.at == AT for op in ops)
    a, b, write_left, write_right = [op.value for op in ops]
    assert (a.value, b.value) == (left, right) and a.dest != b.dest
    assert (write_left, write_right) == (TextStore(left, b.dest), TextStore(right, a.dest))
    assert compile_ops(ops)[1] == {'RESULTS', 'write.RESULTS'}
    for cell in (Slot('LOCALS', (0,)), Slot('RESULTS', (200,)), Slot('RESULTS', (-1,)),
                 Slot('RESULTS', (Index(Slot('LOCAL', (0,))),))):
        assert lower_op(swap._replace(value=(left, cell)), syms()) == (False, [])
    assert lower_op(swap, syms(private={'RESULTS': 1})) == (False, [])
    assert lower_op(swap, syms(author_source=True)) == (False, [])


def test_split_results_keeps_full_count_and_writes_only_bounded_prefix():
    # COOKING_UI.ERB:383, DISHDATA.ERB:1791. Empty interior fields are not dropped.
    sym = syms()
    op = Op('split-text', SplitText(Literal('咸＊＊甜'), Literal('＊'), 'RESULTS', None), AT)
    ok, ops = lower_op(op, sym)
    assert ok
    snap, preflight, store, loop, item, end = ops
    assert preflight.value[:3] == (snap.value.dest, Literal('＊'), 200)
    assert store.value == Store(Slot('RESULT',(0,)), preflight.value[3])
    count_cell = preflight.value[3]
    assert loop.value.limit == Choice(Expr('<',(count_cell,200)), count_cell,200)
    assert item.value.dest == Slot('RESULTS',(Index(loop.value.counter),)) and end.kind == 'next'
    assert {'host.split_count','SPLIT_ITEM','write.RESULT','write.RESULTS'} <= compile_ops(ops)[1]
    assert not lower_op(op._replace(value=op.value._replace(dest='SAVESTR')), sym)[0]


def test_shared_split_uses_the_exact_writable_text_declaration():
    # _List.ERB:349,378,407,434. The following RESULT check must see a
    # count over 100 even though only the first 100 elements can be written.
    name = '_LIST_ELEMENT'
    text = Literal('x,' * 100)
    op = Op('split-text', SplitText(text, Literal(','), name, None), AT)
    ok, ops = lower_op(op, syms(name))
    assert ok
    snap, preflight, store, loop, item, end = ops
    _, _, size, total = preflight.value
    assert size == 100 and snap.value.value == text
    assert store.value == Store(Slot('RESULT', (0,)), total)
    assert loop.value.limit == Choice(Expr('<', (total, 100)), total, 100)
    i = loop.value.counter
    assert item.value == TextStore(SharedTextSlot('erh._LIST_ELEMENT', (Index(i),)),
                                   Builtin('SPLIT_ITEM', (snap.value.dest, Literal(','), i, 100)))
    assert end.kind == 'next'
    assert {'write.erh._LIST_ELEMENT', 'host.split_count', 'SPLIT_ITEM', 'write.RESULT'} <= compile_ops(ops)[1]
    drift = syms(name)
    drift.shared[name] = replace(drift.shared[name], size=101)
    for symbols in (drift, syms(), syms(name, methods={name.casefold()})):
        assert lower_op(op, symbols) == (False, [])
    for key in (name, 'RESULT'):
        assert lower_op(op, syms(name), {key: ()}) == (False, [])


@pytest.mark.parametrize('source,dest,size,storage,limit', [
    ('TEMP_EFFECT', 'RESULTS', 7, '', 7),
    ('RESULTS', 'TEMP_EFFECT', 201, 'DYNAMIC ', 200),
    ('TEMP_EFFECT', 'RESULTS', 1000, 'DYNAMIC ', 200),
    ('RESULTS', 'LOCALS', 12, '', 12),
    ('TEMP_EFFECT', 'RESULTS', 1, 'DYNAMIC ', 1),
    ('RESULT', 'CHARA_SERIES', 50, '', 50),
    ('RESULT', 'JUDGE', 501, 'DYNAMIC ', 500),
    ('RESULT', 'JUDGE', 1, 'DYNAMIC ', 1),
])
def test_results_copy_uses_a_bounded_prefix_of_the_original_bank(source, dest, size, storage, limit):
    from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes, encode_programs
    from tools.n01.binary_verify import verify_package
    from tools.n01.compiler import lower
    from tools.n01.kojo_core import lower_units

    numeric = source == 'RESULT'
    name, capacity = ('RESULT', 500) if numeric else ('RESULTS', 200)
    decl = (f'#DIM {storage}{dest}, {size}' if numeric else
            f'#LOCALSSIZE {size}' if dest == 'LOCALS' else f'#DIMS {storage}TEMP_EFFECT, {size}')
    raw = f'@SYSTEM_TITLE\n{decl}\nARRAYCOPY "{source}", "{dest}"\nRETURN 1\n'.encode()
    sym = syms()
    u, = lower(raw, author=False, aliases={}, symbols=sym, source_path='ERB/Effects.ERB')
    assert not u.issues
    defaults = _SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {name: capacity})
    f = _frame_unit(u, defaults=defaults, symbols=sym)
    stores = [op.value for op in f.ops if op.kind == ('store' if numeric else 'string-store')]
    store, = stores
    cell, result = (store.dest, store.value) if source == name else (store.value, store.dest)
    if limit == 1:
        assert result == Slot(name, (0,)) and cell.bank == ('LOCAL' if numeric else 'LOCALS')
    else:
        loop, _, end, ret = f.ops
        assert (loop.kind, end.kind, ret.kind) == ('for', 'next', 'return')
        assert (loop.value.start, loop.value.limit, loop.value.step) == (0, limit, 1)
        axis = Index(loop.value.counter)
        assert result == Slot(name, (axis,))
        bank = ('frame.d.' if storage else 'frame.s.') + ('i' if numeric else 's')
        assert cell == (Slot if numeric else SharedTextSlot)(bank, (2 if dest == 'LOCALS' else 3, size, axis))
    grants = read_requirements([(1, f)])
    assert ('write.' + name in {b.name for b in grants}) == (dest == name)
    programs = lower_units([f], bindings=grants)
    origins = {p.block: {at: [('ERB/Effects.ERB', sha256(raw).hexdigest(), at)]
                         for n in p.nodes for at in n.sources} for p in programs}
    blob = encode_programs(programs, origins, grants=grants)
    verify_package(blob, native=True, tables=())
    assert len(blob) < 2000
    for sizes in ({}, {name: capacity - 1}, {name: capacity + 1}):
        with pytest.raises(ValueError, match='no trusted vector layout ' + name):
            _frame_unit(u, defaults=_SystemFrameSizes(defaults.frame, sizes), symbols=sym)
    with pytest.raises(ValueError, match='no trusted vector layout ' + name):
        _frame_unit(u, defaults=defaults, symbols=replace(sym, macro_names={name}))


def test_indexed_sprite_name_is_read_only_on_the_created_edge():
    from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes
    from tools.n01.compiler import lower

    raw = b"""@SYSTEM_TITLE
#DIM DYNAMIC GID
#DIM DYNAMIC Cursor
#DIMS DYNAMIC Layers, 3
GID = 480
Cursor = 3
GDRAWSPRITE GID, Layers:Cursor
RETURN RESULT
"""
    sym = syms()
    unit, = lower(raw, author=False, aliases={}, symbols=sym)
    assert not unit.issues
    framed = _frame_unit(unit, defaults=_SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {}), symbols=sym)
    grants = read_requirements([(1, framed)])
    program = lower_unit(framed, bindings=grants)

    def actions(number):
        names = []
        node = program.node(number)
        while node.tag == 5:
            if node.value.capability:
                names.append(grants[node.value.capability-1].name)
            node = program.node(node.value.next.node)
        return names, node

    prefix, branch = actions(1)
    assert prefix == ['host.gcreated'] and branch.tag == 2
    drawn, end = actions(branch.value.arms[0][1].node)
    absent, other = actions(branch.value.otherwise.node)
    assert drawn == ['frame.d.s.get', 'gfx.gdraw-sprite.is']
    assert absent == ['write.RESULT'] and end == other and end.tag == 6


def test_dispose_counted_matrix_checks_the_entire_back_edge():
    from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes
    from tools.n01.compiler import lower

    raw = """@SYSTEM_TITLE
FOR COUNT, 0, 6
    GDISPOSE 路人子店員GID:27:COUNT
    路人子店員GID:27:COUNT = 0
    路人子店員画像文字列:27:COUNT =
NEXT
RETURN 0
"""
    sym = syms('路人子店員GID', '路人子店員画像文字列')
    defaults = _SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {})

    def compile_loop(text, approved=True):
        u, = lower(text.encode(), author=False, aliases={}, symbols=sym)
        assert not u.issues
        f = _frame_unit(u, defaults=defaults, symbols=sym, checked_erh=lambda w: approved and w in _ERH)
        grants = read_requirements([(1, f)])
        lower_unit(f, bindings=grants)
        return {g.name for g in grants}

    assert {'gfx.gdispose.i', 'erh.路人子店員GID', 'write.erh.路人子店員GID'} <= compile_loop(raw)
    invalid_row, = lower(raw.replace(':27:', ':40:').encode(), author=False, aliases={}, symbols=sym)
    assert 'shared-index' in {e.code for e in invalid_row.issues}
    for invalid in (raw.replace('0, 6', '0, 7'), raw.replace(':27:', ':26:', 1),
                    raw.replace('NEXT', 'COUNT = -2\nNEXT')):
        with pytest.raises(ValueError, match='graphics lazy operands'):
            compile_loop(invalid)
    with pytest.raises(ValueError, match='graphics lazy operands'):
        compile_loop(raw, False)

    actor = """@SYSTEM_TITLE
#DIM Person
#DIM Offset
IF CFLAG:Person:923 != 0 && GCREATED(CFLAG:Person:923)
    FOR Offset, 0, 6
        GDISPOSE CFLAG:Person:(923 + Offset)
        CFLAG:Person:(923 + Offset) = 0
    NEXT
ENDIF
RETURN 1
"""
    assert {'CFLAG', 'host.gcreated', 'gfx.gdispose.i', 'write.CFLAG'} <= compile_loop(actor)
    for invalid in (actor.replace('GCREATED(CFLAG:Person:923)', 'GCREATED(CFLAG:Person:924)'),
                    actor.replace('FOR Offset', 'Person += 1\nFOR Offset'),
                    actor.replace('0, 6', '0, 78'), actor.replace('FOR Offset', 'FOR Person'),
                    actor.replace('NEXT', 'Offset -= 1\nNEXT')):
        with pytest.raises(ValueError, match='graphics lazy operands'):
            compile_loop(invalid)


def test_score_search_reads_the_character_once_after_proving_the_vector():
    from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes
    from tools.n01.compiler import lower

    sym = syms('nTempScoreInfo')
    defaults = _SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {})

    def compile_search(suffix='', approved='erh.nTempScoreInfo'):
        raw = f'@SYSTEM_TITLE\n#DIM C_ID\nRETURN FINDELEMENT(nTempScoreInfo, NO:C_ID{suffix})\n'
        unit, = lower(raw.encode(), author=False, aliases={}, symbols=sym, source_path='ERB/Scores.ERB')
        assert not unit.issues
        return _frame_unit(unit, defaults=defaults, symbols=sym, checked_erh=lambda wire: wire == approved)

    frame = compile_search()
    grants = read_requirements([(1, frame)])
    program = lower_unit(frame, bindings=grants)
    get, find, _ = program.nodes
    assert grants[get.value.capability - 1].name == 'frame.s.i.get'
    assert grants[find.value.capability - 1].name == 'bulk.FINDELEMENT0.nTempScoreInfo'
    number, = find.value.args
    assert number.tag == 4 and grants[number.value - 1].name == 'NO'
    assert number.args[0].value == get.value.destination
    with pytest.raises(ValueError, match='array search shape'):
        compile_search(approved='')
    with pytest.raises(ValueError, match='array search shape'):
        compile_search(', 0, 2')


def test_results_copy_requires_fixed_typed_owners():
    sym = syms()
    private = {'TEMP_EFFECT': (Slot('LOCAL', (0,)),)}
    for src, dst in (('TEMP_EFFECT', 'RESULTS'), ('RESULTS', 'TEMP_EFFECT')):
        with pytest.raises(ValueError, match='RESULTS copy owner'):
            lower_op(Op('copy-array', CopyArray(src, dst), AT), sym, private)
    for src, dst in (('RESULTS', 'SAVESTR'), ('SAVESTR', 'RESULTS'), ('RESULTS', 'RESULTS')):
        assert not lower_op(Op('copy-array', CopyArray(src, dst), AT), sym)[0]


@pytest.mark.parametrize('name,read,owner,size', [
    *(('nTempScoreInfo', read, owner, size) for read in (True, False)
      for owner, size in [('LOCAL', 2), ('SHEET', 8), ('SHEET', 5)]),
    *(('COM641_AC_記録配列_特殊効果', False, 'SHEET', size) for size in (3, 20, 21)),
])
def test_copy_stops_at_the_smaller_authenticated_extent(name, read, owner, size):
    from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes, encode_programs
    from tools.n01.binary_verify import verify_package
    from tools.n01.compiler import lower

    wire = 'erh.' + name
    src, dst = (name, owner) if read else (owner, name)
    decl = f'#LOCALSIZE {size}' if owner == 'LOCAL' else f'#DIM DYNAMIC {owner}, {size}'
    path = 'ERB/Scores.ERB'
    raw = f'@SYSTEM_TITLE\n{decl}\nARRAYCOPY "{src}", "{dst}"\nRETURN 0\n'.encode()
    sym = syms(name)
    u, = lower(raw, author=False, aliases={}, symbols=sym, source_path=path)
    assert not u.issues
    defaults = _SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {})
    f = _frame_unit(u, defaults=defaults, symbols=sym, checked_erh=lambda w: w == wire)
    stores = [o.value for o in f.ops if o.kind == 'store']
    assert len(stores) == min(size, 5 if name == 'nTempScoreInfo' else 20)
    for i, store in enumerate(stores):
        bank = Slot('frame.s.i', (1, size, i)) if owner == 'LOCAL' else Slot('frame.d.i', (3, size, i))
        shared = Slot(wire, (i,))
        assert store == (Store(bank, shared) if read else Store(shared, bank))
    grants = read_requirements([(1, f)])
    assert ('write.' + wire in {b.name for b in grants}) == (not read)
    p = lower_unit(f, bindings=grants)
    origins = {p.block: {at: [(path, sha256(raw).hexdigest(), at)] for n in p.nodes for at in n.sources}}
    verify_package(encode_programs([p], origins, grants=grants), native=True, tables=())
    for invalid, proof in [(sym, False), (replace(sym, macro_names={name.upper()}), True),
                           (replace(sym, shared={name: replace(sym.shared[name], size=6)}), True)]:
        with pytest.raises(ValueError, match='copy buffer owner'):
            _frame_unit(u, defaults=defaults, symbols=invalid, checked_erh=lambda w: proof)
