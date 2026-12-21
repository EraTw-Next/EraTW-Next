"""Synthetic ERB only: inspect the actual N01 compiler's native packet."""
from dataclasses import replace
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.n01.batch import Profile
from tools.n01.pack import compile_pack
from tools.n01.rule_pack import compile_rules


_BASE = b'''@SYSTEM_TITLE
CALL OPTION
BEGIN FIRST
@EVENTFIRST
PRINTL original start
@OPTION
INPUT
SELECTCASE RESULT
CASE 0 TO 90
PRINTL existing
CASE 91
CALL OPTION_DLC
CASE 200
INPUT
SELECTCASE RESULT
CASE 801
PRINTL nested
ENDSELECT
CASEELSE
PRINTL other
ENDSELECT
@OPTION_DLC
PRINTL native
@EVENTSHOP
PRINTL original shop
'''
_RULES = b'''@MOD_VISIT
LOCAL = 2
LOCAL += 1
IF LOCAL >= 3
PRINTVL LOCAL
ELSE
PRINTL closed
ENDIF
@MOD_SHOP
PRINTL shop
@MOD_START
PRINTL start
'''


def _package(root, name, entry, capabilities, rules, **fields):
    root.mkdir()
    manifest = dict(schema=1, id=name, version='1', name='Demo', kind='rules', save_binding='required',
                    requires={}, conflicts=[], load_after=[], capabilities=capabilities, entry=entry)
    manifest.update(fields)
    (root / 'manifest.json').write_bytes(json.dumps(manifest).encode())
    (root / 'rules.erb').write_bytes(rules)
    return root


class RulePackTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.source = self.root / 'author'
        self.source.mkdir()
        (self.source / 'main.erb').write_bytes(_BASE)
        (self.source / 'schema.erh').write_bytes(b'#DIM SAVEDATA Ledger, 2\n')
        self.base = compile_pack(self.source, profile=Profile.native_rules())
        self.entry = dict(commands=[dict(number=801, label='Visit', function='MOD_VISIT')],
                          events={'EVENTSHOP': 'MOD_SHOP'}, lifecycle={'EVENTFIRST': 'MOD_START'})
        self.caps = ['rules.command', 'rules.event', 'rules.lifecycle']

    def test_native_dispatch(self):
        mod = _package(self.root / 'first', 'test.a', self.entry, self.caps, _RULES, requires={'test.z': '1'})
        peer = _package(self.root / 'second', 'test.z', {'lifecycle': {'EVENTFIRST': 'MOD_PRE',
                                                                      'EVENTLOAD': 'MOD_PRE'}},
                        ['rules.lifecycle'], b'@MOD_PRE\nPRINTL ready\n')
        data, records = compile_rules(self.source, self.base, [mod, peer])
        self.assertEqual([r['id'] for r in records], ['test.z', 'test.a'])
        for r in records:
            self.assertEqual(set(r), {'id', 'version', 'digest'})
            self.assertRegex(r['digest'], r'^[0-9a-f]{64}$')
        packet = json.loads(data)
        self.assertEqual(packet['shared'], json.loads(self.base)['shared'])
        self.assertEqual((self.source / 'main.erb').read_bytes(), _BASE)
        units = packet['units']
        by_name = {u['name']: u for u in units}

        def target(op):
            self.assertEqual(op['kind'], 'call')
            return units[op['value']['target']]['name']

        ops = by_name['OPTION']['ops']
        button, = [op['value'] for op in ops if op['kind'] == 'button']
        self.assertEqual((button['value'], button['text']['text']), (801, '[801] Visit'))
        self.assertEqual([op['kind'] for op in ops[:5]], ['button', 'text', 'newline', 'input-int', 'select'])
        arm = next(i for i, op in enumerate(ops) if op['kind'] == 'case' and op['value'] == [801])
        self.assertEqual(target(ops[arm + 1]), 'MOD_VISIT')
        self.assertEqual(ops[arm + 2]['value'], [91])
        self.assertEqual(target(ops[arm + 3]), 'OPTION_DLC')
        visit = by_name['MOD_VISIT']
        self.assertNotEqual(visit['source'], by_name['OPTION']['source'])
        self.assertEqual([op['kind'] for op in visit['ops']],
                         ['store', 'store', 'if', 'print-values-line', 'else', 'text', 'newline', 'end', 'return'])
        self.assertEqual(visit['ops'][-1]['value'], dict(type='Slot', bank='RESULT', indices=[0]))
        for event, expected in [('EVENTFIRST', ['MOD_PRE', 'MOD_START']), ('EVENTSHOP', ['MOD_SHOP']),
                                ('EVENTLOAD', ['MOD_PRE'])]:
            self.assertEqual([target(op) for op in by_name[event]['ops'][:len(expected)]], expected)
        self.assertEqual(by_name['EVENTFIRST']['ops'][2]['value'], 'original start')
        self.assertEqual(by_name['EVENTSHOP']['ops'][1]['value'], 'original shop')

    def test_manifest_identity(self):
        profile = replace(Profile.native_rules(), load_order='emuera-sorted-v1')
        base = compile_pack(self.source, profile=profile)
        mod = _package(self.root / 'other', 'demo.one', self.entry, self.caps, _RULES)
        one, before = compile_rules(self.source, base, [mod])
        path = mod / 'manifest.json'
        manifest = json.loads(path.read_bytes())
        manifest['version'] = '2'
        path.write_bytes(json.dumps(manifest).encode())
        two, after = compile_rules(self.source, base, [mod])
        a, b = json.loads(one), json.loads(two)
        self.assertNotEqual(before[0]['digest'], after[0]['digest'])
        self.assertNotEqual(a['sources'][-1]['digest'], b['sources'][-1]['digest'])
        self.assertEqual(a['units'], b['units'])
        self.assertEqual(a['engineOrder']['files'], json.loads(base)['engineOrder']['files'] + [len(a['sources']) - 1])

    def test_occupied_number(self):
        self.entry['commands'][0]['number'] = 42
        mod = _package(self.root / 'occupied', 'demo.two', self.entry, self.caps, _RULES)
        with self.assertRaisesRegex(ValueError, 'occupied'):
            compile_rules(self.source, self.base, [mod])

    def test_unsafe_body(self):
        mod = _package(self.root / 'unsafe', 'demo.three', self.entry, self.caps, _RULES + b'CALL OPTION\n')
        with self.assertRaisesRegex(ValueError, 'unsupported statement'):
            compile_rules(self.source, self.base, [mod])

    def test_missing_dependency(self):
        mod = _package(self.root / 'missing', 'demo.four', self.entry, self.caps, _RULES, requires={'demo.x': '2'})
        with self.assertRaisesRegex(ValueError, 'dependency'):
            compile_rules(self.source, self.base, [mod])

    def test_counter_filter(self):
        from tools.n01.rule_profile import build, selected
        (self.source / 'schema.erh').write_bytes(b'#DIM GLOBAL SAVEDATA CCOM_FILTER, 150\n#DEFINE CCOM_MAXNUM 150\n')
        fixture = _BASE.replace(b'CASE 200', b'[IF_DEBUG]\nCASE 97\n\tTRYCALL SET_OPTION_COOKING\n[ENDIF]\nCASE 200')
        fixture += b'''@OPTION_COUNTER_FILTER
LOADGLOBAL
INPUT
SELECTCASE RESULT
CASE 0 TO CCOM_MAXNUM
CCOM_FILTER:RESULT = !(CCOM_FILTER:RESULT)
CASE 999
SAVEGLOBAL
ENDSELECT
@EVENT_COUNTER
SIF CCOM_FILTER:LOCAL
RETURN 1
RETURN 0
'''
        source = self.source / 'main.erb'
        source.write_bytes(fixture)
        base, out = self.root / 'native.json', self.root / 'repaired'
        profile = replace(Profile.native_rules(), load_order='emuera-sorted-v1')
        base.write_bytes(compile_pack(self.source, profile=profile))
        approval = build(self.source, base, [], out, counter_filter=True)
        with selected(out, approval, base) as pack:
            units = json.loads(pack.read_bytes())['units']
        menu = next(u['ops'] for u in units if u['name'] == 'OPTION')
        case, = [i for i, op in enumerate(menu) if op['kind'] == 'case' and
                 op['value'] == [{'type': 'DebugCase', 'value': 97}]]
        bridge = units[menu[case + 1]['value']['target']]
        self.assertEqual(bridge['name'], 'MOD_COUNTER_FILTER')
        handler = units[bridge['ops'][0]['value']['target']]
        self.assertEqual(handler['name'], 'OPTION_COUNTER_FILTER')
        self.assertEqual(handler['ops'][3]['value'], [dict(type='Inclusive', low=0, high=149)])
        self.assertEqual(source.read_bytes(), fixture)
        with self.assertRaises(ValueError):
            compile_rules(self.source, self.base, [], counter_filter=True)
        # A debug branch in the nested CASE 200 prompt does not own the main menu.
        start, stop = fixture.index(b'[IF_DEBUG]'), fixture.index(b'CASE 200')
        nested = fixture[:start] + fixture[stop:].replace(b'ENDSELECT', fixture[start:stop] + b'ENDSELECT', 1)
        source.write_bytes(nested)
        nested_base = compile_pack(self.source, profile=profile)
        with self.assertRaisesRegex(ValueError, 'direct debug 97'):
            compile_rules(self.source, nested_base, [], counter_filter=True)

    def test_verified_source_tables(self):
        from tools.n01.launch import _check_tables
        files = {'CSV/Chara/Chara0.csv': b'NO,0\n', 'resources/portrait/Face.csv': b'Face,1\n',
                 'ERB/author/Face.csv': b'Face,2\n'}
        for path, raw in files.items():
            item = self.source / path
            item.parent.mkdir(parents=True, exist_ok=True)
            item.write_bytes(raw)
        profile = replace(Profile.native_rules(), load_order='emuera-sorted-v1')
        base = compile_pack(self.source, profile=profile)
        mod = _package(self.root / 'tables', 'test.tables', self.entry, self.caps, _RULES)
        data, _ = compile_rules(self.source, base, [mod])
        sources = json.loads(data)['sources']
        _check_tables(sources, {'Chara/Chara0.csv': files['CSV/Chara/Chara0.csv']})
        for index, source in enumerate(json.loads(base)['sources']):
            if source['path'] in files:
                self.assertEqual(sources[index], source)
        bad = self.source / 'CSV/other/Face.csv'
        bad.parent.mkdir()
        bad.write_bytes(b'Face,3\n')
        with self.assertRaisesRegex(ValueError, 'expected CSV'):
            compile_pack(self.source, profile=profile)

    def test_source_mismatch(self):
        mod = _package(self.root / 'changed', 'demo.five', self.entry, self.caps, _RULES)
        (self.source / 'main.erb').write_bytes(_BASE + b'; changed\n')
        with self.assertRaisesRegex(ValueError, 'digest mismatch'):
            compile_rules(self.source, self.base, [mod])
