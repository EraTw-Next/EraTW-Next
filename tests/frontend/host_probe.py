"""Exercise real gEmuera output/input using an isolated, original, disposable script."""
from __future__ import annotations

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

SCRIPT = """@SYSTEM_TITLE
PRINTL FRONTEND_TITLE
PRINTBUTTON "Begin", 710
PRINTBUTTON "Load", 711
PRINTL
INPUT
IF RESULT == 711
    LOADGAME
    RETURN
ENDIF
CALL FRONTEND_MOVIE
RETURN

@FRONTEND_MOVIE
PRINTL FRONTEND_CUE
HTML_PRINT "<img src='NEXT_STATIC'>"
WAIT
CLEARLINE LINECOUNT
PRINTL FRONTEND_CLEAR
INPUT
RETURN
"""


def main(host: Path, clips: Path) -> None:
    with tempfile.TemporaryDirectory(prefix="eratw-frontend-") as temp:
        root = Path(temp).resolve()
        game = root / "neutral"
        shutil.copytree(host / "Next" / "fixture", game)
        (game / "ERB" / "MAIN.ERB").write_text(SCRIPT, encoding="utf-8-sig")
        snake = root / "snake"
        snake.mkdir()
        shutil.copyfile(clips / "sample.gif", snake / "NEXT_STATIC.gif")
        prefs = root / "prefs"
        prefs.mkdir()
        env = dict(os.environ, ERATW_SCENE_MEDIA=str(snake), ERATW_N01_PREFERENCES=str(prefs))
        cmd = [env["GODOT_BIN"], "--headless", "--path", str(host), "res://Next/NextWorkbench.tscn",
               "--", "--next-frontend-test", "--next-window-size=1280x720", "--game-root=" + str(game)]
        result = subprocess.run(cmd, cwd=host, env=env, capture_output=True, text=True,
                                encoding="utf-8", errors="replace", timeout=70)
        print(result.stdout)
        print(result.stderr)
        result.check_returncode()
        if "ERATW_FRONTEND_HOST:PASS" not in result.stdout or "ERROR:" in result.stderr:
            raise RuntimeError("The workbench did not complete the real presentation probe.")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
