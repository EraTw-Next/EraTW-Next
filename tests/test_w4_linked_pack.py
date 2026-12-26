"""Small ordered game inputs, independent of the frozen 4.981 acceptance run."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path

import pytest

from tools.n01 import character_art as art, w4_abcd_facade as facade, w4_d_pack as daily
from tools.n01 import w4c_sender_closure as sender
from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import full_layout, runtime_tables
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_delta import BASE, PERSONAL
from tools.n01.kojo_relink import Relinks


def _source(root, path, raw):
    target = root / path
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(raw)
    return sha256(raw).hexdigest()


def test_ordered_sender_wires_and_empty_route_inventory(tmp_path, monkeypatch):
    (tmp_path / BASE / PERSONAL).mkdir(parents=True)
    _source(tmp_path, 'ERB/Title.ERB', b'@SYSTEM_TITLE\nCALL MARK_MESSAGE\nRETURN 1\n')
    caller = _source(tmp_path, daily.SENDER, b'@KOJO_MESSAGE_SEND\nRETURN 1\n')
    mark = _source(tmp_path, sender.MARK[0], b'\n\n\n@MARK_MESSAGE\nM:1 = 0\nRETURN M:1\n')
    size = _source(tmp_path, 'CSV/VariableSize.csv', b'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\nM,200\n')
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    build = Session().build(tmp_path, profile, native=True)
    assert not any(u.issues for units in build.files.values() for u in units)

    def prepare():
        return facade.prepare_inventory(tmp_path, build, profile, [], {}, [], {'diagnostics': []}, Relinks())

    with pytest.raises(ValueError, match='ledger drift'):
        prepare()
    # Separate receipt for an empty fixture ledger. Keep the real admission checks.
    monkeypatch.setattr(daily, '_ROWS', sha256(b'').hexdigest())
    monkeypatch.setattr(daily, '_SOURCES', sha256(b'').hexdigest())
    monkeypatch.setattr(daily, 'SENDER_SHA', caller)
    inv = prepare()
    assert inv.physical_count == len(inv.units) == 3
    assert inv.w4_sender_keys == inv.w4_sender_sites == inv.w4_pending_tier == {}
    assert not full_layout(inv, {'op': {}})[1]['titleBound']
    monkeypatch.setattr(sender, 'MARK', (sender.MARK[0], mark))
    monkeypatch.setattr(sender, 'CSV_HASH', size)
    inv = prepare()
    package, count, bindings = full_layout(inv, {'op': {}})
    assert count['titleBound'] and count['compiledUnits'] == 3 and not inv.blocked, inv.blocked
    assert count['w4FrameShims'] == count['pendingRouteKeys'] == count['refExtraBlocks'] == 0
    assert {wire.name for wire in bindings} == {'write.w52.M', 'w52.M'}
    verify_package(package, native=True, tables=runtime_tables(build))


def test_paired_install_has_no_partial_overwrite(tmp_path, monkeypatch):
    rows = b''.join(f'PRINTDW page-{n}\r\n'.encode() for n in range(1, 175))
    digest = _source(tmp_path, art._F002, rows)
    candidate = tmp_path / 'native.etw'
    companion = Path(str(candidate) + '.f002')
    data = b'paired publisher test'
    with pytest.raises(ValueError, match='unexpected source'):
        facade.publish(tmp_path, candidate, data)
    assert not candidate.exists() and not companion.exists()
    monkeypatch.setattr(art, '_F002_SHA256', digest)
    page_table = b''.join(art._F002_ROW.pack(n, n, rows.index(raw), rows.index(raw) + len(raw) - 2,
                                             len(raw) - len(b'PRINTDW '), sha256(raw[8:]).digest())
                          for n, raw in enumerate(rows.splitlines(keepends=True), 1))
    with pytest.raises(ValueError, match='page table mismatch'):
        facade.publish(tmp_path, candidate, data)
    monkeypatch.setattr(art, '_F002_INDEX', sha256(page_table).hexdigest())
    for target, other in ((candidate, companion), (companion, candidate)):
        target.write_bytes(b'previous')
        with pytest.raises(FileExistsError):
            facade.publish(tmp_path, candidate, data)
        assert target.read_bytes() == b'previous' and not other.exists()
        target.unlink()
    facade.publish(tmp_path, candidate, data)
    assert candidate.read_bytes() == data
    assert companion.read_bytes().startswith(b'F002AA01' + sha256(data).digest() + page_table)
