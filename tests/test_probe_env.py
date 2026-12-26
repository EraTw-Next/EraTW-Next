"""The local probe only locates inputs. No candidate binary is executed."""
import json
import os
from pathlib import Path

import pytest


@pytest.fixture
def isolated(tmp_path, monkeypatch):
    for key in ("PA_SOURCE", "PA_OUT", "PA_REF", "PA_REV23", "PA_BUNDLE", "PA_NEXT",
                "PA_GAME", "GODOT_BIN", "FFMPEG_BIN", "ERATW_FFMPEG_DIR", "ffmpeg"):
        monkeypatch.delenv(key, raising=False)
    monkeypatch.setenv("LOCALAPPDATA", str(tmp_path))
    monkeypatch.setenv("PATH", str(tmp_path))
    return tmp_path


def test_discover_without_running_candidates(isolated):
    from tools.signoff import probe_env

    out, source = isolated / "phase-a", isolated / "source"
    paths = {"PA_REF": source / "Emuera_skiaV18.0.1_x64.exe",
             "GODOT_BIN": isolated / "engine/Godot_v4.7-stable_mono_win64/Godot_v4.7-stable_mono_win64.exe",
             "ffmpeg": isolated / "Microsoft/WinGet/Packages/Gyan.FFmpeg_Test/ffmpeg-9/bin/ffmpeg.exe",
             "PA_REV23": isolated / "rev23/launch.py"}
    for p in [*paths.values(), isolated / "bundle/mount/n01/native.etw"]:
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(b"do not run")
    assert probe_env.main(["--source", str(source), "--out", str(out), "--search-root", str(isolated)]) == 0
    result = json.loads((out / "LOCAL_ENV_PROBE.json").read_text(encoding="utf-8"))
    assert all(Path(result[key]) == path for key, path in paths.items())
    assert Path(result["PA_BUNDLE"]) == isolated / "bundle"
    assert not list(source.glob("*.json"))
    assert "PA_REF" not in os.environ


def test_explicit_paths_priority_and_missing_inputs(isolated, monkeypatch):
    from tools.signoff import probe_env

    p = isolated / "chosen ref.py"
    p.touch()
    (isolated / "Emuera.exe").touch()
    (isolated / "rev23.files.csv").touch()
    monkeypatch.setenv("PA_REF", str(p))
    monkeypatch.setenv("PA_BUNDLE", str(isolated))
    monkeypatch.setenv("PA_REV23", str(isolated / "rev23.files.csv"))
    found = probe_env.probe(isolated, [isolated])
    assert found["PA_REF"] == str(p)
    assert found["PA_BUNDLE"] is None and found["PA_REV23"] is None
    assert {"PA_REV23", "PA_BUNDLE"} <= set(found["missing"])
