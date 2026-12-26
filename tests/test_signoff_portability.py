"""Linux/POSIX contract tests without starting a game, build or external service."""
from pathlib import Path
import json
import os
import subprocess
import sys

import pytest

from tools import phase_a_e2e as w5
from tools.signoff import asset_budget_audit, live_bridge, probe_env

ROOT = Path(__file__).resolve().parents[1]
LINUX = "Godot_v4.7-stable_mono_linux.x86_64"


def test_import_signoff_without_windows_bindings(tmp_path):
    script = (
        "import sys; sys.path.insert(0, sys.argv[1]); sys.modules['ctypes']=None; "
        "from tools.signoff import probe_env, asset_budget_audit, live_bridge, package_rc, run_phase_a_signoff; "
        "from tools import phase_a_e2e"
    )
    p = subprocess.run([sys.executable, "-I", "-B", "-c", script, str(ROOT)], cwd=tmp_path,
                       capture_output=True, text=True, timeout=15)
    assert p.returncode == 0, p.stderr


def test_native_instance_reports_missing_launch_environment(monkeypatch, capsys):
    monkeypatch.delenv("GODOT_BIN", raising=False)
    monkeypatch.setattr(sys, "argv", ["phase_a_e2e.py", "--native-instance", "host", "game", "pack", "store"])
    assert w5.main() == 2
    result = json.loads(capsys.readouterr().out)
    assert result["status"] == "UNVERIFIED" and "GODOT_BIN" in str(result)


def test_probe_finds_linux_engine_and_tools_without_running(tmp_path, monkeypatch):
    for key in ("PA_REF", "PA_REV23", "PA_BUNDLE", "GODOT_BIN", "FFMPEG_BIN", "TEMP", "LOCALAPPDATA"):
        monkeypatch.delenv(key, raising=False)
    monkeypatch.setenv("PATH", str(tmp_path))
    monkeypatch.setenv("ERATW_FFMPEG_DIR", str(tmp_path / "tool chain"))
    monkeypatch.setattr(probe_env, "POSIX", True, raising=False)
    paths = {"GODOT_BIN": tmp_path / "bundle/engine" / LINUX,
             "PA_REF": tmp_path / "source/Emuera", "PA_REV23": tmp_path / "rev23/launch",
             "ffmpeg": tmp_path / "tool chain/ffmpeg"}
    for path in [*paths.values(), tmp_path / "bundle/mount/n01/native.etw"]:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"inert fixture")
        path.chmod(0o755)
    result = probe_env.probe(tmp_path / "source", [tmp_path])
    assert {name: result[name] for name in paths} == {k: str(v) for k, v in paths.items()}
    monkeypatch.setenv("PA_REF", str(paths["PA_REF"]))
    assert not any("PA_REF" in line for line in asset_budget_audit.audit(reference=paths["PA_REF"])["reasons"])
    assert not probe_env.is_launcher(tmp_path / "bundle/mount/n01/native.etw")
    if os.name == "posix":
        paths["PA_REF"].chmod(0o644)
        assert not probe_env.is_launcher(paths["PA_REF"])


def test_live_bundle_auto_selects_linux_binary(tmp_path, monkeypatch):
    for name in ("PA_OUT", "PA_REF_SHA256"):
        monkeypatch.delenv(name, raising=False)
    bundle = tmp_path / "bundle"
    package = bundle / "mount/n01/native.etw"
    engine = bundle / "engine" / LINUX
    for p in (engine, package, bundle / "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll"):
        p.parent.mkdir(parents=True)
        p.write_bytes(b"ETWKJ001" + bytes(120))
    (tmp_path / "game/CSV").mkdir(parents=True)
    Path(str(package) + ".report.json").write_text(json.dumps(dict(bootable=True, publishable=True,
            titleBound=True, compiledUnits=1, fileBytes=128)))
    from types import SimpleNamespace
    args = SimpleNamespace(bundle=bundle, package=None, host=None, godot=None, game=tmp_path / "game",
                           reference=Path(sys.executable), next_driver=Path(__file__), ref_driver=Path(__file__),
                           expected_sha256=w5.digest(package))
    assert live_bridge.paths(args)[2] == engine


def test_posix_process_group_and_pid_evidence(tmp_path):
    # Exercise setsid and /proc on Linux. Both kernels must reject an out-of-range PID.
    if sys.platform.startswith("linux"):
        with live_bridge._tree([sys.executable, "-I", "-c", "import sys; sys.stdin.read()"],
                               tmp_path, os.environ.copy()) as (proc, job):
            assert os.getpgid(proc.pid) == proc.pid and job is None
            live_bridge._live_image({"evidence": {"enginePid": proc.pid}},
                                    {"side": "NEXT", "godot": sys.executable}, proc, job)
            with pytest.raises(w5.Gap):
                live_bridge._live_image({"evidence": {"enginePid": os.getpid()}},
                                        {"side": "NEXT", "godot": sys.executable}, proc, job)
        assert proc.poll() is not None
    with pytest.raises(w5.Gap):
        live_bridge._live_image({"evidence": {"enginePid": 2**64}},
                                {"side": "NEXT", "godot": sys.executable}, None, None)
