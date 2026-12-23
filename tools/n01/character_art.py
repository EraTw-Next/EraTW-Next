"""Read-only kind 6 / mode 6 artwork. No ETWKJ001 layout or script execution.

Records are independent zlib streams in BADAPPLE frame order, then F002 page
order (both one-based). Pin the returned resource SHA-256 alongside the package
identity; never take the expected digest from the untrusted record stream.
"""
from __future__ import annotations

from dataclasses import dataclass
from hashlib import sha256
import os
from pathlib import Path
import re
import zlib

from .trace_sources import SOURCE_DEFAULT

BADAPPLE_FRAMES = 6572
F002_PAGES = 174
_F002 = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb'
_F002_SHA256 = '468ccdd062de132c80746b8cbc42b881f8204e090ee562dad82c32160379eb85'
_MAX_PAGE = 16 * 1024  # Pinned frames: 6838 bytes; largest static page < 10 KiB.


def _index(key: str, frame: int) -> int:
    if type(frame) is int and frame >= 1:
        if key == 'BADAPPLE' and frame <= BADAPPLE_FRAMES:
            return frame - 1
        if key == 'F002' and frame <= F002_PAGES:
            return BADAPPLE_FRAMES + frame - 1
    raise ValueError('unknown character art key or frame')


def _static_pages(source: bytes):
    # Match the compiler's literal row groups, not CASE/GOTO or selector logic.
    # Only the first separator belongs to the command; keep even empty rows.
    rows = []
    for line in source.decode('utf-8-sig').splitlines(keepends=True):
        line = line.lstrip(' \t')
        row = re.fullmatch(r'(PRINTL|PRINTDL|PRINTDW|PRINTFORMDL)(?:[ \t]([^\r\n]*))?(\r?\n)?', line)
        if row:
            rows.append((row[2] or '') + (row[3] or ''))
            if row[1] != 'PRINTDW':
                continue
        elif not line.strip() or line.startswith(';'):
            continue
        if rows:
            yield ''.join(rows).encode('utf-8')
            rows.clear()
    if rows:
        yield ''.join(rows).encode('utf-8')


def _record(raw: bytes) -> bytes:
    if not 0 < len(raw) <= _MAX_PAGE:
        raise ValueError('invalid character art page size')
    raw.decode('utf-8')
    return zlib.compress(raw)


def _identity(records: tuple[bytes, ...], package_sha256: str) -> str:
    if type(records) is not tuple or len(records) != BADAPPLE_FRAMES + F002_PAGES:
        raise ValueError('incomplete character art index')
    if not re.fullmatch('[0-9a-fA-F]{64}', package_sha256):
        raise ValueError('invalid package SHA-256')
    # Fixed key ranges and length prefixes bind each stream to exactly one slot.
    digest = sha256(b'BADAPPLE\0F002\0' + bytes.fromhex(package_sha256))
    for record in records:
        if type(record) is not bytes or not 0 < len(record) <= _MAX_PAGE + 64:
            raise ValueError('invalid stored character art record')
        digest.update(len(record).to_bytes(4, 'little'))
        digest.update(record)
    return digest.hexdigest()


def _source_paths(root: Path) -> tuple[Path, Path, tuple[str, ...]]:
    expected = Path(os.environ.get('PA_SOURCE', SOURCE_DEFAULT)).resolve(strict=True)
    if root.resolve(strict=True) != expected:
        raise ValueError('ROOT must match PA_SOURCE')
    folder = expected / 'bad'
    source = expected / _F002
    if folder.resolve(strict=True) != folder or source.resolve(strict=True) != source or not source.is_file():
        raise ValueError('redirected character art source')
    names = tuple(f'bad_apple{i}.txt' for i in range(1, BADAPPLE_FRAMES + 1))
    if {entry.name for entry in folder.iterdir()} != set(names):
        raise ValueError('expected exactly bad_apple1.txt through bad_apple6572.txt')
    return folder, source, names


def pack_character_art(root: Path, package_sha256: str) -> tuple[tuple[bytes, ...], str]:
    """Return canonical records and their package-bound digest, without writing files."""
    folder, source, names = _source_paths(root)
    raw = source.read_bytes()
    if sha256(raw).hexdigest() != _F002_SHA256:
        raise ValueError('unexpected F002 source identity')
    pages = tuple(_record(page) for page in _static_pages(raw))
    if len(pages) != F002_PAGES:
        raise ValueError('invalid F002 page count')
    frames = []
    for name in names:
        path = folder / name
        if path.is_symlink() or not path.is_file():
            raise ValueError('invalid BADAPPLE frame source')
        frames.append(_record(path.read_bytes()))
    records = tuple(frames) + pages
    return records, _identity(records, package_sha256)


@dataclass(frozen=True, slots=True)
class CharacterArt:
    """Verify immutable stored bytes once. Inflate only the requested page."""
    records: tuple[bytes, ...]
    package_sha256: str
    resource_sha256: str

    def __post_init__(self):
        if _identity(self.records, self.package_sha256) != self.resource_sha256:
            raise ValueError('character art identity mismatch')

    def read(self, key: str, frame: int) -> str:
        record = self.records[_index(key, frame)]
        stream = zlib.decompressobj()
        try:
            raw = stream.decompress(record, _MAX_PAGE + 1)
        except zlib.error as exc:
            raise ValueError('corrupt character art record') from exc
        if not stream.eof or stream.unused_data or not 0 < len(raw) <= _MAX_PAGE:
            raise ValueError('invalid character art stream boundary')
        return raw.decode('utf-8')
