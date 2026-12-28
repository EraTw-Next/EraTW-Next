"""End-to-end kojo authoring fixtures. No original game content or live VM."""
import json
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.n01.batch import Profile, Session
from tools.n01.kojo_candidate import KojoSession, _bound_chains, _closure, _dispatch, _through_unchanged
from tools.n01.kojo_delta import BASE, PERSONAL, run
from tools.n01.pack import _rule_proof


def test_author_and_aunn():
    """Lower both real source units; select only their tables, headers and called libraries."""
    import os
    from hashlib import sha256
    import pytest
    from tools.n01.batch import Source, game_inputs, scan_game_symbols
    from tools.n01.compiler import lower
    from tools.n01.kojo_finish_b import pregnancy_reads
    from tools.n01.kojo_slots import AUNN_COM, AUNN_MENU, AUNN_PARENT, aunn_com300_sources
    from tools.n01.terms import Slot, calls, slot

    if not (root := os.environ.get('PA_SOURCE')):
        pytest.skip('PA_SOURCE not mounted')
    root = Path(root)
    libs = {'COMMON2.ERB', 'COMMON.ERB', 'SYNONYMS_CN.ERB', 'GRAMMAR_CN.ERB',
            'IFRAND.ERB', 'GRAMMAR.ERB', 'M_KOJO_K120_FUNC.ERB', 'PANTS.ERB',
            'PLACE_拠点共通.ERB', 'INFO.ERB'}
    files = [Source(p.relative_to(root).as_posix(), None, 'utf-8') for p in game_inputs(root)
             if p.suffix.lower() != '.erb' or p.name in libs]
    profile = replace(Profile.native_rules(), baseline='phase-a-game-4981', load_order='emuera-enumerated-v1')
    scope, _ = scan_game_symbols(files, lambda src: (root / src.path).read_bytes(), profile)
    data = {path: (root / path).read_bytes() for path in (AUNN_COM, AUNN_MENU)}
    compiled = {path: lower(raw, author=False, aliases={}, symbols=scope, source_path=path)
                for path, raw in data.items()}
    digests = {path: sha256(raw).hexdigest() for path, raw in data.items()}
    parent, child = (u for u in compiled[AUNN_COM] if u.header.line in (17, 24))
    assert not parent.issues and not child.issues, [(x.at.line, x.code) for x in (*parent.issues, *child.issues)]
    keys = aunn_com300_sources(compiled, digests, scope)
    assert keys == {(AUNN_COM, start, end, fid): ('kojo', 120, '阿吽海外版', 'event', name.upper(), '')
                    for start, end, fid, name in [(17, 23, 'D6:120', AUNN_PARENT),
                                                 (24, 7795, 'D6:121', AUNN_PARENT + '_1')]}
    assert not aunn_com300_sources(compiled | {AUNN_COM: (parent,)}, digests, scope)
    assert not aunn_com300_sources(compiled | {AUNN_MENU: ()}, digests, scope)

    at = {op.at.line: op for op in child.ops}
    assert at[1302].value == pregnancy_reads(scope)['BirthEventsCount']
    assert at[1335].value.args[0] == pregnancy_reads(scope, 120)['WithChildCount']
    counted = pregnancy_reads(scope, 11)
    # The W4 group-50 consumer must branch on this litter, not on birth events.
    marisa = next((root / 'ERB/口上・メッセージ関連/個人口上').glob(
        '011*/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB'))
    read = marisa.read_text(encoding='utf-8-sig').splitlines()[4362].strip()
    event, = lower(('@group50\n' + read + '\nRETURN 1\nENDIF\nRETURN 0\n').encode(),
                   author=False, aliases={}, symbols=scope)
    assert not event.issues and event.ops[0].value.args[0] == counted['LatestChildCount']
    assert counted['LatestChildCount'] == slot('CFLAG:11:9172', scope) != counted['BirthEventsCount']
    assert at[2287].value == (670,) and at[5660].value == (1080,)  # Two map IDs, no interval.
    names = [call.name for call in calls(at[1529].value)]
    assert names == ['pantsname', 'it_them_panties', 'pantsname']
    assert at[593].kind == at[638].kind == 'input-int'
    assert (at[674].value, at[675].value, at[683].value) == ((99,), at[584].value, at[584].value)
    assert at[681].value.name == 'ask_yn' and at[682].value == Slot('RESULT', (0,))
    assert at[32].kind == 'return' and at[7791][:2] == ('return', 1)


def test_w4_pregnancy_readback():
    from tools.n01.kojo_finish_b import pregnancy_reads
    from tools.n01.symbols import Definition, Symbols
    from tools.n01.terms import Invalid, slot
    import pytest
    scope = Symbols(native=True, game=True, engine_ordered=True, system_no_target=False, macro_names=set())
    for name, column in [('孩子数', 9170), ('出生事件数', 9171), ('LatestChildCount', 9172)]:
        scope.names['CFLAG', name] = Definition('CSV/CFLAG.csv', 1, column)
    counts = pregnancy_reads(scope, 120)
    assert counts == {key: slot('CFLAG:120:' + str(column), scope)
                      for key, column in [('WithChildCount', 9170), ('BirthEventsCount', 9171),
                                          ('LatestChildCount', 9172)]}
    assert pregnancy_reads(scope)['BirthEventsCount'] != counts['BirthEventsCount']
    assert pregnancy_reads(replace(scope, names={}), 120) is None
    scope.names['CFLAG', 'BirthEventsCount'] = Definition('CSV/CFLAG.als', 2, 9172)
    with pytest.raises(Invalid, match='conflicting pregnancy count'):
        pregnancy_reads(scope, 120)


def test_w3_scope_declaration_keeps_books_separate():
    from collections import Counter
    from tools.n01.binary_pack import _scope_declaration_ok

    names = Counter(shared=2, event=2)
    scoped = {
        ((7, 'alpha'), 'shared'): [1],
        ((7, 'beta'), 'shared'): [2],
        ((7, 'alpha'), 'same_book_duplicate'): [3, 4],
        ((7, 'alpha'), 'event'): [5],
        ((7, 'beta'), 'event'): [6],
    }
    assert _scope_declaration_ok((7, 'alpha'), 'shared', 1, names, scoped, set())
    assert _scope_declaration_ok((7, 'beta'), 'shared', 2, names, scoped, set())
    assert not _scope_declaration_ok((7, 'alpha'), 'same_book_duplicate', 3, names, scoped, set())
    assert not _scope_declaration_ok((7, 'alpha'), 'event', 5, names, scoped, {'event'})


def test_w3_same_book_public_and_explicit_shared_domains():
    from collections import Counter
    from tools.n01.batch import W3_PUBLIC_ACTOR, _w3_target_locations
    from tools.n01.binary_pack import _scope_declaration_ok
    from tools.n01.kojo_candidate import _candidate_name_unique, _explicit_shared_edges

    routes = {1: ('kojo', 7, 'alpha', 'event', 'first', ''),
              2: ('kojo', 7, 'alpha', 'event', 'second', '')}
    scoped = {((7, 'alpha'), 'event'): [1, 2]}
    assert _scope_declaration_ok((7, 'alpha'), 'event', 1, Counter(event=2), scoped,
                                {'event'}, routes)
    assert _scope_declaration_ok((7, 'alpha'), 'event', 2, Counter(event=2), scoped,
                                {'event'}, routes)
    cross = {((7, 'alpha'), 'event'): [1], ((7, 'beta'), 'event'): [2]}
    assert not _scope_declaration_ok((7, 'alpha'), 'event', 1, Counter(event=2), cross,
                                    {'event'}, routes)

    names = {'public': [('public.erb', 0)], 'shared': [('provider.erb', 0)]}
    scopes = {('public.erb', 0): ('public', W3_PUBLIC_ACTOR),
              ('provider.erb', 0): (5, 'author', ('book',))}
    public_proof = {('public.erb', 0): W3_PUBLIC_ACTOR}
    assert _w3_target_locations('public', ('caller.erb', 0), names, scopes=scopes,
                                public_actor_nos=public_proof) == (('public.erb', 0),)
    public_with_private = {'public': [('public.erb', 0), ('private.erb', 0)]}
    private_scopes = dict(scopes)
    private_scopes[('private.erb', 0)] = (7, 'author', ('book',))
    assert _w3_target_locations('public', ('caller.erb', 0), public_with_private,
                                scopes=private_scopes, public_actor_nos=public_proof) == (
                                    ('public.erb', 0),)
    public_twice = {'public': [('public.erb', 0), ('public2.erb', 0)]}
    public_twice_scopes = dict(scopes)
    public_twice_scopes[('public2.erb', 0)] = ('public', W3_PUBLIC_ACTOR)
    public_twice_proof = dict(public_proof)
    public_twice_proof[('public2.erb', 0)] = W3_PUBLIC_ACTOR
    assert _w3_target_locations('public', ('caller.erb', 0), public_twice,
                                scopes=public_twice_scopes, public_actor_nos=public_twice_proof) == ()
    assert _w3_target_locations('shared', ('caller.erb', 0), names, scopes=scopes,
                                shared_edges={(('consumer',), 'shared'): (5, 'author', ('book',))}) == ()
    scopes[('caller.erb', 0)] = ('consumer',)
    assert _w3_target_locations('shared', ('caller.erb', 0), names, scopes=scopes,
                                shared_edges={(('consumer',), 'shared'): (5, 'author', ('book',))}) == (
                                    ('provider.erb', 0),)

    row = {'path': 'ERB/口上・メッセージ関連/個人口上/007 A [A]/book/a.erb',
           'actor': 7, 'author': 'A', 'name': 'event', 'kind': 'event',
           'route': ('event', 'one', '')}
    other = dict(row, line=2, route=('event', 'two', ''))
    assert _candidate_name_unique(row, [row, other])
    foreign = dict(other, path='ERB/口上・メッセージ関連/個人口上/008 B [B]/book/a.erb', actor=8)
    assert not _candidate_name_unique(row, [row, foreign])

    from tools.n01 import kojo_common
    author = '幻想乡最完美的三妖精'
    folders = {5: '005 Sunny [サニー]', 6: '006 Luna [ルナ]', 7: '007 Star [スター]'}
    shared_rows = [dict(path=f'ERB/口上・メッセージ関連/個人口上/{folders[5]}/{author}/tf.erb',
                        actor=5, author=author, name=kojo_common._TF, kind='auxiliary',
                        status='added', conflict=False, raw_hash=kojo_common._HELPER)]
    shared_rows += [dict(path=f'ERB/口上・メッセージ関連/個人口上/{folders[actor]}/{author}/resolver.erb',
                         actor=actor, author=author, name=f'm_kojo_k{actor}_1', kind='resolver',
                         status='added', conflict=False, raw_hash=digest)
                    for actor, digest in kojo_common._REGISTERS.items()]
    edges = _explicit_shared_edges(shared_rows)
    owner = (5, author, (folders[5], author))
    assert edges[((6, author, (folders[6], author)), kojo_common._TF)] == owner
    assert edges[((7, author, (folders[7], author)), kojo_common._TF)] == owner

    bad_author = [dict(row, author='other') if row['actor'] == 6 else row for row in shared_rows]
    assert _explicit_shared_edges(bad_author) == {}
    shared_scope = (6, author, (folders[6], author))
    shared_scopes = {('caller.erb', 0): shared_scope,
                     ('provider.erb', 0): owner}
    shared_names = {'shared': [('provider.erb', 0)]}
    edge = {(shared_scope, 'shared'): owner}
    assert _w3_target_locations('shared', ('caller.erb', 0), shared_names,
                                scopes=shared_scopes, shared_edges=edge) == (
                                    ('provider.erb', 0),)
    assert _w3_target_locations('shared', ('caller.erb', 0), shared_names,
                                scopes=shared_scopes) == ()
    duplicate_scopes = dict(shared_scopes)
    duplicate_scopes[('provider2.erb', 0)] = owner
    duplicate_names = {'shared': [('provider.erb', 0), ('provider2.erb', 0)]}
    assert _w3_target_locations('shared', ('caller.erb', 0), duplicate_names,
                                scopes=duplicate_scopes, shared_edges=edge) == ()


def test_w3_runtime_unique_nonpublic_target_is_rejected():
    from tools.n01.batch import _w3_target_locations

    names = {'target': [('private.erb', 0)]}
    scopes = {
        ('runtime.erb', 0): ('runtime', 'ERB/runtime.erb'),
        ('private.erb', 0): (7, 'author', ('book',)),
    }
    assert _w3_target_locations('target', ('runtime.erb', 0), names, scopes=scopes) == ()


def test_w3_select_falloff_gate():
    from types import SimpleNamespace
    from tools.n01.binary_pack import _proved_select_falloff
    from tools.n01.compiler import Op, Span, Unit
    from tools.n01.terms import Literal, Method

    inventory = SimpleNamespace(symbols=SimpleNamespace(native=True), linked=True)
    select_at = Span(1, 0, 1)
    end_at = Span(9, 0, 1)

    def make(returns='int'):
        terminal = 'return-method' if returns == 'int' else 'return-text-method'
        value = 0 if returns == 'int' else Literal('')
        arm_value = 1 if returns == 'int' else Literal('ok')
        return Unit(
            'gmf_getbit', select_at,
            (Op('select', None, select_at),
             Op('case', None, Span(2, 0, 1)), Op(terminal, arm_value, Span(3, 0, 1)),
             Op('case', None, Span(4, 0, 1)), Op(terminal, arm_value, Span(5, 0, 1)),
             Op('default', None, Span(6, 0, 1)),
             Op('call-method', Method('gmf_error_info_print', ()), Span(7, 0, 1)),
             Op('end-select', None, end_at), Op(terminal, value, end_at)),
            (), method=select_at, source_name='GMF_GETBIT', returns=returns, adapted_return=True)

    integer = make()
    text = make('str')
    assert _proved_select_falloff(integer, inventory)
    assert _proved_select_falloff(text, inventory)
    assert integer.adapted_return is True

    no_else = replace(integer, ops=tuple(op for op in integer.ops
                                         if op.kind not in ('default', 'call-method')))
    broken_arm = replace(integer, ops=integer.ops[:2] +
                         (Op('call-method', Method('other', ()), Span(3, 0, 1)),) + integer.ops[3:])
    bad_tail = replace(integer, ops=integer.ops[:-2] + (Op('end', None, end_at), integer.ops[-1]))
    private = replace(integer, private=(object(),))
    assert not _proved_select_falloff(no_else, inventory)
    assert not _proved_select_falloff(broken_arm, inventory)
    assert not _proved_select_falloff(bad_tail, inventory)
    assert not _proved_select_falloff(private, inventory)


def test_projection_failure(tmp_path, capsys):
    from tools.n01 import kojo22_h as h, kojo_candidate
    from tools.n01.symbols import PackageNames, Symbols
    from tools.n01.terms import expression

    # Exercise the real expression limit inside the private service projection.
    for path in (h.MISC, h.a4._COMMON, h._DIALOG):
        source = tmp_path / path
        source.parent.mkdir(parents=True, exist_ok=True)
        source.write_text('; fixture\n', encoding='utf-8')
    (tmp_path / h.a4._COMMON).write_text(
        '; fixture\n@DAY_TO_DATE(ARG)\n#FUNCTION\nRETURNF ' + '+'.join(['1'] * 65) + '\n', encoding='utf-8')

    def project_in(raw, *, folder, aliases, symbols):
        expression(raw.decode().split('RETURNF ', 1)[1].strip(), symbols)
        raise AssertionError('over-limit expression accepted')

    trace = h.ProjectionTrace()
    scope = Symbols(native=True, engine_ordered=True, macro_names=set())
    assert not h.prepare(tmp_path, scope, PackageNames(), project_in, {}, {}, trace=trace)
    assert trace.errors['v22h_day'] == dict(code='PROJECTION_FAILED', path=h.a4._COMMON,
                                            line=2, cause='Unsupported: complexity')

    old, new = tmp_path / 'old', tmp_path / 'new'
    prefix = 'M_KOJO_EVENT_K7_'
    bodies = {1: 'CALL ' + prefix + '2', 2: 'CALL ' + prefix + '1\nCALL ' + prefix + '3',
              3: 'CALL MissingDependency', 4: 'TRYCALL OptionalMissing'}
    for root, book in ((old, '【7】alpha'), (new, '007 Alex [Alex]/alpha')):
        (root / 'CSV/Chara').mkdir(parents=True)
        (root / 'CSV/Chara/Chara7 Alex.csv').write_text('番号,7\n名前,Alex\n', encoding='utf-8')
        folder = root / BASE / PERSONAL / book
        folder.mkdir(parents=True)
        text = '@M_KOJO_K7\nRETURN 1\n'
        for number, body in bodies.items():
            text += f'@{prefix}{number}\n' + ('PRINTL prior\n' if root == old else body + '\nPRINTL current\n') + 'RETURN 1\n'
        (folder / 'a.erb').write_text(text, encoding='utf-8')
    (old / 'ERB/game.erb').write_text('@SYSTEM_TITLE\nTRYCALLFORM M_KOJO_K{ARG}\n'
        'TRYCALLFORM M_KOJO%RESULTS%_EVENT_K{ARG}_{ARG:2}\nRETURN 0\n', encoding='utf-8')
    delta = tmp_path / 'inventory'
    run(old, new, delta)
    session = KojoSession(old, new, json.loads((delta / 'inventory.json').read_bytes()), None, 1000000)
    profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')
    build = session.build(old, profile, native=True)
    units = {u.source_name: u for group in build.files.values() for u in group}
    assert all(any(op.value == 'prior' for op in units[prefix + str(i)].ops) for i in (1, 2, 3))
    assert any(op.value == 'current' for op in units[prefix + '4'].ops)
    assert any(op.kind == 'trycall' and op.value.name == 'optionalmissing' for op in units[prefix + '4'].ops)
    assert {name for _, _, name in session.optional_misses} == {'optionalmissing'}
    failure, = [d for d in session.diagnostics if d['code'] == 'REQUIRED_DEPENDENCY']
    assert failure['source']['first'] == text.splitlines().index('CALL MissingDependency') + 1
    assert failure['source']['path'] == (folder / 'a.erb').relative_to(new).as_posix()
    chain = [prefix.casefold() + str(i) for i in (1, 2, 3)] + ['missingdependency']
    assert sorted(failure['via']) == [chain, chain[1:], chain[2:]]

    capsys.readouterr()
    rev = Path(__file__).resolve().parents[1] / '.local/kojo-4981-delta/bulk/rev23'
    assert kojo_candidate.main(['--inspect', str(rev)]) == 0
    result = json.loads(capsys.readouterr().out)
    assert [result[k] for k in ('base', 'added', 'coverage', 'total', 'skips')] == [31215, 80, 31295, 31418, 123]
    assert result['contract_ok'] is True and result['complete'] is False
    assert result['publishable'] is False and result['missing'] is None

    # Drive the presentation boundary with the very same historical result, without a window.
    from types import SimpleNamespace
    from integrations.kojo.pro03.editor import AuthorEditor
    statuses = []
    panel = SimpleNamespace(status=SimpleNamespace(set=statuses.append), show_diagnostics=lambda rows: None,
                            output=None, put=lambda target, text: None)
    AuthorEditor.present(panel, result, show_output=False)
    assert '全部完成：False' in statuses[-1]


class CandidateTest(unittest.TestCase):
    def test_native_delta_preserves_old_selector_and_rebinds_calls(self):
        self._example('')

    def test_native_arg_resolver(self):
        self._example('(ARG)')

    def _example(self, formal):
        with TemporaryDirectory() as path:
            root = Path(path).resolve()
            old, new = root / 'old', root / 'new'
            for directory in (old, new):
                (directory / 'CSV/Chara').mkdir(parents=True)
                (directory / 'CSV/Chara/Chara7 Alex.csv').write_text('番号,7\n名前,Alex\n', encoding='utf-8')
            old_book = old / BASE / PERSONAL / '【7】alpha'
            new_book = new / BASE / PERSONAL / '007 Alex [Alex]/alpha'
            new_second = new_book.parent / 'beta'
            for directory in (old_book, new_book, new_second):
                directory.mkdir(parents=True)
            (old / 'ERB/game.erb').write_text('''@SYSTEM_TITLE\nTRYCALLFORM M_KOJO_K{ARG}\nTRYCALLFORM M_KOJO_K{ARG}_{ARG:1}\nTRYCALLFORM M_KOJO%RESULTS%_EVENT_K{ARG}_{ARG:2}\nRETURN 0\n''', encoding='utf-8')
            first = (f'@M_KOJO_K7{formal}\nRETURN 1\n@M_KOJO_EVENT_K7_2\nCALL M_KOJO_EVENT_K7_2_1\nRETURN RESULT\n'
                     '@M_KOJO_EVENT_K7_2_1\nIF ARG == 0\nPRINTL first\nENDIF\nRETURN 1\n'
                     '@M_KOJO_EVENT_K7_3\nPRINTL preserve\nRETURN 1\n')
            (old_book / 'a.erb').write_text(first, encoding='utf-8')
            (new_book / 'a.erb').write_text(first.replace('PRINTL first', 'PRINTW second').replace('PRINTL preserve',
                'CALL MissingDependency\nPRINTL not-linked'), encoding='utf-8')
            (new_second / 'b.erb').write_text(f'@M_KOJO_K7_1{formal}\nRESULTS = _B\nRETURN 1\n'
                '@M_KOJO_B_EVENT_K7_1\nPRINTL bonus\nRETURN 1\n', encoding='utf-8')
            delta = root / 'private'
            run(old, new, delta)
            inv = json.loads((delta / 'inventory.json').read_bytes())
            s = KojoSession(old, new, inv, None, 1000000)
            profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')
            build = s.build(old, profile, native=True)
            routed, _ = _dispatch(build.files, linked=True)
            # SYSTEM_TITLE's dynamic personal-book route is deliberately not W3 evidence.
            self.assertEqual(routed, set())
            with self.assertRaisesRegex(ValueError, 'dynamic-coverage'):
                _rule_proof(build)

    def test_cycle_and_missing_dependency_are_indivisible(self):
        self.assertEqual(_closure('root', {'root': {'b'}, 'b': {'root'}}, set()), {'root', 'b'})
        self.assertIsNone(_closure('root', {'root': {'b'}}, set()))
        self.assertEqual(_through_unchanged({'helper'}, {'helper': {'deep'}, 'deep': {'helper', 'gone'}},
                                            {'gone'}), {'gone'})

    def test_train_alias_is_undefined_only_for_the_selected_base(self):
        from tools.n01.batch import Source
        from tools.n01.compiler import COMPILER, IR_VERSION
        from tools.n01.review import input_id
        from tools.n01.symbols import Symbols
        manifest = (Source('CSV/Train.csv', 'a' * 64, 'utf-8'),)
        selected = replace(Profile.native_rules(), variants='method-source:fixture')
        proof = dict(input_id=input_id(manifest), variants=selected.variants, compiler=COMPILER, ir=IR_VERSION)
        session = KojoSession(None, None, None, proof, 0)
        with self.assertRaises(ValueError):
            session._known_train(manifest, Profile.native_rules())
        self.assertFalse(Session()._known_train(manifest, selected))
        raw = b'20,Action\n312,Action\n40,Unique\n'
        def parse(data, enabled):
            symbols = Symbols(native=True, engine_ordered=True)
            symbols.table('CSV/Train.csv', data, strict=True, unbound_train_names=enabled)
            return symbols.names
        with self.assertRaises(ValueError):
            parse(raw, False)
        names = parse(raw, session._known_train(manifest, selected))
        self.assertNotIn(('TRAIN', 'Action'), names)
        self.assertEqual(names['TRAIN', 'Unique'].number, 40)
        with self.assertRaises(ValueError):
            parse(raw + b'20,Second\n', True)

    def test_receipt_view_preserves_ordered_declarations_and_empty_case(self):
        from tools.n01.compiler import case_values
        from tools.n01.symbols import BUILTINS, PackageNames, Symbols, builtin_conflicts
        s = Symbols(native=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS, kojo_base=True)
        raw = (b'#DIM Rows, (Pages + 1) * 10\n#DIM CONST Pages = 6\n'
               b'#DIM CONST HighBit = 1P63\n#DIM Choices,25 = 0')
        names = PackageNames()
        builtin_conflicts(raw, names)
        s.header('fixture.erh', raw, strict=True)
        s.resolve_time_macros(names, set(), strict=True)
        self.assertEqual(s.shared_decl('Rows').size, 70)
        self.assertEqual(s.shared_decl('Choices').size, 25)
        self.assertEqual(s.constant('HighBit'), -(1 << 63))
        empty, keep = case_values('50 TO 20, 4', False, s)
        self.assertEqual((empty.operator, empty.value, keep), ('>', (1 << 63)-1, 4))
        with self.assertRaises(ValueError):
            Symbols(native=True, engine_ordered=True, macro_names=set()).header('fixture.erh', raw, strict=True)
