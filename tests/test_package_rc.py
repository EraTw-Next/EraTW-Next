"""Real miniature ETWKJ001 and CSV admission. The host and engine are inert test files."""
from hashlib import sha256
import json
import os
import shutil
from pathlib import Path
import subprocess
import sys
from zipfile import ZIP_DEFLATED, ZipFile

import pytest

from tools.n01 import launch
from tools.n01.binary_pack import encode_programs
from tools.n01.compiler import lower
from tools.n01.kojo_core import lower_unit


@pytest.fixture(scope="session")
def portable_python(tmp_path_factory):
    """A real isolated Python for Play.py. The Windows _pth is relocatable."""
    python = tmp_path_factory.mktemp("portable-python")
    shutil.copy2(sys.executable, python / "python.exe")
    if sys.platform == "win32":
        base = Path(sys.base_prefix)
        lib = f"python{sys.version_info.major}{sys.version_info.minor}"
        for name in (lib + ".dll", "python3.dll", "vcruntime140.dll"):
            if (base / name).is_file():
                shutil.copy2(base / name, python / name)
        for name in ("_bz2.pyd", "_lzma.pyd", "_hashlib.pyd", "libcrypto-3.dll", "select.pyd",
                     "_socket.pyd", "unicodedata.pyd", "_ctypes.pyd", "libffi-8.dll", "_decimal.pyd"):
            if (base / "DLLs" / name).is_file():
                shutil.copy2(base / "DLLs" / name, python / name)
        with ZipFile(python / (lib + ".zip"), "w", ZIP_DEFLATED) as archive:
            stdlib = base / "Lib"
            for folder in stdlib.iterdir():
                if folder.name in {"site-packages", "test", "idlelib", "ensurepip", "venv", "turtledemo"}:
                    continue
                for path in folder.rglob("*.py") if folder.is_dir() else [folder]:
                    if path.suffix == ".py":
                        archive.write(path, path.relative_to(stdlib).as_posix())
        (python / (lib + "._pth")).write_text(f"{lib}.zip\n.\n", encoding="ascii")
    return python


@pytest.fixture
def inputs(tmp_path, monkeypatch, portable_python):
    source, build = tmp_path / "source", tmp_path / "built shell"
    pack, assets = tmp_path / "native.etw", tmp_path / "shipped.pak"
    (source / "CSV").mkdir(parents=True)
    (source / "CSV/GAMEBASE.CSV").write_bytes(b"Code,1234\n")
    (source / "CSV/extra.als").write_bytes(b"not a CSV")
    (source / "sound").mkdir()
    (source / "sound/theme.ogg").write_bytes(b"music")
    (source / "resources.pak").write_bytes(b"large external source never shipped")
    script = b"@SYSTEM_TITLE\nPRINT winter\nRETURN\n"
    (source / "scene.erb").write_bytes(script)
    unit, = lower(script, author=False, aliases={})
    program = lower_unit(unit)
    spans = {s: [("scene.erb", sha256(script).hexdigest(), s)] for node in program.nodes for s in node.sources}
    report = {}
    tables = launch._native_tables({"GAMEBASE.CSV": b"Code,1234\n"})
    payload = encode_programs([program], {1: spans}, tables=tables, metrics=report)
    pack.write_bytes(payload)
    report.update(publishable=True, titleBound=True, compiledUnits=1, pendingRouteRawBudget=0,
                  totalUpperBound=len(payload), packageSha256=sha256(payload).hexdigest())
    pack.with_suffix(".etw.report.json").write_text(json.dumps(report), encoding="utf-8-sig")
    with ZipFile(assets, "w", ZIP_DEFLATED) as archive:
        archive.writestr("resources/test.webp", b"pixels" * 100)
    with ZipFile(tmp_path / "art.zip", "w", ZIP_DEFLATED) as archive:
        archive.writestr("art.txt", b"frame" * 100)
    # Use the test interpreter for the actual isolated child preflight. No mock PASS.
    shutil.copytree(portable_python, build / "runtime/python")
    debug = "host/.godot/mono/temp/bin/Debug/gemuera-c#"
    for name in ["host/project.godot", "host/main.tscn", "host/Next/NextWorkbench.tscn",
                 "host/.godot/imported/test.ctex", debug + ".dll", debug + ".runtimeconfig.json",
                 debug + ".deps.json", "engine/Godot_v4.7-stable_mono_win64.exe", "engine/GodotSharp/API/a.dll",
                 "runtime/dotnet/host/fxr/9.0.0/hostfxr.dll",
                 "runtime/dotnet/shared/Microsoft.NETCore.App/9.0.0/coreclr.dll",
                 "runtime/ffmpeg/ffmpeg.exe", "runtime/ffmpeg/ffprobe.exe",
                 "media/snake/scene.gif", "media/boot/Bad Apple!!.mp4", "host/Next/media/bgm/t.ogg",
                 "host/.next-player.lock", "host/.godot/mono/temp/obj/obj.dll", "host/Next/cache.tmp",
                 "host/Next/__pycache__/misc.pyc", "host/Next/fixture/a.erb", "host/Next/foo.pdb",
                 "mount/n01/old.etw", "n01-saves/save01.sav", "unrelated.txt"]:
        path = build / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"inert fixture")
    monkeypatch.setenv("PA_SOURCE", str(source))
    monkeypatch.setenv("PA_RUNTIME", str(build))
    monkeypatch.delenv("PA_GAME", raising=False)
    monkeypatch.delenv("PA_OUT", raising=False)
    monkeypatch.delenv("PA_PACKAGE_SHA256", raising=False)
    monkeypatch.chdir(tmp_path)
    return ["--build", str(build), "--pack", str(pack), "--resources-pak", str(assets),
            "--script-resource", str(tmp_path / "art.zip")]


def read_json(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))


def play_check(rc, data):
    interpreter = rc / "runtime/python/python.exe"
    return subprocess.run([str(interpreter) if interpreter.exists() else sys.executable,
                           "-I", "-B", "-X", "utf8", str(rc / "Play.py"),
                           "--check", "--data-root", str(data)], cwd=data.parent,
                          encoding="utf-8", capture_output=True, timeout=30)


@pytest.mark.parametrize("external", [False, True])
def test_clean_release_manifest_and_isolated_launcher(inputs, tmp_path, external):
    from tools.signoff import package_rc as rc

    out = tmp_path / "release-candidate"
    source = tmp_path / "source"
    before = {p: p.read_bytes() for p in source.rglob("*") if p.is_file()}
    assert rc.main(inputs + (["--external-runtime"] if external else [])) == 0
    manifest = read_json(out / "RELEASE_MANIFEST.json")
    assert manifest["external_runtime"] is external
    assert (out / "host").is_dir() is not external and (out / "engine").is_dir() is not external
    files = {p.relative_to(out).as_posix(): p for p in out.rglob("*") if p.is_file()}
    assert manifest["total_bytes"] == sum(p.stat().st_size for p in files.values()) == sum(manifest["layers"].values())
    assert set(manifest["layers"]) == {"script_payload", "runtime", "media_assets"}
    assert manifest["layers"]["script_payload"] == len(Path("native.etw").read_bytes()) + Path("art.zip").stat().st_size
    assert set(manifest["files"]) == set(files) - {"RELEASE_MANIFEST.json"}
    for name, row in manifest["files"].items():
        assert row["bytes"] == files[name].stat().st_size
        assert row["sha256"] == sha256(files[name].read_bytes()).hexdigest()
    assert manifest["files"]["mount/tables/CSV/GAMEBASE.CSV"]["layer"] == "runtime"
    assert manifest["files"]["mount/n01/text/art.zip"]["layer"] == "script_payload"
    assert not files["mount/n01/text/art.zip"].stat().st_mode & 0o222
    assert not any(p.suffix in {".tmp", ".pyc", ".erb", ".als", ".pdb", ".lock", ".sav"} for p in files.values())
    assert "unrelated.txt" not in files and "mount/n01/old.etw" not in files
    assert all("obj/" not in name for name in files)
    if not external:
        assert files["mount/resources.pak"].read_bytes() == Path("shipped.pak").read_bytes()
        assert not files["mount/resources.pak"].stat().st_mode & 0o222
        for key in ("mount/resources.pak", "mount/sound/theme.ogg", "mount/media/snake/scene.gif",
                    "mount/media/boot/Bad Apple!!.mp4", "host/Next/media/bgm/t.ogg"):
            assert manifest["files"][key]["layer"] == "media_assets"
        assert "runtime/python/python.exe" in files and "Play.cmd" in files
    else:
        assert "mount/resources.pak" not in files and "runtime/python/python.exe" not in files
        assert manifest["layers"]["media_assets"] == 0
    assert read_json(out / "candidate.json")["pack_sha256"] == sha256(Path("native.etw").read_bytes()).hexdigest()
    assert read_json(out / "EXTERNAL_ASSETS.json")["mode"] == ("external" if external else "bundled")
    if not external:
        # No local source or host is needed by the packaged launcher.
        (tmp_path / "built shell").rename(tmp_path / "offline build")
        source.rename(tmp_path / "offline source")
    assert rc.main(["--verify", str(out)]) == 0
    check = play_check(out, tmp_path / "player data")
    assert check.returncode == 0, check.stdout + check.stderr
    assert "Godot was not launched" in check.stdout
    assert rc.main(["--verify", str(out)]) == 0
    if not external:
        (tmp_path / "offline source").rename(source)
    assert before == {p: p.read_bytes() for p in source.rglob("*") if p.is_file()}


def test_session_receives_real_archive_and_external_sound(inputs, tmp_path, monkeypatch):
    from tools.signoff import package_rc as rc

    out = tmp_path / "private rc"
    assert rc.main([*inputs, "--out", str(out)]) == 0
    captured = []

    def inspect(session, command, *, cwd, env):
        captured.append(session.game)
        assert (session.game / "resources.pak").read_bytes() == Path("shipped.pak").read_bytes()
        assert Path(env["ERATW_N01_SOUND_ROOT"]) == out / "mount/sound"
        assert Path(env["ERATW_SCENE_MEDIA"]) == out / "mount/media/snake"
        assert Path(env["ERATW_BOOT_MEDIA"]) == out / "mount/media/boot/Bad Apple!!.mp4"
        assert Path(command[0]).is_relative_to(out / "engine")
        assert not list((session.game / "ERB").iterdir())
        return 0

    monkeypatch.setattr(launch.Session, "run", inspect)
    monkeypatch.setenv("LOCALAPPDATA", str(tmp_path))
    assert rc.play(out, ["--data-root", str(tmp_path / "player")]) == 0
    assert len(captured) == 1 and not captured[0].exists()
    assert rc.main(["--verify", str(out)]) == 0


@pytest.mark.parametrize("change", ["tamper", "extra", "tmp", "delete", "manifest", "changed-runtime"])
def test_launcher_refuses_changed_tree_before_session(inputs, tmp_path, change):
    from tools.signoff import package_rc as rc

    out = tmp_path / "release-candidate"
    assert rc.main([*inputs, "--external-runtime"]) == 0
    if change == "tamper":
        pack = out / "mount/n01/native.etw"
        pack.write_bytes(pack.read_bytes()[:-1] + b"!")
    elif change in ("tmp", "extra"):
        (out / ("orphan.tmp" if change == "tmp" else "unexpected.dat")).touch()
    elif change == "delete":
        (out / "mount/n01/native.identity").unlink()
    elif change == "manifest":
        (out / "RELEASE_MANIFEST.json").unlink()
    else:
        (tmp_path / "built shell/engine/Godot_v4.7-stable_mono_win64.exe").write_bytes(b"changed")
    player = tmp_path / "player"
    check = play_check(out, player)
    assert check.returncode != 0 and not player.exists()
    assert "Traceback" not in check.stderr


@pytest.mark.parametrize("change", ["missing-python", "isolated", "mismatch", "wrong-table", "corrupt-zip",
                                    "unsafe-zip", "oversize", "missing-host", "check-fails", "missing-report"])
def test_non_release_inputs_leave_no_candidate(inputs, tmp_path, change):
    from tools.signoff import package_rc as rc

    report_file = Path("native.etw.report.json")
    report = read_json(report_file)
    if change == "missing-python":
        Path("built shell/runtime/python/python.exe").unlink()
    elif change == "isolated":
        report["publishable"] = False
    elif change == "mismatch":
        report["packageSha256"] = "0" * 64
    elif change == "wrong-table":
        Path("source/CSV/GAMEBASE.CSV").write_bytes(b"changed")
    elif change == "corrupt-zip":
        Path("shipped.pak").write_bytes(b"bad")
    elif change == "unsafe-zip":
        with ZipFile("shipped.pak", "w") as z:
            z.writestr("../temporary.tmp", b"not content")
    elif change == "oversize":
        with Path("art.zip").open("ab") as stream:
            stream.truncate(171_000_001)
    elif change == "check-fails":
        Path("built shell/runtime/python/python.exe").write_bytes(b"invalid executable")
    elif change == "missing-host":
        Path("built shell/host/project.godot").unlink()
    report_file.write_text(json.dumps(report))
    if change == "missing-report":
        report_file.unlink()
    assert rc.main(inputs) != 0
    assert not (tmp_path / "release-candidate").exists()
    assert not list(tmp_path.glob(".rc-*"))


def test_never_overwrites_existing_or_source_directory(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    out = tmp_path / "release-candidate"
    out.mkdir()
    (out / "kept").write_bytes(b"original")
    assert rc.main(inputs) != 0
    assert (out / "kept").read_bytes() == b"original"
    assert rc.main([*inputs, "--out", str(tmp_path / "source/rc")]) != 0
    assert not (tmp_path / "source/rc").exists()


def test_runtime_and_media_are_not_script_bytes(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    with Path("built shell/engine/Godot_v4.7-stable_mono_win64.exe").open("wb") as stream:
        stream.truncate(179_074_568)
    assert rc.main(inputs) == 0
    report = read_json(tmp_path / "release-candidate/RELEASE_MANIFEST.json")
    assert report["total_bytes"] > report["layers"]["runtime"] > 171_000_000
    assert report["layers"]["media_assets"] > Path("shipped.pak").stat().st_size
    assert report["layers"]["script_payload"] < 2048


def test_exact_script_boundary(inputs, tmp_path, monkeypatch):
    from tools.signoff import package_rc as rc

    size = Path("native.etw").stat().st_size + Path("art.zip").stat().st_size
    monkeypatch.setattr(rc, "LIMIT", size - 1)
    assert rc.main(inputs) != 0
    monkeypatch.setattr(rc, "LIMIT", size)
    assert rc.check_budget(size) == 0
    with pytest.raises(ValueError, match="script_payload"):
        rc.check_budget(size + 1)


def test_reject_repo_output_and_do_not_copy_game_scripts(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    checkout = tmp_path / "repo"
    (checkout / ".git").mkdir(parents=True)
    assert rc.main([*inputs, "--out", str(checkout / "release-candidate")]) != 0
    assert not (checkout / "release-candidate").exists()
    assert rc.main([*inputs, "--game", str(tmp_path / "source")]) != 0


def test_script_layer_cannot_be_laundered_via_manifest(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    out = tmp_path / "release-candidate"
    assert rc.main([*inputs, "--external-runtime"]) == 0
    path = out / "RELEASE_MANIFEST.json"
    doc = read_json(path)
    item = doc["files"]["mount/n01/text/art.zip"]
    item["layer"] = "media_assets"
    doc["layers"]["media_assets"] += item["bytes"]
    doc["layers"]["script_payload"] -= item["bytes"]
    for _ in range(3):
        doc["layers"]["runtime"] += len(rc.encode(doc)) - path.stat().st_size
        doc["total_bytes"] = sum(doc["layers"].values())
        path.write_bytes(rc.encode(doc))
    check = play_check(out, tmp_path / "data")
    assert check.returncode != 0 and "layer" in check.stderr


@pytest.mark.parametrize("issue", ["ffprobe", "interpreter", "stale-csv", "bad-pin", "reused-archive"])
def test_self_contained_rejects_missing_binding(inputs, tmp_path, issue):
    from tools.signoff import package_rc as rc

    if issue == "ffprobe":
        Path("built shell/runtime/ffmpeg/ffprobe.exe").unlink()
    if issue == "interpreter":
        Path("built shell/runtime/python/python999._pth").write_text(str(tmp_path / "Lib"))
    if issue == "stale-csv":
        (tmp_path / "game/CSV").mkdir(parents=True)
        (tmp_path / "game/CSV/GAMEBASE.CSV").write_bytes(b"wrong")
        inputs.extend(["--game", str(tmp_path / "game")])
    if issue == "bad-pin":
        inputs.extend(["--expected-sha256", "e" * 64])
    if issue == "reused-archive":
        inputs.extend(["--script-resource", str(tmp_path / "shipped.pak")])
    assert rc.main(inputs) != 0
    assert not (tmp_path / "release-candidate").exists()


def test_actual_csv_mount_and_external_host_pin(inputs, tmp_path, monkeypatch):
    from tools.signoff import package_rc as rc

    game = tmp_path / "game/CSV"
    game.mkdir(parents=True)
    shutil.copy2("source/CSV/GAMEBASE.CSV", game)
    monkeypatch.setenv("PA_GAME", str(game.parent))
    monkeypatch.setenv("PA_OUT", str(tmp_path / "deliveries"))
    assert rc.main([*inputs, "--external-runtime"]) == 0
    out = tmp_path / "deliveries/release-candidate"
    assert rc.main(["--verify", str(out)]) == 0
    (tmp_path / "built shell" / rc.HOST).write_bytes(b"other host")
    assert rc.main(["--verify", str(out)]) != 0
    monkeypatch.delenv("PA_RUNTIME")
    assert play_check(out, tmp_path / "data").returncode != 0


def test_linux_shell_layout_and_portable_launcher(inputs, tmp_path, monkeypatch):
    from tools.signoff import package_rc as rc

    build = tmp_path / "built shell"
    for old, new in ((rc.ENGINE, "engine/Godot_v4.7-stable_mono_linux.x86_64"),
                     (rc.PYTHON, "runtime/python/bin/python3"),
                     ("runtime/dotnet/host/fxr/9.0.0/hostfxr.dll", "runtime/dotnet/host/fxr/9.0.0/libhostfxr.so"),
                     ("runtime/dotnet/shared/Microsoft.NETCore.App/9.0.0/coreclr.dll",
                      "runtime/dotnet/shared/Microsoft.NETCore.App/9.0.0/libcoreclr.so"),
                     ("runtime/ffmpeg/ffmpeg.exe", "runtime/ffmpeg/ffmpeg"),
                     ("runtime/ffmpeg/ffprobe.exe", "runtime/ffmpeg/ffprobe")):
        dst = build / new
        dst.parent.mkdir(parents=True, exist_ok=True)
        (build / old).rename(dst)
        dst.chmod(0o755)
    if sys.platform == "win32":
        # PE interpreter used only as a native child fixture on Windows.
        for p in (build / "runtime/python").glob("*.*"):
            if p.is_file():
                p.rename(p.parent / "bin" / p.name)
    out = tmp_path / "release-candidate"
    assert rc.main(inputs) == 0
    assert (out / "Play").stat().st_mode & 0o111 or sys.platform == "win32"
    assert not (out / "Play.cmd").exists()
    assert (out / "engine/Godot_v4.7-stable_mono_linux.x86_64").is_file()
    assert rc.main(["--verify", str(out)]) == 0
    if sys.platform.startswith("linux"):
        check = subprocess.run([str(out / "Play"), "--check"], cwd=out.parent,
                               capture_output=True, text=True, timeout=60)
        assert check.returncode == 0 and rc.CHECKED in check.stdout, check.stderr
    # A mode change leaves the SHA-256 intact. This must still fail before starting a host.
    if sys.platform.startswith("linux"):
        (out / "engine/Godot_v4.7-stable_mono_linux.x86_64").chmod(0o644)
    else:
        access = rc.os.access
        monkeypatch.setattr(rc.os, "access", lambda p, mode: False if mode == rc.os.X_OK else access(p, mode))
    assert rc.main(["--verify", str(out)]) != 0


def test_delivery_chain_with_real_miniature_etw(inputs, tmp_path, monkeypatch):
    """Run the four real CLI boundaries. No synthetic observations or full W3 claims."""
    from tools.run_mounted_trial import register_candidate
    from tools.signoff import package_rc as rc

    source, game = tmp_path / "source", tmp_path / "game"
    (game / "CSV").mkdir(parents=True)
    shutil.copy2(source / "CSV/GAMEBASE.CSV", game / "CSV")
    shutil.copyfile(tmp_path / "shipped.pak", source / "resources.pak")
    pack, art = tmp_path / "native.etw", tmp_path / "art.zip"
    assert pack.read_bytes().startswith(b"ETWKJ001")
    pin = sha256(pack.read_bytes()).hexdigest()
    bundle = tmp_path / "registered"
    bundle.mkdir()
    stamp = register_candidate(bundle, game, pack)
    assert stamp["pack_sha256"] == pin
    ref = tmp_path / "fixture ref.py"
    ref.write_text("raise AssertionError('no reference run in offline fixtures')\n", encoding="utf-8")
    for key in tuple(os.environ):
        if key.startswith(("PA_", "ERATW_")) or key in ("GODOT_BIN", "INPUT_ROOT"):
            monkeypatch.delenv(key)

    def run(module, *args, exit_code=0):
        cmd = [sys.executable, "-B", "-X", "utf8", "-m", "tools.signoff." + module, *map(str, args)]
        child = subprocess.run(cmd, cwd=rc.ROOT, capture_output=True, encoding="utf-8", timeout=120)
        assert child.returncode == exit_code, (child.stdout[-2000:], child.stderr[-2000:])
        return child.stdout

    common = ["--source", source, "--pack", pack, "--script-resource", art]
    audit = [*common, "--reference", ref, "--bundle", bundle]
    budget = json.loads(run("asset_budget_audit", *audit, "--format", "json"))
    script = pack.stat().st_size + art.stat().st_size
    assert budget["status"] == "PASS" and budget["script_payload_bytes"] == script
    assert budget["total_upper_bound_bytes"] == script and budget["headroom_bytes"] == rc.LIMIT - script
    assert budget["resources_pak"]["archive_bytes"] == (source / "resources.pak").stat().st_size
    receipts = tmp_path / "signoff"
    report = json.loads(run("run_phase_a_signoff", *audit, "--game", game,
                            "--out", receipts, "--expected-sha256", pin, exit_code=2))
    assert report == read_json(receipts / "signoff.json")
    assert report["status"] == "UNVERIFIED"
    assert report["hard_gates"] == {"candidate-identity": "PASS", "W3-size": "PASS",
        "W3-loader-hot": "UNVERIFIED", "W3-W5-performance": "UNVERIFIED",
        "W4-routes": "UNVERIFIED", "W5-live-story": "UNVERIFIED"}
    assert all(name in (receipts / "signoff.md").read_text(encoding="utf-8") for name in report["hard_gates"])
    assert report["gates"]["W3-size"]["evidence"]["scriptPayloadBytes"] == script
    out = tmp_path / "relocatable RC"
    assert rc.CHECKED in run("package_rc", *common, "--build", tmp_path / "built shell", "--out", out,
                             "--game", game, "--expected-sha256", pin)
    manifest = read_json(out / rc.MANIFEST)
    assert manifest["layers"]["script_payload"] == script
    assert manifest["files"][rc.NATIVE]["sha256"] == report["expected_sha256"] == pin
    assert manifest["files"][rc.ARCHIVE]["layer"] == "media_assets"
    # Supplying the original and mounted copies again must count one deployed archive.
    final = json.loads(run("asset_budget_audit", *common, "--reference", ref, "--bundle", out,
                           "--extra-assets", out / rc.ARCHIVE, "--format", "json"))
    assert final["script_payload_bytes"] == script and final["headroom_bytes"] == budget["headroom_bytes"]
    check = play_check(out, tmp_path / "player")
    assert check.returncode == 0 and rc.CHECKED in check.stdout, check.stderr
    assert not (tmp_path / "player").exists()


def test_f002_uses_native_sibling_and_rejects_changed_frames(tmp_path, monkeypatch):
    import struct
    import zlib
    from tools.n01 import character_art as art
    from tools.signoff import package_rc as rc

    pack = tmp_path / "native.etw"
    pack.write_bytes(b"miniature pack identity")
    pin = sha256(pack.read_bytes())
    page = b"    frame\n"
    row = art._F002_ROW.pack(1, 1, 0, 9, len(page), sha256(page).digest())
    compressed = zlib.compress(page)
    monkeypatch.setattr(art, "F002_PAGES", 1)
    monkeypatch.setattr(art, "_F002_INDEX", sha256(row).hexdigest())
    blob = b"F002AA01" + pin.digest() + row + struct.pack("<I", len(compressed)) + compressed
    sidecar = tmp_path / "native.etw.f002"
    sidecar.write_bytes(blob)
    assert rc.script_inputs(pack, [sidecar]) == [sidecar]
    assert rc.script_inputs(pack, []) == [sidecar]
    assert rc.layer("mount/n01/native.etw.f002") == "script_payload"
    rc.validate_f002(sidecar, pin.hexdigest())
    for damaged in (b"not f002", blob[:8] + bytes(32) + blob[40:], blob[:40] + bytes(len(row)) + blob[40 + len(row):],
                    blob[:-1], blob + b"garbage", blob[:-2] + b"??"):
        sidecar.write_bytes(damaged)
        with pytest.raises(ValueError, match="F002"):
            rc.validate_f002(sidecar, pin.hexdigest())


def test_publisher_companion_with_foreign_identity_blocks_release(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    (tmp_path / "native.etw.f002").write_bytes(b"F002AA01" + bytes(32))
    assert rc.main(inputs) != 0
    assert not (tmp_path / "release-candidate").exists()


def test_declared_script_bytes_cannot_be_replaced_by_media(inputs, tmp_path):
    from tools.signoff import package_rc as rc

    path = tmp_path / "native.etw.report.json"
    receipt = read_json(path)
    receipt["requiredSidecarBytes"] = (tmp_path / "art.zip").stat().st_size + 1
    path.write_text(json.dumps(receipt), encoding="utf-8")
    assert rc.main(inputs) != 0
    assert not (tmp_path / "release-candidate").exists()


def grid(mark):
    return b"\r\n".join([mark * 150] * 45)


def test_bad_apple_compressed_text_and_separate_media(inputs, tmp_path, monkeypatch, capsys):
    from tools.n01.character_art import BADAPPLE_FRAMES
    from tools.signoff import asset_budget_audit as audit, package_rc as rc

    source = tmp_path / "source"
    frames = source / "bad"
    frames.mkdir()
    for i in range(1, BADAPPLE_FRAMES + 1):
        (frames / f"bad_apple{i}.txt").write_bytes(grid(b"#" if i == 1 else b"~"))
    (source / "sound/bad-apple-audio.mp3").write_bytes(b"ID3" + bytes(75))
    shutil.copyfile(tmp_path / "shipped.pak", source / "resources.pak")
    pack, art = tmp_path / "native.etw", tmp_path / "art.zip"
    out = tmp_path / "standalone"
    assert rc.main([*inputs, "--out", str(out)]) == 0
    archive = out / "mount/n01/text/bad-apple.zip"
    assert archive.is_file() and not archive.stat().st_mode & 0o222
    with ZipFile(archive) as z:
        assert len(z.infolist()) == BADAPPLE_FRAMES == 6572
        assert all(item.compress_type == ZIP_DEFLATED for item in z.infolist())
        assert z.read("bad/bad_apple1.txt") == grid(b"#")
        assert z.read("bad/bad_apple6572.txt") == grid(b"~")
    assert archive.stat().st_size < len(grid(b"#")) * BADAPPLE_FRAMES
    assert not list(out.rglob("bad_apple*.txt"))
    manifest = read_json(out / rc.MANIFEST)
    total = pack.stat().st_size + art.stat().st_size + archive.stat().st_size
    assert manifest["layers"]["script_payload"] == total
    for name in ("mount/sound/bad-apple-audio.mp3", "mount/media/boot/Bad Apple!!.mp4", rc.ARCHIVE):
        assert manifest["files"][name]["layer"] == "media_assets"
    ref = tmp_path / "ref.py"
    ref.write_text("# test", encoding="utf8")
    for bundle in (None, out):
        row = audit.audit(source, pack, (), bundle, ref, script_resources=[art])
        assert row["script_payload_bytes"] == total
        assert row["bad_apple_bytes"] == archive.stat().st_size
        if bundle:
            assert row["status"] == "PASS", row
    monkeypatch.setattr(rc, "LIMIT", total - 1)
    assert rc.main([*inputs, "--out", str(tmp_path / "too big")]) == 1
    assert "script_payload" in capsys.readouterr().err
    missing = tmp_path / "withheld"
    archive.rename(missing)
    missing_report = audit.audit(source, pack, (), out, ref, script_resources=[art])
    assert missing_report["status"] == "FAIL" and "missing Bad Apple" in str(missing_report["reasons"])
    missing.rename(archive)
    (frames / "bad_apple1.txt").write_bytes(grid(b"+"))
    changed = audit.audit(source, pack, (), out, ref, script_resources=[art])
    assert changed["status"] == "FAIL" and "Bad Apple" in str(changed["reasons"])


def test_bad_apple_incomplete_and_malformed_frames(tmp_path, monkeypatch):
    from tools.n01 import character_art
    from tools.signoff import package_rc as rc

    monkeypatch.setattr(character_art, "BADAPPLE_FRAMES", 2)
    folder = tmp_path / "bad"
    folder.mkdir()
    (folder / "bad_apple1.txt").write_bytes(grid(b"!"))
    with pytest.raises(ValueError, match="Bad Apple"):
        rc.frame_payload(tmp_path)
    second = folder / "bad_apple2.txt"
    for raw in (grid(b"\x00"), grid(b" ")[:-1], grid(b".") + b"\nextra"):
        second.write_bytes(raw)
        with pytest.raises(ValueError, match="Bad Apple"):
            rc.frame_payload(tmp_path)
    second.write_bytes(grid(b"$"))
    expected = rc.frame_payload(tmp_path)
    os.utime(second, (1_700_000_000, 1_700_000_000))
    assert expected == rc.frame_payload(tmp_path)
    (folder / "bad_apple3.txt").write_bytes(grid(b"X"))
    with pytest.raises(ValueError, match="Bad Apple"):
        rc.frame_payload(tmp_path)


def test_offline_frame_mount_ignores_developer_paths_and_restores_game(inputs, tmp_path, monkeypatch):
    from tools.n01 import character_art
    from tools.signoff import package_rc as rc

    monkeypatch.setattr(character_art, "BADAPPLE_FRAMES", 2)
    root, source = tmp_path / "portable", tmp_path / "source"
    assert rc.main([*inputs, "--out", str(root)]) == 0
    folder = source / "bad"
    folder.mkdir()
    for i, key in enumerate((b"!", b"~"), 1):
        (folder / f"bad_apple{i}.txt").write_bytes(grid(key))
    frames = root / rc.FRAMES
    frames.write_bytes(rc.frame_payload(source))
    frames.chmod(0o444)
    music = root / "mount/sound/bad-apple-audio.mp3"
    music.write_bytes(b"ID3 offline")
    rc.write_manifest(root, False)
    source.rename(tmp_path / "unplugged")
    monkeypatch.setenv("LOCALAPPDATA", str(tmp_path))
    monkeypatch.setenv("ERATW_MEDIA_ROOT", str(tmp_path / "developer-media"))
    calls = []

    def inspect(session, command, *, cwd, env):
        assert "PA_SOURCE" not in env
        assert Path(env["ERATW_MEDIA_ROOT"]) == session.game
        assert Path(env["ERATW_N01_SOUND_ROOT"]) == music.parent
        mounted = session.game / "resources.pak"
        with ZipFile(mounted) as z:
            assert z.read("bad/bad_apple1.txt") == grid(b"!")
            assert z.read("bad/bad_apple2.txt") == grid(b"~")
            assert z.read("sound/bad-apple-audio.mp3") == music.read_bytes()
            assert z.read("resources/test.webp") == b"pixels" * 100
        calls.append(mounted)
        return 0

    monkeypatch.setattr(launch.Session, "run", inspect)
    assert rc.play(root, ["--check"]) == 0
    assert calls == []
    assert rc.play(root, ["--data-root", str(tmp_path / "user data")]) == 0
    assert len(calls) == 1 and not calls[0].exists()
    assert (root / rc.ARCHIVE).read_bytes() == (tmp_path / "shipped.pak").read_bytes()
    assert rc.play(root, ["--check"]) == 0


def test_offline_soundtrack_case_and_duplicate_frame_fallback(tmp_path, monkeypatch):
    """Linux must expose the exact ZIP entry read by the modern .NET frontend."""
    from tools.n01 import character_art
    from tools.signoff import package_rc as rc

    monkeypatch.setattr(character_art, "BADAPPLE_FRAMES", 1)
    root, game = tmp_path / "RC", tmp_path / "isolated"
    game.mkdir()
    (tmp_path / "bad").mkdir()
    (tmp_path / "bad/bad_apple1.txt").write_bytes(grid(b"A"))
    frames = root / rc.FRAMES
    frames.parent.mkdir(parents=True)
    frames.write_bytes(rc.frame_payload(tmp_path))
    sound = root / "mount/sound/bad-apple-audio.MP3"
    sound.parent.mkdir()
    sound.write_bytes(b"ID3 portable")
    with ZipFile(root / rc.ARCHIVE, "w") as media:
        media.writestr("resources/t.gif", b"GIF89a")
    with rc.mounted_media(root, root, game) as content:
        with ZipFile(content / "resources.pak") as view:
            assert view.read("sound/bad-apple-audio.mp3") == sound.read_bytes()
            assert view.read("bad/bad_apple1.txt") == grid(b"A")
    assert not list(game.iterdir())
    with ZipFile(root / rc.ARCHIVE, "a") as media:
        media.writestr("resources/sound/bad-apple-audio.MP3", b"stale")
    with pytest.raises(ValueError, match="Bad Apple audio mismatch"):
        with rc.mounted_media(root, root, game):
            pytest.fail("foreign soundtrack reached the host")
    assert not list(game.iterdir())
    with ZipFile(root / rc.ARCHIVE, "a") as media:
        media.writestr("resources/bad/bad_apple1.txt", grid(b"B"))
    with pytest.raises(ValueError, match="duplicate Bad Apple frame"):
        with rc.mounted_media(root, root, game):
            pytest.fail("shadowed text frame reached the host")
    assert not list(game.iterdir())
