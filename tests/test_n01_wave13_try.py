import unittest
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory

from tests.n01_proof import declared_line, readback, row_semantics
from tests.n01_linked import linked_public_package, public_inventory, run_frame_packages
from tools.n01.batch import Profile, Session
from tools.n01.binary_pack import full_layout
from tools.n01.binary_verify import verify_package
from tools.n01.pack import _pack, _rule_proof


class OrderedCallTests(unittest.TestCase):
    def build(self, body, header=None):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / 'test.erb').write_bytes(b'@SYSTEM_TITLE\n' + body)
            if header is not None:
                (root / 'vars.erh').write_bytes(header)
            profile = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')
            return Session().build(root, profile, native=True)

    def test_static_try_preserves_missing_target_and_terms(self):
        build = self.build(b'TRYCALL Absent(TARGET)\nTRYJUMP Other\nRETURN\n')
        verify_package(_pack(build), native=True, tables=())
        packet = _rule_proof(build)
        first, second, _ = packet['units'][0]['ops']
        self.assertEqual((first['kind'], first['exact_target'], first['value']['target']), ('trycall', 'Absent', None))
        self.assertEqual(first['value']['args'][0]['bank'], 'TARGET')
        self.assertEqual((second['kind'], second['value']['target']), ('tryjump', None))
        self.assertIn('TARGET', build.draft('test.erb'))

    def test_absent_static_targets_do_not_sample_faulting_actuals(self):
        raw = (b'@SYSTEM_TITLE\nRESULT = 19\nTRYCALL Missing(10 / LOCAL)\n'
               b'TRYJUMP Other(TARGET)\nRETURN RESULT\n')
        with TemporaryDirectory() as folder:
            root = Path(folder)
            package = linked_public_package(root, raw)
            grants, (result,) = run_frame_packages(root, [package])
        self.assertEqual(result, dict(State=2, Code='OK', Scalar=19, Text=''))
        self.assertEqual(set(grants[0]), {'RESULT', 'write.RESULT'})

    def test_filtered_declaration_is_not_a_proven_miss(self):
        with TemporaryDirectory() as folder:
            inv = public_inventory(Path(folder), b'@SYSTEM_TITLE\nTRYCALL Other(19)\nRETURN\n@Other(ARG)\nRETURN\n')
            # Removing the known callee after binding must not turn a call into a miss.
            inv = replace(inv, units=inv.units[:1])
            data, metrics, _ = full_layout(inv, {'op': {}})
            self.assertIsNone(data)
            self.assertEqual(metrics['unitFailures'], {'SPEC_CONFLICT: missing static target other': 1})

    def test_required_missing_target_is_still_an_error(self):
        build = self.build(b'CALL Absent(TARGET)\nRETURN\n')
        self.assertEqual(build.files['test.erb'][0].issues[0].code, 'unresolved-call')

    def test_method_in_runtime_domain_stays_registered(self):
        body = (b'TRYCALLFORM Probe{LOCAL}(ARG)\nRETURN\n'
                b'@Probe1()\n#FUNCTION\nRETURNF 0\n@Probe2(ARG)\nRETURN\n')
        units = _rule_proof(self.build(body))['units']
        with TemporaryDirectory() as folder:
            linked_public_package(Path(folder), b'@SYSTEM_TITLE\n' + body)
        self.assertEqual(units[0]['ops'][0]['kind'], 'try-form-args')
        self.assertEqual((units[1]['name'], units[1]['returns']), ('Probe1', 'int'))
        self.assertEqual(units[2]['name'], 'Probe2')

    def test_shared_defaults_and_proof(self):
        header = b'#DIMS Palette,3 = "sky,blue", "x\\ny"\n#DIMS CONST Tones = "a", "b"\n'
        build = self.build(b'PRINTFORML %Palette:0% %Tones:1%\nRETURN\n', header)
        rows = _rule_proof(build)['shared']
        with self.assertRaisesRegex(ValueError, 'no trusted storage layout'):
            _pack(build)
        self.assertEqual(rows[0]['initial_strings'], ('sky,blue', 'x\ny'))
        self.assertEqual(rows[1]['const_strings'], ('a', 'b'))
        self.assertTrue(build.symbols.readonly_integer('tones'))
        self.assertFalse(build.symbols.readonly_integer('palette'))
        self.assertEqual(self.build(b'RETURN\n', build.shared_header().encode()).shared_header(), build.shared_header())
        for line, row in zip(header.decode().splitlines(), rows, strict=True):
            declared_line(line, row, {})
            self.assertEqual(row_semantics(row), readback(build.symbols, build.symbols.shared[row['name']]))
        with self.assertRaises(ValueError):
            declared_line(header.decode().splitlines()[1], dict(rows[1], const_strings=['a', 'changed']), {})

    def test_matrix_draw_round_trip(self):
        body = (b'#DIM MATRIX,5,5\n#DIM GID\n#DIM WIDTHV\nVARSET MATRIX\n'
                b'GCREATE GID, WIDTHV, 5\nGDRAWSPRITE GID, "sprite", 0, 0, 5, 5, MATRIX:0:0\nRETURN\n')
        build = self.build(body)
        self.assertIn('MATRIX:0:0', build.draft('test.erb'))
        with TemporaryDirectory() as folder:
            _, _, grants = linked_public_package(Path(folder), b'@SYSTEM_TITLE\n' + body)
        self.assertIn('gfx.gdraw-sprite.isiiiim', {g.name for g in grants})
        ops = _rule_proof(build)['units'][0]['ops']
        self.assertEqual(ops[2]['value'][6]['indices'], [0, 0])
