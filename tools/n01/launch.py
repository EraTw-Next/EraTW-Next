"""Local R2 launch boundary. The host validates and executes IR; this module never does.

Only trusted local data and a private, cooperative save store are supported. Digests
catch foreign/mixed files, not a malicious owner rewriting both files and receipts.
"""
from __future__ import annotations

from contextlib import contextmanager, nullcontext
from dataclasses import dataclass, field
from datetime import datetime, timezone
import errno
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import tempfile

from tools.authoring.document import AuthoringError
from tools.authoring.file_lock import document_lock
from tools.compose_gemuera import PIN


# E formats the Native menu's slots 0..1000 with a minimum width of two.
SLOT = re.compile(r'(?:sav/)?(?:global|save(?:[1-9]?[0-9]{2}|1000))\.sav')
DIGEST = re.compile('[0-9a-f]{64}')
# CPython workspace names from this and previous launches. Only explicit recovery
# inspects these directories; ordinary continuation reads the current pointer.
WORKSPACE = re.compile('session-[a-z0-9_]{8}')


def clean_environment() -> dict[str, str]:
    return {k: v for k, v in os.environ.items() if not k.upper().startswith('ERATW_N01_')}


def _local(path: Path) -> Path:
    path = path.absolute()
    if path.drive.startswith('\\\\') or '..' in path.parts:
        raise ValueError('Expected a local path without parent traversal')
    for item in (*reversed(path.parents), path):
        try:
            info = item.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError('Linked N01 paths are not supported')
    return path.resolve()


def sound_directory(parent: Path) -> Path | None:
    """Only a selected content/game tree's explicit sound directory grants audio access."""
    candidate = parent / 'sound'
    if not os.path.lexists(candidate):
        return None
    sound = _local(candidate)
    if not sound.is_dir() or sound.name.casefold() != 'sound':
        raise ValueError('Invalid native sound directory')
    return sound


def _read(path: Path, *, limit: int | None = None) -> bytes:
    info = _local(path).stat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
        raise ValueError('Expected an unlinked regular file')
    if limit is None:
        return path.read_bytes()
    if not 0 < info.st_size <= limit:
        raise ValueError('Invalid N01 pair file size')
    with path.open('rb') as stream:
        data = stream.read(info.st_size)
        if len(data) != info.st_size or stream.read(1):
            raise ValueError('N01 pair file changed')
        return data


def _object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError('Duplicate JSON field')
    return result


def _decode(data: bytes) -> dict:
    value = json.loads(data.decode('utf-8'), object_pairs_hook=_object)
    if not isinstance(value, dict):
        raise ValueError('Expected a JSON object')
    return value


def _hash(data: bytes) -> str:
    return sha256(data).hexdigest()


def _check_pack(raw: bytes) -> list[dict]:
    # Reject wrong envelopes before building. Only the native loader may admit operations.
    package = _decode(raw)
    units = package.get('units')
    sources = package.get('sources')
    if (package.get('format') != 'n01-native-1' or package.get('compiler') != 'n01.77'
            or type(package.get('ir')) is not int or package['ir'] != 66 or not isinstance(package.get('shared'), list)
            or not all(isinstance(d, dict) and type(d.get('chara')) is bool for d in package['shared'])
            or not isinstance(sources, list) or not sources or not isinstance(units, list)
            or not all(isinstance(u, dict) and isinstance(u.get('name'), str) for u in units)
            or sum(u['name'].upper() == 'SYSTEM_TITLE' for u in units) != 1):
        raise ValueError('Expected n01-native-1 / n01.77 / IR 66 with one SYSTEM_TITLE')
    return sources


def _check_tables(sources: list[dict], files: dict[str, bytes]) -> None:
    # Manifest paths are identifiers, never input paths. Compare the exact bytes that
    # will be staged, including BOM and line endings, before allocating a partition.
    tables = {name.casefold(): raw for name, raw in files.items()}
    seen = set()
    for source in sources:
        if not isinstance(source, dict) or not isinstance(source.get('path'), str):
            raise ValueError('Invalid N01 source entry')
        path = source['path']
        if not path.lower().endswith('.csv'):
            continue
        parts = path.split('/')
        if (len(parts) > 1 and parts[0].casefold() in ('resources', 'erb')
                and all(piece and piece not in ('.', '..') and piece.isprintable()
                        and not piece.endswith((' ', '.')) and '\\' not in piece and ':' not in piece
                        for piece in parts)):
            # Provenance for original artwork, never a runtime CSV table.
            # Its source bytes are not copied or opened by the native launcher.
            continue
        name = parts[-1]
        key = '/'.join(parts[1:]).casefold()
        if (not (len(parts) == 2 or len(parts) == 3 and parts[1].casefold() == 'chara')
                or parts[0].casefold() != 'csv'
                or not name.isprintable() or '\\' in name or ':' in name
                or key in seen or key not in tables or source.get('digest') != _hash(tables[key])):
            raise ValueError('Missing, ambiguous or incompatible N01 CSV dependency')
        seen.add(key)


def _csv(root: Path, *, binary=False) -> dict[str, bytes]:
    # Only the CSV tree. No scripts, saves or external dependencies.
    entries = list(root.iterdir())
    if len(entries) != 1 or entries[0].name.upper() != 'CSV' or not _local(entries[0]).is_dir():
        raise ValueError('N01 --game must contain only the CSV directory')
    return _tables(entries[0], binary=binary)


def _tables(directory: Path, *, binary=False) -> dict[str, bytes]:
    files = {}
    def add(item: Path, prefix: str = '') -> None:
        relative = prefix + item.name
        key = relative.casefold()
        if binary and not prefix and item.suffix.lower() == '.als' and item.name.isascii():
            # Only the binary verifier ships the compiler's table registry.
            from .symbols import TABLES
            allowed = item.stem.upper() in TABLES
        else:
            allowed = item.suffix.lower() == '.csv'
        if not allowed or ':' in key or '\\' in key or key in files:
            raise ValueError('Expected unique CSV files only')
        files[key] = (relative, _read(item))
    seen_chara = False
    for item in sorted(_local(directory).iterdir()):
        if item.name.casefold() == 'chara':
            if seen_chara or not _local(item).is_dir():
                raise ValueError('Expected one ordinary CSV/Chara directory')
            seen_chara = True
            for character in sorted(item.iterdir()):
                add(character, 'Chara/')
        else:
            add(item)
    if 'gamebase.csv' not in files:
        raise ValueError('N01 requires CSV/GAMEBASE.CSV')
    if any(k.endswith('.als') and k[:-4] + '.csv' not in files for k in files):
        raise ValueError('Missing CSV table for N01 alias')
    return dict(files.values())


@contextmanager
def exclusive(path: Path, *, read_only_ok: bool = False):
    try:
        with document_lock(_local(path), read_only_ok=read_only_ok):
            yield
    except AuthoringError as error:
        raise ValueError('Native launch is busy or lock path is invalid') from error


def _slots(root: Path, *, allowed_dirs: tuple[str, ...] | None = None) -> dict[str, bytes]:
    result = {}
    for folder in (root, root / 'sav'):
        if _local(folder).is_dir():
            for path in folder.iterdir():
                name = path.relative_to(root).as_posix()
                if SLOT.fullmatch(name):
                    result[name] = _read(path)
                elif name in ('global.sav.lock', 'sav/global.sav.lock') and (
                        allowed_dirs is None or 'CSV' in allowed_dirs):
                    # E leaves an empty desktop lock beside the global save.
                    # It belongs only to the workspace, never to a generation.
                    info = _local(path).stat()
                    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size:
                        raise ValueError('Invalid N01 global save lock')
                elif allowed_dirs and 'CSV' in allowed_dirs and name == 'setting.json':
                    # The host creates this beside CSV on startup. It is never a save.
                    info = _local(path).stat()
                    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
                        raise ValueError('Invalid N01 host settings file')
                elif allowed_dirs is not None:
                    if name not in allowed_dirs or not _local(path).is_dir():
                        raise ValueError('Unexpected file in N01 recovery source')
                elif path.suffix.lower() in {'.sav', '.erb', '.erh', '.story'}:
                    raise ValueError('Unexpected native output')
    if len({Path(k).name for k in result}) != len(result) or not all(result.values()):
        raise ValueError('Ambiguous or empty native save')
    return result


def _generation(identity: str, slots: dict[str, bytes]) -> str:
    hashes = {name: _hash(raw) for name, raw in slots.items()}
    return _hash(json.dumps([identity, hashes], sort_keys=True).encode())


def _restore(vault: Path) -> dict[str, bytes]:
    if not vault.exists():
        return {}
    if not (vault / 'current').is_file():
        raise ValueError('N01 save partition has no current generation')
    for item in vault.iterdir():
        if item.name != 'current' and not (DIGEST.fullmatch(item.name) and _local(item).is_dir()):
            raise ValueError('Unbound file in N01 save partition')
    return _generation_slots(vault, _read(vault / 'current').decode('ascii'))


def _generation_slots(vault: Path, generation: str) -> dict[str, bytes]:
    if not DIGEST.fullmatch(generation):
        raise ValueError('Invalid save generation')
    slots = _slots(vault / generation, allowed_dirs=('sav',))
    if not slots or _generation(vault.name, slots) != generation:
        raise ValueError('Foreign or damaged N01 save generation')
    return slots


def _write_slots(root: Path, slots: dict[str, bytes]) -> None:
    for name, raw in slots.items():
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open('xb') as output:
            output.write(raw)


def _identity(digest: str, files: dict[str, bytes]) -> str:
    return _hash(json.dumps([PIN, digest, {k: _hash(v) for k, v in files.items()}], sort_keys=True).encode())


_FIELDS = ('format', 'fileBytes', 'packageSha256', 'headerSha256', 'dirSha256',
           'hostAbiAndTablesSha256', 'sourceManifestSha256', 'contentRevision')


def _wire(identity: dict) -> str:
    return ';'.join(str(identity[k]) for k in _FIELDS)


def _receipt(text: str) -> dict:
    fields = text.split(';')
    if (len(fields) != len(_FIELDS) or fields[0] != 'ETWKJ001' or not fields[1].isdigit()
            or not all(DIGEST.fullmatch(x) for x in fields[2:]) or fields[2] != fields[-1]):
        raise ValueError('PACK_DIGEST invalid admission identity')
    result = dict(zip(_FIELDS, fields))
    result['fileBytes'] = int(fields[1])
    return result


def _native_tables(files):
    return tuple(('CSV/' + name, sha256(data).digest()) for name, data in files.items())


def verify_native(raw, files):
    from tools.n01.binary_verify import verify_package
    return verify_package(raw, tables=_native_tables(files), native=True)


def _check_native_profile(pack, files, identity):
    from tools.n01.binary_verify import PackageView, native_profile
    if pack is None or pack.suffix.lower() != '.etw':
        raise ValueError('PACK_CAPABILITY missing binary mount')
    with pack.open('rb') as stream:
        native_profile(PackageView(stream, identity), _native_tables(files))


def _version(pack: Path, store: Path) -> Path:
    # In a private cooperative store, file identity + change stamp is the lookup
    # key only. An admission itself always contains the eight verified fields.
    st = pack.stat()
    if not stat.S_ISREG(st.st_mode) or st.st_nlink != 1:
        raise ValueError(f'PACK_BOUNDS unsupported file {pack}')
    if not 128 <= st.st_size <= 171_000_000:
        raise ValueError(f'PACK_BOUNDS file={pack} bytes={st.st_size}')
    key = repr((str(pack), st.st_dev, st.st_ino, st.st_ctime_ns, st.st_mtime_ns, st.st_size))
    return _local(store / 'versions' / _hash(key.encode('utf-8')))


@contextmanager
def _stable_pack(pack: Path):
    if not pack.is_file():
        raise ValueError(f'PACK_MISSING file={pack}')
    if os.name == 'nt':
        # Deny both replacement and writing through other handles until child exit.
        import _winapi
        handle = _winapi.CreateFile(str(pack), 0x80000000, 1, 0, 3, 0x80, 0)
        try:
            yield
        finally:
            _winapi.CloseHandle(handle)
    else:
        with pack.open('rb'):
            yield


def _binary_selection(pack: Path, store: Path, files: dict[str, bytes]):
    version = _version(pack, store)
    cold = os.name == 'nt' and version.is_file()
    if cold:
        identity = _receipt(_read(version, limit=1024).decode('ascii'))
        _check_native_profile(pack, files, identity)
    else:
        try:
            identity = verify_native(_read(pack, limit=171_000_000), files)
        except ValueError as error:
            raise ValueError(f'{error} file={pack} phase=preflight') from error
    if identity['fileBytes'] != pack.stat().st_size:
        raise ValueError(f'PACK_BOUNDS file={pack} changed size')
    return identity, version, cold


def _check_snapshot(root: Path, digest: str, identity: str, *, kojo_pair: bool = False, pack=None) -> None:
    receipt = _local(root.parent / 'native.identity')
    if receipt.exists():
        if (root.parent / 'native.json').exists():
            raise ValueError('PACK_VERSION ambiguous snapshot')
        fields = _receipt(_read(receipt, limit=1024).decode('ascii'))
        files = _tables(root / 'CSV', binary=True)
        _check_native_profile(pack, files, fields)
        if (kojo_pair or fields['packageSha256'] != digest or any(_local(root / 'ERB').iterdir())
                or _identity(digest, files) != identity):
            raise ValueError('PACK_DIGEST changed ETWKJ001 snapshot')
        return
    path = root.parent / 'native.json'
    if kojo_pair:
        from tools.n01 import kojo_parts
        raw = _read(path, limit=kojo_parts.MANIFEST_LIMIT)
    else:
        raw = _read(path)
    if (_hash(raw) != digest or any(_local(root / 'ERB').iterdir())
            or _identity(digest, _tables(root / 'CSV')) != identity):
        raise ValueError('N01 snapshot changed')
    if kojo_pair:
        kojo_parts.verify_snapshot(path, raw, _read)


@dataclass
class _Lifetime:
    locked: bool = False
    retain: bool = False

    def protect(self) -> None:
        if not self.locked:
            raise ValueError('N01 session is outside its store lock')
        self.retain = True


@dataclass(frozen=True)
class Session:
    game: Path
    env: dict[str, str]
    vault: Path
    _lifetime: _Lifetime = field(default_factory=_Lifetime, repr=False, compare=False)
    _kojo_pair: bool = False
    _binary: tuple[Path, Path, str] | None = None

    def _verify_snapshot(self) -> None:
        if self._binary:
            pack, version, wire = self._binary
            if (self.env.get('ERATW_N01_PACK') != str(pack) or self.env.get('ERATW_N01_IDENTITY') != wire
                    or _version(pack, self.vault.parent) != version
                    or _read(self.game.parent / 'native.identity', limit=1024) != wire.encode('ascii')):
                raise ValueError(f'PACK_DIGEST changed session file={pack}')
        if self._kojo_pair and (self.env.get('ERATW_N01_KOJO_PAIR') != '2'
                                or self.env.get('ERATW_N01_LOCAL_LARGE_PACK') != '384'):
            raise ValueError('N01 pair mode changed')
        _check_snapshot(self.game, self.env['ERATW_N01_SHA256'], self.vault.name, kojo_pair=self._kojo_pair,
                        pack=self._binary[0] if self._binary else None)

    def run(self, command, *, cwd, env) -> int:
        """Run inside prepare's lock. Only a completed publication permits cleanup."""
        self._lifetime.protect()
        code = subprocess.call(command, cwd=cwd, env=env)
        if self._binary:
            pack, version, wire = self._binary
            if code:
                raise ValueError(f'ETWKJ001 host rejected file={pack} exit={code}; see first PACK diagnostic')
            admitted = self.game.parent / 'admitted.identity'
            if not admitted.is_file() or _read(admitted, limit=1024) != wire.encode('ascii'):
                raise ValueError(f'PACK_DIGEST missing native admission file={pack}')
            self._verify_snapshot()
            if not version.exists():
                version.parent.mkdir(mode=0o700, exist_ok=True)
                admitted.replace(version)
        if code == 0:
            self.publish()
        return code

    def verify(self) -> None:
        """Recheck the private snapshot, never reselect the original inputs after build."""
        if not self._binary and Path(self.env['ERATW_N01_PACK']) != self.game.parent / 'native.json':
            raise ValueError('N01 snapshot changed')
        self._verify_snapshot()
        if _slots(self.game) != _restore(self.vault):
            raise ValueError('N01 slots changed before launch')

    def publish(self) -> None:
        """Called only after clean process exit. Never overwrite native slot bytes."""
        self._lifetime.protect()
        self._publish()
        self._lifetime.retain = False

    def _publish(self) -> None:
        self._verify_snapshot()
        slots = _slots(self.game)
        if not slots:
            return
        generation = _generation(self.vault.name, slots)
        work = self.game.parent
        if not _local(self.vault).exists():
            # Under the store lock, expose both the first generation and its pointer
            # in one same-volume rename. A crash before it leaves only session debris.
            staged = work / 'vault'
            _first_generation(staged, generation, slots)
            staged.rename(self.vault)
            return
        _restore(self.vault)  # Never repair/adopt an unbound partition during publication.
        destination = self.vault / generation
        if not destination.exists():
            (work / 'new').mkdir()
            _write_slots(work / 'new', slots)
            (work / 'new').rename(destination)
        elif _generation_slots(self.vault, generation) != slots:
            raise ValueError('Existing save generation was modified')
        pointer = work / 'current'
        with pointer.open('x', encoding='ascii') as output:
            output.write(generation)
        pointer.replace(self.vault / 'current')


def _first_generation(root: Path, generation: str, slots: dict[str, bytes]) -> None:
    root.mkdir()
    _write_slots(root / generation, slots)
    (root / 'current').write_text(generation, encoding='ascii')


def _selection(game: Path, pack: Path, store: Path, *, kojo_pair_sha256: str | None = None):
    if (store.is_relative_to(game) or game.is_relative_to(store) or pack.is_relative_to(store)
            or pack.is_relative_to(game) or pack.suffix.lower() in {'.erb', '.erh', '.story', '.sav'}):
        raise ValueError('Separate game, native pack and N01 save paths required')
    if pack.suffix.lower() == '.etw':
        if kojo_pair_sha256 is not None:
            raise ValueError('PACK_VERSION invalid paired binary selection')
        files = _csv(game, binary=True)
        identity, version, cold = _binary_selection(pack, store, files)
        digest = identity['packageSha256']
        return store / _identity(digest, files), (_wire(identity), version, cold), digest, files
    if kojo_pair_sha256 is None:
        raw = _read(pack)
        sources = _check_pack(raw)
        digest = _hash(raw)
    else:
        from tools.n01 import kojo_parts
        manifest = _read(pack, limit=kojo_parts.MANIFEST_LIMIT)
        digest = _hash(manifest)
        if digest != kojo_pair_sha256:
            raise ValueError('Mismatched N01 pair receipt')
        tables, records, raw = kojo_parts.read_pair(pack, manifest, _read)
        del records
        sources = tables['sources']
        raw['native.json'] = manifest
    files = _csv(game)
    _check_tables(sources, files)
    return store / _identity(digest, files), raw, digest, files


@contextmanager
def _locked_store(store: Path, *, create: bool = False):
    if create:
        store.mkdir(mode=0o700, parents=True, exist_ok=True)
    # Recovery must not initialize a missing store or leave a lock in an unrelated directory.
    lock = _local(store / 'session.lock')
    if lock.exists():
        info = lock.stat()
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
            raise ValueError('Invalid N01 save store lock')
    elif not create or any(store.iterdir()):
        raise ValueError('Expected an empty or previously initialized N01 save store')
    with exclusive(lock, read_only_ok=not create):
        for item in store.iterdir():
            if item.name == 'session.lock' or item.name == 'versions' and _local(item).is_dir():
                continue
            if not (DIGEST.fullmatch(item.name) or WORKSPACE.fullmatch(item.name)) or not _local(item).is_dir():
                raise ValueError('Expected a dedicated N01 save store')
        yield


def _require_space(folder: Path, required: int) -> None:
    # A lower bound for the bytes about to be staged, not an estimate of future gameplay.
    free = shutil.disk_usage(folder).free
    if free < required:
        raise OSError(errno.ENOSPC, f'空间不足：本次副本至少需要 {required:,} 字节，当前可用 {free:,} 字节', str(folder))


@contextmanager
def prepare(game: Path, pack: Path, store: Path, *, kojo_pair_sha256: str | None = None,
            sound_root: Path | None = None, expected_sha256: str | None = None):
    pack = _local(pack)
    with _stable_pack(pack) if pack.suffix.lower() == '.etw' else nullcontext():
        with _prepare(game, pack, store, kojo_pair_sha256, sound_root, expected_sha256) as session:
            yield session


@contextmanager
def _prepare(game, pack, store, kojo_pair_sha256, sound_root, expected_sha256):
    """Freeze selection before build. Only a pinned private receipt opts into paired input."""
    game, pack, store = map(_local, (game, pack, store))
    if sound_root is not None:
        sound_root = _local(sound_root)
        if (sound_root.name.casefold() != 'sound' or not sound_root.is_dir()
                or sound_root.is_relative_to(store) or store.is_relative_to(sound_root)):
            raise ValueError('Invalid native sound directory')
    vault, raw, digest, files = _selection(game, pack, store, kojo_pair_sha256=kojo_pair_sha256)
    pair = kojo_pair_sha256 is not None
    if expected_sha256 is not None and digest != expected_sha256:
        raise ValueError(f'PACK_DIGEST file={pack} mismatched candidate')
    binary = pack.suffix.lower() == '.etw'
    if binary:
        wire, version, cold = raw
        packets = {'native.identity': wire.encode('ascii')}
    else:
        packets = raw if pair else {'native.json': raw}
    with _locked_store(store, create=True):
        slots = _restore(vault)
        _require_space(store, sum(map(len, packets.values())) + sum(map(len, files.values())) + sum(map(len, slots.values())))
        # No TemporaryDirectory finalizer may reclaim a failed or interrupted run.
        work = Path(tempfile.mkdtemp(dir=store, prefix='session-'))
        lifetime = _Lifetime(locked=True)
        try:
            root = work / 'game'
            (root / 'CSV').mkdir(parents=True)
            # FirstWindow and Program check directory existence before loader selection.
            # Never copy or link an ERB directory, even if the caller offers an empty one.
            (root / 'ERB').mkdir()
            for name, data in files.items():
                csv = root / 'CSV' / name
                csv.parent.mkdir(exist_ok=True)
                csv.write_bytes(data)
            _write_slots(root, slots)
            frozen = pack if binary else work / 'native.json'
            for name, payload in packets.items():
                (work / name).write_bytes(payload)
            del raw, packets, payload
            env = clean_environment()
            env.update(ERATW_N01_PACK=str(frozen), ERATW_N01_SHA256=digest)
            if binary:
                env.update(ERATW_N01_IDENTITY=wire, ERATW_N01_ADMISSION='cold' if cold else 'import',
                           ERATW_N01_VERSION=version.name)
            if sound_root is not None:
                env['ERATW_N01_SOUND_ROOT'] = str(sound_root)
            if pair:
                env.update(ERATW_N01_KOJO_PAIR='2', ERATW_N01_LOCAL_LARGE_PACK='384')
            for key in ('APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME', 'XDG_CONFIG_HOME', 'XDG_CACHE_HOME'):
                (work / key).mkdir()
                env[key] = str(work / key)
            yield Session(root, env, vault, lifetime, pair, (pack, version, wire) if binary else None)
        finally:
            lifetime.locked = False
            if not lifetime.retain:
                shutil.rmtree(work)


def _recovery_slots(vault: Path, digest: str, source_id: str, *, kojo_pair: bool = False, pack=None) -> dict[str, bytes]:
    # IDs are single native basenames, never caller-supplied paths or a moving 'current'.
    if not isinstance(source_id, str):
        raise ValueError('Invalid N01 recovery source')
    if DIGEST.fullmatch(source_id):
        return _generation_slots(vault, source_id)
    if not WORKSPACE.fullmatch(source_id):
        raise ValueError('Invalid N01 recovery source')
    root = vault.parent / source_id / 'game'
    _check_snapshot(root, digest, vault.name, kojo_pair=kojo_pair, pack=pack)
    slots = _slots(root, allowed_dirs=('CSV', 'ERB', 'sav'))
    if not slots:
        raise ValueError('No native slots to recover')
    return slots


def recovery_sources(game: Path, pack: Path, store: Path, *, kojo_pair_sha256: str | None = None) -> list[dict]:
    """List verifiable candidates, not a claim that an interrupted save is playable."""
    game, pack, store = map(_local, (game, pack, store))
    vault, _, digest, _ = _selection(game, pack, store, kojo_pair_sha256=kojo_pair_sha256)
    result = []
    with _locked_store(store):
        ids = [p.name for p in store.iterdir() if WORKSPACE.fullmatch(p.name)]
        current = None
        if vault.is_dir():
            ids.extend(p.name for p in vault.iterdir() if DIGEST.fullmatch(p.name))
            try:
                current = _read(vault / 'current').decode('ascii')
            except (OSError, ValueError):
                pass  # A missing or damaged pointer cannot invalidate independent generations.
        for source_id in sorted(ids):
            session = bool(WORKSPACE.fullmatch(source_id))
            root = store / source_id / 'game' if session else vault / source_id
            try:
                slots = _recovery_slots(vault, digest, source_id, kojo_pair=kojo_pair_sha256 is not None, pack=pack)
                modified = max(_local(root / name).stat().st_mtime for name in slots)
            except (OSError, ValueError):
                continue  # Foreign snapshots and partial writes are not selectable.
            result.append(dict(id=source_id, kind='session' if session else 'generation',
                               current=not session and source_id == current, slots=sorted(slots),
                               modified_utc=datetime.fromtimestamp(modified, timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'),
                               size_bytes=sum(map(len, slots.values()))))
    return sorted(result, key=lambda item: item['modified_utc'], reverse=True)


def recover_to(game: Path, pack: Path, store: Path, source_id: str, destination: Path,
               *, kojo_pair_sha256: str | None = None) -> None:
    """Revalidate one explicit choice under lock; export only its slots to a fresh store."""
    game, pack, store, destination = map(_local, (game, pack, store, destination))
    if destination.exists() or any(destination.is_relative_to(p) for p in (game, pack, store)):
        raise ValueError('Expected a new, separate N01 recovery destination')
    vault, _, digest, _ = _selection(game, pack, store, kojo_pair_sha256=kojo_pair_sha256)
    with _locked_store(store):
        slots = _recovery_slots(vault, digest, source_id, kojo_pair=kojo_pair_sha256 is not None, pack=pack)
        destination.parent.mkdir(parents=True, exist_ok=True)
        _require_space(destination.parent, sum(map(len, slots.values())) + 64)
        with tempfile.TemporaryDirectory(dir=destination.parent) as tmp:
            staged = Path(tmp) / vault.name
            _first_generation(staged, _generation(vault.name, slots), slots)
            if _restore(staged) != slots:
                raise ValueError('N01 recovery verification failed')
            # mkdir, not rename-over-directory: even an existing empty target must win.
            destination.mkdir(mode=0o700)
            with exclusive(destination / 'session.lock'):
                staged.rename(destination / vault.name)
