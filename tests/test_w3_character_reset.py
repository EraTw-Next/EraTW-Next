"""Native character reset must retain the ERH vector and selected actor."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path

import pytest

from tests.n01_linked import original_public, public_package
from tools.n01 import binary_pack as bp

RESET = {
    'ERB/COMMON.ERB': ('is_male', 'is_futa', 'has_penis', 'is_doutei', 'ask_yn', 'reset_chara',
                       'set_futanari', 'set_loli', 'set_virgin', 'set_virgin_light', 'set_well_exp', 'set_yariman'),
    'ERB/fromEN/Addition/ADD_EXTENDED_TRAITS.ERB': lambda name: name.startswith('add_extended_trait'),
    'ERB/fromEN/MISC.ERB': ('is_child', 'clear_cevent', 'pc_vig_recover'),
    'ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB': ('pregnancy_var_reset',),
    'ERB/NEWGAME/NEWGAME_CUSTOM.ERB': ('chara_validate',),
    'ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB': ('update_main_update_abl', 'set_minimum_exp', 'update_main_update_sex_exp'),
    'ERB/NEWGAME/NEWGAME_VIRGINITY.ERB': ('virgin_set_apply_part',),
    'ERB/魔改内容/TRANSLATION/CSV.ERB': ('exp_tr',),
    'ERB/口上・メッセージ関連/TINKO_TYPE.ERB': ('tinko_decide',),
}


@pytest.fixture(scope='module')
def reset():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for original RESET_CHARA')
    return original_public(Path(root), RESET, b'@SYSTEM_TITLE\nCALL RESET_CHARA(1, 1)\nWAIT\nRETURN 0\n')


def test_reset_chara_links_all_real_traits_and_clear_row(reset):
    _, _, grants = public_package(reset)
    assert len(reset.units) == 79
    caller, = (u for _, u, _ in reset.units if u.name == 'reset_chara')
    assert len(next(op.routes for op in caller.ops if op.at.line == 3477)) == 46
    assert {g.name for g in grants if 'CHILDNAME' in g.name} == {'bulk.set0.CHILDNAME'}


def test_reset_requires_original_header_and_empty_whole_row(reset):
    header = bp._ERH_HEADERS['erh.CHILDNAME'][0]
    manifest = tuple(replace(s, digest=sha256(b'changed').hexdigest()) if s.path == header else s
                     for s in reset.manifest)
    changed = replace(reset, blocked=[], manifest=manifest)
    assert not bp.full_layout(changed, {'op': {}})[1]['titleBound']

    src, unit, _ = next(row for row in reset.units if row[1].name == 'reset_chara')
    op, = (o for o in unit.ops if o.at.line == 3445)
    fill = op.value
    for bad in (fill._replace(value=replace(fill.value, text='x')), fill._replace(start=1),
                fill._replace(dest=fill.dest._replace(indices=(fill.dest.indices[0], 1)))):
        edited = replace(unit, ops=tuple(o._replace(value=bad) if o is op else o for o in unit.ops))
        rows = [(s, edited if u is unit else u, c) for s, u, c in reset.units]
        changed = replace(reset, units=rows, blocked=[])
        assert not bp.full_layout(changed, {'op': {}})[1]['titleBound']
        assert any(p == src.path and line == unit.header.line for p, line, _ in changed.blocked)


def test_child_name_bulk_actions_are_closed():
    assert bp._bulk_signature('bulk.set0.CHILDNAME') == ((1, 1, 2), 0, 3, 2, 2)
    for action in ('set1', 'set2', 'shift0', 'column0', 'remove', 'asc1', 'MATCH0'):
        with pytest.raises(ValueError):
            bp.native_policy(['bulk.' + action + '.CHILDNAME'])
