"""Ordered F14/F15 inputs and the W2 authored wait integration fixture."""
import json
import unittest

from tests.test_n01_f09_arrays import build, unit
from tools.n01.compiler import State
from tools.n01.pack import _pack, _rule_proof
from tools.n01.terms import Draw, Expr, Literal, Slot


class OrderedTimedInputTests(unittest.TestCase):
    def test_site_shapes_and_draft_round_trip(self):
        delay = Slot('N01_DELAY', (0,))
        negative = Expr('-', (7,))
        # Seven shapes, in manifest order within each command (14 + 1 + 6).
        cases = [
            (7, 'TINPUT N01_DELAY, -7, 0', 'timed-int', '限时输入整数', (delay, negative, 0)),
            (4, 'tinput n01_Delay, 5, 1, ""', 'timed-int', '限时输入整数', (delay, 5, 1, Literal(''))),
            (1, 'TINPUT 850, -7, 1', 'timed-int', '限时输入整数', (850, negative, 1)),
            (2, 'TINPUT 850, -7', 'timed-int', '限时输入整数', (850, negative)),
            (1, 'TINPUTS n01_delay, "MiX,Case", 0, ""', 'timed-text', '限时输入文本',
             (delay, Literal('MiX,Case'), 0, Literal(''))),
            (5, 'TONEINPUTS N01_DELAY, "AbC", 0', 'timed-one-text', '限时单次输入文本',
             (delay, Literal('AbC'), 0)),
            (1, 'TONEINPUTS 850, "", 1', 'timed-one-text', '限时单次输入文本', (850, Literal(''), 1)),
        ]
        for count, line, kind, word, expected in cases:
            with self.subTest(line=line, sites=count):
                built = build({'a.erb': f'@SYSTEM_TITLE\n#DIM N01_DELAY\n{line}\nRETURN\n'})
                target = unit(built)
                self.assertFalse(target.issues)
                self.assertEqual((target.ops[0].kind, target.ops[0].value), (kind, expected))
                self.assertIn('\n' + word + ' ', built.draft('a.erb'))
                # The declaration proof retains source operands. The ETWKJ001
                # encoder separately enforces private lifetime across the wait.
                wire = _rule_proof(built)['units'][0]['ops'][0]
                self.assertEqual((wire['kind'], len(wire['value'])), (kind, len(expected)))
                if isinstance(expected[1], Literal):
                    self.assertEqual(wire['value'][1], {'type': 'Literal', 'text': expected[1].text})
                with self.assertRaisesRegex(ValueError, 'private frame across wait'):
                    _pack(built)
                dynamic = build({'a.erb': f'@SYSTEM_TITLE\n#DIM DYNAMIC N01_DELAY\n{line}\nRETURN\n'})
                self.assertEqual(unit(dynamic).ops[0].value, expected)
                self.assertEqual(_pack(dynamic)[:8], b'ETWKJ001')

    def test_live_wait_before_back_edge_and_loop_restart(self):
        # RESTART inside DO requires a real yield. Retain the dollar edge and
        # all four live operands; do not insert a synthetic WAIT or RESULT store.
        cases = [
            ('TINPUT', 'timed-int', 'RESULT', Slot('RESULT', (0,))),
            ('TINPUTS', 'timed-text', 'RESULTS', Slot('RESULTS', (0,))),
            ('TONEINPUTS', 'timed-one-text', 'RESULTS', Slot('RESULTS', (0,))),
        ]
        for command, kind, fallback, term in cases:
            with self.subTest(command=command):
                built = build({'a.erb': '@SYSTEM_TITLE\nCALL ASK_AGAIN\nRETURN\n@ASK_AGAIN\nDO\n$RETRY_HERE\n'
                               f'{command} RAND:500, {fallback}, LOCAL:1, LOCALS:2\n'
                               'IF LOCAL:3\nGOTO RETRY_HERE\nENDIF\nRESTART\nLOOP 0\nRETURN\n'})
                target = unit(built, 'ASK_AGAIN')
                self.assertFalse(target.issues)
                self.assertEqual([op.kind for op in target.ops],
                                 ['do', 'local-point', kind, 'if', 'local-edge', 'end',
                                  'restart-procedure', 'loop', 'return'])
                self.assertEqual(target.ops[1].value, target.ops[4].value)
                self.assertEqual(target.ops[2].value, (Draw(500), term, Slot('LOCAL', (1,)), Slot('LOCALS', (2,))))
                self.assertIn('RAND:500', built.draft('a.erb'))

    def test_reject_invalid_signatures(self):
        cases = [
            'TINPUT 100', 'TINPUT 100, 1, 1, "", 0', 'TINPUT 100, 1,, "x"',
            'TINPUT "100", 1', 'TINPUT 100, "1"', 'TINPUTS 100, 1',
            'TONEINPUTS 100, "x", "1"', 'TINPUTS 100, "x", 1, 0',
        ]
        for line in cases:
            with self.subTest(line=line):
                target = unit(build({'a.erb': f'@SYSTEM_TITLE\n{line}\nRETURN\n'}))
                self.assertEqual(target.state, State.BLOCKED)
                self.assertFalse(target.ops)

    def test_method_cannot_wait(self):
        built = build({'a.erb': '@SYSTEM_TITLE\nRETURN\n@READ_NOW\n#FUNCTION\nTONEINPUTS 100, "x"\nRETURNF 0\n'})
        target = unit(built, 'READ_NOW')
        self.assertIn('unsafe-method', [issue.code for issue in target.issues])
        self.assertFalse(target.ops)


def _numeric(expr, values):
    # Substitute fixture port inputs only. Arithmetic stays in Execution.
    if expr.tag == 1:
        return expr.value
    if expr.tag in (4, 5):
        assert not expr.args or all(i.tag == 1 and i.value == 0 for i in expr.args)
        return values[expr.tag, expr.value]
    assert expr.tag == 6
    return [expr.value, *(_numeric(arg, values) for arg in expr.args)]


def _map_sites(erb):
    from tools.n01.compiler import Op
    from tools.n01.kojo_core import Binding, I64, lower_ops
    from tools.n01.wait_intent import identify_waits

    home = 'MOVEMENTS/物件関連/MAP_MANAGE.ERB'
    # Dependency slices: real gate, both inputs, competing result tests, paint
    # arm and back edge. Omitted branches perform unrelated game-world work.
    sites = [
        (home, 4, 31, 100, 105, (107, 111), (), 1999),
        (home, 347, 359, 392, 398, (409, 413), (400,), 0),
        ('MOVEMENTS/物件関連/OTHERREGION.ERB', 5, 33, 104, 110, (143, 147), (113, 114), 100),
        ('コマンド関連/COMF/外出系/COMF604 散策する.ERB', 1, 24, 91, 97, (148, 152),
         (98, 102, 104, 105, 107, 108), 100),
        ('コマンド関連/COMF/日常系/COMF400 移動.ERB', 13, 50, 186, 194, (197, 202), (195,), 'Z'),
    ]
    grants = [Binding(1, 'read', 'ANIMATERECOLOREDMAPS', (I64,), I64, 1, 1),
              Binding(2, 'effect', 'host.clock.ms', (), I64, 4, 4)]
    for path, header, anchor, start, join, paint, previous, choice in sites:
        lines = [''] + (erb / path).read_text(encoding='utf-8-sig').splitlines()
        name = lines[header][1:].split('(')[0].strip()
        actual = '("散步")' if '(ARGS)' in lines[header] else ''
        text = isinstance(choice, str)
        caller = lines[9].strip() if text else 'CALL ' + name + actual
        source = ['@SYSTEM_TITLE', caller, 'RETURN', lines[header], '#DIM ANIMATERECOLOREDMAPS',
                  '#DIM PREV_REDRAW', '#DIM LINESTART, 2', lines[anchor], lines[anchor + 1],
                  *lines[start:join + 1]]
        insertion = len(source)
        source.extend(lines[i] for i in previous)
        source.extend(lines[paint[0]:paint[1] + 1])
        if text:
            source.extend(['ENDSELECT', *lines[353:357]])
        else:
            source.append('ENDIF')
        source.extend(['RETURN', '@QOL_TIMESTOP_IS_ACTIVE', '#FUNCTION', 'RETURNF FLAG:0'])
        original = '\n'.join(source) + '\n'
        source.insert(insertion, 'LOCAL:9 = LOCAL:9')
        renamed = 'SHIFTED_MAP'
        source[1] = caller.replace(name, renamed)
        source[3] = source[3].replace(name, renamed)
        shifted = '\n'.join(source) + '\n'
        assert source[1] != caller and source[3] != lines[header]
        pair = []
        for entry, content in ((name, original), (renamed, shifted)):
            fixture = build({'a.erb': content, 'CSV/FLAG.CSV': '70,時間停止\n'})
            caller_unit, target = unit(fixture), unit(fixture, entry)
            assert not caller_unit.issues and not target.issues, (path, caller_unit.issues, target.issues)
            assert caller_unit.ops[0].value.name.casefold() == entry.casefold()
            ops = target.ops
            wait, ordinary = identify_waits(ops)
            assert wait.timing == 2 and wait.expired is None and wait.deadline is None
            assert wait.ordinary == ordinary.operation_index and ordinary.timing == 0
            assert wait.accepted == ordinary.accepted and ops[wait.guard - 1].kind == 'if'
            assert wait.result_slot == ('RESULTS' if text else 'RESULT')
            assert ops[wait.continuation - 1].kind == 'local-point'
            assert ops[wait.refresh - 1].kind == 'store'
            stop = next(i for i in range(wait.refresh, len(ops)) if ops[i].kind in ('break', 'local-edge'))
            drawing = tuple((o.kind, o.value) for o in ops[wait.refresh - 1:stop + 1])
            assert drawing[-2][0] == 'clear-lines' and drawing[-1][0] == ('break' if text else 'local-edge')
            assert wait.refresh_period == Slot('ANIMATERECOLOREDMAPS', (0,))
            # The ordered clock splits the expression. Verify the saved period
            # and single clock read before passing the arithmetic to Execution.
            stmt = Op('return', wait.refresh_delay, ops[wait.operation_index - 1].at)
            *effects, result = lower_ops([stmt], bindings=grants).nodes
            values = {(4, 1): 80}
            if text:
                assert not effects
            else:
                saved, clock = effects
                assert saved.kind == clock.kind == 'effect'
                assert not saved.value.capability and clock.value.capability == 2 and not clock.value.args
                assert saved.value.destination != clock.value.destination
                period, = saved.value.args
                assert period.tag == 4 and period.value == 1
                values[5, saved.value.destination] = _numeric(period, values)
                values[5, clock.value.destination] = 113
            assert result.kind == 'return'
            delay = _numeric(result.value.value, values)
            pair.append((wait.refresh, drawing, delay, ops[wait.guard - 1].value,
                         ops[wait.continuation - 1].value, ops[wait.operation_index - 1].value))
            yield dict(wait=wait.operation_index, timing=wait.timing, kind=4 if text else 3,
                       refresh=wait.refresh, accepted=wait.accepted, delay=delay, choice=choice)
        assert pair[0][0] < pair[1][0] and pair[0][1:] == pair[1][1:]


def test_map_and_timeout():
    from pathlib import Path
    import subprocess
    from tools.n01.kojo_core import Binding, I64, TEXT, lower_ops
    from tools.n01.wait_intent import identify_waits

    from tools.n01.trace_sources import source_root
    root = Path(__file__).resolve().parents[1]
    erb = source_root() / 'ERB'
    maps = list(_map_sites(erb))
    battle = (erb / 'BATTLE.ERB').read_text(encoding='utf-8-sig').splitlines()
    source = '\n'.join(['@SYSTEM_TITLE', 'CALL ASK_BATTLE(10)', 'RETURN', battle[220], battle[222], *battle[243:256]])
    fixture = build({'a.erb': source + '\n'})
    caller, target = unit(fixture), unit(fixture, 'ASK_BATTLE')
    assert not caller.issues and not target.issues, (caller.issues, target.issues)
    wait, = identify_waits(target.ops)
    assert wait.kind == 'timed-one-text' and wait.timing == 1 and wait.refresh is None
    assert wait.deadline == Slot('制限時間', (0,)) and target.ops[0].value[2] == 1
    assert wait.accepted == wait.expired and target.ops[wait.expired - 1].kind == 'select'
    delay, = caller.ops[0].value.args
    # This probe isolates the authored SELECTCASE continuation. Timed mode
    # markers have separate binary and scheduler coverage.
    body = lower_ops(target.ops[wait.accepted - 1:], source_name=target.name,
                     bindings=[Binding(1, 'read', wait.result_slot, (I64,), TEXT, 1, 1)])
    nodes = []
    for node in body.nodes:
        v = node.value
        if node.kind == 'effect':
            selector, = v.args
            assert not v.capability and selector.tag == 4 and selector.value == 1
            assert len(selector.args) == 1 and selector.args[0].value == 0
            nodes.append(dict(kind='select', slot=v.destination, next=v.next.node))
        elif node.kind == 'branch':
            (test, yes), = v.arms
            cell, label = test.args
            assert test.tag == 6 and cell.tag == 5 and label.tag == 2
            nodes.append(dict(kind='branch', op=test.value, slot=cell.value, text=label.value,
                              yes=yes.node, no=v.otherwise.node))
        else:
            assert node.kind == 'return' and v.kind == 1
            nodes.append(dict(kind='return', value=_numeric(v.value, {})))
    payload = dict(maps=maps, nodes=nodes, wait=wait.operation_index, input=4, timing=wait.timing,
                   delay=delay, fallback=wait.default_value.text, accepted=body.entry, expired=body.entry, late='w')
    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    dll = root / 'tests/kojo-core-tests/bin/Debug/net9.0/KojoCoreTests.dll'
    run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', str(dll), '--wait-probe'],
                         input=json.dumps(payload).encode(), capture_output=True, timeout=15)
    assert run.returncode == 0, run.stderr.decode('utf-8', errors='replace')
    observed = json.loads(run.stdout)
    for row, result in zip(maps, observed.pop('maps'), strict=True):
        assert result['refresh'] == row['refresh'] and result['before'] == 0
        assert result['delay'] == (80 if row['kind'] == 4 else 47)
        assert result['accepted'] == 1 and result['state'] == 2 and result['duplicate'] == 'INPUT_STALE'
        assert result['selected']['Text' if row['kind'] == 4 else 'Scalar'] == row['choice']
    assert observed == dict(result=-1, results='p', cause=2, accepted=1, late='INPUT_STALE', lateState=3)
