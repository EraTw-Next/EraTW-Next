"""Read-only kind 6 / mode 6 artwork. No ETWKJ001 layout or script execution.

Records are independent zlib streams in BADAPPLE frame order, then F002 page
order (both one-based). Pin the returned resource SHA-256 alongside the package
identity; never take the expected digest from the untrusted record stream.
"""
from __future__ import annotations

from dataclasses import dataclass
from hashlib import sha256
import io
import os
import stat
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo
from pathlib import Path
import re
import struct
import zlib

from .trace_sources import SOURCE_DEFAULT
from .publication import require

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


def _page_spans(source: bytes):
    # Same byte boundary as compiler.Span; blank/comment rows between prints aren't rendered.
    rows = []
    offset = 3 if source.startswith(b'\xef\xbb\xbf') else 0
    for number, physical in enumerate(source[offset:].splitlines(keepends=True), 1):
        start = offset
        offset += len(physical)
        line = physical.decode('utf-8').lstrip(' \t')
        row = re.fullmatch(r'(PRINTL|PRINTDL|PRINTDW|PRINTFORMDL)(?:[ \t]([^\r\n]*))?(\r?\n)?', line)
        if row:
            if not rows:
                first, begin = number, start
            last, stop = number, start + len(physical.rstrip(b'\r\n'))
            rows.append((row[2] or '') + (row[3] or ''))
            if row[1] != 'PRINTDW':
                continue
        elif not line.strip() or line.startswith(';'):
            continue
        if rows:
            yield first, last, begin, stop, ''.join(rows).encode('utf-8')
            rows.clear()
    if rows:
        yield first, last, begin, stop, ''.join(rows).encode('utf-8')


def _static_pages(source: bytes):
    return (raw for *_, raw in _page_spans(source))


# This companion does not change the ETWKJ001 wire. The independently pinned
# 60-byte rows bind both the executed source span and every page's literal bytes.
_F002_ROW = struct.Struct('<IIQQI32s')
_F002_INDEX = '02c3ad9ed87f1b7b75a14c6be1c57a509d55f2d5ff025e066c3273cc56d55fae'


# EDGE_VERIFY: W5 checks the installed pair after the successful W3 publisher invokes this hook.
def publish_f002(source_root: Path, package_path: Path, package_sha256: str) -> Path:
    source = (source_root / _F002).read_bytes()
    if sha256(source).hexdigest() != _F002_SHA256:
        raise ValueError('F002: unexpected source')
    if not re.fullmatch('[a-fA-F0-9]{64}', package_sha256):
        raise ValueError('F002: invalid package identity')
    pages = list(_page_spans(source))
    index = b''.join(_F002_ROW.pack(first, last, start, stop, len(raw), sha256(raw).digest())
                     for first, last, start, stop, raw in pages)
    if len(pages) != F002_PAGES or sha256(index).hexdigest() != _F002_INDEX:
        raise ValueError('F002: page table mismatch')
    target = package_path.with_name(package_path.name + '.f002')
    records = [_record(page[-1]) for page in pages]
    blob = b'F002AA01' + bytes.fromhex(package_sha256) + index + b''.join(
        struct.pack('<I', len(record)) + record for record in records)
    if package_path.stat().st_size + len(blob) > 171_000_000:
        raise ValueError('F002: combined package size exceeds 171000000 bytes')
    from tempfile import NamedTemporaryFile
    with NamedTemporaryFile(dir=target.parent, delete=False) as stage:
        temp = Path(stage.name)
    try:
        temp.write_bytes(blob)
        temp.replace(target)
    finally:
        temp.unlink(missing_ok=True)
    return target


def frame_names():
    return [f"bad_apple{i}.txt" for i in range(1, BADAPPLE_FRAMES + 1)]


def check_frame(data, name):
    # Same ASCII grid and optional final newline as BadAppleSource.ReadFrame.
    require(re.fullmatch(rb"(?:[ -~]{150}\r?\n){44}[ -~]{150}(?:\r?\n)?", data),
            f"invalid Bad Apple frame: {name}")


def frame_payload(source):
    """Produce identical ZIP bytes for read-only sizing and for the staged RC."""
    from . import launch
    if source is None or not os.path.lexists(source / "bad"):
        return b""
    folder = source / "bad"
    names = frame_names()
    require(stat.S_ISDIR(launch._local(folder).stat().st_mode) and {p.name for p in folder.iterdir()} == set(names),
            f"Bad Apple requires exactly {len(names)} numbered frames")
    buf = io.BytesIO()
    with ZipFile(buf, "w") as archive:
        for name in names:
            path = folder / name
            info = launch._local(path).stat()
            require(stat.S_ISREG(info.st_mode) and 0 < info.st_size <= 45 * 152, f"Bad Apple size: {name}")
            data = path.read_bytes()
            check_frame(data, name)
            entry = ZipInfo("bad/" + name)  # Fixed ZIP epoch, no local mtimes or absolute paths.
            entry.create_system = 3
            entry.external_attr = 0o100444 << 16
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=6)
    return buf.getvalue()


def validate_frames(path):
    with ZipFile(path) as archive:
        require(archive.namelist() == ["bad/" + n for n in frame_names()], "incomplete Bad Apple index")
        for item in archive.infolist():
            require(item.compress_type == ZIP_DEFLATED and 0 < item.file_size <= 45 * 152
                    and not stat.S_ISLNK(item.external_attr >> 16), "invalid Bad Apple record")
            check_frame(archive.read(item), item.filename)


def validate_f002(path, pin):
    """Match F002Archive's pinned table and verify each bounded zlib stream."""
    with path.open("rb") as stream:
        require(stream.read(8) == b"F002AA01" and stream.read(32).hex() == pin, "F002 package mismatch")
        table = stream.read(F002_PAGES * _F002_ROW.size)
        require(sha256(table).hexdigest() == _F002_INDEX, "F002 index mismatch")
        for i, row in enumerate(_F002_ROW.iter_unpack(table), 1):
            length = stream.read(4)
            n = int.from_bytes(length, "little")
            require(len(length) == 4 and 0 < n <= _MAX_PAGE + 64, f"F002 page boundary {i}")
            record = stream.read(n)
            reader = zlib.decompressobj()
            try:
                raw = reader.decompress(record, _MAX_PAGE + 1)
                raw.decode("utf-8")
            except (zlib.error, UnicodeError) as exc:
                raise ValueError(f"F002 corrupt page {i}") from exc
            require(len(record) == n and reader.eof and not reader.unused_data and len(raw) == row[4]
                    and sha256(raw).digest() == row[5], f"F002 corrupt page {i}")
        require(not stream.read(1), "F002 trailing bytes")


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
