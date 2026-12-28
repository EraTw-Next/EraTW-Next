"""W3/W4 qualification shared by the publisher, RC assembler and W5 preflights.

The receipt records an offline build. It is never evidence of a player run.
Missing evidence raises Unverified. Invalid bytes or contradictions raise ValueError.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path, PurePosixPath
import stat
import zlib
from zipfile import BadZipFile, ZipFile

from . import launch
from .trace_sources import TABLES, normalize_path

SCHEMA = 'ETWKJ001-full-1'
ORIGINAL = {'erb': [2556, 171746037], 'erh': [45, 48788]}
FROZEN = {name: digest for name, (_, digest) in TABLES.items()}
SCRIPT_MAGIC = (b'ETWKJ001', b'F002AA01')
REQUIRED = frozenset(('native.identity', 'native.etw.f002', 'text/bad-apple.zip'))


class Unverified(ValueError):
    """The requested stage has no complete evidence."""


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def field(report, key):
    require(isinstance(report, dict), 'invalid W3 evidence object')
    if key not in report or report[key] is None:
        raise Unverified(f'missing W3 evidence: {key}')
    return report[key]


def number(report, key):
    value = field(report, key)
    require(type(value) is int and value >= 0, f'invalid W3 count: {key}')
    return value


def digest(path):
    with launch._local(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def fingerprint(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def snapshot(root, d0, sources):
    """D0 gives the physical denominator. Bind every actual compiler input, including tables."""
    from .batch import game_inputs
    manifest = {item.path: item.digest for item in sources}
    actual = {p.relative_to(root).as_posix(): p for p in game_inputs(root)}
    require(len(manifest) == len(sources) and manifest.keys() == actual.keys(), 'source inventory changed')
    paths = [k for k in actual if k.lower().endswith(('.erb', '.erh'))]
    scripts = {normalize_path(k): k for k in paths}
    require(len(paths) == len(scripts) == len(d0) and set(scripts) == {normalize_path(r['path']) for r in d0},
            'D0: physical source set mismatch')
    for row in d0:
        name = scripts[normalize_path(row['path'])]
        if 'sha256' in row:
            require(row['sha256'].lower() == manifest[name], f'D0 source SHA-256 mismatch: {name}')
    sizes = {}
    for kind in ORIGINAL:
        paths = [actual[name] for name in scripts.values() if name.lower().endswith('.' + kind)]
        sizes[kind] = [len(paths), sum(p.stat().st_size for p in paths)]
    require(sizes == ORIGINAL, f'D0: wrong physical denominator: {sizes}')
    return dict(original=sizes, inputTables=FROZEN, inputSha256=fingerprint(manifest), sourceFiles=len(manifest))


def check_source(report, source):
    from .batch import game_inputs
    if not source or not source.is_dir():
        raise Unverified('missing PA_SOURCE')
    source = launch._local(source)
    manifest = {p.relative_to(source).as_posix(): digest(p) for p in game_inputs(source)}
    require(fingerprint(manifest) == field(report, 'inputSha256') and len(manifest) == number(report, 'sourceFiles'),
            'PA_SOURCE changed since compilation')


def check_inputs(report, source, inputs, sources):
    """Rebind a W4 scan to the exact original, frozen inputs and both W1 ledgers."""
    from .trace_sources import validate_tables
    if not source or not inputs or not sources or not sources.is_file():
        raise Unverified('missing PA_SOURCE, INPUT_ROOT or W1 ledger')
    validate_tables(launch._local(inputs))
    require(sources.name == 'sources.csv' and all(digest(sources.with_name(k)) == v
            for k, v in report['w1Ledger'].items()), 'W1 ledger changed since compilation')
    check_source(report, source)


def _scan_identity(scan):
    summary = field(scan, 'summary')
    require(field(scan, 'status') == 'PASS' and field(scan, 'invalid') == []
            and number(summary, 'slots') == number(summary, 'present') == 204
            and number(summary, 'missing') == number(summary, 'invalid') == number(summary, 'author_body_missing') == 0,
            'W4: incomplete author scan')
    return field(field(summary, 'package_identity'), 'packageSha256')


def route_proof(scan):
    """The full selector and argument-root obligations are identical at compilation and signoff."""
    from .scan_routes import DENOMINATOR, _W3_PARAMETER_ROOT_IDS
    if scan.get('status') == 'INPUT_INCOMPLETE':
        raise Unverified(f'W4 inputs incomplete: {scan.get("invalid", [])[:1]}')
    slots = field(scan, 'slots')
    unsigned = [s for s in slots if s['actorNO'] == 159 and s['slot'] == 'M_KOJO_K159']
    roots = field(scan, 'w3_parameter_roots')
    registered = {r['function_id'] for r in roots if r['registration'] == 'REGISTERED' and r['package_target']}
    require(scan['exit_code'] == 0 and scan['denominator']['actual'] == DENOMINATOR
            and scan['denominator']['match'] is True and len(slots) == DENOMINATOR['slots']
            and len(unsigned) == 1 and unsigned[0]['author'] == '' and unsigned[0]['author_kind'] == 'BUILTIN_UNSIGNED'
            and unsigned[0]['display_label'] == '初始剧本' and len(roots) == 35 and registered == _W3_PARAMETER_ROOT_IDS,
            'W4: unresolved selector, author body or parameter route')
    require(scan['input'].get('selector_source') == 'kojo_delta.read_tree' and field(scan, 'tracedIntervals') == 2595
            and field(scan, 'missingIntervals') == [] and field(scan, 'pendingEvents') == [],
            'W4: unresolved original intervals or events')
    return dict(denominator=DENOMINATOR, registered=sorted(registered), slotsSha256=fingerprint(slots),
                eventsSha256=fingerprint(field(scan, 'eventEvidence')),
                packageSha256=_scan_identity(scan))


def check_compilation(report):
    """No eligibility by default, and no dependency on W5 performance or live replay."""
    from .scan_routes import DENOMINATOR, _W3_PARAMETER_ROOT_IDS
    require(field(report, 'schema') == SCHEMA and field(report, 'inputTables') == FROZEN
            and field(report, 'original') == ORIGINAL and number(report, 'sourceFiles') >= 2601, 'W3 input identity')
    ledger = field(report, 'w1Ledger')
    require(isinstance(ledger, dict) and set(ledger) == {'sources.csv', 'missing.csv'}, 'W1 ledger identity')
    for value in (field(report, 'inputSha256'), *ledger.values()):
        require(isinstance(value, str) and launch.DIGEST.fullmatch(value), 'W3 input SHA-256')
    for key in ('syntax', 'conservation', 'validation'):
        state = field(report, key)
        if state in ('needs-review', 'indeterminate'):
            raise Unverified(f'W3 {key}: {state}')
        require(state == 'passed', f'W3 {key} failed')
    for key in ('linked', 'titleBound', 'bootable'):
        require(field(report, key) is True, f'W3 {key} failed')
    for key in ('diagnostics', 'exclusions', 'nonExecutable', 'pendingEvents', 'missingIntervals'):
        require(field(report, key) == [], f'W3 unresolved {key}')
    for key in ('unitFailures', 'compatCandidates'):
        require(field(report, key) == {}, f'W3 unresolved {key}')
    for key in ('firstDiagnostic', 'titleFailure'):
        if key not in report:
            raise Unverified(f'missing W3 evidence: {key}')
        require(report[key] is None, f'W3 unresolved {key}')
    for key in ('blockedUnits', 'w1Intervals', 'excludedIntervals', 'pendingRouteKeys',
                'pendingRouteRawBudget', 'sharedPageReserve'):
        require(number(report, key) == 0, f'W3 unresolved {key}')
    intervals = field(report, 'originalIntervals')
    require(isinstance(intervals, dict) and intervals and all(
        isinstance(counts, dict) and counts and set(counts) <= {'compiled', 'frozen'}
        and all(number(counts, key) > 0 for key in counts) for counts in intervals.values()),
        'W3 blocked or unbound original declaration')
    require(number(report, 'compiledUnits') > 0 and number(report, 'frozenUnits') == 49
            and report['compiledUnits'] + report['frozenUnits'] == number(report, 'units'),
            'W3 physical declaration accounting')
    require(number(report, 'entryCount') == report['compiledUnits'] + number(report, 'compiledRefExtraBlocks')
            + number(report, 'w4FrameShims'), 'W3 core entry count differs from compilation')
    require(number(report, 'tracedIntervals') == 2595 and number(report, 'd6Events') == 123, 'W4 source coverage')
    events = field(report, 'eventEvidence')
    require(isinstance(events, list) and len(events) == 123 and all(isinstance(r, dict) for r in events)
            and {r.get('row') for r in events} == {str(i) for i in range(2, 125)}, 'D6 event ledger')
    tier1 = [e for e in events if e.get('tier') == 'Tier 1']
    require(len(tier1) == 74 and all((e.get('disposition') == 'CALLED' and e.get('callers')) or
                                    (e.get('disposition') == 'ROUTED' and e.get('target')) for e in tier1)
            and sum(e.get('tier') == 'Tier 2' and e.get('disposition') == 'FROZEN_SOURCE' for e in events) == 49,
            'D6 unresolved calls or frozen source')
    require(number(field(report, 'w4Relink'), 'pendingTier1Senders') == 0, 'W4 unresolved senders')
    scan = field(report, 'w4Scan')
    require('firstGap' in scan and scan['firstGap'] is None and _scan_identity(scan) == field(report, 'packageSha256'),
            'W4 scan does not match publication')
    proof = field(report, 'w4')
    require(isinstance(proof, dict) and proof.get('denominator') == DENOMINATOR
            and proof.get('registered') == sorted(_W3_PARAMETER_ROOT_IDS)
            and isinstance(proof.get('slotsSha256'), str) and launch.DIGEST.fullmatch(proof['slotsSha256'])
            and proof.get('eventsSha256') == fingerprint(events)
            and proof.get('packageSha256') == field(report, 'packageSha256'), 'W4 author/route proof')


def budget(report, sidecars, unresolved):
    """Cap the main file separately from the required files deployed with it."""
    from .binary_pack import LIMIT, PARTS

    size = number(report, 'fileBytes')
    require(sum(number(report, k) for k in PARTS) == size, 'script component total differs from fileBytes')
    pending = number(report, 'pendingRouteRawBudget')
    require(pending == sum(number(report, k) for k in
            ('pendingRouteRecordsBytes', 'pendingRouteIndexBytes', 'pendingSymbolBytes')), 'route budget mismatch')
    reserve = number(report, 'sharedPageReserve')
    # New bodies can introduce arbitrary text, code, source rows and dependencies.
    # Only a verified closed graph has no remaining unencoded behaviour.
    if sidecars is None or not REQUIRED <= sidecars.keys():
        unresolved = unresolved or 'required script sidecar sizes unverified'
        sidecars = None
    increment = None if unresolved else pending + reserve
    upper = None if increment is None else size + increment
    side = None if sidecars is None else sum(number(v, 'bytes') for v in sidecars.values())
    total = None if upper is None or side is None else max(size + pending, upper) + side
    accepted = None if total is None else total <= LIMIT
    if size > LIMIT or side is not None and size + side > LIMIT:
        accepted = False
    return dict(pendingKnownBytes=pending+reserve, unencodedBytes=increment, totalUpperBound=upper,
                unknownIncrement=unresolved or None, requiredSidecarBytes=side, scriptUpperBound=total,
                headroomBytes=None if total is None else LIMIT-total, sizeAccepted=accepted)


def validate_archive(path, *, media=False):
    """Reject traversal, ambiguous members and corrupt data without extracting."""
    with ZipFile(path) as archive:
        seen = set()
        for item in archive.infolist():
            name = PurePosixPath(item.filename.replace("\\", "/"))
            require(name.parts and not name.is_absolute() and ".." not in name.parts and ":" not in str(name)
                    and not stat.S_ISLNK(item.external_attr >> 16), f"unsafe archive member: {name}")
            if not item.is_dir():
                key = str(name).casefold()
                require(key not in seen, f"duplicate archive member: {name}")
                if media:
                    require(name.suffix.casefold() not in ('.erb', '.erh', '.erd', '.story', '.etw', '.f002', '.als')
                            and name.suffix.casefold() not in ('.aa', '.asc', '.ans', '.art')
                            and name.name.casefold() not in ('native.identity', 'native.json', 'native.0.json', 'native.1.json')
                            and not key.removeprefix('resources/').startswith('bad/bad_apple'),
                            f'script asset inside media archive: {name}')
                # Reading to EOF checks CRC without extracting untrusted paths.
                with archive.open(item) as stream:
                    if media:
                        require(stream.read(8) not in SCRIPT_MAGIC, f'script data inside media archive: {name}')
                    while stream.read(1 << 20):
                        pass
                seen.add(key)
        require(seen, f"empty archive: {path}")


def stage_resource(path, folder):
    from .binary_pack import LIMIT
    path = launch._local(path)
    require(path.is_file() and path.suffix.lower() == '.zip'
            and not any(p.name.casefold() == path.name.casefold() for p in folder.iterdir())
            and path.name.casefold() != 'bad-apple.zip' and ':' not in path.name and '\\' not in path.name,
            f'invalid or duplicate script archive: {path}')
    with (folder / path.name).open('xb') as target:
        target.write(launch._read(path, limit=LIMIT))


def sidecar_files(package):
    """Names are relative to the script mount, never resolved from a receipt."""
    files = {'native.etw.f002': package.with_name(package.name + '.f002'),
             'native.identity': package.parent / 'native.identity'}
    folder = launch._local(package.parent / 'text')
    if folder.exists():
        require(folder.is_dir(), 'non-directory script resources')
        for path in sorted(folder.iterdir()):
            require(path.is_file() and ':' not in path.name and '\\' not in path.name, 'invalid script resource')
            files['text/' + path.name] = path
    require(len({k.casefold() for k in files}) == len(files), 'duplicate script resource')
    return files


def sidecar_manifest(package, identity):
    from .character_art import validate_f002, validate_frames
    from .binary_pack import LIMIT

    paths = sidecar_files(package)
    result = {}
    for name, path in paths.items():
        if not launch._local(path).is_file():
            raise Unverified(f'missing required script resource: {name}')
        size = path.stat().st_size
        require(0 < size <= LIMIT, f'invalid script resource size: {name}')
        result[name] = dict(bytes=size, sha256=digest(path))
    if REQUIRED - paths.keys():
        raise Unverified(f'missing script resources: {sorted(REQUIRED - paths.keys())}')
    require(launch._read(paths['native.identity']) == launch._wire(identity).encode('ascii'),
            'native.identity mismatch')
    try:
        validate_f002(paths['native.etw.f002'], identity['packageSha256'])
        validate_frames(paths['text/bad-apple.zip'])
        for name, path in paths.items():
            if name.startswith('text/') and name != 'text/bad-apple.zip':
                require(path.suffix.lower() == '.zip', f'unknown script resource: {name}')
                validate_archive(path)
    except (BadZipFile, zlib.error, RuntimeError, EOFError) as exc:
        raise ValueError('corrupt or unsupported script archive') from exc
    return result


def require_formal(report):
    if field(report, 'isolated') is True or field(report, 'publishable') is False:
        raise Unverified('isolated or diagnostic package is not a formal candidate')
    require(report['isolated'] is False and report['publishable'] is True and field(report, 'stage') == 'FORMAL',
            'invalid candidate stage')


def check_receipt(report, identity, layout, sidecars):
    """Recompute eligibility using the re-opened artifact, regardless of its claimed flags."""
    require_formal(report)
    for key, value in identity.items():
        require(field(report, key) == value, f'W3 readback identity mismatch: {key}')
    for key, value in layout.items():
        require(number(report, key) == value, f'W3 layout mismatch: {key}')
    check_compilation(report)
    require(field(report, 'sidecars') == sidecars, 'script sidecar manifest mismatch')
    if field(report, 'sizeAccepted') is not True:
        raise ValueError('W3 size not accepted')
    if 'unknownIncrement' not in report or report['unknownIncrement'] is not None:
        raise Unverified('unknown script increment')
    expected = budget(report, sidecars, None)
    for key, value in expected.items():
        if key not in ('unknownIncrement', 'sizeAccepted'):
            require(number(report, key) == value, f'W3 budget mismatch: {key}')
    require(expected['sizeAccepted'] is True, 'script payload exceeds 171000000 bytes')


def read_report(path):
    if not launch._local(path).is_file():
        raise Unverified('missing formal W3 publication receipt')
    doc = json.loads(launch._read(path).decode('utf-8-sig'), object_pairs_hook=launch._object)
    require(isinstance(doc, dict), 'invalid W3 receipt')
    return doc


def check_files(package, report, identity, layout=None):
    from .binary_verify import PackageView
    if layout is None:
        with package.open('rb') as stream:
            view = PackageView(stream, identity)
            layout = view.layout()
            layout['routeEntries'] = sum(root[7] for root in view.roots)
    sidecars = sidecar_manifest(package, identity)
    check_receipt(report, identity, layout, sidecars)
    return sidecars


def verify_candidate(package: Path, expected_sha256, *, game=None, report_path=None):
    """Verify one W3 package against an independent pin, the receipt and actual CSV authority."""
    from .binary_pack import LIMIT
    from .binary_verify import verify_package

    if not package or not package.is_file():
        raise Unverified('missing formal native.etw')
    package = launch._local(package)
    require(package.name == 'native.etw', 'formal package must be named native.etw')
    if not expected_sha256:
        raise Unverified('missing independent native.etw SHA-256')
    require(isinstance(expected_sha256, str) and launch.DIGEST.fullmatch(expected_sha256), 'invalid independent SHA-256')
    with launch._stable_pack(package):
        require(128 <= package.stat().st_size <= LIMIT, 'PACK_BOUNDS: native.etw size')
        require(digest(package) == expected_sha256, 'PACK_DIGEST: native.etw SHA-256 mismatch')
        receipt = report_path or package.with_name(package.name + '.report.json')
        report = read_report(receipt)
        require_formal(report)
        if not game or not (game / 'CSV').is_dir():
            raise Unverified('missing verified CSV authority (PA_GAME or RC mount)')
        tables = launch._csv(game, binary=True)
        layout = {}
        identity = verify_package(launch._read(package, limit=LIMIT), tables=launch._native_tables(tables),
                                  native=True, layout=layout)
        require(identity['packageSha256'] == expected_sha256, 'PACK_DIGEST: native.etw changed during verification')
        check_files(package, report, identity, layout)
    return report
