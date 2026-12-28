"""R2 acceptance: two original inputs, one production loader, real native cold saves.

Run as python -m tools.ci.n01_runtime --upstream .local/host-c --godot <Godot Mono>.
Only --packs-only stops at the compiler boundary. No private game or profile inputs.
"""
from __future__ import annotations

import argparse
from contextlib import contextmanager
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

from tools import run_player
from tools.modern_entry import verify_modern_entries
from tools.n01 import launch
from tools.native_client import NativeClient

ROOT = run_player.ROOT
FIXTURE = ROOT / 'tests/fixtures/n01_runtime'


def check(condition, message):
    if not condition:
        raise AssertionError(message)


def compile_pair(folder: Path) -> list[Path]:
    outputs = []
    for kind in ('story', 'erb'):
        output = folder / (kind + '.json')
        source = FIXTURE / kind
        before = (source / ('garden.' + kind)).read_bytes()
        subprocess.run([sys.executable, '-B', '-m', 'tools.n01.pack', str(source), str(output),
                        *(['--drafts'] if kind == 'story' else [])], cwd=ROOT,
                       env=launch.clean_environment(), check=True)
        check((source / ('garden.' + kind)).read_bytes() == before, 'Author input changed')
        raw = output.read_bytes()
        launch._check_pack(raw)
        units = json.loads(raw)['units']
        # Verify each probe exercises the native contract. Helpers and lowering may differ.
        check(sum(u['name'].upper() == 'SYSTEM_LOADEND' for u in units) == 1,
              f'{kind}: missing or ambiguous load hook')
        kinds = {op['kind'] for unit in units for op in unit['ops']}
        check({'save', 'load', 'input-int', 'wait', 'call'} <= kinds, f'{kind}: incomplete exercise')
        outputs.append(output)
    return outputs


@contextmanager
def native(project, godot, folder, game, env, watch=None, *, bad_digest=False):
    verify_modern_entries(project)
    endpoint, log = folder / 'endpoint.json', folder / 'host.log'
    options = ['--next-control=' + str(endpoint)]
    if watch:
        options.append('--next-watch=' + str(watch))
    command = run_player.host_command(project, godot, game, ['--headless'], options)
    with log.open('xb') as stream:
        process = subprocess.Popen(command, cwd=project, env=env, stdout=stream, stderr=subprocess.STDOUT)
    client = None
    try:
        deadline = time.monotonic() + 30
        while process.poll() is None and not endpoint.exists():
            if time.monotonic() >= deadline:
                raise TimeoutError('No native control endpoint')
            time.sleep(.04)
        if endpoint.exists() and process.poll() is None:
            client = NativeClient(endpoint)
        check(client is not None or bad_digest, 'Native host stopped before control started')
        yield process, client
        if process.poll() is None and client is not None:
            try:
                client.request('close')
            except OSError:
                pass  # Never retry an uncertain delivery; require actual exit below.
        code = process.wait(timeout=20)
        lines = log.read_text(encoding='utf-8', errors='replace').splitlines()
        if bad_digest:
            check(any('n01' in s.lower() and any(x in s.lower() for x in ('hash', 'digest', 'sha256', 'sha-256'))
                      for s in lines) and code != 0, 'Missing explicit native digest rejection')
        else:
            markers = [json.loads(s.split(':PASS ', 1)[1]) for s in lines if s.startswith('ERATW_NATIVE_SHUTDOWN:PASS ')]
            check(code == 0 and len(markers) == 1 and all(markers[0].get(k) is True for k in
                  ('nativeStopped', 'processingStopped', 'readerReleased')), 'Native shutdown failed')
            check(not any(s.lstrip().lower().startswith(('error:', 'script error:', 'unhandled exception'))
                          for s in lines), 'Native host emitted errors')
    finally:
        if process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=8)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=8)


def wait(host, text, kind, value=None, previous=None, *, legacy_function=None, loaded_slot=None):
    process, client = host
    deadline = time.monotonic() + 20
    while time.monotonic() < deadline:
        check(process.poll() is None, 'Native host exited')
        frame = client.observe().get('frame')
        if frame:
            check(not frame.get('Error') and not frame.get('Ended'), 'Native failure before ' + text)
            if frame['RequestId'] >= 0 and (previous is None or frame['RequestId'] != previous['RequestId']):
                check(frame['InputType'] == kind, 'Unexpected wait at ' + text)
                if legacy_function is not None:
                    check(frame['FunctionName'] == legacy_function, 'Unexpected legacy entry at ' + text)
                check(sum(line.count(text) for line in frame['Lines']) == 1, 'Missing/duplicate ' + text)
                if value is not None:
                    values = frame['World']['Values']
                    check(len(values) == 1 and values[0]['Key'] == 'garden' and values[0]['Available']
                          and values[0]['Value'] == value,
                          'Unexpected observed FLAG:7 at ' + text)
                if previous:
                    receipt = frame['Receipt']
                    if loaded_slot is not None:
                        # Native load retires pre-load receipts and advances the load epoch.
                        check(frame['SessionId'] == previous['SessionId']
                              and frame['LoadEpoch'] == previous['LoadEpoch'] + 1
                              and frame['LastLoadedSlot'] == loaded_slot and receipt is None,
                              'Wrong load boundary')
                    else:
                        check(frame['SessionId'] == previous['SessionId'] and receipt
                              and receipt['Outcome'] == 'handled' and all(receipt[k] == previous[k]
                              for k in ('SessionId', 'RequestId', 'Revision')), 'Missing consumption receipt')
                return frame
        time.sleep(.02)
    raise TimeoutError('Did not reach ' + text)


def send(host, frame, value):
    check(host[1].submit(frame, value).get('queued') is True, 'Native input not queued')


def exercise(host, load):
    # Compare player-visible waits and outcomes, excluding per-run IDs and source locations.
    trace = []

    def step(text, kind, value, previous=None, *, branch=None, loaded_slot=None):
        frame = wait(host, text, kind, value, previous, loaded_slot=loaded_slot)
        # Lines can retain earlier output. Verify only this step's ordered fixture events.
        events = re.findall(r'GARDEN_TITLE|(?:PLANTED|RETURNED|RESTORED|MORNING|SPROUT)(?::[+-]?\d+)+',
                            '\n'.join(frame['Lines']))
        expected = [branch, text] if branch else [text]
        check(events[-len(expected):] == expected and all(events.count(e) == 1 for e in expected),
              f'Wrong branch, order or output at {text}: {events}')
        choices = tuple((c['Label'], c['Value']) for c in frame['Choices'])
        trace.append((frame['InputType'], frame['TimeoutMs'], choices, frame['World']['Values']))
        return frame

    title = step('GARDEN_TITLE', 'IntValue', 0)
    send(host, title, '2' if load else '1')
    previous = title
    if not load:
        previous = step('PLANTED:1', 'EnterKey', 1, title)
        check(host[1].submit(title, '1').get('queued') is False, 'Stale input accepted')
        send(host, previous, '')
    marker = 'RESTORED:1' if load else 'RETURNED:7:1'
    ready = step('MORNING:1', 'IntValue', 1, previous, branch=marker,
                 loaded_slot=0 if load else None)
    if load:
        check(host[1].submit(title, '2').get('queued') is False, 'Stale pre-load input accepted')
    lines = '\n'.join(ready['Lines'])
    check(('RETURNED:' if load else 'RESTORED:') not in lines, 'Mixed new and restored branches')
    if load:
        check('PLANTED:' not in lines, 'Replayed planting on load')
    send(host, ready, '3')
    step('SPROUT:2', 'EnterKey', 2, ready)
    return title['SessionId'], trace


def run(project, godot, folder, outputs):
    # Use only the project's authored non-script fixture, never a user's game.
    base = folder / 'base'
    (base / 'CSV').mkdir(parents=True)
    legacy = project / 'Next/fixture'
    shutil.copyfile(legacy / 'CSV/GAMEBASE.CSV', base / 'CSV/GAMEBASE.CSV')
    watch = folder / 'watch.json'
    watch.write_text('[{"Key":"garden","Variable":"FLAG","Indices":[7]}]', encoding='utf-8')
    store = folder / 'store'
    vaults = []
    sessions = set()
    reference = {}
    for output in outputs:
        for load in (False, True):
            with launch.prepare(base, output, store) as selected:
                selected.verify()
                check(not any(p.suffix.lower() in {'.erb', '.erh', '.story'} for p in selected.game.rglob('*')),
                      'Source script inside launch root')
                check(bool(launch._slots(selected.game)) == load, 'Unexpected initial slot set')
                with native(project, godot, selected.game.parent, selected.game, selected.env, watch) as host:
                    identity, result = exercise(host, load)
                    check(identity not in sessions, 'Session reused across processes')
                    sessions.add(identity)
                    if load in reference:
                        check(result == reference[load], f'{output.stem}: native interaction diverged (load={load})')
                    else:
                        reference[load] = result
                slots = launch._slots(selected.game)
                check(len(slots) == 1 and Path(next(iter(slots))).name == 'save00.sav', 'Missing native slot 0')
                if load:
                    check(result[-2:] == expected and slots == saved, 'Cold next action diverged or rewrote slot')
                else:
                    expected, saved = result[-2:], slots
                    vaults.append(selected.vault)
                selected.publish()
    check(vaults[0] != vaults[1], 'Different source packs shared a save partition')
    # Copy an actual original-fixture save generation across pack identities.
    wrong = folder / 'wrong'
    with launch.prepare(base, outputs[1], wrong) as target:
        foreign_vault = target.vault
    shutil.copytree(vaults[0], foreign_vault)
    try:
        with launch.prepare(base, outputs[1], wrong):
            raise AssertionError('Foreign native save admitted')
    except ValueError as error:
        check('Foreign' in str(error), 'Unexpected rejection of foreign save')
    with launch.prepare(base, outputs[0], store) as selected:
        env = dict(selected.env, ERATW_N01_SHA256='0' * 64)
        with native(project, godot, selected.game.parent, selected.game, env, watch, bad_digest=True) as host:
            if host[1] is not None:
                host[0].wait(timeout=12)  # A bad digest must not offer a playable session.
    # Independent legacy control. Only these four publicly authored files may enter it.
    old = folder / 'old'
    for name in ('CSV/GAMEBASE.CSV', 'ERB/MAIN.ERB', 'resources/NEXT_DUPLICATES.csv', 'resources/probe.png'):
        (old / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(legacy / name, old / name)
    env = launch.clean_environment()
    for key in ('APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME', 'XDG_CONFIG_HOME', 'XDG_CACHE_HOME'):
        (folder / key).mkdir()
        env[key] = str(folder / key)
    with native(project, godot, folder, old, env) as host:
        ready = wait(host, 'NEXT_READY', 'IntValue', legacy_function='NEXT_MENU')
        send(host, ready, '10')
        wait(host, 'NEXT_STATE:10:', 'IntValue', previous=ready, legacy_function='NEXT_MENU')
    print('N01_RUNTIME:PASS two packs, four fresh sessions, cold restore, foreign save, digest rejection, legacy')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--upstream', type=Path)
    parser.add_argument('--godot', default=os.environ.get('GODOT_BIN'))
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--packs-only', action='store_true')
    mode.add_argument('--prepared-host', action='store_true',
                      help='Reuse the host already built and imported from this checkout in the same CI job.')
    args = parser.parse_args()
    if not args.packs_only and (not args.upstream or not args.godot or not shutil.which(args.godot)):
        parser.error('Supply --upstream and a trusted Godot Mono via --godot or GODOT_BIN')
    if not (ROOT / 'tools/n01/pack.py').is_file():
        parser.error('N01 native pack compiler is unavailable')
    with tempfile.TemporaryDirectory(prefix='n01-original-') as tmp:
        folder = Path(tmp)
        outputs = compile_pair(folder)
        if args.packs_only:
            print('N01_PACK_PAIR:PASS (no host)')
            return
        project = args.upstream.resolve(strict=True)
        with launch.exclusive(project / '.next-player.lock'):
            if not args.prepared_host:
                run_player.build_host(project, shutil.which(args.godot), 'dotnet', native_pack=True)
            run(project, shutil.which(args.godot), folder, outputs)


if __name__ == '__main__':
    main()
