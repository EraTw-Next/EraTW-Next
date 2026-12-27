"""Helpers for isolated public ERB fixtures and real game declarations."""
from dataclasses import replace
from hashlib import sha256
import json
from pathlib import Path
import subprocess

from tools.n01 import batch
from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import PUBLIC, full_layout, runtime_tables, system_source
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory


def original_scripts(root, scripts):
    """Read real declarations and the requested ERBs, without opening the sender or D6."""
    raw = {p.relative_to(root).as_posix(): p.read_bytes() for p in batch.game_inputs(root)
           if p.suffix.lower() != '.erb' or p.relative_to(root).as_posix() in scripts}
    manifest = {p: batch.Source(p, sha256(b).hexdigest(), 'utf-8-sig' if b.startswith(batch.BOM_UTF8) else 'utf-8')
                for p, b in raw.items()}
    profile = replace(batch.Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    sy, package = batch.scan_game_symbols(manifest.values(), lambda s: raw[s.path], profile)
    return raw, manifest, sy, package


def bind_public(files, raw, manifest, symbols, package, order):
    """Link a selected set of physical system procedures in engine order."""
    linked = batch.bind(files, package=package, sources=raw, writer_symbols=symbols, engine_order=order)
    rows = [(manifest[p], u, None) for p, group in linked.items() for u in group]
    return _public_rows(tuple(manifest.values()), rows, symbols)


def original_public(root, entries, caller):
    """Bind one test caller to selected declarations in the unedited game sources."""
    raw, manifest, symbols, package = original_scripts(root, entries)
    title = 'ERB/TestEntry.ERB'
    raw[title] = caller
    manifest[title] = batch.Source(title, sha256(caller).hexdigest(), 'utf-8')
    files = {}
    for path, names in (entries | {title: ('system_title',)}).items():
        units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
        include = names if callable(names) else names.__contains__
        files[path] = tuple(u for u in units if include(u.name))
        if not callable(names):
            assert sorted(u.name for u in files[path]) == sorted(names)
    order = (title, *batch.engine_order(root, set(entries), sorted_mode=False))
    return bind_public(files, raw, manifest, symbols, package, order)


def _public_rows(manifest, rows, symbols):
    assert rows and all(system_source(s.path) and not u.issues and not u.author for s, u, _ in rows)
    scopes = {(s.path, u.header.line): ('public', PUBLIC) for s, u, _ in rows}
    return FullInventory(manifest, rows, [], {}, {}, {}, {}, {}, True, symbols=symbols,
                         scopes=scopes, public_actor_nos=dict.fromkeys(scopes, PUBLIC))


def public_inventory(root, raw, *, tables=None, libraries=None):
    (root / 'ERB').mkdir(parents=True)
    (root / 'CSV').mkdir()
    (root / 'ERB/Dispatch.ERB').write_bytes(raw)
    for name, data in (libraries or {}).items():
        (root / 'ERB' / name).write_bytes(data)
    if tables is None:
        tables = {'VariableSize.csv': b'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\n'}
    for name, data in tables.items():
        (root / 'CSV' / name).write_bytes(data)
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    build = Session().build(root, profile, native=True)
    rows = [(s, u, None) for s in build.manifest if s.kind == 'erb' for u in build.files[s.path]]
    return _public_rows(build.manifest, rows, build.symbols)


def linked_public_package(root, raw, *, tables=None, libraries=None):
    inv = public_inventory(root, raw, tables=tables, libraries=libraries)
    return public_package(inv)


def public_package(inv):
    data, counts, grants = full_layout(inv, {'op': {}})
    assert counts['titleBound'] and counts['compiledUnits'] == len(inv.units) and not inv.blocked, inv.blocked
    identity = verify_package(data, native=True, tables=runtime_tables(inv))
    return data, identity, grants


def run_frame_packages(tmp_path, packages):
    paths, bindings = [], []
    for i, (data, identity, grants) in enumerate(packages):
        bindings.append({g.name: g for g in grants})
        path = tmp_path / f'frames-{i}.etw'
        path.write_bytes(data)
        paths.extend((identity['hostAbiAndTablesSha256'], str(path)))
    base = Path(__file__).resolve().parents[1]
    sdk = base / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                          str(base / 'tests/kojo-core-tests'), '--', '--frame-output', *paths],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr
    outcomes = [json.loads(line) for line in run.stdout.splitlines() if line.startswith('{')]
    assert len(outcomes) == len(bindings)
    return bindings, outcomes
