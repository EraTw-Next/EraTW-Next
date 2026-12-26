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
