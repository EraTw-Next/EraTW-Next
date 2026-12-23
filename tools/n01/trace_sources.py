"""Trace Phase A source intervals against the frozen D0-D6 ledgers and rev23 package.

The scanner is deliberately evidence-conservative. Candidate names and byte overlap
produce leads; only exact packaged provenance or directly inspectable identity is
reported as PACKED. Everything else remains OPEN for a human decision.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
from io import StringIO
import os
import re
import sys
import zlib
from collections import Counter, defaultdict
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

INPUT_DEFAULT = Path('D:/AI_studio/ERATW-NEXT-inputs/phase-a')
SOURCE_DEFAULT = Path(__file__).resolve().parents[2] / 'eraTW4.981-261127-SHISHASOSEI-ref'
OUT_DEFAULT = Path('D:/AI_studio/ERATW-NEXT-work/phase-a/W1')
BASELINE_DEFAULT = Path(__file__).resolve().parents[2] / '.local/kojo-4981-delta/bulk/rev23'

TABLES = {
    '02-routing-354.csv': (354, '6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8'),
    '04-files-180.csv': (180, '6a954d4b597752233bafd3f7e8f7ed5dd5460151faf2d50ef8066ad82dc21356'),
    '04-functions-2595.csv': (2595, '8eef6fb7580df11cdf469dc83353498bf3291edb2fed6dee1ca783812ee391f7'),
    '04-unit-candidates.csv': (1399, '48442388a52d913b266dce98eda63f398a8264044eadf485d9f07e0913525ae2'),
    '04-extra-109.csv': (109, '374265000030e3683bb11b25ec53cc6617f6f533735a0fd320cc38f3bc32a2bc'),
    '04-events-123.csv': (123, '4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf'),
    'rev23.files.csv': (2601, 'cff3407e89af0f75de6ea35c7819e85d2de392e17e7206fd9d065fc3b2edd681'),
}

OUT_FIELDS = [
    'function_id', 'file_id', 'source_path', 'source_sha256', 'first_line', 'last_line',
    'source_byte_start', 'source_byte_end', 'source_bytes', 'source_chars', 'status',
    'target', 'target_byte_start', 'target_byte_end', 'target_bytes', 'evidence',
    'direct_cause', 'event_rows', 'candidate_ids', 'candidate_paths', 'candidate_byte_ranges',
    'source_sha256_verified', 'source_rows_verified',
]
MISSING_FIELDS = [
    'function_id', 'file_id', 'source_path', 'source_sha256', 'first_line', 'last_line',
    'source_byte_start', 'source_byte_end', 'source_bytes', 'direct_cause', 'evidence',
]
def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def write_csv(path: Path, fields: list[str], rows: Iterable[dict[str, object]]) -> None:
    with path.open('x', encoding='utf-8-sig', newline='') as stream:
        writer = csv.DictWriter(stream, fieldnames=fields, extrasaction='raise', lineterminator='\r\n')
        writer.writeheader()
        writer.writerows(rows)


def physical_lines(data: bytes) -> int:
    if not data:
        return 0
    return data.count(b'\n') + (0 if data.endswith(b'\n') else 1)


def line_byte_offsets(data: bytes) -> list[int]:
    offsets = [0]
    offsets.extend(i + 1 for i, value in enumerate(data) if value == 10)
    return offsets


def _project_tier2(events: list[dict[str, str]]) -> bytes:
    """Serialize the specified in-memory tier projection using the source CSV dialect."""
    buffer = StringIO(newline='')
    writer = csv.DictWriter(buffer, fieldnames=list(events[0]), lineterminator='\r\n',
                            quoting=csv.QUOTE_MINIMAL, extrasaction='raise')
    writer.writeheader()
    for row in events:
        projected = dict(row)
        if projected.get('共因组') in {'13', '19', '29', '46', '47'} and projected.get('分层') == 'Tier 1':
            projected['分层'] = 'Tier 2'
        writer.writerow(projected)
    return b'\xef\xbb\xbf' + buffer.getvalue().encode('utf-8')


def validate_tables(root: Path) -> dict[str, tuple[list[str], list[dict[str, str]]]]:
    loaded = {}
    for filename, (expected_rows, expected_digest) in TABLES.items():
        path = root / filename
        raw = path.read_bytes()
        actual_digest = sha256(raw)
        if actual_digest != expected_digest:
            raise ValueError(f'{path}: SHA-256 mismatch, expected {expected_digest}, got {actual_digest}')
        reader = csv.DictReader(StringIO(raw.decode('utf-8-sig'), newline=''))
        fields, rows = reader.fieldnames, list(reader)
        if len(rows) != expected_rows:
            raise ValueError(f'{path}: expected {expected_rows} data rows, got {len(rows)}')
        loaded[filename] = (fields, rows)
    events = loaded['04-events-123.csv'][1]
    projection = _project_tier2(events)
    expected_projection = '0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612'
    actual_projection = sha256(projection)
    if actual_projection != expected_projection:
        raise ValueError(f'{root / "04-events-123.csv"}: tier projection SHA-256 mismatch, got {actual_projection}')
    return loaded


@dataclass(frozen=True)
class SourceFile:
    file_id: str
    path: str
    expected_sha256: str
    expected_lines: int
    row: dict[str, str]
    data: bytes
    offsets: list[int]
    actual_sha256: str
    actual_lines: int
    text: str


def normalize_path(path: str) -> str:
    return path.replace('\\', '/').strip().lstrip('./').casefold()


def load_sources(source_root: Path, file_rows: list[dict[str, str]]) -> dict[str, SourceFile]:
    result = {}
    for row in file_rows:
        file_id = row['文件ID']
        rel = row['路径相对4.981'].replace('\\', '/')
        path = source_root.joinpath(*rel.split('/'))
        data = path.read_bytes()
        actual_sha = sha256(data)
        actual_line_count = physical_lines(data)
        expected_sha = row['源SHA256'].lower()
        expected_lines = int(row['物理行'])
        if actual_sha != expected_sha:
            raise ValueError(f'{path}: D2 SHA-256 mismatch, expected {expected_sha}, got {actual_sha}')
        if actual_line_count != expected_lines:
            raise ValueError(f'{path}: D2 physical-line mismatch, expected {expected_lines}, got {actual_line_count}')
        try:
            text = data.decode('utf-8-sig', errors='strict')
        except UnicodeDecodeError as exc:
            raise ValueError(f'{path}: source is not strict UTF-8 at byte {exc.start}') from exc
        result[file_id] = SourceFile(
            file_id, rel, expected_sha, expected_lines, row, data, line_byte_offsets(data),
            actual_sha, actual_line_count, text,
        )
    return result


def interval_for_lines(source: SourceFile, first: int, last: int) -> tuple[int, int]:
    if first < 1 or last < first or last > source.actual_lines:
        raise ValueError(f'{source.path}: invalid source line interval {first}..{last}')
    start = source.offsets[first - 1]
    end = source.offsets[last] if last < source.actual_lines else len(source.data)
    return start, end


def validate_event_foreign_keys(function_rows: list[dict[str, str]], events: list[dict[str, str]]) -> dict[str, list[int]]:
    """Validate D6→D3 identity and any explicit D3 event-row reverse links."""
    by_id = {row['函数ID']: row for row in function_rows}
    d3_rows_by_event = defaultdict(set)
    for function_id, row in by_id.items():
        raw = row.get('事件账CSV行', '').strip()
        for value in re.findall(r'\d+', raw):
            d3_rows_by_event[int(value)].add(function_id)
    d6_links = defaultdict(set)
    for csv_line, row in enumerate(events, 2):
        path = normalize_path(row.get('路径相对4.981', ''))
        first = str(row.get('首行', '')).strip()
        last = str(row.get('末行', '')).strip()
        entry = str(row.get('入口', '')).strip().casefold()
        for function_id in filter(None, re.split(r'[|,;\s]+', row.get('关联零归属函数', '').strip())):
            function = by_id.get(function_id)
            if function is None:
                raise ValueError(f'D6 CSV row {csv_line} references unknown D3 function {function_id}')
            if normalize_path(function['路径相对4.981']) != path:
                raise ValueError(f'D3/D6 path mismatch for {function_id} at D6 CSV row {csv_line}')
            if first and str(function['首行']).strip() != first:
                raise ValueError(f'D3/D6 first-line mismatch for {function_id} at D6 CSV row {csv_line}')
            if last and str(function['末行']).strip() != last:
                raise ValueError(f'D3/D6 last-line mismatch for {function_id} at D6 CSV row {csv_line}')
            if entry and str(function['函数']).strip().casefold() != entry:
                raise ValueError(f'D3/D6 entry mismatch for {function_id} at D6 CSV row {csv_line}')
            d6_links[function_id].add(csv_line)
        if d3_rows_by_event[csv_line] != set(row['关联零归属函数'].split()):
            raise ValueError(f'D3/D6 reverse-link mismatch at D6 CSV row {csv_line}')
    return {key: sorted(value) for key, value in d6_links.items()}


def _references(value):
    if isinstance(value, dict):
        if type(value.get('target')) is int:
            yield value['target']
        for target in value.get('targets', ()) or ():
            if type(target) is int:
                yield target
        for child in value.values():
            yield from _references(child)
    elif isinstance(value, list):
        for item in value:
            yield from _references(item)


def _units(data, part, index_digest):
    # JSONDecoder offsets count characters; D4 coordinates count the original UTF-8 bytes.
    text = data.decode('utf-8')
    prefix, separator, _ = text[:256].partition('"units":[')
    if not separator:
        raise ValueError(f"{part['file']}: units array absent")
    header = json.loads(prefix.rstrip(',') + '}')
    if (header['format'] != 'n01-kojo-part-1' or header['first'] != part['first']
            or header['index_sha256'] != index_digest):
        raise ValueError(f"{part['file']}: partition header mismatch")
    cursor = len(prefix) + len(separator)
    offset = len(text[:cursor].encode())
    decoder = json.JSONDecoder()
    for i in range(part['first'], part['first'] + part['count']):
        start = cursor
        while text[cursor] in ' \r\n\t,':
            cursor += 1
        offset += cursor - start
        obj, stop = decoder.raw_decode(text, cursor)
        end = offset + len(text[cursor:stop].encode())
        yield i, offset, end, obj
        cursor, offset = stop, end
    if text[cursor:].strip() != ']}':
        raise ValueError(f"{part['file']}: unit count mismatch")


def package_index(root, candidates):
    native = (root / 'native.json').read_bytes()
    receipt = json.loads((root / 'receipt.json').read_bytes())
    manifest = json.loads(native)
    if manifest['format'] != 'n01-kojo-pair-1' or sha256(native) != receipt['pack_sha256']:
        raise ValueError(f'{root}: historical package identity mismatch')
    sources = manifest['tables']['sources']
    provenance = json.loads((root / 'link.json').read_bytes())['provenance']
    if len(sources) != 5071 or len(provenance) != 2065:
        raise ValueError(f'{root}: unexpected source inventory')
    expected = {(r['分片'], int(r['起始字节含'])): r for r in candidates}
    found, callers, targets = {}, defaultdict(set), defaultdict(set)
    by_path, by_name = defaultdict(set), defaultdict(set)
    total = 0
    for part in manifest['parts']:
        shard = part['file']
        if shard not in ('native.0.json', 'native.1.json') or part['first'] != total:
            raise ValueError(f'{shard}: invalid partition sequence')
        data = (root / shard).read_bytes()
        if len(data) != part['size'] or sha256(data) != part['sha256']:
            raise ValueError(f'{shard}: partition size or digest mismatch')
        for number, start, end, unit in _units(data, part, manifest['index_sha256']):
            total += 1
            uid = f'U{number}'
            for target in _references(unit['ops']):
                callee = f'U{target}'
                callers[callee].add(uid)
                targets[uid].add(callee)
            row = expected.get((shard, start))
            if row is None:
                continue
            source = sources[unit['source']]
            origin = provenance.get(source['path'], source['path'])
            if (int(row['结束字节不含']) != end or row['名称'] != unit['name']
                    or int(row['行']) != unit['header'][0] or int(row['旧操作数']) != len(unit['ops'])
                    or row['路径'] != origin or row['旧U'] != uid):
                raise ValueError(f'{shard}:{start}..{end}: D4 {row["旧U"]} differs from {uid} {unit["name"]} {origin}')
            paths = [normalize_path(p.partition('#')[0]) for p in origin.split(' + ')]
            for path in paths:
                by_path[path].add(uid)
            by_name[unit['name'].casefold()].add(uid)
            found[uid] = dict(row=row, paths=paths, digest=source['digest'],
                              lines=[op['at'][0] for op in unit['ops']],
                              kinds=Counter(op['kind'] for op in unit['ops']),
                              span=f'{shard}:{start}:{end}')
        del data
    if total != manifest['count'] or len(found) != len(candidates):
        raise ValueError(f'D4 units found {len(found)}/{len(candidates)}; package units {total}')
    return found, by_path, by_name, callers, targets


def _source_headers(files, functions, extras):
    expected = {(r['文件ID'], int(r['首行'])) for r in functions}
    excluded = {(r['文件ID'], int(r['行'])): r for r in extras}
    actual = set()
    for fid, source in files.items():
        lines = source.text.split('\n')
        for line, text in enumerate(lines, 1):
            if not text.lstrip().startswith('@'):
                continue
            key = fid, line
            if key not in excluded:
                actual.add(key)
                continue
            row = excluded.pop(key)
            if 'SKIP' in row['判别']:
                a, b = int(row['SKIP起']), int(row['SKIP止'])
                if not (a < line < b and 'SKIPSTART' in lines[a-1].upper() and 'SKIPEND' in lines[b-1].upper()):
                    raise ValueError(f'{source.path}:{line}: invalid D5 SKIP bounds {a}..{b}')
            elif not text.lstrip().startswith('@"'):
                raise ValueError(f'{source.path}:{line}: expected D5 string expression')
    if actual != expected or excluded:
        raise ValueError(f'D3/D5 heading mismatch: {sorted(actual ^ expected)[:3]}, extras={list(excluded)[:3]}')
    return len(actual) + len(extras)


def scan(args):
    inputs, root, baseline, out = (p.resolve() for p in (args.inputs, args.source, args.baseline, args.out))
    if out.exists() or any(out.is_relative_to(p) for p in (inputs, root, baseline.parent)):
        raise ValueError(f'{out}: expected a fresh output outside read-only inputs')
    tables = validate_tables(inputs)
    d0, d2, functions, d4, extras, events = (tables[name][1] for name in (
        'rev23.files.csv', '04-files-180.csv', '04-functions-2595.csv',
        '04-unit-candidates.csv', '04-extra-109.csv', '04-events-123.csv'))
    zero = {normalize_path(r['path']) for r in d0 if int(r['chars']) > 0 and int(r['nativeChars']) == 0}
    paths = {normalize_path(r['路径相对4.981']) for r in d2}
    if zero != paths or len(zero) != len(d2):
        raise ValueError(f'D0/D2 mismatch: {len(zero)} zero, {len(paths)} D2; {sorted(zero ^ paths)[:2]}')
    event_links = validate_event_foreign_keys(functions, events)
    files = load_sources(root, d2)
    headers = _source_headers(files, functions, extras)
    units, by_path, by_name, callers, targets = package_index(baseline, d4)
    rows, bindings, samples = [], [], []
    direct_paths, composite_paths = defaultdict(set), defaultdict(set)
    for path in paths:
        for uid in by_path[path]:
            group = direct_paths if len(units[uid]['paths']) == 1 else composite_paths
            group[path].add(uid)
    for r in functions:
        fid, key = r['文件ID'], r['函数ID']
        source = files[fid]
        path = normalize_path(source.path)
        if path != normalize_path(r['路径相对4.981']):
            raise ValueError(f'{key}: D2/D3 path mismatch')
        first, last = int(r['首行']), int(r['末行'])
        start, end = interval_for_lines(source, first, last)
        label = r['函数'].casefold()
        same = by_name[label]
        local = by_path[path]
        nearby = {uid for uid in local if int(units[uid]['row']['行']) == first}
        choices = sorted(same | nearby | composite_paths.get(path, set()))
        exact = [uid for uid in same & nearby if units[uid]['paths'] == [path]
                 and units[uid]['digest'] == source.actual_sha256 and units[uid]['lines']
                 and all(first <= n <= last for n in units[uid]['lines'])]
        status, target = 'OPEN', ''
        if len(exact) == 1:
            status, target, reason = 'PACKED', exact[0], '同一来源摘要、入口、标签与操作区间'
        elif path in composite_paths:
            reason = '复合来源未证明逐段贡献，需核对拆合与调用时点'
        elif nearby:
            reason = '同址候选未证明输出、等待和状态完整'
        elif same:
            reason = '异址同名不能认领，需核作者、入口和正文'
        elif int(r['字符']):
            reason = '未找到直接正文目标，需核外移、内联和触发依据'
        else:
            reason = '无直接正文，需核必调、状态与静默条件'
        dest = units[target]['row'] if target else {}
        event_rows = '|'.join(map(str, event_links.get(key, [])))
        ids = '|'.join(choices)
        row = dict(function_id=key, file_id=fid, source_path=source.path, source_sha256=source.actual_sha256,
                   first_line=first, last_line=last, source_byte_start=start, source_byte_end=end,
                   source_bytes=end-start, source_chars=int(r['字符']), status=status, target=target,
                   target_byte_start=dest.get('起始字节含', ''), target_byte_end=dest.get('结束字节不含', ''),
                   target_bytes=int(dest['结束字节不含'])-int(dest['起始字节含']) if target else '',
                   evidence=f"{r['函数']} / {r['作者']} / {r['审计绑定']} / {r['线索强度']}", direct_cause=reason,
                   event_rows=event_rows, candidate_ids=ids,
                   candidate_paths='|'.join(dict.fromkeys(units[u]['row']['路径'] for u in choices)),
                   candidate_byte_ranges='|'.join(f"{u}:{units[u]['span']}" for u in choices),
                   source_sha256_verified=True, source_rows_verified=True)
        rows.append(row)
        bindings.append(dict(function_id=key, actor=r['角色'], author=r['作者'], entry=r['函数'],
                             binding=r['审计绑定'], audit_unit=r['审计单元'], event_rows=event_rows,
                             same_path='|'.join(sorted(local)), same_label='|'.join(sorted(same)),
                             same_line='|'.join(sorted(nearby))))
        if fid in {'F001','F002','F003','F004','F005','F006','F007','F037','F060'}:
            samples.append(dict(function_id=key, entry=r['函数'], first=first, last=last,
                                source_bytes=end-start, candidate_ids=ids, status=status, cause=reason))
    evidence = [dict(unit_id=uid, shard_range=item['span'], name=item['row']['名称'],
                     raw_path=item['row']['路径'], source_components='|'.join(item['paths']),
                     operations=json.dumps(item['kinds'], sort_keys=True),
                     callers='|'.join(sorted(callers[uid])), targets='|'.join(sorted(targets[uid])))
                for uid, item in units.items()]
    missing = [{k:r[k] for k in MISSING_FIELDS} for r in rows if r['status'] == 'MISSING']
    counts = Counter(r['status'] for r in rows)
    # Measure only source intervals. They are not a substitute for compiled v1 blocks.
    raw_bytes = compressed = 0
    for r in rows:
        if r['status'] not in ('OPEN', 'MISSING'):
            continue
        data = files[r['file_id']].data[r['source_byte_start']:r['source_byte_end']]
        raw_bytes += len(data)
        for i in range(0, len(data), 262144):
            chunk = data[i:i+262144]
            compressed += min(len(chunk), len(zlib.compress(chunk)))
    stats = dict(status='LEDGER_OPEN' if counts['OPEN'] else 'CLOSED', source_files=len(files),
                 source_functions=len(rows), headers=headers, excluded_headers=len(extras),
                 fragments=sum(int(r['片段']) for r in functions), chars=sum(r['source_chars'] for r in rows),
                 direct_text=sum(r['source_chars'] > 0 for r in rows), event_links=len(event_links),
                 legacy_units=len(units), legacy_bindings=dict(Counter(r['审计绑定'] for r in functions)),
                 leads=dict(Counter(r['线索强度'] for r in functions)), single_path_files=len(direct_paths),
                 single_path_units=sum(map(len,direct_paths.values())), composite_files=len(composite_paths),
                 composite_units=sum(map(len, composite_paths.values())),
                 no_path=len(paths - direct_paths.keys() - composite_paths.keys()),
                 **{k:counts[k] for k in ('PACKED','MAPPED','RETIRED','MISSING')}, unresolved=counts['OPEN'],
                 effective_bytes=sum(r['source_bytes'] for r in rows), mapped_targets=len({r['target'] for r in rows if r['target']}),
                 open_or_missing_bytes=raw_bytes, source_zlib_bytes=compressed,
                 missing_increment_bytes=None if counts['OPEN'] else sum(r['source_bytes'] for r in missing),
                 slot_keys=None, route_keys=None, index_bytes=None, v1_upper_bound_bytes=None)
    out.mkdir(parents=True, exist_ok=False)
    write_csv(out / 'sources.csv', OUT_FIELDS, rows)
    write_csv(out / 'missing.csv', MISSING_FIELDS, missing)
    for name, records in [('bindings',bindings), ('priority-samples',samples), ('unit-evidence',evidence)]:
        write_csv(out / (name+'.csv'), list(records[0]), records)
    print(json.dumps(stats, ensure_ascii=False, sort_keys=True))
    return 1 if counts['OPEN'] else 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--inputs', type=Path, default=Path(os.environ.get('INPUT_ROOT', INPUT_DEFAULT)))
    parser.add_argument('--source', type=Path, default=Path(os.environ.get('PA_SOURCE', SOURCE_DEFAULT)))
    parser.add_argument('--out', type=Path, default=Path(os.environ.get('PA_OUT', OUT_DEFAULT.parent)) / 'W1')
    parser.add_argument('--baseline', type=Path, default=BASELINE_DEFAULT)
    args = parser.parse_args()
    try:
        return scan(args)
    except (OSError, UnicodeError, csv.Error, json.JSONDecodeError, ValueError, KeyError, TypeError) as exc:
        print(f'trace_sources: input or ledger error: {exc}', file=sys.stderr)
        return 2


if __name__ == '__main__':
    raise SystemExit(main())
