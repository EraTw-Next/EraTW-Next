"""Local, two-pass comparison of reviewed self-contained kojo blocks.

The private cases file contains [selector, initial RESULT:1, event, integer
actuals] rows and any statically called helpers. It contains no expected output.
Use a new run directory on each attempt. Never launch the reference game.
"""
from __future__ import annotations

import argparse
from collections import defaultdict
from dataclasses import replace
import json
from pathlib import Path
import re
import shutil
import time

from tools.ci.n01_runtime import check, native, send
from . import launch
from .batch import Profile
from .kojo_candidate import KojoSession, _read
from .pack import _pack
from .kojo_delta import digest


def _blocks(root, rows):
    # Preserve original line numbers, including comments and blank lines within
    # a block. Never load unrelated startup scripts, macros, resources or saves.
    grouped = defaultdict(list)
    for row in rows:
        grouped[row['path']].append(row)
    for path, group in grouped.items():
        lines = _read(root, path).decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
        view = []
        for row in sorted(group, key=lambda r: r['line']):
            start = row['line'] - 1
            block = lines[start:row['end']]
            check(start >= len(view) and digest(block) == row['raw_hash'], 'Changed or overlapping block')
            view.extend([''] * (start - len(view)))
            view.extend(block)
        yield path, '\n'.join(view)


def _input(folder):
    cases = json.loads((folder / 'cases.json').read_bytes())
    scenarios = cases['scenarios']
    names = set(cases['helpers'])
    for selector, bits, event, args in scenarios:
        check(re.fullmatch(r'M_KOJO_K\d+(?:_\d+)?', selector) and type(bits) is int and
              all(type(x) is int for x in args), 'Unexpected case input')
        names.add(selector)
        if event:
            names.add(event)
    inventory = json.loads((folder.parent / 'inventory.json').read_bytes())
    selected = [r for r in inventory['new'] if r['name'] in names]
    index = {r['name']: r for r in selected}
    check(len(selected) == len(index) == len(names) and all(not r['conflict'] and
          r['status'] != 'ambiguous' for r in selected), 'Non-unique input')
    prior = {(r['old_path'], r['old_line']) for r in selected if r['old_path']}
    before = [r for r in inventory['old'] if (r['path'], r['line']) in prior]
    check(len(before) == len(prior), 'Missing old block')
    driver = ['@SYSTEM_TITLE']
    states = cases.get('first_use')
    if states is not None:
        check(len(states) == len(scenarios), 'Missing first-use inputs')
        driver.extend(['ADDCHARA 0', 'ADDCHARA 1', 'ADDCHARA 2', 'MASTER = 0'])
    for i, (selector, bits, event, args) in enumerate(scenarios):
        who = index[selector]
        num = who['actor']
        suffix = selector.removeprefix(f'M_KOJO_K{num}')
        driver.extend([f'PRINTL KB_BEGIN_{i}', f'LOCAL:8 = {num}', 'RESULTS:0 =', 'RESULTS:1 =',
                       'RESULTS:2 =', 'RESULT = -91', f'RESULT:1 = {bits}',
                       'TRYCALLFORM M_KOJO_K{LOCAL:8}' + suffix,
                       'PRINTFORML KB_REG:{RESULT}:{RESULT:1}:%RESULTS:0%:%RESULTS:1%:%RESULTS:2%'])
        if states is not None:
            target_id, command, gate, flag = states[i]
            check(target_id in (1, 2) and all(type(x) is int for x in states[i]), 'Bad state')
            driver.extend([f'TARGET = {target_id}', f'SELECTCOM = {command}',
                           f'TFLAG:193 = {gate}', f'FLAG:70 = {flag}'])
        if event:
            target = index[event]
            check((target['actor'], target['author']) == (num, who['author']) and
                  re.fullmatch(r'M_KOJO_\w+', target['key']), 'Mismatched owner')
            form = target['key'].replace('M_KOJO_', 'M_KOJO%RESULTS%_', 1)
            form = form.replace(f'_K{num}_', '_K{LOCAL:8}_', 1)
            actuals = '(' + ','.join(map(str, args)) + ')' if args else ''
            driver.extend(['RESULT = -91', 'TRYCALLFORM ' + form + actuals])
        driver.append('PRINTFORML KB_RET:{RESULT}:{RESULT:1}')
        if states is not None:
            driver.append('PRINTFORML KB_KEYS:%CSTR:1:0%|%CSTR:2:0%')
        driver.append('INPUT')
    driver.append('RETURN 0')
    return {'new': selected, 'old': before, 'first_use': states is not None}, '\n'.join(driver), len(scenarios)


def _first_use(game, source, traditional):
    # Keep each runtime's actual helper: 4.981 goes through the set functions,
    # v17 has the direct CSTR implementation. No modelled values or test stub.
    fixtures = Path(__file__).resolve().parents[2] / 'tests/fixtures/region_native'
    for name in ('Chara0.csv', 'Chara1.csv', 'Chara2.csv'):
        shutil.copyfile(fixtures / name, game / 'CSV' / name)
    (game / 'CSV/CSTR.csv').write_text('0,FIRSTTIME\n', encoding='utf-8-sig')
    helpers = {'COMMON.ERB': ['FIRSTTIME']}
    if traditional:
        # The fixture otherwise silently inherits the engine default (off).
        # Bring only the verified argument policy, never the player's other settings.
        policy = 'AUTO TOSTR CONVERSION FOR USER FUNCTION ARGUMENTS:'
        rows = (source / 'emuera.config').read_text('utf-8-sig').splitlines()
        active = [s for s in rows if s.startswith(policy)]
        check(active == [policy + 'YES'], 'Unconfirmed reference argument conversion')
        (game / 'emuera.config').write_text(active[0] + '\n', encoding='utf-8-sig')
        helpers['COMMON.ERB'].append('COND_STR')
        helpers['魔改内容/Misc.ERB'] = ['SET_UPDATECHECK', 'GET_REF_VARNAME', 'SPLIT_F']
    blocks = []
    for path, labels in helpers.items():
        file = source / 'ERB' / path
        check(file.resolve(strict=True) == file, 'Linked helper source')
        text = file.read_text('utf-8-sig')
        for name in labels:
            found = re.findall(rf'(?ms)^@{name}\b.*?(?=^@|\Z)', text)
            check(len(found) == 1, f'Missing or ambiguous {name}')
            blocks.append(found[0])
    (game / 'ERB/COMMON.ERB').write_text('\n'.join(blocks), encoding='utf-8-sig')


def _stage(project, game, driver, source, rows):
    (game / 'CSV').mkdir(parents=True)
    shutil.copyfile(project / 'Next/fixture/CSV/GAMEBASE.CSV', game / 'CSV/GAMEBASE.CSV')
    (game / 'ERB').mkdir()
    (game / 'ERB/MAIN.ERB').write_text(driver, encoding='utf-8-sig')
    for path, text in _blocks(source, rows):
        dest = game / path
        dest.parent.mkdir(exist_ok=True, parents=True)
        dest.write_text(text, encoding='utf-8-sig')


def _observe(host, count):
    process, client = host
    previous = None
    traces = []
    for i in range(count):
        frames = []
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            check(process.poll() is None, 'Premature exit')
            frame = client.observe().get('frame')
            if frame:
                check(not frame.get('Error') and not frame.get('Ended'), f'VM failed at {i}')
            if not frame or frame['RequestId'] < 0 or frame['RequestId'] == previous:
                time.sleep(.025)
                continue
            marker = f'KB_BEGIN_{i}'
            lines = frame['Lines']
            check(marker in lines, f'Missing case boundary at {i}')
            visible = lines[lines.index(marker) + 1:]
            check(any(s.startswith('KB_REG:1:') for s in visible), f'Selector not executed at {i}')
            kind = frame['InputType']
            check(kind in ('IntValue', 'EnterKey') and len(frames) < 32, 'Unexpected input')
            frames.append(dict(kind=kind, lines=visible, function=frame['FunctionName']))
            previous = frame['RequestId']
            if kind == 'IntValue':
                check(any(s.startswith('KB_RET:') for s in visible), f'Missing result at {i}')
                if i + 1 < count:
                    send(host, frame, '0')
                traces.append(frames)
                break
            send(host, frame, '')
        else:
            raise TimeoutError(f'Case {i} did not finish')
    return traces


def _candidate(old, new, inventory, game, out):
    session = KojoSession(old, new, inventory, None, 2_000_000)
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')
    build = session.build(game, profile, native=True)
    expected = {r['name'].casefold() for r in inventory['new'] if r['kind'] == 'event'}
    missing = expected - session.selected
    check(not missing, f'Unselected events: {[(n, session.reasons.get(n)) for n in missing]}')
    issues = [(u.name, i.code, i.at.line) for group in build.files.values() for u in group for i in u.issues]
    check(not issues, f'Binding rejected: {issues[:8]}')
    output = out / 'probe.json'
    output.write_bytes(_pack(build))
    return output


def _compare(project, godot, out, output, game, expected):
    # Never include the discarded old ERB blocks in the native runtime.
    base = out / 'tables'
    shutil.copytree(game / 'CSV', base / 'CSV')
    count = len(expected)
    with launch.prepare(base, output, out / 'store') as staged:
        staged.verify()
        check(not any(f.suffix.lower() in ('.erb', '.erh', '.story', '.sav')
                      for f in staged.game.rglob('*')), 'Scripts or saves leaked into N01')
        with native(project, str(godot), out, staged.game, staged.env) as host:
            frames = _observe(host, count)
    different = [i for i, (a, b) in enumerate(zip(expected, frames, strict=True)) if a != b]
    if different:
        (out / 'mismatch.json').write_text(json.dumps(frames, ensure_ascii=False), encoding='utf-8')
        raise AssertionError(f'Different observable frames in cases {different}')
    return frames


def run(mode, project, godot, old, new, folder, out, reference=None):
    inventory, driver, count = _input(folder)
    check(0 < count <= 40, 'Outside the bounded scenario set')
    out.mkdir(parents=True, exist_ok=False)
    game = out / 'input'
    _stage(project, game, driver, new if mode == 'erb' else old, inventory['new' if mode == 'erb' else 'old'])
    if inventory['first_use']:
        _first_use(game, new if mode == 'erb' else old, mode == 'erb')
    if mode == 'erb':
        env = launch.clean_environment()
        for key in ('APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME', 'XDG_CONFIG_HOME', 'XDG_CACHE_HOME'):
            (out / key).mkdir()
            env[key] = str(out / key)
        with native(project, str(godot), out, game, env) as host:
            frames = _observe(host, count)
    else:
        check(reference is not None, 'Collect the ERB baseline first')
        expected = json.loads((reference / 'frames.json').read_bytes())
        check(len(expected) == count, 'Reference count changed')
        for name in ['ERB/MAIN.ERB', *(f'CSV/{f.name}' for f in (game / 'CSV').iterdir())]:
            check((reference / 'input' / name).read_bytes() == (game / name).read_bytes(), 'Fixture changed')
        for path, text in _blocks(new, inventory['new']):
            check((reference / 'input' / path).read_text('utf-8-sig') == text, 'Reference block changed')
        output = _candidate(old, new, inventory, game, out)
        frames = _compare(project, godot, out, output, game, expected)
    (out / 'frames.json').write_text(json.dumps(frames, ensure_ascii=False), encoding='utf-8')
    print(mode, 'cases', count, 'waits', sum(len(t) - 1 for t in frames))
    for i, sample in enumerate(frames):
        lines = sample[-1]['lines']
        print(i, [s.split(':')[1:3] for s in lines if s.startswith(('KB_REG:', 'KB_RET:'))],
              'waits', len(sample) - 1, [s for s in lines if s.startswith('KB_KEYS:')])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=['erb', 'n01'])
    for key in ('project', 'godot', 'old', 'new', 'folder', 'out'):
        parser.add_argument('--' + key, type=Path, required=True)
    parser.add_argument('--reference', type=Path)
    options = vars(parser.parse_args())
    run(**{k: v.resolve() if isinstance(v, Path) else v for k, v in options.items()})
