"""Exercise every packaged scene URI with no media and an isolated user profile."""
from __future__ import annotations

import os
from pathlib import Path
import subprocess
import sys
import tempfile


sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.modern_entry import ALIASES, WORKBENCH, verify_modern_entries


def run(project: Path) -> None:
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="modern-route-") as temporary:
        root = Path(temporary)
        (root / "bad").mkdir()
        (root / "prefs").mkdir()
        env = dict(os.environ, APPDATA=str(root / "data"), LOCALAPPDATA=str(root / "local"),
                   ERATW_MEDIA_ROOT=str(root), ERATW_N01_PREFERENCES=str(root / 'prefs'))
        for key in ('ERATW_BOOT_MEDIA', 'ERATW_SCENE_MEDIA'):
            env.pop(key, None)
        for route in ("", *ALIASES, WORKBENCH):
            command = [env["GODOT_BIN"], "--headless", "--audio-driver", "Dummy", "--path", str(project)]
            if route:
                command.append(route)
            command += ["--", "--next-modern-entry-test"]
            result = subprocess.run(command, cwd=project, env=env, text=True, encoding="utf-8",
                                    errors="replace", capture_output=True, timeout=60)
            log = result.stdout + result.stderr
            if (result.returncode or "ERROR:" in log or "ERATW_MODERN_ENTRY:PASS" not in log or
                    "clip=False" not in log or "leaked at exit" in log):
                raise RuntimeError(f"Modern entry failed {route!r} {result.returncode}\n{log}")
            print(route or "default", next(line for line in log.splitlines() if "ERATW_MODERN_ENTRY:PASS" in line))


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve())
