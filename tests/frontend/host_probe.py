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
PRINTL FRONTEND_MARKER first
REPEAT 500
    PRINTFORML 段落{COUNT}　夜風と月、風の音。半角 123/全角１２３
REND
PRINTL FRONTEND_MARKER second
PRINTL FRONTEND_MARKER second
INPUTS
REPEAT 20
    PRINTFORML FRONTEND_HOLD_{COUNT}
    WAIT
REND
CLEARLINE LINECOUNT
PRINTL FRONTEND_GRAPHIC
HTML_PRINT "<img src='NEXT_STATIC'>"
PRINTL
{dense}
INPUT
CLEARLINE LINECOUNT
PRINTL FRONTEND_DENSE
{dense}
INPUT
PRINTFORML FRONTEND_CHOSEN_{RESULT}
WAIT
RETURN
""".replace("{dense}", "\n".join(f'PRINTBUTTON "行動 {i:02d}　手帳を開く", {i}\nPRINTL' for i in range(1, 31)))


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
        env = dict(os.environ, ERATW_SCENE_MEDIA=str(snake), ERATW_N01_PREFERENCES=str(prefs),
                   ERATW_BOOT_MEDIA=str(clips / "sample.mp4"), APPDATA=str(root / "appdata"),
                   LOCALAPPDATA=str(root / "localappdata"))
        for scene, options in ((["res://Next/NextWorkbench.tscn"], []), ([], []), ([], ["--next-probe-selector"])):
            cmd = [env["GODOT_BIN"], "--headless", "--path", str(host), *scene,
                   "--", "--next-frontend-test", "--next-window-size=1280x720", "--game-root=" + str(game), *options]
            result = subprocess.run(cmd, cwd=host, env=env, capture_output=True, text=True,
                                    encoding="utf-8", errors="replace", timeout=70)
            print("Entry", scene or options or "default")
            print(result.stdout)
            print(result.stderr)
            result.check_returncode()
            if options and "ERATW_SELECTOR:PASS" not in result.stdout:
                raise RuntimeError("Launcher handoff failed.")
            if "ERATW_FRONTEND_HOST:PASS" not in result.stdout or "ERROR:" in result.stderr:
                raise RuntimeError("The workbench did not complete the real presentation probe.")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
