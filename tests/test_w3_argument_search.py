"""ARG search uses the real caller's defaults and the callee's typed v1 locals."""
from hashlib import sha256
import os
from pathlib import Path
import subprocess

import pytest

from tools.n01.binary_pack import _frame_unit, encode_programs, host_digest, read_requirements
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import lower
from tools.n01.kojo_core import lower_units
from tools.n01.symbols import BUILTINS, Symbols


def search(args, query, statement=''):
    source = (f'@SYSTEM_TITLE\nRETURN IS_HERE({args})\n'
              '@IS_HERE(ARG:2, ARG:1 = -1, ARG = -1)\n#FUNCTION\n'
              f'{statement}RETURNF FINDELEMENT(ARG, {query})\n').encode()
    symbols = Symbols(native=True, game=True, engine_ordered=True, builtins=BUILTINS,
                      macro_names=set(), methods=frozenset({'is_here'}))
    symbols.table('CSV/VariableSize.csv', b'ARG,200\n')
    units = lower(source, author=False, aliases={}, symbols=symbols)
    assert len(units) == 2 and not any(u.issues for u in units)
    framed = [_frame_unit(u, defaults=symbols.sum_sizes, symbols=symbols) for u in units]
    assert not read_requirements(enumerate(framed, 1))
    programs = lower_units(framed)
    assert programs[1].nodes[0].entry.flags == 3
    origins = {p.block: {at: [('search.erb', sha256(source).hexdigest(), at)]
                         for n in p.nodes for at in n.sources} for p in programs}
    blob = encode_programs(programs, origins)
    verify_package(blob, native=True, tables=())
    return blob


def test_argument_search_runs_in_the_binary_vm(tmp_path):
    cases = [('8', '-1', '', 0), ('-1, -1, 8', '-1', '', 1), ('-1, 8, 7', '-1', '', 2),
             ('5, 6, 7', '-1', '', -1), ('5, 6, 7', '0', '', 3),
             ('8', '-1, 1,,1', '', 1), ('8', '-1, 3, 2', '', -1),
             ('5, 6, 7', '-1', 'ARG:4 = -1\n', 4)]
    packages = []
    for i, (args, needle, statement, _) in enumerate(cases):
        path = tmp_path / f'search-{i}.etw'
        path.write_bytes(search(args, needle, statement))
        packages.append(str(path))
    root = Path(__file__).resolve().parents[1]
    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', 'run', '--project',
                          str(root / 'tests/kojo-core-tests'), '--', '--integer-packs', host_digest().hex(), *packages],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr
    assert [int(row[4:]) for row in run.stdout.splitlines() if row.startswith('I64 ')] == [c[-1] for c in cases]


def test_result_commands_use_typed_operands_and_the_live_borrowed_vector(tmp_path):
    from tests.n01_linked import linked_public_package, run_frame_packages

    raw = b"""@SYSTEM_TITLE
#DIM DYNAMIC Choices, 4
Choices:0 = 8
Choices:1 = 7
Choices:2 = 7
Choices:3 = 2
CALL FindMatches(Choices)
RETURN RESULT
@FindMatches(Items)
#DIM REF Items
#DIM DYNAMIC Hits
RESULT = 7
MATCH Items, RESULT
Hits = RESULT
FINDELEMENT Items, RESULT
RETURN Hits * 10 + RESULT
"""
    package = linked_public_package(tmp_path / 'ref', raw)
    grants, outcomes = run_frame_packages(tmp_path, [package])
    assert {'frame.d.i.range', 'frame.d.i.match', 'frame.d.i.find'} <= grants[0].keys()
    assert outcomes == [dict(State=2, Code='OK', Scalar=23, Text='')]

    _, _, bindings = linked_public_package(tmp_path / 'query', b"""@SYSTEM_TITLE
CALL ReadLevel("500")
RETURN RESULT
@ReadLevel(ARGS)
ISNUMERIC ARGS
SIF !RESULT
    RETURN -1
TOINT ARGS
GETPALAMLV RESULT, 15
RETURN RESULT
""")
    assert {'ISNUMERIC', 'TOINT', 'GETPALAMLV', 'write.RESULT'} <= {b.name for b in bindings}


def test_query_statements_require_fixed_unshadowed_types():
    def parse(line, macros=()):
        symbols = Symbols(native=True, game=True, engine_ordered=True, builtins=BUILTINS, macro_names=set(macros))
        raw = f'@Probe(Items)\n#DIM REF Items\n{line}\nRETURN RESULT\n'.encode()
        return lower(raw, author=False, aliases={}, symbols=symbols)[0]

    assert not parse('MATCH Items, 2').issues
    for line in ('MATCH Items:1, 2', 'MATCH Items, "2"', 'FINDELEMENT Items, 1, 0',
                 'ISNUMERIC ARG', 'TOINT ARG', 'TOINT ARGS, 1', 'GETPALAMLV ARG', 'GETPALAMLV ARGS, 2'):
        assert parse(line).issues, line
    for name in ('RESULT', 'MATCH'):
        assert parse('MATCH Items, 2', (name,)).issues


def test_argument_search_refuses_unproved_operands():
    for query in ('-1, 0, 201', '-1, LOCAL', 'ARG:1'):
        with pytest.raises(ValueError, match='unproved ARG search operands'):
            search('5', query)


_PICK = b"""@SYSTEM_TITLE
CALL Pick(7,4,"red","violet",1)
RETURN RESULT
@Pick(ARG:1, ARG:0=3, ARGS:1="", ARGS:0="", Axis=1)
#DIM DYNAMIC Axis
PRINTS ARGS:Axis
ARG:Axis = ARG:0 + ARG:Axis
ARGS:Axis '= ARGS:0
PRINTS ARGS:1
RETURN ARG:1 * 10 + FINDELEMENT(ARG, 11)
"""


@pytest.fixture
def argument_sizes():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the 4.981 ARG and ARGS extents')
    return {'VariableSize.csv': (Path(root) / 'CSV/VariableSize.csv').read_bytes()}


def test_live_argument_banks_share_fixed_reads_search_and_writes(tmp_path, argument_sizes):
    from tests.n01_linked import linked_public_package, run_frame_packages
    samples = [
        _PICK,
        _PICK.replace(b'7,4,"red","violet",1', b'9'),
        _PICK.replace(b'PRINTS ARGS:Axis', b'VARSET ARG'),
        b"""@SYSTEM_TITLE
CALL Outer(5,"outer",0)
RETURN RESULT
@Outer(ARG, ARGS, Axis)
#DIM DYNAMIC Axis
IF ARG == 5
    CALL Outer(8,"inner",0)
ENDIF
PRINTS ARGS:Axis
RETURN ARG:Axis
""",
        _PICK.replace(b'"violet",1', b'"violet",-1'),
        _PICK.replace(b'"violet",1', b'"violet",100'),
        _PICK.replace(b'PRINTS ARGS:Axis', b'').replace(b'"violet",1', b'"violet",200'),
    ]
    packages = [linked_public_package(tmp_path / str(i), raw, tables=argument_sizes)
                for i, raw in enumerate(samples)]
    bindings, results = run_frame_packages(tmp_path, packages)
    assert {'frame.d.i.get', 'frame.d.i.set', 'frame.d.i.find', 'frame.d.s.get', 'frame.d.s.set'} <= bindings[0].keys()
    assert results[:4] == [dict(State=2, Code='OK', Scalar=value, Text=text) for value, text in
                           [(111, 'redviolet'), (119, ''), (-1, 'violet'), (5, 'innerouter')]]
    assert [(r['State'], r['Code']) for r in results[4:]] == [(3, 'CAPABILITY_DENIED')] * 3


def test_live_arguments_require_pinned_sizes_and_contiguous_formals(tmp_path, argument_sizes):
    from tests.n01_linked import public_inventory
    from tools.n01.binary_pack import full_layout
    for i, (sample, sizes, reason) in enumerate([
            (_PICK, None, 'unproved argument bank'),
            (_PICK.replace(b'ARG:1,', b'ARG:2,'), argument_sizes, 'unproved argument bank ARG'),
            (_PICK.replace(b'#DIM DYNAMIC Axis', b'#DIM DYNAMIC Axis\n#DIM DYNAMIC ExtraA, 900\n#DIM DYNAMIC ExtraB, 900'),
             argument_sizes, 'argument frame extent')]):
        inv = public_inventory(tmp_path / str(i), sample, tables=sizes)
        _, counts, _ = full_layout(inv, {'op': {}})
        assert not counts['titleBound']
        assert any(reason in message for _, _, message in inv.blocked), inv.blocked


def test_original_sentinel_loops_compile_with_current_character_axes(tmp_path):
    from tests.n01_linked import linked_public_package
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for COMMON.ERB')
    root = Path(root)
    lines = (root / 'ERB/COMMON.ERB').read_bytes().splitlines(keepends=True)
    methods = b''.join(lines[3819:3886])
    assert [line.split(b'(')[0] for line in methods.splitlines() if line.startswith(b'@')] == [
        b'@IS_HERE', b'@IS_MET', b'@IS_ENABLED', b'@IS_MET_ENABLED', b'@IS_MASTER']
    tables = {name: (root / 'CSV' / name).read_bytes()
              for name in ('VariableSize.csv', 'CFLAG.csv', 'CFLAG.als', 'FLAG.csv', 'FLAG.als')}
    _, _, grants = linked_public_package(tmp_path, b'@SYSTEM_TITLE\r\nRETURN IS_HERE(1,-1,100)\r\n' + methods,
                                         tables=tables)
    assert {g.name for g in grants} == {'CFLAG', 'FLAG', 'MASTER', 'SPLIT_ITEM', 'frame.s.i.get', 'frame.s.i.set'}


@pytest.mark.parametrize('old,new', [('LOCAL:1 = 2', 'LOCAL:1 = 3'), ('-1)', '0)'),
                                     ('NEXT', 'LOCAL:1 = 3\nNEXT')])
def test_changed_sentinel_or_loop_write_cannot_prove_index(old, new):
    from tools.n01.kojo_core import CoreLoweringError
    source = ('@CheckArgs(ARG, ARG:1)\n#FUNCTION\nLOCAL:1 = FINDELEMENT(ARG, -1)\n'
              'SIF LOCAL:1 == -1\nLOCAL:1 = 2\nFOR LOCAL, 0, LOCAL:1\n'
              'SIF ARG:LOCAL\nRETURNF 1\nNEXT\nRETURNF 0\n')
    symbols = Symbols(native=True, game=True, engine_ordered=True, builtins=BUILTINS,
                      macro_names=set(), methods=frozenset({'checkargs'}))
    symbols.table('CSV/VariableSize.csv', b'ARG,200\nLOCAL,50\nLOCALS,50\n')
    unit, = lower(source.replace(old, new).encode(), author=False, aliases={}, symbols=symbols)
    assert not unit.issues
    frame = _frame_unit(unit, defaults=symbols.sum_sizes, symbols=symbols)
    grants = read_requirements([(1, frame)])
    with pytest.raises(CoreLoweringError, match='frame slot must be fixed'):
        lower_units([frame], bindings=grants)


def test_private_regex_search_reports_real_operand_tags(tmp_path):
    from tests.n01_linked import linked_public_package
    blob, identity, grants = linked_public_package(tmp_path, b"""@SYSTEM_TITLE
#DIMS DYNAMIC KEYS, 4
KEYS:1 '= "snow"
KEYS:3 '= "seven"
LOCALS '= "^s"
RETURN FINDELEMENT(KEYS, "^s") + FINDLASTELEMENT(KEYS, LOCALS)
""")
    assert {'frame.d.s.find', 'frame.d.s.last'} <= {b.name for b in grants}
    path = tmp_path / 'patterns.etw'
    path.write_bytes(blob)
    root = Path(__file__).resolve().parents[1]
    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', 'run', '--project',
                          str(root / 'tests/kojo-core-tests'), '--', '--frame-pattern',
                          identity['hostAbiAndTablesSha256'], str(path)],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr
