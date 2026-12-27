"""Compile one self-contained public ERB fixture through the ordered game linker."""
from dataclasses import replace

from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import PUBLIC, full_layout, runtime_tables, system_source
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory


def linked_public_package(root, raw, *, tables=None):
    (root / 'ERB').mkdir(parents=True)
    (root / 'CSV').mkdir()
    (root / 'ERB/Dispatch.ERB').write_bytes(raw)
    if tables is None:
        tables = {'VariableSize.csv': b'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\n'}
    for name, data in tables.items():
        (root / 'CSV' / name).write_bytes(data)
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    build = Session().build(root, profile, native=True)
    rows = [(s, u, None) for s in build.manifest if s.kind == 'erb' for u in build.files[s.path]]
    assert rows and all(system_source(s.path) and not u.issues and not u.author for s, u, _ in rows)
    scopes = {(s.path, u.header.line): ('public', PUBLIC) for s, u, _ in rows}
    inv = FullInventory(build.manifest, rows, [], {}, {}, {}, {}, {}, True, symbols=build.symbols,
                        scopes=scopes, public_actor_nos=dict.fromkeys(scopes, PUBLIC))
    data, counts, grants = full_layout(inv, {'op': {}})
    assert counts['titleBound'] and counts['compiledUnits'] == len(rows) and not inv.blocked, inv.blocked
    identity = verify_package(data, native=True, tables=runtime_tables(build))
    return data, identity, grants
