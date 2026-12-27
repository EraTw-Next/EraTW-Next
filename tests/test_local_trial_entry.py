import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tools.stage_local_trial import stage


class LocalTrialEntryTests(unittest.TestCase):
    def setUp(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        host, game, engine = (root / name for name in ("host", "game", "engine"))
        self.copy = root / "copy [1] !"
        for name in (".godot/imported", ".godot/mono/temp/bin/Debug", "Scripts/GodotHost",
                     "Next", "assets", "src", "addons"):
            (host / name).mkdir(parents=True, exist_ok=True)
        for name in ("main.jpg", "main.jpg.import", "config.toml", "config.toml.import",
                     ".next-overlay.json", ".godot/uid_cache.bin", ".godot/global_script_class_cache.cfg",
                     ".godot/mono/temp/bin/Debug/gemuera-c#.dll", "Next/NextWorkbench.cs",
                     "Scripts/GodotHost/AppBootstrap.cs", "Scripts/GodotHost/PlatformGateway.cs"):
            (host / name).write_bytes(b"fixture")
        scene = Path(__file__).resolve().parents[1] / "integrations/gemuera/NextWorkbench.tscn"
        for name in ("Next/NextWorkbench.tscn", "main.tscn", "first_window.tscn"):
            shutil.copyfile(scene, host / name)
        (host / "project.godot").write_text('[application]\nrun/main_scene="res://Next/NextWorkbench.tscn"\n')
        (game / "CSV").mkdir(parents=True)
        (game / "CSV/GameBase.csv").touch()
        (game / "setting.json").write_bytes(b"{}")
        (engine / "GodotSharp/Api/Debug").mkdir(parents=True)
        for name in ("GodotSharp.dll", "GodotPlugins.dll", "GodotPlugins.runtimeconfig.json"):
            (engine / "GodotSharp/Api/Debug" / name).write_bytes(b"engine")
        for name in ("gemuera-c#.deps.json", "gemuera-c#.runtimeconfig.json", "GodotSharp.dll",
                     "GEmuera.Core.dll", "EraTW.Next.KojoCore.dll"):
            (host / ".godot/mono/temp/bin/Debug" / name).write_bytes(b"host")
        self.sources = host, game, engine
        exe = engine / "Godot_v4.7-stable_mono_win64.exe"
        exe.write_text('#!/bin/sh\nprintf "%s\\n" "$@" > args.txt\nexit 17\n')
        exe.chmod(0o755)
        stage(host, game, engine, self.copy, "14251d6")
        self.script = self.copy / "Start-LocalTrial.ps1"

    def test_missing_runtime_rejected_before_copy(self):
        host, _, engine = self.sources
        dest = self.copy.parent / "incomplete"
        for component in (host / ".godot/mono/temp/bin/Debug/GEmuera.Core.dll",
                          engine / "GodotSharp/Api/Debug/GodotPlugins.dll"):
            with self.subTest(component=component):
                original = component.read_bytes()
                component.unlink()
                with self.assertRaisesRegex(ValueError, "runtime component"):
                    stage(*self.sources, dest, "14251d6")
                self.assertFalse(dest.exists())
                component.write_bytes(original)

    def test_only_checked_launcher(self):
        cmd = (self.copy / "Play.cmd").read_text()
        self.assertIn("Start-LocalTrial.ps1", cmd)
        self.assertNotIn("Godot_", cmd)
        script = self.script.read_text()
        self.assertNotIn("@@", script)
        self.assertIn("res://Next/NextWorkbench.tscn", script)
        self.assertLess(script.index("Get-FileHash"), script.index("& $engine"))

    @unittest.skipUnless(shutil.which("pwsh") and os.name == "posix", "Linux PowerShell fixture")
    def test_each_launch_rechecks_before_engine_or_profile(self):
        def run(*args):
            return subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-File", str(self.script), *args],
                                  capture_output=True, text=True, timeout=30)

        result = run("-CheckOnly")
        self.assertEqual(result.returncode, 0, result.stderr)
        for name in ("host/project.godot", "host/main.tscn", "host/Next/NextWorkbench.tscn",
                     "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll", "host/override.cfg",
                     "host/.godot/mono/temp/bin/Debug/GEmuera.Core.dll",
                     "host/.godot/mono/temp/bin/Debug/gemuera-c#.deps.json",
                     "engine/GodotSharp/Api/Debug/GodotPlugins.dll",
                     "host/project.binary", "host/Next/NextWorkbench.cs.remap",
                     "engine/Godot_v4.7-stable_mono_win64.pck"):
            with self.subTest(name=name):
                path = self.copy / name
                original = path.read_bytes() if path.exists() else None
                path.write_bytes(b"changed")
                try:
                    rejected = run()
                    self.assertNotEqual(rejected.returncode, 0)
                    self.assertIn(path.name, rejected.stderr)
                    self.assertFalse((self.copy / "profile").exists())
                    self.assertFalse((self.copy / "args.txt").exists())
                finally:
                    if original is None:
                        path.unlink()
                    else:
                        path.write_bytes(original)
        result = run()
        self.assertEqual(result.returncode, 17, result.stderr)
        self.assertEqual((self.copy / "args.txt").read_text().splitlines(), [
            "--path", str(self.copy / "host"), "res://Next/NextWorkbench.tscn", "--",
            "--game-root=" + str(self.copy / "game"), "--next-content-checkpoints"])
