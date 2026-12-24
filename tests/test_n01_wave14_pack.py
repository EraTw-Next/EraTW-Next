import json
import unittest
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory

from tests.n01_proof import declared_line
from tools.n01.batch import Profile, Session
from tools.n01.pack import _pack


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
        root, paint, blend, copy = json.loads(_pack(build))['units']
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
        packet = json.loads(_pack(build))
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
