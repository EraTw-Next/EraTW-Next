import ctypes
import json
import os
from pathlib import Path
import subprocess
import shutil
import sys
import time


def observer():
    request = json.loads(sys.stdin.readline())
    side = request["side"]
    for line in sys.stdin:
        step = json.loads(line)
        with open("inputs.txt", "a", encoding="utf8") as log:
            print(step, file=log)
        if step == "hang":
            child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(8)"])
            Path("child.pid").write_text(str(child.pid))
            time.sleep(8)
        rng = dict(algorithm="test", words=[1, 2], wordCount=2, cursor=1, draws=[], next=2)
        if os.environ.get("BRIDGE_TEST_DIFF") and side == "NEXT" and step == "move":
            rng["next"] = 9
        row = dict(step=step, side=side, seed=request["seed"], scene=request["scene"],
                   source=f"{side}.ERB:42", evidence={"enginePid":os.getpid(), "fixture":step}, gui=True, isolated=True, ai=False,
                   identity=request["identity"], presetSha256=None, input=None, options=[], wait=None,
                   output=["表示"], effects=[], state={"clock":1}, rng=rng, popupEvents=[])
        if step == "show":
            row.update(artText="   / 星", presentation="CharacterArtPopup", wrap=False,
                       monospace=True, inHistory=False, inDialogue=False, popupEvents=[{"show":"   / 星"}])
        if step == "close": row.update(popupVisible=False, popupEvents=[{"close":True}])
        print(json.dumps(row), flush=True)


if __name__ == "__main__":
    observer()
    sys.exit(0)

import pytest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.signoff import live_bridge as live


def pair(folder, scene, seed, actions, timeout=1.6):
    requests = {s:dict(side=s, scene=scene, seed=seed, steps=["start", *actions], preset=None,
                       entry="unused", game="unused", package="unused", godot="unused", identity=s)
                for s in live.SIDES}
    live.paired(requests, {s:Path(__file__) for s in live.SIDES}, folder, {s:s for s in live.SIDES},
                None, {}, {}, set(), timeout)


def test_two_seeds_collect_real_process_frames(tmp_path):
    for seed in live.w5.SEEDS:
        folder = tmp_path/str(seed)
        pair(folder, "FONT_AA_49", seed, ["show", "close"])
        for side in live.SIDES:
            rows = [json.loads(line) for line in (folder/side/"frames.jsonl").read_text("utf8").splitlines()]
            assert [r["step"] for r in rows] == ["start","show","close"]
            assert rows[0]["side"] == side and rows[0]["seed"] == seed
            assert rows[1]["artText"] == "   / 星" and rows[-1]["popupEvents"] == [{"close":True}]


def test_cli_stops_at_first_difference_and_reports_locations(tmp_path, monkeypatch, capsys):
    # All paths are test-only; this deliberately fails before W1 is complete.
    for key in ("PA_REF_SHA256","PA_REF_IMAGE","PA_PRESET","PA_NEXT","PA_SOURCE","PA_OUT"): monkeypatch.delenv(key,raising=False)
    bundle = tmp_path/"bundle"
    pack = bundle/"mount/n01/native.etw"
    host = bundle/"host/.godot/mono/temp/bin/Debug/gemuera-c#.dll"
    engine = bundle/"engine/Godot_v4.7-stable_mono_win64.exe"
    for f in (pack,host,engine):
        f.parent.mkdir(parents=True)
        f.write_bytes(b"ETWKJ001"+b"\0"*120)
    Path(str(pack)+".report.json").write_text(json.dumps(dict(bootable=True, titleBound=True, compiledUnits=1, fileBytes=128)))
    game = tmp_path/"game"
    (game/"CSV").mkdir(parents=True)
    story = tmp_path/"eirin.story"
    story.write_bytes("星\r\nA\r\n".encode("cp932"))
    ref = Path(sys.executable).resolve()
    shutil.copyfile(ref, engine)
    for key, value in {"PA_REF":ref, "PA_BUNDLE":bundle, "GODOT_BIN":ref, "PA_GAME":game,
                       "PA_REF_DRIVER":Path(__file__), "PA_NEXT_DRIVER":Path(__file__),
                       "BRIDGE_TEST_DIFF":"1"}.items(): monkeypatch.setenv(key,str(value))
    code = live.main(["--package",str(pack),"--expected-sha256",live.w5.digest(pack),"--story",str(story),
                      "--offset",str(story.read_bytes().index(b"A")),"--out",str(tmp_path/"evidence")])
    result = json.loads(capsys.readouterr().out)
    assert code == 1 and result["status"] == "FAIL"
    diff = result["firstDifference"]
    assert all(word in diff for word in ("W1/4981/5:move","REF.ERB:42","NEXT.ERB:42","/rng/next: REF=2 NEXT=9"))
    for side in live.SIDES:
        sent = (Path(result["traces"])/"0-4981"/side/"inputs.txt").read_text().splitlines()
        assert sent[-1] == "move" and "encounter" not in sent


def test_step_timeout_reaps_both_descendants(tmp_path):
    with pytest.raises(live.w5.Gap, match="hang.*timed out"):
        pair(tmp_path, "W1", 4981, ["hang", "never"], timeout=0.65)
    for side in live.SIDES:
        folder = tmp_path/side
        pid = int((folder/"child.pid").read_text())
        assert "never" not in (folder/"inputs.txt").read_text()
        if os.name == "nt":
            k = ctypes.windll.kernel32
            k.OpenProcess.restype = ctypes.c_void_p
            h = ctypes.c_void_p(k.OpenProcess(0x100000, False, pid))
            if h:
                try: assert k.WaitForSingleObject(h, 300) == 0
                finally: k.CloseHandle(h)
        else:
            try: os.kill(pid, 0)
            except ProcessLookupError: continue
            stat = Path(f"/proc/{pid}/stat")
            assert stat.exists() and stat.read_text().split(") ")[1][0] == "Z"


def test_missing_real_paths_are_unverified(tmp_path, monkeypatch, capsys):
    for k in ("PA_OUT","PA_REF","PA_BUNDLE","PA_GAME","PA_NEXT","PA_REF_DRIVER","PA_NEXT_DRIVER","GODOT_BIN"):
        monkeypatch.delenv(k,raising=False)
    assert live.main(["--package",str(tmp_path/"native.etw")]) == 2
    report = json.loads(capsys.readouterr().out)
    assert report["status"] == "UNVERIFIED" and not report["seeds"]
    assert all(x in report["missing"][0] for x in ("PA_REF","PA_BUNDLE","GODOT_BIN","native.etw"))


def test_isolated_or_invalid_receipt_cannot_start_live(tmp_path, monkeypatch, capsys):
    for name in ("PA_OUT", "PA_NEXT", "PA_SOURCE", "PA_REF_IMAGE", "PA_REF_SHA256"):
        monkeypatch.delenv(name, raising=False)
    bundle = tmp_path / "bundle"
    package = bundle / "mount/n01/native.etw"
    engine = bundle / "engine/Godot_v4.7-stable_mono_win64.exe"
    for path in [engine, package, bundle / "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll"]:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"ETWKJ001" + bytes(120))
    (tmp_path / "game/CSV").mkdir(parents=True)
    argv = ["--pack", str(package), "--bundle", str(bundle), "--game", str(tmp_path / "game"),
            "--godot", str(engine), "--expected-sha256", live.w5.digest(package),
            "--reference", sys.executable, "--ref-driver", __file__, "--next-driver", __file__]
    for receipt in [[], dict(bootable=True, publishable=False, titleBound=True, compiledUnits=1, fileBytes=128)]:
        Path(str(package) + ".report.json").write_text(json.dumps(receipt))
        assert live.main(argv) == 2
        data = json.loads(capsys.readouterr().out)
        assert "formal package" in data["missing"][0] and not data["completed"]
