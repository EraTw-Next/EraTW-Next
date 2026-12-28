from contextlib import redirect_stdout
from hashlib import sha256
from io import StringIO
import json
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from tools.run_mounted_trial import main, player_directory, preference_directory


class MountedPreferencesTests(unittest.TestCase):
    def test_survives_new_session_without_using_save_or_install_tree(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp).resolve()
            folder = preference_directory(home)
            self.assertEqual(folder, home / 'EraTW-Next' / 'preferences')
            (folder / 'next-scroll.cfg').write_text('rate=72', encoding='utf-8')
            self.assertEqual((preference_directory(home) / 'next-scroll.cfg').read_text(encoding='utf-8'), 'rate=72')

    def test_relative_profile_never_writes_into_running_directory(self):
        with self.assertRaises(ValueError):
            preference_directory(Path('.'))

    def test_launch_prefers_existing_portable_saves_unless_explicit(self):
        home = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        bundle = home / '安装'
        bundle.mkdir()
        self.assertEqual(player_directory(bundle, home, None), home / 'EraTW-Next/player')
        (bundle / 'n01-checkpoints').mkdir()
        self.assertEqual(player_directory(bundle, home, None), bundle)
        self.assertEqual(player_directory(bundle, home, home / '独立'), home / '独立')

    def make_bundles(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        host, content = root / 'host-bundle', root / '内容'
        host.mkdir()
        mount = content / 'mount'
        (mount / 'tables/CSV').mkdir(parents=True)
        (mount / 'tables/CSV/GAMEBASE.CSV').write_bytes(b'base')
        (mount / 'n01').mkdir()
        pack = json.dumps(dict(format='n01-native-1', compiler='n01.77', ir=66, shared=[],
                               sources=[dict(path='sample.story')], units=[dict(name='SYSTEM_TITLE')])).encode()
        (mount / 'n01/native.json').write_bytes(pack)
        stamp = dict(pack_sha256=sha256(pack).hexdigest(), host_sha256=sha256(b'host').hexdigest(),
                     engine_sha256=sha256(b'engine').hexdigest())
        for path in (host / 'candidate.json', content / 'candidate.json', mount / 'n01/receipt.json'):
            path.write_text(json.dumps(stamp), encoding='utf-8')
        return root, host, mount, ['--bundle', str(host), '--content-bundle', str(content), '--data-root', str(root / 'data')]

    def test_launch_check_reads_content_only_and_rejects_mixed_host(self):
        root, host, mount, args = self.make_bundles()
        for path, payload in [('host/.godot/mono/temp/bin/Debug/gemuera-c#.dll', b'host'),
                              ('engine/Godot_v4.7-stable_mono_win64.exe', b'engine')]:
            (host / path).parent.mkdir(parents=True)
            (host / path).write_bytes(payload)
        for item in ('watch.json', 'actors/index.json', 'scenes/index.json', 'scenes/bindings.json', 'scroll/gensokyo_map.png'):
            path = mount / 'media' / item
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b'[]' if item == 'watch.json' else b'{}')
        with self.assertRaisesRegex(ValueError, 'NextWorkbench.tscn'):
            main(args + ['--check'])
        scene = (Path(__file__).resolve().parents[1] / 'integrations/gemuera/NextWorkbench.tscn').read_bytes()
        (host / 'host/Next').mkdir()
        for route in ('Next/NextWorkbench.tscn', 'first_window.tscn', 'main.tscn'):
            (host / 'host' / route).write_bytes(scene)
        (host / 'host/project.godot').write_text(
            '[application]\nrun/main_scene="res://Next/NextWorkbench.tscn"\n', encoding='utf-8')
        for component in ('host/.godot/mono/temp/bin/Debug/gemuera-c#.deps.json',
                          'host/.godot/mono/temp/bin/Debug/gemuera-c#.runtimeconfig.json'):
            (host / component).parent.mkdir(parents=True, exist_ok=True)
            (host / component).write_bytes(b'{}')
        from unittest.mock import patch
        import errno
        with patch('tools.n01.launch.shutil.disk_usage') as volume:
            volume.return_value.free = 0
            with self.assertRaises(OSError) as full:
                main(args + ['--check'])
            self.assertEqual(full.exception.errno, errno.ENOSPC)
            self.assertFalse(list((root / 'data/n01-saves').glob('session-*')))
        sound = mount / 'sound'
        sound.mkdir()
        from unittest.mock import patch
        from tools.n01 import launch
        with patch('tools.n01.launch.prepare', wraps=launch.prepare) as prepare:
            with redirect_stdout(StringIO()) as output:
                self.assertEqual(main(args + ['--check']), 0)
            self.assertEqual(prepare.call_args.kwargs['sound_root'], sound)
        self.assertIn(str(root / 'data'), output.getvalue())
        self.assertIn('History: temporary', output.getvalue())
        with redirect_stdout(StringIO()) as opted_in:
            self.assertEqual(main(args + ['--check', '--keep-history']), 0)
        self.assertIn(str(root / 'data/history'), opted_in.getvalue())
        self.assertFalse((root / 'data/history').exists())
        self.assertFalse((host / 'host/.next-player.lock').exists())
        (mount / 'media').rename(mount / 'absent-media')
        with redirect_stdout(StringIO()):
            self.assertEqual(main(args + ['--check']), 0)
        # Run the packaged check with no checkout imports, no media and no
        # executable engine. The stub engine can only be hashed, never run.
        repo = Path(__file__).resolve().parents[1]
        stage = runpy.run_path(str(repo / ".github/release-030/package.py"))["stage_runtime_tools"]

        def put(source, relative):
            target = host / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)

        stage(repo, put)
        def packaged_check():
            return subprocess.run([sys.executable, "-I", "-S", "-B", "-c", """
import sys
from pathlib import Path
sys.path.insert(0, str(Path.cwd() / "runtime"))
from tools.run_mounted_trial import main
raise SystemExit(main(sys.argv[1:]))
""", *args, "--check"], cwd=host, capture_output=True, timeout=25)

        checked = packaged_check()
        self.assertEqual(checked.returncode, 0, checked.stderr)
        self.assertIn(b"History: temporary", checked.stdout)
        self.assertFalse((host / 'host/.next-player.lock').exists())
        (host / 'host/main.tscn').write_bytes(b'bad scene')
        rejected = packaged_check()
        self.assertNotEqual(rejected.returncode, 0)
        self.assertIn(b"alias", rejected.stderr)
        with self.assertRaisesRegex(ValueError, 'alias'):
            main(args + ['--check'])
        (host / 'host/main.tscn').write_bytes(scene)
        blocked = root / 'data/n01-checkpoints'
        blocked.write_bytes(b'preserve')
        with self.assertRaisesRegex(ValueError, '不是目录'):
            main(args + ['--check'])
        self.assertEqual(blocked.read_bytes(), b'preserve')
        (mount.parent / 'candidate.json').write_text('{"host_sha256":"wrong"}', encoding='utf-8')
        with self.assertRaisesRegex(ValueError, 'Incompatible'):
            main(args + ['--check'])

    def test_paired_pack_requires_matching_explicit_receipt(self):
        from unittest.mock import patch
        root, host, mount, args = self.make_bundles()
        (root / "data/n01-saves").mkdir(parents=True)
        selected = mount.parent / "candidate.json"
        receipt = mount / "n01/receipt.json"
        original = json.loads(selected.read_text(encoding="utf-8"))
        paired = dict(original, pack_format="n01-kojo-pair-1")
        selected.write_text(json.dumps(paired), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "pack format mismatch"):
            main(args + ["--list-recovery"])
        receipt.write_text(json.dumps(paired), encoding="utf-8")
        with patch("tools.n01.launch.recovery_sources", return_value=[]) as sources:
            with redirect_stdout(StringIO()):
                self.assertEqual(main(args + ["--list-recovery"]), 0)
            self.assertEqual(sources.call_args.kwargs, {"kojo_pair_sha256": original["pack_sha256"]})

    def test_launch_recover_exports_into_fresh_profile_without_engine(self):
        from tools.n01 import launch
        root, _, mount, args = self.make_bundles()
        game, pack = mount / 'tables', mount / 'n01/native.json'
        with launch.prepare(game, pack, root / 'data/n01-saves') as session:
            (session.game / 'save04.sav').write_bytes(b'preserve')
            session.publish()
            pointer = session.vault / 'current'
            original = pointer.read_bytes()
        target = root / '恢复副本'
        with self.assertRaisesRegex(ValueError, 'above n01-saves'):
            main(args[:-1] + [str(root / 'data/n01-saves'), '--list-recovery'])
        self.assertFalse((root / 'data/n01-saves/n01-saves').exists())
        with redirect_stdout(StringIO()) as report:
            main(args + ['--list-recovery'])
        listing = json.loads(report.getvalue())
        source, = listing['sources']
        self.assertEqual(listing['checkpoints'], str(root / 'data/n01-checkpoints'))
        self.assertTrue(source['current'])
        self.assertEqual(source['size_bytes'], len(b'preserve'))
        self.assertTrue(source['modified_utc'].endswith('Z'))
        restore = args + ['--recover', source['id'], '--recover-to', str(target)]
        with redirect_stdout(StringIO()):
            self.assertEqual(main(restore), 0)
        with launch.prepare(game, pack, target / 'n01-saves') as fresh:
            self.assertEqual((fresh.game / 'save04.sav').read_bytes(), b'preserve')
        with self.assertRaises(FileExistsError):
            main(restore)
        self.assertEqual(pointer.read_bytes(), original)
