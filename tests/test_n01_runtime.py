"""N01 frame checks and the local-only W2 compiler/core integration fixture."""
import json
from pathlib import Path
import subprocess
import unittest
from unittest.mock import Mock

from tools.ci.n01_runtime import exercise


def garden(load=False):
    steps = [('IntValue', ['GARDEN_TITLE'], 0)]
    if not load:
        steps.append(('EnterKey', ['PLANTED:1'], 1))
    steps.extend([('IntValue', ['RESTORED:1' if load else 'RETURNED:7:1', 'MORNING:1'], 1),
                  ('EnterKey', ['SPROUT:2'], 2)])
    frames = []
    for i, (kind, lines, value) in enumerate(steps):
        epoch = 2 if load and i > 0 else 1
        frames.append(dict(SessionId='session', RequestId=i, Revision=i + 10, InputType=kind,
                           LoadEpoch=epoch, LastLoadedSlot=0 if epoch == 2 else None,
                           Lines=lines, TimeoutMs=0, Choices=[], FunctionName='helper',
                           World={'Values': [dict(Key='garden', Value=value, Available=True)]},
                           Receipt=None if load and i == 1 else
                           dict(Outcome='handled', SessionId='session', RequestId=i - 1, Revision=i + 9)))
    return frames


def drive(frames, load=False):
    process, client = Mock(), Mock()
    process.poll.return_value = None
    client.observe.side_effect = [{'frame': f} for f in frames]
    client.submit.side_effect = [dict(queued=q) for q in ([True, False, True] if load else [True, False, True, True])]
    _, trace = exercise((process, client), load)
    return trace, [call.args[1] for call in client.submit.call_args_list]


class NativeBehaviorTests(unittest.TestCase):
    def test_helper_rename_and_cold_restore_keep_the_next_action(self):
        normal, inputs = drive(garden())
        self.assertEqual(inputs, ['1', '1', '', '3'])  # Includes the deliberately stale title submission.
        renamed = garden()
        renamed[1]['FunctionName'] = 'another_helper'
        self.assertEqual(drive(renamed)[0], normal)
        restored, inputs = drive(garden(True), True)
        self.assertEqual(inputs, ['2', '2', '3'])  # Includes deliberately stale pre-load title submission.
        self.assertEqual(restored[-2:], normal[-2:])

    def test_same_prose_cannot_hide_wrong_wait_settlement_or_receipt(self):
        frames = garden()
        frames[1]['InputType'] = 'IntValue'
        with self.assertRaisesRegex(AssertionError, 'Unexpected wait'):
            drive(frames)
        frames = garden()
        frames[-1]['World']['Values'][0]['Value'] = 3
        with self.assertRaisesRegex(AssertionError, 'FLAG:7'):
            drive(frames)
        frames = garden()
        frames[-1]['Receipt']['Revision'] = -1
        with self.assertRaisesRegex(AssertionError, 'consumption receipt'):
            drive(frames)

    def test_branch_order_and_load_replay(self):
        frames = garden()
        frames[-2]['Lines'].reverse()
        with self.assertRaisesRegex(AssertionError, 'Wrong branch'):
            drive(frames)
        wrong_epoch = garden(True)
        wrong_epoch[1]['LoadEpoch'] = 1
        with self.assertRaisesRegex(AssertionError, 'Wrong load boundary'):
            drive(wrong_epoch, True)
        restored = garden(True)
        restored[-2]['Lines'].insert(0, 'PLANTED:1')
        with self.assertRaisesRegex(AssertionError, 'Replayed planting'):
            drive(restored, True)


def test_native_typed_services():
    from tools.n01.terms import Builtin, Literal, native_signature
    from tools.n01.compiler import Op, Span
    from tools.n01.kojo_core import Binding, CoreLoweringError, lower_ops

    assert native_signature('dt.DT_ROW_ADD.ssi') == ((2, 2, 1), 1, 4)
    assert native_signature('dispatch.required_s.0') == ((2, 2), 2, 5)
    for name in ('dt.SQL_EXECUTE.s', 'dt.DT_ROW_ADD.ss', 'dt.DT_COLUMN_NAMES.ss',
                 'dt.DT_CELL_GETF.sis', 'dispatch.i.0i', 'tr.sql', 'aa.clear'):
        assert native_signature(name) is None
    wire = 'dt.DT_EXIST.s'
    ops = [Op('return-method', Builtin(wire, (Literal('table'),)), Span(1, 0, 1))]
    with unittest.TestCase().assertRaises(CoreLoweringError):
        lower_ops(ops, bindings=(Binding(1, 'pure', wire, (2,), 1, 1, 4),))
    program = lower_ops(ops, bindings=(Binding(1, 'effect', wire, (2,), 1, 4, 4),))
    assert [n.tag for n in program.nodes] == [5, 6]
    assert program.nodes[0].entry.flags == 1


def test_core_execution():
    from tools.n01.compiler import lower_core
    from tools.n01.kojo_core import Binding, I64
    from tools.n01.symbols import Symbols

    from tools.n01.trace_sources import source_root
    root = Path(__file__).resolve().parents[1]
    original = (source_root() / 'ERB/口上・メッセージ関連/個人口上'
                / '038 Koishi [こいし]/古明地恋_试制口上v0.053/自作/M_KOJO_K38_514_关系判定.ERB')
    # Fixture vocabulary, not a second expression parser. Let normal CSV resolution
    # replace all named axes before translating the bound column IDs for the probe.
    symbols = Symbols(native=True, methods=frozenset({'关系_514'}), macro_names=set())
    tables = {'MARK': ('反発刻印',), 'CFLAG': ('清い交際', '好感度', '信赖度'),
              'TALENT': ('恋人',), 'ABL': ('欲望', '親密')}
    grants = {}
    for n, (bank, names) in enumerate(tables.items(), 1):
        rows = ''.join(f'{index},{name}\n' for index, name in enumerate(names, 1))
        symbols.table(f'CSV/{bank}.CSV', rows.encode('utf-8-sig'), strict=True)
        grants[n] = Binding(n, 'read', bank, (I64, I64), I64, 1, 1)
    columns = {(bank, d.number): name for (bank, name), d in symbols.names.items()}
    program, = lower_core(original.read_bytes(), author=False, aliases={}, symbols=symbols,
                          bindings=grants.values())
    assert program.source_name == '关系_514' and program.parameters == (I64,) and program.result == I64
    entry = program.node(program.entry).entry
    assert entry.flags == 3 and entry.local_types == (I64,)

    def operand(expr):
        if expr.tag == 1:
            return expr.value
        if expr.tag == 5:
            return ['local', expr.value]
        if expr.tag == 4:
            actor, column = expr.args
            assert column.tag == 1
            bank = grants[expr.value].name
            return ['read', bank, operand(actor), columns.get((bank, column.value), str(column.value))]
        assert expr.tag == 6
        return [expr.value, *map(operand, expr.args)]

    def edge(ref):
        assert ref.block == program.block and 1 <= ref.node <= len(program.nodes)
        return ref.node

    nodes = []
    for node in program.nodes:
        value = node.value
        if node.kind == 'branch':
            (test, yes), = value.arms
            nodes.append(dict(kind='branch', test=operand(test), yes=edge(yes), no=edge(value.otherwise)))
        elif node.kind == 'effect':
            assert value.capability == 0
            rhs, = value.args
            nodes.append(dict(kind='set', slot=value.destination, value=operand(rhs), next=edge(value.next)))
        else:
            assert node.kind == 'return' and value.kind == 3
            nodes.append(dict(kind='return', value=operand(value.value)))

    dotnet = root / '.local/win-wave1/sdk9/dotnet.exe'
    probe = root / 'tests/kojo-core-tests/bin/Debug/net9.0/KojoCoreTests.dll'
    for dating, expected in ((0, 116), (1, 117)):
        # Missing keys fail at the actual host read. The trace also catches duplicate reads.
        reads = {'MARK:38:反発刻印': 0, 'CFLAG:38:3100': 1, 'TALENT:38:恋人': 1,
                 'CFLAG:38:清い交際': dating, 'ABL:38:欲望': 30}
        payload = json.dumps(dict(nodes=nodes, entry=program.entry, reads=reads), ensure_ascii=False)
        run = subprocess.run([str(dotnet) if dotnet.is_file() else 'dotnet', str(probe), '--probe'],
                             input=payload.encode('utf-8'), capture_output=True, timeout=15)
        assert run.returncode == 0, run.stderr.decode('utf-8', errors='replace')
        assert json.loads(run.stdout) == {'result': expected, 'caller': 0, 'reads': list(reads)}

    _check_call_order()


def _check_call_order():
    from tools.n01.compiler import Op, Span, Unit, lower_core
    from tools.n01.kojo_core import Binding, I64, TEXT, VOID, lower_units
    from tools.n01.symbols import Symbols
    from tools.n01.terms import Builtin, Draw, Expr, Literal, Method, Parameter, Slot, Store

    source = b'''@ORDER_CHECK
IF (0 && TOUCH(9)) || (1 || TOUCH(8))
RETURN FLAG:0 + WRAP(2) + (TOUCH(3) ? TOUCH(4) # TOUCH(7))
ENDIF
RETURN 0
@WRAP(ARG)
#FUNCTION
RETURNF TOUCH(ARG)
@TOUCH(ARG)
#FUNCTION
FLAG:0 = ARG
RETURNF ARG
'''
    programs = lower_core(source, author=False, aliases={},
                          symbols=Symbols(native=True, methods=frozenset({'wrap', 'touch'}), macro_names=set()),
                          bindings=(Binding(1, 'read', 'FLAG', (I64,), I64, 1, 1),
                                    Binding(2, 'write', 'FLAG', (I64, I64), VOID, 2, 2)))
    assert all(p.node(1).entry.flags == 1 for p in programs)
    trace = []
    flag = 10

    # The existing K38 probe only transports a single pure body. Follow this
    # fixture's emitted edges, rejecting any implicit call or lazy operator.
    def follow(block, args, *, laps=1, service=None):
        nonlocal flag
        program = programs[block - 1]
        slots = dict(enumerate(args, 1))

        def read(e):
            if e.tag in (1, 3):
                return e.value
            if e.tag == 5:
                return slots[e.value]
            if e.tag == 4:
                assert e.value == 1 and list(map(read, e.args)) == [0]
                trace.append(('read', flag))
                return flag
            if service is not None and e.tag == 2:
                return e.value
            if service is not None and e.tag == 6 and e.value == 5:
                a, b = map(read, e.args)
                return a % b
            assert e.tag == 6 and e.value in (1, 7)
            a, b = map(read, e.args)
            return a + b if e.value == 1 else a != b

        cursor = program.entry
        for _ in range(laps * len(program.nodes)):
            node = program.node(cursor)
            assert node.sources
            v = node.value
            if node.kind == 'return':
                assert v.kind == (1 if block == 1 else 3)
                return read(v.value)
            if node.kind == 'branch':
                edge = next((to for guard, to in v.arms if read(guard)), v.otherwise)
            else:
                actual = tuple(map(read, v.args))
                if node.kind == 'call':
                    assert v.destination and v.target.node == 1
                    slots[v.destination] = follow(v.target.block, actual, service=service)
                elif v.capability == 0:
                    slots[v.destination], = actual
                elif service is not None:
                    assert node.kind == 'effect' and v.destination > 0
                    assert program.node(1).entry.local_types[v.destination - 1] == I64
                    slots[v.destination] = service(v.capability, actual)
                else:
                    assert v.capability == 2 and actual[0] == 0
                    flag = actual[1]
                    trace.append(('write', flag))
                edge = v.next
            assert edge.block == block
            cursor = edge.node
        raise AssertionError('unexpected cycle')

    assert follow(1, ()) == 16
    assert trace == [('read', 10), ('write', 2), ('write', 3), ('write', 4)]

    # Typed linker input, not a name-based substitute for the original ERB.
    # A second pass through WEND must call the method again, but skip both
    # the RHS draw and the loop body when the key is no longer new.
    at = Span(1, 0, 1)
    params = Slot('ARGS', (0,)), Slot('ARG', (0,)), Slot('ARG', (1,))
    test = Method('check', (Literal('gate'), 6, 12))
    local = Slot('LOCAL', (0,))
    once = Builtin('host.once', (Literal('body'), Draw(32768, 7), Draw(11)))
    root = Unit('roll', at, (Op('while', Expr('&&', (test, Draw(2))), at),
                             Op('store', Store(local, once), at), Op('wend', None, at),
                             Op('return', local, at)), ())
    method = Unit('check', at, (Op('return-method', Builtin('host.firsttime', params), at),), (),
                  params=tuple(Parameter(p, d) for p, d in zip(params, (Literal(''), 0, 0))), method=at)
    programs = lower_units((root, method), bindings=(
        Binding(1, 'effect', 'host.random', (I64,), I64, 7, 4),
        Binding(2, 'effect', 'host.firsttime', (TEXT, I64, I64), I64, 4, 4),
        Binding(3, 'effect', 'host.once', (TEXT, I64, I64), I64, 4, 4)))
    assert programs[1].node(1).entry.flags == 1
    events, seen, draws = [], set(), iter((1, 17, 4))

    def service(capability, args):
        events.append((capability, args))
        if capability == 1:
            return next(draws)
        fresh = args not in seen
        seen.add(args)
        return int(fresh)

    assert follow(1, (), laps=2, service=service) == 1
    gate = (2, ('gate', 6, 12))
    assert events == [gate, (1, (2,)), (1, (32768,)), (1, (11,)), (3, ('body', 3, 4)), gate]

    # A pure wrapper can consume a captured result, never the pending effect itself.
    from tools.n01.kojo_core import CoreLoweringError, lower_expr, lower_ops
    from tools.n01.terms import Format, PaddedInteger
    draw = Binding(1, 'effect', 'host.random', (I64,), I64, 7, 4)
    bit = Binding(2, 'pure', 'GETBIT', (I64, I64), I64, 1, 4)
    text = Binding(3, 'pure', 'TOSTR', (I64,), TEXT, 1, 4)
    field = Builtin('GETBIT', (Expr('||', (0, Draw(2))), 0))
    fmt = Format((PaddedInteger(field, 1, None),))
    formatted = lower_ops((Op('return-text-method', fmt, at),), bindings=(draw, bit, text))
    assert formatted.node(1).entry.flags == 1
    assert [n.value.capability for n in formatted.nodes if n.kind == 'effect' and n.value.capability] == [1]
    assert formatted.node(1).tag == 2
    returned, = (n.value for n in formatted.nodes if n.tag == 6)
    conversion = returned.value.args[1]
    getbit, = conversion.args
    assert (returned.kind, conversion.tag, conversion.value, getbit.tag, getbit.value) == (3, 7, 3, 7, 2)
    number = getbit.args[0]
    assert number.tag == 6 and number.value == 16 and number.args[0].tag == 5
    for invalid in (draw, draw._replace(access='pure', mode=1)):
        try:
            lower_expr(fmt, bindings=(invalid, bit, text))
        except CoreLoweringError as exc:
            assert exc.code == ('SPEC_CONFLICT' if invalid == draw else 'CAPABILITY_DENIED')
        else:
            raise AssertionError('effect escaped as a pure expression')
