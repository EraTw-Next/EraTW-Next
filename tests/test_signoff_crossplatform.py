"""Behavior at the Linux/Windows boundary, using generated inputs only."""
import json
import os
from pathlib import Path
import sys
from zipfile import ZipFile

import pytest

from tools.signoff import asset_budget_audit as audit, live_bridge as live, probe_env as probe


def test_restored_media_audit_excludes_transport_and_requires_formal_pack(tmp_path, capsys, monkeypatch):
    for key in ("PA_BUNDLE", "PA_REF", "PA_SOURCE"):
        monkeypatch.delenv(key, raising=False)
    (tmp_path / "mount/media").mkdir(parents=True)
    (tmp_path / "mount/media/ui.gif").write_bytes(b"gif")
    (tmp_path / "reference-media/raw").mkdir(parents=True)
    (tmp_path / "reference-media/raw/source.png").write_bytes(b"image")
    (tmp_path / "transport.zip").write_bytes(b"transport, not payload")
    assert audit.main(["--media-root", str(tmp_path), "--format", "json"]) == 2
    result = json.loads(capsys.readouterr().out)
    assert result["restored_media"]["directories"] == {"mount/media": {"files": 1, "bytes": 3},
                                                      "reference-media/raw": {"files": 1, "bytes": 5}}
    assert result["restored_media"]["resources_pak_status"] == "UNVERIFIED"
    assert result["status"] == "UNVERIFIED" and result["script_payload_bytes"] is None
    pak = tmp_path / "mount/resources.pak"
    with ZipFile(pak, "w") as archive:
        archive.writestr("Snake\\", b"")
        archive.writestr("Snake\\a.gif", b"four")
    row = audit.restored_inventory(tmp_path)["resources_pak"]["mount/resources.pak"]
    assert (row["files"], row["categories"]["snake_gif"]["raw_bytes"]) == (1, 4)
    assert sorted(p.name for p in pak.parent.iterdir()) == ["media", "resources.pak"]


def test_probe_distinguishes_art_from_source_and_missing_real_paths(tmp_path, monkeypatch, capsys):
    for key in ("PA_BUNDLE", "PA_REF", "PA_OUT"):
        monkeypatch.delenv(key, raising=False)
    media, out = tmp_path / "media", tmp_path / "out"
    media.mkdir()
    (media / "portrait.png").touch()
    assert probe.main(["--source", str(media), "--out", str(out)]) == 2
    found = json.loads(capsys.readouterr().out)
    assert found["status"] == "UNVERIFIED" and found["PA_SOURCE"] is None
    for name in ("CSV/GameBase.CSV", "ERB/title/TITLE.ERB"):
        path = media / name
        path.parent.mkdir(parents=True)
        path.touch()
    assert Path(probe.probe(media, [tmp_path])["PA_SOURCE"]) == media


@pytest.mark.skipif(os.name != "posix", reason="Linux path and executable permissions")
def test_native_tool_wins_over_explicit_foreign_bundle_auto_discovery(tmp_path, monkeypatch):
    for key in ("PA_BUNDLE", "GODOT_BIN"):
        monkeypatch.delenv(key, raising=False)
    bundle = tmp_path / "bundle"
    for target in ("mount/n01/native.etw", "engine/Godot_v4.7-stable_mono_win64.exe"):
        p = bundle / target
        p.parent.mkdir(parents=True)
        p.touch()
    godot = tmp_path / "bin/godot"
    godot.parent.mkdir()
    godot.write_text("#!/bin/sh\nexit 0\n")
    godot.chmod(0o755)
    assert Path(probe.probe(tmp_path, [tmp_path])["GODOT_BIN"]) == godot


def test_dead_observer_cleanup_preserves_first_error(tmp_path):
    # A closed reader leaves an unflushed write. The ExitStack must not replace
    # the original difference with BrokenPipeError while closing the pipe.
    with pytest.raises(live.w5.Difference, match="first difference"):
        with live._tree([sys.executable, "-I", "-c", "pass"], tmp_path, os.environ.copy()) as (proc, _):
            proc.wait(timeout=2)
            proc.stdin.write("unsent")
            raise live.w5.Difference("first difference")


def test_output_only_volume_does_not_mask_existing_mounted_package(tmp_path, monkeypatch):
    from types import SimpleNamespace

    monkeypatch.setenv("PA_OUT", str(tmp_path / "reports"))
    bundle = tmp_path / "bundle"
    package = bundle / "mount/n01/native.etw"
    package.parent.mkdir(parents=True)
    package.write_bytes(b"ETWKJ001" + bytes(120))
    host = bundle / "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll"
    engine = live.engine_path(bundle)
    for p in (host, engine):
        p.parent.mkdir(parents=True)
        p.touch()
    (tmp_path / "game/CSV").mkdir(parents=True)
    Path(str(package) + ".report.json").write_text(json.dumps(
        dict(bootable=True, titleBound=True, compiledUnits=1, fileBytes=128)))
    monkeypatch.delenv("PA_REF_SHA256", raising=False)
    args = SimpleNamespace(bundle=bundle, package=None, host=None, godot=None, game=tmp_path/"game",
                           reference=Path(sys.executable), ref_driver=Path(__file__), next_driver=Path(__file__),
                           expected_sha256=live.w5.digest(package))
    assert live.paths(args)[0] == package
