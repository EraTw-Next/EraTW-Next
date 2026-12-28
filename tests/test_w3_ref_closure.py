import os
from dataclasses import replace
from pathlib import Path

import pytest

from tools.n01.binary_pack import _frame_unit, read_requirements
from tools.n01.compiler import lower
from tools.n01.kojo_core import _FrameBorrow, lower_units
from tools.n01.symbols import Symbols
from tools.n01.terms import BareActuals, BorrowedTextVector, Call, SharedTextSlot, Slot
from tools.n01.w3_ref_closure import prove_ref_closure


def script(text):
    return lower(text.encode(), author=False, aliases={},
                 symbols=Symbols(native=True, game=True, engine_ordered=True, macro_names=set()))


PUBLIC = ('public', 0xffffffff)
DEFAULTS = {'LOCAL': 50, 'LOCALS': 50}


def prove(us, scopes=None):
    scopes = scopes or [PUBLIC] * len(us)
    rows = [(None, u, None) for u in us]
    return prove_ref_closure(rows, DEFAULTS, dict(enumerate(scopes, 1)),
                             {i: None if s == PUBLIC else s for i, s in enumerate(scopes, 1)}, {})


def frames(us, proof):
    names = {u.name for u in us}
    return [_frame_unit(proof.closed(i, u, names, True), defaults=DEFAULTS, ref_shapes=proof.get(i))
            for i, u in enumerate(us, 1)]


def test_text_ref_postindex_captures_value_in_the_selected_branch():
    raw = """@SYSTEM_TITLE
#DIMS DYNAMIC PIECES, 4
CALL COLLECT(PIECES)
RETURN 0
@COLLECT(ELEMENTS)
#DIMS REF ELEMENTS
#DIM DYNAMIC TAG_COUNT
#DIMS DYNAMIC WORDS, 4
SIF TAG_COUNT == 0
    ELEMENTS:(TAG_COUNT++) '= WORDS:TAG_COUNT
RETURN TAG_COUNT
"""
    units = script(raw)
    assert not any(u.issues for u in units)
    caller, helper = frames(units, prove(units))
    grants = read_requirements([(1, caller), (2, helper)])
    program = lower_units([caller, helper], bindings=grants)[1]
    branch, = [n.value for n in program.nodes if n.tag == 2]
    read, inc, write = [n.value for n in program.nodes if n.tag == 5 and n.value.capability and
                        grants[n.value.capability-1].name in ('frame.d.s.get', 'frame.d.i.postinc', 'frame.d.s.set')]
    index = program.node(branch.arms[0][1].node).value
    assert program.node(index.next.node).value == read and read.args[-1].value == index.destination
    assert program.node(read.next.node).value == inc and program.node(inc.next.node).value == write
    assert [a.value for a in write.args[2:]] == [inc.destination, read.destination]
    assert write.next == branch.otherwise
    for invalid in ('#DIM TAG_COUNT', '#DIMS DYNAMIC TAG_COUNT', '#DIM DYNAMIC TAG_COUNT, 2',
                    '#DIM CONST TAG_COUNT = 0'):
        assert 'postfix-destination' in {i.code for i in script(raw.replace('#DIM DYNAMIC TAG_COUNT', invalid))[1].issues}


def test_local_method_exit_preserves_borrowed_vector_and_skips_rest_of_loop(tmp_path):
    from tests.n01_linked import linked_public_package, run_frame_packages

    raw = """@SYSTEM_TITLE
#DIM DYNAMIC Staff, 4
#DIM DYNAMIC Matched
Matched = CheckStaff(Staff, 3)
RETURN Matched * 100 + Staff:2 * 10 + Staff:3
@CheckStaff(StaffRef, ARG)
#FUNCTION
#DIM REF StaffRef
SIF ARG == 0
    GOTO Done
FOR LOCAL, 0, 4
    StaffRef:LOCAL = LOCAL + 1
    SIF StaffRef:LOCAL == ARG
        GOTO Done
NEXT
RETURNF -1
$DONE
RETURNF 1
"""
    packages = (linked_public_package(tmp_path / str(n), raw.replace('Staff, 3', f'Staff, {n}').encode())
                for n in (0, 3, 5))
    grants, outcomes = run_frame_packages(tmp_path, packages)
    assert {'frame.d.i.bind', 'frame.d.i.lend'} <= grants[0].keys()
    assert outcomes == [dict(State=2, Code='OK', Scalar=n, Text='') for n in (100, 130, -66)]


def test_ref_methods_still_require_bound_local_edges_and_cannot_restart_or_yield():
    body = '@CheckStaff(StaffRef)\n#FUNCTION\n#DIM REF StaffRef\n'
    for invalid in ('GOTO Missing', 'GOTO Done\n$done\n$DONE', '$done\nGOTO done',
                    'GOTO Done\nFOR LOCAL, 0, 2\n$Done\nNEXT', 'GOTO Done\n$Done\nRESTART',
                    'GOTO Done\nWAIT\n$Done', 'GOTOFORM %ARGS%\n$Done'):
        method, = script(body + invalid + '\nRETURNF StaffRef:0\n')
        assert method.issues, invalid


def test_preview_disposal_requires_the_guard_on_the_same_borrowed_cell(tmp_path):
    from tests.n01_linked import linked_public_package

    raw = """@SYSTEM_TITLE
#DIM DYNAMIC Preview, 4
CALL ClearPreview(Preview)
RETURN 0
@ClearPreview(Images)
#DIM REF Images, 0
#DIM Index
FOR Index, 0, 4
    SPRITEDISPOSE @"preview_{Index}"
    SIF Images:Index && GCREATED(Images:Index)
        GDISPOSE Images:Index
    Images:Index = 0
NEXT
RETURN 0
"""
    _, _, grants = linked_public_package(tmp_path, raw.encode())
    assert {'frame.d.i.bind', 'gfx.gdispose.i', 'host.gcreated', 'gfx.sprite-dispose.s'} <= {g.name for g in grants}
    for guard in ('Images:Index', 'Images:Index && GCREATED(Images:0)'):
        altered = raw.replace('Images:Index && GCREATED(Images:Index)', guard)
        assert 'gdispose-gid' in {e.code for e in script(altered)[1].issues}


def test_real_common_html_binds_the_text_output_and_count(tmp_path):
    from tests.n01_linked import linked_public_package
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the 4.981 common HTML library')
    root = Path(root)
    _, _, grants = linked_public_package(
        tmp_path, b'@SYSTEM_TITLE\nCALL AUTOMATIC_HTML_LINEBREAK("<b>x</b>", 32)\nRETURN 0\n',
        tables={'VariableSize.csv': (root / 'CSV/VariableSize.csv').read_bytes()},
        libraries={'COMMON_HTML.ERB': (root / 'ERB/COMMON_HTML.ERB').read_bytes()})
    assert {'frame.d.s.bind', 'frame.d.i.bind', 'frame.d.i.postinc', 'frame.s.s.html',
            'frame.d.s.set', 'html-print'} <= {g.name for g in grants}


def test_real_coloredfield_borrows_both_arrays_from_literal_try_and_keeps_catch():
    root = os.getenv('PA_SOURCE')
    if not root:
        pytest.skip('PA_SOURCE required for 4.981 map fixture')
    raw = Path(root) / 'ERB/COLOREDMAPS'
    lines = (raw / 'DRAW_COLOREDMAP.ERB').read_text(encoding='utf-8-sig').splitlines()
    # Exact declaration, literal TRY and CATCH from 4.981. The real caller has
    # a separate unsupported bitmap command at 36; don't claim its whole body.
    assert 'TRYCCALLFORM COLOREDFIELD(MAP, COLOR)' in lines[49]
    caller, = script('\n'.join(lines[:24] + [''] * 25 + lines[49:51] + ['RETURN', 'ENDCATCH', 'RETURN']))
    target, = script((raw / 'COLOREDFIELD.ERB').read_text(encoding='utf-8-sig'))
    assert not caller.issues and not target.issues
    result = prove([caller, target])
    assert result.get(2) == {'AA': (42,), 'MAPROW_COLORS': (42,)}
    caller, target = frames([caller, target], result)
    invocation, = [op for op in caller.ops if type(op.value) is Call]
    assert invocation.at.line == 50 and all(isinstance(v, _FrameBorrow) for v in invocation.value.args)
    assert len({v.number for v in invocation.value.args}) == 2
    assert [op.value[1:] for op in target.ops if op.kind == 'frame.d.s.bind'] == [(42, 0, 1), (42, 0, 2)]
    assert {'select', 'default', 'end-select'} <= {op.kind for op in caller.ops}


def test_matrix_forward_to_unique_public_procedure_emits_checked_dynamic_alias():
    us = script('@Parent\n#DIM DYNAMIC Palette, 3, 5\nCALL Relay(Palette)\nRETURN\n'
                '@Relay(Row)\n#DIM REF Row,0,0\nCALL Paint(Row)\nRETURN\n'
                '@Paint(DestArray)\n#DIM REF DestArray,0,0\nDestArray:1:2 = 19\nRETURN\n')
    assert all(not u.issues for u in us)
    p = prove(us, ['book-a', 'book-a', PUBLIC])
    assert p.get(2) == {'ROW': (3, 5)} and p.get(3) == {'DESTARRAY': (3, 5)}
    bound = frames(us, p)
    grants = read_requirements(enumerate(bound, 1))
    programs = lower_units(bound, bindings=grants)
    assert [(pr.nodes[0].entry.flags, grants[pr.nodes[0].value.capability-1].name) for pr in programs[1:]] == [
        (1, 'frame.d.i.bind'), (1, 'frame.d.i.bind')]
    write, = [o for o in bound[2].ops if o.kind == 'store']
    assert write.value.dest.indices[1:] == (15, 7)


def test_duplicate_names_are_book_local_not_foreign_or_global_winners():
    a, x = script('@Root\n#DIM SourceArray, 6\nCALL Paint(SourceArray)\nRETURN\n@Paint(BufX)\n#DIM REF BufX\nBufX:0 = 1\nRETURN\n')
    b, y = script('@Other\n#DIM SourceArray, 9\nCALL Paint(SourceArray)\nRETURN\n@Paint(BufX)\n#DIM REF BufX\nBufX:0 = 1\nRETURN\n')
    us = [a, x, b, y]
    p = prove(us, ['A', 'A', 'B', 'B'])
    assert (p.get(2), p.get(4)) == ({'BUFX': (6,)}, {'BUFX': (9,)})
    assert not prove(us, ['A', 'B', 'A', 'B']).edges
    assert not prove(us, ['A', 'A', 'A', 'A']).edges


def test_naked_ref_value_explicit_cell_and_method_call_cannot_borrow():
    a, x = script('@Root\n#DIM BufX, 8\nCALL Paint(BufX)\nRETURN\n@Paint(BufRef)\n#DIM REF BufRef\nBufRef=1\nRETURN\n')
    op = a.ops[0]
    assert prove([a, x]).get(2) == {'BUFREF': (8,)}
    for actual in [(Slot('BUFX', (0,)),), BareActuals((Slot('UNKNOWN', (0,)),), {0}),
                   (BorrowedTextVector('BUFX'),), (1,)]:
        bad = replace(a, ops=(op._replace(value=Call('paint', actual)),))
        proof = prove([bad, x])
        assert not proof.get(2)
        with pytest.raises(ValueError, match='unproved frame actual'):
            proof.bind(1, bad)
    assert not prove([replace(a, method=a.header), x]).edges
    assert not prove([a, replace(x, method=x.header)]).edges


def test_no_shape_from_disagreeing_owners_const_or_unanchored_cycle():
    a, b, x = script('@Root\n#DIM SourceArray, 5\nCALL Paint(SourceArray)\nRETURN\n'
                     '@Other\n#DIM SourceArray, 6\nCALL Paint(SourceArray)\nRETURN\n'
                     '@Paint(BufRef)\n#DIM REF BufRef\nBufRef:0 = 11\nRETURN\n')
    proof = prove([a, b, x])
    assert not proof.get(3)
    for i, owner, extent in [(1, a, 5), (2, b, 6)]:
        variant = proof.frame_for((i, owner.ops[0].at, 3), defaults=DEFAULTS)
        assert variant.ops[0].kind == 'frame.d.i.bind' and variant.ops[0].value[1:] == (extent, 0, 1)
    cycle, = script('@Cycle(BufRef)\n#DIM REF BufRef\nCALL Cycle(BufRef)\nRETURN\n')
    assert not prove([cycle]).get(1)
    assert not prove([replace(a, private=(a.private[0]._replace(const=True),)), x]).edges


def sort_rule_units(statement, *, prefix='UNSUPPORTED_COMMAND 1\n', declarations=''):
    from collections import Counter
    from tools.n01.batch import bind
    from tools.n01.symbols import BUILTINS, PackageNames

    method = frozenset({'build_sortrule'})
    sym = Symbols(native=True, game=True, engine_ordered=True, builtins=BUILTINS, macro_names=set(),
                  methods=method, text_methods=method)
    raw = ('@Caller\n#DIMS SORT_TARGET, 4\n#DIM SORT_IS_ASC, 7\n' + declarations + prefix + statement +
           '\nRETURN\n@BUILD_SORTRULE(ARG_SORT_TARGET, ARG_SORT_IS_ASC)\n#FUNCTIONS\n'
           '#DIMS REF ARG_SORT_TARGET\n#DIM REF ARG_SORT_IS_ASC\n'
           'ARG_SORT_IS_ASC:6 = 1\nRETURNF ARG_SORT_TARGET:3\n').encode()
    us = lower(raw, author=False, aliases={}, symbols=sym)
    package = PackageNames(labels=Counter(u.name for u in us), strings=set(method))
    return bind({'sort': us}, package=package, writer_symbols=sym, engine_order=('sort',))['sort']


SORT_CALL = 'BUILD_SORTRULE(SORT_TARGET,SORT_IS_ASC)'


@pytest.mark.parametrize('statement', [
    f'IF STRLENS({SORT_CALL})\nENDIF', f'LOCALS = %{SORT_CALL}%', f'PRINTFORML %{SORT_CALL}%',
    f'PRINTBUTTON {SORT_CALL}, 2', f'CALLF {SORT_CALL}',
])
def test_retired_mixed_method_supplies_shape_only(statement):
    caller, method = us = sort_rule_units(statement)
    assert [i.code for i in caller.issues] == ['unknown'] and not caller.ops and not method.issues
    witness, = caller.prefix_calls
    assert witness.at.line == 5 and witness.value.name == 'build_sortrule'
    p = prove(us)
    assert p.get(2) == {'ARG_SORT_TARGET': (4,), 'ARG_SORT_IS_ASC': (7,)}
    assert not p.edges and not p.method_targets and not p.method_names
    framed = p.frame_for(next(iter(p.variants)), defaults=DEFAULTS)
    assert [(op.kind, op.value[1:]) for op in framed.ops if op.kind.endswith('.bind')] == [
        ('frame.d.i.bind', (7, 0, 2)), ('frame.d.s.bind', (4, 0, 1))]
    assert prove(us, ['first', 'second']).get(2) is None


def test_only_typed_active_fields_supply_retired_evidence():
    for statement in (f'PRINTL %{SORT_CALL}%', f'PRINTFORML {SORT_CALL}', f'RESULTS \'= "{SORT_CALL}"',
                      f'[IF_DEBUG]\nPRINTFORML %{SORT_CALL}%\n[ENDIF]',
                      f'PRINTFORML %{SORT_CALL.replace("SORT_TARGET", "SORT_TARGET:0")}%',
                      f'PRINTFORML %{SORT_CALL.replace("SORT_IS_ASC", "SORT_TARGET")}%'):
        us = sort_rule_units(statement)
        assert us[0].issues and not us[0].ops and prove(us).get(2) is None
    us = sort_rule_units(f'PRINTFORML %{SORT_CALL}%', declarations='#DIM SORT_IS_ASC, 1\n')
    assert us[0].issues and not us[0].prefix_calls


def test_two_fields_on_one_line_retain_distinct_owner_tuples():
    other = 'BUILD_SORTRULE(TARGET_ALT,ASC_ALT)'
    us = sort_rule_units(f'PRINTFORML %{SORT_CALL}% %{other}%',
                         declarations='#DIMS TARGET_ALT, 9\n#DIM ASC_ALT, 10\n')
    assert len(us[0].prefix_calls) == 2
    p = prove(us)
    assert p.get(2) is None and not p.method_targets
    assert {(v['ARG_SORT_TARGET'], v['ARG_SORT_IS_ASC']) for v in p.variants.values()} == {
        ((4,), (7,)), ((9,), (10,))}


def test_live_mixed_method_still_requires_explicit_borrows():
    us = sort_rule_units(f'LOCALS = %{SORT_CALL}%', prefix='')
    assert not any(u.issues or u.prefix_calls for u in us)
    p = prove(us)
    assert p.method_targets == {(1, 'build_sortrule'): ('build_sortrule', 2)}
    a, b = frames(us, p)
    assert {o.kind for o in a.ops if o.kind.endswith('.lend')} == {'frame.s.i.lend', 'frame.s.s.lend'}
    write, = (o.value for o in b.ops if o.kind == 'store')
    assert write.dest.bank == 'frame.d.i' and write.dest.indices[1:] == (7, 6)
    grants = read_requirements(enumerate((a, b), 1))
    owner, child = lower_units((a, b), bindings=grants)
    invocation, = (n.value for n in owner.nodes if n.tag == 7)
    assert invocation.target.block == child.block and len(invocation.args) == 2



def test_original_map_family_becomes_checked_calls_only_in_selected_case():
    root = os.getenv('PA_SOURCE')
    if not root:
        pytest.skip('PA_SOURCE required for 4.981 map fixture')
    raw = Path(root)
    sym = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
    for bank in ('FLAG', 'TFLAG'):
        for ext, loader in [('csv', sym.table), ('als', sym.game_aliases)]:
            path = f'CSV/{bank}.{ext}'
            loader(path, (raw / path).read_bytes())
    header = 'ERB/DLC/DLC.ERH'
    sym.header(header, (raw / header).read_bytes())
    lines = (raw / 'ERB/MOVEMENTS/DRAW_MAP.ERB').read_text(encoding='utf-8-sig').splitlines()
    assert 'TRYCALLFORM MAP_%RESULTS%_{TFLAG:地圖切換}(AA)' in lines[54]
    site, = lower(('\n'.join(lines[:16] + [''] * 38 + [lines[54], 'RETURN'])).encode(),
                  author=False, symbols=sym, aliases={})
    original = next((raw / 'ERB/MOVEMENTS').rglob('MAP_00.ERB')).read_bytes()
    units = lower(original, author=False, aliases={}, symbols=sym)
    leaf = next(u for u in units if u.name == 'map_hakurei_1')
    scalar = next(u for u in units if u.name == 'map_viewing_name_0')
    assert not site.issues and not leaf.issues and scalar.method and not scalar.params
    by_value, = script('@MAP_DECOR_0\nRETURN\n')
    members = [site, leaf, scalar, by_value]
    proof = prove(members)
    assert proof.get(2) == {'AA': (50,)}
    result = proof.closed(1, site, {u.name for u in members}, True)
    branches = [op for op in result.ops if type(op.value) is Call]
    assert [op.value.name for op in branches] == ['map_decor_0', 'map_hakurei_1']
    assert branches[1].value.args == (BorrowedTextVector('AA'),) and branches[0].value.args == ()
    assert all(op.at.line == 55 for op in branches)


def test_flag_infix_ref_rejects_indexed_owners_and_noncanonical_decimal_spellings():
    raw = """@Starter
#DIM DYNAMIC BufRows, 4
CALLFORM Pick_{FLAG:3}_IDs(BufRows)
RETURN 1
@Pick_1_IDs(Vec)
#DIM REF Vec
Vec:1 = 92
RETURN 1
@Pick_01_IDs(Vect)
#DIM REF Vect
RETURN 1
"""
    units = script(raw)
    assert not any(u.issues for u in units)
    assert prove(units).shapes == {2: {'VEC': (4,)}}
    assert not prove(script(raw.replace('(BufRows)', '(BufRows:0)'))).shapes
    assert script(raw.replace('FLAG:3', 'FLAG:LOCAL'))[0].issues[0].code == 'dynamic'


def test_original_party_binds_five_vectors_only_to_decimal_arms():
    from tests.n01_linked import bind_public, original_scripts
    from tools.n01 import batch, binary_pack as bp

    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the 4.981 party routes')
    root = Path(root)
    folder = root / 'ERB/イベント関連/宴会'
    paths = {p.relative_to(root).as_posix() for p in folder.glob('ENKAI_*.ERB')}
    paths.update({'ERB/イベント関連/宴会.ERB', 'ERB/MOVEMENTS/物件関連/COMMON2.ERB'})
    raw, manifest, sy, package = original_scripts(root, paths)
    numbers = {1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12}
    routes = {f'enkai_{n}_参加者設定' for n in numbers}
    names = routes | {f'enkai_{n}_パラメータ補正' for n in numbers - {11, 12}}
    names.update({'enkai_entry', 'enkai_entry_charalist', 'get_mapid',
                  'enkai_10_主催者', 'enkai_8_主催者', 'enkai_8_住所不定キャラ'})
    assert package.labels['enkai_xxx_参加者設定'] == 1
    order = batch.engine_order(root, paths, sorted_mode=False)
    files = {}
    for path in order:
        units = lower(raw[path], author=False, aliases={}, symbols=sy, source_path=path)
        files[path] = tuple(u for u in units if u.name in names)
    inv = bind_public(files, raw, manifest, sy, package, order)
    assert {u.name for _, u, _ in inv.units} == names
    caller, = (u for _, u, _ in inv.units if u.name == 'enkai_entry')
    form, = (o for o in caller.ops if o.kind == 'call-form-args')
    assert form.value.form.fragments == ('ENKAI_', Slot('FLAG', (30,)), '_参加者設定')
    assert dict(form.routes) == dict.fromkeys(routes, ('borrow',) * 5)
    _, counts, grants = bp.full_layout(inv, {'op': {}})
    assert counts['compiledUnits'] == len(names) and not inv.blocked
    assert {'frame.d.i.lend', 'frame.s.i.lend', 'frame.d.i.bind', 'host.call_missing',
            'query.FINDELEMENT.RESULT.2', 'query.VARSIZE.RESULT.0'} <= {g.name for g in grants}


def test_full_layout_routes_two_extents_through_one_reborrow_without_counting_clones():
    from hashlib import sha256
    from tools.n01.batch import Source
    from tools.n01.binary_pack import full_layout
    from tools.n01.binary_verify import verify_package
    from tools.n01.kojo_candidate import FullInventory

    raw = (b'@SYSTEM_TITLE\n#DIM SmallBuf, 3\n#DIM LargeBuf, 7\nCALL Relay(SmallBuf)\nCALL Relay(LargeBuf)\nRETURN\n'
           b'@Relay(RowBuf)\n#DIM REF RowBuf\nCALL Paint(RowBuf)\nRETURN\n'
           b'@Paint(DestBuf)\n#DIM REF DestBuf\nDestBuf:1 = 42\nRETURN\n')
    sym = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
    sym.sum_sizes.update(DEFAULTS)
    src = Source('ERB/Rows.ERB', sha256(raw).hexdigest(), 'utf-8')
    rows = [(src, u, None) for u in lower(raw, author=False, aliases={}, symbols=sym)]
    inv = FullInventory((src,), rows, [], {}, {}, {}, {}, {}, True, symbols=sym)
    data, metrics, _ = full_layout(inv, {'op': {}})
    assert metrics['titleBound'] and metrics['units'] == metrics['compiledUnits'] == len(inv.units) == 3
    assert metrics['refSpecializedUnits'] == metrics['compiledRefExtraBlocks'] == 2
    verify_package(data, native=True, tables=())

def test_ref_method_clones_require_a_dominating_clear_and_no_reentry(tmp_path):
    from tests.n01_linked import public_inventory, public_package, run_frame_packages
    from tools.n01.binary_pack import full_layout

    raw = """@SYSTEM_TITLE
#DIM DYNAMIC FirstArray, 2
#DIM DYNAMIC SecondArray, 5
FirstArray:0 = 3
SecondArray:0 = 4
RETURN ShowList(FirstArray) == "a" && ShowList(SecondArray) == "b" && ShowList(FirstArray) == "a"
@ShowList(RefMembers)
#FUNCTIONS
#DIM REF RefMembers
VARSET LOCALS
FOR LOCAL,0,1
 IF RefMembers:LOCAL == 3
  LOCALS += @"a"
 ELSE
  LOCALS += @"b"
 ENDIF
NEXT
RETURNF Decorate(LOCALS)
@Decorate(ARGS)
#FUNCTIONS
RETURNF ARGS
"""
    inv = public_inventory(tmp_path / 'safe', raw.encode())
    _, (result,) = run_frame_packages(tmp_path, [public_package(inv)])
    assert result == dict(State=2, Code='OK', Scalar=1, Text='')
    for i, unsafe in enumerate((
        raw.replace('VARSET LOCALS', ''),
        raw.replace('VARSET LOCALS', 'SIF RefMembers:0 == 3\n    VARSET LOCALS'),
        raw.replace('RETURNF ARGS', '#DIM DYNAMIC RecursiveArray, 5\nRETURNF ShowList(RecursiveArray)'),
    )):
        altered = public_inventory(tmp_path / str(i), unsafe.encode())
        _, counts, _ = full_layout(altered, {'op': {}})
        assert not counts['titleBound'] and counts['compiledRefExtraBlocks'] == 0
        assert ('ERB/Dispatch.ERB', 1, 'blocked dependency: showlist') in altered.blocked


def test_original_bets_borrow_both_member_lists_on_one_line():
    from tests.n01_linked import original_public, public_package

    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for original dual REF list calls')
    folder = 'ERB/fromEN/Custom_Commands/'
    entries = {
        folder + 'Add_CUSTOM_COM0 Game List.ERB': ('add_game_bet_money', 'add_game_bet_charisma',
            'add_game_bet_bigmoney', 'add_game_bet_bigcharisma'),
        folder + 'Add_CUSTOM_COM0 Play Game.ERB': ('add_game_list_names',),
        'ERB/COMMON.ERB': ('get_money_yen', 'get_money_cm', 'lost_money_yen', 'lost_money_cm',
                           '金額表示', 'list_in_string'),
        'ERB/ステータス表示関連/INFO.ERB': ('tokanji', 'tokanjit', 'tokanjis'),
        'ERB/魔改内容/PRINT系/Print_&_Input.ERB': ('colormessage',),
    }
    inv = original_public(Path(root), entries, b'@SYSTEM_TITLE\nCALL ADD_GAME_BET_CHARISMA()\nRETURN 0\n')
    _, _, grants = public_package(inv)
    assert {'erh.ADD_GAME_WINNERS', 'erh.ADD_GAME_LOSERS', 'frame.s.s.fill'} <= {g.name for g in grants}
    assert not any(g.name.startswith('write.erh.ADD_GAME_') for g in grants)


def test_original_roster_methods_share_live_columns_and_keep_the_dtname_value():
    from tests.n01_linked import original_scripts
    from tools.n01 import batch, binary_pack as bp, w3_ref_closure as ref
    from tools.n01.kojo_candidate import FullInventory
    from tools.n01.terms import BorrowedIntVector, calls
    from tools.n01.w3_boot22_io_gfx import ROSTER, ROSTER_FUNC
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the 4.981 roster')
    root = Path(root)
    # Read the physical sites with the real headers and the libraries used by the menu.
    make = 'ERB/CHARA_LIST.ERB'
    scripts = {ROSTER, ROSTER_FUNC, make, 'ERB/COMMON.ERB', 'ERB/OBJ/GETOBJ.ERB', 'ERB/魔改内容/qol/qol_OBJ.ERB',
               'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB', 'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_個別処理.ERB'}
    raw, manifest, sy, package = original_scripts(root, scripts)
    units = {u.name: u for p in (ROSTER, ROSTER_FUNC, make)
             for u in lower(raw[p], author=False, aliases={}, symbols=sy, source_path=p)}
    owner, make_list = units['show_chara_list_dt'], units['make_chara_list']
    methods = (units['build_filter'], units['build_sortrule'])
    assert not any(u.issues for u in (owner, make_list, *methods))
    proc, first, second = [o for o in owner.ops if o.at.line in (254, 346, 353)]
    old = ref._roster_loans(manifest[ROSTER], owner, proc, proc.value, manifest[make], make_list, sy, sources=raw)
    assert [(l.shared, l.dimensions) for l in old.values()] == [('', (1,)), ('erh.CHRLIST', (310,)), ('', (1,))]

    # Isolate the two call sites from unrelated menu dependencies, keeping both full implementations.
    def bind(a=first, b=second, sources=raw):
        files = {ROSTER: (replace(owner, ops=(a, b)),), ROSTER_FUNC: methods}
        return batch.bind(files, package=package, sources=sources, writer_symbols=sy, engine_order=tuple(files))

    linked = bind()
    rows = [(manifest[p], u, None) for p, group in linked.items() for u in group]
    assert not any(u.issues for _, u, _ in rows)
    caller = rows[0][1]
    filt, sort = [op.value.value for op in caller.ops]
    columns = ('FILTER_TARGET', 'FILTER_OPR', 'FILTER_NUMBER', 'SORT_TARGET')
    assert filt.args == (*map(BorrowedTextVector, columns), SharedTextSlot('L_DTNAME', (0,)))
    assert sort.args == (BorrowedTextVector('SORT_TARGET'), BorrowedIntVector('SORT_IS_ASC'))
    scopes = {(s.path, u.header.line): PUBLIC for s, u, _ in rows}
    inv = FullInventory(tuple(manifest.values()), rows, [], {}, {}, {}, {}, {}, True, symbols=sy,
                        scopes=scopes, public_actor_nos=dict.fromkeys(scopes, bp.PUBLIC))
    proof = prove_ref_closure(rows, sy.sum_sizes, dict.fromkeys((1, 2, 3), PUBLIC),
                              dict.fromkeys((1, 2, 3)), {}, inventory=inv)
    def approved(wire):
        path, digest = bp._ERH_HEADERS[wire]
        return manifest[path].digest == digest
    frame = proof.frame_for(proof.entries[2], defaults=sy.sum_sizes, symbols=sy, checked_erh=approved)
    assert [op.value.limit for op in frame.ops if op.kind == 'for'] == [10, 1]
    assert [op.kind for op in frame.ops if op.kind.startswith('bulk.')] == ['bulk.shift1.' + n for n in columns[:3]]
    local = _frame_unit(caller, defaults=sy.sum_sizes, symbols=sy, checked_erh=approved, method_names=proof.method_names[1])
    assert [len(c.args) for o in local.ops for c in calls(o.value)] == [1, 0]
    _, counts, grants = bp.full_layout(inv, {'op': {}})
    assert counts['compiledUnits'] == 3 and not inv.blocked and not counts['titleBound']
    assert {g.name for g in grants if g.name.startswith('erh.')} == {'erh.' + n for n in (*columns, 'SORT_IS_ASC')}

    # A single explicit element, a substituted column or a changed header invalidates the whole call.
    call = first.value.value
    for args in (BareActuals(call.args, range(1, 5), {0}),
                 BareActuals((call.args[1], call.args[0], *call.args[2:]), range(5))):
        altered = first._replace(value=first.value._replace(value=replace(call, args=args)))
        assert bind(altered)[ROSTER][0].issues[0].code == 'ref-argument'
    header = bp._ERH_HEADERS['erh.FILTER_TARGET'][0]
    assert bind(sources=raw | {header: raw[header] + b' '})[ROSTER][0].issues[0].code == 'ref-argument'
    with pytest.raises(ValueError, match='unbound shared REF'):
        proof.frame_for(proof.entries[2], defaults=sy.sum_sizes, symbols=sy,
                        checked_erh=lambda w: approved(w) and w != 'erh.FILTER_OPR')
