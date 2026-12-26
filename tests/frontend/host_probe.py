"""Exercise real gEmuera output/input using an isolated, original, disposable script."""
from __future__ import annotations

import argparse
import math
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile

SCRIPT = """@SYSTEM_TITLE
PLAYBGM "tone.tres"
PRINTL FRONTEND_TITLE
PRINTBUTTON "Begin", 710
PRINTBUTTON "Load", 711
PRINTL
INPUT
IF RESULT == 711
    LOADGAME
    RETURN
ENDIF
CALL PRINT_IMAGE_ANIMATION
CALL FRONTEND_MOVIE
RETURN

@PRINT_IMAGE_ANIMATION
REPEAT 5
    HTML_PRINT "<img src='TEST_ANIM_0'>"
    TWAIT 110, 0
    CLEARLINE LINECOUNT
    HTML_PRINT "<img src='TEST_ANIM_1'>"
    TWAIT 110, 0
    CLEARLINE LINECOUNT
    HTML_PRINT "<img src='TEST_ANIM_2'>"
    TWAIT 110, 0
    CLEARLINE LINECOUNT
    HTML_PRINT "<img src='TEST_ANIM_3'>"
    TWAIT 110, 0
    CLEARLINE LINECOUNT
REND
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
CALL EVENTCOM_FRONTEND_HOLD
CLEARLINE LINECOUNT
PRINTL FRONTEND_GRAPHIC
HTML_PRINT "<img src='NEXT_STATIC'>"
PRINTL
{dense}
INPUT
CLEARLINE LINECOUNT
PRINTL FRONTEND_DENSE
REPEAT 30
    PRINTFORML 手帳 {COUNT}　夜風が吹き、木々の間から月の光が差し込んだ。
REND
{dense}
INPUT
PRINTFORML FRONTEND_CHOSEN_{RESULT}
WAIT
CLEARLINE LINECOUNT
PRINTFORML FRONTEND_BOARD_{CBGSETSPRITE("TEST_ANIM_0", 15, 100, 1, 330, 160)}
INPUTMOUSEKEY 60000
PRINTL FRONTEND_BOARD_END
WAIT
RETURN

@EVENTCOM_FRONTEND_HOLD
REPEAT 23
    CLEARLINE LINECOUNT
    PRINTFORML FRONTEND_HOLD_{COUNT}
    WAIT
REND
RETURN
""".replace("{dense}", "\n".join(f'PRINTBUTTON "行動 {i:02d}　手帳を開く", {i}\nPRINTL' for i in range(1, 31)))


WORKBENCH = "res://Next/NextWorkbench.tscn"
ALIASES = ("res://first_window.tscn", "res://main.tscn")


def verify_modern_entries(host: Path) -> None:
    """Refuse to launch an upstream or stale host, even as a negative test."""
    config = (host / "project.godot").read_text(encoding="utf-8-sig").splitlines()
    if [line for line in config if line.startswith("run/main_scene=")] != [f'run/main_scene="{WORKBENCH}"']:
        raise RuntimeError("Expected the modern workbench as the only default scene.")
    scene = (host / WORKBENCH.removeprefix("res://")).read_text(encoding="utf-8-sig")
    if (scene.count("[node ") != 1 or scene.count("[ext_resource ") != 1
            or 'path="res://Next/NextWorkbench.cs"' not in scene
            or '[node name="NextWorkbench" type="Control"]' not in scene):
        raise RuntimeError("Unexpected workbench scene contents.")
    for alias in ALIASES:
        if (host / alias.removeprefix("res://")).read_text(encoding="utf-8-sig") != scene:
            raise RuntimeError(f"Refusing to launch an unverified scene alias {alias}.")


def main(host: Path, clips: Path, captures: Path | None) -> None:
    verify_modern_entries(host)
    with tempfile.TemporaryDirectory(prefix="eratw-frontend-") as temp:
        root = Path(temp).resolve()
        game = root / "neutral"
        shutil.copytree(host / "Next" / "fixture", game)
        (game / "sound").mkdir(exist_ok=True)
        pcm = b"".join(struct.pack("<h", int(6400 * math.sin(math.tau * 440 * i / 44100))) for i in range(4410))
        # The loop endpoint is addressable even when it falls inside a mix block.
        pcm += pcm[:2]
        (game / "sound" / "tone.tres").write_text(
            '[gd_resource type="AudioStreamWAV" format=3]\n[resource]\nformat = 1\nmix_rate = 44100\n'
            'loop_mode = 1\nloop_end = 4410\ndata = PackedByteArray(' + ','.join(map(str, pcm)) + ')\n', encoding="ascii")
        snake = root / "snake"
        snake.mkdir()
        shutil.copyfile(clips / "sample.gif", snake / "NEXT_STATIC.gif")
        shutil.copyfile(clips / "sample.gif", snake / "TEST_ANIM.gif")
        (game / "resources" / "TIMED.csv").write_text(
            "".join(f"TEST_ANIM_{i},probe.png,0,0,2,2\n" for i in range(4)), encoding="utf-8-sig")
        prefs = root / "prefs"
        prefs.mkdir()
        env = dict(os.environ, ERATW_SCENE_MEDIA=str(snake), ERATW_N01_PREFERENCES=str(prefs),
                   ERATW_BOOT_MEDIA=str(clips / "sample.mp4"), APPDATA=str(root / "appdata"),
                   LOCALAPPDATA=str(root / "localappdata"))
        entries = [([WORKBENCH], ["--next-write-profile"]), ([], ["--next-check-profile"]),
                   *[([alias], ["--next-check-scale"]) for alias in ALIASES]]
        driver = ["--headless"]
        if captures:
            captures = captures.resolve()
            captures.mkdir(parents=True, exist_ok=True)
            # An inactive Windows desktop can throttle swaps beyond a 110 ms script wait.
            driver = ["--rendering-method", "gl_compatibility", "--disable-vsync",
                      "--log-file", str(captures / "godot.log")]
            entries = [(entries[0][0], ["--next-capture-dir=" + str(captures)])]
        for scene, options in entries:
            if "--next-check-scale" in options:
                (prefs / "next-frontend.json").write_text('{"ScalePercent": 200}', encoding="utf-8")
            extras = "".join(f'PRINTBUTTON "Chapter {j + 1}", {712 + j}\nPRINTL\n' for j in range(22))
            script = SCRIPT if "--next-check-profile" in options else SCRIPT.replace(
                "INPUT\nIF RESULT", extras + "INPUT\nIF RESULT", 1)
            (game / "ERB" / "MAIN.ERB").write_text(script, encoding="utf-8-sig")
            cmd = [env["GODOT_BIN"], *driver, "--audio-driver", "Dummy", "--path", str(host), *scene,
                   "--", "--next-frontend-test", "--next-window-size=1280x720", "--game-root=" + str(game), *options]
            result = subprocess.run(cmd, cwd=host, env=env, capture_output=True, text=True,
                                    encoding="utf-8", errors="replace", timeout=300 if captures else 180)
            print("Entry", scene or options or "default")
            print(result.stdout)
            print(result.stderr)
            result.check_returncode()
            if "--next-check-profile" in options and "ERATW_COLD_PROFILE:PASS" not in result.stdout:
                raise RuntimeError("Preference restore failed.")
            if "--next-check-scale" in options and "ERATW_MODERN_SCALE:PASS" not in result.stdout:
                raise RuntimeError("The scene alias did not restore the 200% profile.")
            expected = scene[0] if scene else WORKBENCH
            required = [f"ERATW_MODERN_HOST_ENTRY:PASS scene={expected} ", "ERATW_TIMED_MEDIA:PASS waits=20 ",
                        "ERATW_LIVE_REBIND:PASS", "ERATW_TYPE:PASS", "ERATW_DRAWER:PASS",
                        "ERATW_PAGE_SEARCH:PASS", "ERATW_BACKLOG:PASS", "ERATW_HOLDS:PASS", "ERATW_READING_ADVANCE:PASS",
                        "ERATW_READING_INTERRUPTS:PASS", "ERATW_FLOATING:PASS", "ERATW_INTERRUPTED:PASS",
                        "ERATW_IMAGE_MENU:PASS", "ERATW_DENSE_HITS:PASS", "ERATW_DENSE:PASS",
                        "ERATW_PRIVATE_BOARD:PASS", "ERATW_MODERN_BOARD_END:PASS", "ERATW_FRONTEND_HOST:PASS"]
            required.extend(["ERATW_EDITOR_KEYS:PASS", "ERATW_DRAWER_PRESS:PASS", "ERATW_TOGGLE_DRAG:PASS",
                             "ERATW_LONG_MATCH:PASS", "ERATW_STACK:PASS"])
            if captures:
                required.extend(["ERATW_SCROLL_THEMES:PASS", "ERATW_BOARD_PIXELS gpu=True"])
            if "--next-check-profile" not in options:
                required.append("ERATW_TITLE_CLIP:PASS")
            missing = [marker for marker in required if marker not in result.stdout]
            for marker in ("ERATW_HOST_PCM ", "ERATW_TITLE_KEYS:PASS"):
                if result.stdout.count(marker) != 2:
                    missing.append(marker + "(twice)")
            if missing:
                raise RuntimeError(f"Missing host checks for {expected}: {missing}")
            if captures and "ERATW_DISPLAY:PASS" not in result.stdout:
                raise RuntimeError("Expected real framebuffer and resize checks.")
            if "ERROR:" in result.stdout + result.stderr or ":FAIL" in result.stdout + result.stderr:
                raise RuntimeError("The workbench did not complete the real presentation probe.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("host", type=Path)
    parser.add_argument("clips", type=Path)
    parser.add_argument("--capture-dir", type=Path, help="Use a real window and save full-resolution PNGs.")
    args = parser.parse_args()
    main(args.host.resolve(), args.clips.resolve(), args.capture_dir)
