"""Original title services and the native launcher's save boundary."""
from dataclasses import replace
import os
from pathlib import Path
import subprocess

import pytest

from tests.n01_linked import linked_public_package, original_scripts
from tools.n01 import batch, binary_pack as bp, launch
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import TR_INIT_PATH, TR_MAPS
from tools.n01.kojo_candidate import FullInventory, _registered_pages


def title_inventory(*, translation=False, demo=False):
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original SYSTEM_TITLE')
    path = 'ERB/TITLE.ERB'
    scripts = {path, 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'}
    if translation:
        scripts.add(TR_INIT_PATH)
    raw, manifest, symbols, package = original_scripts(Path(root), scripts)
    units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
    title, = (u for u in units if u.name == 'system_title')
    files = {path: (replace(title, ops=tuple(o for o in title.ops if o.at.line <= 22)),)}
    if translation:
        # Exercise the real call and the three TR_DB statements independently
        # of the preceding card, dish and portrait initializers.
        files[path] = (replace(title, ops=tuple(o for o in title.ops if o.at.line == 28)),)
        db, = batch.lower(raw[TR_INIT_PATH], author=False, aliases={}, symbols=symbols, source_path=TR_INIT_PATH)
        files[TR_INIT_PATH] = (replace(db, ops=tuple(o for o in db.ops if o.at.line >= 61)),)
    elif demo:
        show, = (u for u in units if u.name == 'badapple')
        files[path] = (replace(title, ops=tuple(o for o in title.ops if o.at.line == 122)), show)
    linked = batch.bind(files, package=package, sources=raw, writer_symbols=symbols, engine_order=tuple(files))
    rows = [(manifest[p], u, None) for p, group in linked.items() for u in group]
    assert not any(u.issues for _, u, _ in rows)
    scopes = {(s.path, u.header.line): ('public', bp.PUBLIC) for s, u, _ in rows}
    return FullInventory(tuple(manifest.values()), rows, [], {}, {}, {}, {}, {}, True, symbols=symbols,
                         scopes=scopes, public_actor_nos=dict.fromkeys(scopes, bp.PUBLIC))


@pytest.fixture(scope='module')
def startup():
    return title_inventory()


@pytest.fixture(scope='module')
def translations():
    return title_inventory(translation=True)


def test_missing_translation_xml_rejects_the_call_chain(translations):
    inv = replace(translations, blocked=[])
    _, counts, _ = bp.full_layout(inv, {'op': {}})
    assert counts['compiledUnits'] == 0
    assert any('tw_csv_chs.xml' in why for _, _, why in inv.blocked)


def test_translation_records_are_bound_to_the_distributed_xml(translations, tmp_path):
    root = Path(os.environ['PA_SOURCE'])
    if not (root / 'plugins').is_dir():
        pytest.skip('original translation XML required')
    digests = {s.path: s.digest for s in translations.manifest}
    pages, _ = _registered_pages(root, digests)
    assert TR_MAPS.keys() <= pages.keys()
    inv = replace(translations, blocked=[], xml_pages=pages)
    data, counts, grants = bp.full_layout(inv, {'op': {}})
    assert counts['compiledUnits'] == 2
    assert {g.name: g.parameters for g in grants if g.name.startswith('host.tr_')} == {
        'host.tr_connect': (), 'host.tr_csv.xml': (2, 2), 'host.tr_taste.xml': (2,)}
    verify_package(data, native=True, tables=bp.runtime_tables(inv))
    (tmp_path / 'plugins').mkdir()
    for wire, (leaf, _, _) in TR_MAPS.items():
        altered = pages[wire][:-1] + b'!'
        (tmp_path / 'plugins' / leaf).write_bytes(altered)
        assert wire not in _registered_pages(tmp_path, digests)[0]
        bad = replace(inv, blocked=[], xml_pages={**pages, wire: altered})
        _, counts, _ = bp.full_layout(bad, {'op': {}})
        assert counts['compiledUnits'] == 0 and any(leaf in why for _, _, why in bad.blocked)


def test_title_uses_one_closed_global_slot_operation(startup):
    data, counts, grants = bp.full_layout(replace(startup, blocked=[]), {'op': {}})
    assert counts['compiledUnits'] == 1
    assert [(g.name, g.parameters, g.result) for g in grants if g.name.startswith('system.')] == [
        ('system.title-globals', (), 0)]
    assert not {'GLOBAL', 'write.GLOBAL'} & {g.name for g in grants}
    assert {'host.boot22.timer100', 'audio.stopbgm', 'audio.stopsound'} <= {g.name for g in grants}
    verify_package(data, native=True, tables=bp.runtime_tables(startup))


def test_title_global_import_rejects_reordered_sources_without_qol_frames(startup, tmp_path, monkeypatch):
    from tools.n01 import w4_abcd_facade
    src, title, _ = startup.units[0]
    unit = replace(title, ops=tuple(o for o in title.ops if o.at.line <= 17))
    inv = replace(startup, blocked=[], units=[(src, unit, None)])
    valid, _, _ = bp.full_layout(inv, {'op': {}})
    tables = tuple(bp.runtime_tables(inv))
    identity = verify_package(valid, native=True, tables=tables)
    encode = w4_abcd_facade.encode_layout

    def reorder(programs, provenance, **kwargs):
        # Re-encode so that all outer block and directory digests remain valid.
        sources = provenance[programs[0].block][unit.ops[1].at]
        sources[1], sources[2] = sources[2], sources[1]
        return encode(programs, provenance, **kwargs)

    monkeypatch.setattr(w4_abcd_facade, 'encode_layout', reorder)
    invalid, _, _ = bp.full_layout(inv, {'op': {}})
    with pytest.raises(ValueError, match='PACK_CAPABILITY: title global source'):
        verify_package(invalid, native=True, tables=tables)
    check_title_import(tmp_path, identity, valid, [invalid])


def check_title_import(tmp_path, identity, valid, rejected):
    reference = tmp_path / 'title.etw'
    reference.write_bytes(valid)
    altered = []
    for i, data in enumerate(rejected):
        path = tmp_path / f'invalid-{i}.etw'
        path.write_bytes(data)
        altered.append(str(path))
    repo = Path(__file__).resolve().parents[1]
    sdk = repo / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project', str(repo / 'tests/kojo-core-tests'),
                          '--', '--title-sites', identity['hostAbiAndTablesSha256'], str(reference), *altered],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr


def test_title_demo_requires_original_wait_and_shared_teardown(tmp_path):
    inv = title_inventory(demo=True)
    valid, counts, _ = bp.full_layout(inv, {'op': {}})
    assert counts['compiledUnits'] == 2
    tables = tuple(bp.runtime_tables(inv))
    identity = verify_package(valid, native=True, tables=tables)
    title, (src, unit, _) = inv.units
    volume, sound, play, wait, close, stop, ret = unit.ops
    rejected = []
    for actions in (
        (play._replace(at=play.at._replace(start=play.at.start+1)), wait, close, stop),
        (play, wait._replace(value=(6572*33-1, 0)), close, stop),
        (play, wait, close._replace(at=close.at._replace(stop=close.at.stop-1)), stop),
        (play, wait, stop, close),
    ):
        changed = replace(unit, ops=(volume, sound, *actions, ret))
        bad = replace(inv, blocked=[], units=[title, (src, changed, None)])
        data, counts, _ = bp.full_layout(bad, {'op': {}})
        assert counts['compiledUnits'] == 2
        with pytest.raises(ValueError, match='PACK_CAPABILITY: title demo'):
            verify_package(data, native=True, tables=tables)
        rejected.append(data)
    check_title_import(tmp_path, identity, valid, rejected)


def test_title_global_slot_requires_the_entire_original_sequence(startup):
    src, unit, _ = startup.units[0]
    clear, load, copy, save, reload, *tail = unit.ops
    for ops in ((clear, load, save, reload, *tail),
                (clear, reload, copy, save, load, *tail),
                (clear, load, copy, save, reload, load, *tail),
                (clear._replace(value=2), load, copy, save, reload, *tail)):
        inv = replace(startup, blocked=[], units=[(src, replace(unit, ops=ops), None)])
        _, counts, _ = bp.full_layout(inv, {'op': {}})
        assert counts['compiledUnits'] == 0 and 'load-global' in counts['titleFailure']


def test_first_schedules_both_original_handlers_in_engine_order(startup):
    root = Path(os.environ['PA_SOURCE'])
    system, music = 'ERB/SYSTEM.ERB', 'ERB/DLC/音乐补丁/音乐播放.ERB'
    raw, manifest, symbols, package = original_scripts(root, [system, music])
    units = [(manifest[p], u, None) for p in (system, music) for u in batch.lower(
        raw[p], author=False, aliases={}, symbols=symbols, source_path=p) if u.name == 'eventfirst']
    assert len(units) == package.labels['eventfirst'] == 2
    order = batch.engine_order(root, {system, music}, sorted_mode=False)
    handlers = bp._event_order([1, 2], units, order)
    assert handlers == (2, 1)
    assert units[1][1].ops[0].value.dest.bank == 'BGMVOLUME'
    assert any(o.kind == 'begin' and o.value == 'SHOP' and o.at.line == 30 for o in units[0][1].ops)
    assert list(bp._phase_routes('FIRST', {'eventfirst': handlers}, units, {}, handlers)) == [
        ('EVENTFIRST', '1', 2), ('EVENTFIRST', '2', 1)]
    assert not bp._event_order([1, 2], units, (system,))
    assert not bp._event_order([1, 2], units, (*order, system))
    assert not bp._event_order([1, 1], units, order)
    for members, ordered in (({}, ()), ({'eventfirst': handlers}, (1,))):
        with pytest.raises(ValueError, match='blocked dependency: scene EVENTFIRST'):
            list(bp._phase_routes('FIRST', members, units, {}, ordered))


def test_new_game_keeps_the_guard_and_never_grants_a_reset(startup):
    src, _, _ = startup.units[0]
    raw = (Path(os.environ['PA_SOURCE']) / src.path).read_bytes()
    title, = (u for u in batch.lower(raw, author=False, aliases={}, symbols=startup.symbols,
                                    source_path=src.path) if u.name == 'system_title')
    ops = tuple(o for o in title.ops if 112 <= o.at.line <= 116)
    guard, reset, add, begin, otherwise = ops
    assert bp._title_first(ops) == (guard, begin, otherwise)
    for altered in (ops[1:], ops[:2] + ops[3:], (guard, add, reset, begin, otherwise),
                    (guard, reset, add._replace(value=1), begin, otherwise),
                    (guard, reset, add._replace(value=False), begin, otherwise),
                    (guard, reset._replace(at=add.at), add, begin, otherwise),
                    (guard, reset, add, begin._replace(value='SHOP'), otherwise), ops * 2):
        assert bp._title_first(altered) is None
    for wire in ('system.reset-data', 'RESETDATA'):
        with pytest.raises(ValueError, match='PACK_CAPABILITY'):
            bp.native_policy([wire])


def test_new_game_rejects_missing_permit_and_reordered_origins(startup, tmp_path, monkeypatch):
    from tools.n01 import w4_abcd_facade
    from tools.n01.kojo_core import Interact, _VOID
    src, title, _ = startup.units[0]
    inv = replace(startup, blocked=[], units=[(src, replace(title, ops=title.ops[:5]), None)])
    valid, _, _ = bp.full_layout(inv, {'op': {}})
    tables = tuple(bp.runtime_tables(inv))
    identity = verify_package(valid, native=True, tables=tables)
    encode = w4_abcd_facade.encode_layout
    _, reset, add, begin, _ = bp._TITLE_FIRST

    def unlicensed(programs, provenance, **kwargs):
        program, = programs
        clear, init, *rest = program.nodes
        wait = Interact(0xfffffffe, 1, 0, (), _VOID, _VOID, (), init.value.next, None, None, None)
        forged = replace(init, tag=4, value=wait, sources=(begin.at,))
        provenance[program.block][begin.at] = [(src.path, src.digest, op.at) for op in origins]
        return encode([replace(program, nodes=(clear, forged, *rest))], provenance, **kwargs)

    monkeypatch.setattr(w4_abcd_facade, 'encode_layout', unlicensed)
    rejected = []
    for origins, reason in (((begin,), 'source'), ((begin, add, reset), 'source'),
                            ((begin, reset, add), 'rendezvous')):
        invalid, _, _ = bp.full_layout(inv, {'op': {}})
        with pytest.raises(ValueError, match='PACK_CAPABILITY: BEGIN ' + reason):
            verify_package(invalid, native=True, tables=tables)
        rejected.append(invalid)
    check_title_import(tmp_path, identity, valid, rejected)


@pytest.mark.parametrize('directory', ['', 'sav'])
def test_global_save_round_trip_with_slot_and_desktop_lock(tmp_path, directory):
    tables = {'GameBase.csv': b'Code,4981\n'}
    data, _, _ = linked_public_package(tmp_path / 'source', b'@SYSTEM_TITLE\nRETURN 0\n', tables=tables)
    game, pack, store = tmp_path / 'game', tmp_path / 'native.etw', tmp_path / 'store'
    pack.write_bytes(data)
    (game / 'CSV').mkdir(parents=True)
    (game / 'CSV/GameBase.csv').write_bytes(tables['GameBase.csv'])
    with launch.prepare(game, pack, store) as session:
        folder = session.game / directory
        folder.mkdir(exist_ok=True)
        (folder / 'global.sav').write_bytes(b'\x00\xffglobal')
        (folder / 'global.sav.lock').touch()
        (folder / 'save02.sav').write_bytes(b'slot 2')
        expected = launch._slots(session.game, allowed_dirs=('CSV', 'ERB', 'sav'))
        assert len(expected) == 2
        session.publish()
    source, = launch.recovery_sources(game, pack, store)
    assert source['slots'] == sorted(expected)
    copy = tmp_path / 'recovered'
    launch.recover_to(game, pack, store, source['id'], copy)
    for location in (store, copy):
        with launch.prepare(game, pack, location) as session:
            session.verify()
            folder = session.game / directory
            assert (folder / 'global.sav').read_bytes() == b'\x00\xffglobal'
            assert (folder / 'save02.sav').read_bytes() == b'slot 2'
            assert not (folder / 'global.sav.lock').exists()


def test_global_slot_never_accepts_aliases_empty_files_or_foreign_locks(tmp_path):
    subdir = tmp_path / 'sav'
    subdir.mkdir()
    slot = tmp_path / 'global.sav'
    slot.touch()
    with pytest.raises(ValueError, match='empty native save'):
        launch._slots(tmp_path)
    slot.write_bytes(b'one')
    (subdir / 'global.sav').write_bytes(b'two')
    with pytest.raises(ValueError, match='Ambiguous'):
        launch._slots(tmp_path)
    (subdir / 'global.sav').rename(subdir / 'other.sav')
    with pytest.raises(ValueError, match='Unexpected native output'):
        launch._slots(tmp_path)
    (subdir / 'other.sav').unlink()
    lock = tmp_path / 'global.sav.lock'
    lock.write_bytes(b'foreign')
    with pytest.raises(ValueError, match='Invalid N01 global save lock'):
        launch._slots(tmp_path)
    lock.write_bytes(b'')
    with pytest.raises(ValueError, match='Unexpected file'):
        launch._slots(tmp_path, allowed_dirs=('sav',))


@pytest.mark.parametrize('name', ['global.sav', 'global.sav.lock'])
def test_global_save_rejects_linked_session_files(tmp_path, name):
    source = tmp_path / 'foreign'
    source.write_bytes(b'global' if name == 'global.sav' else b'')
    (tmp_path / name).hardlink_to(source)
    with pytest.raises(ValueError, match='unlinked|Invalid N01 global save lock'):
        launch._slots(tmp_path)
