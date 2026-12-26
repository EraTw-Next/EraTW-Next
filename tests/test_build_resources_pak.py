import hashlib
import json
import os
from pathlib import Path
from zipfile import ZIP_STORED, ZipFile

from tools.signoff import asset_budget_audit, build_resources_pak as builder
from tools.signoff.package_rc import ARCHIVE, layer


def test_restored_layout_deterministic_members_aliases_and_audit(tmp_path, capsys):
    root = tmp_path / "fastpath"
    raw = root / "reference-media/raw/resources"
    nested = raw / "背景图"
    nested.mkdir(parents=True)
    data = "sprite,日景.webp\n".encode("utf-8")
    first, alias = nested / "示例.csv", raw / "別名.csv"
    first.write_bytes(data)
    alias.write_bytes(data)
    (root / "EraTW-media-001.zip").write_bytes(b"not game data")
    (root / "mount/media").mkdir(parents=True)
    (root / "mount/media/other.gif").write_bytes(b"not a raw archive member")
    entries = {"resources/背景图/示例.csv": hashlib.sha256(data).hexdigest(),
               "resources/別名.csv": hashlib.sha256(data).hexdigest()}
    (root / builder.CATALOG).write_text(json.dumps({"format": "EraTW-media-shards-v1", "groups": {
        builder.GROUP: {**entries, "sound/theme.mp3": "outside"}}}))
    dest = tmp_path / "out"
    assert builder.main(["--source", str(root), "--out", str(dest)]) == 2  # no real BGI in fixture
    summary = json.loads(capsys.readouterr().out)
    assert summary["raw_inventory_matched"] and not summary["pinned_bgi"]
    assert summary["status"] == "UNVERIFIED" and summary["origin"] == "rebuilt-from-loose"
    pak = dest / "resources.pak"
    receipt = json.loads((dest / "resources.pak.sha256.json").read_text())
    assert receipt["entries"] == entries and receipt["unique_contents"] == 1
    assert receipt["sha256"] == hashlib.sha256(pak.read_bytes()).hexdigest()
    with ZipFile(pak) as z:
        assert z.namelist() == sorted(entries)
        assert all(i.compress_type == ZIP_STORED and z.read(i) == data for i in z.infolist())
    os.utime(first, (1_000_000_000, 1_000_000_000))
    assert builder.build(root, tmp_path / "again")["sha256"] == receipt["sha256"]
    audit = asset_budget_audit.audit(source=dest)
    assert receipt["layer"] == layer(ARCHIVE) == "media_assets"
    assert audit["resources_pak"]["archive_bytes"] == pak.stat().st_size
    assert audit["resources_pak"]["duplicate_files"] == 1 and audit["script_sidecar_bytes"] == 0
    assert audit["status"] == "UNVERIFIED"  # no formal native.etw or live reference


def test_ambiguous_names_and_modified_pin_are_never_published(tmp_path):
    raw = tmp_path / "resources"
    raw.mkdir()
    one, two = raw / "actor.csv", raw / "ACTOR.csv"
    one.write_bytes(b"a")
    two.write_bytes(b"b")
    out = tmp_path / "out"
    if not one.samefile(two):  # an actual alias collision is representable on Linux
        assert builder.main(["--source", str(raw), "--out", str(out)]) == 1
        assert not out.exists()
        two.unlink()
    index = raw / "背景图/BGI.csv"
    index.parent.mkdir()
    index.write_bytes(b"0" * 37674)
    assert builder.main(["--source", str(raw), "--out", str(out)]) == 1
    assert not out.exists()


def test_missing_or_modified_catalogued_resource_and_output_boundaries(tmp_path):
    raw = tmp_path / "loose/resources"
    raw.mkdir(parents=True)
    asset = raw / "map.csv"
    asset.write_bytes(b"text")
    catalog = tmp_path / "manifest.json"
    out = tmp_path / "out"
    for name in ("resources/missing.csv", "resources/map.csv"):
        catalog.write_text(json.dumps({"format": "EraTW-media-shards-v1", "groups": {
            builder.GROUP: {name: hashlib.sha256(b"other").hexdigest()}}}))
        assert builder.main(["--source", str(raw), "--out", str(out), "--manifest", str(catalog)]) == 1
        assert not out.exists()
    assert builder.main(["--source", str(tmp_path / "absent"), "--out", str(out)]) == 2
    git = tmp_path / "repo/.git"
    git.mkdir(parents=True)
    for target in (git.parent / "out", raw / "out", git.parent):
        assert builder.main(["--source", str(raw), "--out", str(target)]) == 1
        assert not (target / "resources.pak").exists()
    assert asset.read_bytes() == b"text"
