"""Trace Phase A source intervals against the frozen D0-D6 ledgers and rev23 package.

W1 records static provenance only. Exact packaged identity is PACKED and explicit
source projections are MAPPED. Entry and caller evidence is independent of
whether the entire function compiles. The approved D3 dispositions preserve original authors and dynamic candidates.
Behaviour is verified in W4/W5.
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

REPOSITORY = Path(__file__).resolve().parents[2]
INPUT_DEFAULT = REPOSITORY.parent / 'ERATW-NEXT-inputs/phase-a'
SOURCE_DEFAULT = REPOSITORY / 'eraTW4.981-261127-SHISHASOSEI-ref'
OUT_DEFAULT = REPOSITORY.parent / 'ERATW-NEXT-work/phase-a/W1'
BASELINE_DEFAULT = REPOSITORY / '.local/kojo-4981-delta/bulk/rev23'


def source_root() -> Path:
    return Path(os.environ.get('PA_SOURCE') or SOURCE_DEFAULT)


def input_root() -> Path:
    return Path(os.environ.get('INPUT_ROOT') or INPUT_DEFAULT)


def output_root() -> Path:
    return Path(os.environ.get('PA_OUT') or OUT_DEFAULT.parent)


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
    'source_sha256_verified', 'source_rows_verified', 'actor', 'author', 'entry',
    'root_cause', 'activity_evidence', 'mapping_evidence', 'coverage_kind',
    'package_source_paths', 'package_source_sha256', 'package_unit_count',
]
MISSING_FIELDS = [
    'function_id', 'file_id', 'source_path', 'source_sha256', 'first_line', 'last_line',
    'source_byte_start', 'source_byte_end', 'source_bytes', 'direct_cause', 'evidence',
    'actor', 'author', 'entry', 'root_cause', 'activity_evidence', 'mapping_evidence',
    'coverage_kind',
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


def effective_events(tables):
    return list(csv.DictReader(StringIO(_project_tier2(tables['04-events-123.csv'][1]).decode('utf-8-sig'),
                                        newline='')))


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


def _strings(value):
    """Read stored text without confusing identifiers with dialogue."""
    if isinstance(value, str):
        yield value
    elif isinstance(value, dict):
        for key, child in value.items():
            if key not in {'type', 'kind', 'name', 'bank', 'op', 'operator', 'exact_target'}:
                yield from _strings(child)
    elif isinstance(value, (list, tuple)):
        for child in value:
            yield from _strings(child)


def source_witnesses(files, functions):
    """An unchanged literal outside a known origin is a relocation lead, not a match."""
    from .kojo_delta import OUTPUT
    result = {}
    for row in functions:
        if not int(row['字符']):
            continue
        src = files[row['文件ID']]
        start, stop = interval_for_lines(src, int(row['首行']), int(row['末行']))
        for line in src.data[start:stop].decode('utf-8-sig').splitlines():
            line = line.lstrip()
            match = OUTPUT.match(line)
            if not match or match[1].upper().startswith(('PRINTBUTTON', 'PRINT_IMG', 'PRINTDATA')):
                continue
            literal = re.split(r'[%{\\]', line[match.end():], maxsplit=1)[0].strip()
            if len(literal) >= 24 and len(set(literal[:24])) >= 8:
                result[row['函数ID']] = literal[:24]
                break
    return result


def package_index(root, candidates, witnesses=()):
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
    witness_hits = defaultdict(set)
    needles = defaultdict(set)
    for text in witnesses:
        needles[text[:4]].add(text)
    total = matched = 0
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
            matched += row is not None
            source = sources[unit['source']]
            origin = provenance.get(source['path'], source['path'])
            if row is not None and (int(row['结束字节不含']) != end or row['名称'] != unit['name']
                    or int(row['行']) != unit['header'][0] or int(row['旧操作数']) != len(unit['ops'])
                    or row['路径'] != origin or row['旧U'] != uid):
                raise ValueError(f'{shard}:{start}..{end}: D4 {row["旧U"]} differs from {uid} {unit["name"]} {origin}')
            if row is None:
                row = dict(旧U=uid, 分片=shard, 起始字节含=str(start), 结束字节不含=str(end),
                           路径=origin, 行=str(unit['header'][0]), 名称=unit['name'], 旧操作数=str(len(unit['ops'])))
            paths = [normalize_path(p.partition('#')[0]) for p in origin.split(' + ')]
            for path in paths:
                by_path[path].add(uid)
            by_name[unit['name'].casefold()].add(uid)
            for text in _strings(unit['ops']):
                if len(text) >= 24:
                    for i in range(len(text)-23):
                        if text[i:i+4] in needles and text[i:i+24] in needles[text[i:i+4]]:
                            witness_hits[text[i:i+24]].add(uid)
            found[uid] = dict(row=row, paths=paths, digest=source['digest'],
                              package_path=source['path'], provenance=origin,
                              lines=[op['at'][0] for op in unit['ops']],
                              kinds=Counter(op['kind'] for op in unit['ops']),
                              span=f'{shard}:{start}:{end}')
        del data
    if total != manifest['count'] or matched != len(candidates):
        raise ValueError(f'D4 units found {matched}/{len(candidates)}; package units {total}')
    return found, by_path, by_name, callers, targets, witness_hits


def _book(path):
    parts = path.replace('\\', '/').split('/')
    try:
        tail = parts[parts.index('個人口上') + 1:]
    except ValueError:
        return ''
    if len(tail) < 2:
        return ''
    return normalize_path('/'.join(tail[:1] if tail[0].startswith('【') else tail[:2]))


def source_index(root, inventory, files, functions, baseline):
    """Index physical declarations and literal calls even in non-lowerable bodies."""
    from .kojo_delta import SLOT, TEMPLATE, OUTPUT, HEAD, QUALIFIED, ANCHOR
    from .terms import strip_comment
    selected = {row['函数'].casefold() for row in functions}
    data_by_path = {normalize_path(s.path): s.data for s in files.values()}
    records, names, incoming = {}, defaultdict(set), defaultdict(list)
    registered = set()
    prefixes, patterns = defaultdict(set), {}
    forwarding, arguments = defaultdict(set), []
    # Match complete interpolation fields, not unbounded fragments. A literal
    # author prefix is resolved through its own selector, never another book.
    form = re.compile(r'^(?:TRYC?)?(?:CALL|JUMP)FORM\s+([^\s,(]+)', re.I)
    arg_pair = re.compile(r'^(?:TRYC?)?(?:CALL|JUMP)(?:FORM)?\s+([\w.]+)\s*\(\s*"([\w.]+)"\s*,\s*"([\w.]*)"', re.I)
    selector = re.compile(r"RESULTS(?::0)?\s*'?=\s*\"?(_[\w.-]+)\"?\s*$", re.I)
    # Only a complete instruction or an expression token outside quotes is an edge.
    direct = re.compile(r'^(?:CALL|JUMP|CALLF|CALLFORM|JUMPFORM)\s+([^\s,;(]+)(?=[(,\s]|$)', re.I)
    methods = re.compile(r'(?<![\w.])([\w.]+)\s*\(')
    quoted = re.compile(r'@?"(?:\\.|[^"\\])*"')
    for item in inventory:
        path = item['path']
        if not path.lower().endswith('.erb'):
            continue
        normalized = normalize_path(path)
        raw = data_by_path.get(normalized)
        if raw is None:
            raw = (root / path).read_bytes()
        text = raw.decode('utf-8-sig')
        book = _book(path)
        caller, skip = None, 0
        for n, line in enumerate(text.split('\n'), 1):
            line = line.lstrip(' \t')
            if not line or line.startswith(';'):
                continue
            if line.startswith('['):
                marker = strip_comment(line).strip().upper()
                skip += (marker == '[SKIPSTART]') - (marker == '[SKIPEND]')
                continue
            if skip:
                continue
            if head := HEAD.match(line):
                caller = head[1].casefold()
                names[caller].add((normalized, n))
                if caller in selected:
                    records[normalized, n] = caller
                slot = SLOT.fullmatch(caller)
                actor = re.match(r'(\d+)\s', book)
                if slot and actor and int(actor[1]) == int(slot[1]) and not TEMPLATE.search(path):
                    registered.add(book)
                continue
            if caller is None or OUTPUT.match(line) or line.startswith(('#', '@"')):
                continue
            unquoted = strip_comment(line).strip()
            if SLOT.fullmatch(caller) and (prefix := selector.fullmatch(unquoted)):
                prefixes[book].add(prefix[1].casefold())
            if args := arg_pair.match(unquoted):
                arguments.append((book, path, n, caller, *(v.casefold() for v in args.groups())))
            if template := form.match(unquoted):
                stem = template[1].casefold()
                if stem == '%value1%%value%%value2%':
                    forwarding[book, caller].add('dispatch')
                if stem.startswith(('kojo', 'm_kojo', 'chara_info_kojo')) and ('%' in stem or '{' in stem):
                    patterns.setdefault((book, stem), (path, n))
            if re.fullmatch(r'VALUE\s*=', unquoted, re.I):
                forwarding[book, caller].add('empty')
            code = quoted.sub(' ', unquoted).strip()
            call = direct.match(code)
            if call:
                edges = [call[1]]
            elif re.match(r'^(?:IF|ELSEIF|SIF|RETURNF?|WHILE|SELECTCASE)\s', code, re.I) or '=' in code:
                edges = methods.findall(code)
            else:
                continue
            for label in edges:
                label = label.casefold()
                if label in selected and caller != label:
                    incoming[label].append((book, path, n, caller))
    for book, path, line, caller, wrapper, left, right in arguments:
        if forwarding[book, wrapper] == {'dispatch', 'empty'} and left + right in selected:
            incoming[left + right].append((book, path, line, caller + '->' + wrapper))
    public = defaultdict(list)
    for (owner, stem), (path, n) in patterns.items():
        if owner and owner not in registered:
            continue
        if not re.search(r'_k(?:\{no:|\d)', stem):
            continue
        for book in ([owner] if owner else registered):
            m = re.match(r'(\d+)\s', book)
            if not m:
                continue
            for prefix in prefixes[book] or {''}:
                name = stem.replace('%kojo_name%', prefix).replace('%results%', prefix)
                name = re.sub(r'\{no:(?:target|master|arg(?::\d+)?)\}', str(int(m[1])), name)
                if '%' in name or re.search(r'\{(?!arg(?::\d+)?\})', name):
                    continue
                pieces = re.split(r'\{arg(?::\d+)?\}', name)
                if sum(map(len, pieces)) >= 10:
                    public[book].append((re.compile(r'[0-9]+'.join(map(re.escape, pieces))), path, n))
    coverage = defaultdict(list)
    with (baseline / 'coverage.csv').open(encoding='utf-8-sig', newline='') as stream:
        for n, r in enumerate(csv.DictReader(stream), 2):
            label = r['name'].casefold()
            if label in selected:
                coverage[r['actor'], r['author'], label].append((n, r))
    activity = {}
    for r in functions:
        path, label = r['路径相对4.981'], r['函数'].casefold()
        key = normalize_path(path), int(r['首行'])
        if records.get(key) != label:
            raise ValueError(f"D3 declaration mismatch {r['函数ID']} {path}:{key[1]}")
        book = _book(path)
        matches = coverage[r['角色'], r['作者'], label]
        if len(matches) == 1:
            n, row = matches[0]
            if row['kind'] in ('event', 'resolver') and book in registered and not TEMPLATE.search(path):
                activity[key] = f"coverage.csv:{n}:{row['kind']}:{row['status']};selector:{book}"
        qualified = QUALIFIED.match(label)
        if (key not in activity and book in registered and qualified and r['角色'].isdigit()
                and int(qualified[3]) == int(r['角色']) and not TEMPLATE.search(path)):
            family = qualified[2]
            for prefix in prefixes[book] or {''}:
                namespace = prefix.lstrip('_')
                if namespace and not family.startswith(namespace + '_'):
                    continue
                role = family[len(namespace)+1:] if namespace else family
                if ANCHOR.fullmatch(role.upper()) or re.fullmatch(
                        r'(?:irai(?:_\d+)?|success_com|message_(?:counter_)?messagecheck_com|com_(?:able|name)|can_com)', role):
                    activity[key] = f'author-entry:{book}:{label}'
                    break
        if r['事件账CSV行']:
            activity[key] = 'D6:' + r['事件账CSV行']
        if key not in activity:
            for template, src, line in public.get(book, ()):
                if template.fullmatch(label):
                    activity[key] = f'author-dispatch:{src}:{line}:{book}:{label}'
                    break
        if key not in activity:
            local = [c for c in incoming[label] if c[0] == book]
            edges = local or (incoming[label] if len(names[label]) == 1 else [])
            if edges:
                _, origin, line, caller = edges[0]
                activity[key] = f'call:{origin}:{line}:{caller}->{label}'
    return records, names, activity, coverage


def relation_mappings(root):
    # The existing projection checks every original digest and builds the composite
    # in memory. Require both physical headers and the package-side digest below.
    from .kojo_relations import SATORI, SCRIPT, script
    projected = script(root)
    headers = {}
    from .kojo_delta import HEAD
    for n, line in enumerate(projected.decode('utf-8-sig').splitlines(), 1):
        if match := HEAD.match(line):
            headers.setdefault(match[1].casefold(), []).append(n)
    result = {}
    for old, new in (('陷落状态', 'kj98fallcore'), ('陥落状態', 'kj98fallstat')):
        if len(headers.get(new, [])) == 1:
            result[normalize_path(SATORI), old] = dict(name=new, package_path=SCRIPT,
                digest=sha256(projected), line=headers[new][0], evidence=f'kojo_relations.script:{old}->{new}')
    return result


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


def original_inputs(inputs, root):
    """Recheck the original declarations, including excluded headers, at both W1 and W3."""
    tables = validate_tables(inputs)
    d0, d2, functions, extras, events = (tables[name][1] for name in (
        'rev23.files.csv', '04-files-180.csv', '04-functions-2595.csv',
        '04-extra-109.csv', '04-events-123.csv'))
    zero = {normalize_path(r['path']) for r in d0 if int(r['chars']) > 0 and int(r['nativeChars']) == 0}
    paths = {normalize_path(r['路径相对4.981']) for r in d2}
    if zero != paths or len(zero) != len(d2):
        raise ValueError(f'D0/D2 mismatch: {len(zero)} zero, {len(paths)} D2; {sorted(zero ^ paths)[:2]}')
    event_links = validate_event_foreign_keys(functions, events)
    files = load_sources(root, d2)
    headers = _source_headers(files, functions, extras)
    return tables, files, event_links, headers


def scan(args):
    inputs, root, baseline, out = (p.resolve() for p in (args.inputs, args.source, args.baseline, args.out))
    if out.exists() or any(out.is_relative_to(p) for p in (inputs, root, baseline.parent)):
        raise ValueError(f'{out}: expected a fresh output outside read-only inputs')
    tables, files, event_links, headers = original_inputs(inputs, root)
    d0, functions, d4, extras = (tables[name][1] for name in (
        'rev23.files.csv', '04-functions-2595.csv', '04-unit-candidates.csv', '04-extra-109.csv'))
    paths = {normalize_path(s.path) for s in files.values()}
    records, source_names, activity, audit = source_index(root, d0, files, functions, baseline)
    witnesses = source_witnesses(files, functions)
    units, by_path, by_name, callers, targets, witness_hits = package_index(baseline, d4, witnesses.values())
    mappings = relation_mappings(root)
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
        source_key = path, first
        active_via = activity.get(source_key, '')
        mapping = mappings.get((path, label))
        mapped = {uid for uid in by_name[mapping['name']] if path in units[uid]['paths']
                  and units[uid]['package_path'] == mapping['package_path']
                  and units[uid]['digest'] == mapping['digest']
                  and int(units[uid]['row']['行']) == mapping['line']} if mapping else set()
        # Some private projections replace just the header and preserve every
        # source line below it. Rebuild the projected bytes; a matching name or
        # one operation at the right location is not by itself a mapping.
        for uid in nearby - same:
            item = units[uid]
            name = item['row']['名称']
            if item['paths'] != [path] or not item['provenance'].casefold().endswith('#' + name.casefold()):
                continue
            section = source.data[start:end].decode('utf-8-sig').splitlines()
            if section[0].strip().casefold() != '@' + label:
                continue
            projection = '\n' * (first - 1) + '@' + name + '\n' + '\n'.join(section[1:]) + '\n'
            if sha256(projection.encode()) == item['digest'] and all(first <= n <= last for n in item['lines']):
                mapped.add(uid)
        text_hits = witness_hits.get(witnesses.get(key, ''), set())
        choices = same | nearby | composite_paths.get(path, set()) | text_hits
        # A unit number from the audited same/linked relation binds one exact
        # declaration, unlike a bare label or a base-only changed body.
        bound = 'U' + r['审计单元']
        owner = audit[r['角色'], r['作者'], label]
        proven = {uid for uid in same & nearby if units[uid]['paths'] == [path]
                  and all(first <= n <= last for n in units[uid]['lines'])}
        exact = [uid for uid in proven if units[uid]['digest'] == source.actual_sha256]
        linked = r['审计绑定'] == 'linked' and len(owner) == 1 and owner[0][1]['linked'] == 'True'
        if (r['审计绑定'] == 'same' or linked) and bound in units:
            if bound in same or linked and units[bound]['row']['名称'].casefold() == owner[0][1]['runtime'].casefold():
                mapped.add(bound)
        relocated = set()
        # Old personal roots use 【NO】author in place of NO Name/author.
        # A changed base-only version is never evidence for the new body.
        if r['审计绑定'] == 'unmapped' and same and r['作者'] and r['角色'].isdigit():
            old_root = f"【{int(r['角色'])}】{r['作者']}".casefold()
            book = _book(path)
            # Preserve the entire path below the author's folder: releases can
            # have identically named files in both the main and inactive trees.
            if book and f'/{book}/' in path:
                old_path = path.replace(f'/{book}/', f'/{old_root}/', 1)
                relocated = {uid for uid in same if units[uid]['paths'] == [old_path]
                             and units[uid]['lines']
                             and (key not in witnesses or uid in text_hits)}
                if len(relocated) == 1 and sum(p == path for p, _ in source_names[label]) == 1:
                    mapped.update(relocated)
        if not exact and len(proven) == 1 and r['审计绑定'] == 'linked' and bound in proven and linked:
            exact = [bound]
        elif not exact and not mapped and len(proven) == 1:
            mapped.update(proven)
        status, target, mapping_evidence, coverage = 'OPEN', '', '', 'UNPROVEN'
        if len(exact) == 1:
            status, target, reason = 'PACKED', exact[0], '同一来源路径、入口与操作区间；源摘要或精确 linked 绑定已核对'
            cause, coverage = 'EXACT_SOURCE', 'SOURCE_INTERVAL'
        elif len(mapped) == 1:
            status, target = 'MAPPED', next(iter(mapped))
            cause, coverage = 'STATIC_BINDING', 'PROJECTED_INTERVAL'
            mapping_evidence = (mapping['evidence'] if mapping else
                                f"D3:{key}:{r['审计绑定']}:{target};{units[target]['provenance']}")
            reason = '已核对静态绑定或投影来源与包内单元区间'
            if target in nearby - same:
                cause = 'HEADER_RENAME'
                mapping_evidence = f"{label}->{units[target]['row']['名称']};reprojected-sha256:{units[target]['digest']}"
                reason = '仅替换入口名并保留行号后，整段投影字节摘要与包来源完全一致'
            if target in relocated:
                cause = 'BOOK_RELOCATION'
                reason = '角色和作者一致；保留作者以下的完整路径，源与目标文件内同名入口各唯一，有正文见证时核对目标'
        elif r['审计绑定'] == 'base-only' and active_via and bound in same and r['增量状态'] == 'changed':
            status, cause, coverage = 'MISSING', 'BASE_ONLY_CHANGE', 'CHANGED_BODY'
            reason = '仅旧版本单元，活动入口变更未绑定'
        elif same or nearby or mapped or mapping or text_hits:
            if nearby and not same.intersection(nearby):
                cause, reason = 'RENAME_CONFLICT', '同址异名，须核对投影范围'
            elif same and not any(path in units[u]['paths'] for u in same):
                cause, reason = 'AUTHOR_CONFLICT', '异址同名，无唯一作者绑定'
            else:
                cause, reason = 'PROJECTION_CONFLICT', '投影或正文有候选，贡献范围不唯一'
        elif not active_via:
            cause, reason = 'NO_CALLER', '未找到活动入口或确定调用者，不自动废弃'
        elif len(source_names[label]) > 1 and sum(_book(p) == _book(path) for p, _ in source_names[label]) > 1:
            cause, reason = 'DUPLICATE_ENTRY', '同一作者有重名声明，需确认有效入口'
        elif r['审计绑定'] == 'unmapped':
            status, coverage = 'MISSING', 'NO_BOUND_TARGET'
            cause = 'EVENT_NOT_LINKED' if active_via.startswith(('coverage.', 'D6:', 'author-')) else 'CALLEE_NOT_LINKED'
            reason = '活动入口或直接调用已证实，包内无同名、同址、已知改名或正文见证目标'
        else:
            cause, reason = 'BINDING_CONFLICT', '审计绑定和包内目标不能唯一对应'
        # The 4.981 disposition is about ownership and compilation intent,
        # never permission to claim the old target or discard a source body.
        if status == 'OPEN':
            if cause == 'AUTHOR_CONFLICT':
                status, coverage = 'MISSING', 'ORIGINAL_AUTHOR'
                reason = '人工裁定：按 4.981 原作者独立补编，不认领异址版本'
            elif cause == 'PROJECTION_CONFLICT' or (cause == 'RENAME_CONFLICT' and key == 'F060.006'):
                status, coverage = 'DIRECT_SOURCE', 'ORIGINAL_DISPATCH'
                reason = '人工裁定：直编 4.981 原稿，不用重叠文本或专用分派替代'
            elif cause == 'NO_CALLER':
                status, coverage = 'DYNAMIC_CANDIDATE', 'RETAIN_DYNAMIC'
                reason = '人工裁定：作为动态候选保留，不要求静态调用者'
        dest = units[target]['row'] if target else {}
        event_rows = '|'.join(map(str, event_links.get(key, [])))
        choices = sorted(choices | mapped)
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
                   source_sha256_verified=True, source_rows_verified=True,
                   actor=r['角色'], author=r['作者'], entry=r['函数'], root_cause=cause,
                   activity_evidence=active_via, mapping_evidence=mapping_evidence, coverage_kind=coverage,
                   package_source_paths='|'.join(dict.fromkeys(units[u]['package_path'] for u in choices)),
                   package_source_sha256='|'.join(dict.fromkeys(units[u]['digest'] for u in choices)),
                   package_unit_count=len(choices))
        rows.append(row)
        bindings.append(dict(function_id=key, actor=r['角色'], author=r['作者'], entry=r['函数'],
                             binding=r['审计绑定'], audit_unit=r['审计单元'], event_rows=event_rows,
                             same_path='|'.join(sorted(local)), same_label='|'.join(sorted(same)),
                             same_line='|'.join(sorted(nearby)), root_cause=cause,
                             activity_evidence=active_via, mapping_evidence=mapping_evidence,
                             parsed_source_candidates=len(source_names[label])))
        if fid in {'F001','F002','F003','F004','F005','F006','F007','F037','F060'}:
            samples.append(dict(function_id=key, entry=r['函数'], first=first, last=last,
                                source_bytes=end-start, candidate_ids=ids, status=status, cause=reason))
    evidence_ids = {u for row in rows for u in row['candidate_ids'].split('|') if u} | {r['旧U'] for r in d4}
    evidence = [dict(unit_id=uid, shard_range=item['span'], name=item['row']['名称'],
                     raw_path=item['row']['路径'], source_components='|'.join(item['paths']),
                     operations=json.dumps(item['kinds'], sort_keys=True),
                     callers='|'.join(sorted(callers[uid])), targets='|'.join(sorted(targets[uid])))
                for uid, item in units.items() if uid in evidence_ids]
    grouped = defaultdict(list)
    for row in rows:
        grouped[row['file_id'], row['actor'], row['author'], row['root_cause'], row['status']].append(row)
    aggregates = [dict(file_id=fid, actor=actor, author=author, root_cause=cause, status=status,
                       intervals=len(group), source_bytes=sum(r['source_bytes'] for r in group),
                       source_chars=sum(r['source_chars'] for r in group))
                  for (fid, actor, author, cause, status), group in sorted(grouped.items())]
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
                 **{k:counts[k] for k in ('PACKED','MAPPED','RETIRED','MISSING','DIRECT_SOURCE','DYNAMIC_CANDIDATE')}, unresolved=counts['OPEN'],
                 effective_bytes=sum(r['source_bytes'] for r in rows), mapped_targets=len({r['target'] for r in rows if r['target']}),
                 open_or_missing_bytes=raw_bytes, source_zlib_bytes=compressed,
                 missing_source_bytes=sum(r['source_bytes'] for r in missing), missing_increment_bytes=None,
                 indexed_declarations=len(records), missing_classification='STATIC',
                 root_causes=dict(Counter(r['root_cause'] for r in rows)),
                 slot_keys=len({(r['actor'], r['author']) for r in rows}),
                 route_keys=len({(r['actor'], r['author'], r['entry']) for r in rows if r['activity_evidence']}),
                 index_bytes=None, v1_upper_bound_bytes=None)
    out.mkdir(parents=True, exist_ok=False)
    write_csv(out / 'sources.csv', OUT_FIELDS, rows)
    write_csv(out / 'missing.csv', MISSING_FIELDS, missing)
    for disposition in ('DIRECT_SOURCE', 'DYNAMIC_CANDIDATE'):
        write_csv(out / (disposition.lower()+'.csv'), OUT_FIELDS,
                  (r for r in rows if r['status'] == disposition))
    for name, output_rows in [('bindings', bindings), ('priority-samples', samples),
                              ('unit-evidence', evidence), ('aggregates', aggregates)]:
        write_csv(out / (name+'.csv'), list(output_rows[0]), output_rows)
    pending = defaultdict(lambda: defaultdict(Counter))
    for r in rows:
        if r['status'] == 'OPEN':
            pending[r['root_cause']][r['author']][r['file_id']] += 1
    with (out / 'NEEDS_HUMAN_REVIEW.md').open('x', encoding='utf-8') as stream:
        print('# W1 · 静态待裁定（按冲突类型、作者和文件聚合）\n', file=stream)
        print('多目标须确认对应作者或映射范围；无调用者默认保留，只有明确授权才可废弃。详见 sources.csv。', file=stream)
        for why, authors in sorted(pending.items()):
            print(f'\n## {why} · {sum(c.total() for c in authors.values())} 段\n', file=stream)
            for author, hits in sorted(authors.items()):
                print(f"- {author or '公共'} · {hits.total()} 段：{', '.join(sorted(hits))}", file=stream)
        if not pending:
            print('无。按 4.981 原作者补编、直编及动态保留均不表示已入包。', file=stream)
    print(json.dumps(stats, ensure_ascii=False, sort_keys=True))
    return 1 if counts['OPEN'] else 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--inputs', type=Path, default=input_root())
    parser.add_argument('--source', type=Path, default=source_root())
    parser.add_argument('--out', type=Path, default=output_root() / 'W1')
    parser.add_argument('--baseline', type=Path, default=BASELINE_DEFAULT)
    args = parser.parse_args()
    try:
        return scan(args)
    except (OSError, UnicodeError, csv.Error, json.JSONDecodeError, ValueError, KeyError, TypeError) as exc:
        print(f'trace_sources: input or ledger error: {exc}', file=sys.stderr)
        return 2


if __name__ == '__main__':
    raise SystemExit(main())
