"""Exercise the four offline delivery CLIs with an encoded one-entry SYSTEM_TITLE."""
import hashlib
import json
import os
import shutil
import subprocess
import sys

import pytest

from test_package_rc import inputs, portable_python
from tools.run_mounted_trial import register_candidate
from tools.signoff import package_rc as rc


def run(command, code=0):
    child = subprocess.run(list(map(str, command)), cwd=rc.ROOT, capture_output=True, encoding="utf-8", timeout=8)
    assert child.returncode == code, (child.stdout, child.stderr)
    return child


def cli(module, *args, code=0):
    return run([sys.executable, "-B", "-m", "tools.signoff." + module, *args], code)


@pytest.mark.parametrize("external", [False, True], ids=["bundled", "external"])
def test_delivery_pipeline(inputs, tmp_path, monkeypatch, external):
    build, source = tmp_path / "built shell", tmp_path / "source"
    pack, sidecar = tmp_path / "native.etw", tmp_path / "art.zip"
    if os.name == "posix":
        for old, new in [(rc.ENGINE, rc.LINUX_ENGINES[0]), (rc.PYTHON, rc.LINUX_PYTHON),
                         ("runtime/dotnet/host/fxr/9.0.0/hostfxr.dll", "runtime/dotnet/host/fxr/9.0.0/libhostfxr.so"),
                         ("runtime/dotnet/shared/Microsoft.NETCore.App/9.0.0/coreclr.dll",
                          "runtime/dotnet/shared/Microsoft.NETCore.App/9.0.0/libcoreclr.so"),
                         ("runtime/ffmpeg/ffmpeg.exe", "runtime/ffmpeg/ffmpeg"),
                         ("runtime/ffmpeg/ffprobe.exe", "runtime/ffmpeg/ffprobe")]:
            target = build / new
            target.parent.mkdir(parents=True, exist_ok=True)
            (build / old).rename(target)
            target.chmod(0o755)
    game = tmp_path / "game"
    (game / "CSV").mkdir(parents=True)
    table = "CSV/GAMEBASE.CSV"
    shutil.copyfile(source / table, game / table)
    assert (source / "CSV/extra.als").is_file()
    shutil.copyfile(tmp_path / "shipped.pak", source / "resources.pak")
    bundle = tmp_path / "mount-fixture"
    pin = register_candidate(bundle, game, pack)["pack_sha256"]
    assert pack.read_bytes()[:8] == b"ETWKJ001"
    common = ["--pack", pack, "--source", source, "--script-resource", sidecar]
    environment = ["--bundle", bundle, "--reference", tmp_path / "no-real-reference"]
    size = pack.stat().st_size + sidecar.stat().st_size
    audit = json.loads(cli("asset_budget_audit", *common, *environment, "--format", "json", code=2).stdout)
    assert audit["script_payload_bytes"] == size and audit["headroom_bytes"] == rc.LIMIT - size
    assert audit["status"] == "UNVERIFIED" and any("PA_REF" in reason for reason in audit["reasons"])
    dry = json.loads(cli("run_phase_a_signoff", *common, *environment, "--dry-run", "--expected-sha256", pin,
                         "--out", tmp_path / "signoff", code=2).stdout)
    assert dry["dry_run"] and set(dry["hard_gates"].values()) == {"UNVERIFIED"}
    out = tmp_path / "release-candidate"
    cli("package_rc", *inputs, "--game", game, "--expected-sha256", pin, "--out", out,
        *(["--external-runtime"] if external else []))
    manifest = json.loads((out / rc.MANIFEST).read_text())
    files = manifest["files"]
    assert manifest["external_runtime"] is external
    assert manifest["layers"]["script_payload"] == size
    assert sum(manifest["layers"].values()) == sum(p.stat().st_size for p in out.rglob("*") if p.is_file())
    assert files[rc.NATIVE]["sha256"] == pin and files["mount/tables/" + table]["layer"] == "runtime"
    assert not any(name.lower().endswith(".als") for name in files)
    if external:
        assert manifest["layers"]["media_assets"] == 0 and not (out / "engine").exists()
    else:
        for name in (rc.ARCHIVE, "mount/sound/theme.ogg", "mount/media/snake/scene.gif",
                     "mount/media/boot/Bad Apple!!.mp4"):
            assert files[name]["layer"] == "media_assets"
            assert files[name]["sha256"] == hashlib.sha256((out / name).read_bytes()).hexdigest()
        source.rename(tmp_path / "unmounted source")
        build.rename(tmp_path / "unmounted runtime")
    interpreter = sys.executable if external else out / (rc.LINUX_PYTHON if os.name == "posix" else rc.PYTHON)
    check = [interpreter, "-I", "-B", out / "Play.py", "--check"]
    assert rc.CHECKED in run(check).stdout
    if external:
        monkeypatch.delenv("PA_RUNTIME")
        assert "UNVERIFIED" in run(check, 2).stderr


def test_over_budget_actual_and_reserved_script_bytes(inputs, tmp_path):
    inputs += ["--out", str(tmp_path / "release-candidate")]
    pack = tmp_path / "native.etw"
    report = pack.with_suffix(".etw.report.json")
    data = json.loads(report.read_text(encoding="utf-8-sig"))
    archive = tmp_path / "art.zip"
    data["totalUpperBound"] = rc.LIMIT - archive.stat().st_size + 1
    report.write_text(json.dumps(data))
    assert "171,000,001 B" in cli("package_rc", *inputs, code=1).stderr
    data["totalUpperBound"] = data["fileBytes"]
    report.write_text(json.dumps(data))
    with archive.open("ab") as sidecar:
        sidecar.truncate(rc.LIMIT - pack.stat().st_size + 1)  # Sparse; must reject before reading it.
    assert "171,000,001 B" in cli("package_rc", *inputs, code=1).stderr
    assert not (tmp_path / "release-candidate").exists()


def test_no_formal_artifact_is_not_a_failed_or_signed_release(inputs, tmp_path):
    inputs += ["--out", str(tmp_path / "release-candidate")]
    (tmp_path / "native.etw.report.json").unlink()
    assert "UNVERIFIED" in cli("package_rc", *inputs, code=2).stderr
    (tmp_path / "native.etw").unlink()
    assert "UNVERIFIED" in cli("package_rc", *inputs, code=2).stderr
    assert not (tmp_path / "release-candidate").exists()
