"""4.981 call sites, actual REF storage proofs and the two K69 TRY envelopes."""
import os
import re
from dataclasses import replace
from pathlib import Path

import pytest

from tools.n01.compiler import Issue, PrivateMatrix, PrivateText, Span, lower
from tools.n01.symbols import Definition, Symbols, canonical_key
from tools.n01.terms import Call, Format, Literal, SharedTextSlot
from tools.n01.w3_ref_closure import prove_ref_closure
from tools.n01.w3_s16_ref45_k69 import k69_candidates, k69_input, retired_ref_witness


@pytest.fixture(scope='module')
def root():
    if not os.environ.get('PA_SOURCE'):
        pytest.skip('4.981 original sources required')
    return Path(os.environ['PA_SOURCE'])


def sym(*methods):
    return Symbols(native=True, game=True, engine_ordered=True, macro_names=set(),
                   methods=frozenset(methods), constants={'人物数量上限': Definition('DIM.ERH', 212, 300)},
                   names={('FLAG', '宴会開催フラグ'): Definition('AutoConst_FLAG.ERH', 46, 30)})


def unit(rows):
    u, = lower(('\n'.join(rows) + '\n').encode(), author=False, aliases={}, symbols=sym())
    return u


def witness(caller, line, at, stop, *methods):
    s = sym(*methods)
    s.private_parameters = tuple(d.name for d in caller.private)
    for d in caller.private:
        k = canonical_key(d.name)
        s.private[k] = (d.size, d.second) if isinstance(d, PrivateMatrix) else d.size
        if isinstance(d, PrivateText):
            s.private_text[k] = d.name
    return retired_ref_witness(line, Span(at, 1, 2), s, caller.private,
                               errors={'callee': Issue('callee', Span(stop, 0, 1))}, author=False)


def prove(caller, ops, targets):
    retired = replace(caller, ops=(), prefix_calls=tuple(ops), issues=(Issue('callee', caller.header),))
    rows = [(None, u, None) for u in (retired, *targets)]
    book = {i: ('public', 0xffffffff) for i in range(1, len(rows) + 1)}
    return prove_ref_closure(rows, {'LOCAL': 50, 'LOCALS': 50}, book, dict.fromkeys(book), set())


def lines(p):
    return p.read_text(encoding='utf-8-sig').splitlines()


def test_banquet_actual_numeric_form_has_eleven_owners_not_xxx_and_no_live_edge(root):
    er = root / 'ERB/イベント関連'
    src = lines(er / '宴会.ERB')
    owner = unit(src[93:101] + ['RETURN'])
    form = witness(owner, src[119], 120, 114)
    direct = witness(owner, src[121], 122, 114)
    targets = []
    for p in (er / '宴会').glob('*.ERB'):
        body = lines(p)
        for i, row in enumerate(body):
            if re.match(r'^@ENKAI_(?:[0-9]+|XXX)_参加者設定\(', row, re.I):
                refs = [s for s in body[i+1:i+15] if s.upper().startswith('#DIM REF')]
                if len(refs) == 5:
                    targets.append(unit([row, *refs, 'RETURN']))
    # The direct destination receives only the three lists by REF; rate cells are values.
    direct_target = unit(src[130:140] + ['RETURN'])
    targets.append(direct_target)
    proof = prove(owner, (form, direct), targets)
    layouts = {t.name: proof.get(i) for i, t in enumerate(targets, 2)}
    numeric = [k for k in layouts if re.fullmatch(r'enkai_\d+_参加者設定', k)]
    assert len(numeric) == 11 and all(sorted(layouts[k].values()) == [(1,), (1,), (300,), (300,), (300,)] for k in numeric)
    assert layouts['enkai_xxx_参加者設定'] is None
    assert layouts['enkai_entry_charalist'] == dict.fromkeys(('HOST_LIST', 'GUEST_LIST', 'NG_LIST'), (300,))
    assert not proof.edges


def test_graphics_callf_and_rhs_borrow_the_original_5x5_not_an_explicit_element(root):
    src = lines(root / 'ERB/ステータス表示関連/グラフィック特殊効果.ERB')
    owner = unit(['@PICTURE_EFFECT', *(s for s in src[35:67] if
                 re.match(r'^#DIMS?\s+(?:L_CM|L_TEMP|L_TARGETSPR|L_GID)\b', s)), 'RETURN'])
    method_names = ('color_matrix_preset', 'color_matrix')
    args = [witness(owner, src[n-1], n, 113, *method_names) for n in (131, 132)]
    targets = []
    for n in (277, 231):
        head = src[n-1]
        declarations = [s for s in src[n:n+7] if s.strip().startswith(('#DIMS ARG_', '#DIM REF ', '#FUNCTION'))]
        targets.append(unit([head, *declarations, 'RETURNF 0']))
    proof = prove(owner, args, targets)
    assert proof.get(2) == proof.get(3) == {'ARG_CM': (5, 5)} and not proof.edges
    bad = witness(owner, src[130].replace('L_CM)', 'L_CM:0:0)'), 131, 113, *method_names)
    assert bad is None or not prove(owner, (bad,), targets).get(2)
    assert witness(owner, 'PRINTFORM L_GID = COLOR_MATRIX(L_TARGETSPR,L_CM)', 131, 113, *method_names) is None


def test_backup_300x40_never_supplies_the_seven_formal_tuple(root):
    src = lines(root / 'ERB/NEWGAME/強くてニューゲーム.ERB')
    owner = unit(['@NEWGAME_BACKUP', *(r for r in src[:16] if r.startswith('#DIM DYNAMIC')), 'RETURN'])
    target = unit([src[46], *(r for r in src[47:66] if r.startswith('#DIM REF')), 'RETURN'])
    site = witness(owner, src[30], 31, 20)
    assert site is not None and any(isinstance(d, PrivateMatrix) and (d.size, d.second) == (300, 40)
                                     for d in owner.private)
    proof = prove(owner, [site], [target])
    assert not proof.get(2) and not proof.edges


def test_k69_real_names_both_tries_preserve_foreign_arms_and_rule_out_bogus_middle(root):
    folder = root / 'ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]'
    book = folder / 'マミゾウ別人変身対応版'
    path = (book / 'M_KOJO_K69_1_拡張.ERB').relative_to(root).as_posix()
    sources = {p.relative_to(root).as_posix(): p.read_bytes() for p in book.rglob('*.ERB')}
    text = lines(root / path)
    s = sym()
    erh = book / 'M_KOJO_K69_1.ERH'
    s.header(erh.relative_to(root).as_posix(), erh.read_bytes(), strict=True)
    names = {m[1].casefold() for p in folder.rglob('*.ERB') for r in lines(p)
             if (m := re.match(r'\s*@([\w]+)', r))}
    left, right = '別人変身版_MESSAGE_COUNTER_K69', '_1'
    decoys = [left + mid + right for mid in ('_ROLE2', '_K01', '_K9223372036854775808', '_UNRELATED_REF')]
    index = sorted((v.upper(), v) for v in names.union(x.casefold() for x in decoys))
    form = Format(tuple(SharedTextSlot(k, (0,)) for k in ('VALUE1', 'VALUE', 'VALUE2')))
    counter = path.replace('_拡張.ERB', '_カウンター.ERB')
    for n, lineno, argc, size in [(496, 515, 5, 251), (568, 586, 2, 46)]:
        owner = unit([''] * (n-1) + text[n-1:n] + ['#DIMS VALUE1', '#DIMS VALUE2', 'RETURN'])
        assert text[lineno-1].split('(')[1].strip(')').split(',') == ['ARG', *[f'ARG:{i}' for i in range(1, argc)]]
        pairs = {(left, right)} if n == 496 else {('M_KOJO_SPEVENT_K69', '_2')}
        result = k69_candidates(path, owner, form, pairs, index, sources, s)
        assert result is not None and len(result) == size and not set(result).intersection(x.casefold() for x in decoys)
        assert k69_candidates(path, owner, form, pairs, index, {path: sources[path]}, s) is None
        if n == 496:
            from tools.n01.compiler import Op
            op = Op('trycall', Call(owner.name, (Literal(left), Literal(right))), Span(21, 0, 1))
            assert k69_input(owner, op, counter, sources) == (op.value, 'call')
            assert op.kind == 'trycall' and left.casefold() + right in result
