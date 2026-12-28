"""Integer-list assignments in the 4.981 medical scripts."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path

import pytest

from tests.n01_linked import original_scripts
from tools.n01 import batch, binary_pack as bp
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory
from tools.n01.symbols import BUILTINS, Symbols
from tools.n01.terms import Literal, Slot


def test_set_ignores_only_the_final_expression_separator():
    symbols = Symbols(native=True, engine_ordered=True, game=True, headers_known=True,
                      macro_names=set(), builtins=BUILTINS)

    def lower(statement):
        unit, = batch.lower(f'@SYSTEM_TITLE\n{statement}\nRETURN 0\n'.encode(), author=False,
                            aliases={}, symbols=symbols, source_path='ERB/Rows.ERB')
        return unit

    unit = lower("""LOCAL = 5,
LOCAL:1 = 10,13,16,
LOCALS '= @"a,b",
LOCALS:1 = a,b,""")
    assert not unit.issues
    scalar, row, quoted, form = unit.ops[:4]
    assert scalar.kind == 'store' and scalar.value.value == 5
    assert row.value == (Slot('LOCAL', (1,)), (10, 13, 16))
    assert quoted.value.value == Literal('a,b')
    assert form.value.value == 'a,b,'
    for line in ('LOCAL = ,', 'LOCAL = 7,,', 'LOCAL = 1,,2,', """LOCALS '= "x,",,"""):
        assert lower(line).issues[0].code == 'missing-argument'


def test_character_list_is_limited_to_the_declared_row():
    symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    symbols.header('ERB/Rows.ERH', b'#DIM CHARADATA SAVEDATA EI_BASE,100')

    def lower(statement):
        u, = batch.lower(f'@SYSTEM_TITLE\n{statement}\nRETURN 0\n'.encode(), author=False,
                         aliases={}, symbols=symbols, source_path='ERB/Rows.ERB')
        return u

    good = lower('EI_BASE:52:98 = MAX(0,8e3-LOCAL*200), MIN(1,LOCAL)')
    assert not good.issues
    with pytest.raises(ValueError, match='unbound integer list'):
        bp._frame_unit(good, defaults=bp._SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {}), symbols=symbols)
    for bad in ('EI_BASE:52:99 = 1,2', 'EI_BASE:LOCAL:42 = 1,2', 'EI_BASE:52:LOCAL = 1,2',
                'EI_BASE:52:98 = MAX(1,RAND:4),2', 'EI_BASE:52:98 = 1,"2"'):
        assert lower(bad).issues, bad


def test_original_medical_rows_lower_to_checked_character_cells():
    if not (source := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for medical scripts')
    root = Path(source)
    med = 'ERB/DLC/MEDICINE/'
    scripts = {p.relative_to(root).as_posix() for p in (root / med).iterdir() if p.suffix.lower() == '.erb'}
    raw, manifest, symbols, _ = original_scripts(root, scripts | {'ERB/COMMON.ERB'})
    names = {'drug_menu', 'drug_price', 'special_skill', 'medical_bills', 'epreb', 'medical_satisfaction', 'mev', 'aid'}
    units = {u.name: u for path in scripts for u in
             batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path) if u.name in names}
    assert units.keys() == names and not any(u.issues for u in units.values())
    prices = [op.value for op in units['drug_price'].ops if op.kind == 'integer-list-store']
    assert [dest for dest, _ in prices] == [Slot('PRC', (i, 0)) for i in range(8)]
    assert [len(row) for _, row in prices] == [13, 16, 17, 10, 13, 15, 19, 7]
    rows = [op for op in units['mev'].ops if op.kind == 'integer-list-store']
    assert [op.at.line for op in rows] == [71, 77, 78]
    assert rows[0].value == (Slot('EI_BASE', (52, 42)), (1, 0, 101, 19009, 1900, 1900, 100, 19000, 50, 100))
    assert rows[1].value[1][4:8] == (53000, 53000, 325, 530000)
    # Package the exact three assignments independently of the rest of the menu.
    path = 'ERB/Rows.ERB'
    original = raw[med + 'MEDICINE_EVENT.ERB']
    program = b'@SYSTEM_TITLE\n' + b'\n'.join(original[o.at.start:o.at.stop] for o in rows) + b'\nRETURN 0\n'
    src = batch.Source(path, sha256(program).hexdigest(), 'utf-8')
    unit, = batch.lower(program, author=False, aliases={}, symbols=symbols, source_path=path)
    assert not unit.issues
    loc = path, unit.header.line
    inv = FullInventory((*manifest.values(), src), [(src, unit, None)], [], {}, {}, {}, {}, {}, True,
                        symbols=symbols, scopes={loc: ('public', bp.PUBLIC)}, public_actor_nos={loc: bp.PUBLIC})
    data, counts, grants = bp.full_layout(inv, {'op': {}})
    assert counts['titleBound'] and [g.name for g in grants] == ['erh.EI_BASE', 'write.erh.EI_BASE']
    assert (grants[1].mode, grants[1].scope, grants[1].parameters) == (3, 2, (1, 1, 1))
    verify_package(data, native=True, tables=bp.runtime_tables(inv))
    changed = tuple(replace(s, digest='0' * 64) if s.path == med + 'EIRIN.ERH' else s for s in inv.manifest)
    assert not bp.full_layout(replace(inv, manifest=changed, blocked=[]), {'op': {}})[1]['titleBound']
