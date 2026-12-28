"""Exercise a separate, byte-identified miniature QOL frame. It cannot enter a production host."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path
import subprocess

import pytest

from tools.n01 import w3_f0d1 as w
from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import PUBLIC, full_layout, host_digest, runtime_tables
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory


def sort_source(root, replace_lines=None):
    lines = {1: '@SYSTEM_TITLE', 2: '#DIM DYNAMIC PERSONS, 4', 3: 'PERSONS:0 = 11,22,33,44',
             4: 'CALL QOL_SORT_LIST(PERSONS)', 5: 'RETURN PERSONS:0',
             272: '@QOL_SORT_LIST(CHARA_LIST)', 273: '#DIM REF CHARA_LIST',
             274: '#DIM DYNAMIC SORT_VALUES, 4', 275: '#DIMS DYNAMIC LINKED_ARRAYS, 1',
             276: '#DIM DYNAMIC IS_ASC', 277: '#DIM DYNAMIC CHARA_CNT', 278: '#DIMS DYNAMIC VAR_STR',
             290: 'IS_ASC = 1', 291: 'CHARA_CNT = 3', 292: 'VAR_STR \'= "TALENT:7:312"',
             293: 'SORT_VALUES = 3,1,2,0', 300: 'IF EXISTVAR(VAR_STR,1)', 302: 'SORT_VALUES:0 = GETVAR(VAR_STR)',
             303: 'ENDIF', 308: 'LINKED_ARRAYS \'= "CHARA_LIST"',
             309: 'CHARA_LIST:0 = SORT_VALUES:0', 310: 'RETURN 1'}
    lines.update(replace_lines or {})
    raw = ''.join(lines.get(i, '') + '\n' for i in range(1, 311)).encode()
    (root / w.QOL).parent.mkdir(parents=True)
    (root / w.QOL).write_bytes(raw)
    (root / 'CSV').mkdir()
    (root / 'CSV/VariableSize.csv').write_bytes(b'LOCAL,50\nLOCALS,50\nARG,200\nARGS,200\n')
    return sha256(raw).hexdigest()


def build_site(root):
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1', baseline='phase-a-game-4981')
    return Session().build(root, profile, native=True)


def sort_package(build):
    rows = [(s, u, None) for s in build.manifest if s.kind == 'erb' for u in build.files[s.path]]
    assert rows and not any(u.issues for _, u, _ in rows)
    scopes = {(s.path, u.header.line): ('public', PUBLIC) for s, u, _ in rows}
    inv = FullInventory(build.manifest, rows, [], {}, {}, {}, {}, {}, True, symbols=build.symbols,
                        scopes=scopes, public_actor_nos=dict.fromkeys(scopes, PUBLIC))
    data, counts, grants = full_layout(inv, {'op': {}})
    assert counts['titleBound'] and not inv.blocked, inv.blocked
    tables = tuple(runtime_tables(build))
    abi = host_digest(tables, grants).hex()
    assert verify_package(data, native=True, tables=tables)['hostAbiAndTablesSha256'] == abi
    return data, abi, {b.name for b in grants}


def test_original_sort_uses_the_immutable_id_and_prefix_columns(tmp_path):
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original status columns')
    root = Path(root)
    for name in ('CSV/VariableSize.csv', 'ERB/DIM.ERH', w.QOL, w.QOL[:-1] + 'H'):
        dest = tmp_path / name
        dest.parent.mkdir(exist_ok=True, parents=True)
        dest.write_bytes((root / name).read_bytes())
    (tmp_path / 'ERB/Dispatch.ERB').write_text(
        '@SYSTEM_TITLE\n#DIM DYNAMIC PERSONS, 300\nPERSONS:0 = 0,1,2,3\n'
        'CALL QOL_SORT_LIST(FINDELEMENT(DISP_MEMO, "好感") + SORT_BTN_BASE + SORT_BTN_DESC_OFFSET, PERSONS, 3)\n'
        'RETURN PERSONS:0 * 1000 + PERSONS:1 * 100 + PERSONS:2 * 10 + PERSONS:3\n', encoding='utf-8')
    build = build_site(tmp_path)
    symbols = build.symbols
    col = symbols.shared_decl('DISP_MEMO').const_strings.index('好感')
    assert (col, symbols.shared_decl('MEMO_PREFIX').const_strings[col],
            symbols.shared_decl('MEMO_ID').const_values[col]) == (43, 'CFLAG', 2)
    # Exercise the complete sort routine, independent of the status display helpers in the same ERB.
    selected = {p: tuple(u for u in group if u.name in ('system_title', 'qol_sort_list'))
                for p, group in build.files.items()}
    _, _, names = sort_package(replace(build, files=selected))
    assert {'TOINT', 'SPLIT_ITEM', 'frame.d.i.qolsort', 'frame.d.s.qolvalue'} <= names
    assert not names & {'MEMO_ID', 'MEMO_PREFIX', 'DISP_MEMO', 'GETVAR', 'EXISTVAR', 'FINDELEMENT'}


def reject_other_digest(tmp_path, data, abi, build):
    with pytest.raises(ValueError, match='PACK_CAPABILITY: QOL sort source'):
        verify_package(data, native=True, tables=runtime_tables(build))
    path = tmp_path / 'sort.etw'
    path.write_bytes(data)
    root = Path(__file__).resolve().parents[1]
    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', 'run', '--project',
                          str(root / 'tests/kojo-core-tests'), '--', '--reject-site', abi, str(path)],
                         capture_output=True, text=True, timeout=90)
    assert run.returncode == 0, run.stdout + run.stderr


def test_qol_field_requires_system_provenance(tmp_path, monkeypatch):
    digest = sort_source(tmp_path)
    assert any(i.at.line == 300 for i in build_site(tmp_path).files[w.QOL][1].issues)
    with monkeypatch.context() as fixture:
        fixture.setattr(w, 'QOL_SHA', digest)
        build = build_site(tmp_path)
        data, abi, names = sort_package(build)
        assert {'frame.d.s.qolexists', 'frame.d.s.qolvalue', 'frame.d.i.bind'} <= names
        assert not names & {'EXISTVAR', 'GETVAR', 'GETVARS'}
    reject_other_digest(tmp_path, data, abi, build)


@pytest.mark.parametrize('change,line', [
    ({300: 'IF EXISTVAR(VAR_STR,2)'}, 300),
    ({300: 'IF EXISTVAR(LOCALS,1)'}, 300),
    ({300: '', 301: 'IF EXISTVAR(VAR_STR,1)'}, 301),
    ({302: 'SORT_VALUES:0 = GETVAR(LOCALS)'}, 302),
    ({278: '#DIMS DYNAMIC VAR_STR, 2'}, 300),
])
def test_qol_rejects_nonmatching_private_operands(tmp_path, monkeypatch, change, line):
    monkeypatch.setattr(w, 'QOL_SHA', sort_source(tmp_path, change))
    assert any(i.at.line == line and i.code == ('function' if line == 302 else 'expression-function')
               for i in build_site(tmp_path).files[w.QOL][1].issues)


SORT = 'ARRAYMSORTEX SORT_VALUES, LINKED_ARRAYS, IS_ASC, CHARA_CNT'


def test_field_and_sort_share_one_borrowed_list(tmp_path, monkeypatch):
    monkeypatch.setattr(w, 'QOL_SHA', sort_source(tmp_path, {309: SORT}))
    _, _, names = sort_package(build_site(tmp_path))
    assert {'frame.d.s.qolexists', 'frame.d.s.qolvalue', 'frame.d.i.qolsort',
            'frame.d.i.bind', 'frame.d.i.lend', 'write.RESULT'} <= names
    assert not names & {'EXISTVAR', 'GETVAR', 'GETVARS', 'ARRAYMSORTEX'}


@pytest.mark.parametrize('dynamic', [False, True])
def test_sort_uses_current_formal_and_private_vectors(tmp_path, monkeypatch, dynamic):
    change = {300: '', 302: '', 303: '', 309: SORT}
    if not dynamic:
        change.update({274: '#DIM SORT_VALUES, 4', 275: '#DIMS LINKED_ARRAYS'})
    digest = sort_source(tmp_path, change)
    assert any(i.at.line == 309 for i in build_site(tmp_path).files[w.QOL][1].issues)
    with monkeypatch.context() as fixture:
        fixture.setattr(w, 'QOL_SHA', digest)
        build = build_site(tmp_path)
        data, abi, names = sort_package(build)
        assert {'frame.d.i.qolsort', 'frame.d.i.bind', 'frame.d.i.lend', 'write.RESULT'} <= names
        assert not names & {'frame.d.s.qolexists', 'frame.d.s.qolvalue'}
    reject_other_digest(tmp_path, data, abi, build)


@pytest.mark.parametrize('change', [
    {309: SORT.replace('SORT_VALUES', 'CHARA_LIST')},
    {309: SORT.replace('LINKED_ARRAYS', 'VAR_STR')},
    {309: SORT.replace('CHARA_CNT', '1')},
    {309: SORT.replace('IS_ASC', 'LOCAL')},
    {309: '', 310: SORT},
])
def test_sort_has_no_dynamic_array_by_name_fallback(tmp_path, monkeypatch, change):
    monkeypatch.setattr(w, 'QOL_SHA', sort_source(tmp_path, change))
    assert any((i.at.line, i.code) == ((310, 'unknown') if 310 in change else (309, 'qol-sort-frame'))
               for i in build_site(tmp_path).files[w.QOL][1].issues)
