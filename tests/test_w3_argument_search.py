"""ARG search uses the real caller's defaults and the callee's typed v1 locals."""
from hashlib import sha256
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


def test_argument_search_refuses_unproved_operands():
    for query in ('-1, 0, 201', '-1, LOCAL', 'ARG:1'):
        with pytest.raises(ValueError, match='unproved ARG search operands'):
            search('5', query)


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
