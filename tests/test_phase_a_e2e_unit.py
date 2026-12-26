"""Public W5 workflow fixtures. No game, build, network or pack is run."""
import json
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from tools.phase_a_e2e import Difference, Gap, SEEDS, compare, main


def frame(step, scene, seed, side):
    return dict(step=step, scene=scene, seed=seed, side=side, gui=True, ai=False, isolated=True,
                identity=side, presetSha256=None, source="SCENE.ERB:9", evidence="fixture:line9",
                state={"clock":12}, output=["example"], effects=[], options=[], wait="choice",
                input=None, rng=dict(algorithm="fixture", words=[17,23], wordCount=2,
                                     cursor=1, draws=[], next=23))


# A local adapter fixture exercises actual CLI -> process -> UTF-8 JSON frames.
if __name__ == "__main__":
    req = json.loads(sys.stdin.readline())
    for line in sys.stdin:
        step = json.loads(line)
        if req["scene"] == "W1" and req["seed"] == 261127 and step == "encounter":
            (Path.cwd()/"extra-input").write_text(step)
        if req["scene"] != "W1":
            sys.exit(2)
        r = frame(step, req["scene"], req["seed"], req["side"])
        r.update(identity=req["identity"])
        if step == "start" and req["preset"]:
            r["presetSha256"] = "unexpected"
        if step in ("save","warm-title-load","cold-title-load"):
            r["state"]["savedWorld"] = {"room":7,"time":8}
        if step == "move" and req["seed"] == 261127 and req["side"] == "NEXT":
            r["rng"]["next"] = 8
        print(json.dumps(r), flush=True)
    sys.exit(0)

import pytest


def clear_inputs(monkeypatch):
    for name in ("PA_REF","PA_NEXT","PA_OUT","PA_BUNDLE","PA_GAME","PA_SOURCE","INPUT_ROOT"):
        monkeypatch.delenv(name, raising=False)


def paired(scene, steps, edit):
    rows = {side:[frame(step,scene,4981,side) for step in ["start",*steps]] for side in ("REF","NEXT")}
    edit(rows)
    pools = {scene:set()}
    compare(scene,4981,steps,rows["REF"],rows["NEXT"],{"REF":"REF","NEXT":"NEXT"},None,pools,{})
    return pools[scene]


def test_missing_machine_still_checks_cp932_story(monkeypatch,capsys):
    clear_inputs(monkeypatch)
    with TemporaryDirectory(dir=ROOT) as tmp:
        path = Path(tmp)/"U70728.story"
        raw = ";作者\r\nsay A\r\n;end\r\n".encode("cp932")
        path.write_bytes(raw)
        assert main(["--story",str(path),"--offset",str(raw.index(b"A")),"--encoding","cp932"]) == 2
        report = json.loads(capsys.readouterr().out)
        assert report["status"] == "UNVERIFIED" and report["completed"] == ["U70728-byte"]
        assert path.read_bytes() == raw


def test_driver_stops_at_first_second_seed_rng_difference(monkeypatch,capsys):
    clear_inputs(monkeypatch)
    with TemporaryDirectory(dir=ROOT) as tmp:
        root = Path(tmp)
        package = root/"mount"/"n01"/"native.etw"
        package.parent.mkdir(parents=True)
        package.write_bytes(b"ETWKJ001-fixture")
        for directory in ("host","project"):
            dll = root/directory/".godot/mono/temp/bin/Debug/gemuera-c#.dll"
            dll.parent.mkdir(parents=True)
            dll.write_bytes(b"fixture only")
        driver = str(Path(__file__).resolve())
        assert main(["--reference",driver,"--host",str(root/"project"),"--bundle",str(root),
                     "--package",str(package),"--game",str(root),"--out",tmp,
                     "--ref-driver",driver,"--next-driver",driver]) == 1
        report = json.loads(capsys.readouterr().out)
        assert report["completed"] == ["W1/4981"] and report["seeds"] == list(SEEDS)
        assert "W1/261127/5:move" in report["firstDifference"]
        assert "/rng/next: REF=23 NEXT=8" in report["firstDifference"]
        assert not list(root.rglob("extra-input"))


def test_natural_pool_coverage_counts_sites_not_draws_or_lines():
    def observations(rows):
        for frames in rows.values():
            frames[1]["rng"]["draws"] = [dict(unit="U62140",site=545,bound=6,value=5,group=6,cursor=n,next=3)
                                         for n in (1,2)]
    assert paired("U62140",["daily"],observations) == {545}


def test_slots_reject_equal_traces_from_one_process_claiming_cold_reads():
    steps = ["save-A","save-B","warm-A","warm-B","warm-A2","cold-A","cold-B","cold-A2"]
    def observations(rows):
        for frames in rows.values():
            for r in frames[1:]:
                n = int(r["step"].split("-")[1][0] == "B")
                r["state"]["savedWorld"] = dict(actor=n,author=n,time=n,room=n,items=[n],flags=[n],rng=[n])
                r["instance"] = "never-restarted"
    with pytest.raises(Gap,match="cold A/B/A"):
        paired("slots",steps,observations)


def test_character_art_preserves_leading_spaces():
    def observations(rows):
        rows["REF"][1]["artText"] = "  /\\\n A"
        rows["NEXT"][1].update(artText=" /\\\n A",presentation="CharacterArtPopup",wrap=False,monospace=True,
                               inDialogue=False,inHistory=False)
    with pytest.raises(Difference,match="artText"):
        paired("FONT_AA_49",["show"],observations)


def test_lily_must_represent_all_ten_visible_buttons_after_invalid_input():
    def observations(rows):
        for frames in rows.values():
            frames[1]["options"] = [{"value":n} for n in range(9)]
    with pytest.raises(Difference,match="visible-buttons/9"):
        paired("lily-U57361",["retry"],observations)


def test_live_forwards_arguments_and_exit_code_without_changing_native_mode(monkeypatch):
    from tools.signoff import live_bridge

    forwarded = []
    monkeypatch.setattr(live_bridge, "main", lambda args: forwarded.append(args) or 1)
    args = ["--package", "bundle path/native.etw", "--reference", "ref.py",
            "--seeds", "4981", "261127", "--timeout", "3"]
    assert main([*args[:2], "--live", *args[2:]]) == 1
    assert forwarded == [args]


def test_live_executable_entry_reports_missing_inputs(tmp_path, monkeypatch):
    import subprocess

    clear_inputs(monkeypatch)
    script = ROOT / "tools/phase_a_e2e.py"
    result = subprocess.run([sys.executable, "-B", "-X", "utf8", str(script),
                             "--live", "--pack", "native.etw"], cwd=tmp_path,
                            encoding="utf-8", capture_output=True)
    assert result.returncode == 2
    report = json.loads(result.stdout)
    assert report["status"] == "UNVERIFIED" and "PA_BUNDLE" in report["missing"][0]


def test_native_instance_still_launches_prepared_session(tmp_path, monkeypatch):
    from contextlib import nullcontext
    from types import SimpleNamespace
    from tools.n01 import launch

    host, game, package, store = (tmp_path / name for name in ("host", "game", "native.etw", "store"))
    received = []

    def prepare(*paths):
        assert paths == (game, package, store / "saves")
        return nullcontext(SimpleNamespace(game=game, env={"isolated": "1"},
                                           run=lambda cmd, **kw: received.append((cmd, kw)) or 7))

    monkeypatch.setattr(launch, "prepare", prepare)
    monkeypatch.setenv("GODOT_BIN", "engine")
    monkeypatch.setattr(sys, "argv", ["phase_a_e2e.py", "--native-instance", *map(str, (host, game, package, store))])
    assert main() == 7
    command, options = received[0]
    assert command[0] == "engine" and "--next-trial-acceptance" in command
    assert options == {"cwd": host, "env": {"isolated": "1"}}
