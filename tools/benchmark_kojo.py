"""Drive W3 cold pairs and report measured evidence (0 pass, 1 fail, 2 incomplete).

--host-only runs five independent foreground launches of an imported, controlled
PA_NEXT with GODOT_BIN, a CSV-only PA_GAME and PA_OUT. It requires the same
observer (packageSha256=null) but no package. These diagnostic samples never
replace the host side of the paired benchmark.

PA_REF and PA_REV23 must be authorized, isolated local test launchers (absolute
.exe or .py; check <name>_SHA256 when configured). No command lines from data files.
Controlled builds must implement ERATW_W3_MODE=host/full (same launch except
kojo disabled for host). A local observer must acknowledge each REQUEST by
atomically writing ready.json = {request: <echo>, coldId: ..., isolated: true,
kojoEnabled: <bool>} in the announced directory and write observation.json
under ERATW_W3_DATA before exit. It must prove cold conditions anew,
not clear the working set. During full replay it signals steady.begin/end and
waits for W3:steady-started/ended. Workbench output alone is NOT cold evidence.
All *_ticks and interval endpoints are integer ticks on one monotonic clock.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
from fractions import Fraction
from math import ceil

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import launch
from tools.run_player import host_command

_HOST_INPUTS = ('PA_GAME', 'PA_NEXT', 'GODOT_BIN', 'PA_OUT')

_BASELINE = ('title', 'interactive', 'authors', 'reload', 'rotation')
_FINAL = ('title', 'W1', 'W2', 'authors', 'reload', 'rotation', 'day', 'slots')
_REQUIRED = ('PA_GAME', 'PA_BUNDLE', 'PA_NEXT', 'PA_REF', 'PA_REV23', 'GODOT_BIN', 'PA_OUT')
_LIMIT = 171_000_000
_RESIDENT = 314_572_800


def _emit(status, reason, **fields):
    print(json.dumps(dict(status=status, reason=reason, **fields), ensure_ascii=False,
                     allow_nan=False, default=float), flush=True)


def _need(condition, message):
    if not condition:
        raise ValueError(message)


def _ticks(value, minimum=0):
    _need(type(value) is int and value >= minimum, f'invalid tick/count: {value!r}')
    return value


def _digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def _union(intervals):
    total = right = 0
    for start, end in sorted(intervals):
        _need(_ticks(start) < _ticks(end), 'empty or reversed interval')
        total += max(0, end - max(right, start))
        right = max(right, end)
    return total


def _startup(row, base=False):
    hz = _ticks(row['clockHz'], 1)
    _need(row['cold'] is True and row['coldEvidence'] and row['clockId'], 'unproven cold start or clock')
    _need(all(row['background'][k] is not None for k in ('cpu', 'disk', 'sync', 'antivirus')), 'background evidence')
    t = row['ticks']
    start = _ticks(t['process'])
    stages = ('engine', 'resources', 'draw', 'init', 'input')
    if not base:
        stages += ('index', 'boot', 'binding')
    end = max(_ticks(t[key], start) for key in stages)
    _need(end > start, 'empty startup')
    intervals = row['intervals']
    if not base:
        _need({'index', 'boot', 'binding'} <= intervals.keys(), 'incomplete required work')
    spans = []
    for name, ranges in intervals.items():
        _need(name in ('index', 'boot', 'binding', 'prepare', 'wait') and ranges, 'invalid stage')
        for left, right in ranges:
            _need(start <= left < right <= end, 'interval outside startup')
            spans.append((left, right))
    return Fraction(1000 * (end - start), hz), _union(spans)


def _pair(host, full):
    for key in ('entry', 'round', 'clockId', 'clockHz', 'machine', 'configuration', 'packageSha256'):
        _need(host[key] == full[key] and host[key], f'unpaired {key}')
    _need(host['kojoEnabled'] is False and full['kojoEnabled'] is True, 'no empty-host control')
    _need(host['coldId'] != full['coldId'], 'reused cold start')
    t_host, base = _startup(host, True)
    t_full, work = _startup(full)
    for stage in host['intervals']:
        _need(stage in full['intervals'] and host['correspondence'][stage], 'unjustified baseline subtraction')
    _need(work >= base, 'negative net startup')
    hz = full['clockHz']
    kojo = Fraction(1000 * (work - base), hz)
    sentence = _ticks(full['firstSentence'], full['ticks']['process']) - full['ticks']['process']
    return dict(T_host=t_host, T_full=t_full, T_kojo=kojo, U_full=work, U_base=base,
                firstSentenceMs=Fraction(1000 * sentence, hz), B='FAIL' if t_full > 1000 else 'PASS')


def _memory(host, full, cases):
    stable, peak = [], []
    for case in cases:
        left, right = (row['windows'][case] for row in (host, full))
        _need(left['treeDeduplicated'] is True and right['treeDeduplicated'] is True, 'resident tree coverage')
        for key in ('intervalMs', 'stableStart', 'stableStop'):
            _need(left[key] == right[key], 'unpaired resident window: ' + case)
        _ticks(left['intervalMs'], 1)
        first, stop = _ticks(left['stableStart']), _ticks(left['stableStop'])
        a, b = left['residentBytes'], right['residentBytes']
        _need(len(a) == len(b) >= stop >= first + 2, 'empty/truncated resident curve: ' + case)
        delta = [_ticks(y, 1) - _ticks(x, 1) for x, y in zip(a, b)]
        stable.append(max(delta[first:stop]))
        peak.append(max(delta))
    return dict(stableMax=max(stable), peak=max(peak))


def _speed(row):
    events = row['events']
    _need(events and isinstance(row['unreachable'], list), 'empty workload or missing unreachable list')
    hz = _ticks(row['clockHz'], 1)
    net, gross, trace = [], [], []
    for e in events:
        trace.append(tuple(e[k] for k in ('id', 'input', 'trigger', 'output', 'effects')))
        _need(e['id'] and e['trigger'] and e['output'] and all(v is not None for v in trace[-1]), 'empty event evidence')
        elapsed = _ticks(e['elapsed'], 1)
        active = elapsed - _ticks(e['playerWait'])
        _need(active > 0, 'nonpositive active time')
        for part in ('cpu', 'gc', 'decode', 'condition', 'format', 'render'):
            _ticks(e[part])
        net.append(Fraction(1000 * active, hz))
        gross.append(Fraction(1000 * elapsed, hz))
    net.sort()
    gross.sort()
    n = len(events)
    return trace, dict(p50=net[ceil(n*.5)-1], p95=net[ceil(n*.95)-1], throughput=1000*n/sum(net),
                       withWaitP50=gross[ceil(n*.5)-1], withWaitP95=gross[ceil(n*.95)-1])


def _hot(row):
    _need(row['complete'] is True and row['projection_samples_ms'] and
          all(_ticks(row[k]) == 0 for k in ('projection_samples_dropped', 'dropped', 'pattern_history_evictions')),
          'incomplete allocation observation')
    _need({'route.lookup.hit', 'route.parameter-preparation', 'pattern-cache.lookup',
           'pattern-cache.construct'} <= set(row['probePoints']), 'missing probe points')
    _need(_ticks(row['route_hits'], 1) == row['route_preparations'] == row['route_reused'] and
          _ticks(row['constant_requests'], 1) and _ticks(row['steady_misses']) == 0, 'not a steady hit interval')
    _need(_ticks(row['dynamic_changes'], 1) and _ticks(row['route_misses'], 1), 'missing dynamic/miss evidence')
    if row['status'] == 'FAIL' or row['unexpectedStacks'] or row['unclassifiedRouteStacks']:
        return False
    _need(row['status'] == 'PASS' and row['unexpectedStacks'] == [] and row['unclassifiedRouteStacks'] == [],
          'invalid counters')
    return (row['constant_hits'] == row['constant_requests'] and _ticks(row['constant_regex_constructions']) == 0
            and _ticks(row['route_bytes']) == 0 and all(_ticks(row[f'route_{kind}_{suffix}']) == 0
                for kind in ('temp_dictionary', 'temp_array', 'concat_key') for suffix in ('allocations', 'bytes')))


def _run(command, cwd, data, entry, mode, number, stage, cases, digest):
    if mode == 'reference' and os.environ.get(entry+'_SHA256'):
        _need(_digest(Path(command[-1])) == os.environ[entry+'_SHA256'].lower(), 'reference changed')
    data.mkdir()
    request = dict(entry=entry, mode=mode, round=number, stage=stage, cases=cases, packageSha256=digest)
    env = dict(launch.clean_environment(), ERATW_W3_MEASURE='1', ERATW_W3_DATA=str(data), ERATW_W3_MODE=mode,
               ERATW_W3_REQUEST=json.dumps(request), ERATW_W3_SEED=str(4981 if number % 2 else 261127))
    if digest is None:
        for key in ('APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME', 'XDG_CONFIG_HOME', 'XDG_CACHE_HOME'):
            (data / key).mkdir()
            env[key] = str(data / key)
    # No launch unless a controlled local observer has prepared this exact
    # isolated run. Its reply can never specify an executable or arguments.
    _emit('REQUEST', 'awaiting isolated control', command=command, data=str(data), request=request)
    ready = data / 'ready.json'
    deadline = time.monotonic() + 30
    while not ready.is_file() and time.monotonic() < deadline:
        time.sleep(.1)
    _need(ready.is_file(), f'missing controlled {entry}/{mode} observer: {ready}')
    ack = json.loads(ready.read_text(encoding='utf-8-sig'))
    _need(ack['request'] == request and ack['isolated'] is True, 'unconfirmed isolated entry')
    if mode != 'reference':
        _need(ack['kojoEnabled'] is (mode == 'full') and ack['coldId'], 'missing controlled host or cold setup')
    _need(not (data / 'observation.json').exists(), 'stale observation')
    # The controller tails stdout.log for the steady boundary acknowledgments.
    # Capturing into a pipe until exit would deadlock that handshake.
    with (data / 'stdout.log').open('xb') as stdout, (data / 'stderr.log').open('xb') as stderr:
        proc = subprocess.run(command, cwd=cwd, env=env, stdout=stdout, stderr=stderr, timeout=300, check=False)
    _need(proc.returncode == 0, f'{entry}/{mode} exit={proc.returncode}; see {data}')
    row = json.loads((data / 'observation.json').read_text(encoding='utf-8-sig'))
    _need(row['schema'] == 'w3-launch-v1' and all(row[k] == v for k, v in request.items()) and
          row['isolated'] is True and row['lost'] == 0, 'missing/misbound observation')
    if mode != 'reference':
        _need(row['coldId'] == ack['coldId'] and row['kojoEnabled'] is ack['kojoEnabled'], 'control mismatch')
    _emit('RAW', 'observer', sample=row)
    if mode == 'full':
        samples = []
        for line in (data / 'stdout.log').read_text(encoding='utf-8', errors='replace').splitlines():
            if not line.startswith('{'):
                continue
            try:
                sample = json.loads(line)
            except json.JSONDecodeError:
                continue
            if isinstance(sample, dict) and sample.get('schema') == 'w3-host-observation-v1':
                samples.append(sample)
        _need(len(samples) == 1, 'expected exactly one Workbench measurement')
        row['hot'] = samples[0]
        _emit('RAW', 'hot path', sample=row['hot'])
    return row


def _host_only(paths, output):
    project = paths['PA_NEXT']
    for name in ('project.godot', 'Next/NextWorkbench.tscn', '.godot/mono/temp/bin/Debug/gemuera-c#.dll'):
        _need((project / name).is_file(), f'missing prebuilt PA_NEXT/{name}')
    _need((project / '.godot/imported').is_dir(), 'missing Godot import cache in PA_NEXT')
    tables = launch._csv(launch._local(paths['PA_GAME']))
    output.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix='host-', dir=output))
    times, slow, cold_ids = [], [], set()
    machine = None
    for number in range(1, 6):
        data = run / f'host-{number}'
        # Match the normal session layout without staging a package or loading ERB.
        game = run / f'game-{number}'
        (game / 'ERB').mkdir(parents=True)
        for name, content in tables.items():
            path = game / 'CSV' / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(content)
        command = host_command(project, str(paths['GODOT_BIN']), game, [], ['--next-control=' + str(data / 'control')])
        row = _run(command, project, data, 'developer', 'host', number, 'baseline', ['title'], None)
        _need(row['kojoEnabled'] is False, 'expected empty host')
        _need(row['coldId'] and row['coldId'] not in cold_ids, 'missing or repeated cold proof')
        cold_ids.add(row['coldId'])
        identity = (row['machine'], row['configuration'], row['clockHz'], row['clockId'])
        _need(all(identity) and machine in (None, identity), 'machine, configuration or clock drift')
        machine = identity
        elapsed, _ = _startup(row, base=True)
        times.append(elapsed)
        _emit('HOST', f'developer-{number}', T_host=elapsed, over650=elapsed > 650)
        if elapsed > 650:
            slow.append(number)
            _emit('OPTIMIZE_HOST', f'developer-{number}', stages=row['ticks'], cause=row.get('hostCause'),
                  rerun=[sys.executable, '-B', '-X', 'utf8', str(Path(__file__).resolve()), '--host-only'])
    _emit('HOST_ONLY', 'unpaired diagnostic', paired='UNVERIFIED', T_host=times, over650=slow, data=str(run))
    return 0


def _measure(root, paths, package, stage, cases, output):
    game, bundle, project = (paths[k] for k in ('PA_GAME', 'PA_BUNDLE', 'PA_NEXT'))
    mounted = bundle / 'mount/n01/native.etw'
    dll = Path('.godot/mono/temp/bin/Debug/gemuera-c#.dll')
    _need(_digest(project / dll) == _digest(bundle / 'host' / dll), 'different prebuilt hosts')
    _need(_digest(paths['GODOT_BIN']) == _digest(bundle / 'engine/Godot_v4.7-stable_mono_win64.exe'),
          'different Godot builds')
    launch._csv(launch._local(game))
    _need(package.suffix.lower() == '.etw', 'not a binary candidate')
    with package.open('rb') as stream:
        _need(stream.read(8) == b'ETWKJ001', 'not ETWKJ001')
    digest = _digest(package)
    size = package.stat().st_size
    if _digest(mounted) != digest or size > _LIMIT:
        _emit('FAIL', 'candidate mismatch or package over limit', fileBytes=size)
        return 1
    report = json.loads(package.with_name(package.name + '.report.json').read_text(encoding='utf-8-sig'))
    if report.get('packageSha256', digest) != digest:
        _emit('FAIL', 'package report SHA-256 mismatch')
        return 1
    parts = {k: _ticks(report[k]) for k in ('coreBytes', 'compatBytes', 'textBytes', 'indexBytes', 'metadataBytes')}
    _need(report['fileBytes'] == size == sum(parts.values()) and report['bootable'] is True, 'layout mismatch')
    _emit('RAW', 'layout', **parts, fileBytes=size, pendingRouteRawBudget=report['pendingRouteRawBudget'],
          totalUpperBound=report['totalUpperBound'], unknownIncrement=report.get('unknownIncrement'))
    failures, gaps = [], []
    bound = report['totalUpperBound']
    if size + _ticks(report['pendingRouteRawBudget']) > _LIMIT or bound is not None and _ticks(bound, size) > _LIMIT:
        _emit('FAIL', 'total size including missing work exceeds budget')
        return 1
    if bound is None:
        gaps.append('unbounded increment')
    refs = {}
    for name in ('PA_REF', 'PA_REV23'):
        path = paths[name]
        _need(path.suffix.lower() in ('.exe', '.py') and not path.is_symlink(),
              'invalid authorized test entry: ' + name)
        if os.environ.get(name+'_SHA256'):
            _need(_digest(path) == os.environ[name+'_SHA256'].lower(), 'reference changed: ' + name)
        refs[name] = ([sys.executable, '-B', '-X', 'utf8'] if path.suffix.lower() == '.py' else []) + [str(path)]
    output.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix='pairs-', dir=output))
    cold_ids, slow = set(), []
    machine = None
    speeds = {k: [] for k in ('developer', 'mounted', *refs)}
    for entry in ('developer', 'mounted'):
        times = []
        for number in range(1, 6):
            pair = []
            for mode in ('host', 'full'):
                data = run / f'{entry}-{number}-{mode}'
                if entry == 'developer':
                    command = [sys.executable, '-B', '-X', 'utf8', str(root / 'tools/run_player.py'), '--upstream', str(project),
                               '--game', str(game), '--n01-pack', str(package), '--n01-save-root', str(data/'saves'),
                               '--control', str(data/'control')]
                else:
                    command = [sys.executable, '-B', '-X', 'utf8', str(root / 'tools/run_mounted_trial.py'), '--bundle', str(bundle),
                               '--data-root', str(data/'player')]
                row = _run(command, root, data, entry, mode, number, stage, cases, digest)
                _need(row['coldId'] and row['coldId'] not in cold_ids, 'missing or repeated cold proof')
                identity = (row['machine'], row['configuration'], row['clockHz'], row['clockId'])
                if machine is None:
                    machine = identity
                _need(machine == identity, 'machine, configuration or clock drift')
                cold_ids.add(row['coldId'])
                pair.append(row)
            host, full = pair
            timing = _pair(host, full)
            times.append(timing['T_kojo'])
            label = f'{entry}-{number}'
            _emit('PAIR', label, **timing)
            if times[-1] > 350 and not (full.get('diskAttribution') or full.get('osAttribution')):
                gaps.append(label + ': no OS/disk attribution')
            if timing['T_host'] > 650:
                _emit('OPTIMIZE_HOST', label, stages=host['ticks'], cause=host.get('hostCause'),
                      rerun=[sys.executable, *sys.argv])
            if timing['B'] == 'FAIL':
                slow.append(label)
                if timing['T_host'] <= 650:
                    failures.append(label + ': B')
                elif not host.get('hostCause') or not full.get('hostCauseEvidence') or full.get('hostCause') != host['hostCause']:
                    gaps.append(label + ': missing B attribution')
            memory = _memory(host, full, cases)
            _emit('RESIDENT', label, **memory)
            if memory['stableMax'] > _RESIDENT:
                failures.append(label + ': resident')
            if not _hot(full['hot']) or _ticks(full['legacyFallbacks']) or _ticks(full['stringReinterpretations']):
                failures.append(label + ': hot')
            _need(full['crossAuthorReentry'] and full['warmInputs'] == full['steadyInputs'] and full['steadyInputs'],
                  'no cross-author or repeated workload evidence')
            extra = _ticks(full['requiredSidecarBytes'])
            if max(size + report['pendingRouteRawBudget'], bound or size) + extra > _LIMIT:
                failures.append(label + ': sidecars')
            trace, stats = _speed(full)
            speeds[entry].append(stats)
            _emit('SPEED', label, **stats)
            for name, command in refs.items():
                ref = _run(command, run, run / f'{label}-{name}', name, 'reference', number, stage, cases, digest)
                other, metrics = _speed(ref)
                matched = (trace == other and full['rngBeforeFirstDraw'] and full['machine'] == ref['machine'] and
                           full['rngBeforeFirstDraw']['seed'] == (4981 if number % 2 else 261127) and
                           full['rngBeforeFirstDraw'] == ref['rngBeforeFirstDraw'])
                _emit('SPEED', name, pair=label, workloadMatched=bool(matched), **metrics)
                _need(matched, 'reference workload or RNG mismatch')
                speeds[name].append(metrics)
        times.sort()
        passed = times[3] <= 350 and times[4] <= 400
        _emit('PASS' if passed else 'FAIL', 'A: ' + entry, x4=times[3], x5=times[4])
        if not passed:
            failures.append(entry + ': A')
    # Conservative separation: even the slowest candidate must beat the
    # fastest matched original. rev23 is reported, not the speed baseline.
    for name in ('developer', 'mounted'):
        for key in ('p50', 'p95', 'throughput'):
            sign = -1 if key == 'throughput' else 1
            candidate = [s[key] for s in speeds[name]]
            original = [s[key] for s in speeds['PA_REF']]
            _emit('RANGE', key, entry=name, candidate=[min(candidate), max(candidate)],
                  original=[min(original), max(original)],
                  worstRatio=min(candidate)/max(original) if sign < 0 else min(original)/max(candidate))
            if max(sign*v for v in candidate) >= min(sign*v for v in original):
                failures.append(name + ': no separation ' + key)
    code = 1 if failures else 2 if gaps else 0
    _emit(('PASS', 'FAIL', 'MEASURE_INVALID')[code], 'container', failures=failures, missing=gaps,
          B='FAIL' if slow else 'PASS', B_failed=slow, B_exempt=bool(slow) and code == 0, data=str(run))
    return code


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    selection = parser.add_mutually_exclusive_group(required=True)
    selection.add_argument('--package', type=Path)
    selection.add_argument('--host-only', action='store_true', help='five unpaired controlled T_host samples')
    parser.add_argument('--stage', choices=('baseline', 'final'))
    parser.add_argument('--case', action='append')
    args = parser.parse_args(argv)
    if args.host_only:
        if args.stage == 'final' or args.case:
            parser.error('--host-only accepts only the baseline stage without --case')
        args.stage = 'baseline'
    elif not args.stage:
        parser.error('--package requires --stage')
    cases = list(_BASELINE if args.stage == 'baseline' else _FINAL)
    if args.case:
        if args.stage != 'final' or len(set(args.case)) != 8 or len(args.case) != 8 or not all(c.strip() for c in args.case):
            parser.error('only final accepts eight distinct cases')
        cases = args.case
    required = _HOST_INPUTS if args.host_only else _REQUIRED
    missing = [k for k in required if not os.environ.get(k)]
    if args.package and not args.package.is_file():
        missing.append(str(args.package))
    if missing:
        _emit('MEASURE_INVALID', 'missing authorized local inputs', missing=missing)
        return 2
    try:
        paths = {k: Path(os.environ[k]).expanduser() for k in required}
        for name, path in paths.items():
            _need(path.is_absolute() and not str(path).startswith(('\\\\', '//')), 'absolute local path required: '+name)
            if name != 'PA_OUT':
                _need(path.is_file() if name in ('GODOT_BIN', 'PA_REF', 'PA_REV23') else path.is_dir(), 'missing '+name)
        out = paths['PA_OUT'] / ('W3' if args.stage == 'baseline' else 'W5/final')
        for name in ('PA_GAME', 'PA_NEXT', 'PA_BUNDLE', 'PA_SOURCE'):
            if os.getenv(name):
                _need(not out.resolve().is_relative_to(Path(os.environ[name]).resolve()), 'output inside ' + name)
        if args.host_only:
            return _host_only(paths, out)
        return _measure(Path(__file__).resolve().parents[1], paths, args.package.resolve(strict=True), args.stage, cases, out)
    except (ValueError, TypeError, KeyError, AttributeError, OSError, subprocess.TimeoutExpired) as exc:
        _emit('MEASURE_INVALID', 'missing or invalid observation; do not replace this round', detail=str(exc))
        return 2


if __name__ == '__main__':
    raise SystemExit(main())
