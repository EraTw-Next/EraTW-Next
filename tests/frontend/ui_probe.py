"""Neutral displayed waits for the real read-only media and interaction probe."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.modern_entry import verify_modern_entries


def author_fixture(project: Path) -> None:
    from tools.authoring.editor_service import EditorService

    service = EditorService.create_project(project)
    documents = {
        "庭院/01_晨间.story": ("场景 MORNING\n说 晨风吹过窗台，第一片叶子落在了石阶上。\n"
                           "若式 FLAG:1 >= 1\n说 可以开窗了。\n另若式 FLAG:1 >= 2\n"
                           "说 风仍在吹。\n结束\n返回 0\n\n场景 SUNSET\n说 傍晚，庭院渐渐安静。\n返回 0\n"),
        "旅途/02_小径.story": "场景 FOOTPATH\n说 石桥旁有两条小径。\n说 前面的路通往茶园。\n返回 0\n",
        "旅途/03_归途.story": "场景 RETURN_PATH\n说 雨停之后，山顶出现了彩虹。\n返回 0\n",
    }
    for path, text in documents.items():
        service.call("create_document", path=path, text=text)


def exercise(host: Path, captures: Path) -> None:
    verify_modern_entries(host)
    with tempfile.TemporaryDirectory(prefix="eratw-ui-") as temp:
        root = Path(temp)
        game = root / "neutral"
        shutil.copytree(host / "Next" / "fixture", game)
        # Register only the neutral host sprite keys. The media under test must
        # come from the default catalog, never a generated image or test clip.
        keys = ["老吴2", *(f"SAI_{i}" for i in range(13))]
        (game / "resources" / "UI.csv").write_text(
            "".join(f"{key},probe.png,0,0,2,2\n" for key in keys), encoding="utf-8-sig")
        turns = "".join(f'HTML_PRINT "<img src=\'SAI_{i}\'>"\nTWAIT 140, 0\nCLEARLINE LINECOUNT\n'
                        for i in range(13))
        choices = ("散步", "交谈", "邀请同行", "查看手记", "整理物品", "附近的人", "留在这里", "返回")
        dense = "".join(f'PRINTBUTTON "[{i}] {name}", {i}\nPRINTL\n'
                        for i, name in enumerate(choices, 1))
        script = f"""@SYSTEM_TITLE
PRINTL FRONTEND_TITLE
PRINTBUTTON "开始新游戏", 710
PRINTL
PRINTBUTTON "读取存档", 711
PRINTL
INPUT
CLEARLINE LINECOUNT
CALL PRINT_IMAGE_ANIMATION
CALL UI_VISIT
RETURN

@PRINT_IMAGE_ANIMATION
PRINTL 木盘上，骰子轻轻滚动。
{turns}
RETURN

@UI_VISIT
CLEARLINE LINECOUNT
PRINTL 一只猫蹲在木架上，转头望向你。
HTML_PRINT "<img src='老吴2'>"
WAIT
CLEARLINE LINECOUNT
PRINTL 门边的风铃响了一声。
PRINTL 要在这里等一会儿吗？
PRINTBUTTON "[1] 在廊下等候", 1
PRINTL
PRINTBUTTON "[2] 沿小路离开", 2
PRINTL
INPUT
CLEARLINE LINECOUNT
PRINTL 风从湖上来。山脚下，远远传来一阵钟声。
{dense}
INPUT
CLEARLINE LINECOUNT
CALL OTHERREGIONS
RETURN

@OTHERREGIONS
PRINTBUTTON "[23] - 松林渡口　单程 18 分", 23
PRINTL
PRINTBUTTON "[46] - 竹林小径　单程 12 分", 46
PRINTL
PRINTBUTTON "[58] - 雾之湖　单程 25 分", 58
PRINTL
PRINTBUTTON "[61] - 寺子屋　单程 30 分", 61
PRINTL
PRINTBUTTON "[79] - 集市　单程 8 分", 79
PRINTL
PRINTBUTTON "[100] - 返回", 100
PRINTL
INPUT
PRINTFORML 已选择 {{RESULT}}
WAIT
RETURN
"""
        (game / "ERB" / "MAIN.ERB").write_text(script, encoding="utf-8-sig")
        region = root / "region.json"
        region.write_text(json.dumps({
            "Adapter": "tw-a-4910", "Id": "ui-neutral-navigation",
            "Files": {"ERB/MAIN.ERB": hashlib.sha256((game / "ERB" / "MAIN.ERB").read_bytes()).hexdigest()},
        }), encoding="utf-8")
        captures = captures.resolve()
        captures.mkdir(parents=True, exist_ok=True)
        prefs = root / "prefs"
        prefs.mkdir()
        author_fixture(root / "author")
        env = dict(os.environ, ERATW_N01_PREFERENCES=str(prefs), APPDATA=str(root / "appdata"),
                   ERATW_AUTHOR_PROJECT=str(root / "author"), ERATW_AUTHOR_PYTHON=sys.executable,
                   ERATW_AUTHORING_ROOT=str(Path(__file__).resolve().parents[2]),
                   LOCALAPPDATA=str(root / "localappdata"))
        for key in ("ERATW_BOOT_MEDIA", "ERATW_SCENE_MEDIA"):
            env.pop(key, None)
        cmd = [env["GODOT_BIN"], "--rendering-method", "gl_compatibility", "--audio-driver", "Dummy",
               "--log-file", str(captures / "godot.log"), "--path", str(host), "res://Next/NextWorkbench.tscn",
               "--", "--next-frontend-test", "--next-ui-test", "--next-window-size=1280x720",
               "--game-root=" + str(game), "--next-region=" + str(region), "--next-capture-dir=" + str(captures)]
        if os.environ.get("ERATW_UI_SCOPE") == "settings":
            cmd.append("--next-settings-ui-test")
        run = subprocess.run(cmd, cwd=host, env=env, capture_output=True, text=True, encoding="utf-8",
                             errors="replace", timeout=255)
        print(run.stdout)
        print(run.stderr)
        run.check_returncode()
        if "ERATW_UI:PASS" not in run.stdout or "ERROR:" in run.stdout + run.stderr:
            raise RuntimeError("Incomplete or failed UI regression.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("host", type=Path)
    parser.add_argument("captures", type=Path)
    args = parser.parse_args()
    exercise(args.host.resolve(), args.captures.resolve())
