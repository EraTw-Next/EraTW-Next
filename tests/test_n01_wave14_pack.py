import unittest
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory

from tests.n01_proof import declared_line
from tools.n01.trace_sources import source_root
from tools.n01.batch import Profile, Session
from tools.n01.pack import _pack, _rule_proof


class ProcedureBorrowTests(unittest.TestCase):
    def build(self, source, header=None):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / 'test.erb').write_text('@SYSTEM_TITLE\n' + source, encoding='utf8')
            if header:
                (root / 'vars.erh').write_text(header, encoding='utf8')
            profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')
            return Session().build(root, profile, native=True)

    def test_forward_matrix_and_default(self):
        build = self.build('''#DIM GID
CALL Paint(GID, "layer")
RETURN
@Paint(Handle, Caption, OffsetX = 0)
#DIM REF Handle
#DIMS Caption
#DIM OffsetX
#DIM MATRIX, 5, 5
Handle = OffsetX + 1
CALL Blend(MATRIX, Caption)
RETURN
@Blend(Colors, Shade)
#DIM REF Colors, 0, 0
#DIMS Shade
CALL CopyColors(Colors, 1)
RETURN
@CopyColors(Buffer, MID)
#DIM REF Buffer, 0, 0
#DIM MID
Buffer:LOCAL:(LOCAL:1) = Cube:MID:LOCAL:(LOCAL:1)
RETURN
''', '#DIM Cube, 22, 5, 5\n')
        self.assertFalse([issue for unit in build.files['test.erb'] for issue in unit.issues])
        # Cube is a local declaration proof, not a trusted engine storage bank.
        with self.assertRaisesRegex(ValueError, 'SPEC_CONFLICT: no trusted storage layout'):
            _pack(build)
        root, paint, blend, copy = _rule_proof(build)['units']
        for call, bank in [(root['ops'][0], 'GID'), (paint['ops'][1], 'MATRIX'), (blend['ops'][0], 'Colors')]:
            self.assertEqual(call['value']['args'][0], {'type': 'BorrowedIntVector', 'bank': bank})
        self.assertNotIn('rank', paint['private'][0])
        self.assertEqual(copy['private'][0]['rank'], 2)
        self.assertEqual(paint['params'][2]['default'], 0)
        self.assertIn('REF Colors, 0, 0', build.draft('test.erb'))

    def test_reject_wrong_rank(self):
        build = self.build('#DIM Vector, 25\nCALL FillGrid(Vector)\nRETURN\n'
                           '@FillGrid(Grid)\n#DIM REF Grid, 0, 0\nGrid:0:0 = 1\nRETURN\n')
        self.assertIn('ref-argument', {i.code for i in build.files['test.erb'][0].issues})

    def test_row_and_source_proof(self):
        header = '#DIM Cube, 22, 5, 5\n'
        build = self.build('#DIM Sheet\nCube:Sheet:1:0 = 0, 256, 0, 0, 0\nRETURN\n', header)
        with self.assertRaisesRegex(ValueError, 'SPEC_CONFLICT: no trusted storage layout'):
            _pack(build)
        packet = _rule_proof(build)
        op = packet['units'][0]['ops'][0]
        self.assertEqual(op['kind'], 'integer-list-store')
        self.assertEqual(op['value'][0]['indices'][1:], [1, 0])
        self.assertEqual(build.shared_header(), header)
        self.assertIn('写整数列', build.draft('test.erb'))
        row, = packet['shared']
        declared_line(header.strip(), row, {})
        with self.assertRaises(ValueError):
            declared_line(header.strip(), dict(row, third=6), {})


class PrivateFrameTests(unittest.TestCase):
    def test_checked_text_vector_store_and_read(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.compiler import Op, PrivateText, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Index, SharedTextSlot, Slot, TextStore

        at = Span(1, 0, 8)
        cell = SharedTextSlot('Buffer', (Index(Slot('ARG', (0,))),))
        unit = Unit('paint', at, (
            Op('string-store', TextStore(cell, Slot('LOCALS', (3,))), at),
            Op('text', cell, at), Op('return', 0, at)), (),
            private=(PrivateText('Buffer', 2, True, at, ('seed',), False),))
        grants = read_requirements([(0, unit)])
        self.assertEqual([g.name for g in grants], ['SPLIT_ITEM'])
        nodes = lower_unit(_frame_unit(unit), bindings=grants).nodes
        seed, capture, select, first, left, second, right, say, _ = nodes
        lookup = select.value.args[0]
        self.assertEqual((lookup.tag, lookup.value, lookup.args[3].value), (7, grants[0].id, 2))
        self.assertEqual(seed.value.args[0].value, 'seed')
        self.assertEqual(seed.value.destination, left.value.destination)
        self.assertEqual(len({capture.value.args[0].value, capture.value.destination,
                              left.value.destination, right.value.destination}), 4)
        for label, branch, write in (('0', first, left), ('1', second, right)):
            self.assertEqual(branch.value.arms[0][0].args[1].value, label)
            self.assertEqual(write.value.args[0].value, capture.value.destination)
            self.assertEqual(nodes[write.value.next.node - 1], say)
        test, yes, no = say.value.template[0].value.args
        self.assertEqual(test.args[0], lookup)
        self.assertEqual((yes.value, no.value), (left.value.destination, right.value.destination))

    def test_static_parameter_overrides_initializer(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Parameter, Slot

        at = Span(1, 0, 8)
        cell = Slot('Value', (0,))
        unit = Unit('echo', at, (Op('return', cell, at),), (), (Parameter(cell, 3),),
                    (Private('Value', 1, False, at, (7,)),))
        result, = lower_unit(_frame_unit(unit)).nodes
        self.assertEqual((result.value.value.tag, result.value.value.value), (5, 1))

    def test_static_implicit_axis_reads_previous_invocation(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import Slot, Store

        at = Span(1, 0, 8)
        unit = Unit('advance', at, (
            Op('store', Store(Slot('LOCAL', (0,)), Slot('FLAG', ('cursor',))), at),
            Op('store', Store(Slot('Cursor', (0,)), 1), at), Op('return', 0, at)), (),
            private=(Private('Cursor', 1, False, at),))
        with self.assertRaisesRegex(ValueError, 'unbound private declaration Cursor'):
            _frame_unit(unit)

    def test_split_frame_parameter_and_checked_index(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.compiler import Op, PrivateText, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Literal, Parameter, SharedTextSlot, SplitText

        at = Span(1, 0, 8)
        arg = SharedTextSlot('Words', (0,))
        part = SharedTextSlot('Parts', ('LOCAL',))
        unit = Unit('show', at, (
            Op('split-text', SplitText(arg, Literal('|'), 'Parts', None), at),
            Op('text', part, at), Op('return', 0, at)), (), (Parameter(arg, Literal('')),),
            (PrivateText('Words', 10, True, at, (), False), PrivateText('Parts', 300, True, at, (), False)))
        grants = read_requirements([(0, unit)])
        ids = {g.name: g.id for g in grants}
        framed = _frame_unit(unit)
        nodes = lower_unit(framed, bindings=grants).nodes
        source, count, publish, first = nodes[:4]
        self.assertEqual(source.value.args[0].value, 1)
        self.assertEqual(count.value.capability, ids['host.split_count'])
        self.assertEqual((count.value.args[0].value, count.value.args[1].value, count.value.args[2].value),
                         (source.value.destination, '|', 300))
        self.assertEqual(next(g.mode for g in grants if g.name == 'host.split_count'), 4)
        self.assertEqual(publish.value.capability, ids['write.RESULT'])
        self.assertEqual(publish.value.args[-1].value, count.value.destination)
        item = first.value.args[0].args[1]
        self.assertEqual((item.value, item.args[1].value, item.args[3].value), (ids['SPLIT_ITEM'], '|', 300))
        self.assertEqual(len(nodes[3:-2]), 300)
        self.assertEqual(nodes[-2].value.template[0].value.args[0].args[0].args[3].value, 300)
        self.assertEqual(grants, read_requirements([(0, framed)]))

    def test_local_fill_does_not_clobber_private_vector(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Builtin, Fill, Slot

        at = Span(1, 0, 8)
        unit = Unit('total', at, (
            Op('fill', Fill('Vec', 9), at), Op('fill', Fill('LOCAL', 0), at),
            Op('return', Builtin('SUMARRAY', (Slot('Vec', (0,)),)), at)), (),
            private=(Private('Vec', 2, True, at),), local_size=1)
        a, b, clear, ret = lower_unit(_frame_unit(unit)).nodes
        self.assertEqual(len({a.value.destination, b.value.destination, clear.value.destination}), 3)
        self.assertEqual(tuple(x.value for x in ret.value.value.args), (a.value.destination, b.value.destination))
        with self.assertRaisesRegex(ValueError, 'local extent LOCAL'):
            _frame_unit(replace(unit, local_size=None))

    def test_whole_bank_does_not_authorize_static_or_unbound_borrow(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import BorrowedIntVector, Call, Fill

        at = Span(1, 0, 8)
        unit = Unit('use', at, (Op('fill', Fill('FLAG', 0), at),), (), private=(Private('Vec', 2, False, at),))
        self.assertEqual(_frame_unit(unit).ops, unit.ops)
        with self.assertRaisesRegex(ValueError, 'non-frame vector'):
            _frame_unit(replace(unit, ops=(Op('fill', Fill('Vec', 0), at),)))
        with self.assertRaisesRegex(ValueError, 'unbound private borrow'):
            _frame_unit(replace(unit, ops=(Op('call', Call('leaf', (BorrowedIntVector('Vec'),)), at),)))


class W3PresentationTests(unittest.TestCase):
    def test_ordered_scalar_overloads(self):
        from tools.n01.binary_pack import read_requirements
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import BUILTINS, Symbols
        from tools.n01.terms import _GAME_SCALARS

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          builtins=BUILTINS | _GAME_SCALARS.keys())
        unit, = lower(b'''@SYSTEM_TITLE
PRINTS REPLACE(TOLOWER("Ab"), "(a)", "$1!")
PRINTS SUBSTRING("abc", 1)
PRINTS SUBSTRING("abc", 0, -1)
PRINTS TOSTR(LIMIT(MAX(1,2,3),0,255), "X6")
PRINTS BARSTR(1,2,3)
RETURN GROUPMATCH("a", "a", "b")
''', author=False, aliases={}, symbols=symbols)
        self.assertFalse(unit.issues)
        grants = read_requirements([(0, unit)])
        self.assertTrue(all((g.access, g.mode, g.permission) == ('pure', 1, 4) for g in grants))
        self.assertTrue({'REPLACE', 'TOLOWER', 'SUBSTRING.si', 'SUBSTRING.sii', 'TOSTR.is',
                         'LIMIT', 'MAX.iii', 'BARSTR', 'GROUPMATCH.sss'} <= {g.name for g in grants})
        nodes = lower_unit(unit, bindings=grants).nodes
        self.assertEqual(nodes[0].value.template[0].value.tag, 7)
        self.assertEqual(nodes[-1].value.value.tag, 7)

    def test_standalone_buttons_and_wait(self):
        from tools.n01.binary_pack import _frame_unit, encode_programs, read_requirements
        from tools.n01.binary_verify import verify_package
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import BUILTINS, Symbols
        from hashlib import sha256

        raw = b'''@SYSTEM_TITLE
#DIMS DYNAMIC Caption
Caption '= "go"
FOR LOCAL, 0, 2
PRINTBUTTON Caption, LOCAL
FONTBOLD
PRINTBUTTONC "right", "word"
PRINTBUTTONLC "left", 7
NEXT
HTML_PRINT "<b>ok</b>", 1
FORCEWAIT
PRINTS Caption
INPUT
RETURN
'''
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS))
        self.assertFalse(unit.issues)
        grants = read_requirements([(0, unit)])
        framed = _frame_unit(unit)
        self.assertEqual(grants, read_requirements([(0, framed)]))
        program = lower_unit(framed, bindings=grants)
        effects = [grants[n.value.capability-1] for n in program.nodes if n.tag == 5 and n.value.capability]
        self.assertEqual([g.name for g in effects], ['button.i', 'add-bold', 'button-c.s', 'button-lc.i',
                                                     'html-buffer', 'force-wait'])
        self.assertTrue(all(g.mode == 6 and not g.result for g in effects))
        self.assertEqual([(n.value.kind, n.value.options) for n in program.nodes if n.tag == 4], [(1, ()), (3, ())])
        spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
        data = encode_programs([program], {1: spans}, grants=grants)
        verify_package(data, native=True, tables=())

    def test_adjacent_and_refusals(self):
        from tools.n01.binary_pack import native_policy, read_requirements
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Button, Literal

        a, b, c = Span(1, 0, 1), Span(2, 2, 3), Span(3, 4, 5)
        button = Op('button', Button(Literal('choose'), 19), a)
        unit = Unit('show', a, (button, Op('input-int', None, b), Op('return', 0, c)), ())
        self.assertFalse(read_requirements([(0, unit)]))
        wait = lower_unit(unit).nodes[0]
        self.assertEqual((wait.tag, wait.sources, wait.value.options[0].value.value), (4, (a, b), 19))
        detached = replace(unit, ops=(button, unit.ops[-1]))
        grants = read_requirements([(0, detached)])
        self.assertEqual(lower_unit(detached, bindings=grants).nodes[0].value.next.node, 2)
        # A buffered 1 from another routine must not select option 1 (value 19).
        other = replace(detached, name='other', ops=(Op('button-c', Button(Literal('one'), 1), a), unit.ops[-1]))
        mixed = read_requirements([(0, unit), (1, other)])
        emit, read, _ = lower_unit(unit, bindings=mixed).nodes
        self.assertEqual((emit.tag, emit.value.args[1].value, read.value.kind, read.value.options), (5, 19, 3, ()))
        with self.assertRaisesRegex(ValueError, 'unbound buttons'):
            lower_unit(replace(detached, author=True), bindings=grants)
        for wire in ('TOINT.i', 'GROUPMATCH.si', 'RAND', 'button-c.b'):
            with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([wire])


class Stage4Wave1Tests(unittest.TestCase):
    defaults = {'LOCAL': 200, 'LOCALS': 100}

    def compile_frame(self, unit, *, symbols=None, checked_erh=None):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_unit

        framed = _frame_unit(unit, defaults=self.defaults, symbols=symbols, checked_erh=checked_erh)
        grants = read_requirements([(1, framed)])
        program = lower_unit(framed, bindings=grants)
        effects = [(grants[n.value.capability-1], n.value) for n in program.nodes
                   if n.tag == 5 and n.value.capability]
        return program, grants, effects

    def test_default_fill_and_explicit_locals_index(self):
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = b'''@SYSTEM_TITLE
#LOCALSSIZE 3
VARSET LOCAL
LOCALS '= "a","b","c"
LOCAL += 1
PRINTS LOCALS:(LOCAL-1)
RETURN
'''
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS))
        self.assertFalse(unit.issues)
        program, grants, effects = self.compile_frame(unit)
        fill, = [e for b, e in effects if b.name == 'frame.s.i.fill']
        self.assertEqual(tuple(a.value for a in fill.args), (1, 200, 0, 200, 0))
        read, = [e for b, e in effects if b.name == 'frame.s.s.get']
        self.assertEqual((read.args[0].value, read.args[1].value, read.args[2].tag), (2, 3, 6))
        spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
        verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())

    def test_private_parameter_and_mutable_static_are_not_pure(self):
        from tools.n01.compiler import Op, Private, PrivateText, Span, Unit
        from tools.n01.terms import Literal, Parameter, SharedTextSlot, Slot, Store

        at = Span(1, 0, 8)
        name, counter = SharedTextSlot('V_NAME', (0,)), Slot('CHARA', (0,))
        unit = Unit('pick', at, (Op('store', Store(counter, 1, '+='), at),
                    Op('return-text-method', name, at)), (), (Parameter(name, Literal('')),),
                    (PrivateText('V_NAME', 1, False, at, (), False), Private('CHARA', 1, False, at, (7,))),
                    method=at, returns='str')
        program, _, effects = self.compile_frame(unit)
        self.assertEqual((program.parameters, program.nodes[0].entry.flags), ((2,), 1))
        self.assertTrue(all(b.mode == 3 and b.scope == 1 and not b.owner for b, _ in effects))
        self.assertEqual({(b.name, e.args[0].value) for b, e in effects}, {
            ('frame.s.s.set', 3), ('frame.s.s.get', 3), ('frame.s.i.seed', 4),
            ('frame.s.i.get', 4), ('frame.s.i.set', 4)})

    def test_textr_split_and_lazy_draw_once(self):
        from tools.n01.compiler import Op, Private, PrivateText, Span, Unit
        from tools.n01.terms import Index, Literal, RandomIndex, SharedTextSlot, Slot, SplitText, TextChoice

        at = Span(1, 0, 8)
        count = Slot('L_RESULT', (0,))
        item = SharedTextSlot('STR_ARRAY', (Index(RandomIndex(count)),))
        unit = Unit('pick', at, (
            Op('split-text', SplitText(Slot('ARGS', (0,)), Literal('/'), 'STR_ARRAY', count), at),
            Op('return-text-method', TextChoice(Slot('ARG', (0,)), item, Literal('skip')), at)), (),
            private=(Private('L_RESULT', 1, False, at), PrivateText('STR_ARRAY', 300, True, at, (), False)),
            method=at, returns='str')
        program, _, effects = self.compile_frame(unit)
        split, = [e for b, e in effects if b.name == 'frame.d.s.split' and b.mode == 2]
        self.assertEqual(split.args[1].value, 300)
        guard = program.node(split.next.node).value
        read_count = program.node(guard.arms[0][1].node).value
        draw, = [e for b, e in effects if b.name == 'host.random' and b.mode == 7]
        get, = [e for b, e in effects if b.name == 'frame.d.s.get']
        self.assertEqual(program.node(read_count.next.node).value, draw)
        self.assertEqual(program.node(draw.next.node).value, get)
        self.assertEqual((draw.args[0].value, get.args[2].value), (read_count.destination, draw.destination))
        self.assertEqual(program.node(guard.otherwise.node).value.args[0].value, 'skip')

    def test_indexed_set_evaluates_rhs_before_target(self):
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import Index, RandomIndex, Slot, Store

        at = Span(1, 0, 8)
        dest = Slot('V', (Index(RandomIndex(300)),))
        unit = Unit('paint', at, (Op('store', Store(dest, RandomIndex(9)), at), Op('return', 0, at)), (),
                    private=(Private('V', 300, True, at),))
        program, grants, _ = self.compile_frame(unit)
        rhs = program.nodes[0].value
        index = program.node(rhs.next.node).value
        put = program.node(index.next.node).value
        self.assertEqual((rhs.args[0].value, index.args[0].value), (9, 300))
        self.assertEqual(grants[put.capability-1].name, 'frame.d.i.set')
        self.assertEqual(tuple(a.value for a in put.args), (3, 300, index.destination, rhs.destination))

    def test_fixed_index_cannot_reach_adjacent_private(self):
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import Slot

        at = Span(1, 0, 8)
        unit = Unit('read', at, (Op('return', Slot('LOCAL', (200,)), at),), (),
                    private=(Private('Next', 1, False, at),))
        with self.assertRaisesRegex(ValueError, 'frame bounds LOCAL'):
            self.compile_frame(unit)

    def test_foreign_owner_grant_denied(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_core import lower_unit
        from tools.n01.terms import Slot

        at = Span(1, 0, 8)
        unit = _frame_unit(Unit('read', at, (Op('return', Slot('LOCAL', (0,)), at),), ()), defaults=self.defaults)
        grants = read_requirements([(1, unit)])
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            lower_unit(unit, bindings=[b._replace(owner=17) for b in grants])

    def test_joined_row_add_is_typed_and_writes_result(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, DT_METHODS, Symbols

        raw = b'''@Record
{
DT_ROW_ADD "table",
    "col", 1,
    "note", "x",
}
RETURN
'''
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS | DT_METHODS))
        self.assertFalse(unit.issues)
        program, grants, effects = self.compile_frame(unit)
        row, = [e for b, e in effects if b.name == 'dt.DT_ROW_ADD.ssiss' and b.mode == 4]
        write = program.node(row.next.node).value
        self.assertEqual((grants[write.capability-1].name, write.args[-1].value), ('write.RESULT', row.destination))


class Stage4Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def source(self, body):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = b'@WaveTwo\n' + body + b'\nRETURN\n'
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS))
        self.assertFalse(unit.issues, unit.issues)
        return self.compile_frame(unit)

    def test_native_state_character_and_text_scopes(self):
        from tools.n01.binary_pack import native_policy

        grants, sites = native_policy(['DOWNBASE', 'LINECOUNT', 'write.COUNTER_SIKOU', 'write.DISH_NAME', 'write.TIME'])
        self.assertFalse(sites)
        self.assertEqual({b.name: (b.parameters, b.result, b.mode, b.scope, b.owner) for b in grants}, {
            'DOWNBASE': ((1, 1), 1, 1, 1, 0), 'LINECOUNT': ((), 1, 1, 1, 0),
            'write.COUNTER_SIKOU': ((1, 1, 1), 0, 3, 2, 0),
            'write.DISH_NAME': ((1, 2), 0, 3, 4, 0), 'write.TIME': ((1, 1), 0, 3, 4, 0)})

    def test_no_write_to_pseudo_variable(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['write.LINECOUNT'])

    def test_skip_rect_does_not_fetch_frame_argument(self):
        program, grants, effects = self.source(b'PRINT_RECT 0, 15, LOCAL, 70')
        guard = program.nodes[0].value
        read, = [e for b, e in effects if b.name == 'frame.s.i.get']
        draw, = [e for b, e in effects if b.name == 'print-rect.iiii' and b.mode == 6]
        self.assertEqual(program.node(guard.otherwise.node).value, read)
        self.assertEqual(program.node(read.next.node).value, draw)
        self.assertEqual(guard.arms[0][1], draw.next)
        self.assertEqual(tuple(a.value for a in draw.args), (0, 15, read.destination, 70))

    def test_sprite_crop_is_not_a_pure_function(self):
        _, _, effects = self.source(b'SPRITECREATE "crop", 42, 0, 2, 80, 60')
        crop, = [e for b, e in effects if b.name == 'sprite-create.siiiii' and b.mode == 6]
        self.assertEqual(tuple(a.value for a in crop.args), ('crop', 42, 0, 2, 80, 60))

    def test_html_count_is_not_the_text_element_type(self):
        program, _, effects = self.source(b'HTML_TAGSPLIT "<b>x</b>", LOCALS, LOCAL')
        split, = [e for b, e in effects if b.name == 'frame.s.s.html' and b.result == 1]
        count = program.node(split.next.node).value
        self.assertEqual(tuple(a.value for a in split.args[:2]), (2, 100))
        self.assertEqual(tuple(a.value for a in count.args), (1, 200, 0, split.destination))

    def test_matrix_row_materializes_before_first_write(self):
        program, _, effects = self.source(b'#DIM DYNAMIC MATRIX_DATA, 5, 5\n'
                                          b'MATRIX_DATA:3:0 = 0, 0, 0, LIMIT(LOCAL, 1, 256), 0')
        read, = [e for b, e in effects if b.name == 'frame.s.i.get']
        writes = [e for b, e in effects if b.name == 'frame.d.i.set']
        saved = program.node(read.next.node).value
        self.assertEqual(program.node(saved.next.node).value, writes[0])
        self.assertEqual([e.args[2].value for e in writes], [15, 16, 17, 18, 19])
        self.assertEqual(writes[3].args[-1].value, saved.destination)

    def test_empty_parentheses_keep_catch_dispatch(self):
        program, _, effects = self.source(b'TRYCCALLFORM COM_NAME{LOCAL}()\nLOCAL = 1\nCATCH\nLOCAL = 2\nENDCATCH')
        call, = [e for b, e in effects if b.name == 'dispatch.try' and b.mode == 5]
        branch = program.node(call.next.node).value
        self.assertEqual(len(call.args), 1)
        self.assertEqual(program.node(branch.arms[0][1].node).value.args[-1].value, 1)
        self.assertEqual(program.node(branch.otherwise.node).value.args[-1].value, 2)


class W3NativeEndTests(unittest.TestCase):
    def lower(self, raw):
        from tools.n01.binary_pack import read_requirements
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import Symbols

        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(),
            methods=('searchrow', 'pickword', 'nobody'), text_methods=frozenset({'pickword'})))
        self.assertFalse(unit.issues)
        grants = read_requirements([(0, unit)])
        return lower_unit(unit, bindings=grants).nodes, {b.id: b.name for b in grants}

    def test_integer_next_preserves_written_result(self):
        nodes, names = self.lower(b'''@SearchRow
#FUNCTION
FOR LOCAL, 0, 2
IF LOCAL
RESULT = 9
RETURNF 7
ENDIF
NEXT
''')
        exits = [(n.value.kind, n.value.value.value, n.sources[0].line) for n in nodes if n.tag == 6]
        self.assertEqual(exits, [(3, 7, 6), (3, 0, 8)])
        self.assertEqual(nodes[2].value.otherwise.node, len(nodes))
        self.assertEqual([(names[n.value.capability], n.value.args[-1].value)
                          for n in nodes if n.tag == 5 and n.value.capability], [('write.RESULT', 9)])

    def test_text_endif_has_no_result_write(self):
        nodes, names = self.lower(b'@PickWord\n#FUNCTIONS\nIF LOCAL\nRETURNF "kept"\nENDIF\n')
        self.assertFalse(names)
        guard, yes, no = nodes
        self.assertEqual((guard.value.arms[0][1].node, guard.value.otherwise.node), (2, 3))
        self.assertEqual([(n.value.kind, n.value.value.value) for n in (yes, no)], [(3, 'kept'), (3, '')])

    def test_mixed_procedure_exit(self):
        nodes, names = self.lower(b'@CheckRow\nIF LOCAL\nRETURN LOCAL + 7\nENDIF\n')
        guard, saved, write, yes, clear, no = nodes
        self.assertEqual((guard.value.arms[0][1].node, guard.value.otherwise.node), (2, 5))
        self.assertEqual([names[n.value.capability] for n in (write, clear)], ['write.RESULT'] * 2)
        self.assertEqual((saved.value.destination, write.value.args[-1]), (yes.value.value.value, yes.value.value))
        self.assertEqual([v.value for v in clear.value.args], [0, 0])
        self.assertEqual((no.value.kind, no.value.value.value, no.sources[0].line), (1, 0, 4))

    def test_empty_method_is_not_a_default(self):
        with self.assertRaisesRegex(ValueError, 'incomplete/duplicate'):
            self.lower(b'@NoBody\n#FUNCTION\n')


class Stage5Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage4Wave2Tests.source

    def test_infix_callback_is_limited_by_actual_literal_calls(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.binary_pack import _closed_unit
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, PackageNames, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        units = lower(b'@StartMenu\nCALL PickMenu("RED", 3)\nRETURN\n'
                      b'@PickMenu(ARGS, ARG)\nCALLFORM PICK_%ARGS%_MENU(ARG, 7)\nRETURN\n'
                      b'@PICK_RED_MENU(ARG, ARG:1)\nRETURN\n@PICK_BLUE_MENU(ARG)\nRETURN\n',
                      author=False, aliases={}, symbols=symbols)
        package = PackageNames(labels=Counter(u.name for u in units))
        linked = bind({'menu': units}, package=package, writer_symbols=symbols, engine_order=('menu',))['menu']
        self.assertFalse(linked[1].issues, linked[1].issues)
        closed = _closed_unit(linked[1], package.labels, True)
        self.assertEqual([o.value.name for o in closed.ops if o.kind == 'call'], ['pick_red_menu'])
        self.assertIn('host.call_missing', [o.kind for o in closed.ops])

    def test_jump_uses_full_key_and_per_target_defaults(self):
        from tools.n01.binary_pack import _closed_unit, read_requirements
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_core import lower_units
        from tools.n01.terms import Format, Parameter, Slot

        at = Span(1, 0, 8)
        form = Format(('K', Slot('ARGS', (0,)), '_COM_', Slot('ARG', (0,))))
        rows = (('k_a_com_1', ()), ('k_a_can_com_1', ('default',)))
        owner = Unit('router', at, (Op('try-catch-jump-form', form, at, routes=rows),
                     Op('catch', None, at), Op('return', -1, at), Op('end-catch', None, at)), ())
        first = Unit(rows[0][0], at, (Op('return', 1, at),), ())
        second = Unit(rows[1][0], at, (Op('return', 2, at),), (), (Parameter(Slot('ARG', (0,)), 8),))
        units = (_closed_unit(owner, dict(rows), True), first, second)
        program, *_ = lower_units(units, bindings=read_requirements(enumerate(units, 1)))
        self.assertEqual([(n.value.target.block, tuple(a.value for a in n.value.args))
                          for n in program.nodes if n.tag == 7], [(2, ()), (3, (8,))])
        self.assertEqual(program.nodes[-1].value.value.value, -1)

    def test_foreign_name_is_not_a_public_or_shared_target(self):
        from tools.n01.batch import _w3_target_locations
        caller, target = ('a', 0), ('b', 0)
        self.assertEqual(_w3_target_locations('pick', caller, {'pick': [target]},
                         scopes={caller: (5, 'A'), target: (5, 'B')}), ())

    def test_postfix_is_inside_the_short_circuit_arm(self):
        program, _, effects = self.source(b'#DIM DYNAMIC IDX\nLOCAL = ARG && INRANGE(IDX++, 0, 6)')
        post, = [e for b, e in effects if b.name == 'frame.d.i.postinc' and b.permission == 2]
        branch, = [n.value for n in program.nodes if n.tag == 2]
        self.assertEqual(program.node(branch.arms[0][1].node).value, post)
        self.assertNotEqual(branch.arms[0][1], branch.otherwise)

    def test_charatu_postdecrement_after_source(self):
        program, _, effects = self.source(b"#DIM IDX\nLOCALS '= CHARATU(LOCALS:1, IDX--)")
        read, = [e for b, e in effects if b.name == 'frame.s.s.get']
        post, = [e for b, e in effects if b.name == 'frame.s.i.postdec']
        self.assertEqual(program.node(read.next.node).value, post)

    def test_numeric_toint_identity_requires_ordered_game_profile(self):
        from tools.n01.symbols import BUILTINS, Symbols
        from tools.n01.terms import Invalid, expression
        profile = Symbols(native=True, engine_ordered=True, game=True, builtins=BUILTINS)
        self.assertEqual(expression('TOINT(3)', profile), 3)
        with self.assertRaisesRegex(Invalid, 'builtin-arguments'):
            expression('TOINT(3)', replace(profile, game=False))
        with self.assertRaisesRegex(Invalid, 'builtin-arguments'):
            expression('TOINT(3, 4)', profile)

    def test_text_search_holes_and_exact_flag(self):
        program, _, effects = self.source(b'LOCAL = FINDELEMENT(LOCALS, ESCAPE(ARGS:0), , , 1)')
        bounds, = [e for b, e in effects if b.name == 'frame.s.s.range']
        find, = [e for b, e in effects if b.name == 'frame.s.s.find' and b.permission == 1]
        self.assertEqual(tuple(a.value for a in bounds.args), (2, 100, 0, 100, 1, 0))
        self.assertEqual((find.args[2].tag, find.args[2].value, find.args[3].type), (5, bounds.destination, 2))
        self.assertEqual(program.node(bounds.next.node).value, find)

    def test_frame_match_checks_range_before_single_needle_read(self):
        program, _, effects = self.source(b'LOCAL = MATCH(LOCAL, LOCAL:1, 0, LOCAL:2)')
        bound, = [e for b, e in effects if b.name == 'frame.s.i.range']
        hits, = [e for b, e in effects if b.name == 'frame.s.i.match']
        reads = [e for b, e in effects if b.name == 'frame.s.i.get']
        self.assertEqual(len(reads), 2)
        needle = program.node(bound.next.node).value
        self.assertEqual((needle.args[2].value, hits.args[-1].value), (1, needle.destination))
        self.assertEqual(program.node(needle.next.node).value, hits)


class Stage6Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage4Wave2Tests.source

    def test_shared_read_and_write_shapes(self):
        from tools.n01.binary_pack import native_policy

        grants, sites = native_policy(['MAGIC_DLC', 'CHILD_INDEPENDENT', 'MUSHI_NAME', 'DRAWLINESTR',
                                       'write.custom_button_name', 'write.MASTERNAME', 'write.有主语',
                                       'write.DOUBLE_MESSAGE_BLOCKED', 'write.Setting_FLAG', 'write.LAST_BGI_GID'])
        self.assertFalse(sites)
        self.assertTrue(all(g.owner == 0 for g in grants))
        self.assertEqual({g.name: (g.parameters, g.result, g.mode, g.scope) for g in grants}, {
            'MAGIC_DLC': ((1,), 1, 1, 1), 'CHILD_INDEPENDENT': ((1, 1), 1, 1, 1),
            'MUSHI_NAME': ((1,), 2, 1, 1), 'DRAWLINESTR': ((), 2, 1, 1),
            'write.custom_button_name': ((1, 1, 2), 0, 3, 2), 'write.MASTERNAME': ((1, 2), 0, 3, 2),
            'write.有主语': ((1, 1), 0, 3, 4), 'write.DOUBLE_MESSAGE_BLOCKED': ((1, 1), 0, 3, 4),
            'write.Setting_FLAG': ((1, 1), 0, 3, 4), 'write.LAST_BGI_GID': ((1, 1), 0, 3, 4)})

    def test_read_does_not_authorize_write(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['MAGIC_DLC', 'write.MAGIC_DLC'])

    def test_clock_statement_and_expression_are_distinct_effects(self):
        _, grants, effects = self.source(b'GETTIME\nLOCAL = GETTIME()')
        self.assertNotIn('GETTIME', {g.name for g in grants})
        self.assertEqual({(b.name, b.result, bool(e.destination)) for b, e in effects if b.mode == 4},
                         {('get-time', 0, False), ('host.clock', 1, True)})

    def test_layout_and_live_array_queries(self):
        _, grants, effects = self.source(b'LOCAL = GETCONFIG("FONT SIZE")\nLOCAL:1 = VARSIZE("ITEM")\n'
                                         b'LOCAL:2 = FINDELEMENT(TARGET, 0)\nREDRAW 1')
        self.assertEqual({b.name: b.parameters for b in grants if b.access == 'pure'}, {
            'GETCONFIG': (2,), 'query.VARSIZE.ITEM.0': (), 'query.FINDELEMENT.TARGET.0': (1, 1)})
        redraw, = [e for b, e in effects if b.name == 'redraw' and b.mode == 6]
        self.assertEqual(redraw.args[0].value, 1)

    def test_graphics_sequence_and_matrix_in_native_package(self):
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = b'''@SYSTEM_TITLE
#DIM DYNAMIC CN_CM,5,5
CBGCLEAR
GDISPOSE 42
TEXT_BGC_OFF
CN_CM:3:0 = 0,0,0,LIMIT(250,1,256),0
GCREATE 42,80,60
GDRAWSPRITE 42,"layer",0,0,80,60,CN_CM:0:0
CBGSETG 42,0,0,1000
TEXT_BGC_ON 16777215,100
RETURN
'''
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS))
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        steps = []
        node = program.node(1)
        while node.tag == 5 and len(steps) < len(program.nodes):
            steps.append(node.value)
            node = program.node(node.value.next.node)
        self.assertEqual(node.tag, 6)
        self.assertEqual([grants[e.capability-1].name for e in steps if e.capability and grants[e.capability-1].mode == 6],
                         ['gfx.cbgclear.0', 'gfx.gdispose.i', 'text-bgc-off', 'gfx.gcreate.iii',
                          'gfx.gdraw-sprite.isiiiim', 'gfx.cbgsetg.iiii', 'text-bgc-on'])
        draw, = [e for b, e in effects if b.name == 'gfx.gdraw-sprite.isiiiim']
        reads = [e for e in steps if e.capability and grants[e.capability-1].name == 'frame.d.i.get']
        self.assertEqual([e.args[2].value for e in reads], list(range(25)))
        self.assertEqual([a.value for a in draw.args[6:]], [e.destination for e in reads])
        spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
        verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())

    def test_matrix_does_not_wrap_across_rows(self):
        with self.assertRaisesRegex(ValueError, 'frame bounds CN_CM'):
            self.source(b'#DIM DYNAMIC CN_CM,6,5\nGDRAWSPRITE 1,"layer",0,0,1,1,CN_CM:0:1')

    def test_graphics_file_method_has_no_grant(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['gfx.gcreatefromfile.is'])

    def test_lazy_coordinates_reject_clock(self):
        with self.assertRaisesRegex(ValueError, 'graphics lazy operands'):
            self.source(b'CBGSETG 42,GETTIME(),0,1')


class Stage6Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage4Wave2Tests.source

    def units(self, raw, text_methods=(), *, int_methods=()):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols
        from tools.n01.terms import _GAME_SCALARS

        return lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), methods=text_methods + int_methods,
            text_methods=frozenset(text_methods), builtins=BUILTINS | _GAME_SCALARS.keys()))

    def test_round_power_preserves_float_tree_until_set(self):
        unit, = self.units(b'@Scale(ARG)\n#FUNCTION\n#DIM DYNAMIC TotalCost\n'
                           b'TotalCost = ROUND(500 * POWER(1.4, ARG - 1))\nRETURNF TotalCost\n', int_methods=('scale',))
        self.assertFalse(unit.issues, unit.issues)
        program, grants, _ = self.compile_frame(unit)
        helper, = [b for b in grants if b.access == 'pure']
        self.assertEqual((helper.name, helper.parameters, helper.mode, helper.result),
                         ('fp.idiispmr', (1, 2, 1, 1), 1, 1))
        tree, = program.node(1).value.args
        self.assertEqual((tree.tag, tree.value), (7, helper.id))
        self.assertEqual([(arg.tag, arg.value) for arg in tree.args], [(1, 500), (2, '1.4'), (5, 1), (1, 1)])

    def test_numeric_toint_reports_original_line(self):
        from tools.n01.terms import Builtin, Literal, Slot
        raw = b'@Cast\nLOCAL = 3\nLOCAL = TOINT(LOCAL * 0.5)\nRETURN\n'
        unit, = self.units(raw)
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual((unit.ops[1].at.line, unit.ops[1].value.value),
                         (3, Builtin('ft.idm', (Slot('LOCAL', (0,)), Literal('0.5')))))
        bad, = self.units(raw.replace(b'0.5)', b'0.5, 1)'))
        self.assertEqual((bad.issues[0].code, bad.issues[0].at.line), ('builtin-arguments', 3))

    def test_float_helper_cannot_capture_effects_or_invalid_stack(self):
        from tools.n01.terms import pure_signature

        unit, = self.units(b'@UnsafeScale\nLOCAL = ROUND(1.25 * GETTIME())\nRETURN\n')
        self.assertEqual(unit.issues[0].code, 'float-operand')
        self.assertIsNone(pure_signature('fp.dpm'))
        self.assertIsNone(pure_signature('fp.di'))

    def test_relic_arrays_read_only(self):
        from tools.n01.binary_pack import native_policy

        names = ['锻税_遗物展示', '锻税_遗物_效1', '锻税_遗物_效1A', '锻税_遗物_效2', '锻税_遗物_效2A']
        grants, _ = native_policy(names)
        self.assertEqual({g.name: (g.access, g.parameters, g.result) for g in grants},
                         dict.fromkeys(names, ('read', (1,), 1)))
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['write.锻税_遗物展示'])

    def test_static_search_remove_and_clear(self):
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package

        raw = b'''@SYSTEM_TITLE
#DIMS LabelList,101
#DIM AmountList,101
#DIM FoundAt
FoundAt = FINDELEMENT(LabelList, ESCAPE(ARGS:0), 1,,1)
SIF FoundAt <= 0
    THROW missing %ARGS:0%
AmountList:FoundAt *= ARG:0
ARRAYREMOVE LabelList, FoundAt, 1
ARRAYREMOVE AmountList, FoundAt, 1
VARSET LabelList
VARSET AmountList
RETURN
'''
        unit, = self.units(raw)
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        removes = [(b.name, b.permission, e.args[1].value, e.args[2].tag) for b, e in effects if b.name.endswith('.remove')]
        self.assertCountEqual(removes, [('frame.s.s.remove', 2, 101, 5), ('frame.s.i.remove', 2, 101, 5)])
        self.assertEqual({b.name for b, _ in effects if b.name.endswith(('.fill', '.find'))},
                         {'frame.s.s.fill', 'frame.s.i.fill', 'frame.s.s.find'})
        spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
        verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())

    def test_zero_count_does_not_dereference_index(self):
        _, _, effects = self.source(b'#DIM DYNAMIC Bucket,4\nARRAYREMOVE Bucket,4,0')
        removal, = [e for b, e in effects if b.name == 'frame.d.i.remove']
        self.assertEqual([a.value for a in removal.args[1:]], [4, 4, 0])

    def test_method_chain_keeps_throw_and_default_text_argument(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_units

        units = self.units(b'''@CreateValue(ARGS, ARG)
#FUNCTIONS
RETURNF RelayValue(ARGS, , ARG)
@RelayValue(ARGS:0, ARGS:1, ARG)
#FUNCTIONS
RETURNF KeepValue("NEW", ARGS:0, ARGS:1, ARG)
@KeepValue(CommandKey, ARGS:0, ARGS:1, ARG:0, ARG:1)
#FUNCTIONS
#DIMS CommandKey
#DIM HistoryList,101
SELECTCASE CommandKey
CASE "NEW"
    SIF !STRLENS(ARGS:0)
        THROW missing {ARG:0}
    HistoryList:1 = ARG:0
CASEELSE
    THROW unknown
ENDSELECT
''', ('createvalue', 'relayvalue', 'keepvalue'))
        self.assertFalse([issue for u in units for issue in u.issues])
        framed = [_frame_unit(u, defaults=self.defaults) for u in units]
        grants = read_requirements(enumerate(framed, 1))
        create, relay, keep = lower_units(framed, bindings=grants)
        call, = [n.value for n in create.nodes if n.tag == 7]
        self.assertEqual((call.args[1].tag, call.args[1].value), (2, ''))
        self.assertTrue(any(n.tag == 7 for n in relay.nodes))
        throw, = [b for b in grants if b.name == 'host.throw']
        self.assertEqual((throw.mode, throw.parameters, throw.result), (4, (2,), 0))
        self.assertEqual(sum(n.tag == 5 and n.value.capability == throw.id for n in keep.nodes), 2)


class Stage6Wave3Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage4Wave2Tests.source

    def test_whole_register_defaults_and_following_write(self):
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = b'@SYSTEM_TITLE\nVARSET RESULTS\nVARSET RESULT:0\nRESULTS = label\nRETURN 0\n'
        unit, = lower(raw, author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS))
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.mode, b.permission, b.scope, e.args[0].value) for b, e in effects[:2]],
                         [('fill.0.RESULTS', 3, 2, 4, ''), ('fill.0.RESULT', 3, 2, 4, 0)])
        self.assertEqual(effects[2][0].name, 'write.RESULTS')
        spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
        verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())

    def test_text_source_is_sampled_once(self):
        _, _, effects = self.source(b'#DIMS BadgeText\nVARSET RESULTS, BadgeText')
        read, = [e for b, e in effects if b.name == 'frame.s.s.get']
        fill, = [e for b, e in effects if b.name == 'fill.0.RESULTS']
        self.assertEqual([(a.tag, a.value) for a in fill.args], [(5, read.destination)])

    def test_end_then_start_then_source_are_not_scalar_set_order(self):
        program, grants, _ = self.source(b'VARSET RESULT, GETTIME(), LOCAL:1, LOCAL:2')
        node = program.node(1)
        steps = []
        while node.tag == 5 and len(steps) < len(program.nodes):
            if node.value.capability:
                steps.append((grants[node.value.capability - 1].name, node.value))
            node = program.node(node.value.next.node)
        self.assertEqual([name for name, _ in steps[:4]], ['frame.s.i.get', 'frame.s.i.get', 'host.clock', 'fill.2.RESULT'])
        self.assertEqual([e.args[2].value for _, e in steps[:2]], [2, 1])
        self.assertEqual([a.value for a in steps[3][1].args], [e.destination for _, e in steps[:3]])

    def test_range_shapes_preserve_empty_reversed_and_omitted_end(self):
        _, _, effects = self.source(b'VARSET RESULTS, "x", 5, 2\nVARSET RESULT, 8, 3, 3\nVARSET RESULT, 7, 1')
        self.assertEqual([(b.name, tuple(a.value for a in e.args)) for b, e in effects if b.name.startswith('fill.')],
                         [('fill.2.RESULTS', (2, 5, 'x')), ('fill.2.RESULT', (3, 3, 8)), ('fill.1.RESULT', (1, 7))])

    def test_fill_grants_exclude_character_readonly_and_forged_names(self):
        from tools.n01.binary_pack import native_policy

        grants, _ = native_policy(['fill.0.DISH_ING', 'BATHROBE_SWITCH'])
        self.assertEqual({b.name: (b.parameters, b.permission) for b in grants},
                         {'fill.0.DISH_ING': ((1,), 2), 'BATHROBE_SWITCH': ((1,), 1)})
        for name in ('fill.0.MASTERNAME', 'fill.0.CFLAG', 'fill.0.BATHROBE_SWITCH', 'fill.3.RESULT', 'fill.0.Invented'):
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([name])


class Stage7Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage4Wave2Tests.source

    def test_bit_order_and_late_fault(self):
        program, grants, _ = self.source(b'SETBIT FLAG:TARGET, 63, LOCAL, 64')
        node = program.node(1)
        steps = []
        while node.tag == 5 and node.sources[0].line == 2:
            effect = node.value
            steps.append(grants[effect.capability-1].name if effect.capability else effect.args[0])
            node = program.node(effect.next.node)
        self.assertEqual([s if isinstance(s, str) else s.tag for s in steps],
                         [6, 'write.FLAG', 'frame.s.i.get', 5, 6, 6, 'write.FLAG', 1, 6, 6, 'write.FLAG'])
        self.assertEqual((steps[0].value, steps[0].args[1].value), (18, -(1 << 63)))
        self.assertEqual(steps[7].value, 64)
        for shift in (steps[4], steps[8]):
            check, pos = shift.args
            self.assertEqual((shift.value, check.tag, grants[check.value-1].name, check.args[1]),
                             (21, 7, 'GETBIT', pos))

    def test_static_bits_are_effects_and_getbit_writes_result(self):
        program, grants, effects = self.source(b'#DIM BitBank, 4\nCLEARBIT BitBank:LOCAL, 0\n'
                                               b'INVERTBIT LOCAL, 1, 1\nGETBIT LOCAL, 1')
        self.assertEqual(sum(b.name == 'frame.s.i.set' for b, _ in effects), 3)
        self.assertEqual(sum(b.name == 'frame.s.i.get' and e.args[0].value == 1 for b, e in effects), 5)
        ops = [n.value.args[0] for n in program.nodes if n.tag == 5 and not n.value.capability
               and n.value.args[0].tag == 6]
        self.assertEqual([v.value for v in ops], [17, 19, 19])
        self.assertEqual(ops[0].args[1].value, 20)
        result = next(e for b, e in effects if b.name == 'write.RESULT')
        self.assertTrue(any(n.tag == 5 and n.value.args[-1].tag == 7 and
                            grants[n.value.args[-1].value-1].name == 'GETBIT' for n in program.nodes))
        self.assertEqual(result.args[0].value, 0)

    def test_method_bit_write_is_not_pure(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          methods=('markonce',), builtins=BUILTINS)
        symbols.header('DIM.ERH', b'#DIM DOUBLE_MESSAGE_BLOCKED, 300\n')
        unit, = lower(b'@MarkOnce\n#FUNCTION\nSETBIT DOUBLE_MESSAGE_BLOCKED:TARGET, 1\nRETURNF 1\n',
                      author=False, aliases={}, symbols=symbols)
        program, grants, effects = self.compile_frame(unit)
        self.assertEqual(program.node(1).entry.flags, 1)
        self.assertEqual([b.name for b, _ in effects], ['write.DOUBLE_MESSAGE_BLOCKED'])
        self.assertIn('DOUBLE_MESSAGE_BLOCKED', {b.name for b in grants})

    def test_weather_and_counter_are_read_only(self):
        from tools.n01.binary_pack import native_policy

        grants, _ = native_policy(['IS_RAINY_SEASON2', 'MASTER_COUNTER_RECORD'])
        self.assertEqual([(g.parameters, g.result, g.permission) for g in grants], [((1,), 1, 1), ((1, 1), 1, 1)])
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['write.IS_RAINY_SEASON2'])

    def test_tr_db_exact_source_and_all_predecessors(self):
        from tools.n01.binary_pack import read_requirements
        from tools.n01.compiler import TR_INIT_PATH, lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = (source_root() / TR_INIT_PATH).read_bytes()
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        unit, = lower(raw, author=False, aliases={}, symbols=symbols, source_path=TR_INIT_PATH)
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.params, ())
        self.assertEqual([o.at.line for o in unit.ops if o.kind == 'call'], list(range(50, 61)))
        self.assertEqual([(o.at.line, o.kind, o.value) for o in unit.ops if o.kind.startswith('host.tr_')],
                         [(61, 'host.tr_connect', None), (62, 'host.tr_csv', None), (63, 'host.tr_taste', None)])
        grants = [g for g in read_requirements([(1, unit)]) if g.name.startswith('host.tr_')]
        self.assertEqual([(g.mode, g.scope, g.parameters, g.result) for g in grants], [(4, 1, (), 0)] * 3)
        for source, path in ((raw, 'ERB/TITLE.ERB'), (raw.replace(b'TR_DB', b'OTHER_DB'), TR_INIT_PATH)):
            rejected, = lower(source, author=False, aliases={}, symbols=symbols, source_path=path)
            self.assertTrue(rejected.issues)

    def test_static_unique_counts_failed_declarations_and_propagates(self):
        from hashlib import sha256
        from tools.n01.batch import Source
        from tools.n01.binary_pack import full_layout
        from tools.n01.compiler import lower
        from tools.n01.kojo_candidate import FullInventory
        from tools.n01.symbols import Symbols

        symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
        units, scopes = [], {}
        for i, raw in enumerate((b'@SYSTEM_TITLE\nCALL OuterLeaf\nRETURN\n',
                                 b'@OuterLeaf\nCALL InnerLeaf\nRETURN\n', b'@InnerLeaf\nRETURN\n')):
            src = Source(f'ERB/Static{i}.ERB', sha256(raw).hexdigest(), 'utf-8')
            unit, = lower(raw, author=False, aliases={}, symbols=symbols)
            self.assertFalse(unit.issues, unit.issues)
            units.append((src, unit, None))
            scopes[src.path, 1] = ('public', 0xffffffff) if not i else (i, 'owner', (str(i),))
        inventory = FullInventory(tuple(s for s, _, _ in units), units, [], {}, {}, {}, {}, {}, True,
                                  symbols=symbols, scopes=scopes)
        self.assertTrue(full_layout(inventory, {'op': {}})[1]['titleBound'])
        failed = replace(inventory, units=units[:-1] + [(src, unit, 'blocked declaration')], blocked=[])
        metrics = full_layout(failed, {'op': {}})[1]
        self.assertFalse(metrics['titleBound'])
        self.assertIn('blocked dependency: innerleaf', metrics['unitFailures'])
        other = replace(src, path='ERB/Conflict.ERB')
        scopes[other.path, 1] = (3, 'owner', ('3',))
        conflict = replace(inventory, manifest=inventory.manifest + (other,),
                           units=units + [(other, unit, 'conflict')], blocked=[])
        metrics = full_layout(conflict, {'op': {}})[1]
        self.assertFalse(metrics['titleBound'])
        self.assertIn('blocked dependency: outerleaf', metrics['titleFailure'])
        self.assertIn('SPEC_CONFLICT: ambiguous or foreign static target innerleaf', metrics['unitFailures'])

    def test_fairy_edges_require_direct_call_digest_and_signature(self):
        from tools.n01 import kojo_common as common, kojo_fairies as fair
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_candidate import _explicit_shared_edges
        from tools.n01.terms import Method, Parameter, Slot

        def row(actor, name, digest, kind='auxiliary'):
            return dict(name=name, actor=actor, path=fair.DIR[actor] + name + '.ERB', author=fair.AUTHOR,
                        status='added', conflict=False, raw_hash=digest, kind=kind)

        rows = [row(5, common._TF, common._HELPER)] + [row(i, f'm_kojo_k{i}_1', d, 'resolver')
                                                        for i, d in common._REGISTERS.items()]
        at = Span(1, 0, 1)
        units = []
        for name, (digest, params) in common._FAIRY_METHODS.items():
            rows.append(row(5, name, digest))
            helper = Unit(name, at, (Op('return-method', 1, at),), (), method=at, returns='int',
                          params=tuple(Parameter(Slot(p, (0,)), 0) for p in params))
            units.append((fair.BOOKS[5], helper))
            for actor in (6, 7):
                call = Method(name, (actor,) if len(params) == 1 else (actor, 51))
                units.append((fair.BOOKS[actor], Unit('caller', at, (Op('foreground', call, at),), ())))
        edges = _explicit_shared_edges(rows, units)
        self.assertEqual({(book[0], name) for (book, name), owner in edges.items() if owner == fair.BOOKS[5]},
                         {(i, n) for i in (6, 7) for n in ('tf_player_name', 'tf_text_color', 'tfdp_taste')})
        units.pop()
        self.assertNotIn((fair.BOOKS[7], 'tfdp_taste'), _explicit_shared_edges(rows, units))
        units[3] = (fair.BOOKS[5], replace(helper, params=()))
        rows[-2]['raw_hash'] = '0' * 64
        self.assertEqual({name for _, name in _explicit_shared_edges(rows, units)}, {common._TF})


class Stage8Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_active_name_write_and_read_share_the_same_bank(self):
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import Literal, SharedTextSlot, Slot, TextStore

        at = Span(1, 0, 8)
        cell = SharedTextSlot('KOJO_ACTIVE_NAME', (299,))
        unit = Unit('active', at, (Op('string-store', TextStore(cell, Literal('A')), at),
            Op('string-store', TextStore(Slot('RESULTS', (0,)), cell), at), Op('return', 0, at)), ())
        _, grants, effects = self.compile_frame(unit)
        store, = [e for b, e in effects if b.name == 'write.erh.KOJO_ACTIVE_NAME' and b.mode == 3]
        self.assertEqual([arg.value for arg in store.args], [299, 'A'])
        read, = [e.args[-1] for b, e in effects if b.name == 'write.RESULTS']
        self.assertEqual((grants[read.value-1].name, grants[read.value-1].mode, read.args[0].value),
                         ('erh.KOJO_ACTIVE_NAME', 1, 299))

    def test_erh_does_not_admit_system_or_forged_names(self):
        from tools.n01.binary_pack import native_policy

        for wire in ('write.erh.RESULT', 'write.erh.LOCAL', 'write.erh.KOJO_ACTIVE_NAME.other'):
            with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([wire])

    def test_keyword_index_and_getnum_have_distinct_endpoints(self):
        from tools.n01.binary_pack import native_policy

        grants, _ = native_policy(['keyword.EQUIP', 'getnum.TALENT'])
        self.assertEqual({b.name: (b.parameters, b.result) for b in grants},
                         {'keyword.EQUIP': ((2,), 1), 'getnum.TALENT': ((2,), 1)})
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['keyword.LOCAL'])

    def test_map_statement_orders_effect_before_result_write(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, MAP_METHODS, Symbols

        unit, = lower(b'@MapRoundTrip\nMAP_SET "m", "k", "v"\nMAP_GET "m", "k"\nRETURN\n',
                      author=False, aliases={}, symbols=Symbols(native=True, engine_ordered=True,
                      game=True, macro_names=set(), builtins=BUILTINS | MAP_METHODS))
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        operations = [(b.name, e) for b, e in effects if b.mode == 4 and b.name.startswith('map.')]
        self.assertEqual([n for n, _ in operations], ['map.MAP_SET.sss', 'map.MAP_GET.ss'])
        for (_, op), bank in zip(operations, ('write.RESULT', 'write.RESULTS')):
            write = program.node(op.next.node).value
            self.assertEqual((grants[write.capability-1].name, write.args[-1].value), (bank, op.destination))

    def test_map_destination_is_a_closed_writable_vector(self):
        from tools.n01.binary_pack import native_policy

        (grant,), _ = native_policy(['map.MAP_GETKEYS.si.TSTR'])
        self.assertEqual((grant.mode, grant.parameters, grant.result), (4, (2, 1), 2))
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['map.MAP_GETKEYS.si.ARG'])

    def test_qol_schema_lookup_and_registration_do_not_take_sql(self):
        from tools.n01.binary_pack import native_policy

        grants, _ = native_policy(['qol.item.64', 'qol.item.67', 'qol.item.99'])
        self.assertEqual({b.name: (b.mode, b.parameters, b.result) for b in grants}, {
            'qol.item.64': (4, (), 1), 'qol.item.67': (4, (), 2),
            'qol.item.99': (4, (1, 2, 2, 2, 2, 2, 1, 2, 2), 1)})
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['qol.item.execute'])

    def test_unpinned_qol_source_is_not_authority(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Symbols

        unit, = lower(b'@QOL_ITEM_INIT\nSQL_CONNECT "QOL_DISH_DB", "Data Source=other.db"\nRETURN\n',
                      source_path='ERB/魔改内容/qol/qol_item.ERB', author=False, aliases={},
                      symbols=Symbols(native=True, engine_ordered=True, game=True, macro_names=set()))
        self.assertTrue(unit.issues)

    def test_title_call_is_system_only_and_has_no_package_arguments(self):
        from tools.n01.binary_pack import dispatch_name, native_policy

        (grant,), (site,) = native_policy(['title.real_time_save'])
        self.assertEqual((grant.mode, grant.parameters, site.route[0], site.route[-1]),
                         (5, (), 'system', 'SYSTEM_TITLE:120'))
        self.assertEqual((site.path, site.items[0][0].line, site.items[0][2]), ('ERB/TITLE.ERB', 120, (0, None)))
        self.assertFalse(dispatch_name('Real_Time_Save'))
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['load-live'])


class Stage8Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    units = Stage6Wave2Tests.units

    def test_returnf_keeps_text_call_and_discards_unentered_if(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_units

        units = self.units(b'@ReadWord(ARGS)\n#FUNCTIONS\nRETURNF PassWord(ARGS)\n'
                           b'IF ARG\nRETURNF "dead"\nENDIF\n@PassWord(ARGS)\n#FUNCTIONS\nRETURNF ARGS\n',
                           ('readword', 'password'))
        framed = [_frame_unit(u, defaults=self.defaults) for u in units]
        parent, child = lower_units(framed, bindings=read_requirements(enumerate(framed, 1)))
        terminal, = parent.nodes
        call = terminal.value.value
        self.assertEqual((terminal.tag, terminal.sources[0].line, call.tag, call.value.block), (6, 3, 8, child.block))
        self.assertEqual((call.args[0].tag, call.args[0].value), (5, 1))

    def test_returnf_keeps_frame_seed_but_not_following_fill(self):
        unit, = self.units(b'@PickNumber\n#FUNCTION\n#DIM DYNAMIC SeedValue, 2 = 9, 0\nRETURNF SeedValue:0\n'
                           b'VARSET LOCAL\nFOR LOCAL, 1, 4\nRETURNF LOCAL\nNEXT\n', int_methods=('picknumber',))
        program, _, effects = self.compile_frame(unit)
        self.assertEqual([b.name for b, _ in effects], ['frame.d.i.seed', 'frame.d.i.get'])
        read = effects[-1][1]
        result = program.node(read.next.node)
        self.assertEqual((result.tag, result.sources[0].line, result.value.value.value), (6, 4, read.destination))

    def test_conditional_return_does_not_hide_fallthrough(self):
        nodes, _ = W3NativeEndTests.lower(self, b'@SearchRow\n#FUNCTION\nIF ARG\nRETURNF 7\nENDIF\nLOCAL = 8\n')
        self.assertEqual(nodes[0].value.otherwise.node, 3)
        self.assertEqual((nodes[2].value.args[0].value, nodes[3].value.value.value), (8, 0))

    def test_unmatched_handler_after_return_still_rejected(self):
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_core import lower_unit

        head, ret, end = Span(1, 0, 4), Span(3, 16, 25), Span(4, 26, 31)
        unit = Unit('bad', head, (Op('return-method', 2, ret), Op('catch', None, end),
            Op('return-method', 0, end)), (), source_name='Bad', method=head, returns='int',
            adapted_return=True, native_end=end)
        with self.assertRaisesRegex(ValueError, 'unmatched catch'):
            lower_unit(unit)

    def test_range_draw_only_on_selected_arm(self):
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import Choice, RandomRange, Slot

        at = Span(3, 15, 42)
        choice = Choice(Slot('ARG', (0,)), RandomRange(5, 20), 99)
        unit = Unit('pick', at, (Op('return-method', choice, at),), (), method=at, returns='int')
        program, _, effects = self.compile_frame(unit)
        (grant, draw), = effects
        self.assertEqual((grant.name, grant.mode, draw.args[0].value), ('host.random', 7, 15))
        guard = program.node(1)
        self.assertEqual((guard.entry.flags, guard.tag), (1, 2))
        self.assertEqual(program.node(guard.value.arms[0][1].node).value, draw)
        self.assertEqual(program.node(guard.value.otherwise.node).value.args[0].value, 99)
        add, = program.node(draw.next.node).value.args
        self.assertEqual((add.value, add.args[0].value, add.args[1].value), (1, draw.destination, 5))

    def test_range_never_wraps_or_duplicates_live_bounds(self):
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import RandomRange, Slot

        at = Span(3, 15, 42)
        for low, high in ((5, 5), (0, 1 << 63), (Slot('ARG', (0,)), 20)):
            with self.subTest(low=low, high=high), self.assertRaisesRegex(ValueError, 'RandomRange'):
                self.compile_frame(Unit('pick', at, (Op('return-method', RandomRange(low, high), at),), (),
                                        method=at, returns='int'))

    def test_live_range_preserves_lazy_arm_and_both_frame_reads(self):
        from hashlib import sha256
        from tools.n01.binary_pack import _frame_unit, encode_programs, read_requirements
        from tools.n01.binary_verify import verify_package
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import BUILTINS, Symbols

        def compile_draw(expression):
            raw = f'@SYSTEM_TITLE\nRETURN {expression}\n'.encode()
            symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(),
                              compati_rand=False, builtins=BUILTINS)
            unit, = lower(raw, author=False, aliases={}, symbols=symbols)
            self.assertFalse(unit.issues)
            framed = _frame_unit(unit, defaults=self.defaults, symbols=symbols)
            grants = read_requirements([(1, framed)])
            program = lower_unit(framed, bindings=grants)
            spans = {op.at: [('test.erb', sha256(raw).hexdigest(), op.at)] for op in unit.ops}
            verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())
            effects = [(grants[n.value.capability-1], n.value) for n in program.nodes if n.tag == 5 and n.value.capability]
            return program, effects

        program, effects = compile_draw('FLAG:0 ? RAND(FLAG:1, MAX(FLAG:2, FLAG:3) + 1) # 99')
        (grant, draw), = effects
        self.assertEqual((grant.name, grant.mode, grant.parameters, grant.result), ('host.random_range', 7, (1, 1), 1))
        guard = program.node(1).value
        self.assertEqual(program.node(guard.arms[0][1].node).value, draw)
        self.assertEqual(program.node(guard.otherwise.node).value.args[0].value, 99)
        self.assertEqual((draw.args[0].args[0].value, draw.args[1].args[0].tag), (1, 7))
        _, effects = compile_draw('RAND(LOCAL:2, LOCAL:4)')
        self.assertEqual([b.name for b, _ in effects], ['frame.s.i.get', 'frame.s.i.get', 'host.random_range'])
        self.assertEqual([e.args[2].value for _, e in effects[:2]], [2, 4])
        self.assertEqual([a.value for a in effects[-1][1].args], [e.destination for _, e in effects[:2]])


class Stage8Wave3Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    units = Stage6Wave2Tests.units

    def test_one_based_loop_reads_declared_slots_once_in_index_order(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.terms import Choice, Expr, Slot

        unit, = self.units(b'@PickRow(ARG:2 = 8, ARG:1 = 7)\nFOR LOCAL, 1, 3\n'
                           b'IF ARG:LOCAL\nRETURN 1\nENDIF\nNEXT\nRETURN 0\n')
        self.assertFalse(unit.issues)
        framed = _frame_unit(unit, defaults=self.defaults)
        self.assertEqual(framed.params, unit.params)
        pick, = [op.value for op in framed.ops if op.kind == 'if']
        self.assertIsInstance(pick, Choice)
        self.assertEqual((pick.yes, pick.no), (Slot('ARG', (1,)), Slot('ARG', (2,))))
        self.assertEqual(pick.test.source, Expr('-', (Slot('frame.s.i', (1, 200, 0)), 1)))
        self.assertEqual(pick.test.test.args[0].args[2:], (pick.test.temp, 2))
        program, _, effects = self.compile_frame(unit)
        self.assertEqual(program.parameters, (1, 1))
        # FOR test, the argument selector, and NEXT each read LOCAL once.
        self.assertEqual(sum(b.name == 'frame.s.i.get' for b, _ in effects), 3)

    def test_mixed_formals_keep_typed_lazy_result_guards(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.terms import Choice, Slot, TextChoice

        unit, = self.units(b'@ReadPair(ARGS, ARG, ARGS:1, ARG:1)\n#DIM CONST ChoiceMax = 1\n'
                           b'FOR LOCAL, 0, (ChoiceMax + 1)\nIF ARGS:(LOCAL:0) != "" && ARG:(LOCAL:0) >= 0\n'
                           b'RETURN 2\nENDIF\nNEXT\nIF RESULT < 0 || RESULT > ChoiceMax || ARGS:RESULT == "" || ARG:RESULT <= 0\n'
                           b'RETURN 0\nENDIF\nRETURN 1\n')
        self.assertFalse(unit.issues)
        first, guard = [op.value for op in _frame_unit(unit, defaults=self.defaults).ops if op.kind == 'if']
        self.assertEqual((first.op, guard.op), ('&&', '||'))
        text, number = guard.args[0].args[1].args[0], guard.args[1].args[0]
        self.assertIsInstance(text, TextChoice)
        self.assertIsInstance(number, Choice)
        self.assertEqual((text.no, number.no), (Slot('ARGS', (1,)), Slot('ARG', (1,))))
        self.assertEqual(text.test.source, Slot('RESULT', (0,)))
        self.assertNotEqual(text.test.temp, number.test.temp)
        program, grants, _ = self.compile_frame(unit)
        self.assertEqual(program.parameters, (2, 1, 2, 1))
        self.assertIn('SPLIT_ITEM', {g.name for g in grants})

    def test_hole_is_not_a_zero_filled_formal(self):
        unit, = self.units(b'@SparseRow(ARG, ARG:2)\nFOR LOCAL, 0, 3\nIF ARG:LOCAL\nRETURN 1\nENDIF\nNEXT\nRETURN 0\n')
        with self.assertRaisesRegex(ValueError, 'missing argument cell'):
            self.compile_frame(unit)

    def test_late_counter_write_or_missing_lower_guard_cannot_prove_range(self):
        for body in (b'FOR LOCAL, 0, 2\nIF ARG:LOCAL\nRETURN 1\nENDIF\nLOCAL = 3\nNEXT\n',
                     b'IF RESULT > 1 || ARG:RESULT <= 0\nRETURN 1\nENDIF\n'):
            unit, = self.units(b'@UnsafeRow(ARG, ARG:1)\n' + body + b'RETURN 0\n')
            with self.subTest(body=body), self.assertRaisesRegex(ValueError, 'frame slot must be fixed'):
                self.compile_frame(unit)

    def test_shared_bulk_writes_do_not_inherit_cell_permissions(self):
        from tools.n01.binary_pack import native_policy

        for name in ('fill.0.erh.ADD_TOUCH_MARK_REMOVE', 'fill.2.TEQUIP'):
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([name])


class Stage9Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def source(self, body, *fields):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          shared={d.name: d for d in fields}, builtins=BUILTINS | GAME_QUERIES)
        unit, = lower(b'@SYSTEM_TITLE\n' + body + b'\nRETURN 0\n', author=False, aliases={}, symbols=symbols)
        return unit, symbols

    def test_touch_reset_and_chara_row_have_independent_scopes(self):
        from tools.n01.binary_pack import _ERH

        unit, _ = self.source(b'VARSET ADD_TOUCH_MARK_REMOVE\nVARSET TEQUIP:0:0, 0, 101, 111',
                              _ERH['erh.ADD_TOUCH_MARK_REMOVE'])
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.mode, b.permission, b.scope, tuple(a.value for a in e.args))
                          for b, e in effects if b.name.startswith('bulk.')], [
            ('bulk.set0.ADD_TOUCH_MARK_REMOVE', 3, 2, 4, (0,)),
            ('bulk.set2.TEQUIP', 3, 2, 2, (0, 0, 111, 101, 0))])

    def test_single_cell_write_cannot_clear_row(self):
        from tools.n01.binary_pack import _frame_unit, native_policy
        from tools.n01.kojo_core import lower_unit

        unit, _ = self.source(b'VARSET TEQUIP:0:0, 0')
        self.assertFalse(unit.issues, unit.issues)
        grants, _ = native_policy(['write.TEQUIP'])
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            lower_unit(_frame_unit(unit, defaults=self.defaults), bindings=grants)

    def test_shared_search_is_ordered_and_returns_index(self):
        from tools.n01.binary_pack import _ERH

        unit, _ = self.source(b'LOCAL = FINDELEMENT(ADD_TOUCH_MARK_REMOVE, 7, 1, 50)',
                              _ERH['erh.ADD_TOUCH_MARK_REMOVE'])
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        (grant, read), = [(b, e) for b, e in effects if b.name == 'bulk.FINDELEMENT2.ADD_TOUCH_MARK_REMOVE']
        self.assertEqual((grant.mode, grant.permission, grant.result), (4, 4, 1))
        self.assertEqual(tuple(a.value for a in read.args), (1, 50, 7))
        self.assertTrue(read.destination)

    def test_search_past_declared_extent_is_rejected(self):
        from tools.n01.binary_pack import _ERH

        unit, _ = self.source(b'LOCAL = FINDELEMENT(ADD_TOUCH_MARK_REMOVE, 7, 1, 51)',
                              _ERH['erh.ADD_TOUCH_MARK_REMOVE'])
        self.assertTrue(unit.issues)

    def test_readonly_system_bank_is_not_a_bulk_owner(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['bulk.set0.ITEMPRICE'])

    def test_parallel_sort_needs_its_result_write(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['bulk.msort.FLAG.TFLAG'])

    def test_gomoku_tooltip_preserves_wait_and_reset(self):
        unit, _ = self.source(b'TOOLTIP_SETDELAY 400\nTOOLTIP_SETDURATION 99999\nTOOLTIP_SETCOLOR 1, 2\n'
                              b'TOOLTIP_SETFONT "Arial"\nTOOLTIP_SETFONTSIZE 12\nTOOLTIP_CUSTOM 1\n'
                              b'TOOLTIP_FORMAT 1\nTOOLTIP_IMG 0\nWAIT\nTOOLTIP_SETDELAY 0')
        self.assertFalse(unit.issues, unit.issues)
        program, _, effects = self.compile_frame(unit)
        self.assertEqual(sum(n.tag == 4 for n in program.nodes), 1)
        self.assertEqual([(b.name, tuple(a.value for a in e.args)) for b, e in effects if b.mode == 6], [
            ('tooltip-delay', (400,)), ('tooltip-setduration', (99999,)), ('tooltip-setcolor', (1, 2)),
            ('tooltip-setfont', ('Arial',)), ('tooltip-setfontsize', (12,)), ('tooltip-custom', (1,)),
            ('tooltip-format', (1,)), ('tooltip-img', (0,)), ('tooltip-delay', (0,))])

    def test_font_restore_uses_sampled_string(self):
        unit, _ = self.source(b'LOCALS \'= GETFONT()\nSETFONT "Arial"\nPRINTL text\nSETFONT LOCALS')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        self.assertTrue(any(b.name == 'GETFONT' and b.result == 2 for b in grants))
        self.assertTrue(any(n.tag == 1 for n in program.nodes))
        change, restore = [e for b, e in effects if b.name == 'set-font' and b.mode == 6]
        self.assertEqual(change.args[0].value, 'Arial')
        read, = [e for b, e in effects if b.name == 'frame.s.s.get']
        self.assertEqual((restore.args[0].tag, restore.args[0].value), (5, read.destination))

    def test_live_name_and_dimension_are_only_metadata(self):
        from tools.n01.binary_pack import _ERH
        witness = _ERH['erh.CARD_HAND']
        unit, symbols = self.source(b'LOCAL = VARSIZE(LOCALS)\nLOCAL:1 = VARSIZE(LOCALS, LOCAL:2)', witness)
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(ValueError, 'VARSIZE dimension convention unavailable'):
            self.compile_frame(unit)
        _, grants, _ = self.compile_frame(unit, symbols=symbols,
            checked_erh=lambda wire: symbols.shared_decl(wire[4:]) == _ERH[wire])
        self.assertEqual({b.name: (b.mode, b.parameters, b.result) for b in grants if b.name.startswith('VARSIZE')},
                         {'VARSIZE': (1, (2,), 1), 'VARSIZE.si': (1, (2, 1), 1)})
        self.assertFalse(any('CARD_HAND' in b.name for b in grants))
        self.assertEqual({b.name for b in grants if b.access == 'pure'},
                         {'VARSIZE', 'VARSIZE.si', 'SPLIT_ITEM', 'TOINT', 'TOUPPER'})

    def test_closed_getvars_uses_only_declared_text_banks(self):
        from tools.n01.binary_pack import _ERH, _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import Shared

        table = Shared('TALENT_CATEGORY_LIST', 'str', 3, False, 0, 11, const_strings=('', 'RACE', 'SEXUAL'))
        unit, symbols = self.source(b'#DIM DYNAMIC INDEX_CATEGORY\n#DIM DYNAMIC INDEX\n'
                                    b'RESULTS \'= GETVARS(@"TALENT_%TALENT_CATEGORY_LIST:INDEX_CATEGORY%:INDEX")',
                                    table, _ERH['erh.TALENT_RACE'], _ERH['erh.TALENT_SEXUAL'])
        self.assertFalse(unit.issues, unit.issues)
        framed = _frame_unit(unit, defaults=self.defaults, symbols=symbols)
        grants = read_requirements([(1, framed)])
        self.assertEqual({b.name for b in grants if b.access == 'read' and b.name.startswith('erh.')},
                         {'erh.TALENT_RACE', 'erh.TALENT_SEXUAL'})
        self.assertNotIn('GETVARS', {b.name for b in grants})
        lower_unit(framed, bindings=grants)

    def test_arbitrary_text_cannot_be_a_variable_reference(self):
        unit, _ = self.source(b"RESULTS '= GETVARS(LOCALS)")
        self.assertTrue(unit.issues)

    def test_package_cannot_probe_save_slots(self):
        from tools.n01.binary_pack import native_policy

        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['CHKDATA'])

    def test_native_call_then_return_removes_only_disconnected_tail(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_units

        units = Stage6Wave2Tests.units(self, b'@Relay\nCALL ApplyTouch\nRETURN 7\nVARSET LOCAL\n'
                                      b'FOR LOCAL, 0, 3\nFLAG:1 = LOCAL\nNEXT\n@ApplyTouch\nRETURN 1\n')
        framed = [_frame_unit(u, defaults=self.defaults) for u in units]
        grants = read_requirements(enumerate(framed, 1))
        relay, child = lower_units(framed, bindings=grants)
        call, write, done = relay.nodes
        self.assertEqual((call.tag, call.value.target, call.value.next), (7, (child.block, 1), (relay.block, 2)))
        self.assertEqual((grants[write.value.capability-1].name, write.value.args[-1].value), ('write.RESULT', 7))
        self.assertEqual((write.value.next.node, done.tag, done.value.value.value), (3, 6, 7))

    def test_method_dead_next_keeps_continue_break_and_falloff(self):
        nodes, _ = W3NativeEndTests.lower(self, b'@SearchRow\n#FUNCTION\nFOR LOCAL, 0, 3\n'
                                          b'IF LOCAL == 0\nCONTINUE\nENDIF\nIF LOCAL == 1\nBREAK\nENDIF\n'
                                          b'RETURNF 9\nNEXT\n')
        guard = nodes[2].value
        advance, leave = [n.value for n in nodes if n.tag == 5 and n.sources[0].line in (5, 8)]
        self.assertEqual(advance.next.node, 3)
        self.assertEqual(leave.next, guard.otherwise)
        self.assertEqual(guard.otherwise.node, len(nodes))
        self.assertEqual([(n.tag, n.value.value.value) for n in nodes if n.tag == 6], [(6, 9), (6, 0)])
        self.assertFalse(any(n.tag == 5 and n.sources[0].line == 11 for n in nodes))

    def test_procedure_dead_next_preserves_wait_and_resume_write(self):
        nodes, grants = W3NativeEndTests.lower(self, b'@CheckRow\nFOR LOCAL, 0, 3\nRETURN 7\nNEXT\n'
                                                b'WAIT\nFLAG:2 = 8\n')
        guard = nodes[2].value
        wait = nodes[guard.otherwise.node-1]
        self.assertEqual((wait.tag, wait.sources[0].line), (4, 5))
        write = nodes[wait.value.accepted.node-1].value
        self.assertEqual((grants[write.capability], write.args[-1].value), ('write.FLAG', 8))
        clear = nodes[write.next.node-1].value
        self.assertEqual((grants[clear.capability], clear.args[-1].value), ('write.RESULT', 0))
        self.assertEqual(nodes[clear.next.node-1].tag, 6)


class Stage9Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source

    def compile_body(self, body, *fields):
        unit, _ = self.source(body, *fields)
        self.assertFalse(unit.issues, unit.issues)
        return self.compile_frame(unit)

    def test_compact_rows_skip_before_draw_and_only_selected_read(self):
        p, grants, _ = self.compile_body(b'PRINTDATAL\nDATAFORM {LOCAL}\nDATAFORM other\nENDDATA')
        guard = p.nodes[0].value
        test, skipped = guard.arms[0]
        self.assertEqual(grants[test.args[0].value-1].name, 'ISSKIP')
        pool, = [n for n in p.nodes if n.tag == 3]
        self.assertEqual(p.node(guard.otherwise.node), pool)
        first, other = [p.node(edge.node) for _, edge in pool.value.groups]
        self.assertEqual((first.tag, grants[first.value.capability-1].name), (5, 'frame.s.i.get'))
        say = p.node(first.value.next.node).value
        self.assertEqual((say.output_flags, say.next), (5, skipped))
        self.assertEqual((other.tag, other.value.next), (1, skipped))

    def test_default_color_group_selection_precedes_lines_and_enter_wait(self):
        p, grants, _ = self.compile_body(b'PRINTDATADW FLAG:3\nDATALIST\nDATA %literal%\nDATAFORM {FLAG:3}\n'
                                         b'ENDLIST\nDATA other\nENDDATA')
        guard = p.nodes[0].value
        pool = p.node(guard.otherwise.node).value
        first, second = [p.node(edge.node).value for _, edge in pool.groups]
        self.assertEqual([(grants[row.capability-1].name, tuple(a.value for a in row.args))
                          for row in (first, second)], [('write.FLAG', (3, 0)), ('write.FLAG', (3, 1))])
        literal = p.node(first.next.node).value
        self.assertEqual(literal.template[0].value, '%literal%')
        tail, other = p.node(literal.next.node).value, p.node(second.next.node).value
        self.assertEqual({(grants[line.style-1].name, line.output_flags) for line in (literal, tail, other)},
                         {('style.default', 5)})
        self.assertEqual(tail.next, other.next)
        wait = p.node(tail.next.node)
        self.assertEqual((wait.tag, wait.value.kind, wait.value.accepted), (4, 1, guard.arms[0][1]))
        self.assertNotIn('wait-any-key', {g.name for g in grants})

    def test_times_passes_exact_literal_and_commits_only_the_ordered_result(self):
        p, grants, effects = self.compile_body(b'TIMES FLAG:3, -1.250')
        grant, times = next((b, e) for b, e in effects if b.name == 'host.times')
        old, factor = times.args
        self.assertEqual((grant.mode, grant.result, grants[old.value-1].name, factor.value),
                         (4, 1, 'FLAG', '-1.250'))
        write = p.node(times.next.node).value
        self.assertEqual((grants[write.capability-1].name, write.args[:-1]), ('write.FLAG', old.args))
        self.assertEqual((write.args[-1].tag, write.args[-1].value), (5, times.destination))

    def test_recorded_word_append_snapshots_old_value_before_live_suffix(self):
        from tools.n01.symbols import Shared

        p, grants, effects = self.compile_body(b'RECORDED_WORD += "/" + LOCALS',
                                               Shared('RECORDED_WORD', 'str', 1, False, 0, 1))
        old = p.nodes[0].value
        self.assertEqual((old.capability, grants[old.args[0].value-1].name), (0, 'RECORDED_WORD'))
        suffix = p.node(old.next.node).value
        self.assertEqual(grants[suffix.capability-1].name, 'frame.s.s.get')
        concat = p.node(suffix.next.node).value
        lhs, rhs = concat.args[0].args
        self.assertEqual((concat.args[0].value, lhs.value, rhs.args[0].value, rhs.args[1].value),
                         (23, old.destination, '/', suffix.destination))
        write, = [e for b, e in effects if b.name == 'write.RECORDED_WORD']
        self.assertEqual((write.args[:-1], write.args[-1].value), (old.args[0].args, concat.destination))

    def test_append_captures_one_live_index_for_read_and_write(self):
        p, grants, effects = self.compile_body(b'STR:LOCAL += "suffix"')
        read, = [e for b, e in effects if b.name == 'frame.s.i.get']
        axis = p.node(read.next.node).value
        write, = [e for b, e in effects if b.name == 'write.STR']
        old, suffix = write.args[-1].args
        self.assertEqual((grants[old.value-1].name, old.args, suffix.value), ('STR', write.args[:-1], 'suffix'))
        self.assertEqual((axis.args[0].value, old.args[0].value), (read.destination, axis.destination))

    def test_append_write_permission_does_not_imply_read(self):
        from tools.n01.binary_pack import _frame_unit, native_policy
        from tools.n01.kojo_core import lower_unit

        unit, _ = self.source(b'STR:0 += "suffix"')
        self.assertFalse(unit.issues, unit.issues)
        grants, _ = native_policy(['write.STR', 'write.RESULT'])
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            lower_unit(_frame_unit(unit, defaults=self.defaults), bindings=grants)

    def test_display_padding_preserves_field_kind_width_and_alignment(self):
        p, grants, _ = self.compile_body(b'PRINTFORM %LOCALS,20,LEFT%{FLAG:2,5}')
        say, = [n.value for n in p.nodes if n.tag == 1]
        self.assertEqual([(grants[x.value.value-1].name, x.value.args[0].type,
                           x.value.args[1].value, x.value.args[2].value) for x in say.template],
                         [('format.text', 2, 20, 1), ('format.integer', 1, 5, 0)])


class Stage9Wave3Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_same_spelling_resolves_scalar_and_parenthesized_method(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Shared, Symbols
        from tools.n01.terms import Method, Slot

        fields = {name: Shared(name, 'int', size, True, 0, line) for line, (name, size) in
                  enumerate((('MAXROOM', 1), ('MAIN_MAP', 1), ('GMF_MAXROOM', 20)), 1)}
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), shared=fields,
                          reserved=set(fields), methods=frozenset({'maxroom'}))
        method, caller = lower(b'@MAXROOM(MAP_ID = -1)\n#FUNCTION\n#DIM MAP_ID\n'
                               b'SIF MAP_ID == -1\nMAP_ID = MAIN_MAP\nIF FLAG:0\nRETURNF GMF_MAXROOM:MAP_ID\n'
                               b'ELSE\nRETURNF MAXROOM\nENDIF\n@ReadRoom\nRETURN MAXROOM()\n',
                               author=False, aliases={}, symbols=symbols)
        self.assertFalse(method.issues or caller.issues, (method.issues, caller.issues))
        self.assertEqual(method.params[0].default, -1)
        self.assertIn(Slot('MAXROOM', (0,)), [o.value for o in method.ops if o.kind == 'return-method'])
        self.assertEqual(caller.ops[0].value, Method('maxroom', ()))
        _, grants, _ = self.compile_frame(method)
        reads = [(g.name.removeprefix('erh.'), g.parameters, g.result, g.mode, g.permission)
                 for g in grants if g.access == 'read' and g.name.removeprefix('erh.') in fields]
        self.assertCountEqual(reads, [(name, (1,), 1, 1, 1) for name in fields])

    def test_unproved_reserved_name_still_denied(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Symbols

        unit, = lower(b'@ReservedRow()\n#FUNCTION\nRETURNF 0\n', author=False, aliases={}, symbols=Symbols(
            native=True, engine_ordered=True, game=True, macro_names=set(), reserved={'RESERVEDROW'},
            methods=frozenset({'reservedrow'})))
        self.assertIn('method-policy', {issue.code for issue in unit.issues})

    def linked_borrow(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.compiler import lower
        from tools.n01.symbols import PackageNames, Symbols

        methods = {'fillrow', 'checkrow', 'usebank'}
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), methods=frozenset(methods))
        units = lower(b'@FillRow(OutRow)\n#FUNCTION\n#LOCALSIZE 1\n#DIM REF OutRow\n'
                      b'FOR LOCAL, 0, 3\nOutRow:LOCAL = FLAG:LOCAL\nNEXT\nRETURNF 3\n'
                      b'@CheckRow(InRow, RowCount)\n#FUNCTION\n#LOCALSIZE 1\n#DIM REF InRow\n'
                      b'#DIM DYNAMIC RowCount\nFOR LOCAL, 0, RowCount\nIF InRow:LOCAL\nRETURNF 1\nENDIF\nNEXT\nRETURNF 0\n'
                      b'@UseBank()\n#FUNCTION\n#DIM DYNAMIC OwnRow, 300\n#DIM DYNAMIC RowCount\n'
                      b'RowCount = FillRow(OwnRow)\nRETURNF CheckRow(OwnRow, RowCount)\n',
                      author=False, aliases={}, symbols=symbols)
        package = PackageNames(labels=Counter(u.name for u in units), integer=methods)
        linked = bind({'rows': units}, package=package, writer_symbols=symbols, engine_order=('rows',))['rows']
        self.assertFalse([u.issues for u in linked if u.issues])
        return linked[-1], {u.name: u for u in linked[:-1]}

    def test_borrow_writer_and_reader_use_same_activation_bank(self):
        from tools.n01.binary_pack import _inline_frame_borrows

        owner, leaves = self.linked_borrow()
        p, _, effects = self.compile_frame(_inline_frame_borrows(owner, leaves.get))
        banks = [(b.name, b.mode, tuple(a.value for a in e.args[:2])) for b, e in effects
                 if b.name.startswith('frame.d.i.')]
        self.assertCountEqual(banks, [('frame.d.i.set', 2, (3, 300)), ('frame.d.i.get', 2, (3, 300))])
        self.assertFalse(any(n.tag in (4, 7) for n in p.nodes))
        self.assertEqual({n.value.value.value for n in p.nodes if n.tag == 6}, {0, 1})

    def test_borrow_requires_unique_resolved_leaf(self):
        from tools.n01.binary_pack import _inline_frame_borrows

        owner, leaves = self.linked_borrow()
        with self.assertRaisesRegex(ValueError, 'unproved frame borrow'):
            _inline_frame_borrows(owner, {'fillrow': leaves['fillrow']}.get)

    def split_method(self, body, *, size=1000):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        unit, = lower(b'@ReadPart(ARGS, ARGS:1 = ":")\n#FUNCTIONS\n#LOCALSIZE 2\n#LOCALSSIZE 1\n'
                      b'#DIMS DYNAMIC Parts, %d\nSPLIT ARGS, ARGS:1, Parts, LOCAL:1\n' % size + body,
                      author=False, aliases={}, symbols=Symbols(native=True, engine_ordered=True, game=True,
                      macro_names=set(), compati_rand=False, methods={'readpart'}, text_methods={'readpart'},
                      builtins=BUILTINS))
        self.assertFalse(unit.issues, unit.issues)
        return self.compile_frame(unit)

    def test_split_view_counts_all_fields_and_draws_once_before_bound_check(self):
        p, grants, effects = self.split_method(b'RETURNF Parts:(RAND:(LOCAL:1))\n')
        count, = [e for b, e in effects if b.name == 'host.split_count']
        draw, = [e for b, e in effects if b.name == 'host.random']
        self.assertFalse(any(b.name.startswith('frame.d.s.') for b in grants))
        item, = [n.value.value for n in p.nodes if n.tag == 6]
        self.assertEqual((grants[item.value-1].name, item.args[:2]), ('SPLIT_ITEM', count.args[:2]))
        self.assertEqual((item.args[2].value, item.args[3].value), (draw.destination, 1000))
        self.assertEqual(p.node(count.next.node).value.args[-1].value, count.destination)

    def test_split_loop_keeps_search_and_empty_falloff(self):
        p, grants, effects = self.split_method(b'FOR LOCAL, 0, LOCAL:1\nSIF STRCOUNT(Parts:(LOCAL), ARGS)\n'
                                                b'RETURNF Parts:(LOCAL)\nNEXT\n')
        self.assertTrue({'STRCOUNT', 'SPLIT_ITEM'} <= {b.name for b in grants})
        self.assertFalse(any(b.name == 'host.random' for b, _ in effects))
        self.assertTrue(any(n.tag == 6 and n.value.value.value == '' for n in p.nodes))

    def test_oversize_mutable_split_not_virtualized(self):
        body = b'Parts:0 \'= "changed"\nRETURNF Parts:0\n'
        _, _, effects = self.split_method(body)
        cells = [(b.name, e.args[1].value) for b, e in effects if b.name.startswith('frame.d.s.')]
        self.assertEqual(cells, [('frame.d.s.' + op, 1000) for op in ('split', 'set', 'get')])
        with self.assertRaisesRegex(ValueError, 'frame extent'):
            self.split_method(body, size=1001)


class Stage10Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source
    linked_borrow = Stage9Wave3Tests.linked_borrow

    def layout(self, units):
        from collections import Counter
        from tools.n01.binary_pack import _frame_unit, _ref_layouts, read_requirements
        from tools.n01.kojo_core import lower_units

        scope = dict.fromkeys(range(1, len(units)+1))
        shapes = _ref_layouts([(None, u, None) for u in units], self.defaults,
                              Counter(u.name for u in units), scope, scope, {})
        bound = [_frame_unit(u, defaults=self.defaults, ref_shapes=shapes.get(i))
                 for i, u in enumerate(units, 1)]
        grants = read_requirements(enumerate(bound, 1))
        return lower_units(bound, bindings=grants), grants

    def test_writer_and_reader_are_real_calls_not_pure_expressions(self):
        owner, leaves = self.linked_borrow()
        programs, grants = self.layout((owner, *leaves.values()))
        calls = [n.value for n in programs[0].nodes if n.tag == 7]
        self.assertEqual({c.target.block for c in calls}, {2, 3})
        self.assertEqual([(c.args[0].tag, c.args[0].value) for c in calls], [(1, 3), (1, 3)])
        for p in programs[1:]:
            first = p.nodes[0]
            self.assertEqual(first.entry.flags, 1)
            cap = grants[first.value.capability-1]
            self.assertEqual((cap.name, cap.mode), ('frame.d.i.bind', 2))
            self.assertEqual(tuple(a.value for a in first.value.args), (3, 300, 0, 1))

    def test_matrix_reborrow_and_forged_selector(self):
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package

        body = ('#DIM MATRIX, 5, 5\nCALL Blend(MATRIX)\nRETURN MATRIX:1:2\n'
                '@Blend(Colors)\n#DIM REF Colors, 0, 0\nCALL CopyColors(Colors)\nRETURN\n'
                '@CopyColors(Buffer)\n#DIM REF Buffer, 0, 0\nBuffer:1:2 = 73\nRETURN\n')
        units = ProcedureBorrowTests.build(self, body).files['test.erb']
        self.assertFalse([u.issues for u in units if u.issues])
        programs, grants = self.layout(units)
        digest = sha256(('@SYSTEM_TITLE\n' + body).encode()).hexdigest()
        origins = {p.block: {at: [('test.erb', digest, at)] for n in p.nodes for at in n.sources}
                   for p in programs}
        verify_package(encode_programs(programs, origins, grants=grants), native=True, tables=())
        self.assertEqual([tuple(a.value for a in p.nodes[0].value.args) for p in programs],
                         [(3, 25, 5, 0), (3, 25, 5, 1), (3, 25, 5, 1)])
        for p, action in ((programs[0], 'frame.s.i.get'), (programs[2], 'frame.d.i.set')):
            cell, = [n.value for n in p.nodes if n.tag == 5 and n.value.capability
                     and grants[n.value.capability-1].name == action]
            self.assertEqual(tuple(a.value for a in cell.args[:3]), (3, 25, 7))
        middle = programs[1]
        nodes = list(middle.nodes)
        index, = [i for i, n in enumerate(nodes) if n.tag == 7]
        call = nodes[index].value
        nodes[index] = replace(nodes[index], value=call._replace(args=(replace(call.args[0], value=4),)))
        forged = (programs[0], replace(middle, nodes=tuple(nodes)), programs[2])
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY: frame borrow'):
            verify_package(encode_programs(forged, origins, grants=grants), native=True, tables=())

    def test_unanchored_ref_has_no_default_capacity(self):
        from tools.n01.binary_pack import _frame_unit

        _, leaves = self.linked_borrow()
        with self.assertRaisesRegex(ValueError, 'unproved frame formal'):
            _frame_unit(leaves['fillrow'], defaults=self.defaults)

    def test_thousand_is_capacity_not_last_index(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.terms import Slot, Store

        unit, _ = self.source(b'#DIM DYNAMIC Bucket, 1000\nBucket:999 = 73')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        grant, write = next((g, e) for g, e in effects if g.name == 'frame.d.i.set')
        self.assertEqual((grant.limit, tuple(a.value for a in write.args)), (1000, (3, 1000, 999, 73)))
        op = unit.ops[0]
        bad = op._replace(value=Store(Slot(unit.private[0].name, (1000,)), 73))
        with self.assertRaisesRegex(ValueError, 'frame bounds'):
            _frame_unit(replace(unit, ops=(bad, *unit.ops[1:])), defaults=self.defaults)
        with self.assertRaisesRegex(ValueError, 'frame extent'):
            _frame_unit(replace(unit, private=(unit.private[0]._replace(size=1001),)), defaults=self.defaults)

    def test_skip_precedes_formatted_output_operands(self):
        unit, _ = self.source(b'SKIPDISP 1\nPRINTFORMLC {LOCAL}\nREUSELASTLINE {LOCAL}\nDRAWLINEFORM -\n'
                              b'PRINTSINGLEFORM {LOCAL}')
        self.assertFalse(unit.issues, unit.issues)
        p, grants, effects = self.compile_frame(unit)
        self.assertEqual(p.nodes[0].value.args[0].value, 1)
        self.assertEqual(grants[p.nodes[0].value.capability-1].name, 'skip-display')
        guards = [n.value for n in p.nodes if n.tag == 2]
        self.assertEqual(len(guards), 4)
        for guard, name in zip(guards, ('format-lc', 'reuse-line', 'custom-bar', 'single-format')):
            test, skipped = guard.arms[0]
            self.assertEqual(grants[test.args[0].value-1].name, 'ISSKIP')
            effect, = [e for g, e in effects if g.name == name]
            self.assertEqual(effect.next, skipped)
            if name != 'custom-bar':
                read = p.node(guard.otherwise.node).value
                self.assertEqual(grants[read.capability-1].name, 'frame.s.i.get')

    def test_strdata_groups_draw_without_print_skip(self):
        unit, _ = self.source(b'STRDATA RESULTS:0\nDATALIST\nDATA first\nDATA second\nENDLIST\n'
                              b'DATAFORM {LOCAL}\nENDDATA')
        self.assertFalse(unit.issues, unit.issues)
        p, grants, _ = self.compile_frame(unit)
        self.assertEqual(p.nodes[0].tag, 3)
        first, second = [p.node(ref.node).value for _, ref in p.nodes[0].value.groups]
        self.assertEqual(grants[first.capability-1].name, 'write.RESULTS')
        self.assertEqual(grants[second.capability-1].name, 'frame.s.i.get')
        self.assertNotIn('ISSKIP', {b.name for b in grants})

    def test_return_samples_result_before_single_batch_write(self):
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import Slot

        at = Span(2, 8, 30)
        u = Unit('batchreturn', at, (Op('return-values', (73, Slot('RESULT', (0,))), at),), ())
        p, grants, effects = self.compile_frame(u)
        (grant, write), = effects
        self.assertEqual(grant.name, 'host.return.2')
        self.assertEqual(grants[write.args[1].value-1].name, 'RESULT')
        self.assertEqual(p.node(write.next.node).value.value.value, write.destination)

    def test_restart_skips_dynamic_initializer(self):
        from tools.n01.binary_pack import _closed_unit
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import Slot

        at = Span(3, 30, 36)
        ops = (Op('if', Slot('Cells', (1,)), at), Op('restart-procedure', None, at),
               Op('end', None, at), Op('return', 0, at))
        u = Unit('restartrow', at, ops, (), private=(Private('Cells', 2, True, at, (7,)),))
        p, grants, _ = self.compile_frame(_closed_unit(u, {}, True))
        seed = p.nodes[0].value
        self.assertEqual(grants[seed.capability-1].name, 'frame.d.i.seed')
        edge, = [n.value for n in p.nodes if n.tag == 2 and not n.value.arms]
        self.assertEqual(edge.otherwise, seed.next)

    def test_try_failure_does_not_sample_actual(self):
        from tools.n01.binary_pack import _closed_unit
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import FormCall, Format, Slot

        at = Span(2, 8, 28)
        form = FormCall(Format(('missing',)), (Slot('LOCAL', (0,)),))
        ops = (Op('try-form-args', form, at, routes=(('missing', None),)), Op('return', 1, at))
        linked = _closed_unit(Unit('probe', at, ops, ()), {'missing': 1}, True)
        p, _, effects = self.compile_frame(linked)
        self.assertEqual([n.tag for n in p.nodes], [5, 6])
        self.assertFalse(effects)
        self.assertEqual(linked.ops[0].routes, (('missing', None),))


class Stage10Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source
    layout = Stage10Wave1Tests.layout

    def test_await_is_unskippable_and_input_keeps_successor(self):
        unit, _ = self.source(b'SKIPDISP 1\nAWAIT\nINPUT\nAWAIT 0')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        self.assertFalse(any(n.tag == 2 for n in program.nodes))
        first, second = [(g, e) for g, e in effects if g.name.startswith('animation-await')]
        self.assertEqual((first[0].mode, first[1].args), (6, ()))
        self.assertEqual(program.node(first[1].next.node).tag, 4)
        self.assertEqual((second[0].mode, second[1].args[0].value), (6, 0))
        self.assertEqual(program.node(second[1].next.node).tag, 6)

    def test_invalid_delay_cannot_become_default(self):
        bad, _ = self.source(b'AWAIT 10001')
        self.assertTrue(bad.issues)
        good, _ = self.source(b'AWAIT 10000')
        self.assertFalse(good.issues, good.issues)
        _, _, effects = self.compile_frame(good)
        self.assertEqual(effects[0][1].args[0].value, 10000)

    def test_await_keeps_board_identity_for_static_ref(self):
        body = ('#DIM DYNAMIC BOARD, 225\nAWAIT\nCALL MoveStone(BOARD)\nRETURN BOARD:224\n'
                '@MoveStone(Cells)\n#DIM REF Cells, 0\nCells:224 = 2\nRETURN\n')
        units = ProcedureBorrowTests.build(self, body).files['test.erb']
        self.assertFalse([u.issues for u in units if u.issues])
        programs, grants = self.layout(units)
        owner, child = programs
        pause, = [n.value for n in owner.nodes if n.tag == 5 and n.value.capability
                  and grants[n.value.capability-1].name == 'animation-await']
        call = owner.node(pause.next.node)
        self.assertEqual((call.tag, call.value.args[0].value), (7, 3))
        loan = child.nodes[0].value
        self.assertEqual((grants[loan.capability-1].name, tuple(v.value for v in loan.args)),
                         ('frame.d.i.bind', (3, 225, 0, 1)))

    def test_timestamp_is_ordered_and_writes_text(self):
        unit, _ = self.source(b"LOCALS '= GETTIMES()")
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        grant, clock = next((g, e) for g, e in effects if g.name == 'host.clock.text')
        self.assertEqual((grant.parameters, grant.result, grant.mode), ((), 2, 4))
        write = program.node(clock.next.node).value
        self.assertEqual(grants[write.capability-1].name, 'frame.s.s.set')
        self.assertEqual(write.args[-1].value, clock.destination)

    def test_registration_operands_exclude_sql_and_paths(self):
        from tools.n01.binary_pack import native_policy

        expected = {'qol.fish.105': ((), 1), 'qol.fish.107': ((2,), 1),
                    'qol.graph.181': ((2,), 1), 'qol.pharma.169': ((1, 2, 1, 1), 1),
                    'qol.pharma.196': ((1, 1, 2, 1, 1, 1, 1), 1), 'qol.csv.247': ((2,), 2)}
        grants, sites = native_policy(expected)
        self.assertFalse(sites)
        self.assertEqual({g.name: (g.parameters, g.result) for g in grants if g.mode == 4}, expected)

    def test_fixed_drop_is_not_script_authority(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = b'@QOL_FISH_INIT\nSQL_EXECUTE_NONQUERY "QOL_DISH_DB", "DROP TABLE IF EXISTS QOL_FISH_DB"\n'
        unit, = lower(raw, source_path='ERB/魔改内容/qol/qol_fish.ERB', author=False, aliases={},
                      symbols=Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS))
        self.assertTrue(unit.issues)

    def test_image_instruction_cannot_borrow_the_misc_owner_name(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        raw = ('@生成图片(ARGS,ARGS:1)\n#FUNCTION\n' + '\n' * 147 +
               'GCREATEFROMFILE NEXT_GID, ARGS\nRETURNF 1\n').encode()
        unit, = lower(raw, source_path='ERB/魔改内容/Misc.ERB', author=False, aliases={},
                      symbols=Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS))
        self.assertTrue(any(issue.at.line == 150 for issue in unit.issues), unit.issues)

    def test_script_cannot_claim_system_or_resource_capabilities(self):
        from tools.n01.binary_pack import native_policy

        for wire in ('host.chkdata', 'host.deldata', 'host.savechara', 'host.xml.11', 'qol.graph.execute'):
            with self.subTest(wire=wire), self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([wire])


class Stage11Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source

    def test_matrix_fill_is_one_distinct_write(self):
        from tools.n01.binary_pack import _ERH, _frame_unit, native_policy
        from tools.n01.kojo_core import lower_unit

        bank = 'erh.CARD_EQUIP_CACHE'
        unit, _ = self.source(b'VARSET CARD_EQUIP_CACHE, -1', _ERH[bank])
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        grant, effect = next((b, e) for b, e in effects if b.name == 'fill.0.' + bank)
        self.assertEqual((grant.mode, grant.permission, grant.scope, grant.parameters), (3, 2, 4, (1,)))
        self.assertEqual(len(effect.args), 1)
        self.assertEqual(sum(b.name.endswith(bank) for b, _ in effects), 1)
        cells, _ = native_policy(['write.' + bank])
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            lower_unit(_frame_unit(unit, defaults=self.defaults), bindings=cells)

    def test_shared_matrix_clear_uses_verified_whole_bank_with_or_without_zero(self):
        from tools.n01.binary_pack import _ERH, _frame_unit

        bank = 'erh.TalentSet'
        field = _ERH[bank]
        for command in (b'VARSET TalentSet', b'VARSET TalentSet, 0', b'VARSET TalentSet:C_ID:0, 0'):
            with self.subTest(command=command):
                unit, symbols = self.source(b'#DIM C_ID\n' + command, field)
                self.assertFalse(unit.issues, unit.issues)
                _, grants, effects = self.compile_frame(unit, symbols=symbols, checked_erh=lambda n: n == bank)
                self.assertEqual([b.name for b in grants if b.name.endswith(bank)], ['fill.0.' + bank])
                clear, = [e for b, e in effects if b.name == 'fill.0.' + bank]
                self.assertEqual([(a.tag, a.value) for a in clear.args], [(1, 0)])
                with self.assertRaisesRegex(ValueError, 'unbound matrix fill'):
                    _frame_unit(unit, defaults=self.defaults, symbols=symbols, checked_erh=lambda n: False)

        local, symbols = self.source(b'#DIM TalentSet, 3, 2\nVARSET TalentSet, 0')
        self.assertFalse(local.issues, local.issues)
        _, grants, _ = self.compile_frame(local, symbols=symbols)
        self.assertNotIn('fill.0.' + bank, [b.name for b in grants])

    def test_matrix_read_and_write_keep_both_axes(self):
        from tools.n01.binary_pack import _ERH, _frame_unit
        from tools.n01.terms import Slot

        bank = 'erh.CARD_EQUIP_CACHE'
        unit, _ = self.source(b'CARD_EQUIP_CACHE:299:19 = CARD_EQUIP_CACHE:0:1', _ERH[bank])
        self.assertFalse(unit.issues, unit.issues)
        ops = _frame_unit(unit, defaults=self.defaults).ops
        store, = [op.value for op in ops if op.kind == 'store' and op.value.dest.bank == bank]
        self.assertEqual((store.dest, store.value), (Slot(bank, (299, 19)), Slot(bank, (0, 1))))

    def test_matrix_wrong_axis_rank_type_and_range(self):
        from tools.n01.binary_pack import _ERH

        for body in (b'LOCAL = CARD_EQUIP_CACHE', b'CARD_EQUIP_CACHE:1 = 0',
                     b'LOCAL = CARD_EQUIP_CACHE:300:0', b'CARD_EQUIP_CACHE:0:20 = 1',
                     b'VARSET CARD_EQUIP_CACHE, "text"', b'VARSET CARD_EQUIP_CACHE, 1, 0, 1'):
            with self.subTest(body=body):
                unit, _ = self.source(body, _ERH['erh.CARD_EQUIP_CACHE'])
                self.assertTrue(unit.issues)

    def test_train_counts_declarations_before_choosing_the_winner(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import CoreLoweringError, lower_unit
        from tools.n01.symbols import BUILTINS, PackageNames, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        raw = (b'@USERSHOP\nBEGIN TRAIN\n@SHOW_STATUS\nPRINTL status\n@SHOW_USERCOM\nPRINTL menu\n'
               b'@USERCOM\nRETURN 1\n@SOURCE_CHECK\nRETURN 0\n@COM_ABLE318\nRETURN 1\n')
        files = {p: lower(data, author=False, aliases={}, symbols=symbols)
                 for p, data in [('main', raw), ('other', b'@COM_ABLE318\nRETURN 0\n')]}
        package = PackageNames(labels=Counter(u.name for group in files.values() for u in group))
        root = bind(files, package=package, writer_symbols=symbols, engine_order=tuple(files))['main'][0]
        self.assertFalse(root.issues, root.issues)
        self.assertEqual(root.ops[0][:2], ('begin', 'TRAIN'))
        with self.assertRaises(CoreLoweringError):
            lower_unit(root)

    def test_train_requires_source_check(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, PackageNames, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        units = lower(b'@USERSHOP\nBEGIN TRAIN\n@SHOW_STATUS\nPRINTL status\n@SHOW_USERCOM\nPRINTL menu\n'
                      b'@USERCOM\nRETURN 1\n', author=False, aliases={}, symbols=symbols)
        package = PackageNames(labels=Counter(u.name for u in units))
        root = bind({'game': units}, package=package, writer_symbols=symbols, engine_order=('game',))['game'][0]
        self.assertIn('begin-entry', [i.code for i in root.issues])

    def test_millisecond_reads_cannot_be_folded(self):
        from tools.n01.terms import Builtin, stable_index

        unit, _ = self.source(b'LOCAL = GETMILLISECOND()\nLOCAL:1 = GETMILLISECOND()')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        self.assertFalse(stable_index(Builtin('GETMILLISECOND', ())))
        self.assertNotIn('GETMILLISECOND', [b.name for b in grants if b.mode == 1])
        self.assertEqual([b.mode for b, _ in effects if b.name == 'host.clock.ms'], [4, 4])

    def test_statement_samples_once_then_writes_result_before_the_next_read(self):
        unit, symbols = self.source(b'GETMILLISECOND\nGETMILLISECOND')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, _ = self.compile_frame(unit, symbols=symbols)
        for start, op in enumerate(unit.ops[:2], 1):
            read = program.nodes[start - 1].value
            write = program.nodes[read.next.node - 1].value
            self.assertEqual(grants[read.capability - 1].name, 'host.clock.ms')
            self.assertEqual(grants[write.capability - 1].name, 'write.RESULT')
            index, sample = write.args
            self.assertEqual((index.tag, index.value, sample.tag, sample.value), (1, 0, 5, read.destination))
            self.assertEqual(write.next.node, start + 1)
            self.assertIn(op.at, program.nodes[read.next.node - 1].sources)

    def test_swap_checks_both_vector_reads_before_writes(self):
        unit, _ = self.source(b'#DIM DYNAMIC MOVES, 225\nSWAP MOVES:LOCAL, MOVES:(LOCAL+1)')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        actions = [b.name for b, _ in effects if b.name in ('frame.d.i.get', 'frame.d.i.set')]
        self.assertEqual(actions, ['frame.d.i.get', 'frame.d.i.get', 'frame.d.i.set', 'frame.d.i.set'])

    def test_phase_permits_keep_title_binding_and_exact_origins(self):
        from tools.n01.binary_pack import _legacy_op, native_policy

        grants, sites = native_policy(('begin.train', 'begin.shop', 'begin.first', 'title.real_time_save'))
        self.assertEqual(grants[0].name, 'title.real_time_save')
        self.assertEqual([(s.route[4], s.route[5], s.items[0][0].start, s.items[0][0].stop) for s in sites[1:]], [
            ('begin.first', 'SYSTEM_TITLE:115', 3663, 3674),
            ('begin.shop', 'EVENTFIRST:30', 599, 609),
            ('begin.train', 'USERSHOP:325', 10130, 10141)])
        for grant, site in zip(grants[1:], sites[1:]):
            self.assertEqual((grant.mode, grant.permission, grant.parameters, grant.result), (5, 4, (), 0))
            self.assertEqual((site.binding, site.items[0][1:]), (grant.id, (grant.name, (0, None))))
            self.assertEqual(_legacy_op(grant.name, {'op': {'begin': (11, True)}}), 11)
        with self.assertRaisesRegex(ValueError, 'D1 drift'):
            _legacy_op('begin.train', {'op': {'begin': (11, False)}})

    def test_phase_rendezvous_requires_linker_witness(self):
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import CoreLoweringError, _Target, _compile
        from tools.n01.symbols import BUILTINS, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        # USERSHOP:325-326 has a physical RETURN after BEGIN. This edge
        # must remain structural only; a phase transition is not that RETURN.
        unit, = lower(b'@USERSHOP\nBEGIN TRAIN\nRETURN 1\n', author=False, aliases={}, symbols=symbols)
        self.assertFalse(unit.issues, unit.issues)
        site = unit.ops[0].at
        target = _Target(unit, 1, 1, (), 1)
        with self.assertRaisesRegex(CoreLoweringError, 'unbound system phase'):
            _compile(target, {}, {}, phase_sites={site: 'SHOP'})
        program = _compile(target, {}, {}, phase_sites={site: 'TRAIN'})
        wait = program.nodes[0]
        self.assertEqual((wait.tag, wait.sources, wait.value.wait_id, wait.value.kind), (4, (site,), 0xfffffffe, 1))
        self.assertFalse(any(node.tag in (5, 7) for node in program.nodes))

    def test_no_direct_storage_or_phase_capability(self):
        from tools.n01.binary_pack import native_policy

        for wire in ('DELDATA', 'SAVEDATA', 'SAVEGLOBAL', 'SAVECHARA', 'host.begin'):
            with self.subTest(wire=wire), self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
                native_policy([wire])


class Stage11Wave2Tests(unittest.TestCase):
    defaults = dict(Stage4Wave1Tests.defaults, A=200, I=200)
    source = Stage9Wave1Tests.source
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_disabled_debug_print_does_not_publish_train_events(self):
        from tools.n01.symbols import _GameRenames, _without_disabled

        lines = ['@EVENTTRAIN', '[SKIPSTART]', '@EVENTTRAIN', ';#; PRINTFORMW %CALLNAME:LOCAL%',
                 '@EVENTCOMEND', '[SKIPEND]', '@EVENTCOM']
        self.assertEqual(_without_disabled(lines, _GameRenames()), ['@EVENTTRAIN', '@EVENTCOM'])
        lines[3] = ';#; @EVENTTRAIN'
        self.assertEqual(_without_disabled(lines, _GameRenames()), lines)

    def test_train_later_keeps_event_metadata(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Symbols

        events = lower(b'@EVENTTRAIN\n#LATER\nRETURN 0\n@USERCOM\n#LATER\nRETURN 0\n',
                       author=False, aliases={}, symbols=Symbols(native=True, game=True, engine_ordered=True,
                                                                macro_names=set()))
        self.assertFalse(events[0].issues, events[0].issues)
        self.assertEqual(events[0].ops[0].kind, 'event-later')
        self.assertTrue(events[1].issues)

    def test_chara_second_dimension_dictionary_is_not_an_actor_or_row(self):
        from hashlib import sha256
        from tools.n01.batch import Source, scan_game_symbols
        from tools.n01.terms import Index, Slot, expression

        data = {'ERB/魔改内容/SEMEN_MATRIX.ERH': b'#DIM CHARADATA SAVEDATA SEMEN_MATRIX, 300, 4\n',
                'ERB/魔改内容/SEMEN_MATRIX@2.ERD': '1,膣内射精量\n'.encode()}
        manifest = [Source(path, sha256(raw).hexdigest(), 'utf-8') for path, raw in data.items()]
        profile = replace(Profile.native_rules(), baseline='phase-a-game-4981', load_order='emuera-enumerated-v1')
        symbols, _ = scan_game_symbols(manifest, lambda src: data[src.path], profile)
        self.assertEqual(expression('SEMEN_MATRIX:TARGET:LOCAL:膣内射精量', symbols),
                         Slot('SEMEN_MATRIX', (Index(Slot('TARGET', (0,))), Index(Slot('LOCAL', (0,))), 1)))
        self.assertNotIn(('SEMEN_MATRIX', '膣内射精量'), symbols.names)

    def test_charm_factor_keeps_live_argument_and_real_method(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Definition, Symbols
        from tools.n01.terms import Method, Slot, Store

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          methods=frozenset({'magic_charmfactor'}))
        symbols.names['PALAM', '恭順'] = Definition('CSV/Palam.als', 1, 10)
        raw = '@SOURCE_EXTRA(ARG)\nCUP:ARG:恭順 *= MAGIC_CharmFactor(3)\nRETURN 0\n'.encode()
        unit, = lower(raw, author=False, aliases={}, symbols=symbols)
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value, Store(Slot('CUP', ('ARG', 10)), Method('magic_charmfactor', (3,)), '*='))

    def test_graph_counts_are_fixed_integer_effects(self):
        from tools.n01.terms import native_signature

        self.assertEqual(native_signature('qol.graph.421'), ((2,), 1, 4))
        self.assertEqual(native_signature('qol.graph.430'), ((2, 2), 1, 4))
        self.assertIsNone(native_signature('qol.graph.429'))

    def test_menu_functions_are_not_generic_command_grants(self):
        from tools.n01.binary_pack import native_policy

        grants, _ = native_policy(['host.menu.pop', 'host.menu.sequence'])
        self.assertEqual([(g.name, g.mode, g.parameters, g.result) for g in grants],
                         [('host.menu.pop', 4, (), 2), ('host.menu.sequence', 4, (2,), 1)])
        unit, _ = self.source(b'HTML_POPPRINTINGSTR')
        self.assertTrue(unit.issues)

    def test_write_only_cell_still_requires_live_axis_read(self):
        unit, _ = self.source(b'A:I = 9')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        self.assertEqual({g.name for g in grants} & {'A', 'I', 'write.A', 'write.I'}, {'write.A', 'I'})
        grant, effect = next((g, e) for g, e in effects if g.name == 'write.A')
        self.assertEqual((grant.scope, grant.permission, grant.parameters), (4, 2, (1, 1)))
        self.assertEqual((effect.args[0].tag, effect.args[1].value), (4, 9))

    def test_compound_letter_write_requires_both_permissions(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import CoreLoweringError, lower_unit

        unit, _ = self.source(b'I:199 += 1')
        self.assertFalse(unit.issues, unit.issues)
        framed = _frame_unit(unit, defaults=self.defaults)
        grants = read_requirements([(1, framed)])
        lower_unit(framed, bindings=grants)
        for missing in ('I', 'write.I'):
            with self.subTest(missing=missing), self.assertRaises(CoreLoweringError):
                lower_unit(framed, bindings=[g for g in grants if g.name != missing])

    def test_letter_extent_and_bulk_are_not_inferred(self):
        from tools.n01.binary_pack import _frame_unit, native_policy

        unit, _ = self.source(b'A:200 = 1')
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(ValueError, 'invalid letter cell'):
            _frame_unit(unit, defaults=self.defaults)
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(['bulk.set0.I'])

    def test_author_cannot_request_letter_cells(self):
        from tools.n01.binary_pack import read_requirements

        unit, _ = self.source(b'I:0 = A:0')
        self.assertFalse(unit.issues, unit.issues)
        grants = read_requirements([(1, replace(unit, author=True))])
        self.assertFalse({'A', 'I', 'write.A', 'write.I'} & {g.name for g in grants})


class Stage11Wave3Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    source = Stage9Wave1Tests.source
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_skip_stays_disabled_through_balanced_debug_sections(self):
        from tools.n01.symbols import _GameRenames, _without_disabled

        lines = ['@EVENTTRAIN', '[SKIPSTART]', ';#; PRINTFORMW debug', '[IF_DEBUG]',
                 'PRINTFORML diagnostic', '[ENDIF]', '@EVENTTRAIN', '@EVENTCOMEND', '[SKIPEND]', '@EVENTCOM']
        self.assertEqual(_without_disabled(lines, _GameRenames()), ['@EVENTTRAIN', '@EVENTCOM'])
        lines.remove('[ENDIF]')
        self.assertEqual(_without_disabled(lines, _GameRenames()), lines)

    def test_train_count_mismatch_keeps_target_and_rejection(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.compiler import lower
        from tools.n01.symbols import PackageNames, Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set())
        raw = (b'@USERSHOP\nBEGIN TRAIN\n@SHOW_STATUS\nPRINTL status\n@SHOW_USERCOM\nPRINTL menu\n'
               b'@USERCOM\nRETURN 1\n@SOURCE_CHECK\nRETURN 0\n@EVENTTRAIN\nRETURN 0\n')
        units = lower(raw, author=False, aliases={}, symbols=symbols)
        package = PackageNames(labels=Counter(u.name for u in units))
        package.labels['eventtrain'] += 1
        root = bind({'game': units}, package=package, writer_symbols=symbols, engine_order=('game',))['game'][0]
        self.assertEqual(root.issues[0].code, 'begin-entry')
        self.assertIn('EVENTTRAIN labels=2 matches=1', root.issues[0].detail)
        self.assertFalse(root.ops)

    def test_calendar_uses_csv_then_exact_alias(self):
        from tools.n01.symbols import Symbols
        from tools.n01.terms import Slot, expression

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set())
        symbols.table('CSV/DAY.csv', '2,季节\n'.encode(), strict=True)
        symbols.game_aliases('CSV/DAY.als', '2,季節\n9,季节\n'.encode())
        self.assertEqual(expression('DAY:季節', symbols), Slot('DAY', (2,)))
        self.assertEqual(expression('DAY:季节', symbols), Slot('DAY', (2,)))

    def test_area_xor_is_a_read_modify_write(self):
        from tools.n01.terms import Expr, Slot, Store

        unit, _ = self.source(b'RESULT ^= (1 << 12) - 1')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value, Store(Slot('RESULT', (0,)), Expr('-', (Expr('<<', (1, 12)), 1)), '^='))
        _, grants, effects = self.compile_frame(unit)
        self.assertTrue({'RESULT', 'write.RESULT'} <= {g.name for g in grants})
        mask, = [e.args[-1] for g, e in effects if g.name == 'write.RESULT' and e.args[-1].tag == 6]
        self.assertEqual((mask.value, mask.args[0].tag, mask.args[1].value), (19, 4, 2))

    def test_filter_path_and_owner_do_not_replace_the_hash(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Symbols

        raw = ('@过滤器表示\n' + '\n' * 89 + 'HTML_POPPRINTINGSTR\nRETURN 0\n').encode()
        unit, = lower(raw, source_path='ERB/SHOP関連/OPTION_COM_FILTER.ERB', author=False, aliases={},
                      symbols=Symbols(native=True, engine_ordered=True, game=True, macro_names=set()))
        self.assertTrue(unit.issues)

    def test_local_postindex_reads_static_source_before_one_increment(self):
        unit, _ = self.source(b'#DIM DYNAMIC VALID_CHARA_COUNT\n#DIM CHARA\nLOCAL:(VALID_CHARA_COUNT++) = CHARA')
        self.assertFalse(unit.issues, unit.issues)
        program, _, effects = self.compile_frame(unit)
        read, = [e for g, e in effects if g.name == 'frame.s.i.get']
        inc, = [e for g, e in effects if g.name == 'frame.d.i.postinc']
        write, = [e for g, e in effects if g.name == 'frame.s.i.set']
        self.assertEqual(program.node(read.next.node).value, inc)
        self.assertEqual(program.node(inc.next.node).value, write)
        self.assertEqual(tuple(a.value for a in write.args), (1, 200, inc.destination, read.destination))

    def test_private_postindex_captures_whole_source_before_resolving_address(self):
        unit, _ = self.source(b'#DIM DYNAMIC SHUFFLED_CHILDREN, 100\n#DIM DYNAMIC ARRAY_INDEX\n'
                              b'SHUFFLED_CHILDREN:(ARRAY_INDEX++) = LOCAL:1 * 1000 + LOCAL')
        self.assertFalse(unit.issues, unit.issues)
        program, _, effects = self.compile_frame(unit)
        inc, = [e for g, e in effects if g.name == 'frame.d.i.postinc']
        write, = [e for g, e in effects if g.name == 'frame.d.i.set']
        capture, = [n.value for n in program.nodes if n.tag == 5 and not n.value.capability
                    and program.node(n.value.next.node).value == inc]
        # The product is captured before the second LOCAL read, not inlined.
        total = capture.args[0]
        self.assertEqual((total.tag, total.args[0].tag), (6, 5))
        product, = [n.value for n in program.nodes if n.tag == 5 and not n.value.capability
                    and n.value.destination == total.args[0].value]
        self.assertEqual((total.value, product.args[0].value), (1, 3))
        self.assertEqual((product.args[0].tag, product.args[0].args[1].value), (6, 1000))
        second = program.node(product.next.node).value
        self.assertEqual((second.destination, program.node(second.next.node).value), (total.args[1].value, capture))
        self.assertEqual(program.node(inc.next.node).value, write)
        self.assertEqual(tuple(a.value for a in write.args[1:]), (100, inc.destination, capture.destination))

    def test_postindex_rejects_non_scalar_counter(self):
        unit, _ = self.source(b'#DIM DYNAMIC IDX, 2\nLOCAL:(IDX++) = LOCAL')
        self.assertTrue(unit.issues)

    def test_predecrement_writes_once_and_only_calls_in_selected_arm(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.compiler import lower
        from tools.n01.kojo_core import lower_units
        from tools.n01.symbols import Symbols

        raw = (b'@MOAN_CN(ARG, ARG:1)\n#FUNCTIONS\n#DIMS DYNAMIC strOut\n'
               b'strOut += "prefix" + (--ARG:1 > 0 ? UNCAPITALIZE("X") + " " # "")\nRETURNF strOut\n'
               b'@UNCAPITALIZE(ARGS)\n#FUNCTIONS\nLOCALS \'= ARGS\nRETURNF LOCALS\n')
        methods = frozenset({'moan_cn', 'uncapitalize'})
        units = lower(raw, author=False, aliases={}, symbols=Symbols(native=True, game=True, engine_ordered=True,
                      macro_names=set(), methods=methods, text_methods=methods))
        self.assertFalse([issue for u in units for issue in u.issues])
        framed = [_frame_unit(u, defaults=self.defaults) for u in units]
        program, _ = lower_units(framed, bindings=read_requirements(enumerate(framed, 1)))
        update, = [n.value for n in program.nodes if n.tag == 5 and not n.value.capability and n.value.destination == 2]
        calc, = [n.value.args[0] for n in program.nodes if n.tag == 5 and n.value.destination == update.args[0].value]
        self.assertEqual((calc.value, calc.args[1].value, calc.args[2].value), (16, -(1 << 63), 2))
        branch = program.node(update.next.node).value
        (test, yes), = branch.arms
        self.assertEqual(test.args[0], update.args[0])
        call, = [n.value for n in program.nodes if n.tag == 7]
        self.assertEqual(program.node(yes.node).value, call)
        self.assertEqual(program.node(branch.otherwise.node).value.args[0].value, '')
        self.assertEqual(program.node(branch.otherwise.node).value.next, program.node(call.next.node).value.next)

    def test_predecrement_does_not_invent_an_argument(self):
        unit, _ = self.source(b'LOCALS += (--ARG:1 > 0 ? "x" # "")')
        self.assertTrue(unit.issues)


class Stage12Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source

    def test_toint_keeps_text_method_and_integer_identity(self):
        from tools.n01.terms import Builtin, Literal

        unit, _ = self.source(b'LOCAL = TOINT("19")\nLOCAL:1 = TOINT(9007199254740993)')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.value, Builtin('TOINT', (Literal('19'),)))
        self.assertEqual(unit.ops[1].value.value, 9007199254740993)
        _, grants, _ = self.compile_frame(unit)
        self.assertEqual([(g.name, g.parameters) for g in grants if g.access == 'pure'], [('TOINT', (2,))])

    def test_to_int_decimal_negative_product_has_one_truncation_boundary(self):
        from tools.n01.terms import Builtin, Expr, Literal

        unit, _ = self.source(b'LOCAL = TOINT(-19 * 1.1)')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.value, Builtin('ft.idm', (Expr('-', (19,)), Literal('1.1'))))
        _, grants, effects = self.compile_frame(unit)
        helper, = [g for g in grants if g.access == 'pure']
        self.assertEqual((helper.mode, helper.permission, helper.parameters, helper.result), (1, 4, (1, 2), 1))
        tree, = [e.args[-1] for g, e in effects if g.name == 'frame.s.i.set']
        self.assertEqual((tree.tag, tree.value, tree.args[1].value), (7, helper.id, '1.1'))

    def test_decimal_reads_private_and_character_banks_in_guards_and_stores(self):
        unit, _ = self.source('#DIM 変動値\n変動値 = TOINT(変動値 * 0.7)\n'
                              'SIF BASE:0:0 < TOINT(MAXBASE:0:0 * 0.4)\n'
                              '    DOWNBASE:0:0 = TOINT(POWER(0.95, ITEM:1) * DOWNBASE:0:0)'.encode())
        self.assertFalse(unit.issues, unit.issues)
        _, grants, _ = self.compile_frame(unit)
        self.assertTrue({'ft.idm', 'ft.dipim', 'BASE', 'MAXBASE', 'DOWNBASE', 'write.DOWNBASE'} <= {g.name for g in grants})

    def test_integer_division_is_captured_before_later_prefix(self):
        unit, _ = self.source(b'RESULT = TOINT((LOCAL / 2) * 0.75 + (++LOCAL))')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        read, = [e for g, e in effects if g.name == 'frame.s.i.get']
        inc, = [e for g, e in effects if g.name == 'frame.s.i.preinc']
        div = program.node(read.next.node).value
        self.assertEqual((div.args[0].tag, div.args[0].value, program.node(div.next.node).value), (6, 4, inc))
        call = program.node(inc.next.node).value.args[0]
        self.assertEqual((grants[call.value-1].name, tuple(a.value for a in call.args)),
                         ('ft.idmia', (div.destination, '0.75', inc.destination)))

    def test_decimal_cannot_cross_an_unrelated_integer_call(self):
        unit, _ = self.source(b'LOCAL = TOINT(MAX(1.5, LOCAL) * 0.7)')
        self.assertTrue(unit.issues)

    def test_config_keeps_engine_key_and_return_types(self):
        unit, _ = self.source(b'PRINTFORML {GETCONFIG("FPS")}\nLOCALS \'= GETCONFIGS(LOCALS:1)\n'
                              b'LOCAL = GETCONFIG("unknown")')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, _ = self.compile_frame(unit)
        self.assertEqual({g.name: (g.mode, g.parameters, g.result) for g in grants if g.name.startswith('GETCONFIG')},
                         {'GETCONFIG': (1, (2,), 1), 'GETCONFIGS': (1, (2,), 2)})
        self.assertEqual(unit.ops[-2].value.value.args[0].text, 'unknown')

    def test_config_requires_text(self):
        unit, _ = self.source(b'LOCAL = GETCONFIG(1)')
        self.assertTrue(unit.issues)

    def test_prefix_is_a_single_write_in_the_selected_arm(self):
        unit, _ = self.source(b'SIF LOCAL && (++LOCAL:1) % 4 == 0\n    RESULT = --LOCAL:2')
        self.assertFalse(unit.issues, unit.issues)
        program, _, effects = self.compile_frame(unit)
        read, = [e for g, e in effects if g.name == 'frame.s.i.get']
        inc, = [e for g, e in effects if g.name == 'frame.s.i.preinc' and g.permission == 2]
        dec, = [e for g, e in effects if g.name == 'frame.s.i.predec' and g.permission == 2]
        branch = program.node(read.next.node).value
        self.assertEqual(program.node(branch.arms[0][1].node).value, inc)
        self.assertNotEqual(program.node(branch.otherwise.node).value, inc)
        self.assertEqual((tuple(a.value for a in inc.args), dec.args[2].value), ((1, 200, 1), 2))

    def test_prefix_cannot_mutate_global(self):
        unit, _ = self.source(b'LOCAL = ++FLAG:1')
        self.assertTrue(unit.issues)

    def test_joined_text_vector_uses_resolved_header_constants(self):
        from tools.n01.compiler import lower
        from tools.n01.symbols import Symbols

        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set())
        symbols.header('ERB/Headers/EQUIPNAME_TAGS.ERH', '#DIMS CONST EQUIPNAME_帽子 = "帽子"\n'.encode())
        raw = '@SHOW_CLOTHES\n{\n#DIMS CONST 表示部位, 3 = "",\n EQUIPNAME_帽子, "靴"\n}\nRETURN\n'.encode()
        unit, = lower(raw, author=False, aliases={}, symbols=symbols)
        self.assertFalse(unit.issues, unit.issues)
        vector, = unit.private
        self.assertEqual((vector.at.line, vector.initial, vector.const), (2, ('', '帽子', '靴'), True))

    def test_joined_text_vector_rejects_live_name(self):
        unit, _ = self.source(b'{\n#DIMS CONST LABELS, 2 = "",\n LOCALS\n}')
        self.assertTrue(unit.issues)

    def test_pinned_wood_reader_uses_only_a_bound_key_and_cursor(self):
        from pathlib import Path
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, Symbols

        root = source_root()
        path = 'ERB/魔改内容/qol/qol_wood.ERB'
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        for header in ('ERB/魔改内容/qol/qol_db.ERH', 'ERB/コマンド関連/COMF/外出系/FISH.ERH'):
            symbols.header(header, (root / header).read_bytes())
        units = lower((root / path).read_bytes(), source_path=path, author=False, aliases={}, symbols=symbols)
        unit, = [u for u in units if u.name == 'qol_wood_load']
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        calls = {int(g.name.rsplit('.', 1)[1]): (g, e) for g, e in effects if g.name.startswith('qol.wood.')}
        self.assertEqual(set(calls), {*range(264, 274), 275})
        self.assertEqual(grants[calls[264][1].args[0].value-1].name, 'TOSTR')
        for row, (grant, _) in calls.items():
            self.assertEqual((grant.mode, grant.parameters, grant.result),
                             (4, (2,) if row == 264 else (1,), 2 if row in (266, 271, 272, 273) else 1))
        self.assertEqual([op.kind for op in unit.ops if op.at.line in (265, 274, 275)], ['if', 'end', 'store'])
        branch = program.node(calls[265][1].next.node).value
        self.assertEqual(program.node(branch.arms[0][1].node).value, calls[266][1])
        self.assertEqual(program.node(branch.otherwise.node).value, calls[275][1])

    def test_copied_reader_is_not_a_grant(self):
        unit, _ = self.source(b'LOCAL = SQL_P_EXECUTE_READER("QOL_DISH_DB", "SELECT name FROM QOL_WOOD_DB", "1")')
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED: pure SQL_P_EXECUTE_READER'):
            self.compile_frame(unit)


class Stage12Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source
    units = Stage6Wave2Tests.units

    def test_static_try_preserves_miss_edge(self):
        unit, _ = self.source(b'TRYCCALL CA_RECONCILE\nCATCH\nPRINTFORML missing\nENDCATCH')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.fragments, ('CA_RECONCILE',))
        program, _, effects = self.compile_frame(unit)
        self.assertEqual([b.mode for b, _ in effects if b.name == 'dispatch.try'], [5])
        branch = next(n.value for n in program.nodes if n.tag == 2)
        self.assertNotEqual(branch.arms[0][1], branch.otherwise)
        self.assertEqual(program.node(branch.otherwise.node).sources[0].line, 4)

    def test_static_try_does_not_erase_actual(self):
        unit, _ = self.source(b'TRYCCALL CA_RECONCILE(LOCAL)\nCATCH\nENDCATCH')
        self.assertTrue(unit.issues)

    def test_dq_length_is_live_result(self):
        unit, = self.units(b'@DQPRINT(ARGS)\nSTRLENFORM %ARGS%\nRETURN RESULT\n')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        write = next(e for b, e in effects if b.name == 'write.RESULT')
        self.assertEqual(grants[write.args[-1].value - 1].name, 'STRLENS')

    def test_cache_is_ordered_not_pure(self):
        unit, _ = self.source(b'BITMAP_CACHE_ENABLE 1')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.mode) for b, _ in effects[:2]], [('host.bitmap_cache', 4), ('write.RESULT', 3)])

    def test_selection_full_width_padding(self):
        unit, _ = self.source('PRINTBUTTON @"%UNICODE(0x3000) * 2%［全部初期］%UNICODE(0x3000) * 2%", 1008'.encode())
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.render().count('\u3000'), 4)

    def qol(self, stem, name):
        from pathlib import Path
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols
        from tools.n01.terms import _GAME_SCALARS

        root = source_root()
        path = 'ERB/魔改内容/qol/' + stem + '.ERB'
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          methods=(name, 'get_mapid'), builtins=BUILTINS | GAME_QUERIES | _GAME_SCALARS.keys())
        header = 'ERB/魔改内容/qol/' + stem.removesuffix('_query') + '.ERH'
        symbols.header(header, (root / header).read_bytes())
        units = lower((root / path).read_bytes(), source_path=path, author=False, aliases={}, symbols=symbols)
        unit = next(u for u in units if u.name == name)
        self.assertFalse(unit.issues, unit.issues)
        return unit

    def test_recipe_bound_integers(self):
        unit = self.qol('qol_PHARMACY', 'qol_recipe_data')
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.parameters, b.result, b.mode) for b, _ in effects if b.name.startswith('qol.')],
                         [(f'qol.pharma.{row}', (1, 1), 2 if row == 433 else 1, 4) for row in (433, 443, 445, 447)])

    def test_graph_keeps_real_map_method(self):
        from tools.n01.terms import calls

        unit = self.qol('qol_graph_query', 'graph_node_exists')
        query = next(op.value.value for op in unit.ops if op.at.line == 336)
        self.assertEqual((query.name, tuple(a.name for a in query.args)), ('qol.graphquery.336', ('TOSTR', 'TOSTR')))
        self.assertEqual([c.name for c in calls(query)], ['get_mapid'])

    def test_copied_scalar_has_no_site(self):
        unit, _ = self.source(b'LOCAL = SQL_P_EXECUTE_SCALAR_LONG("QOL_DISH_DB", "SELECT COUNT(*) FROM GRAPH_EDGE")')
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED: pure SQL_P_EXECUTE_SCALAR_LONG'):
            self.compile_frame(unit)

    def test_save_mark_has_no_ordinary_writer(self):
        from tools.n01.binary_pack import _WRITABLE, _bulk_bank
        self.assertNotIn('erh.NEW_SAVE_MARK', _WRITABLE)
        self.assertIsNone(_bulk_bank('NEW_SAVE_MARK'))

    def test_shop_call_needs_exact_default_contract(self):
        from tools.n01.compiler import Span
        from tools.n01.kojo_core import CoreLoweringError, _Target, _compile
        from tools.n01.terms import Parameter, Slot

        owner, = self.units(b'@USERSHOP\nCALL Real_Time_Save\nRETURN 1\n')
        self.assertFalse(owner.issues, owner.issues)
        op = owner.ops[0]._replace(at=Span(415, 12792, 12812))
        owner = replace(owner, ops=(op, *owner.ops[1:]))
        target = replace(owner, params=tuple(Parameter(Slot('ARG', (i,)), 0) for i in range(2)))
        lookup = {'real_time_save': _Target(target, 2, 2, (1, 1), 1)}
        program = _compile(_Target(owner, 1, 1, (), 1), lookup, {}, title_load=True)
        self.assertEqual(program.nodes[0].value.wait_id, 0xfffffffd)
        changed = replace(owner, ops=(op._replace(value=op.value._replace(args=(1001,))), *owner.ops[1:]))
        with self.assertRaisesRegex(CoreLoweringError, 'shop manage contract'):
            _compile(_Target(changed, 1, 1, (), 1), lookup, {}, title_load=True)

    def test_snapshot_has_no_package_supplied_operands(self):
        from tools.n01.compiler import Op, Span
        from tools.n01.kojo_core import CoreLoweringError, _Target, _compile
        from tools.n01.terms import Literal, Slot

        unit, = self.units(b'@COM444\nRETURN 1\n')
        at = Span(94, 2512, 2578)
        op = Op('save-character', (Literal('TEMP_MOB'), Literal('刚刚遇到的女孩子'), Slot('RANDOM_CHARANUM', (0,))), at)
        target = _Target(replace(unit, ops=(op, *unit.ops)), 1, 1, (), 1)
        with self.assertRaisesRegex(CoreLoweringError, 'unbound character snapshot'):
            _compile(target, {}, {})
        program = _compile(target, {}, {}, phase_sites={at: 'TEMP_MOB'})
        self.assertEqual((program.nodes[0].tag, program.nodes[0].value.wait_id), (4, 0xfffffffc))
        self.assertFalse(any(n.tag == 5 for n in program.nodes))
        other = op._replace(value=(Literal('OTHER'), *op.value[1:]))
        with self.assertRaisesRegex(CoreLoweringError, 'unbound character snapshot'):
            _compile(replace(target, unit=replace(unit, ops=(other, *unit.ops))), {}, {}, phase_sites={at: 'TEMP_MOB'})

    def test_card_handler_name_alone_is_not_authority(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.symbols import PackageNames, Symbols

        units = self.units(b'@CALLER\n#DIM DYNAMIC L_OUT\nCALL CARD_EFFECT_BLANK(1,L_OUT,2)\nRETURN 1\n'
                           b'@CARD_EFFECT_BLANK(TRIGGER,MOD_VALUE,EVENT_ARG)\n#DIM DYNAMIC TRIGGER\n'
                           b'#DIM REF MOD_VALUE\n#DIM DYNAMIC EVENT_ARG\nMOD_VALUE = 1\nRETURN 1\n')
        self.assertFalse([u.issues for u in units if u.issues])
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set())
        package = PackageNames(labels=Counter(u.name for u in units))
        linked = bind({'copy': units}, package=package, writer_symbols=symbols, engine_order=('copy',))['copy']
        self.assertEqual(linked[0].issues[0].code, 'ref-argument')


class Stage12Wave3Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source
    qol = Stage12Wave2Tests.qol

    def test_version_character_columns(self):
        from tools.n01.binary_pack import _ERH, _frame_unit
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols

        names = ('M_CFLAG', 'Setting_CFLAG')
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), system_no_target=False,
                          shared={k: _ERH['erh.' + k] for k in names}, builtins=BUILTINS | GAME_QUERIES)
        body = ''.join(f'FOR LOCAL, 0, VARSIZE("{k}")\nCVARSET {k}, LOCAL, 0\nNEXT\n' for k in names)
        unit, = lower(('@VERSION_UP\n' + body + 'RETURN 0\n').encode(), author=False, aliases={}, symbols=symbols)
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        framed = _frame_unit(unit, defaults=self.defaults, symbols=symbols,
                             checked_erh=lambda wire: symbols.shared_decl(wire[4:]) == _ERH[wire])
        self.assertEqual([op.value.limit for op in framed.ops if op.kind == 'for'],
                         [_ERH['erh.' + k].size for k in names])
        self.assertFalse(any('VARSIZE' in b.name for b in grants))
        # A frame get is an ordered effect, so its result slot (not the grant ID)
        # is passed to CVARSET. Check the producer and the consumed column.
        reads = {e.destination for b, e in effects if b.name == 'frame.s.i.get'
                 and e.args[0].value == 1 and e.args[2].value == 0}
        columns = [(b.name, e.args[0].tag, e.args[0].value in reads, e.args[1].value)
                   for b, e in effects if b.name.startswith('bulk.')]
        self.assertEqual(columns, [('bulk.column0.' + k, 5, True, 0) for k in names])

    def test_column_unknown_target_policy_denied(self):
        from tools.n01.binary_pack import _ERH
        unit, _ = self.source(b'CVARSET M_CFLAG, LOCAL, 0', _ERH['erh.M_CFLAG'])
        self.assertTrue(unit.issues)

    def test_html_columns_preserve_alignment(self):
        unit, _ = self.source(b'#DIMS DYNAMIC HTML_STR\nHTML_PRINTLC HTML_STR\nHTML_PRINTC HTML_STR')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.mode) for b, _ in effects if b.name.startswith('html-')],
                         [('html-printlc', 6), ('html-printc', 6)])

    def test_item_decrement_captures_axis(self):
        unit, _ = self.source(b'ITEM:(TFLAG:194) --')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        self.assertEqual([b.name for b, _ in effects if b.name == 'write.ITEM'], ['write.ITEM'])
        self.assertIn('TFLAG', [b.name for b in grants])
        self.assertEqual(next(e for b, e in effects if b.name == 'write.ITEM').args[0].tag, 5)

    def test_item_effectful_index_denied(self):
        unit, _ = self.source(b'ITEM:(++LOCAL:1) --')
        self.assertTrue(unit.issues)

    def test_rank_bound_query(self):
        unit = self.qol('qol_PHARMACY', 'qol_pharmacy_rank')
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(b.name, b.parameters, b.result, b.mode) for b, _ in effects if b.name.startswith('qol.')],
                         [('qol.pharma.462', (1,), 1, 4)])

    def test_save_checks_not_general_pure_services(self):
        from tools.n01.kojo_core import CoreLoweringError
        from tools.n01.terms import pure_signature
        self.assertFalse(pure_signature('CHKDATA'))
        unit, _ = self.source(b'LOCAL = CHKDATA(0)')
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(CoreLoweringError, 'pure CHKDATA'):
            self.compile_frame(unit)

    def test_management_cannot_become_load_by_argument(self):
        from tools.n01.compiler import Span
        from tools.n01.kojo_core import CoreLoweringError, _Target, _compile
        from tools.n01.terms import Parameter, Slot
        owner, = Stage6Wave2Tests.units(self, b'@USERSHOP\nCALL Real_Time_Save(1002)\nRETURN 1\n')
        op = owner.ops[0]._replace(at=Span(415, 12792, 12812))
        owner = replace(owner, ops=(op, *owner.ops[1:]))
        target = replace(owner, params=tuple(Parameter(Slot('ARG', (i,)), 0) for i in range(2)))
        with self.assertRaisesRegex(CoreLoweringError, 'shop manage contract'):
            _compile(_Target(owner, 1, 1, (), 1), {'real_time_save': _Target(target, 2, 2, (1, 1), 1)},
                     {}, title_load=True)

    def card(self):
        from tools.n01.binary_pack import _ERH
        from tools.n01.compiler import lower, PrivateRef
        from tools.n01.symbols import BUILTINS, Symbols
        field = _ERH['erh.CARD_TRIGGER_DUMMY']
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          shared={field.name: field}, builtins=BUILTINS)
        owner, target = lower(b'@DANMAKU_BATTLE(OPPONENT, ENEMY = -1)\n#DIM OPPONENT\n#DIM ENEMY\n'
                              b'CALL CARD_TRIGGER(1, CARD_TRIGGER_DUMMY, OPPONENT)\nRETURN 1\n'
                              b'@CARD_TRIGGER(TRIGGER, MOD_VALUE, EVENT_ARG)\n#DIM DYNAMIC TRIGGER\n'
                              b'#DIM REF MOD_VALUE\n#DIM DYNAMIC EVENT_ARG\nMOD_VALUE = 2\nRETURN 1\n',
                              author=False, aliases={}, symbols=symbols)
        self.assertFalse(owner.issues or target.issues, (owner.issues, target.issues))
        return owner, target, {d.name: d for d in target.private if type(d) is PrivateRef}, symbols

    def test_card_real_single_cell_anchor(self):
        from tools.n01.batch import _procedure_borrows
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.compiler import Span
        from tools.n01.kojo_core import _FrameBorrow
        owner, target, refs, symbols = self.card()
        op = owner.ops[0]
        fixed = _procedure_borrows(owner, target, op.value, refs, symbols)
        args = tuple(fixed.get(i, x) for i, x in enumerate(op.value.args))
        call = op._replace(value=op.value._replace(args=args))
        owner = replace(owner, header=Span(89, 2690, 2727), ops=(call, *owner.ops[1:]))
        framed = _frame_unit(owner, defaults=self.defaults, symbols=symbols)
        self.assertEqual(framed.ops[0].kind, 'frame.d.i.lend')
        self.assertEqual(next(op.value for op in framed.ops if op.kind == 'call').args[1], _FrameBorrow(512, 1, 0, False))
        self.assertTrue({'erh.CARD_TRIGGER_DUMMY', 'write.erh.CARD_TRIGGER_DUMMY'} <=
                        {b.name for b in read_requirements([(1, framed)])})

    def test_card_copy_not_authorized(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.symbols import PackageNames
        owner, target, _, symbols = self.card()
        package = PackageNames(labels=Counter((owner.name, target.name)))
        linked = bind({'copy': (owner, target)}, package=package, writer_symbols=symbols, engine_order=('copy',))
        self.assertEqual(linked['copy'][0].issues[0].code, 'ref-argument')


class Stage13Wave1Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source

    def test_sound_query_and_presentation_order(self):
        unit, _ = self.source(('IF EXISTSOUND("砸瓦鲁多.mp3")\nPLAYSOUND "砸瓦鲁多.mp3"\nENDIF\n'
                               'STOPSOUND\nSETSOUNDVOLUME 50\nPLAYBGM "a.ogg"\nSETBGMVOLUME 40\nSTOPBGM').encode())
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        self.assertEqual([(b.access, b.parameters, b.result, b.mode) for b in grants if b.name == 'EXISTSOUND'],
                         [('pure', (2,), 1, 1)])
        self.assertEqual([(b.name, b.mode, b.result) for b, _ in effects if b.name.startswith('audio.')],
                         [('audio.' + name, 6, 0) for name in ('playsound', 'stopsound', 'setsoundvolume',
                                                              'playbgm', 'setbgmvolume', 'stopbgm')])
        self.assertFalse(any(b.name == 'host.random' or b.access == 'write' for b in grants))

    def test_sound_live_name_is_a_read(self):
        unit, _ = self.source(b'IF EXISTSOUND(LOCALS)\nPLAYBGM @"%LOCALS%"\nENDIF')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([e.args[0].type for b, e in effects if b.name == 'audio.playbgm'], [2])

    def test_sound_escape_denied_before_probe(self):
        unit, _ = self.source(b'LOCAL = EXISTSOUND("../clip.mp3")')
        self.assertTrue(unit.issues)

    def test_sound_device_denied(self):
        unit, _ = self.source(b'PLAYSOUND "NUL.wav"')
        self.assertTrue(unit.issues)

    def test_presentation_cannot_draw(self):
        unit, _ = self.source(b'SETBGMVOLUME RAND:10')
        self.assertTrue(unit.issues)

    def test_function_both_shapes_no_execution(self):
        unit, _ = self.source(b'LOCAL = EXISTFUNCTION("ABS")\nIF EXISTFUNCTION("CARD_GRANT_DANMAKU_WIN", 1) == 0\nLOCAL ++\nENDIF')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, _ = self.compile_frame(unit)
        self.assertEqual([(b.name, b.parameters, b.mode, b.result) for b in grants if b.name.startswith('EXISTFUNCTION')],
                         [('EXISTFUNCTION', (2,), 1, 1), ('EXISTFUNCTION.si', (2, 1), 1, 1)])
        self.assertFalse(any(n.tag == 7 for n in program.nodes) or any(b.mode == 5 for b in grants))

    def test_function_unknown_flag_rejected(self):
        unit, _ = self.source(b'LOCAL = EXISTFUNCTION("ABS", 2)')
        self.assertTrue(unit.issues)

    def test_pose_retry_keeps_bounded_live_selector(self):
        from tools.n01.symbols import Shared
        from tools.n01.terms import Builtin, Literal, Slot
        table = Shared('POSE_TO_COMNO', 'int', 3, False, 1, 32, const_values=(0, 60, 61))
        unit, _ = self.source(b'$LOOP_360\nTRYCALLFORM M_KOJO%LOCALS%_MESSAGE_COM_K{NO:TARGET}_{POSE_TO_COMNO:(TEQUIP:TARGET:1)}\n'
                              b'IF LOCAL\nGOTO LOOP_360\nENDIF', table)
        self.assertFalse(unit.issues, unit.issues)
        form, = [op.value for op in unit.ops if op.kind == 'try-form']
        self.assertEqual(form.fragments[-1], Builtin('SPLIT_ITEM', (Literal('0/60/61'), Literal('/'),
                                                                  Slot('TEQUIP', ('TARGET', 1)), 3)))

    def test_shop_save_native_pin_only(self):
        from tools.n01.binary_pack import native_policy, _legacy_op
        from tools.n01.compiler import Span
        grants, sites = native_policy({'shop.save'})
        self.assertEqual([(b.name, b.mode, b.parameters, b.result) for b in grants], [('shop.save', 5, (), 0)])
        self.assertEqual(_legacy_op('shop.save'), 16)
        self.assertEqual(sites[0].route[-1], 'USERSHOP:412')
        self.assertEqual(sites[0].items, ((Span(412, 12736, 12761), 'shop.save', (0, None)),))

    def test_no_direct_save_capability(self):
        from tools.n01.binary_pack import native_policy
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy({'SAVEDATA'})

    def shop(self, number, pinned):
        from tools.n01.compiler import Span
        from tools.n01.kojo_core import _Target, _compile
        from tools.n01.terms import Parameter, Slot
        owner, = Stage6Wave2Tests.units(self, f'@USERSHOP\nCALL Real_Time_Save({number})\nRETURN 1\n'.encode())
        op = owner.ops[0]._replace(at=Span(412, 12735, 12761))
        owner = replace(owner, ops=(op, *owner.ops[1:]))
        target = replace(owner, params=tuple(Parameter(Slot('ARG', (i,)), 0) for i in range(2)))
        return _compile(_Target(owner, 1, 1, (), 1), {'real_time_save': _Target(target, 2, 2, (1, 1), 1)},
                        {}, title_load=True, phase_sites={op.at: 'shop.save'} if pinned else None)

    def test_shop_save_only_waits(self):
        program = self.shop(1001, True)
        self.assertEqual(program.nodes[0].value.wait_id, 0xfffffffd)
        self.assertFalse(any(n.tag in (5, 7) for n in program.nodes))

    def test_shop_save_needs_exact_site(self):
        from tools.n01.kojo_core import CoreLoweringError
        with self.assertRaisesRegex(CoreLoweringError, 'shop manage contract'):
            self.shop(1001, False)

    def test_shop_save_cannot_load(self):
        from tools.n01.kojo_core import CoreLoweringError
        with self.assertRaisesRegex(CoreLoweringError, 'shop save contract'):
            self.shop(1002, True)


class Stage13Wave2Tests(unittest.TestCase):
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    source = Stage9Wave1Tests.source

    def units(self, text, **kwargs):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), system_no_target=False,
                          builtins=BUILTINS | GAME_QUERIES, **kwargs)
        return lower(text.encode(), author=False, aliases={}, symbols=symbols)

    def test_selector_captures_before_one_write(self):
        unit, = self.units('@ReadFlag\nSELECTCASE CFLAG:1097++\nCASE 0\nRETURN 1\nENDSELECT\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        writes = [e for b, e in effects if b.name == 'write.CFLAG']
        self.assertEqual(len(writes), 1)
        write, = writes
        rows = [n.value for n in program.nodes if n.tag == 5]
        before, = [e for e in rows if e.args and e.args[0].tag == 4 and grants[e.args[0].value-1].name == 'CFLAG']
        self.assertEqual(before.args[0].args, write.args[:2])
        self.assertLess(rows.index(before), rows.index(write))
        selector = rows[rows.index(write)+1].args[0]
        self.assertEqual((selector.tag, selector.value, selector.args[0], selector.args[1].value), (6, 2, write.args[2], 1))

    def test_postfix_not_a_general_expression(self):
        unit, = self.units('@ReadFlag\nRETURN CFLAG:1097++\n')
        self.assertTrue(unit.issues)

    def test_talent_or_keeps_one_method(self):
        from tools.n01.terms import Slot, calls
        unit, = self.units('@Apply(ARG)\nTALENT:ARG:2 |= (COM_TAGS_CHECK(SELECTCOM, 3) ? 2 # 1)\nRETURN 0\n',
                           methods=frozenset({'com_tags_check'}))
        self.assertFalse(unit.issues, unit.issues)
        op = unit.ops[0]
        self.assertEqual((op.kind, op.value.dest, op.value.operator), ('character-update', Slot('TALENT', ('ARG', 2)), '|='))
        self.assertEqual([c.name for c in calls(op.value.value)], ['com_tags_check'])

    def test_live_target_or_not_frozen_across_method(self):
        unit, = self.units('@Apply\nTALENT:TARGET:2 |= CHECK_TAG()\nRETURN 0\n', methods=frozenset({'check_tag'}))
        self.assertIn('update-index', {i.code for i in unit.issues})

    def test_text_method_and_integer_vector_keep_distinct_scopes(self):
        from tools.n01.terms import Literal, Slot
        from tools.n01.symbols import Shared
        field = Shared('POSE_LABEL', 'int', 5, False, 0, 1)
        names = frozenset({'pose_label'})
        method, reader = self.units('@POSE_LABEL(ARG)\n#FUNCTIONS\nSELECTCASE ARG\nCASE 1\nRETURNF "one"\n'
                                    'ENDSELECT\nRETURNF "other"\n@ReadPose\nRETURN POSE_LABEL:2\n',
                                    shared={field.name: field}, reserved={field.name}, methods=names, text_methods=names)
        self.assertFalse(method.issues or reader.issues, (method.issues, reader.issues))
        self.assertEqual([o.value for o in method.ops if o.kind == 'return-text-method'], [Literal('one'), Literal('other')])
        self.assertEqual(reader.ops[0].value, Slot('POSE_LABEL', (2,)))

    def test_aftertrain_requires_phase_proof(self):
        from tools.n01.binary_pack import read_requirements
        from tools.n01.kojo_core import CoreLoweringError, _bindings, _compile, _Target
        unit, = self.units('@COM403\nBEGIN AFTERTRAIN\nRETURN 1\n')
        self.assertFalse(unit.issues, unit.issues)
        op = unit.ops[0]
        self.assertEqual((op.kind, op.value), ('begin', 'AFTERTRAIN'))
        target = _Target(unit, 1, 1, (), 1)
        grants = _bindings(read_requirements([(1, unit)]))
        with self.assertRaisesRegex(CoreLoweringError, 'unbound system phase'):
            _compile(target, {}, grants)
        program = _compile(target, {}, grants, phase_sites={op.at: 'AFTERTRAIN'})
        self.assertEqual(program.nodes[0].value.wait_id, 0xfffffffe)

    def test_aftertrain_not_an_arbitrary_command_right(self):
        unit, = self.units('@COM404\nBEGIN AFTERTRAIN\nRETURN 1\n')
        self.assertIn('begin-owner', {i.code for i in unit.issues})

    def test_csv_template_number_not_actor_slot(self):
        from tools.n01.terms import Builtin, Slot
        unit, = self.units('@ReadTemplate(ARG)\nRETURN CSVTALENT(NO:ARG, 2)\n')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value, Builtin('CSVTALENT', (Slot('NO', ('ARG',)), 2)))

    def test_erd_keeps_only_live_index(self):
        from tools.n01.symbols import Shared
        from tools.n01.terms import Builtin, Slot
        field = Shared('M_TALENT', 'int', 22, True, 0, 19, chara=True)
        unit, = self.units('@ReadName\nPRINTFORM %ERDNAME(M_TALENT,LOCAL), 10, LEFT%\nRETURN 0\n',
                           shared={field.name: field})
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.fragments[0].value, Builtin('W52_ERD_TALENT', (Slot('LOCAL', (0,)),)))

    def test_erd_rejects_computed_head(self):
        unit, _ = self.source(b'PRINTFORM %ERDNAME(LOCAL + 1,LOCAL), 10, LEFT%')
        self.assertTrue(unit.issues)

    def test_character_queries_preserve_bank_range_and_column(self):
        from hashlib import sha256
        from tools.n01.binary_pack import _frame_unit, encode_programs
        from tools.n01.binary_verify import verify_package
        from tools.n01.terms import Builtin, Slot, query_signature

        cases = [
            ('SUMCARRAY(CFLAG:TARGET:3, 1, CHARANUM)', 'SUMCARRAY.CFLAG.2',
             (1, Slot('CHARANUM', ()), Slot('TARGET', (0,)), 3)),
            ('SUMCARRAY(TALENT:0:1)', 'SUMCARRAY.TALENT.0', (0, 1)),
            ('SUMCARRAY(CFLAG:0:3,,CHARANUM)', 'SUMCARRAY.CFLAG.2', (0, Slot('CHARANUM', ()), 0, 3)),
            ('SUMCARRAY(CFLAG:0:3,,)', 'SUMCARRAY.CFLAG.1', (0, 0, 3)),
            ('MAXCARRAY(ABL:0:3,,2,)', 'MAXCARRAY.ABL.2', (0, 2, 0, 3)),
            ('CMATCH(EXP:0:1,3,,CHARANUM)', 'CMATCH.EXP.2', (0, Slot('CHARANUM', ()), 0, 1, 3)),
            ('MATCH(FLAG,3,,9)', 'MATCH.FLAG.2', (0, 9, 0, 3)),
            ('FINDCHARA(CFLAG:0:1,3,,5)', 'FINDCHARA.CFLAG.2', (0, 5, 0, 1, 3)),
            ('FINDELEMENT(CFLAG:0:1,3,,8)', 'FINDELEMENT.CFLAG.2', (0, 8, 0, 1, 3)),
            ('INRANGECARRAY(TALENT:0:1,1,2,,CHARANUM)', 'INRANGECARRAY.TALENT.2',
             (0, Slot('CHARANUM', ()), 0, 1, 1, 2)),
            ('INRANGEARRAY(NOWEX:0:0,1,50,,4)', 'INRANGEARRAY.NOWEX.2', (0, 4, 0, 0, 1, 50)),
            ('MAXCARRAY(ABL:TARGET:3, 2)', 'MAXCARRAY.ABL.1', (2, Slot('TARGET', (0,)), 3)),
            ('INRANGECARRAY(TALENT:1,1,CHARANUM,1,CHARANUM)', 'INRANGECARRAY.TALENT.2',
             (1, Slot('CHARANUM', ()), Slot('TARGET', (0,)), 1, 1, Slot('CHARANUM', ()))),
            ('INRANGEARRAY(NOWEX,1,50,0,4)', 'INRANGEARRAY.NOWEX.2',
             (0, 4, Slot('TARGET', (0,)), 0, 1, 50)),
        ]
        for expr, suffix, args in cases:
            with self.subTest(expr=expr):
                raw = f'@SYSTEM_TITLE\nRETURN {expr}\n'
                unit, = self.units(raw)
                self.assertFalse(unit.issues)
                wire = 'query.' + suffix
                self.assertEqual(_frame_unit(unit, defaults=self.defaults).ops[0].value, Builtin(wire, args))
                program, grants, effects = self.compile_frame(unit)
                self.assertFalse(effects)
                query, = [b for b in grants if b.name.startswith('query.')]
                self.assertEqual((query.name, query.mode, query.permission, query.parameters),
                                 (wire, 1, 4, (1,) * len(args)))
                spans = {o.at: [('test.erb', sha256(raw.encode()).hexdigest(), o.at)] for o in unit.ops}
                verify_package(encode_programs([program], {1: spans}, grants=grants), native=True, tables=())
        for suffix in ('SUMCARRAY.FLAG.0', 'MAXCARRAY.CSTR.0', 'SUMCARRAY.Custom.1',
                       'INRANGECARRAY.TALENT.3', 'SQL_P_EXECUTE_SCALAR_STRING.CFLAG.0'):
            self.assertIsNone(query_signature('query.' + suffix))

    def test_shared_character_sum_uses_same_checked_column_as_reset(self):
        from tools.n01.binary_pack import _ERH, _frame_unit
        from tools.n01.symbols import Symbols
        from tools.n01.terms import Builtin, Slot, query_signature

        bank = 'erh.初期貞操'
        wire = 'query.SUMCARRAY.初期貞操.0'
        field = _ERH[bank]
        body = '@SYSTEM_TITLE\nLOCAL = SUMCARRAY(初期貞操)\nCVARSET 初期貞操\nRETURN 0\n'
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), system_no_target=False,
                          reserved={field.name}, shared={field.name: field})
        unit, = self.units(body, shared=symbols.shared, reserved=symbols.reserved)
        self.assertFalse(unit.issues, unit.issues)

        def checked(name):
            return name == bank and symbols.shared_decl(name[4:]) == field

        framed = _frame_unit(unit, defaults=self.defaults, symbols=symbols, checked_erh=checked)
        self.assertEqual(framed.ops[0].value.value, Builtin(wire, (Slot('TARGET', (0,)), 0)))
        _, grants, effects = self.compile_frame(unit, symbols=symbols, checked_erh=checked)
        self.assertEqual([(b.mode, b.permission, b.parameters) for b in grants if b.name == wire],
                         [(1, 4, (1, 1))])
        self.assertEqual([b.name for b, _ in effects if b.name.startswith('bulk.')], ['bulk.column0.初期貞操'])
        for name in ('query.SUMCARRAY.初期貞操.1', 'query.MAXCARRAY.初期貞操.0', 'query.SUMCARRAY.M_CFLAG.0'):
            self.assertIsNone(query_signature(name))
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            self.compile_frame(unit, symbols=symbols)
        op = unit.ops[0]
        expr = Builtin('SUMCARRAY', (Slot(field.name, ('TARGET', 1)),))
        wrong = op._replace(value=op.value._replace(value=expr))
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            self.compile_frame(replace(unit, ops=(wrong, *unit.ops[1:])), symbols=symbols, checked_erh=checked)
        for change in (dict(shared={field.name: replace(field, line=field.line+1)}), dict(macro_names={field.name}),
                       dict(private={field.name: 1}), dict(author_source=True)):
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
                changed = replace(symbols, **change)
                self.compile_frame(unit, symbols=changed,
                                   checked_erh=lambda name: changed.shared_decl(name[4:]) == _ERH[name])

    def test_character_queries_check_literal_column_against_synchronized_csv_size(self):
        from tools.n01.symbols import BUILTINS, Symbols
        from tools.n01.terms import Invalid, Slot, expression
        for sheet, size in ((None, 1000), (b'CFLAG,1750\nCFLAGNAME,1600\n', 1750),
                            (b'CFLAG,100\nCFLAGNAME,360\n', 360)):
            symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
            if sheet:
                symbols.table('CSV/VariableSize.csv', sheet)
            for query in ('SUMCARRAY(CFLAG:TARGET:{},,CHARANUM)', 'MAXCARRAY(CFLAG:TARGET:{})',
                          'CMATCH(CFLAG:TARGET:{},1)', 'INRANGECARRAY(CFLAG:TARGET:{},0,4)'):
                with self.subTest(sheet=sheet, query=query):
                    self.assertEqual(expression(query.format(size - 1), symbols).args[0],
                                     Slot('CFLAG', ('TARGET', size - 1)))
                    with self.assertRaises(Invalid):
                        expression(query.format(size), symbols)
            self.assertEqual(expression('INRANGECARRAY(CFLAG:TARGET:LOCAL,0,4)', symbols).args[0],
                             Slot('CFLAG', ('TARGET', 'LOCAL')))

    def test_range_defaults_do_not_supply_needles_thresholds_or_other_banks(self):
        from tools.n01.symbols import BUILTINS, Symbols
        from tools.n01.terms import Invalid, Method, Unsupported, expression
        for expr in ('INRANGECARRAY(TALENT:0:1,,1,2,3)', 'INRANGEARRAY(NOWEX:0:0,1,,3)',
                     'CMATCH(ABL:1:2,,3)', 'FINDCHARA(CFLAG:0:1,,3,5)', 'SUMCARRAY(FLAG,,9)',
                     'SUMCARRAY(CFLAG:0:0,,ARGS)'):
            with self.subTest(expr=expr):
                unit, = self.units(f'@SYSTEM_TITLE\nRETURN {expr}\n')
                self.assertTrue(unit.issues)
        opts = dict(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
        call = 'SUMCARRAY(CFLAG:0:0,,CHARANUM)'
        for shadow in ({'macro_names': {'CFLAG'}}, {'author_source': True}, {'private': {'CFLAG': 1}}):
            with self.assertRaises((Invalid, Unsupported)):
                expression(call, Symbols(**(opts | shadow)))
        method = expression(call, Symbols(**opts, methods={'sumcarray'}))
        self.assertIsInstance(method, Method)
        self.assertIsNone(method.args[1])

    def test_timed_modes_and_settings_survive_v1(self):
        from dataclasses import replace
        from hashlib import sha256
        from tools.n01.binary_pack import encode_programs
        from tools.n01.binary_verify import verify_package

        raw = ('@SYSTEM_TITLE\nTINPUT 850, -7, 0\nTINPUTS 400, "TRY", 1, "expired"\n'
               'TWAIT 500, 1\nTONEINPUTS 700, "AbC", 0\nTWAIT 500, 0\nRETURN 0\n')
        unit, = self.units(raw)
        self.assertFalse(unit.issues)
        program, grants, effects = self.compile_frame(unit)
        timed = [n.value for n in program.nodes if n.tag == 4]
        self.assertEqual([(w.kind, w.timing, w.default_value.type) for w in timed],
                         [(3, 1, 1), (4, 1, 2), (1, 1, 0), (4, 1, 2), (1, 1, 0)])
        self.assertTrue(all(w.accepted == w.expired for w in timed))
        self.assertEqual([(b.name, tuple(a.value for a in e.args)) for b, e in effects],
                         [('host.wait_display', (0,)), ('host.wait_options', (1, 'expired')),
                          ('host.wait_expiry_only', ()), ('host.wait_display', (0,)), ('host.wait_one_text', ())])
        self.assertEqual([n.value.destination for n in program.nodes[:2]], [1, 2])
        self.assertEqual((timed[0].deadline.value, timed[0].default_value.value), (1, 2))
        spans = {op.at: [('test.erb', sha256(raw.encode()).hexdigest(), op.at)] for op in unit.ops}

        def check(p):
            verify_package(encode_programs([p], {1: spans}, grants=grants), native=True, tables=())

        check(program)
        # Both markers have the same signature. Swapping them must still fail.
        expiry, single = effects[2][0].id, effects[4][0].id
        swapped = {expiry: single, single: expiry}
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            check(replace(program, nodes=tuple(
                replace(n, value=n.value._replace(capability=swapped[n.value.capability]))
                if n.tag == 5 and n.value.capability in swapped else n for n in program.nodes)))

    def test_mouse_timed_text_rejoins_after_ordinary_input(self):
        unit, _ = self.source(b'IF FLAG:1\nTINPUTSNF 2000, "UPDATE", 0, "", 1\nELSE\nINPUTS "UPDATE", 1\nENDIF\n'
                              b'IF MOUSEB() != ""\nRETURN 1\nENDIF')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, effects = self.compile_frame(unit)
        timed, normal = [n.value for n in program.nodes if n.tag == 4]
        self.assertEqual((timed.timing, normal.timing, timed.kind, normal.kind), (1, 0, 4, 4))
        self.assertEqual(timed.accepted, timed.expired)
        self.assertEqual(timed.accepted, normal.accepted)
        self.assertEqual(normal.default_value.value, '"UPDATE", 1')
        self.assertEqual([(b.parameters, b.result, b.mode) for b in grants if b.name == 'MOUSEB'], [((), 2, 1)])
        self.assertEqual([(b.name, tuple(a.value for a in e.args)) for b, e in effects if b.name.startswith('host.wait_')],
                         [('host.wait_mouse_options', (0, '', 1)), ('host.wait_no_focus', ())])

    def test_can_skip_is_not_silently_dropped(self):
        unit, _ = self.source(b'TINPUTSNF 2000, "UPDATE", 0, "", 1, 1')
        self.assertTrue(unit.issues)


class Stage13Wave3Tests(unittest.TestCase):
    units = Stage13Wave2Tests.units

    def test_format_hole_uses_both_declared_defaults(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.symbols import PackageNames, Symbols
        from tools.n01.terms import Expr, Literal, TextMethod, calls

        names = frozenset({'randlips_cn'})
        units = self.units('@SayLine\nPRINTFORML 「%RANDLIPS_CN(,)%…!」\nRETURN 0\n'
                           '@RANDLIPS_CN(ARG = -1, ARGS)\n#FUNCTIONS\nRETURNF ARGS\n',
                           methods=names, text_methods=names)
        self.assertFalse([u.issues for u in units if u.issues])
        method, = calls(units[0].ops[0].value)
        self.assertEqual(method, TextMethod('randlips_cn', (None,)))
        package = PackageNames(labels=Counter(u.name for u in units), strings=set(names))
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(),
                          methods=names, text_methods=names)
        linked = bind({'game': units}, package=package, writer_symbols=symbols, engine_order=('game',))['game']
        self.assertFalse(linked[0].issues, linked[0].issues)
        self.assertEqual(list(calls(linked[0].ops[0].value)),
                         [TextMethod('randlips_cn', (Expr('-', (1,)), Literal('')))])

    def test_nested_trailing_hole_keeps_earlier_argument(self):
        from tools.n01.terms import Method, Slot
        unit, = self.units('@QueryRow\nRETURN 2 + RowNo(ARG,,)\n', methods=frozenset({'rowno'}))
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.args[1], Method('rowno', (Slot('ARG', (0,)), None)))

    def test_release_debug_clear_does_not_reach_runtime(self):
        unit, = self.units('@DisplayLine\n;#;CLEARLINE 1 ;注释行\n;!;CLEARLINE 2\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual([(op.at.line, op.kind, op.value) for op in unit.ops],
                         [(3, 'clear-lines', 2), (4, 'return', 0)])

    def test_projection_is_still_a_method_in_compound_axis(self):
        from tools.n01.symbols import Shared
        from tools.n01.terms import Index, Method, Slot, Store
        bank = Shared('GMF_MAP_SWEEP_VALUE', 'int', 20, True, 0, 1)
        unit, = self.units('@SweepRoom\n#DIM SWEEPID\n#DIM SWEEP_YOGORE\n'
                           'GMF_MAP_SWEEP_VALUE:(GET_MAPID(SWEEPID)) += SWEEP_YOGORE\nRETURN 0\n',
                           shared={bank.name: bank}, reserved={bank.name}, methods=frozenset({'get_mapid'}))
        self.assertFalse(unit.issues, unit.issues)
        axis = Index(Method('get_mapid', (Slot('SWEEPID', (0,)),)))
        self.assertEqual(unit.ops[0].value, Store(Slot(bank.name, (axis,)), Slot('SWEEP_YOGORE', (0,)), '+='))

    def test_live_csv_column_and_distinct_map_operands(self):
        from tools.n01.terms import Builtin, GetNum, Index, Literal, Slot, stable_index
        column = 'TOINT(MAP_GET("TALENT_RACE_MAP", TOSTR(LOCAL:1)))'
        unit, = self.units('@RefreshRow\n#DIM C_ID\nLOCAL = CSVTALENT(NO:C_ID, GETNUM(TALENT, "性別"))\n'
                           f'TALENT:C_ID:({column}) = CSVTALENT(NO:C_ID, {column})\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        actor = Index(Slot('C_ID', (0,)))
        self.assertEqual(unit.ops[0].value.value, Builtin('CSVTALENT', (Slot('NO', (actor,)),
                                                                    GetNum('TALENT', Literal('性別')))))
        write = unit.ops[1].value
        lookup = write.dest.indices[1].value
        self.assertEqual(lookup.args[0].name, 'map.MAP_GET.ss')
        self.assertFalse(stable_index(lookup))
        self.assertEqual(write.value.args[1], lookup)
        self.assertIsNot(write.value.args[1], lookup)

    def test_map_lookup_not_a_repeatable_update(self):
        unit, = self.units('@ChangeRow\nTALENT:ARG:(TOINT(MAP_GET("K", "V"))) += 1\nRETURN 0\n')
        self.assertIn('unstable-index', {i.code for i in unit.issues})

    def test_character_column_uses_header_constant(self):
        from tools.n01.symbols import Definition
        from tools.n01.terms import GetNum, Literal, Slot
        unit, = self.units('@ResetRows\nCVARSET TALENT, GETNUM(TALENT, "TYPE"), MODE_VALUE\nRETURN 0\n',
                           constants={'MODE_VALUE': Definition('rules.ERH', 1, 3)})
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0][:2], ('character-column', (Slot('TALENT', ('TARGET', 0)),
                                                              GetNum('TALENT', Literal('TYPE')), 3)))

    def test_variable_not_a_character_column_constant(self):
        unit, = self.units('@ResetRows\n#DIM MODE_VALUE\nCVARSET TALENT, GETNUM(TALENT, "TYPE"), MODE_VALUE\nRETURN 0\n')
        self.assertIn('character-column', {i.code for i in unit.issues})

    def test_dynamic_fill_head_and_implicit_character_text_row(self):
        from tools.n01.compiler import RowFill
        from tools.n01.symbols import Shared
        from tools.n01.terms import Index, Literal, SharedTextSlot, Slot
        bank = Shared('CUSTOM_JOB_DESC', 'str', 5, False, 0, 1, chara=True)
        unit, = self.units('@ResetFields\n#DIM DYNAMIC SEMEN_POISON_PLUS, 20\nVARSET SEMEN_POISON_PLUS:LOCAL\n'
                           'VARSET CUSTOM_JOB_DESC\nRETURN 0\n', shared={bank.name: bank}, reserved={bank.name})
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual([o.value for o in unit.ops if o.kind == 'fill-row'], [
            RowFill(Slot('SEMEN_POISON_PLUS', (Index(Slot('LOCAL', (0,))),)), 0, None, None),
            RowFill(SharedTextSlot(bank.name, (Index(Slot('TARGET', (0,))), 0)), Literal(''), None, None)])


class Stage14Wave1Tests(unittest.TestCase):
    def units(self, text, *, source_path='ERB/test.ERB', **kwargs):
        from tools.n01.compiler import lower
        from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), system_no_target=False,
                          builtins=BUILTINS | GAME_QUERIES, **kwargs)
        return lower(text.encode(), author=False, aliases={}, symbols=symbols, source_path=source_path)

    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_setcolor_draw_only_on_selected_arm(self):
        unit, = self.units('@Paint\nSETCOLOR LOCAL == 2 ? RAND:10 # 7\nRETURN 0\n', compati_rand=False)
        self.assertFalse(unit.issues, unit.issues)
        program, _, effects = self.compile_frame(unit)
        branch, = [n.value for n in program.nodes if n.tag == 2]
        draw, = [e for b, e in effects if b.name == 'host.random']
        self.assertEqual(program.node(branch.arms[0][1].node).value, draw)
        self.assertEqual(program.node(branch.otherwise.node).value.args[0].value, 7)
        self.assertEqual([b.mode for b, _ in effects if b.name == 'foreground'], [6])

    def test_ifrand_long_bound_call_keeps_repeated_deletions(self):
        from tools.n01.terms import Method
        parts = ['0TO13', 'D0', 'D4', 'D5', 'D5', 'D6', 'D7', 'D8', 'D9', 'D10', 'D11']
        actuals = ', '.join(f'"{part}", (LOCAL:{i} == 1 && LOCAL:12 != 0)' for i, part in enumerate(parts))
        unit, = self.units(f'@SelectLine\nSELECTCASE IFRAND({actuals})\nCASE 1\nRETURN 1\nENDSELECT\nRETURN 0\n',
                           methods=frozenset({'ifrand'}), compati_rand=False)
        self.assertFalse(unit.issues, unit.issues)
        call = unit.ops[0].value
        self.assertIsInstance(call, Method)  # spelling alone is not a verified binding
        self.assertEqual([a.text for a in call.args[::2]], parts)
        self.assertEqual(len(call.args), 22)

    def test_ifrand_template_and_effect_order(self):
        from tools.n01.kojo_expressions import ordered_ifrand
        from tools.n01.terms import Literal, Method, Slot
        a, b = Slot('LOCAL', (1,)), Slot('LOCAL', (2,))
        expr = ordered_ifrand(Method('ifrand', (Literal('3TO1, 2'), a, Literal('D2'), b, Literal('D2'), 1)))
        self.assertEqual(expr.args, (Literal('3TO1, 2|D2|D2'), a, b, 1))
        unit, = self.units('@PickLine\nRETURN 1\n')
        unit = replace(unit, ops=(unit.ops[0]._replace(value=expr), *unit.ops[1:]))
        _, _, effects = self.compile_frame(unit)
        self.assertEqual([(g.name, g.mode, g.parameters, g.result) for g, _ in effects if g.name.startswith('host.ifrand.')],
                         [('host.ifrand.3', 4, (2, 1, 1, 1), 1)])

    def test_ifrand_rejects_unrepresentable_literal(self):
        from tools.n01.kojo_expressions import ordered_ifrand
        from tools.n01.terms import Literal, Method
        call = Method('ifrand', (Literal('1|D2'), 1))
        self.assertIs(ordered_ifrand(call), call)

    def test_varsize_first_axis_excludes_character_owner(self):
        from tools.n01.symbols import Shared
        fields = [Shared('DLC_Toggle', 'int', 200, True, 0, 60, second=10),
                  Shared('UPDATE_CHARA_NEW_DIALOGUE_RESET', 'int', 300, False, 1, 14),
                  Shared('CHILDNAME', 'str', 101, True, 2, 587, chara=True)]
        declarations = {field.name: field for field in fields}
        body = ''.join(f'LOCAL:{i} = VARSIZE("{field.name}")\n' for i, field in enumerate(fields))
        unit, = self.units('@Lengths\n' + body + 'RETURN 0\n', shared=declarations, reserved=set(declarations))
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual([op.value.value for op in unit.ops[:3]], [200, 300, 101])

    def test_system_source_excludes_personal_and_relative_aliases(self):
        from tools.n01.binary_pack import system_source
        self.assertTrue(system_source('ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_RUNTIME.ERB'))
        self.assertFalse(system_source('ERB/口上・メッセージ関連/個人口上/sample.ERB'))
        self.assertFalse(system_source('ERB/../sample.ERB'))

    def test_save_requests_need_approved_block(self):
        from tools.n01.binary_pack import read_requirements
        unit, = self.units('@SlotInfo\nLOCAL = CHKDATA(3)\nCHKDATA 3\nSAVEDATA 3, "note"\nSAVEGLOBAL\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        self.assertFalse(any(g.name.startswith('system.') for g in read_requirements([(1, unit)])))
        grants = read_requirements([(1, unit)], system_requests={1: set()})
        self.assertEqual([(g.name, g.parameters, g.result) for g in grants if g.name.startswith('system.')], [
            ('system.check-save', (1,), 0), ('system.chkdata', (1,), 1),
            ('system.save-global', (), 0), ('system.save-live', (1, 2), 0)])

    def test_character_tail_and_void_operands(self):
        from tools.n01.binary_pack import system_port
        from tools.n01.terms import Slot
        unit, = self.units('@ResetSlot\nADDCHARA LOCAL\nCOPYCHARA LOCAL:1, LOCAL:2\nDELCHARA LOCAL:1\nADDVOIDCHARA\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual([system_port(o) for o in unit.ops[:4]], ['system.add-character', 'system.copy-character',
                                                               'system.delete-character', 'system.add-void-character'])
        self.assertEqual(unit.ops[1].value, (Slot('LOCAL', (1,)), Slot('LOCAL', (2,))))
        self.assertIsNone(unit.ops[3].value)

    def test_personal_source_cannot_create_character(self):
        unit, = self.units('@AddEntity\nADDVOIDCHARA\nRETURN 0\n', source_path='ERB/個人口上/test.ERB')
        self.assertIn('system-character', {issue.code for issue in unit.issues})

    def test_author_does_not_inherit_system_requests(self):
        from tools.n01.binary_pack import read_requirements
        unit, = self.units('@InspectSlot\nCHKDATA 1\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        requests = {1: set()}
        grants = read_requirements([(1, replace(unit, author=True))], system_requests=requests)
        self.assertFalse(requests[1])
        self.assertFalse(any(g.name.startswith('system.') for g in grants))

    def test_dispatch_rejects_privileged_target_even_on_try(self):
        from tools.n01.binary_pack import dispatch_name
        self.assertTrue(dispatch_name('CA_RECONCILE'))
        self.assertFalse(dispatch_name('Real_Time_Save'))
        self.assertFalse(dispatch_name('SYSTEM_TITLE'))

    def test_dispatch_and_arrivals_use_distinct_modes(self):
        from tools.n01.binary_pack import native_policy
        grants, sites = native_policy({'system.save-mark', 'dispatch.try', 'dispatch.call', 'system.character-no', 'host.ifrand.1'})
        self.assertFalse(sites)
        self.assertEqual([(g.name, g.mode, g.permission, g.scope) for g in grants], [
            ('dispatch.call', 5, 4, 1), ('dispatch.try', 5, 4, 1), ('host.ifrand.1', 4, 4, 1),
            ('system.character-no', 4, 4, 1), ('system.save-mark', 4, 4, 1)])

    def test_no_raw_character_identity_write(self):
        from tools.n01.binary_pack import native_policy
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy({'write.NO'})

    def test_unlinked_title_cannot_self_grant(self):
        from tools.n01.binary_pack import encode_programs, native_policy
        from tools.n01.kojo_core import lower_unit
        title, = self.units('@SYSTEM_TITLE\nRETURN 0\n')
        grants, _ = native_policy({'system.chkdata'})
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            encode_programs([lower_unit(title)], {}, grants=grants)

    def test_macro_switches_straddle_input_and_need_the_linked_original(self):
        from hashlib import sha256
        from tools.n01.batch import Source
        from tools.n01.binary_pack import PUBLIC, full_layout, read_requirements
        from tools.n01.builtin_rules import MACRO_SOURCE
        from tools.n01.kojo_candidate import FullInventory
        from tools.n01.kojo_core import lower_unit
        from tools.n01.symbols import Symbols

        path, _ = MACRO_SOURCE
        text = ('\n' * 781 + '@MACRO_PRESET_SET\n' + '\n' * 40 +
                'DISABLE_INPUT_MACRO\nINPUTS\nENABLE_INPUT_MACRO\nRETURN 1\n')
        unit, = self.units(text, source_path=path)
        self.assertFalse(unit.issues)
        self.assertFalse(read_requirements([(1, unit)]))
        grants = read_requirements([(1, unit)], system_requests={1: set()})
        program = lower_unit(unit, bindings=grants)
        self.assertEqual([n.tag for n in program.nodes], [5, 4, 5, 6])
        self.assertEqual([(grants[n.value.capability-1].name, n.value.args) for n in program.nodes if n.tag == 5],
                         [('system.disable-input-macro', ()), ('system.enable-input-macro', ())])
        for changed in (text.replace('DISABLE_INPUT_MACRO', 'DISABLE_INPUT_MACRO 1'),
                        text.replace('@MACRO_PRESET_SET', '@Other'), '\n' + text):
            self.assertTrue(self.units(changed, source_path=path)[0].issues)
        self.assertTrue(self.units(text, source_path='ERB/個人口上/Copy.ERB')[0].issues)
        # A copied excerpt has the correct path and lines but a different digest.
        src = Source(path, sha256(text.encode()).hexdigest(), 'utf-8')
        loc = path, unit.header.line
        inventory = FullInventory((src,), [(src, unit, None)], [], {}, {}, {}, {}, {}, True,
                                  symbols=Symbols(native=True, game=True, engine_ordered=True, macro_names=set()),
                                  scopes={loc: ('public', PUBLIC)}, public_actor_nos={loc: PUBLIC})
        _, stats, _ = full_layout(inventory, {'op': {}})
        self.assertEqual(stats['unitFailures'], {'CAPABILITY_DENIED: input macro source': 1})

    def _dispatch_layout(self, leaf):
        from hashlib import sha256
        from tools.n01.batch import Source
        from tools.n01.binary_pack import PUBLIC, full_layout
        from tools.n01.kojo_candidate import FullInventory
        from tools.n01.symbols import Symbols

        rows, scopes, actors = [], {}, {}
        for path, text in (
                ('ERB/Title.ERB', '@SYSTEM_TITLE\nRETURN\n'),
                ('ERB/Relay.ERB', '@Relay\nTRYCCALL OptionalHook\nCATCH\nPRINTFORML missing\nENDCATCH\nCALL CheckLeaf\nRETURN\n'),
                ('ERB/Leaf.ERB', '@CheckLeaf\n' + leaf + 'RETURN\n'),
                ('ERB/個人口上/Book.ERB', '@BookCaller\nCALL Relay\nRETURN\n')):
            src = Source(path, sha256(text.encode()).hexdigest(), 'utf-8')
            unit, = self.units(text, source_path=path)
            self.assertFalse(unit.issues, unit.issues)
            rows.append((src, unit, None))
            loc = path, unit.header.line
            if '個人口上' in path:
                scopes[loc] = (1, 'book', ('owner',))
            else:
                scopes[loc] = ('public', PUBLIC)
                actors[loc] = PUBLIC
        symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
        inventory = FullInventory(tuple(s for s, _, _ in rows), rows, [], {}, {}, {}, {}, {}, True,
                                  symbols=symbols, scopes=scopes, public_actor_nos=actors)
        _, metrics, grants = full_layout(inventory, {'op': {}})
        self.assertTrue(metrics['titleBound'], metrics['unitFailures'])
        self.assertIn(('dispatch.try', 5), {(g.name, g.mode) for g in grants})
        return metrics, grants

    def test_dispatch_repair_personal_caller_retains_safe_public_relay(self):
        metrics, grants = self._dispatch_layout('PRINTFORML safe\n')
        self.assertEqual(metrics['compiledUnits'], 4, metrics['unitFailures'])
        self.assertEqual(metrics['dispatchEntries'], 2)
        self.assertFalse(any(g.name.startswith('system.') for g in grants))

    def test_dispatch_repair_protected_leaf_blocks_relay_and_foreign_edge(self):
        metrics, grants = self._dispatch_layout('CHKDATA 1\n')
        self.assertIn(('system.check-save', 4), {(g.name, g.mode) for g in grants})
        self.assertEqual(metrics['unitFailures'], {'CAPABILITY_DENIED: foreign caller of system service': 1})
        self.assertEqual(metrics['dispatchEntries'], 0)


class Stage14Wave2Tests(unittest.TestCase):
    units = Stage14Wave1Tests.units
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame
    layout = Stage10Wave1Tests.layout

    def test_printv_skip_bypasses_both_reads_and_single_unterminated_say(self):
        unit, = self.units('@ShowLevel\nPRINTV "LV",LOCAL:3,"(",LOCAL:3 * 2,")"\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        p, grants, effects = self.compile_frame(unit)
        guard = p.node(p.entry).value
        (test, skipped), = guard.arms
        self.assertEqual(grants[test.args[0].value-1].name, 'ISSKIP')
        first = p.node(guard.otherwise.node).value
        second = p.node(first.next.node).value
        self.assertEqual([e for g, e in effects if g.name == 'frame.s.i.get'], [first, second])
        self.assertEqual(first.args, second.args)
        self.assertEqual(first.args[2].value, 3)
        self.assertNotEqual(first.destination, second.destination)
        say, = [n.value for n in p.nodes if n.tag == 1]
        self.assertEqual(p.node(second.next.node).value, say)
        self.assertEqual((say.style, say.output_flags, say.next), (0, 2, skipped))
        prefix, level, left, product, right = say.template
        self.assertEqual((prefix.value, left.value, right.value), ('LV', '(', ')'))
        self.assertEqual((level.value.tag, level.value.value), (5, first.destination))
        self.assertEqual((product.value.tag, product.value.value), (6, 3))
        self.assertEqual([(a.tag, a.value) for a in product.value.args], [(5, second.destination), (1, 2)])

    def test_printv_literal_is_not_format_source(self):
        unit, = self.units('@ShowLiteral\nPRINTV "{LOCAL:9}%LOCALS%"\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        p, _, effects = self.compile_frame(unit)
        say, = [n.value for n in p.nodes if n.tag == 1]
        self.assertEqual([(part.tag, part.value) for part in say.template], [(1, '{LOCAL:9}%LOCALS%')])
        self.assertFalse(any(b.name.startswith('frame.') for b, _ in effects))

    def test_private_actuals_keep_bare_and_indexed_evidence(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.terms import BareActuals, Slot
        unit, = self.units('@SendRow\n#DIM BUFFER, 7\nTRYCALL ReceiveRow(BUFFER, BUFFER:0)\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        framed = _frame_unit(unit, defaults=self.defaults)
        call, = [op.value for op in framed.ops if op.kind == 'trycall']
        self.assertIsInstance(call.args, BareActuals)
        self.assertEqual((call.args.bare, call.args.indexed), ({0}, {1}))
        self.assertEqual(tuple(call.args), (Slot('frame.s.i', (3, 7, 0)),) * 2)

    def test_rectangular_ref_keeps_stride_and_last_cell(self):
        body = ('#DIM GRID, 3, 7\nCALL PaintGrid(GRID)\nRETURN GRID:2:6\n'
                '@PaintGrid(Cells)\n#DIM REF Cells, 0, 0\nCells:2:6 = 13\nRETURN\n')
        units = ProcedureBorrowTests.build(self, body).files['test.erb']
        self.assertFalse([u.issues for u in units if u.issues])
        (owner, target), grants = self.layout(units)
        for program, action in ((owner, 'frame.s.i.lend'), (target, 'frame.d.i.bind')):
            first = program.nodes[0].value
            self.assertEqual(grants[first.capability-1].name, action)
            self.assertEqual(tuple(a.value for a in first.args[:3]), (3, 21, 7))
        write, = [n.value for n in target.nodes if n.tag == 5 and n.value.capability
                  and grants[n.value.capability-1].name == 'frame.d.i.set']
        self.assertEqual(tuple(a.value for a in write.args), (3, 21, 20, 13))

    def test_ref_rank_cannot_be_inferred_from_total_capacity(self):
        from tools.n01.binary_pack import _frame_unit
        unit, = self.units('@PaintGrid(Cells)\n#DIM REF Cells, 0, 0\nCells:2:6 = 13\nRETURN\n')
        self.assertFalse(unit.issues, unit.issues)
        with self.assertRaisesRegex(ValueError, 'unproved frame formal'):
            _frame_unit(unit, defaults=self.defaults, ref_shapes={'CELLS': (21,)})

    def test_private_matrix_rejects_column_aliasing_next_row(self):
        from tools.n01.binary_pack import _frame_unit
        from tools.n01.terms import Slot
        unit, = self.units('@ReadGrid\n#DIM GRID, 3, 7\nRETURN GRID:0:6\n')
        self.assertFalse(unit.issues, unit.issues)
        op, = unit.ops
        with self.assertRaisesRegex(ValueError, 'frame bounds'):
            _frame_unit(replace(unit, ops=(op._replace(value=Slot('GRID', (0, 7))),)), defaults=self.defaults)

    def test_compound_character_axes_read_once_in_source_order(self):
        unit, = self.units('@ChangeCell\nCFLAG:(LOCAL:2):(LOCAL:3) += 1\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        p, grants, effects = self.compile_frame(unit)
        reads = []
        cursor = p.entry
        for _ in p.nodes:
            node = p.node(cursor)
            if node.tag != 5:
                break
            effect = node.value
            if effect.capability and grants[effect.capability-1].name == 'frame.s.i.get':
                reads.append(effect.args[2].value)
            cursor = effect.next.node
        self.assertEqual(reads, [2, 3])
        write, = [e for g, e in effects if g.name == 'write.CFLAG']
        self.assertEqual([a.tag for a in write.args[:2]], [5, 5])
        old = write.args[-1].args[0]
        self.assertEqual((grants[old.value-1].name, old.args), ('CFLAG', write.args[:2]))

    def test_compound_random_axis_not_repeatable(self):
        unit, = self.units('@ChangeCell\nCFLAG:0:(RAND:10) += LOCAL\nRETURN 0\n', compati_rand=False)
        self.assertIn('unstable-index', {issue.code for issue in unit.issues})

    def test_column_write_cannot_use_cell_grant(self):
        from tools.n01.binary_pack import _frame_unit, native_policy
        from tools.n01.kojo_core import lower_unit
        unit, = self.units('@ResetRows\nCVARSET TALENT, 2, 0\nRETURN 0\n')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        column, = [e for g, e in effects if g.name == 'bulk.column0.TALENT']
        self.assertEqual(tuple(a.value for a in column.args), (2, 0))
        names = [g.name for g in grants if g.name != 'bulk.column0.TALENT']
        cells, _ = native_policy([*names, 'write.TALENT'])
        with self.assertRaisesRegex(ValueError, 'CAPABILITY_DENIED'):
            lower_unit(_frame_unit(unit, defaults=self.defaults), bindings=cells)

    def test_dlc_name_keeps_identifier_and_live_row_not_a_cell(self):
        from tools.n01.symbols import Shared
        from tools.n01.terms import Builtin, Literal, Slot
        field = Shared('DLC_Toggle', 'int', 200, True, 0, 60, second=10)
        unit, = self.units('@ReadName\nPRINTFORM %ERDNAME(DLC_Toggle,LOCAL,1)%\nRETURN 0\n',
                           shared={field.name: field})
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value.fragments, (Builtin('ERDNAME', (Literal(field.name), Slot('LOCAL', (0,)), 1)),))

    def test_dlc_name_rejects_string_bank(self):
        from tools.n01.symbols import Shared
        field = Shared('DLC_Toggle', 'int', 200, True, 0, 60, second=10)
        unit, = self.units('@ReadName\nPRINTFORM %ERDNAME("DLC_Toggle",LOCAL,1)%\nRETURN 0\n',
                           shared={field.name: field})
        self.assertTrue(unit.issues)

    def test_integer_input_first_term_is_the_untimed_default(self):
        unit, = self.units('@PromptRow\nINPUT -1, 1\nRETURN RESULT:1\n')
        self.assertFalse(unit.issues, unit.issues)
        p, grants, _ = self.compile_frame(unit)
        wait, = [n.value for n in p.nodes if n.tag == 4]
        self.assertEqual((wait.kind, wait.timing, wait.default_value.tag, wait.default_value.value), (3, 0, 1, -1))
        self.assertEqual(p.node(p.entry).value, wait)
        self.assertNotIn('host.wait_mouse_options', {b.name for b in grants})
        self.assertFalse(any(n.tag == 5 and n.value.capability and grants[n.value.capability-1].name == 'write.RESULT'
                             and unit.ops[0].at in n.sources for n in p.nodes))

    def test_integer_default_preserves_supplied_arity_and_wait_identity(self):
        for fields in [(-1,), (0,), (999999, 1), (8, 0, 1, 0)]:
            with self.subTest(fields=fields):
                line = ', '.join(map(str, fields))
                unit, = self.units(f'@PromptRow\nINPUT {line}\nRETURN RESULT\n')
                self.assertFalse(unit.issues)
                self.assertEqual((unit.ops[0].kind, unit.ops[0].value), ('input-int', fields))
                p, _, _ = self.compile_frame(unit)
                wait = p.node(p.entry).value
                self.assertEqual((wait.kind, wait.timing, wait.options, wait.default_value.tag, wait.default_value.value),
                                 (3, 0, (), 1, fields[0]))
        for line in ('"5"', '1,"2"', '1,,0', '1,2,3,4,5', '1,RAND:10'):
            with self.subTest(line=line):
                unit, = self.units(f'@PromptRow\nINPUT {line}\nRETURN RESULT\n')
                self.assertTrue(unit.issues)
        method, = self.units('@PromptRow\n#FUNCTION\nINPUT -1\nRETURNF RESULT\n')
        self.assertIn('unsafe-method', {issue.code for issue in method.issues})


class Stage14Wave3Tests(unittest.TestCase):
    units = Stage14Wave1Tests.units
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def dlc_unit(self, source, path):
        from tools.n01.symbols import Shared
        field = Shared('DLC_Toggle', 'int', 200, True, 0, 60, second=10)
        unit, = self.units(source, source_path=path, shared={field.name: field}, reserved={field.name})
        self.assertFalse(unit.issues, unit.issues)
        return unit

    def test_newgame_dynamic_dlc_first_axis_and_live_index(self):
        source = ('\n' * 52 + '@游戏前的选择设定\n#DIM DYNAMIC 行数统计\n'
                  '#DIM DYNAMIC 可选择的DLC,VARSIZE("DLC_Toggle")\n' + '\n' * 11 +
                  '可选择的DLC:LOCAL = 1\nRETURN\n')
        unit = self.dlc_unit(source, 'ERB/NEWGAME/NEWGAME_MAKE.ERB')
        vector = unit.private[1]
        self.assertEqual((vector.at.line, vector.dynamic, vector.size), (55, True, 200))
        _, _, effects = self.compile_frame(unit)
        read, = [e for b, e in effects if b.name == 'frame.s.i.get']
        write, = [e for b, e in effects if b.name == 'frame.d.i.set']
        self.assertEqual(tuple(a.value for a in read.args), (1, 200, 0))
        self.assertEqual(tuple(a.value for a in write.args), (4, 200, read.destination, 1))

    def test_private_extent_rejects_unresolved_dlc(self):
        unit, = self.units('@游戏前的选择设定\n#DIM DYNAMIC 可选择的DLC,VARSIZE("DLC_Toggle")\nRETURN\n')
        self.assertIn(2, [issue.at.line for issue in unit.issues])

    def test_pt01_local_and_interleaved_formals(self):
        from tools.n01.terms import Literal
        unit = self.dlc_unit('@Pt01(LOCAL,ARG,ARGS,ARG:1,ARGS:1,ARG:2,ARGS:2,ARG:3,ARGS:3)\n'
                             '#LOCALSIZE 2\n#LOCALSSIZE 1\n#DIM C_List,VARSIZE("DLC_Toggle");按钮颜色表\n'
                             'C_List:3=5\nRETURN\n', 'ERB/DLC/OPTIONPRINT.ERB')
        self.assertEqual([(p.dest.bank, p.dest.indices, p.default) for p in unit.params],
                         [('LOCAL', (0,), 0)] + [(bank, (i,), value) for i in range(4)
                                                 for bank, value in (('ARG', 0), ('ARGS', Literal('')))])
        self.assertEqual((unit.local_size, unit.private[0].size, unit.private[0].dynamic), (2, 200, False))

    def test_coloredmap_procedure_reborrows_seed_into_method(self):
        from collections import Counter
        from tools.n01.binary_pack import _ref_layouts
        from tools.n01.w3_ref_closure import prove_ref_closure
        body = ('#DIMS TYPE\n#DIM EFFECT_SEED\nCALL GETSEASONALCOLORS(TYPE,EFFECT_SEED)\nRETURN\n'
                '@GETSEASONALCOLORS(TYPE,EFFECT_SEED)\n#DIM REF EFFECT_SEED\n#DIMS TYPE\n'
                'IF GETEFFECTCOND(EFFECT_SEED)\nRETURN 1\nENDIF\nRETURN 0\n'
                '@GETEFFECTCOND(EFFECT_SEED)\n#FUNCTION\n#DIM REF EFFECT_SEED\nEFFECT_SEED++\nRETURNF EFFECT_SEED\n')
        units = ProcedureBorrowTests.build(self, body).files['test.erb']
        self.assertFalse([u.issues for u in units if u.issues])
        physical = [(None, u, None) for u in units]
        scope = dict.fromkeys(range(1, 4))
        proof = prove_ref_closure(physical, self.defaults, scope, scope, {})
        self.assertEqual(proof.get(2), {'EFFECT_SEED': (1,)})
        shapes = _ref_layouts(physical, self.defaults, Counter(u.name for u in units), scope, scope, {}, closure=proof)
        self.assertEqual(shapes[3], {'EFFECT_SEED': (1,)})

    def test_name_from_place_format_preserves_live_argument_and_default(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.symbols import PackageNames, Symbols
        from tools.n01.terms import Slot, TextMethod, calls
        names = frozenset({'name_from_place'})
        units = self.units('@COM604\nPRINTFORML %NAME_FROM_PLACE(LOCAL), 20%\nRETURN 1\n'
                           '@NAME_FROM_PLACE(ARG, ARG:1)\n#FUNCTIONS\n#DIMS DYNAMIC PNAME\n'
                           'IF ARG:1\nRETURNF "隙间空间"\nENDIF\nPNAME = 很棒的地方\nRETURNF PNAME\n',
                           methods=names, text_methods=names)
        self.assertFalse([u.issues for u in units if u.issues])
        package = PackageNames(labels=Counter(u.name for u in units), strings=set(names))
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), methods=names, text_methods=names)
        linked = bind({'game': units}, package=package, writer_symbols=symbols, engine_order=('game',))['game']
        self.assertFalse([u.issues for u in linked if u.issues])
        self.assertEqual(list(calls(linked[0].ops[0].value)), [TextMethod('name_from_place', (Slot('LOCAL', (0,)), 0))])

    def test_ca_load_csv_slot_cannot_use_parameter_as_io_grant(self):
        unit, = self.units('\n' * 15 + '@CA_LOAD_CSV_SLOT(CHARACTER, FILE)\n#DIM DYNAMIC CHARACTER\n'
                           '#DIMS DYNAMIC FILE\n' + '\n' * 9 + 'LOADCHARA FILE\nRETURN RESULT\n',
                           source_path='ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB')
        self.assertIn(28, [issue.at.line for issue in unit.issues])


class Stage15Wave1Tests(unittest.TestCase):
    units = Stage14Wave1Tests.units
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_restore_mode5_pins_have_no_script_payload(self):
        from types import SimpleNamespace
        from tools.n01.binary_pack import _NATIVE_SITES, _legacy_op, native_sites, routing_table
        from tools.n01.compiler import Span
        names = ('load-character', 'load-character.mob', 'load-live')
        manifest = [SimpleNamespace(path=path, digest=digest) for _, _, path, digest, _ in
                    (_NATIVE_SITES[name] for name in names)]
        d1 = routing_table()
        sites = native_sites(SimpleNamespace(verified_sites=names, manifest=manifest), d1)
        self.assertEqual([(s.binding, s.route[5], _legacy_op(s.route[4], d1), s.items) for s in sites], [
            (1, 'CA_LOAD_CSV_SLOT:28', 108, ((Span(28, 797, 811), names[0], (0, None)),)),
            (2, 'COM444:122', 108, ((Span(122, 3240, 3260), names[1], (0, None)),)),
            (3, 'HANDLE_SAVE_SLOT_ACTION:295', 110, ((Span(295, 9090, 9117), names[2], (0, None)),))])

    def test_restore_mode5_rejects_missing_source_and_wrong_d1(self):
        from types import SimpleNamespace
        from tools.n01.binary_pack import _legacy_op, native_sites, routing_table
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_sites(SimpleNamespace(verified_sites=('load-live',), manifest=()), routing_table())
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            _legacy_op('load-character.mob', {'op': {'load-character': (110, True)}})

    def test_com444_trycall_requires_the_mob_identity_and_literal(self):
        from types import SimpleNamespace
        from tools.n01.binary_pack import _NATIVE_SITES, _load_caller
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import Call, Literal, Slot
        _, owner, path, digest, _ = _NATIVE_SITES['load-character.mob']
        source = SimpleNamespace(path=path, digest=digest)

        def admitted(actor, stem):
            call = Call('ca_load_csv_slot', (Slot(actor, (0,)), Literal(stem)))
            op = Op('trycall', call, Span(117, 3117, 3172), 'CA_LOAD_CSV_SLOT')
            raw = Unit('com444', Span(6, 158, 165), (op,), (), source_name=owner)
            return _load_caller(source, raw, raw, op, call)

        self.assertTrue(admitted('RANDOM_CHARANUM', 'TEMP_MOB'))
        self.assertFalse(admitted('MASTER', 'TEMP_MOB'))
        self.assertFalse(admitted('RANDOM_CHARANUM', 'TEMP_MOB_2'))

    def test_printforms_binds_omitted_argument_and_emits_text_once(self):
        from collections import Counter
        from tools.n01.batch import bind
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_units
        from tools.n01.symbols import PackageNames, Symbols
        from tools.n01.terms import Slot, TextMethod, calls
        names = frozenset({'name_from_place'})
        units = self.units('@COM604\nPRINTFORMS NAME_FROM_PLACE(LOCAL)\nRETURN 1\n'
                           '@NAME_FROM_PLACE(ARG, ARG:1)\n#FUNCTIONS\nIF ARG:1\nRETURNF "隙间空间"\n'
                           'ENDIF\nRETURNF "很棒的地方"\n', methods=names, text_methods=names)
        package = PackageNames(labels=Counter(u.name for u in units), strings=set(names))
        symbols = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), methods=names, text_methods=names)
        linked = bind({'game': units}, package=package, writer_symbols=symbols, engine_order=('game',))['game']
        self.assertFalse([u.issues for u in linked if u.issues])
        self.assertEqual(list(calls(linked[0].ops[0].value)), [TextMethod('name_from_place', (Slot('LOCAL', (0,)), 0))])
        framed = [_frame_unit(u, defaults=self.defaults) for u in linked]
        caller, _ = lower_units(framed, bindings=read_requirements(enumerate(framed, 1)))
        say, = [n.value for n in caller.nodes if n.tag == 1]
        self.assertEqual((say.output_flags, len(say.template), say.template[0].tag), (2, 1, 2))
        self.assertFalse(any(n.tag == 4 for n in caller.nodes))

    def test_integer_list_preserves_offset_and_reads_before_writes(self):
        unit, = self.units('@SYSTEM_TITLE\n#LOCALSIZE 5\nLOCAL:1 = 4, LIMIT(LOCAL:1, 1, 9), LOCAL:2\nRETURN\n')
        self.assertFalse(unit.issues, unit.issues)
        program, grants, _ = self.compile_frame(unit)
        trace = []
        cursor = program.entry
        for _ in program.nodes:
            node = program.node(cursor)
            if node.tag != 5:
                break
            effect = node.value
            if effect.capability and grants[effect.capability - 1].name in ('frame.s.i.get', 'frame.s.i.set'):
                trace.append((grants[effect.capability - 1].name, effect.args[2].value))
            cursor = effect.next.node
        self.assertEqual(trace, [('frame.s.i.get', 1), ('frame.s.i.get', 2),
                                 ('frame.s.i.set', 1), ('frame.s.i.set', 2), ('frame.s.i.set', 3)])

    def test_integer_list_rejects_overrun(self):
        unit, = self.units('@SYSTEM_TITLE\n#LOCALSIZE 2\nLOCAL:1 = 7, 8\nRETURN\n')
        self.assertIn(3, [issue.at.line for issue in unit.issues])

    def test_binput_uses_first_integer_only_as_default(self):
        unit, = self.units('@SYSTEM_TITLE\nBINPUT 1,1,0\nRETURN\n')
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual((unit.ops[0].kind, unit.ops[0].value), ('button-input-int', (1, 1, 0)))
        program, _, _ = self.compile_frame(unit)
        wait, = [n.value for n in program.nodes if n.tag == 4]
        self.assertEqual((wait.kind, wait.timing, wait.default_value.value, wait.options), (3, 0, 1, ()))

    def test_compound_cup_reads_and_writes_same_argument_axis(self):
        unit, = self.units('@COM604(ARG)\nCUP:ARG:1 *= 3\nRETURN 1\n')
        self.assertFalse(unit.issues, unit.issues)
        _, grants, effects = self.compile_frame(unit)
        write, = [e for b, e in effects if b.name == 'write.CUP']
        old, factor = write.args[-1].args
        self.assertEqual((grants[old.value - 1].name, old.args, factor.value), ('CUP', write.args[:2], 3))
        self.assertEqual(write.args[1].value, 1)


class Stage15Wave2Tests(unittest.TestCase):
    units = Stage14Wave1Tests.units
    defaults = Stage4Wave1Tests.defaults
    compile_frame = Stage4Wave1Tests.compile_frame

    def test_title_and_shop_park_at_menu_not_script_load(self):
        from dataclasses import replace
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.kojo_core import _Target, _compile
        from tools.n01.terms import Call, Parameter, Slot
        params = tuple(Parameter(Slot('LOCAL', (i,)), 0) for i in range(2))
        menu = Unit('real_time_save', Span(6, 348, 397), (), (), params, source_name='Real_Time_Save')
        targets = {menu.name: _Target(menu, 2, 2, (1, 1), 1)}
        for root, at, args, wait in (('SYSTEM_TITLE', Span(120, 3725, 3757), (1002, -1), 0xffffffff),
                                     ('USERSHOP', Span(415, 12792, 12812), (), 0xfffffffd)):
            unit, = self.units(f'@{root}\nRETURN 1\n')
            op = Op('call', Call(menu.name, args), at)
            target = _Target(replace(unit, ops=(op, *unit.ops)), 1, 1, (), 1)
            program = _compile(target, targets, {}, title_load=True)
            first = program.nodes[0]
            self.assertEqual((first.tag, first.sources, first.value.wait_id), (4, (at,), wait))
            self.assertFalse(any(n.tag in (5, 7) for n in program.nodes))

    def test_load_live_requires_relocated_selected_slot(self):
        from dataclasses import replace
        from types import SimpleNamespace
        from tools.n01.binary_pack import _NATIVE_SITES, _load_site
        from tools.n01.compiler import Op, Private, Span, Unit
        from tools.n01.terms import Parameter, Slot
        _, owner, path, digest, _ = _NATIVE_SITES['load-live']
        header = Span(261, 8301, 8371)
        names = ('操作模式', '选择的存档位', 'qSave_Mode')
        raw_params = tuple(Parameter(Slot(n, (0,)), 0) for n in names)
        params = tuple(Parameter(Slot('LOCAL', (i,)), 0) for i in range(3))
        op = Op('load-live', (raw_params[1].dest,), Span(295, 9086, 9117))
        raw = Unit(owner.casefold(), header, (op,), (), raw_params, source_name=owner,
                   private=tuple(Private(n, 1, True, header) for n in names))
        src = SimpleNamespace(path=path, digest=digest)
        relocated = op._replace(value=(params[1].dest,))
        target = replace(raw, params=params, ops=(relocated,))
        self.assertEqual(_load_site(src, raw, target, relocated), 'load-live')
        self.assertIsNone(_load_site(src, raw, target, op._replace(value=(params[0].dest,))))
        self.assertIsNone(_load_site(src, raw, target, op._replace(value=(Slot('RESULT', (0,)),))))

    def test_restore_is_a_pinned_wait_never_a_core_grant(self):
        from dataclasses import replace
        from tools.n01.compiler import Op, Span
        from tools.n01.kojo_core import Binding, CoreLoweringError, _Target, _bindings, _compile
        from tools.n01.terms import Literal
        unit, = self.units('@COM444\nRETURN 1\n')
        at = Span(122, 3238, 3260)
        op = Op('load-character', (Literal('TEMP_MOB'),), at)
        target = _Target(replace(unit, ops=(op, *unit.ops)), 1, 1, (), 1)
        sites = {at: 'load-character.mob'}
        with self.assertRaisesRegex(CoreLoweringError, 'unbound system restore'):
            _compile(target, {}, {})
        with self.assertRaisesRegex(CoreLoweringError, 'unbound system restore'):
            _compile(target, {}, _bindings([Binding(1, 'compat', sites[at], (), 0, 5, 4)]), phase_sites=sites)
        program = _compile(target, {}, {}, phase_sites=sites)
        wait, = [n.value for n in program.nodes if n.tag == 4]
        self.assertEqual((wait.wait_id, wait.kind, wait.timing, wait.prompt, wait.options), (0xfffffffa, 1, 0, (), ()))
        self.assertFalse(any(n.tag == 5 for n in program.nodes))

    def test_load_mobgirl_computed_name_cannot_claim_temp_mob(self):
        from types import SimpleNamespace
        from tools.n01.binary_pack import _NATIVE_SITES, _load_site
        from tools.n01.compiler import Op, Span, Unit
        from tools.n01.terms import Builtin, Literal, Slot
        _, owner, path, digest, _ = _NATIVE_SITES['load-character.mob']
        src = SimpleNamespace(path=path, digest=digest)
        op = Op('load-character', (Builtin('TOSTR', (Slot('LOCAL', (0,)),)),), Span(122, 3238, 3260))
        raw = Unit('com444', Span(6, 158, 165), (op,), (), source_name=owner)
        self.assertIsNone(_load_site(src, raw, raw, op))
        self.assertIsNone(_load_site(src, raw, raw, op._replace(value=(Literal('TEMP_MOB'),))))

    def test_generator_del_and_add_share_the_actor_parameter(self):
        from tools.n01.binary_pack import system_port
        from tools.n01.terms import Slot
        unit, = self.units('@MAKE_YUKIZURI(ARG, ARGS, ENEMY)\n#DIM ENEMY\nDELCHARA ARG\nADDCHARA ARG\nRETURN 1\n')
        self.assertFalse(unit.issues, unit.issues)
        pair = [(system_port(o), o.value) for o in unit.ops if system_port(o)]
        self.assertEqual(pair, [(name, Slot('ARG', (0,))) for name in
                                ('system.delete-character', 'system.add-character')])

    def test_k63_case_reads_itemname_at_the_arm(self):
        from tools.n01.symbols import Shared
        field = Shared('COM_STR', 'str', 1, False, 0, 1)
        unit, = self.units('@M_KOJO_MESSAGE_COM_K63_332_1\nSELECTCASE COM_STR\nCASE ITEMNAME:568\n'
                           'RETURN 1\nENDSELECT\nRETURN 0\n', shared={field.name: field}, reserved={field.name})
        self.assertFalse(unit.issues, unit.issues)
        program, grants, _ = self.compile_frame(unit)
        branch, = [n.value for n in program.nodes if n.tag == 2]
        selector, item = branch.arms[0][0].args
        self.assertEqual((selector.tag, item.tag, grants[item.value-1].name, item.args[0].value),
                         (5, 4, 'ITEMNAME', 568))

    def test_find_lover_negative_default_does_not_replace_explicit_zero(self):
        from tools.n01.kojo_core import _Body, _Target
        from tools.n01.terms import Method
        unit, = self.units('@FIND_LOVER(ARG = - 1)\n#LOCALSIZE 1\n#LOCALSSIZE 1\n#FUNCTION\nRETURNF ARG\n',
                           methods=frozenset({'find_lover'}))
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.params[0].default, -1)
        body = _Body({unit.name: _Target(unit, 1, 1, (1,), 1)}, {})
        for args, expected in (((), -1), ((0,), 0)):
            _, (arg,), _ = body.call(Method(unit.name, args), expression=True)
            self.assertEqual((arg.tag, arg.value), (1, expected))

    def test_find_lover_keeps_a_method_actual_instead_of_the_default(self):
        from tools.n01.terms import Method
        unit, = self.units('@COM604\nRETURN FIND_LOVER(GET_TARGETNUM())\n',
                           methods=frozenset({'find_lover', 'get_targetnum'}))
        self.assertFalse(unit.issues, unit.issues)
        self.assertEqual(unit.ops[0].value, Method('find_lover', (Method('get_targetnum', ()),)))

    def test_keytyping_reads_the_latch_as_a_statement(self):
        unit, = self.units('@KEYTYPING\nGETKEYTRIGGERED 0x01\nRETURN RESULT\n')
        self.assertFalse(unit.issues, unit.issues)
        _, _, effects = self.compile_frame(unit)
        (grant, step), = [(g, e) for g, e in effects if g.name == 'host.key_triggered']
        self.assertEqual((grant.mode, grant.scope, grant.permission, grant.parameters, grant.result),
                         (4, 1, 4, (1,), 0))
        self.assertEqual((step.destination, step.args[0].value), (0, 1))


class Stage15Wave3Tests(unittest.TestCase):
    root = source_root()
    units = Stage14Wave1Tests.units
    defaults = Stage4Wave1Tests.defaults

    def excerpt(self, path, keep, **kwargs):
        # Keep physical line numbers and the original declarations, including REF ranks.
        lines = (self.root / path).read_text(encoding='utf-8-sig').splitlines()
        text = '\n'.join(line if n in keep else '' for n, line in enumerate(lines[:max(keep)], 1))
        units = self.units(text + '\n', source_path=path, **kwargs)
        for unit in units:
            self.assertFalse(unit.issues, unit.issues)
        return units

    def new_game(self, *, backup=False):
        from tools.n01.symbols import Symbols
        from tools.n01.w3_ref_closure import prove_ref_closure
        tables = Symbols(native=True, engine_ordered=True, game=True)
        tables.table('CSV/Base.csv', (self.root / 'CSV/Base.csv').read_bytes())
        keep = ({*range(5, 15), 31, 41, *range(47, 57), 63} if backup else
                {*range(5, 10), 34, 41, *range(264, 269), 337})
        units = self.excerpt('ERB/NEWGAME/強くてニューゲーム.ERB', keep, names=tables.names)
        owner, target = units
        scope = dict.fromkeys((1, 2))
        proof = prove_ref_closure([(None, u, None) for u in units], self.defaults, scope, scope, {})
        return owner, target, proof

    def test_new_game_lends_both_vectors_not_cell_zero(self):
        from tools.n01.binary_pack import _frame_unit
        owner, target, proof = self.new_game()
        self.assertTrue(proof.allows(1, owner.ops[0], 2))
        self.assertEqual(proof.get(2), {'PREV_BASE': (3,), 'PREV_BONUS': (3,)})
        caller = _frame_unit(proof.bind(1, owner), defaults=self.defaults)
        callee = _frame_unit(target, defaults=self.defaults, ref_shapes=proof.get(2))
        loans = [op.value for op in caller.ops if op.kind == 'frame.d.i.lend']
        self.assertEqual([v[1:] for v in loans], [(3, 0, 0), (3, 0, 0)])
        call, = [op.value for op in caller.ops if op.kind == 'call']
        self.assertEqual([a.number for a in call.args], [v[0] for v in loans])
        self.assertEqual([op.value[1:] for op in callee.ops if op.kind == 'frame.d.i.bind'],
                         [(3, 0, 1), (3, 0, 2)])

    def test_backup_rejects_entire_tuple_with_300_by_40_matrix(self):
        owner, target, proof = self.new_game(backup=True)
        matrix, = [d for d in owner.private if d.name == 'PREV_PANTSU']
        self.assertEqual((matrix.size, matrix.second), (300, 40))
        call = owner.ops[0]
        self.assertEqual((call.value.name, len(call.value.args), call.value.args[4].bank),
                         (target.name, 7, matrix.name))
        self.assertIsNone(proof.get(2))
        self.assertFalse(proof.allows(1, call, 2))
        with self.assertRaisesRegex(ValueError, 'unproved frame actual at 31'):
            proof.bind(1, owner)

    def test_maxbase_reads_before_ref_rhs_then_resolves_master_again(self):
        from tools.n01.binary_pack import _frame_unit, read_requirements
        from tools.n01.kojo_core import lower_unit
        _, target, proof = self.new_game()
        frame = _frame_unit(target, defaults=self.defaults, ref_shapes=proof.get(2))
        grants = read_requirements([(1, frame)])
        ids = {g.name: g.id for g in grants}
        program = lower_unit(frame, bindings=grants)
        # Follow continuations, not allocation order: split effects append nodes.
        step = program.node(1).value
        for pos in (1, 2):
            self.assertEqual((step.capability, step.args[-1].value), (ids['frame.d.i.bind'], pos))
            bonus = step.args[0].value
            step = program.node(step.next.node).value
        old = step
        rhs = program.node(old.next.node).value
        add = program.node(rhs.next.node).value
        write = program.node(add.next.node).value
        self.assertEqual((old.capability, old.args[0].tag, old.args[0].value), (0, 4, ids['MAXBASE']))
        self.assertEqual((rhs.capability, tuple(a.value for a in rhs.args)), (ids['frame.d.i.get'], (bonus, 3, 2)))
        self.assertEqual((add.capability, add.args[0].tag, add.args[0].value), (0, 6, 1))
        self.assertEqual([(a.tag, a.value) for a in add.args[0].args], [(5, old.destination), (5, rhs.destination)])
        self.assertEqual((write.capability, write.args[-1].tag, write.args[-1].value),
                         (ids['write.MAXBASE'], 5, add.destination))
        for axes in (old.args[0].args, write.args[:-1]):
            self.assertEqual([(a.tag, a.value) for a in axes], [(4, ids['MASTER']), (1, 6)])

    def test_k110_unicode_times_one_preserves_all_fields_and_wait(self):
        from tools.n01.terms import Literal
        unit, = self.excerpt('ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/サグメ/'
                             'M_KOJO_K110_日常系コマンド.ERB', {2118, 2447, 2483})
        line = [op for op in unit.ops if op.at.line == 2447]
        self.assertEqual([op.kind for op in line], ['format', 'newline', 'wait'])
        parts = line[0].value.fragments
        self.assertEqual(sum(isinstance(p, Literal) for p in parts), 13)
        self.assertEqual(''.join(p.text if isinstance(p, Literal) else p for p in parts),
                         '「……只有薄薄的呢⁄(⁄ ⁄•⁄-⁄•⁄ ⁄)⁄」')

    def test_k122_joined_fadein_preserves_tabs_and_final_empty_string(self):
        from tools.n01.terms import Call, Literal
        unit, = self.excerpt('ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/'
                             'M_KOJO_K122_イベント.ERB', {1890, *range(2118, 2124), 2246})
        call, = [op for op in unit.ops if op.kind == 'call']
        self.assertEqual(call.at.line, 2118)
        self.assertEqual(call.value, Call('fadein', (20, Literal('\t想着 \t     \t'), Literal(' \t   隐\t想着。'),
                                                   Literal('      岐奈\t\t\t在那。'), Literal(''))))

    def test_stainname_joins_read_only_text_tables(self):
        from tools.n01.binary_pack import native_policy
        names = {'PALAMNAME', 'MARKNAME', 'EXPNAME', 'EXNAME', 'STAINNAME'}
        grants, _ = native_policy(names)
        self.assertEqual({g.name: (g.access, g.parameters, g.result) for g in grants},
                         dict.fromkeys(names, ('read', (1,), 2)))
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy({'write.STAINNAME'})

    def test_j_matches_v_single_integer_cell_not_fill(self):
        from tools.n01.binary_pack import native_policy
        banks = {'A', 'I', 'J', 'V'}
        grants, _ = native_policy(banks | {'write.' + b for b in banks})
        self.assertEqual({g.name: (g.parameters, g.result) for g in grants if g.access == 'read'},
                         dict.fromkeys(banks, ((1,), 1)))
        self.assertEqual({g.name: (g.parameters, g.result) for g in grants if g.access == 'write'},
                         {'write.' + b: ((1, 1), 0) for b in banks})
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy({'fill.0.J'})


class Stage17SharpTests(unittest.TestCase):
    def test_original_release_has_exactly_two_operand_free_sites(self):
        from hashlib import sha256
        from tools.n01 import batch as b
        from tools.n01.compiler import SHARP_SOURCE, SHARP_DIGEST, Op, Span, lower
        root = source_root()
        profile = replace(Profile.native_rules(), baseline='phase-a-game-4981', load_order='emuera-enumerated-v1')
        snapshot = {}
        for path in b.game_inputs(root):
            key = path.relative_to(root).as_posix()
            if path.suffix.lower() == '.erb' and key != SHARP_SOURCE:
                continue
            data = path.read_bytes()
            encoding = 'utf-8-sig' if data.startswith(b.BOM_UTF8) else 'utf-8'
            snapshot[b.Source(key, sha256(data).hexdigest(), encoding)] = data
        symbols, _ = b.scan_game_symbols(snapshot, snapshot.__getitem__, profile)
        raw, = (v for src, v in snapshot.items() if src.path == SHARP_SOURCE)
        self.assertEqual(sha256(raw).hexdigest(), SHARP_DIGEST)
        units = lower(raw, author=False, aliases={}, symbols=symbols, source_path=SHARP_SOURCE)
        unit, = (u for u in units if u.source_name == 'CHAT_ACTION' and u.header.line == 19)
        self.assertFalse(unit.issues, [(i.code, i.at.line) for i in unit.issues])
        self.assertEqual([o for o in unit.ops if o.kind == 'callsharp-offline'], [
            Op('callsharp-offline', None, Span(35, 848, 902)), Op('callsharp-offline', None, Span(36, 904, 953))])
        self.assertFalse(any(o.at.line == 53 for o in unit.ops))

    def test_paired_closed_call_grants_never_take_a_payload(self):
        from tools.n01.binary_pack import _native_descriptors, _legacy_op, native_policy, routing_table
        from tools.n01.kojo_core import Binding
        names = ('callsharp.offline.35', 'callsharp.offline.36')
        grants, sites = _native_descriptors(names)
        self.assertEqual(grants, tuple(Binding(i, 'compat', n, (), 0, 5, 4, 1, 0, 0)
                                       for i, n in enumerate(names, 1)))
        self.assertEqual([(s.binding, s.route[4:], _legacy_op(s.route[4], routing_table()), s.items) for s in sites], [
            (1, (names[0], 'CHAT_ACTION:35'), 16, (((35, 848, 902), names[0], (0, None)),)),
            (2, (names[1], 'CHAT_ACTION:36'), 16, (((36, 904, 953), names[1], (0, None)),))])
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(names)

    def test_author_cannot_request_or_inject_the_offline_call(self):
        from tools.n01.compiler import Op, Span, State, lower
        from tools.n01.kojo_core import CoreLoweringError, _compile, _Target
        unit, = lower('场景 CHAT_ACTION\nCALLSHARP\n'.encode(), author=True, aliases={})
        self.assertIn(('callsharp-denied', State.BLOCKED), [(i.code, i.state) for i in unit.issues])
        pin = Span(35, 848, 902)
        forged = replace(unit, author=True, header=Span(19, 0, 12), issues=(),
                         ops=(Op('callsharp-offline', None, pin),))
        with self.assertRaisesRegex(CoreLoweringError, 'unbound offline CALLSHARP'):
            _compile(_Target(forged, 1, 1, (), 0), {}, {}, phase_sites={pin: 'callsharp.offline.35'})


class Stage17Ruling(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from hashlib import sha256
        from tools.n01 import batch as b
        from tools.n01.compiler import K49_SOURCE, lower
        root = source_root()
        graph = 'ERB/魔改内容/qol/qol_graph_init.ERB'
        # Statement 7 resolves this real #FUNCTION at parse time; no body link here.
        method = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB'
        profile = replace(Profile.native_rules(), baseline='phase-a-game-4981', load_order='emuera-enumerated-v1')
        snapshot = {}
        for path in b.game_inputs(root):
            key = path.relative_to(root).as_posix()
            if path.suffix.lower() == '.erb' and key not in (graph, K49_SOURCE, method):
                continue
            data = path.read_bytes()
            snapshot[b.Source(key, sha256(data).hexdigest(), 'utf-8-sig' if data.startswith(b.BOM_UTF8) else 'utf-8')] = data
        cls.sym, _ = b.scan_game_symbols(snapshot, snapshot.__getitem__, profile)
        def source(path, line):
            units = lower((root / path).read_bytes(), author=False, aliases={}, symbols=cls.sym, source_path=path)
            return next(u for u in units if u.header.line == line)
        cls.graph = source(graph, 148)
        cls.k49 = source(K49_SOURCE, 5)

    def test_graph_real_matrix(self):
        from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes, _private_terms
        from tools.n01.terms import Slot
        u = self.graph
        self.assertEqual(u.source_name, 'GRAPH_DB_BFS_MAP')
        d, = (d for d in u.private if d.name == 'L_NEIGHBORS')
        self.assertEqual((d.size, d.second, d.at), (100, 15, (172, 7804, 7864)))
        bound = _frame_unit(u, defaults=_SystemFrameSizes(self.sym.sum_sizes, {}), symbols=self.sym)
        self.assertEqual({o.at.line for o in bound.ops for v in _private_terms(o.value)
                          if isinstance(v, Slot) and v.bank == 'frame.d.i' and v.indices[:2] == (19, 1500)}, {189, 215})
        from tools.n01.binary_pack import _native_descriptors
        from tools.n01.kojo_core import (CoreExpr, CoreNode, Effect, I64, NodeRef, _bindings,
                                         _FrameRead, _split_calls)
        grants, _ = _native_descriptors(('wide.d.i.offset', 'wide.d.i.set'))
        offset, write = grants
        bank, size, width, zero = (CoreExpr(1, i, (), I64) for i in (19, 1500, 15, 0))
        axis = _FrameRead(offset.id, (bank, size, width, zero, zero), I64)
        rhs = CoreExpr(5, 1, (), I64)
        nodes = [CoreNode(5, (d.at,), None, Effect(write.id, (bank, size, axis, rhs), 0, NodeRef(1, 1)))]
        _split_calls(nodes, 1, [I64], _bindings(grants), {1})
        self.assertEqual([n.value.capability for n in nodes], [0, offset.id, write.id])
        self.assertEqual(nodes[0].value.args, (rhs,))
        self.assertEqual(nodes[-1].value.args[-1].value, nodes[0].value.destination)

    def test_mixed_author_cannot_use_wide_service(self):
        from tools.n01.binary_pack import _native_descriptors
        from tools.n01.kojo_core import _Body, _bindings, CoreLoweringError, I64
        grants, _ = _native_descriptors(('frame.d.i.get', 'wide.d.i.get'))
        self.assertEqual([g.limit for g in grants], [1000, 2048])
        from tools.n01.compiler import lower
        author, = lower('场景 GRAPH_DB_BFS_MAP\n'.encode(), author=True, aliases={})
        body = _Body({}, _bindings(grants), author)
        with self.assertRaisesRegex(CoreLoweringError, 'CAPABILITY_DENIED'):
            body.frame_service('frame.d.i.get', tuple(map(body.expr, (19, 1500, 0))), I64)

    def test_oversized_matrix_stays_blocked(self):
        from tools.n01.binary_pack import _frame_unit, _SystemFrameSizes
        u = self.graph
        private = tuple(d._replace(size=300, second=40) if d.name == 'L_NEIGHBORS' else d for d in u.private)
        with self.assertRaisesRegex(ValueError, 'frame extent or rank'):
            _frame_unit(replace(u, private=private), defaults=_SystemFrameSizes(self.sym.sum_sizes, {}), symbols=self.sym)

    def test_k49_conditional_terminal_sites(self):
        from tools.n01.compiler import K49_DENIED, Op
        from tools.n01.binary_pack import _native_descriptors, native_policy
        self.assertFalse(self.k49.issues, [(e.code, e.at.line) for e in self.k49.issues])
        self.assertEqual(tuple(o for o in self.k49.ops if o.kind == 'capability-denied'),
                         tuple(Op('capability-denied', None, pin) for pin in K49_DENIED))
        names = ('denied.0150', 'denied.0177')
        grants, sites = _native_descriptors(names)
        self.assertEqual([(g.mode, g.parameters, g.result) for g in grants], [(5, (), 0)] * 2)
        self.assertEqual([s.items for s in sites], [((at, n, (0, None)),) for at, n in zip(K49_DENIED, names)])
        with self.assertRaisesRegex(ValueError, 'PACK_CAPABILITY'):
            native_policy(names)

    def test_frozen_arm_is_not_a_try_miss(self):
        from tools.n01.binary_pack import _closed_unit
        from tools.n01.compiler import Op, TIER_SEND
        from tools.n01.terms import Format, FormCall
        at = TIER_SEND[0]
        target = 'm_kojo_nk_message_com_k49_300'
        op = Op('try-form-args', FormCall(Format((target,)), ()), at, routes=((target, ('deny-tier2',)),))
        closed = _closed_unit(replace(self.k49, ops=(op,)), {target: 1}, True)
        self.assertEqual([o.kind for o in closed.ops], ['select', 'case', 'capability-denied', 'end-select'])
        self.assertEqual(closed.ops[2], Op('capability-denied', target, at))
        from tools.n01.batch import tier_targets
        from tools.n01.terms import Call, Slot
        at = next(pin for pin in TIER_SEND if pin.line == 1322)
        normal, refused = 'm_kojo_message_palamcng_a_k11_0', 'm_kojo_message_palamcng_a_k11_1'
        arg = Slot('ARG', (0,))
        form = Format(('M_KOJO', Slot('ARGS', (0,)), '_MESSAGE_PALAMCNG_', Slot('ARGS', (1,)),
                       '_K', Slot('NO', ('TARGET',)), '_', Slot('ARGS', (2,))))
        op = Op('try-catch-form-args', FormCall(form, (arg,)), at,
                routes=((normal, ('pass',)), (refused, ('deny-tier2',))))
        loc = ('M_KOJO_K11_絶頂.ERB', 1152)
        self.assertIsNone(tier_targets(op, None))
        self.assertEqual(tier_targets(op, {loc: (refused.upper(), 11, 'eraTW用霧雨魔理沙口上ver,0.03')}),
                         {refused: loc})
        ops = (op, Op('return', 1, at), Op('catch', None, at), Op('end-catch', None, at))
        rows = _closed_unit(replace(self.k49, ops=ops), {normal: 1, refused: 1}, True).ops
        self.assertEqual(rows[2], Op('capability-denied', refused, at))
        self.assertEqual(rows[4:6], (Op('call', Call(normal, (arg,)), at), ops[1]))

