"""Two ordinary REF banks for the original 2,000-slot equipment list."""
from dataclasses import replace
import os
from pathlib import Path

import pytest

from tests.n01_linked import bind_public, original_scripts, public_inventory, public_package, run_frame_packages
from tools.n01 import batch, binary_pack as bp, w3_card_list as card
from tools.n01.terms import BorrowedIntVector, calls
from tools.n01.w3_ref_closure import prove_ref_closure


@pytest.fixture(scope='module')
def inventory():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original card list REF sites')
    path = card.SOURCE[0]
    raw, manifest, sy, package = original_scripts(Path(root), {
        path, 'ERB/魔改内容/qol/qol_card.ERB', 'ERB/魔改内容/qol/qol_card_shop.ERB'})
    # Isolate the five direct loans, keeping the real owners, declarations
    # and signatures. Calls to the rest of the UI are outside this proof.
    entries = {card.OWNER, 'qol_card_market_ui', *card.SITES}
    units = batch.lower(raw[path], author=False, aliases={}, symbols=sy, source_path=path)
    group = tuple(replace(u, ops=tuple(o for o in u.ops if all(c.name in entries for c in calls(o.value))))
                  for u in units if u.name in entries)
    assert {u.name for u in group} == entries
    return bind_public({path: group}, raw, manifest, sy, package, (path,))


def prove(inv):
    ids = range(1, len(inv.units)+1)
    return prove_ref_closure(inv.units, inv.symbols.sum_sizes, dict.fromkeys(ids, ('public', bp.PUBLIC)),
                             dict.fromkeys(ids), {}, inventory=inv)


def test_equipment_and_market_keep_distinct_list_variants(inventory):
    proof = prove(inventory)
    ids = {u.name: i for i, (_, u, _) in enumerate(inventory.units, 1)}
    owner = ids[card.OWNER]
    assert proof.card_owners == {owner}
    banks = proof.bind(owner, inventory.units[owner-1][1])
    assert sum(d.size for d in banks.private) == 2018
    assert [d.name for d in banks.private if d.size == 1000] == ['L_CARD_IDS', card.UPPER]
    for name, (at, pos, arity, _, formal) in card.SITES.items():
        site = owner, at, ids[name]
        assert proof.variants[site][formal.name] == (2000,)
        op, = [o for o in banks.ops if o.at == at]
        assert op.value.args[pos] == BorrowedIntVector('L_CARD_IDS')
        assert op.value.args[arity:] == (BorrowedIntVector(card.UPPER),)
        if name != 'qol_card_ui_draw_list':
            market, = [s for s in proof.edges if s[0] == ids['qol_card_market_ui'] and s[2] == ids[name]]
            assert proof.variants[market][formal.name] == (10,)
            assert proof.destinations[market] != proof.destinations[site]


def test_equipment_list_needs_both_originals_and_a_closed_owner(inventory):
    src, unit, _ = next(row for row in inventory.units if row[1].name == card.OWNER)
    for path in (src.path, card.HEADER[0]):
        altered = tuple(replace(s, digest='0'*64) if s.path == path else s for s in inventory.manifest)
        assert not prove(replace(inventory, manifest=altered)).card_owners
    assert not prove(replace(inventory, public_actor_nos={})).card_owners
    extra = card.VECTOR._replace(name='EXTRA', size=31)
    changed = replace(unit, private=(*unit.private, extra))
    rows = [(s, changed if u is unit else u, cause) for s, u, cause in inventory.units]
    assert not prove(replace(inventory, units=rows)).card_owners
    call, = [o for o in unit.ops if o.at.line == 115]
    escape = call._replace(value=call.value._replace(name='unrelated'))
    with pytest.raises(ValueError, match='card list escapes'):
        card.owner_banks(replace(unit, ops=(*unit.ops, escape)))
    target = next(u for _, u, _ in inventory.units if u.name == 'card_list_sort')
    with pytest.raises(ValueError, match='unproved card loan'):
        card.borrower_banks(target, {'L_IDS': (10,)})


def swap(root, left, right):
    raw = f"""@SYSTEM_TITLE
#DIM DYNAMIC Low, 1000
#DIM DYNAMIC High, 1000
Low:999 = 3
High:0 = 5
High:999 = 7
CALL CARD_LIST_SORT(Low, {left}, {right})
RETURN Low:999*100+High:0*10+High:999
@CARD_LIST_SORT(L_IDS, L_I, L_BEST)
#DIM REF L_IDS
#DIM DYNAMIC L_I
#DIM DYNAMIC L_BEST
#DIM DYNAMIC L_TMP
L_TMP = L_IDS:L_I
L_IDS:L_I = L_IDS:L_BEST
L_IDS:L_BEST = L_TMP
RETURN 1
"""
    inv = public_inventory(root, raw.encode())
    (src, caller, _), (_, callee, _) = inv.units
    call, = [o for o in caller.ops if o.kind == 'call']
    # Isolate the swap from CARD_LIST_SORT:2514–2516. The test owner has
    # explicit banks so no unrelated script gets the original source grant.
    call2 = call._replace(value=call.value._replace(args=(*call.value.args, BorrowedIntVector('HIGH'))))
    caller = replace(caller, ops=tuple(call2 if o is call else o for o in caller.ops))
    callee, _ = card.borrower_banks(callee, {'L_IDS': (2000,)})
    return public_package(replace(inv, units=[(src, caller, None), (src, callee, None)]))


def test_swap_across_banks_and_fault_on_both_outside_edges(tmp_path):
    pairs = ((999, 1000), (1999, 999), (-1, 999), (999, 2000))
    grants, results = run_frame_packages(tmp_path, (swap(tmp_path / str(i), *p) for i, p in enumerate(pairs)))
    for bindings in grants:
        assert bindings.keys() == {'frame.d.i.bind', 'frame.d.i.get', 'frame.d.i.lend', 'frame.d.i.set'}
    assert [(r['State'], r['Code'], r['Scalar']) for r in results[:2]] == [(2, 'OK', 537), (2, 'OK', 753)]
    assert [(r['State'], r['Code']) for r in results[2:]] == [(3, 'CAPABILITY_DENIED')]*2
