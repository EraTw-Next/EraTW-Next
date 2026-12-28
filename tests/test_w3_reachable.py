"""Only native entries and explicit continuation edges decide which records survive."""
from pathlib import Path
import subprocess

import pytest

from tests.n01_linked import linked_public_package, public_inventory, public_package
from tools.n01.binary_pack import _frame_unit, read_requirements
from tools.n01.compiler import lower
from tools.n01.kojo_core import CoreLoweringError, lower_units
from tools.n01.symbols import BUILTINS, Symbols


def compile_body(raw):
    symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS)
    units = lower(raw, author=False, aliases={}, symbols=symbols, source_path='ERB/Dispatch.ERB')
    assert not any(u.issues for u in units)
    framed = [_frame_unit(u, defaults={'LOCAL': 50, 'LOCALS': 50}, symbols=symbols) for u in units]
    grants = read_requirements(enumerate(framed, 1))
    return lower_units(framed, bindings=grants)


def test_punctuated_static_target_keeps_the_whole_identifier(tmp_path):
    from tests.n01_linked import run_frame_packages

    package = linked_public_package(tmp_path, (
        '@SYSTEM_TITLE\nCALL Menu☆Item\nRETURN RESULT\n'
        '@Menu\nRETURN 5\n@Menu☆ITEM\nJUMP Choice＆Next\n@Choice＆Next\nRETURN 27\n').encode())
    grants, (result,) = run_frame_packages(tmp_path, [package])
    assert result == dict(State=2, Code='OK', Scalar=27, Text='')
    assert not any(n.startswith('dispatch.') for n in grants[0])


def test_original_k11_unique_procedure_does_not_define_a_method_or_a_short_name():
    from tests.n01_linked import original_scripts
    from tools.n01.terms import calls
    from tools.n01.trace_sources import source_root

    root = source_root()
    if not root.is_dir():
        pytest.skip('requires the 4.981 source named by PA_SOURCE')
    path = ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/雾雨迷境/'
            '帮助少女行动☆！/M_KOJO_K11_2_少女行动☆！.ERB')
    raw, _, sy, package = original_scripts(root, {path, 'ERB/COMMON.ERB', 'ERB/コマンド関連/COMF/依頼/FUNC_IRAI.ERB',
                                               'ERB/コマンド関連/COMF/日常系/COMF443 固有コマンド.ERB'})
    unit, = lower(raw[path], author=False, aliases={}, symbols=sy, source_path=path)
    assert not unit.issues and unit.source_name == 'UNIQUE_COM_少女行动DA☆ZE'
    assert package.labels[unit.name] == 1 and not package.labels[unit.name.split('☆')[0]]
    assert unit.name not in sy.methods and not unit.method
    assert {'irai_start', 'update_tongkuan_guolv'} <= {c.name for op in unit.ops for c in calls(op.value)}


@pytest.mark.parametrize('text', ['@Menu☆', '@Menu☆ß', '@Menu*Item', '@Menu☆Item\n#FUNCTION\nRETURNF 1',
                                  '@Menu\n#DIM Value☆Item'])
def test_invalid_procedure_or_nonprocedure_name_stays_rejected(text):
    sy = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS)
    unit, = lower(text.encode(), author=False, aliases={}, symbols=sy)
    assert unit.issues


@pytest.mark.parametrize('loop,end,shared', [
    ('REPEAT ARG', 'REND', True),
    ('FOR COUNT,0,ARG', 'NEXT', True),
    ('FOR ARG:1,0,ARG', 'NEXT', False),
])
def test_counted_methods_propagate_counter_writes_to_their_callers(tmp_path, loop, end, shared):
    raw = f"""@SYSTEM_TITLE
RETURN Wrap(4)
@Wrap(ARG)
#FUNCTION
RETURNF Measure(ARG) + 1
@Measure(ARG)
#FUNCTION
{loop}
    SIF COUNT == 2
        BREAK
{end}
RETURNF COUNT
"""
    inv = public_inventory(tmp_path, raw.encode())
    _, _, grants = public_package(inv)
    framed = [_frame_unit(u, defaults=inv.symbols.sum_sizes, symbols=inv.symbols) for _, u, _ in inv.units]
    _, wrapper, method = lower_units(framed, bindings=grants)
    assert wrapper.nodes[0].entry.flags == method.nodes[0].entry.flags == (1 if shared else 3)
    # Initialization, BREAK and normal completion all write the same live
    # counter. A frame-only loop can still be called from a pure expression.
    writes = [node.sources[0].line for node in method.nodes if node.tag == 5 and node.value.capability
              and grants[node.value.capability-1].name == 'write.COUNT']
    assert writes == ([8, 10, 11] if shared else [])


def test_native_procedure_result_survives_dispatch_and_optional_miss(tmp_path):
    raw = b"""@SYSTEM_TITLE
CALL FIND_MENU
TRYCALLFORM MENU_{RESULT}
TRYCALLFORM ABSENT_{RESULT}
RETURN RESULT
@FIND_MENU
RETURN 7
@MENU_7
RETURN RESULT + NEXT_MENU()
@NEXT_MENU
#FUNCTION
RETURNF 1
"""
    data, identity, grants = linked_public_package(tmp_path, raw)
    assert {g.name for g in grants} == {'dispatch.try', 'TOSTR', 'RESULT', 'write.RESULT'}
    package = tmp_path / 'returns.etw'
    package.write_bytes(data)
    root = Path(__file__).resolve().parents[1]
    sdk = root / '.local/win-wave1/sdk9/dotnet.exe'
    subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                    str(root / 'tests/kojo-core-tests'), '--', '--procedure-results',
                    identity['hostAbiAndTablesSha256'], str(package)], check=True, timeout=90)


def test_terminal_loop_body_keeps_zero_trip_wait_and_resume(tmp_path):
    raw = b'@SYSTEM_TITLE\nFOR LOCAL, 0, 4\nRETURN 7\nNEXT\nWAIT\nFLAG:1 = 1\nRETURN 4\n'
    program, = compile_body(raw)
    assert all(n.sources[0].line != 4 for n in program.nodes)
    guard, = (n.value for n in program.nodes if n.tag == 2)
    assert program.node(guard.arms[0][1].node).value.value.value == 7
    wait = program.node(guard.otherwise.node)
    assert wait.tag == 4 and wait.sources[0].line == 5
    write = program.node(wait.value.accepted.node)
    assert write.sources[0].line == 6 and program.node(write.value.next.node).value.value.value == 4
    linked_public_package(tmp_path, raw)


def test_try_keeps_hit_and_catch_even_when_both_return(tmp_path):
    raw = (b'@SYSTEM_TITLE\nTRYCCALLFORM {ARG}\nRETURN 1\nCATCH\nRETURN 0\nENDCATCH\n'
           b'PRINTL unreachable\nRETURN -1\n')
    p, = compile_body(raw)
    dispatch, guard, hit, miss = p.nodes
    assert dispatch.value.next.node == 2 and guard.tag == 2
    assert p.node(guard.value.arms[0][1].node) == hit and p.node(guard.value.otherwise.node) == miss
    assert (hit.sources[0].line, miss.sources[0].line) == (3, 5)
    _, _, grants = linked_public_package(tmp_path, raw)
    assert 'dispatch.try' in {g.name for g in grants}


def test_static_try_continuation_is_relocated_with_disconnected_next(tmp_path):
    raw = (b'@SYSTEM_TITLE\nFOR LOCAL, 1, 4\nRETURN 7\nNEXT\nTRYCALL ApplyTest\n'
           b'@ApplyTest\nRETURN 2\n')
    parent, child = compile_body(raw)
    call, = (n.value for n in parent.nodes if n.tag == 7)
    assert call.target == (child.block, 1) and parent.node(call.next.node).tag == 5
    assert all(n.sources[0].line != 4 for n in parent.nodes)
    linked_public_package(tmp_path, raw)


@pytest.mark.parametrize('tail,diagnostic', [
    (b'WAIT\nRETURN 3\n', 'unreachable core records'),
    (b'TRYCALL Child\nRETURN 3\n@Child\nRETURN 4\n', 'unreachable dispatch entry'),
    (b'TRYCCALLFORM {ARG}\nCATCH\nRETURN 0\nENDCATCH\nRETURN 4\n', 'unreachable dispatch entry'),
])
def test_no_orphaned_parked_wait_or_handler(tail, diagnostic):
    with pytest.raises(CoreLoweringError, match=diagnostic):
        compile_body(b'@SYSTEM_TITLE\nRETURN 2\n' + tail)


def test_closed_procedures_park_neither_after_a_jump_nor_after_two_returns(tmp_path):
    from tests.test_w3_frame_join import _frame_output

    # ITEMDATA transfers directly to a replacement. ABL-style menus may
    # return from every arm before an obsolete PRINTW.
    _, (branches, jump, live) = _frame_output(tmp_path, [
        '@SYSTEM_TITLE\nCALL ChoiceTest(1)\nLOCAL = RESULT\nCALL ChoiceTest(0)\nRETURN LOCAL*10+RESULT\n'
        '@ChoiceTest(ARG)\nIF ARG\nRETURN 7\nELSE\nRETURN 4\nENDIF\nPRINTW unreachable\nRETURN 0\n',
        '@SYSTEM_TITLE\nCALL FirstItem\nRETURN RESULT\n@FirstItem\nJUMP NextItem\nINPUT\nRETURN 0\n'
        '@NextItem\nRETURN 9\n',
        '@SYSTEM_TITLE\nCALL Closed\nRETURN 4\n@Closed\nWAIT\nRETURN 6\nWAIT\nRETURN 0\n'])
    assert branches == dict(State=2, Code='OK', Scalar=74, Text='')
    assert jump == dict(State=2, Code='OK', Scalar=9, Text='')
    assert live == dict(State=1, Code='OK', Scalar=0, Text='')


def test_only_proved_header_entry_may_discard_a_disconnected_local_cycle(tmp_path):
    from tests.n01_linked import run_frame_packages

    loop = b'$RETRY\nWAIT\nGOTO RETRY\n'
    raw = b'@SYSTEM_TITLE\nCALL Closed\nRETURN RESULT\n@Closed\nRETURN 7\n' + loop
    live = b'@SYSTEM_TITLE\nCALL Closed\nRETURN RESULT\n@Closed\nGOTO RETRY\nRETURN 7\n' + loop
    _, (done, parked) = run_frame_packages(tmp_path, [
        linked_public_package(tmp_path / 'dead', raw), linked_public_package(tmp_path / 'live', live)])
    assert done['State'] == 2 and done['Scalar'] == 7
    assert parked['State'] == 1
    with pytest.raises(CoreLoweringError, match='unreachable core records'):
        compile_body(b'@SYSTEM_TITLE\nRETURN 7\n' + loop)


def test_ablup_only_enters_canonical_parameterless_slots_at_the_header(tmp_path):
    from tools.n01.binary_pack import full_layout

    source = ('@SYSTEM_TITLE\nRETURN 7\n@{}\nINPUT\nIF RESULT\nRETURN 0\nELSE\n'
              'PRINTW still reachable\nRETURN 3\nENDIF\nPRINTW unreachable\n')
    for name in ('ABLUP0', 'ABLUP99'):
        linked_public_package(tmp_path / name, source.format(name).encode())
    for name in ('ABLUP00', 'ABLUP100', 'ABLUP4(ARG)', 'COM1'):
        inv = public_inventory(tmp_path / name, source.format(name).encode())
        full_layout(inv, {'op': {}})
        assert any(line == 3 and 'unreachable core records' in reason for _, line, reason in inv.blocked)


def test_public_proof_does_not_cover_scene_entries_or_an_unscoped_body(tmp_path):
    from dataclasses import replace
    from tests.n01_linked import public_inventory
    from tools.n01.binary_pack import full_layout

    raw = b'@SYSTEM_TITLE\nCALL Closed\nRETURN 2\n@Closed\nRETURN 7\nWAIT\nRETURN 0\n'
    scene = public_inventory(tmp_path / 'scene', b'@SYSTEM_TITLE\nRETURN 7\nWAIT\nRETURN 0\n')
    other = replace(public_inventory(tmp_path / 'other', raw), scopes=None, public_actor_nos={})
    for inv, line in ((scene, 1), (other, 4)):
        data, counts, _ = full_layout(inv, {'op': {}})
        assert data is None and counts['compiledUnits'] == 0
        assert any(i == line and 'unreachable core records' in r for _, i, r in inv.blocked)


@pytest.mark.parametrize('tail', [
    'TWAIT 20, 1', 'WAITANYKEY', 'INPUTS', 'TINPUT 50, 0', 'PRINTBUTTON "ok", 1\nINPUT',
    'TRYCCALLFORM X_{ARG}\nCATCH\nRETURN 1\nENDCATCH',
])
def test_full_linker_rejects_unentered_timers_buttons_and_handlers(tmp_path, tail):
    from tests.n01_linked import public_inventory
    from tools.n01.binary_pack import full_layout

    raw = f'@SYSTEM_TITLE\nCALL Closed\nRETURN 2\n@Closed\nRETURN 7\n{tail}\nRETURN 0\n'
    inv = public_inventory(tmp_path, raw.encode())
    data, counts, _ = full_layout(inv, {'op': {}})
    assert data is None and counts['compiledUnits'] == 0
    assert any(line == 4 and 'unreachable' in reason for _, line, reason in inv.blocked)
