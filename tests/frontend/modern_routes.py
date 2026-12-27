"""Exercise every packaged scene URI with no media and an isolated user profile."""
from __future__ import annotations

from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.ci.native import check_clean_exit, probe_environment
from tools.modern_entry import ALIASES, WORKBENCH, verify_modern_entries


def run(project: Path) -> None:
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="modern-route-") as temporary:
        root = Path(temporary)
        env = probe_environment(root)
        for route in ("", *ALIASES, WORKBENCH):
            command = [env["GODOT_BIN"], "--headless", "--audio-driver", "Dummy", "--path", str(project)]
            if route:
                command.append(route)
            command += ["--", "--next-modern-entry-test"]
            if route == WORKBENCH:
                # Exercise the real local checkpoint profile in a disposable game.
                game = root / "game"
                shutil.copytree(project / "Next/fixture", game, ignore=shutil.ignore_patterns("debug", "DEBUG"))
                command += ["--game-root=" + str(game), "--next-content-checkpoints", "--next-window-size=1280x720"]
            result = subprocess.run(command, cwd=project, env=env, text=True, encoding="utf-8",
                                    errors="replace", capture_output=True, timeout=60)
            log = result.stdout + result.stderr
            try:
                check_clean_exit(result)
            except (subprocess.CalledProcessError, RuntimeError) as error:
                raise RuntimeError(f"Modern entry failed {route!r} {result.returncode}\n{log}") from error
            if route == WORKBENCH and result.stdout.splitlines().count(
                    "ERATW_CHECKPOINT_RETURN:PASS controller=true mouse=true escape=true sameWait=true") != 1:
                raise RuntimeError(f"Missing checkpoint return evidence\n{log}")
            evidence = [line for line in result.stdout.splitlines() if line.startswith("ERATW_MODERN_ENTRY:PASS ")]
            expected = f"ERATW_MODERN_ENTRY:PASS root={route or WORKBENCH} stage=ScrollView vm=IntValue clip=False"
            if evidence != [expected] or "leaked at exit" in log:
                raise RuntimeError(f"Modern entry failed {route!r} {result.returncode}\n{log}")
            print(route or "default", evidence[0])


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve())
