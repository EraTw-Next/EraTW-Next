"""F10: ordered integer list stores."""
import unittest

from tests.test_n01_f09_arrays import build, unit
from tools.n01.terms import Expr, Slot


class OrderedIntegerListTests(unittest.TestCase):
    ROWS = (
        ('toint pair', 'LOCAL:1 = TOINT(LOCALS:1), TOINT(LOCALS:2)', 'LOCAL', (1,), 2),
        ('arithmetic pair', 'RESULT = LOCAL - 6, LOCAL:1 - 6', 'RESULT', (0,), 2),
    )

    def test_integer_lists(self):
        for label, source, bank, indices, count in self.ROWS:
            with self.subTest(label=label):
                result = build({'a.erb': '@SYSTEM_TITLE\n' + source + '\nRETURN\n'})
                target = unit(result)
                self.assertFalse(target.issues, target.issues)
                stores = [op for op in target.ops if op.kind == 'integer-list-store']
                self.assertEqual(len(stores), 1, [op.kind for op in target.ops])
                dest, values = stores[0].value
                self.assertEqual((dest.bank, dest.indices), (bank, indices))
                self.assertEqual(len(values), count)
                for offset, value in enumerate(values):
                    if bank == 'LOCAL':
                        self.assertEqual(value.name, 'TOINT')
                        argument, = value.args
                        self.assertEqual((argument.bank, argument.indices), ('LOCALS', (offset + 1,)))
                    else:
                        self.assertIsInstance(value, Expr)
                        self.assertEqual(value.op, '-')
                        self.assertEqual(value.args, (Slot('LOCAL', (offset,)), 6))

        with self.subTest(label='past end of private array'):
            result = build({'a.erb': '@SYSTEM_TITLE\n#DIM RoomCells,2\nRoomCells:1 = 1, 2\nRETURN\n'})
            self.assertTrue(unit(result).issues)

    def test_private_matrix_rows_use_declared_capacity(self):
        result = build({'a.erb':
                        '@SYSTEM_TITLE\n#DIM DYNAMIC CN_CM,5,5\n'
                        'CN_CM:0:0 = 256, 0, 0, 0, 0\n'
                        'CN_CM:1:0 = LOCAL - 6, LOCAL:1 - 6\nRETURN\n'})
        target = unit(result)
        self.assertFalse(target.issues, target.issues)
        stores = [op for op in target.ops if op.kind == 'integer-list-store']
        self.assertEqual(len(stores), 2)
        self.assertEqual(stores[0].value,
                         (Slot('CN_CM', (0, 0)), (256, 0, 0, 0, 0)))
        self.assertEqual(stores[1].value[0], Slot('CN_CM', (1, 0)))
        self.assertEqual(stores[1].value[1],
                         (Expr('-', (Slot('LOCAL', (0,)), 6)),
                          Expr('-', (Slot('LOCAL', (1,)), 6))))

        overflow = build({'a.erb':
                          '@SYSTEM_TITLE\n#DIM DYNAMIC CN_CM,5,5\n'
                          'CN_CM:0:0 = 1, 2, 3, 4, 5, 6\nRETURN\n'})
        self.assertIn('integer-list', {issue.code for issue in unit(overflow).issues})
