"""Private ordered N01 pair. Partition complete records only AFTER whole-program _pack.

The receipt pins native.json; that manifest pins both files. The independent index
binds the common tables and every unit (including its global targets) in order.
"""
from __future__ import annotations

from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import re
from typing import NamedTuple


PART_LIMIT = 384 * 1024 * 1024
UNIT_LIMIT = 100_000
TOTAL_LIMIT = 2 * PART_LIMIT
TOTAL_UNITS = 2 * UNIT_LIMIT
MANIFEST_LIMIT = 16 * 1024 * 1024
NAMES = ('native.0.json', 'native.1.json')
PAIR = 'n01-kojo-pair-1'
PART = 'n01-kojo-part-1'
_UNIT = {'source', 'name', 'header', 'params', 'private', 'method', 'returns', 'origins',
         'placeholders', 'localSize', 'localsSize', 'ops'}


class Record(NamedTuple):
    source: int
    offset: int
    name: str
    raw: bytes


def _wire(obj):
    return json.dumps(obj, ensure_ascii=False, allow_nan=False, separators=(',', ':')).encode('utf-8')


def _require(ok):
    if not ok:
        raise ValueError('Invalid ordered kojo pair')


def _number(value, low, high):
    return type(value) is int and low <= value <= high


def _hex(value):
    return isinstance(value, str) and re.fullmatch('[0-9a-f]{64}', value)


def _object(pairs):
    # Discard each expanded unit as soon as it closes. In particular, don't keep
    # a second tree of every operand beside the compiler's bound Build.
    obj = dict(pairs)
    _require(len(obj) == len(pairs))
    if len(obj) == len(_UNIT) and obj.keys() == _UNIT:
        header = obj['header']
        _require(isinstance(header, list) and len(header) == 3 and _number(header[1], 0, 2**31 - 1)
                 and isinstance(obj['name'], str) and obj['name'] and isinstance(obj['ops'], list))
        return Record(obj['source'], header[1], obj['name'], _wire(obj))
    return obj


def _decode(raw):
    obj = json.loads(raw.decode('utf-8'), object_pairs_hook=_object)
    _require(isinstance(obj, dict))
    return obj


def _index(tables, records):
    _require(isinstance(tables, dict) and tables.keys() == {'format', 'compiler', 'ir', 'sources', 'shared', 'engineOrder'}
             and tables['format'] == 'n01-native-1' and tables['compiler'] == 'n01.77'
             and _number(tables['ir'], 66, 66) and isinstance(tables['shared'], list)
             and len(tables['shared']) <= 100_000
             and all(isinstance(d, dict) and type(d.get('chara')) is bool for d in tables['shared']))
    sources, order = tables['sources'], tables['engineOrder']
    _require(isinstance(sources, list) and 1 <= len(sources) <= 100_000)
    scripts = set()
    for i, src in enumerate(sources):
        _require(isinstance(src, dict) and src.keys() == {'path', 'encoding', 'digest'}
                 and isinstance(src['path'], str) and src['encoding'] in ('utf-8', 'utf-8-sig') and _hex(src['digest']))
        if src['path'].lower().endswith(('.erb', '.story')):
            scripts.add(i)
    _require(isinstance(order, dict) and order.keys() == {'sorted', 'files'} and type(order['sorted']) is bool
             and isinstance(order['files'], list) and len(order['files']) == len(scripts)
             and all(type(i) is int for i in order['files']) and set(order['files']) == scripts)
    _require(isinstance(records, list) and 2 <= len(records) <= TOTAL_UNITS)
    digest = sha256(_wire(tables))
    previous = (-1, -1)
    titles = 0
    for unit in records:
        _require(isinstance(unit, Record) and type(unit.source) is int and unit.source in scripts
                 and previous < (unit.source, unit.offset))
        previous = unit.source, unit.offset
        titles += unit.name.upper() == 'SYSTEM_TITLE'
        digest.update(unit.raw)
    _require(titles == 1)
    return digest.hexdigest()


def _packet(header, records, tail=None):
    # The only raw values here are encoded complete Record objects, never spans
    # cut out of a byte stream. Keep the canonical _pack field order on restore.
    output = BytesIO()
    output.write(_wire(header)[:-1] + b',"units":[')
    for i, unit in enumerate(records):
        if i:
            output.write(b',')
        output.write(unit.raw)
    output.write(b']}' if tail is None else b'],' + _wire(tail)[1:])
    return output.getvalue()


def _header(part, first, index):
    return dict(format=PART, part=part, first=first, index_sha256=index)


def split(linked: bytes) -> tuple[bytes, dict[str, bytes]]:
    """Return manifest and fixed-name payloads, or fail before publishing either."""
    _require(0 < len(linked) <= TOTAL_LIMIT)
    tables = _decode(linked)
    records = tables.pop('units', None)
    index = _index(tables, records)
    # An entire source stays together. Choose the most balanced feasible cut,
    # accounting for both envelopes and the variable-width global start index.
    total = sum(len(u.raw) + 1 for u in records)
    overhead = len(_packet(_header(0, 0, index), [])) - 1
    best = None
    prefix = 0
    for i in range(1, len(records)):
        prefix += len(records[i-1].raw) + 1
        if (records[i-1].source == records[i].source or i > UNIT_LIMIT or len(records) - i > UNIT_LIMIT):
            continue
        largest = overhead + max(prefix, total - prefix + len(str(i)) - 1)
        if largest <= PART_LIMIT and (best is None or largest < best[0]):
            best = largest, i
    if best is None:
        raise ValueError('No legal source boundary for ordered kojo pair')
    cut = best[1]
    files, parts = {}, []
    for i, (first, group) in enumerate(((0, records[:cut]), (cut, records[cut:]))):
        raw = files[NAMES[i]] = _packet(_header(i, first, index), group)
        _require(0 < len(raw) <= PART_LIMIT and 1 <= len(group) <= UNIT_LIMIT)
        parts.append(dict(file=NAMES[i], first=first, count=len(group), size=len(raw), sha256=sha256(raw).hexdigest()))
    manifest = _wire(dict(format=PAIR, tables=tables, count=len(records), index_sha256=index, parts=parts))
    _require(len(manifest) <= MANIFEST_LIMIT and len(manifest) + sum(map(len, files.values())) <= TOTAL_LIMIT)
    return manifest, files


def _manifest(path, raw):
    _require(path.name == 'native.json' and 0 < len(raw) <= MANIFEST_LIMIT)
    obj = _decode(raw)
    _require(obj.keys() == {'format', 'tables', 'count', 'index_sha256', 'parts'} and obj['format'] == PAIR
             and _hex(obj['index_sha256']) and _number(obj['count'], 2, TOTAL_UNITS)
             and isinstance(obj['parts'], list) and len(obj['parts']) == 2 and raw == _wire(obj))
    count, size = 0, len(raw)
    for name, part in zip(NAMES, obj['parts']):
        _require(isinstance(part, dict) and part.keys() == {'file', 'first', 'count', 'size', 'sha256'}
                 and part['file'] == name and _number(part['first'], count, count) and _hex(part['sha256'])
                 and _number(part['count'], 1, UNIT_LIMIT) and _number(part['size'], 1, PART_LIMIT))
        count += part['count']
        size += part['size']
    _require(count == obj['count'] and size <= TOTAL_LIMIT)
    return obj


def _payloads(path, manifest, read):
    for name, part in zip(NAMES, manifest['parts']):
        data = read(path.with_name(name), limit=part['size'])
        _require(len(data) == part['size'] and sha256(data).hexdigest() == part['sha256'])
        yield name, data


def verify_snapshot(path, raw, read):
    """Only after matching the already validated manifest digest, rehash both frozen files."""
    for _ in _payloads(path, _manifest(path, raw), read):
        pass


def read_pair(path: Path, raw: bytes, read) -> tuple[dict, list[Record], dict[str, bytes]]:
    """Validate and return common tables, global records and the exact files to freeze."""
    manifest = _manifest(path, raw)
    records, files = [], {}
    for i, (name, data) in enumerate(_payloads(path, manifest, read)):
        obj = _decode(data)
        group = obj.pop('units', None)
        _require(obj == _header(i, len(records), manifest['index_sha256'])
                 and type(obj['part']) is int and type(obj['first']) is int
                 and isinstance(group, list) and len(group) == manifest['parts'][i]['count']
                 and all(isinstance(u, Record) for u in group)
                 and (not records or records[-1].source != group[0].source)
                 and _packet(obj, group) == data)
        records.extend(group)
        files[name] = data
    _require(_index(manifest['tables'], records) == manifest['index_sha256'])
    return manifest['tables'], records, files


def restore(path: Path, raw: bytes, *, kojo_pair: bool) -> tuple[bytes, int]:
    """For _previous_edges after checking receipt.pack_sha256; size is the whole selection."""
    if not kojo_pair:
        _require(not raw.startswith(b'{"format":"n01-kojo-pair-1",'))
        return raw, len(raw)
    _require(kojo_pair is True)
    if raw.startswith(b'{"format":"n01-native-1",'):
        _require(len(raw) <= PART_LIMIT)
        return raw, len(raw)
    from .launch import _read
    tables, records, files = read_pair(path, raw, _read)
    size = len(raw) + sum(map(len, files.values()))
    del files
    tail = {key: tables.pop(key) for key in ('shared', 'engineOrder')}
    return _packet(tables, records, tail), size
