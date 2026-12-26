"""Offline CLI and receipt tests. No engine, reference executable or real measurement."""
from fractions import Fraction
import hashlib
import json
from pathlib import Path
import sys

import pytest

from tools import benchmark_kojo as bench


@pytest.fixture
def paths(tmp_path, monkeypatch):
    root = tmp_path / "local paths"
    game, project, bundle = root / "game", root / "host", root / "mounted"
    dll = ".godot/mono/temp/bin/Debug/gemuera-c#.dll"
    engine = "Godot_v4.7-stable_mono_win64.exe"
    pack = root / "native.etw"
    for path in (project / dll, project / "Next/NextWorkbench.tscn", project / "project.godot",
                 bundle / "host" / dll, root / engine, bundle / "engine" / engine,
                 root / "ref.py", root / "rev23.exe", game / "CSV/GAMEBASE.CSV",
                 pack, bundle / "mount/n01/native.etw"):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"ETWKJ001test" if path.name == pack.name else b"fixture")
    (project / ".godot/imported").mkdir()
    receipt = dict(coreBytes=12, compatBytes=0, textBytes=0, indexBytes=0, metadataBytes=0,
                   fileBytes=12, totalUpperBound=12, pendingRouteRawBudget=0, bootable=True,
                   publishable=True, packageSha256=hashlib.sha256(pack.read_bytes()).hexdigest())
    pack.with_suffix(".etw.report.json").write_text(json.dumps(receipt), encoding="utf-8-sig")
    values = dict(PA_GAME=game, PA_NEXT=project, PA_BUNDLE=bundle, PA_OUT=root / "out",
                  GODOT_BIN=root / engine, PA_REF=root / "ref.py", PA_REV23=root / "rev23.exe")
    for name, path in values.items():
        monkeypatch.setenv(name, str(path))
    for name in ("PA_REF_SHA256", "PA_REV23_SHA256", "PA_SOURCE"):
        monkeypatch.delenv(name, raising=False)
    monkeypatch.chdir(root)
    return values


def host_row(number, ms=650):
    return dict(coldId=str(number), kojoEnabled=False, machine="test", configuration="one",
                clockId="mono", clockHz=1000, cold=True, coldEvidence="fixture only",
                background=dict(cpu=0, disk=0, sync=False, antivirus=False), intervals={},
                ticks=dict(process=10, engine=100, resources=200, draw=400, init=500, input=ms + 10))


def messages(capsys):
    return [json.loads(line) for line in capsys.readouterr().out.splitlines()]


def test_host_only_no_package_and_strict_threshold(paths, monkeypatch, capsys):
    for key in ("PA_REF", "PA_REV23", "PA_BUNDLE"):
        monkeypatch.delenv(key)
    Path("native.etw").unlink()
    calls = []

    def observe(command, cwd, data, entry, mode, number, stage, cases, digest):
        assert mode == "host" and digest is None
        assert command[0] == str(paths["GODOT_BIN"]) and cwd == paths["PA_NEXT"]
        assert "--headless" not in command and not any(".etw" in x for x in command)
        assert data.is_relative_to(paths["PA_OUT"])
        calls.append(number)
        return host_row(number, 647 + number)

    monkeypatch.setattr(bench, "_run", observe)
    assert bench.main(["--host-only"]) == 0
    rows = messages(capsys)
    assert calls == [1, 2, 3, 4, 5]
    assert rows[-1]["T_host"] == [648, 649, 650, 651, 652]
    assert rows[-1]["over650"] == [4, 5]
    assert rows[-1]["status"] == "HOST_ONLY" and rows[-1]["paired"] == "UNVERIFIED"
    assert not any(row["status"] == "PASS" for row in rows)


@pytest.mark.parametrize("field,value", [("coldId", "1"), ("machine", "other"),
                                         ("coldEvidence", ""), ("kojoEnabled", True)])
def test_host_only_stops_on_invalid_round(paths, monkeypatch, capsys, field, value):
    calls = []

    def observe(*args):
        number = args[5]
        calls.append(number)
        row = host_row(number)
        if number == 2:
            row[field] = value
        return row

    monkeypatch.setattr(bench, "_run", observe)
    assert bench.main(["--stage", "baseline", "--host-only"]) == 2
    assert messages(capsys)[-1]["status"] == "MEASURE_INVALID"
    assert calls == [1, 2]


@pytest.mark.parametrize("options", [
    [], ["--package", "native.etw"], ["--stage", "baseline"],
    ["--stage", "other", "--package", "native.etw"],
    ["--stage", "baseline", "--case", "day", "--package", "native.etw"],
    ["--stage", "final", "--package", "native.etw", *(["--case", "title"] * 8)],
    ["--stage", "final", "--host-only"], ["--host-only", "--package", "native.etw"],
])
def test_invalid_options_rejected(options):
    with pytest.raises(SystemExit) as exc:
        bench.main(options)
    assert exc.value.code == 2


@pytest.mark.parametrize("stage,custom", [("baseline", False), ("final", False), ("final", True)])
def test_cli_pair_plan_with_real_paths_and_bom_report(paths, monkeypatch, capsys, stage, custom):
    options = ["--stage", stage, "--package", "native.etw"]
    windows = list(bench._BASELINE if stage == "baseline" else bench._FINAL)
    if custom:
        windows.reverse()
        for window in windows:
            options.extend(["--case", window])
    calls = []

    def observe(command, cwd, data, entry, mode, number, selected, cases, digest):
        calls.append(mode)
        assert Path(command[0]) == Path(sys.executable)
        assert command[1:4] == ["-B", "-X", "utf8"]
        assert Path(command[4]).name == "run_player.py"
        assert Path(command[command.index("--n01-pack") + 1]) == Path("native.etw").resolve()
        assert cases == windows and stage == selected and digest
        assert data.is_relative_to(paths["PA_OUT"] / ("W3" if stage == "baseline" else "W5/final"))
        raise ValueError("deliberately no observer")

    monkeypatch.setattr(bench, "_run", observe)
    assert bench.main(options) == 2
    assert calls == ["host"]
    assert "deliberately no observer" in messages(capsys)[-1]["detail"]


def test_invalid_local_inputs_before_launch(paths, monkeypatch, capsys):
    monkeypatch.setattr(bench, "_run", lambda *a: pytest.fail("no launch allowed"))
    options = ["--package", "native.etw", "--stage", "baseline"]
    for name in paths:
        with monkeypatch.context() as m:
            m.delenv(name)
            assert bench.main(options) == 2
            assert name in messages(capsys)[-1]["missing"]
    monkeypatch.setenv("PA_NEXT", "host")
    assert bench.main(options) == 2
    assert "absolute local" in messages(capsys)[-1]["detail"]
    monkeypatch.setenv("PA_NEXT", str(paths["PA_NEXT"]))
    (paths["PA_GAME"] / "CSV/unexpected.erb").touch()
    assert bench.main(options) == 2
    assert "CSV" in messages(capsys)[-1]["detail"]


def test_unverified_unimported_host(paths, monkeypatch, capsys):
    (paths["PA_NEXT"] / ".godot/imported").rmdir()
    monkeypatch.setattr(bench, "_run", lambda *a: pytest.fail("no launch allowed"))
    assert bench.main(["--host-only"]) == 2
    assert "import" in messages(capsys)[-1]["detail"]


def test_interval_union_and_last_ready_instant():
    host, full = host_row(1), host_row(2)
    for row in host, full:
        row.update(entry="developer", round=1, packageSha256="pin", clockHz=3000)
    host.update(intervals={"binding": [[100, 120]]}, correspondence={"binding": "common work"})
    full.update(kojoEnabled=True, firstSentence=900,
                intervals={"index": [[10, 100]], "boot": [[90, 200]], "binding": [[180, 300]]})
    full["ticks"].update(index=100, boot=200, binding=300, draw=761)
    pair = bench._pair(host, full)
    assert pair["U_base"] == 20 and pair["U_full"] == 290
    assert pair["T_kojo"] == 90 and pair["T_full"] == Fraction(751, 3)
    host["intervals"]["binding"] = [[10, 500]]
    with pytest.raises(ValueError, match="negative"):
        bench._pair(host, full)


def test_invalid_observer_never_published_as_a_sample(tmp_path, monkeypatch, capsys):
    data = tmp_path / "run"

    def ready(*args, **kwargs):
        if args[0] == "REQUEST":
            (data / "ready.json").write_text(json.dumps(dict(
                request=kwargs["request"], isolated=True, kojoEnabled=False, coldId="cold-1")))
        else:
            pytest.fail("unbound measurement escaped validation")

    def child(*args, **kwargs):
        row = dict(json.loads(kwargs["env"]["ERATW_W3_REQUEST"]), schema="w3-launch-v1",
                   isolated=True, kojoEnabled=False, lost=0, coldId="wrong-id")
        (data / "observation.json").write_text(json.dumps(row))
        return bench.subprocess.CompletedProcess(args, 0)

    monkeypatch.setattr(bench, "_emit", ready)
    monkeypatch.setattr(bench.subprocess, "run", child)
    with pytest.raises(ValueError, match="control mismatch"):
        bench._run(["not-launched"], tmp_path, data, "developer", "host", 1, "baseline", ["title"], None)


def test_mismatched_report_pin_stops_before_observer(paths, monkeypatch, capsys):
    path = Path("native.etw.report.json")
    report = json.loads(path.read_text(encoding="utf-8-sig"))
    report["packageSha256"] = "f" * 64
    path.write_text(json.dumps(report))
    monkeypatch.setattr(bench, "_run", lambda *args: pytest.fail("wrong report"))
    assert bench.main(["--package", "native.etw", "--stage", "final"]) == 1
    assert messages(capsys)[-1]["status"] == "FAIL"


@pytest.mark.parametrize("stage", ["baseline", "final"])
def test_offline_all_ten_pairs_and_references(paths, monkeypatch, capsys, stage):
    """Exercise the whole pairing loop using synthetic observations, never launching the fixture."""
    sequence = []

    def sample(command, cwd, data, entry, mode, number, selected, cases, digest):
        sequence.append((entry, number, mode))
        assert selected == stage and cases == list(bench._BASELINE if stage == "baseline" else bench._FINAL)
        assert digest == hashlib.sha256(b"ETWKJ001test").hexdigest()
        if entry == "mounted":
            assert Path(command[4]).name == "run_mounted_trial.py"
            assert Path(command[command.index("--bundle") + 1]) == paths["PA_BUNDLE"]
            assert Path(command[-1]) == data / "player"
        if mode == "reference":
            assert Path(command[-1]) == paths[entry]
        row = host_row(len(sequence))
        event = dict(id=1, input="a", trigger="x", output="y", effects=[], playerWait=0,
                     cpu=1, gc=0, decode=1, condition=1, format=1, render=1,
                     elapsed=20 if mode == "reference" else 10)
        row.update(entry=entry, round=number, packageSha256=digest, events=[event], unreachable=[],
                   rngBeforeFirstDraw={"seed": 4981 if number % 2 else 261127},
                   windows={k: dict(treeDeduplicated=True, intervalMs=1, stableStart=0, stableStop=2,
                                    residentBytes=[100, 110]) for k in cases})
        if mode == "full":
            row["ticks"].update(index=120, boot=225, binding=325, input=910)
            row.update(kojoEnabled=True, firstSentence=950, hot={}, legacyFallbacks=0, stringReinterpretations=0,
                       intervals={"index": [[10, 120]], "boot": [[110, 225]], "binding": [[225, 325]]},
                       requiredSidecarBytes=10, crossAuthorReentry=True, steadyInputs=["x"], warmInputs=["x"])
        return row

    monkeypatch.setattr(bench, "_run", sample)
    monkeypatch.setattr(bench, "_hot", lambda row: True)
    assert bench.main(["--stage", stage, "--package", "native.etw"]) == 0
    rows = messages(capsys)
    assert sequence == [(name, i, mode) for entry in ["developer", "mounted"] for i in range(1, 6)
                        for name, mode in [(entry, "host"), (entry, "full"),
                                           ("PA_REF", "reference"), ("PA_REV23", "reference")]]
    assert [r["T_kojo"] for r in rows if r["status"] == "PAIR"] == [315] * 10
    assert len([r for r in rows if r["status"] == "RANGE"]) == 6
