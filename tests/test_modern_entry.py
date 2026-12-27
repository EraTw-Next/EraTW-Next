"""All scene entrypoints must lead to the same modern shell without a native view."""
from pathlib import Path
import re
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from tools.modern_entry import verify_modern_entries
from tools.run_player import build_host
from tools.run_mounted_trial import mounted_presentation

ROOT = Path(__file__).resolve().parents[1]
OVERLAY = ROOT / "integrations/gemuera"


class ModernEntryTest(unittest.TestCase):
    def test_scene(self):
        source = (ROOT / "tools/compose_gemuera.py").read_text(encoding="utf8")
        for path in ("project.godot", "first_window.tscn", "main.tscn"):
            self.assertIn(f'"{path}"', source)
        self.assertIn('run/main_scene="res://Next/NextWorkbench.tscn"', source)
        self.assertNotIn("NextLaunchWorkbench", source)
        self.assertFalse((OVERLAY / "FirstWindow.Next.cs").exists())

    def test_no_visual_host(self):
        views = list(OVERLAY.rglob("*.cs"))
        self.assertTrue(views)
        for file in views:
            code = file.read_text(encoding="utf8")
            for forbidden in ('"res://main.tscn"', '"res://first_window.tscn"', "new NextNativeSurface",
                              "new EmueraContent(", "new FirstWindow(", "BuildLauncherUi("):
                self.assertFalse(forbidden in code, f"{file.name} may not start {forbidden}")

    def test_presentation_command_boundary(self):
        # Catch accidental direct host calls in new controls and partials.
        proxy = OVERLAY / "NextWorkbench.CommandProxy.cs"
        views = [*OVERLAY.glob("NextWorkbench*.cs"), *(OVERLAY / "ModernUI").rglob("*.cs"),
                 *(OVERLAY / "Frontend").rglob("*.cs")]
        direct = re.compile(r"\bNextBridge\s*\.\s*(?:Submit\w*|Choose\w*|GrantAgent|RevokeAgent|CancelGesture)\s*\(")
        engine = re.compile(r"\b(?:EmueraThread|GlobalStatic|RandomNumberGenerator)\b|"
                            r"\b(?:GD\s*\.\s*Rand\w*|WaitKey)\s*\(|\bRandom\s*(?:\.|\()")
        for path in views:
            if path.name.endswith("Tests.cs"):
                continue
            code = path.read_text(encoding="utf8")
            if path != proxy:
                self.assertNotRegex(code, direct, str(path))
            if path.is_relative_to(OVERLAY / "ModernUI") or path.is_relative_to(OVERLAY / "Frontend"):
                self.assertNotRegex(code, engine, str(path))
        self.assertEqual(proxy.read_text(encoding="utf8").count("NextBridge.Submit("), 1)
        self.assertEqual(proxy.read_text(encoding="utf8").count("NextBridge.ChooseAgent("), 1)

    def test_unconditional_scroll(self):
        code = (OVERLAY / "ModernUI/Scroll/NextWorkbench.ScrollBinding.cs").read_text(encoding="utf8")
        build = code.split("Task<bool> BuildScrollViewAsync()", 1)[1].split("private bool MountedScroll", 1)[0]
        self.assertNotIn("MediaEnabled", build)
        self.assertNotIn("--next-scroll", build)
        self.assertIn("new ScrollView", build)
        self.assertLess(build.index("await view.BuildAsync"), build.index("_scroll = view"))

    def test_six_ports(self):
        root = OVERLAY / "ModernUI"
        slots = (root / "ModernSlots.cs").read_text(encoding="utf8")
        for port in ("IHostCommandProxy", "IUiOverlayStack", "IWindowMediaPlayer",
                     "IMapNavigationPresenter", "IBackendSettingsBridge", "IAuthoringWorkbenchHost"):
            self.assertIn(port, slots)
        for source in OVERLAY.glob("NextWorkbench*.cs"):
            self.assertNotRegex(source.read_text(encoding="utf8"),
                                r"\([\w.<>?, ]+\)\s*_modernSlots\.(?:Settings|Movie|Authoring)\(\)",
                                f"Slot consumers must accept the declared interface: {source.name}")

    def project(self):
        host = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        (host / "Next").mkdir()
        scene = (OVERLAY / "NextWorkbench.tscn").read_bytes()
        for path in ("Next/NextWorkbench.tscn", "first_window.tscn", "main.tscn"):
            (host / path).write_bytes(scene)
        (host / "project.godot").write_text(
            '[application]\nrun/main_scene="res://Next/NextWorkbench.tscn"\n', encoding="utf8")
        return host

    def test_native_kit_checks_modern_routes_before_creating_archives(self):
        from tools.ci import native_kit
        host = self.project()
        output = host / "kit"
        with patch.object(sys, "argv", ["native_kit", str(host), str(output)]), \
                patch("subprocess.check_output") as git, patch("zipfile.ZipFile") as archive:
            git.return_value = b"project.godot\0main.tscn\0"
            with self.assertRaisesRegex(ValueError, "Missing tracked"):
                native_kit.main()
            git.reset_mock()
            (host / "main.tscn").write_text('[node name="Other" type="Node"]', encoding="utf8")
            with self.assertRaisesRegex(ValueError, "scene alias"):
                native_kit.main()
            git.assert_not_called()
            archive.assert_not_called()
            self.assertFalse(output.exists())

    def test_validate_before_loading_any_scene(self):
        host = self.project()
        verify_modern_entries(host)
        for file, line in (
            ("project.godot", 'run/main_scene = "res://main.tscn"'),
            ("project.godot", 'run/main_scene.windows="res://first_window.tscn"'),
            ("override.cfg", '[application]\nrun/main_scene="res://main.tscn"'),
            ("project.godot", '[autoload]\nStartup="*res://Scripts/FirstWindow.cs"'),
            ("project.godot", '[autoload]\nStartup="*res://addons/visual_bootstrap.tscn"'),
            ("override.cfg", '[application]\n"run/main_scene"="res://other.tscn"'),
            ("override.cfg", '[application]\nconfig/project_settings_override="res://external.cfg"'),
            ("project.godot", '[internationalization]\nlocale/translation_remaps={\n'
                              '"res://Next/NextWorkbench.tscn": PackedStringArray("res://other.tscn:zh")\n}'),
            ("override.cfg", '[internationalization/locale]\n"translation_remaps.windows"={'
                             '"res://Next/NextWorkbench.cs": PackedStringArray("res://other.cs:en")}'),
            ("override.cfg", '[application]\nrun/main_loop_type="OtherLoop"'),
            ("project.godot", '[editor_plugins]\nenabled=PackedStringArray("res://addons/other/plugin.cfg")'),
            ("override.cfg", '[editor_plugins]\nenabled.linux=PackedStringArray("res://other/plugin.cfg")'),
            ("project.binary", "unverified"),
            ("Next/NextWorkbench.cs.remap", '[remap]\npath="res://other.cs"'),
            ("Next/NextWorkbench.tscn.remap", '[remap]\npath="res://old.tscn"'),
            ("first_window.tscn", '[node name="Other" type="Control"]'),
            ("main.tscn", '[node name="Other" type="Control"]'),
        ):
            with self.subTest(file=file, line=line):
                project = self.project()
                with (project / file).open("a", encoding="utf8") as stream:
                    stream.write("\n" + line + "\n")
                with self.assertRaises(ValueError):
                    verify_modern_entries(project)

    def test_ci_preflight_blocks_before_import_or_fixture_setup(self):
        from tools.ci import native, world_movement
        project = self.project()
        (project / "override.cfg").write_text('[autoload]\nPlugin="*res://alternate.tscn"\n', encoding="utf8")
        with patch("subprocess.run") as run, patch("subprocess.Popen") as popen:
            for launch in (native.import_host, lambda p: native.run(p, prepared_host=True), world_movement.run):
                with self.subTest(launch=launch), self.assertRaisesRegex(ValueError, "startup service"):
                    launch(project)
            run.assert_not_called()
            popen.assert_not_called()

    def test_repeated_launch_revalidates_after_the_first_process_exits(self):
        from tools.ci import native, world_movement

        for recovery in (True, False):
            project = self.project()
            fixture = project / "Next/fixture"
            shutil.copytree(ROOT / "integrations/gemuera/fixture", fixture)

            def first_process(args, **kwargs):
                (project / "project.binary").write_bytes(b"unexpected")
                if recovery:
                    return subprocess.CompletedProcess(args, 2, "", "invalid_era_game_directory")
                return subprocess.CompletedProcess(args, 0, "ERATW_W1_WORLD_FALLBACK:PASS simulated", "")

            with self.subTest(recovery=recovery), patch.dict("os.environ", GODOT_BIN="godot"), \
                    patch("subprocess.run", side_effect=first_process) as run:
                with self.assertRaisesRegex(ValueError, "Binary project settings"):
                    if recovery:
                        native.exercise_startup_recovery("godot", project, fixture)
                    else:
                        world_movement.run(project, dense_atlas=True)
                self.assertEqual(run.call_count, 1)

    def test_pro05_checks_post_build_plugins_before_editor_import(self):
        from tools.release.pro05 import verify_native
        project = self.project()
        editor, log = project / "editor.exe", project / "import.log"
        with patch.object(verify_native, "command", return_value="imported") as run:
            self.assertEqual(verify_native.import_editor(project, editor, log), "imported")
            run.assert_called_once()
            self.assertIn("--import", run.call_args.args[0])
            run.reset_mock()
            (project / "override.cfg").write_text(
                '[editor_plugins]\nenabled=PackedStringArray("res://addons/other/plugin.cfg")\n', encoding="utf8")
            with self.assertRaises(ValueError):
                verify_native.import_editor(project, editor, log)
            run.assert_not_called()

    def test_shipping_verifier_uses_an_independent_staged_template(self):
        stage = runpy.run_path(str(ROOT / ".github/release-030/package.py"))["stage_runtime_tools"]
        bundle = Path(self.enterContext(tempfile.TemporaryDirectory()))

        def put(source, relative):
            target = bundle / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)

        stage(ROOT, put)
        # Match the launcher's isolated interpreter. Neither cached modules nor
        # the checkout's PYTHONPATH may supply a missing runtime dependency.
        subprocess.run([sys.executable, "-I", "-S", "-B", "-c", """
from pathlib import Path
import sys
runtime = Path.cwd() / "runtime"
sys.path.insert(0, str(runtime))
from tools.n01 import launch
from tools import native_client, modern_entry, run_mounted_trial
for module in (launch, native_client, modern_entry, run_mounted_trial):
    assert Path(module.__file__).resolve().is_relative_to(runtime), module.__file__
"""], cwd=bundle, check=True, timeout=20)
        verify = runpy.run_path(str(bundle / "runtime/tools/modern_entry.py"))["verify_modern_entries"]
        host = self.project()
        verify(host)
        for name in ("Next/NextWorkbench.tscn", "first_window.tscn", "main.tscn"):
            (host / name).write_text("unverified", encoding="utf8")
        with self.assertRaisesRegex(ValueError, "contents"):
            verify(host)

    def test_matching_aliases_cannot_hide_a_second_root(self):
        host = self.project()
        for path in ("Next/NextWorkbench.tscn", "first_window.tscn", "main.tscn"):
            with (host / path).open("a", encoding="utf8") as stream:
                stream.write('\n[node name="Other" type="Control"]\n')
        with self.assertRaisesRegex(ValueError, "contents"):
            verify_modern_entries(host)

    def test_optional_artwork_does_not_gate_the_workbench_or_guess_a_watch(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        media = root / "mount/media"
        options = mounted_presentation(root, False)
        self.assertIn("--next-region=n01-tw-a-4910", options)
        self.assertFalse(any(arg.startswith(("--next-media=", "--next-watch=")) for arg in options))
        media.mkdir(parents=True)
        self.assertIn(f"--next-media={media}", mounted_presentation(root, True))
        watch = media / "watch.json"
        watch.write_text("[]", encoding="utf8")
        self.assertIn(f"--next-watch={watch}", mounted_presentation(root, True))
        watch.write_text("invalid", encoding="utf8")
        with self.assertRaises(ValueError):
            mounted_presentation(root, True)

    def test_composed_host_is_checked_before_import(self):
        project = self.project()
        (project / "main.tscn").write_text("old scene", encoding="utf8")
        with patch("subprocess.run") as run, self.assertRaisesRegex(ValueError, "alias"):
            build_host(project, "godot", "dotnet", native_pack=False)
        run.assert_called_once()
        self.assertTrue(run.call_args.args[0][1].endswith("compose_gemuera.py"))

    def test_player_checks_changes_from_build_and_editor_before_next_launch(self):
        for stage, count in (("dotnet", 2), ("godot", 3), (None, 3)):
            with self.subTest(stage=stage):
                project = self.project()

                def step(args, **kwargs):
                    if args[0] == stage:
                        (project / "override.cfg").write_text(
                            '[editor_plugins]\nenabled=PackedStringArray("res://addons/other/plugin.cfg")\n',
                            encoding="utf8")

                with patch("subprocess.run", side_effect=step) as run:
                    if stage is None:
                        build_host(project, "godot", "dotnet", native_pack=False)
                    else:
                        with self.assertRaisesRegex(ValueError, "editor startup plugin"):
                            build_host(project, "godot", "dotnet", native_pack=False)
                    self.assertEqual(run.call_count, count)
                    self.assertEqual(run.call_args_list[-1].args[0][0], "dotnet" if count == 2 else "godot")

    def test_prepared_native_instances_recheck_project_before_opening(self):
        from tools.ci import n01_runtime
        from tools import phase_a_e2e

        project = self.project()
        (project / "override.cfg").write_text('[autoload]\nPlugin="*res://alternate.tscn"\n', encoding="utf8")
        with patch("subprocess.Popen") as popen, patch("tools.n01.launch.prepare") as prepare:
            with self.assertRaisesRegex(ValueError, "startup service"):
                with n01_runtime.native(project, "godot", project, project / "game", {}):
                    self.fail("Unverified prepared host started.")
            args = ["phase_a_e2e", "--native-instance", str(project), "game", "package", "store"]
            with patch.object(sys, "argv", args), self.assertRaisesRegex(ValueError, "startup service"):
                phase_a_e2e.main()
            prepare.assert_not_called()
            popen.assert_not_called()
            self.assertFalse((project / "host.log").exists())
