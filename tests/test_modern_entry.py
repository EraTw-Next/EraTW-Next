"""All scene entrypoints must lead to the same modern shell without a native view."""
from pathlib import Path
import unittest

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
        views = [*OVERLAY.glob("NextWorkbench*.cs"), *OVERLAY.glob("ModernUI/**/*.cs")]
        self.assertTrue(views)
        for file in views:
            code = file.read_text(encoding="utf8")
            for forbidden in ('"res://main.tscn"', '"res://first_window.tscn"', "new NextNativeSurface",
                              "new EmueraContent(", "new FirstWindow(", "BuildLauncherUi("):
                self.assertFalse(forbidden in code, f"{file.name} may not start {forbidden}")

    def test_unconditional_scroll(self):
        code = (OVERLAY / "ModernUI/Scroll/NextWorkbench.ScrollBinding.cs").read_text(encoding="utf8")
        build = code.split("void BuildScrollView()", 1)[1].split("private bool MountedScroll", 1)[0]
        self.assertNotIn("MediaEnabled", build)
        self.assertNotIn("--next-scroll", build)
        self.assertIn("new ScrollView", build)

    def test_six_ports(self):
        root = OVERLAY / "ModernUI"
        slots = (root / "ModernSlots.cs").read_text(encoding="utf8")
        for port in ("IHostCommandProxy", "IUiOverlayStack", "IWindowMediaPlayer",
                     "IMapNavigationPresenter", "IBackendSettingsBridge", "IAuthoringWorkbenchHost"):
            self.assertIn(port, slots)
