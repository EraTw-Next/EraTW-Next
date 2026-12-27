"""Original title services and the native launcher's save boundary."""
from dataclasses import replace
import os
from pathlib import Path

import pytest

from tests.n01_linked import linked_public_package, original_scripts
from tools.n01 import batch, binary_pack as bp, launch
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory


@pytest.fixture(scope='module')
def startup():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original SYSTEM_TITLE')
    path = 'ERB/TITLE.ERB'
    raw, manifest, symbols, package = original_scripts(
        Path(root), {path, 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'})
    units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
    title, = (u for u in units if u.name == 'system_title')
    prefix = replace(title, ops=tuple(o for o in title.ops if o.at.line <= 22))
    linked = batch.bind({path: (prefix,)}, package=package, sources=raw, writer_symbols=symbols,
                        engine_order=(path,))
    unit, = linked[path]
    assert not unit.issues
    loc = path, unit.header.line
    return FullInventory(tuple(manifest.values()), [(manifest[path], unit, None)], [], {}, {}, {}, {}, {},
                         True, symbols=symbols, scopes={loc: ('public', bp.PUBLIC)}, public_actor_nos={loc: bp.PUBLIC})


def test_title_uses_one_closed_global_slot_operation(startup):
    data, counts, grants = bp.full_layout(replace(startup, blocked=[]), {'op': {}})
    assert counts['compiledUnits'] == 1
    assert [(g.name, g.parameters, g.result) for g in grants if g.name.startswith('system.')] == [
        ('system.title-globals', (), 0)]
    assert not {'GLOBAL', 'write.GLOBAL'} & {g.name for g in grants}
    assert {'host.boot22.timer100', 'audio.stopbgm', 'audio.stopsound'} <= {g.name for g in grants}
    verify_package(data, native=True, tables=bp.runtime_tables(startup))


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
