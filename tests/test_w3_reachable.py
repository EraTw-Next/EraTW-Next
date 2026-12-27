"""Only native entries and explicit continuation edges decide which records survive."""
from pathlib import Path
import subprocess

import pytest

from tests.n01_linked import linked_public_package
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
