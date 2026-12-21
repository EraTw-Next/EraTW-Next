"""One synthetic offline composition, isolated native vaults, no host or player files."""
from contextlib import redirect_stdout
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.n01 import launch, rule_profile
from tools.n01.batch import Profile
from tools.n01.pack import compile_pack


class RuleProfileTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            author, base, output = root / 'author', root / 'base.json', root / 'profile'
            author.mkdir()
            (author / 'main.erb').write_bytes(b'@SYSTEM_TITLE\nBEGIN FIRST\n@EVENTFIRST\nPRINTL original\n')
            (author / 'schema.erh').write_bytes(b'#DIM SAVEDATA Ledger, 2\n')
            cls.original = compile_pack(author, profile=Profile.native_rules())
            cls.base_id = sha256(cls.original).hexdigest()
            base.write_bytes(cls.original)
            args = ['build', '--source', str(author), '--base', str(base), '--output', str(output)]
            for key, requires in (('a', {'demo.z': '1'}), ('z', {})):
                package = root / key
                package.mkdir()
                fn = 'MOD_' + key.upper()
                manifest = dict(schema=1, id='demo.' + key, version='1', name='Demo', kind='rules',
                                save_binding='required', requires=requires, conflicts=[], load_after=[],
                                capabilities=['rules.lifecycle'], entry={'lifecycle': {'EVENTFIRST': fn}})
                (package / 'manifest.json').write_bytes(json.dumps(manifest).encode())
                (package / 'rules.erb').write_bytes(f'@{fn}\nPRINTL hello\n'.encode())
                args.extend(['--package', str(package)])
            with redirect_stdout(StringIO()) as stdout:
                rule_profile.main(args)
            cls.approval = stdout.getvalue().strip()
            cls.receipt = (output / 'receipt.json').read_bytes()
            cls.merged = (output / 'native.json').read_bytes()
            cls.after = base.read_bytes()

    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        root = Path(folder.name).resolve()
        self.base, self.profile = root / 'base.json', root / 'profile'
        self.base.write_bytes(self.original)
        self.profile.mkdir()
        (self.profile / 'receipt.json').write_bytes(self.receipt)
        (self.profile / 'native.json').write_bytes(self.merged)
        self.game, self.data, self.output = root / 'game', root / 'player', root / 'copy'
        self.csv = self.game / 'CSV/GAMEBASE.CSV'
        self.csv.parent.mkdir(parents=True)
        self.csv.write_bytes(b'original')
        self.store = self.data / 'n01-saves'

    def save(self, data):
        with launch.prepare(self.game, self.base, self.store) as session:
            (session.game / 'save00.sav').write_bytes(data)
            session.publish()
            self.vault = session.vault
            return (self.vault / 'current').read_text(encoding='ascii')

    def export(self, generation, approval):
        return rule_profile.migrate(self.game, self.base, self.data, generation, self.output,
                                    from_id=self.base_id, to_profile=self.profile, to_id=approval)

    def test_batch_receipt_and_frozen_selection(self):
        self.assertEqual(self.after, self.original)
        self.assertEqual(self.approval, sha256(self.receipt).hexdigest())
        rules = json.loads(self.receipt)['rules']
        self.assertEqual([(r['id'], r['version']) for r in rules], [('demo.z', '1'), ('demo.a', '1')])
        with rule_profile.selected(self.profile, self.approval, self.base, expected_base=self.base_id) as pack:
            (self.profile / 'native.json').write_bytes(b'damaged')
            self.assertEqual(pack.read_bytes(), self.merged)
            with launch.prepare(self.game, pack, self.store) as session:
                session.verify()
                self.assertEqual(session.env['ERATW_N01_SHA256'], sha256(self.merged).hexdigest())
        self.assertFalse(pack.exists())
        with self.assertRaises(ValueError), rule_profile.selected(self.profile, self.approval, self.base):
            self.fail('Damaged profile admitted')

    def test_launcher_selection_and_disable(self):
        from tools.run_mounted_trial import main
        root = self.base.parent / 'bundle'
        mount = root / 'mount'
        (mount / 'n01').mkdir(parents=True)
        self.game.rename(mount / 'tables')
        self.game = mount / 'tables'
        (mount / 'n01/native.json').write_bytes(self.original)
        for path in (root / 'candidate.json', mount / 'n01/receipt.json'):
            path.write_text(json.dumps({'pack_sha256': self.base_id}), encoding='utf-8')
        generation = self.save(b'original')
        args = ['--bundle', str(root), '--data-root', str(self.data), '--list-recovery']
        with redirect_stdout(StringIO()) as scoped:
            main(args + ['--rule-profile', str(self.profile), '--approve-rules', self.approval])
        self.assertEqual(json.loads(scoped.getvalue())['sources'], [])
        with redirect_stdout(StringIO()) as bare:
            main(args)
        self.assertEqual([v['id'] for v in json.loads(bare.getvalue())['sources']], [generation])

    def test_reject_unapproved_or_swapped_base(self):
        with self.assertRaises(ValueError), rule_profile.selected(self.profile, self.base_id, self.base):
            self.fail('Base ID used as approval')
        with self.assertRaises(ValueError), rule_profile.selected(
                self.profile, self.approval, self.base, expected_base='0' * 64):
            self.fail('Ignored launcher pin')
        self.base.write_bytes(self.original + b' ')
        with self.assertRaises(ValueError), rule_profile.selected(self.profile, self.approval, self.base):
            self.fail('Profile used with a different base')

    def test_export_exact_generation_and_return_to_original(self):
        first = self.save(b'first')
        latest = self.save(b'latest')
        migrated = self.export(first, self.approval)
        self.assertNotEqual(first, migrated)
        self.assertEqual([p.name for p in self.output.iterdir()], ['n01-saves'])
        with rule_profile.selected(self.profile, self.approval, self.base) as pack:
            self.assertEqual(launch.recovery_sources(self.game, pack, self.store), [])
            with launch.prepare(self.game, pack, self.output / 'n01-saves') as copy:
                self.assertNotEqual(copy.vault.name, self.vault.name)
                self.assertEqual((copy.game / 'save00.sav').read_bytes(), b'first')
                self.assertEqual((copy.vault / 'current').read_text(encoding='ascii'), migrated)
        with launch.prepare(self.game, self.base, self.store) as original:
            self.assertEqual((original.game / 'save00.sav').read_bytes(), b'latest')
        self.assertEqual({r['id'] for r in launch.recovery_sources(self.game, self.base, self.store)},
                         {first, latest})
        with self.assertRaises(ValueError):
            self.export(latest, self.approval)
        self.assertEqual(launch._restore(copy.vault), {'save00.sav': b'first'})

    def test_pack_bound_mod_save_cannot_migrate(self):
        # Match ModStateStore.Pack: prefix, native slot, module payload,
        # little-endian payload length, digest, suffix.
        magic = b'ETNMOD01'
        payload = json.dumps([dict(Id='demo.mod', Version='1:1:' + self.base_id, Values={})],
                             separators=(',', ':')).encode()
        marked = magic + b'native' + payload + len(payload).to_bytes(4, 'little')
        for raw in (marked + sha256(marked).digest() + magic, magic + b'damaged', b'damaged' + magic):
            with self.subTest(raw=raw):
                generation = self.save(raw)
                with self.assertRaisesRegex(ValueError, 'Pack-bound Mod save'):
                    self.export(generation, self.approval)
                self.assertFalse(self.output.exists())
                self.assertEqual(launch._restore(self.vault), {'save00.sav': raw})
                self.assertEqual((self.vault / 'current').read_text(encoding='ascii'), generation)

    def test_even_repinned_changed_storage_is_not_migratable(self):
        generation = self.save(b'keep')
        packet = json.loads(self.merged)
        packet['shared'][0]['size'] += 1
        changed = json.dumps(packet).encode()
        (self.profile / 'native.json').write_bytes(changed)
        receipt = self.receipt.replace(sha256(self.merged).hexdigest().encode(), sha256(changed).hexdigest().encode())
        (self.profile / 'receipt.json').write_bytes(receipt)
        with self.assertRaisesRegex(ValueError, 'layout'):
            self.export(generation, sha256(receipt).hexdigest())
        self.assertFalse(self.output.exists())
        self.assertEqual(launch._restore(self.vault), {'save00.sav': b'keep'})

    def test_refuse_foreign_csv_or_damaged_generation_without_repair(self):
        generation = self.save(b'keep')
        self.csv.write_bytes(b'other')
        with self.assertRaises(ValueError):
            self.export(generation, self.approval)
        self.csv.write_bytes(b'original')
        slot = self.vault / generation / 'save00.sav'
        slot.write_bytes(b'corrupt')
        with self.assertRaises(ValueError):
            self.export(generation, self.approval)
        self.assertEqual(slot.read_bytes(), b'corrupt')
        self.assertEqual((self.vault / 'current').read_text(encoding='ascii'), generation)
        self.assertFalse(self.output.exists())
