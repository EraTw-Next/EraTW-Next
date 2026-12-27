#!/usr/bin/env python3
"""Execute the native interpreter before and after editing through the public authoring CLI.

Only the repository's original neutral fixture is copied and edited here. This
is an end-to-end integration test, not a general untrusted-code sandbox.
"""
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
import struct
import zlib

OWN_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(OWN_ROOT))
from tools.modern_entry import verify_modern_entries


def author(workspace: Path, request: dict, *, write: bool = False) -> dict:
    command = [sys.executable, '-m', 'tools.authoring', '--workspace', str(workspace)]
    if write:
        command.append('--allow-write')
    response = subprocess.run(command, input=json.dumps(request, ensure_ascii=False),
                              cwd=OWN_ROOT, capture_output=True, text=True, encoding='utf-8', timeout=30)
    response.check_returncode()
    parsed = json.loads(response.stdout)
    if not parsed['ok']:
        raise RuntimeError(parsed['error'])
    return parsed['result']


def check_clean_exit(result: subprocess.CompletedProcess[str]) -> None:
    """Require successful execution AND clean shutdown, including late errors."""
    result.check_returncode()
    lines = (result.stdout + "\n" + result.stderr).splitlines()
    for line in lines:
        diagnostic = line.lstrip().lower()
        if (diagnostic.startswith(("error:", "script error:", "unhandled exception")) or
                (line.startswith("ERATW_") and ":FAIL" in line)):
            raise RuntimeError("Native runtime reported an error: " + line)


def validate_run(result: subprocess.CompletedProcess[str]) -> dict:
    check_clean_exit(result)
    records = {}
    for stage in ("JOURNAL", "SMOKE", "SHUTDOWN"):
        prefix = f"ERATW_NATIVE_{stage}:PASS "
        matches = [line[len(prefix):] for line in result.stdout.splitlines() if line.startswith(prefix)]
        if len(matches) != 1:
            raise RuntimeError(f"Expected exactly one {stage} success marker, got {len(matches)}.")
        record = json.loads(matches[0])
        if not isinstance(record, dict):
            raise RuntimeError(f"{stage} success payload must be an object.")
        records[stage] = record
    if any(records["SHUTDOWN"].get(key) is not True
           for key in ("nativeStopped", "processingStopped", "readerReleased")):
        raise RuntimeError("Native shutdown did not release all owned resources.")
    if result.stdout.splitlines().count(
            'ERATW_WAIT_CLOCK:PASS deadline=80 period=20 lateBind=true reload=true restoredTie=true frameExpiry=true') != 1:
        raise RuntimeError('Missing wait clock boundary evidence.')
    # A healthy VM alone cannot certify that the modern frontend is usable.
    if result.stdout.splitlines().count(
            'ERATW_SHORT_READING:PASS passage=true action=true input=true reflow=true sameVM=true') != 1:
        raise RuntimeError('Missing short-window reading acceptance evidence.')
    if result.stdout.splitlines().count(
            'ERATW_ACTION_PAGING:PASS scroll=true focus=true sameWait=true selected=117') != 1:
        raise RuntimeError('Missing paged action keyboard acceptance evidence.')
    if result.stdout.splitlines().count(
            'ERATW_HISTORY_VIEWS:PASS narrative=true fullTrace=true samePage=true sameVM=true') != 1:
        raise RuntimeError('Missing history view acceptance evidence.')
    if result.stdout.splitlines().count(
            'ERATW_INPUT_CONTEXT:PASS continue=true text=true number=true sameVM=true') != 1:
        raise RuntimeError('Missing current input context acceptance evidence.')
    return records["SMOKE"]


def write_backdrop_probe(root: Path) -> tuple[Path, Path]:
    def chunk(kind: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    for name, color, size in (("a.png", bytes.fromhex("c0382c"), (160, 120)),
                              ("b.png", bytes.fromhex("245ca0"), (64, 192))):
        width, height = size
        scanlines = (b"\x00" + color * width) * height
        (root / name).write_bytes(b"\x89PNG\r\n\x1a\n" +
                                  chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)) +
                                  chunk(b"IDAT", zlib.compress(scanlines)) + chunk(b"IEND", b""))
    profile = root / "backdrops.json"
    profile.write_text(json.dumps({"observation": "fixture_scene", "scenes": {"0": "a.png", "10": "b.png", "30": "missing.png"}}),
                       encoding="utf-8")
    watch = root / "watch.json"
    watch.write_text(json.dumps([{"Key": "master", "Variable": "MASTER", "Indices": [0]},
                                 {"Key": "fixture_scene", "Variable": "FLAG", "Indices": [0]}]), encoding="utf-8")
    return profile, watch


def validate_transition_trace(stdout: str) -> None:
    prefix = "ERATW_SESSION_TRANSITION "
    phases = ("stop prepared stopped rebound",) + ("restart prepared stopped started rebound observed",) * 3
    expected = [f"{prefix}id={index} phase={phase}"
                for index, sequence in enumerate(phases, 1) for phase in sequence.split()]
    actual = [line for line in stdout.splitlines() if line.startswith(prefix)]
    if actual != expected:
        raise RuntimeError(f"Unexpected native session transition order: {actual!r}")


def probe_environment(root: Path, preferences: Path | None = None) -> dict[str, str]:
    """Give a disposable fixture its own profile and only explicit EraTW inputs."""
    env = {key: value for key, value in os.environ.items()
           if not key.upper().startswith("ERATW_") or key in (
               "ERATW_FFMPEG_DIR", "ERATW_TRACE_PROJECTION", "ERATW_RESOURCE_REPORT")}
    for key in ("APPDATA", "LOCALAPPDATA", "XDG_DATA_HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME"):
        # The stage settings probe also checks this exact disposable user:// boundary.
        location = root / "data" if key == "XDG_DATA_HOME" else root / "app-profile" / key
        location.mkdir(parents=True, exist_ok=True)
        env[key] = str(location)
    # MediaSourceRoot skips an unrecognised empty directory and continues to
    # PA_SOURCE or a neighbouring developer checkout. Keep a recognised empty root.
    media = root.resolve() / "empty-media"
    (media / "bad").mkdir(parents=True, exist_ok=True)
    env["ERATW_MEDIA_ROOT"] = str(media)
    preferences = preferences or root / "preferences"
    preferences.mkdir(parents=True, exist_ok=True)
    env["ERATW_N01_PREFERENCES"] = str(preferences)
    return env


def execute(executable: str, project: Path, game: Path, expected: str,
            appearance: Path, appearance_mode: str) -> dict:
    verify_modern_entries(project)
    # ScrollView writes its own per-player settings on resize/theme changes.
    # Keep these with the disposable test preferences, including across the two
    # processes that prove a fresh launch reads the selected theme.
    settings = appearance.parent / (appearance.stem + "-scroll")
    with tempfile.TemporaryDirectory(prefix="eratw-backdrop-probe-") as assets:
        environment = probe_environment(Path(assets), settings)
        from tools.authoring.editor_service import EditorService
        workspace = Path(assets).resolve() / "author"
        EditorService.create_project(workspace).call("create_document", path="test.story",
                                                     text="场景 INTRO\n说 晨风吹过窗台。\n返回 0\n")
        story = workspace / "test.story"
        original = story.read_bytes()
        broken = workspace.with_name(workspace.name + "-broken") / "broken.story"
        broken.parent.mkdir()
        invalid = b"\xff\xfe\x00\x00"
        broken.write_bytes(invalid)
        sibling = broken.with_name("valid.story")
        sibling.write_bytes(original)
        environment.update(ERATW_AUTHOR_PROJECT=str(workspace), ERATW_AUTHOR_PYTHON=sys.executable,
                           ERATW_AUTHORING_ROOT=str(OWN_ROOT))
        profile, watch = write_backdrop_probe(Path(assets))
        result = subprocess.run([
            executable, '--headless', '--path', str(project), 'res://Next/NextWorkbench.tscn',
            '--', '--next-self-test', '--next-author-focus-test', '--game-root=' + str(game), '--expected-welcome=' + expected,
            '--next-watch=' + str(watch), '--next-background-map=' + str(profile),
            '--next-appearance-test-file=' + str(appearance), '--next-appearance-test-mode=' + appearance_mode
        ], cwd=project, env=environment, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=150)
        if story.read_bytes() != original or broken.read_bytes() != invalid or sibling.read_bytes() != original:
            raise RuntimeError("Failed project switch wrote to an author document.")
    print(result.stdout)
    print(result.stderr)
    record = validate_preview(result, expected, appearance_mode)
    if environment.get("ERATW_TRACE_PROJECTION") == "1":
        validate_transition_trace(result.stdout)
    return record


def required_scroll_markers(appearance_mode: str) -> list[str]:
    markers = [
        'ERATW_MOD_BINDING:PASS projection=true sameWait=true mounted=false',
        f'ERATW_APPEARANCE_DEFAULT:PASS mode={appearance_mode} sameVM=true',
        'ERATW_APPEARANCE_KEYS:PASS compact=true forward=true reverse=true escape=true sameVM=true',
        'ERATW_READING_TOOLBAR:PASS order=true compact=true sameVM=true',
        'ERATW_SCROLL_THEME:PASS compact=true type=true theme=true restore=true sameVM=true',
        'ERATW_ACTION_CONTINUATION:PASS fullLabel=true sameValues=true nativeLines=true selected=131',
        'ERATW_WIDE_MEASURE:PASS normal=true large=true restore=true sameVM=true',
        'ERATW_AUTHOR_FOCUS:PASS readOnly=true privacy=true tab=true sameWait=true draftGuard=true sibling=true',
        'ERATW_SCROLL_SEARCH:PASS empty=true filtered=117 sameWait=true focus=true riskParity=true controller=true',
        'ERATW_SCROLL_REFRESH:PASS wide=1280 narrow=720 sameVM=true stableFocus=true guardedChoice=true delayedCursor=true',
        'ERATW_TIMED_CUE:PASS visible=true hidden=true sameVM=true modernOnly=true',
        'ERATW_COMPACT_HISTORY:PASS fits=true escape=true return=true sameVM=true',
        'ERATW_CONTROLLER_RETURN:PASS history=true appearance=true sameVM=true',
        'ERATW_HISTORY_LATEST:PASS recent=true previous=true stable=true sameVM=true',
        'ERATW_INPUT_DRAFT:PASS freshPromptEmpty=true sameWaitDraft=true guardedPress=true',
        'ERATW_INLINE_AUTO:PASS primitiveRequest=true historySuspends=true sameVM=true route=modernBoard',
        'ERATW_WORKBENCH_NAV:PASS sameVM=true modern=true readOnly=true focus=true sameDestination=true portrait=true actorComposition=true',
        'ERATW_LOCAL_BACKDROP:PASS twoImages=true staleIgnored=true unmappedFallback=true missingFallback=true sharedExploration=true',
        'ERATW_SCROLL_FALLBACK:PASS compact=true ordinary=true caption=true sameVM=true',
        'ERATW_SHARED_BACKDROP:PASS sameFile=true noFallback=true sourceRechecked=true sameWait=true',
    ]
    for size in (23, 36):
        markers.append(f'ERATW_SCROLL_CAPTION:PASS px={size} tab=true fullText=true scroll=true sameVM=true')
    for portrait in ('false', 'true'):
        markers.append(f'ERATW_BACKDROP_COMPOSITION:PASS portrait={portrait} sameVM=true')
    return markers


def validate_preview(result: subprocess.CompletedProcess[str], expected: str, appearance_mode: str) -> dict:
    """Check one native preview, including the mode and exact modern UI evidence."""
    smoke = validate_run(result)
    if smoke.get('expectedWelcome') != expected or smoke.get('projectionSampleCount', 0) <= 0:
        raise RuntimeError('The edited welcome or measured presentation evidence is missing.')
    lines = result.stdout.splitlines()
    for marker in required_scroll_markers(appearance_mode):
        if lines.count(marker) != 1:
            raise RuntimeError('Expected one exact scroll acceptance marker: ' + marker)
    journal = json.loads(next(line.removeprefix('ERATW_NATIVE_JOURNAL:PASS ') for line in lines
                              if line.startswith('ERATW_NATIVE_JOURNAL:PASS ')))
    if journal.get('burst') != 1024 or journal.get('intermediate') != 2 or journal.get('nativeRestarts') != 2:
        raise RuntimeError('Native journal ordering or repeated restart evidence is incomplete.')
    return smoke


def exercise_scroll_canvas(executable: str, project: Path, fixture: Path) -> None:
    """Run the real WAIT on a second disposable game, independent of the edit preview."""
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="eratw-scroll-fit-") as directory:
        root = Path(directory)
        game = root / "original"
        shutil.copytree(fixture, game)
        args = []
        env = probe_environment(root, root)
        if sys.platform == "linux":
            shutil.copyfile(OWN_ROOT / "integrations/gemuera/media/bgm/00-day.ogg", root / "track.ogg")
            score = root / "stage.json"
            source = {"File": "stage.ERB", "Function": "CHECK", "Line": 1}
            score.write_text(json.dumps({"Wait": source, "Lines": [{"Source": source, "Text": "test"}],
                "Cues": [{"Track": track, "Line": 1, "StartMs": 0, "DurationMs": 200,
                          "Asset": "missing.ogg" if track == "Effect" else "track.ogg"}
                         for track in ("Voice", "Music", "Effect")]}), encoding="utf-8")
            args = ["--next-stage-score=" + str(score), "--next-stage-settings-test"]
        result = subprocess.run([
            executable, "--headless", "--path", str(project), "res://Next/NextWorkbench.tscn",
            "--", "--next-fixed-canvas-test", "--game-root=" + str(game), *args
        ], cwd=project, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=80)
    print(result.stdout)
    print(result.stderr)
    check_clean_exit(result)
    lines = result.stdout.splitlines()
    if args and lines.count("ERATW_MEDIA_PICKER:PASS guarded=true staleIgnored=true local=true linkRejected=true sameWait=true") != 1:
        raise RuntimeError("Missing guarded local file selection checks.")
    if args and lines.count("ERATW_STAGE_SETTINGS:PASS missing=true mute=true duck=true saved=true refused=true") != 1:
        raise RuntimeError("Missing stage settings checks.")
    if args and lines.count("ERATW_ACTIVE_LOG:PASS stopped=true retry=true cold=true") != 1:
        raise RuntimeError("Missing active logging revocation checks.")
    if args and lines.count("ERATW_PAUSED_LOG:PASS categories=2 consent=true master=false module=true") != 1:
        raise RuntimeError("Missing paused log category checks.")
    if args and lines.count("ERATW_FPS_SETTINGS:PASS applied=true persisted=true redirectRefused=true") != 1:
        raise RuntimeError("Missing frame rate settings checks.")
    markers = [line for line in lines if line.startswith('ERATW_FIXED_CANVAS:PASS ')]
    for size in ('1920, 1080', '1280, 720', '1280, 800', '3840, 2160', '1920, 800'):
        count = sum(f'physical=({size}) logical=(1920, 1080)' in line for line in markers)
        if count != (2 if size == '1280, 720' else 1):
            raise RuntimeError(f'Missing scroll fit or return geometry at {size}.')
    if lines.count("ERATW_MISSING_SCENE:PASS notice=true sameWait=true input=true") != 1:
        raise RuntimeError("Missing non-blocking scene failure check.")
    if len(markers) != 6 or lines.count('ERATW_FIXED_CANVAS_MODERN:PASS scroll=true sameWait=true physical=true') != 1:
        raise RuntimeError('Missing physical hit test on the scaled scroll.')


def exercise_map_input(executable: str, project: Path, fixture: Path) -> None:
    """Exercise the live regional map without a renderer, private assets or save data."""
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="eratw-map-input-") as directory:
        root = Path(directory)
        game = root / "original"
        shutil.copytree(fixture, game)
        source = game / "ERB" / "MAIN.ERB"
        choices = [(23, "松林渡口　单程 18 分"), (46, "竹林小径　单程 12 分"),
                   (58, "雾之湖　单程 25 分"), (61, "寺子屋　单程 30 分"),
                   (79, "集市　单程 8 分"), (100, "返回")]
        rows = "".join(f'PRINTBUTTON "[{n}] - {title}", {n}\nPRINTL\n' for n, title in choices)
        homes = "".join(f'PRINTBUTTON "[{i}] - 临水住处 {i}", {i}\nPRINTL\n' for i in range(26))
        long_answer = "出发前整理随身物品" * 32
        answers = "".join(f'PRINTBUTTON "[{value}] {title}", {value}\nPRINTL\n'
                          for value, title in [(1, "整理"), (4, long_answer), (3, "查看"), (5, long_answer), (2, "整理")])
        source.write_text("@SYSTEM_TITLE\nCALL SET_MAINHOME\nCALL 引っ越し初期位置設定\nCALL SHOW_USERCOM\nCALL ASK_CHOICES\nCALL OTHERREGIONS\nCALL COM604, 100\nCALL COM604, -1\nCALL COM604, 99\nCALL COM604, 0\nCALL OTHERREGIONS\nRETURN\n\n" +
                          '@ASK_CHOICES\n' + answers + 'INPUT\nRETURN\n\n'
                          '@SHOW_USERCOM\nPRINTBUTTON "整理[7101]", 7101\nPRINTL\nPRINTBUTTON "整理[7102]", 7102\nPRINTL\n'
                          'PRINTBUTTON "查看物品[7103]", 7103\nPRINTL\nINPUT\nPRINTBUTTON "整理[7102]", 7102\nPRINTL\n'
                          'PRINTBUTTON "查看物品[7103]", 7103\nPRINTL\nINPUT\nRETURN\n\n'
                          '@SET_MAINHOME\nPRINTL 请查看地区介绍再决定。\nPRINTBUTTON "湖区", 2000\nPRINTL\n'
                          'PRINTBUTTON "山地", 2001\nPRINTL\nPRINTBUTTON "确定地区", 1999\nPRINTL\nINPUT\nRETURN\n\n'
                          '@引っ越し初期位置設定\nREPEAT 42\n    PRINTFORML 入住条件 {COUNT}：请核对本项。\nREND\n' + homes + 'INPUT\nRETURN\n\n@OTHERREGIONS\n' +
                          rows + "INPUT\nPRINTFORML 已选择 {RESULT}\nWAIT\nRETURN\n\n"
                          '@COM604(ARG)\nIF ARG == 0\n    PRINTL 路线未开放\n    REPEAT 64\n        CALL ROUTE_NOTICE\n'
                          '        TINPUT 80, -1, 0, ""\n    REND\n    RETURN\nENDIF\n'
                          'PRINTBUTTON "渡口", 23\nPRINTL\nIF ARG == 99\n    PRINTBUTTON "返回标题", ARG\nELSE\n    PRINTBUTTON "回去", ARG\nENDIF\nPRINTL\n'
                          "INPUT\nPRINTFORML 已返回 {RESULT}\nWAIT\nRETURN\n\n@ROUTE_NOTICE\nPRINTL 暂无通行路线\nRETURN\n", encoding="utf-8-sig")
        region = root / "region.json"
        region.write_text(json.dumps({"Adapter": "tw-a-4910", "Id": "ui-neutral-navigation",
            "Files": {"ERB/MAIN.ERB": hashlib.sha256(source.read_bytes()).hexdigest()}}), encoding="utf-8")
        result = subprocess.run([
            executable, "--headless", "--path", str(project), "res://Next/NextWorkbench.tscn",
            "--", "--next-map-input-test", "--next-window-size=1280x720", "--game-root=" + str(game),
            "--next-region=" + str(region)
        ], cwd=project, env=probe_environment(root, root), capture_output=True,
            text=True, encoding="utf-8", errors="replace", timeout=80)
    print(result.stdout)
    print(result.stderr)
    validate_map_input(result)


def validate_map_input(result: subprocess.CompletedProcess[str]) -> None:
    check_clean_exit(result)
    lines = result.stdout.splitlines()
    for witness in (
        "ERATW_MOD_TAB:PASS draft=true undo=true explicitRefresh=true sameWait=true",
        "ERATW_MOD_PREVIEW:PASS quick=true reading=true modal=true sameWait=true",
        "ERATW_HOME_NOTICE:PASS mouse=true keyboard=true offset=true focus=true",
        "ERATW_DISTINCT_COMMANDS:PASS names=true keyboard=true freshWait=true",
        "ERATW_SCROLL_MAP_PROJECTION:PASS neutral=true mountedN01=false realScrollView=true "
        "preferred=COM400,OTHERREGIONS fallback=true focus=true reopened=false sameWait=true",
        "ERATW_MAP_LIVE:PASS privacy=true rejectedOnce=true restored=true value=23 plain=100 signed=-1",
    ):
        if lines.count(witness) != 1:
            raise RuntimeError("Missing or repeated live map check: " + witness)


def exercise_startup_recovery(executable: str, project: Path, fixture: Path) -> None:
    """Rejected startup is inert; only unscoped launches can reselect a game."""
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="eratw-startup-") as name:
        root = Path(name)
        invalid = root / "not-a-game"
        invalid.mkdir()
        reviewed_fixture = root / "original-fixture"
        shutil.copytree(fixture, reviewed_fixture)
        # Both candidates are recognized media roots. Recovery must switch
        # sources even though the original command line still names the first.
        for candidate in (invalid, reviewed_fixture):
            (candidate / "bad").mkdir(exist_ok=True)
        entry = [executable, "--headless", "--path", str(project), "res://Next/NextWorkbench.tscn",
                 "--", "--game-root=" + str(invalid)]
        environment = probe_environment(root)
        environment.pop("ERATW_MEDIA_ROOT", None)
        environment.pop("PA_SOURCE", None)

        def run_args(*options):
            verify_modern_entries(project)
            return subprocess.run([*entry, *options], cwd=project, env=environment, capture_output=True,
                                  text=True, encoding="utf-8", errors="replace", timeout=30)
        normal = run_args()
        if normal.returncode != 2 or "invalid_era_game_directory" not in normal.stderr:
            raise RuntimeError("Bare headless startup no longer returns the expected failure.")
        probe = "--next-startup-recovery-test=" + str(reviewed_fixture)
        recovery = run_args(probe)
        if recovery.returncode or "ERATW_STARTUP_RECOVERY:PASS invalidStillBlocked=true originalStarted=true" not in recovery.stdout:
            raise RuntimeError("The Godot directory-selection recovery did not reach the original VM.\n" +
                               recovery.stdout[-5000:] + recovery.stderr[-5000:])
        endpoint = root / "must-not-open.json"
        scoped = run_args(probe, "--next-control=" + str(endpoint))
        if scoped.returncode != 2 or endpoint.exists() or "ERATW_STARTUP_SCOPED:PASS noReselect=true noHost=true" not in scoped.stdout:
            raise RuntimeError("A scoped failed launch was allowed to carry configuration to another game.\n" +
                               scoped.stdout[-5000:] + scoped.stderr[-5000:])
        # An occupied endpoint must preserve its owner and leave only the
        # modern recovery panel. No directory switch or VM start is valid.
        endpoint.write_bytes(b"existing owner")
        entry[-1] = "--game-root=" + str(reviewed_fixture)
        watch = root / "watch.json"
        watch.write_text("{}", encoding="utf-8")
        # Godot runs from project. A relative game root must resolve its own media.
        if reviewed_fixture.drive == project.drive:
            entry[-1] = "--game-root=" + os.path.relpath(reviewed_fixture, project)
        malformed = run_args(probe, "--next-watch=" + str(watch))
        entry[-1] = "--game-root=" + str(reviewed_fixture)
        if (malformed.returncode != 2 or
                "ERATW_WATCH_FAILURE:PASS detail=true packageMessage=true" not in malformed.stdout or
                "ERATW_STARTUP_SCOPED:PASS noReselect=true noHost=true" not in malformed.stdout):
            raise RuntimeError("Observation failure lost its repair instructions or escaped scope.\n" +
                               malformed.stdout[-1500:] + malformed.stderr[-1500:])
        occupied = run_args(probe, "--next-control=" + str(endpoint))
        if (occupied.returncode != 2 or endpoint.read_bytes() != b"existing owner" or
                list(root.glob(".*.endpoint.tmp")) or
                "ERATW_STARTUP_SCOPED:PASS noReselect=true noHost=true" not in occupied.stdout or
                "local_control_unavailable" not in occupied.stderr):
            raise RuntimeError("Occupied control endpoint did not recover safely.\n" + occupied.stderr[-1500:])
        print("ERATW_STARTUP:PASS headlessFailure=true reselectOriginal=true scopedBlocked=true endpointPreserved=true")


def import_host(project: Path) -> None:
    """Import the just-built host once before any runtime probes."""
    verify_modern_entries(project)
    executable = os.environ['GODOT_BIN']
    project = project.resolve()
    editor_args = ['--headless', '--path', str(project), '--editor', '--import', '--quit']
    console = Path(executable)
    if os.name == 'nt' and console.name.endswith('_console.exe'):
        # The Windows console shim can outlive an editor that finished importing.
        # Import through the sibling editor, preserving its exit code and deadline.
        editor = console.with_name(console.name.removesuffix('_console.exe') + '.exe')
        with tempfile.TemporaryDirectory(prefix='eratw-native-import-') as directory:
            log = Path(directory) / 'editor.log'
            try:
                subprocess.run([str(editor), *editor_args, '--log-file', str(log)],
                               cwd=project, check=True, timeout=240)
            finally:
                if log.is_file():
                    print(log.read_text(encoding='utf-8', errors='replace'), end='')
    else:
        subprocess.run([executable, *editor_args], cwd=project, check=True, timeout=240)


def run(project: Path, *, prepared_host: bool = False) -> None:
    verify_modern_entries(project)
    project = project.resolve()
    if not prepared_host:
        import_host(project)
    executable = os.environ['GODOT_BIN']
    # Each run gets a separate game directory. Saves/config cannot escape into a
    # user's installation or pollute the following preview's starting state.
    with tempfile.TemporaryDirectory(prefix='eratw-native-preview-') as temporary:
        baseline = Path(temporary) / 'baseline'
        edited = Path(temporary) / 'edited'
        fixture = project / 'Next/fixture'
        shutil.copytree(fixture, baseline)
        shutil.copytree(fixture, edited)
        appearance = Path(temporary) / 'preferences' / 'appearance.json'
        results = [execute(executable, project, baseline, 'NEXT_READY', appearance, 'write')]
        exercise_scroll_canvas(executable, project, fixture)
        exercise_map_input(executable, project, fixture)
        exercise_startup_recovery(executable, project, fixture)
        relative = 'ERB/MAIN.ERB'
        source = edited / relative
        original = source.read_bytes()
        document = author(edited, {'operation': 'read', 'path': relative})
        old = 'NEXT_READY'
        replacement = 'NEXT_READY_AUTHOR_早安🙂'
        start = original.index(old.encode('utf-8'))
        request = {'operation': 'propose', 'path': relative,
                   'expected_revision': document['revision'],
                   'edits': [{'start': start, 'end': start + len(old),
                              'expected': old, 'replacement': replacement}]}
        proposal = author(edited, request)
        if not proposal['changed'] or replacement not in proposal['diff']:
            raise AssertionError('Authoring proposal did not contain the reviewed edit.')
        request['operation'] = 'apply'
        applied = author(edited, request, write=True)
        if applied['revision'] != proposal['revision']:
            raise AssertionError('Applied source differs from the reviewed proposal.')
        results.append(execute(executable, project, edited, replacement, appearance, 'read'))
        author(edited, {'operation': 'restore', 'path': relative,
                       'expected_revision': applied['revision'],
                       'backup_revision': document['revision']}, write=True)
        if source.read_bytes() != original:
            raise AssertionError('Native preview source did not restore byte-for-byte.')
        records = author(edited, {'operation': 'recoveries', 'path': relative})
        if records['errors']:
            raise AssertionError('Recovery record enumeration failed: ' + str(records['errors']))
        record = next(item for item in records['records'] if item['recovery_id'] == applied['recovery_id'])
        if record['status'] != 'committed':
            raise AssertionError('Normal author write was not recorded as committed.')
        materials = {item['name']: item for item in record['materials']}
        selected = materials['proposal.bin']
        recovery_request = {'path': relative, 'recovery_id': record['recovery_id'],
                            'material': selected['name'], 'material_revision': selected['revision']}
        recovered_text = author(edited, {'operation': 'read_recovery', **recovery_request})
        if replacement not in recovered_text['text']:
            raise AssertionError('Reviewed recovery proposal lost the edited text.')
        recovered = author(edited, {'operation': 'recover', 'expected_revision': document['revision'],
                                    **recovery_request}, write=True)
        unsupported = Path(temporary) / 'unknown-appearance.json'
        unsupported.write_text('{"version":99,"palette":"future"}', encoding='utf-8')
        results.append(execute(executable, project, edited, replacement, unsupported, 'unknown'))
        legacy = Path(temporary) / 'legacy-appearance.json'
        legacy.write_text('{"version":1,"palette":"blue-hour"}', encoding='utf-8')
        results.append(execute(executable, project, edited, replacement, legacy, 'legacy'))
        malformed = Path(temporary) / 'malformed-appearance.json'
        malformed.write_text('{"version":2,"palette":"blue-hour","typeface":"cjk-serif",'
                             '"accent":null,"accent":"#222F3D"}', encoding='utf-8')
        results.append(execute(executable, project, edited, replacement, malformed, 'malformed'))
        displaced = materials[record['displaced']]
        author(edited, {'operation': 'recover', 'path': relative,
                       'expected_revision': recovered['revision'], 'recovery_id': record['recovery_id'],
                       'material': displaced['name'], 'material_revision': displaced['revision']}, write=True)
        if source.read_bytes() != original:
            raise AssertionError('Actual displaced source did not recover byte-for-byte.')
        print('ERATW_AUTHOR_NATIVE:PASS ' + json.dumps({
            'stages': ['read', 'propose', 'apply', 'real-VM-preview', 'restore',
                       'recoveries', 'read_recovery', 'recover-proposal',
                       'real-VM-recovered-preview', 'recover-displaced'],
            'sourceSha256': hashlib.sha256(original).hexdigest(), 'runs': results,
            'scope': 'original neutral fixture; not full private-game compatibility'
        }, ensure_ascii=False))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('project', type=Path)
    parser.add_argument('--prepared-host', action='store_true',
                        help='Reuse the host built and imported from this checkout in the same CI job.')
    args = parser.parse_args()
    run(args.project, prepared_host=args.prepared_host)
