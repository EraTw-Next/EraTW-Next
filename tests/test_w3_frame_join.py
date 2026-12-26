"""STRJOIN consumes the current frame and only the selected vector slice."""
from dataclasses import replace
from hashlib import sha256
import json
from pathlib import Path
import subprocess

import pytest

from tests.n01_linked import linked_public_package
from tools.n01.binary_pack import _frame_unit, encode_programs, read_requirements
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import lower
from tools.n01.kojo_core import lower_unit
from tools.n01.symbols import BUILTINS, Symbols


def test_frame_join_round_trip_and_live_bounds(tmp_path):
    raw = """@SYSTEM_TITLE
#DIMS DYNAMIC Parts, 4
#DIM DYNAMIC Hits, 3
Parts:0 '= "A"
Parts:2 '= "雨"
Hits:0 = -12
Hits:2 = 8
PRINTS STRJOIN(Parts)
PRINTS STRJOIN(Hits, "|")
PRINTS STRJOIN(Parts, "", 4, 0)
PRINTS STRJOIN(Parts,,++LOCAL)
PRINTS STRJOIN(Hits, ".", , 2)
LOCALS:1 '= "X"
PRINTS STRJOIN(LOCALS, "--", 1, 2)
CALL Display(Parts)
RETURN LOCAL
@Display(Items)
#DIMS REF Items, 0
PRINTS STRJOIN(Items, "@", 1, 3)
RETURN 0
"""
    paths = []
    bad = ('-1, 2', '1, -1', '4, 0', '2, 2', '1, 9223372036854775807')
    samples = [raw] + [f"""@SYSTEM_TITLE
#DIM DYNAMIC Hits, 3
LOCAL = {pair}
PRINTS STRJOIN(Hits, "", LOCAL, LOCAL:1)
RETURN 0
""" for pair in bad]
    for i, sample in enumerate(samples):
        root = tmp_path / str(i)
        data, identity, grants = linked_public_package(root, sample.encode())
        if i == 0:
            by_name = {g.name: g for g in grants}
            assert {'frame.d.s.bind', 'frame.d.s.lend', 'frame.s.s.join',
                    'frame.d.s.joinrest', 'frame.d.i.join', 'frame.d.i.joinrest'} <= by_name.keys()
            assert all(g.permission == 1 and g.result == 2 for g in grants if '.join' in g.name)
        path = root / 'join.etw'
        path.write_bytes(data)
        paths.extend((identity['hostAbiAndTablesSha256'], str(path)))
    base = Path(__file__).resolve().parents[1]
    sdk = base / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                          str(base / 'tests/kojo-core-tests'), '--', '--frame-output', *paths],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr
    first, *failures = [json.loads(line) for line in run.stdout.splitlines() if line.startswith('{')]
    assert first == dict(State=2, Code='OK', Scalar=1, Text='A,,雨,-12|0|8,雨,-12.0X--@雨@')
    assert [(x['State'], x['Code'], x['Text']) for x in failures] == [(3, 'HOST_FAULT', '')] * len(bad)


@pytest.mark.parametrize('args', ['"text"', 'RESULTS', 'ARG', 'FLAG', 'LOCAL:1', 'LOCALS, 3',
                                  'LOCAL, "x", "1"', 'LOCAL,,, "two"', 'LOCAL, "", 1, 2, 3'])
def test_join_rejects_unproved_shapes_and_ill_typed_operands(args):
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    unit, = lower(f'@Bad\nPRINTS STRJOIN({args})\nRETURN\n'.encode(),
                  author=False, aliases={}, symbols=profile)
    assert unit.issues and unit.issues[0].at.line == 2


def test_join_static_overrun_is_rejected_before_link_and_after_encoding():
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    raw = b'@SYSTEM_TITLE\n#DIM DYNAMIC Hits, 4\nPRINTS STRJOIN(Hits, ",", 2, 2)\nRETURN 0\n'
    def compile_frame(text):
        unit, = lower(text, author=False, aliases={}, symbols=profile)
        assert not unit.issues
        return _frame_unit(unit, defaults={'LOCAL': 50, 'LOCALS': 50}, symbols=profile)
    with pytest.raises(ValueError, match='frame join bounds'):
        compile_frame(raw.replace(b'2, 2)', b'2, 3)'))
    unit = compile_frame(raw)
    grants = read_requirements([(1, unit)])
    program = lower_unit(unit, bindings=grants)
    origins = {program.block: {at: [('test.erb', sha256(raw).hexdigest(), at)]
                               for n in program.nodes for at in n.sources}}
    first, *rest = program.nodes
    assert grants[first.value.capability - 1].name == 'frame.d.i.join'
    args = first.value.args
    effect = first.value._replace(args=(*args[:-1], replace(args[-1], value=3)))
    altered = replace(program, nodes=(replace(first, value=effect), *rest))
    blob = encode_programs([altered], origins, grants=grants)
    with pytest.raises(ValueError, match='PACK_BOUNDS: frame join range'):
        verify_package(blob, native=True, tables=())
