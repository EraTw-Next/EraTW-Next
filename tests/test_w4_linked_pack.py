"""Small ordered game inputs, independent of the frozen 4.981 acceptance run."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path

import pytest

from tools.n01 import character_art as art, w4_abcd_facade as facade, w4_d_pack as daily
from tools.n01 import kojo_relink as relink, w4c_sender_closure as sender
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


def test_dynamic_author_call_requires_its_source_receipt(tmp_path, monkeypatch):
    # A separate test source has no frozen Tier arms. Bind it normally before
    # registering the two miniature W4 fixture receipts for this layout only.
    source = (BASE / 'Demo.ERB').as_posix()
    target = (BASE / PERSONAL / '049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB').as_posix()
    owner = _source(tmp_path, source, b'\n'*16 +
        b'@KOJO_MESSAGE_SEND(ARGS,ARG:1,ARG:2,ARG:3,ARG:4,ARGS:1,ARGS:2,ARG:5,ARG:6,ARG:7)\n' +
        b'\n'*88 + b'TRYCALLFORM M_KOJO_SPEVENT_K49_{ARG:1}(ARG:3,ARG:4)\nRETURN\n')
    event = b'\n'*379 + b'@M_KOJO_SPEVENT_K49_1(ARG,ARG:1)\nPRINTFORM {ARG} {ARG:1}\nRETURN ARG:1\n'
    digest = _source(tmp_path, target, event + b'@M_KOJO_K49\nRETURN 1\n')
    _source(tmp_path, 'ERB/Title.ERB', b'@SYSTEM_TITLE\nCALL KOJO_MESSAGE_SEND("SP_EVENT",1,1,-17,219,"x","y",1,2,3)\nRETURN\n')
    _source(tmp_path, 'CSV/VariableSize.csv', b'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\n')
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    build = Session().build(tmp_path, profile, native=True)
    assert not any(u.issues for units in build.files.values() for u in units)
    for module in (relink, daily):
        monkeypatch.setattr(module, 'SENDER', source)
        monkeypatch.setattr(module, 'SENDER_SHA', owner)
    for field in ('_ROWS', '_SOURCES'):
        monkeypatch.setattr(daily, field, sha256(b'').hexdigest())
    row = dict(entry='M_KOJO_SPEVENT_K49_1', source_path=target, source_sha256=digest,
               source_byte_start=379, source_byte_end=len(event), first_line=380, last_line=382,
               actor=49, author='天空录觉', function_id='F007.012', coverage_kind='ORIGINAL_AUTHOR')
    links = Relinks()
    links.rows[target, 380] = row, 'event'
    key = 'kojo', 49, '天空录觉', 'event', row['entry'], ''
    links.senders[key] = 106, (target, 380)
    inv = facade.prepare_inventory(tmp_path, build, profile, [], {}, [], {'diagnostics': []}, links)
    assert inv.w4_sender_sites == {(source, 106, key): (target, 380)}
    rejected = replace(inv, blocked=[], w4_sender_sites={})
    assert not full_layout(rejected, {'op': {}})[1]['titleBound']
    assert any('foreign procedure form' in reason for _, _, reason in rejected.blocked)
    data, counts, grants = full_layout(inv, {'op': {}})
    assert counts['titleBound'] and counts['w4FrameShims'] == 1 and not inv.blocked, inv.blocked
    assert counts['pendingRouteKeys'] == counts['compiledRefExtraBlocks'] == 0
    assert {g.name for g in grants} == {'TOSTR', 'TOUPPER'}
    verify_package(data, native=True, tables=runtime_tables(build))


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
