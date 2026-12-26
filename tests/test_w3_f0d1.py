"""Run the selected counter arm and its miss through the real ordered packer and VM."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path
import subprocess

import pytest

from tools.n01 import w3_f0d1 as counter
from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import full_layout, host_digest, runtime_tables
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import full_inventory
from tools.n01.kojo_delta import read_tree


def inventory(root, monkeypatch, actor=49, *, line=1244, args='ARG, ARGS', pin=True):
    caller, header = ('KOJO_MESSAGE_SEND', 17) if line == 239 else ('KOJO_MESSAGE_SEND_COUNTER', 1217)
    sender = ('\n' * (header - 1) + f'@{caller}(ARG)\n' + '\n' * (line - header - 1)
              + 'TRYCCALLFORM M_KOJO_MESSAGE_MESSAGECHECK_PRI_GENERAL_K{ARG}(ARG,"snow")\n'
                'CATCH\nPRINTL miss\nENDCATCH\nRETURN 1\n')
    target = ('\n' * 78 + f'@M_KOJO_MESSAGE_MESSAGECHECK_PRI_GENERAL_K49({args})\n'
              'PRINTFORM %ARGS%{ARG}\nRETURN ARG\n@M_KOJO_K49\nRETURN 1\n'
              '@M_KOJO_EVENT_K49_3\nPRINTL rain\nRETURN 1\n')
    for path, raw in ((counter.SENDER, sender), (counter.K49, target),
                      ('ERB/Title.ERB', f'@SYSTEM_TITLE\nCALL {caller}, {actor}\nRETURN 1\n'),
                      ('CSV/VariableSize.csv', 'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\n')):
        (root / path).parent.mkdir(parents=True, exist_ok=True)
        (root / path).write_bytes(raw.encode())
    # Bind the miniature sender to its own bytes. The production pin is tested separately.
    if pin:
        monkeypatch.setattr(counter, 'SENDER_SHA', sha256(sender.encode()).hexdigest())
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    build = Session().build(root, profile, native=True)
    if line == 239:
        # The primary sender fails the frozen dispatch proof before relocation.
        assert [(i.code, i.at.line) for i in build.files[counter.SENDER][0].issues] == [('dynamic-coverage', 239)]
    else:
        assert not any(u.issues for units in build.files.values() for u in units)
    return full_inventory(root, build, profile, [], {}, [], {'diagnostics': []}), build


def test_selected_case_and_catch_in_binary_vm(tmp_path, monkeypatch):
    packs = []
    digests = set()
    for actor in (49, 48):
        inv, build = inventory(tmp_path / str(actor), monkeypatch, actor)
        data, counts, grants = full_layout(inv, {'op': {}})
        assert counts['titleBound'] and not inv.blocked, inv.blocked
        assert {g.name for g in grants} == {'TOSTR', 'TOUPPER'}
        tables = tuple(runtime_tables(build))
        identity = verify_package(data, native=True, tables=tables)
        assert identity['hostAbiAndTablesSha256'] == host_digest(tables, grants).hex()
        digests.add(identity['hostAbiAndTablesSha256'])
        path = tmp_path / f'sender-{actor}.etw'
        path.write_bytes(data)
        packs.append(str(path))
    root = Path(__file__).resolve().parents[1]
    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    assert len(digests) == 1
    run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', 'run', '--project',
                          str(root / 'tests/kojo-core-tests'), '--', '--form-packs', digests.pop(), *packs],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr
    assert [row for row in run.stdout.splitlines() if row.startswith('FORM ')] == ['FORM snow49', 'FORM miss']


@pytest.mark.parametrize('change', ['pin', 'line', 'other_sender', 'author', 'digest', 'inactive', 'collision', 'params'])
def test_foreign_counter_remains_refused(tmp_path, monkeypatch, change):
    inv, _ = inventory(tmp_path, monkeypatch, pin=change != 'pin',
                       line={'other_sender': 239, 'line': 1245}.get(change, 1244),
                       args='ARG, ARG:1' if change == 'params' else 'ARG, ARGS')
    if change == 'author':
        inv.scopes[counter.K49, 79] = (49, 'other', ('049 Satori [さとり]', 'other'))
    elif change == 'digest':
        inv.counter_arm = replace(inv.counter_arm, digest='ab' * 32)
    elif change in ('inactive', 'collision'):
        books, _ = read_tree(tmp_path)
        if change == 'collision':
            next(f for b in books for f in b.functions if f['path'] == counter.K49 and f['line'] == 79)['conflict'] = True
        inv.counter_arm = counter.counter_arm(books, {s.path: s.digest for s in inv.manifest},
                                              {counter.K49} if change == 'inactive' else set())
    _, counts, _ = full_layout(inv, {'op': {}})
    assert not counts['titleBound']
    expected = 'dynamic-coverage at 239' if change == 'other_sender' else 'foreign static target'
    assert any(p == counter.SENDER and expected in cause for p, _, cause in inv.blocked), inv.blocked
