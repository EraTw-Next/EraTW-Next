"""Required PLAYER arguments at the original 4.981 procedure entries."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path
import pytest

from tests.n01_linked import bind_public, original_scripts, public_package
from tools.n01 import batch, binary_pack as bp
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_core import lower_units
from tools.n01.w3_boot22_io_gfx import PLAYER_HEADERS, PLAYER_INPUT


def player_inventory(root):
    names = {s.casefold() for s in PLAYER_HEADERS} | {
        'com_order', 'exp_up', 'heterosex', 'otokogirai', 'ejacu_encode', 'ejacu_write_raw',
        'ejacu_receiver_is_character', 'ejacu_initiator_is_character', 'declare_ejaculation'}
    paths = {p for p, *_ in PLAYER_HEADERS.values()} | {
        'ERB/COMMON.ERB', 'ERB/コマンド関連/COMORDER.ERB', 'ERB/ステータス計算関連/SOURCE/EJACU_EVENT.ERB'}
    raw, manifest, symbols, package = original_scripts(root, paths)
    title = 'ERB/PlayerEntry.ERB'
    raw[title] = (b'@SYSTEM_TITLE\nTFLAG:103 = PLAYER\nCALL EQUIP_COM742(PLAYER+1)\n'
                  b'TFLAG:104 = PLAYER\nCALL EQUIP_COM742(PLAYER+1)\nRETURN PLAYER\n')
    manifest[title] = batch.Source(title, sha256(raw[title]).hexdigest(), 'utf-8')
    order = (title, *batch.engine_order(root, paths, sorted_mode=False))
    files = {}
    for path in order:
        units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
        files[path] = tuple(u for u in units if path == title or u.name in names)
    return bind_public(files, raw, manifest, symbols, package, order)


@pytest.fixture(scope='module')
def inventory():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for original PLAYER procedures')
    return player_inventory(Path(root))


def test_required_player_input_keeps_the_original_global_read_only_elsewhere(inventory):
    assert len(inventory.units) == 21
    _, _, grants = public_package(inventory)
    port, = [g for g in grants if g.name == PLAYER_INPUT]
    assert (port.access, port.mode, port.parameters, port.result) == ('effect', 4, (1,), 0)
    assert 'PLAYER' in {g.name for g in grants} and 'write.PLAYER' not in {g.name for g in grants}


def test_player_entry_needs_original_extent_source_and_actor(inventory):
    src, u, _ = next(row for row in inventory.units if row[1].name == 'equip_com742')
    actors = inventory.public_actor_nos.copy()
    actors.pop((src.path, u.header.line))
    damaged = [replace(inventory, public_actor_nos=actors)]
    for path in (src.path, 'CSV/VariableSize.csv'):
        manifest = tuple(replace(s, digest='0'*64) if s.path == path else s for s in inventory.manifest)
        damaged.append(replace(inventory, manifest=manifest))
    for item in damaged:
        inv = replace(item, blocked=[])
        data, counts, _ = bp.full_layout(inv, {'op': {}})
        assert not data and not counts['titleBound']
        assert any((p, line) == (src.path, u.header.line) for p, line, _ in inv.blocked)


def test_player_argument_is_required_and_cannot_be_substituted_in_the_package(inventory):
    src, target, _ = next(row for row in inventory.units if row[1].name == 'equip_com742')
    title, root, _ = next(row for row in inventory.units if row[1].name == 'system_title')
    sizes = bp._SystemFrameSizes(inventory.symbols.sum_sizes, {'PLAYER': 200})
    proc = bp._frame_unit(target, defaults=sizes, symbols=inventory.symbols)
    grants = bp.read_requirements(((1, root), (2, proc)), system_requests={1: set(), 2: {PLAYER_INPUT}})
    op = next(o for o in root.ops if o.kind == 'call')
    omitted = op._replace(value=op.value._replace(args=()))
    with pytest.raises(ValueError, match='required PLAYER actual'):
        lower_units([replace(root, ops=(omitted,)), proc], bindings=grants)
    with pytest.raises(ValueError, match='unbound PLAYER parameter'):
        lower_units([root, replace(proc, ops=proc.ops[1:])], bindings=grants)

    caller, callee = lower_units([root, proc], bindings=grants)
    origins = {p.block: {at: [(s.path, s.digest, at)] for n in p.nodes for at in n.sources}
               for p, s in ((caller, title), (callee, src))}
    first, *tail = callee.nodes
    arg, = first.value.args
    assert first.sources == (target.header,) and (arg.tag, arg.value) == (5, 1)
    tables = tuple(bp.runtime_tables(inventory))
    for bad in (replace(arg, value=2), replace(arg, tag=1)):
        altered = replace(first, value=first.value._replace(args=(bad,)))
        data = bp.encode_programs([caller, replace(callee, nodes=(altered, *tail))], origins,
                                  grants=grants, tables=tables)
        with pytest.raises(ValueError, match='PACK_CAPABILITY: PLAYER entry'):
            verify_package(data, native=True, tables=tables)
    origins[callee.block][target.header] = [(src.path, src.digest, target.header._replace(stop=target.header.stop-1))]
    data = bp.encode_programs([caller, callee], origins, grants=grants, tables=tables)
    with pytest.raises(ValueError, match='PACK_CAPABILITY: boot22 source'):
        verify_package(data, native=True, tables=tables)
