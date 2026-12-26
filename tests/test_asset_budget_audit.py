"""Only generated miniature packages and temp directories; these are not release receipts."""
from hashlib import sha256
import json
import zlib

import pytest

from tools.n01.binary_pack import encode_programs
from tools.n01.binary_verify import verify_package
from tools.n01.launch import _wire
from tools.n01.compiler import lower
from tools.n01.kojo_core import lower_unit
from tools.signoff.asset_budget_audit import LIMIT, main


@pytest.fixture
def release(tmp_path, monkeypatch):
    source, bundle = tmp_path / "source", tmp_path / "bundle"
    assets = source / "resources"
    assets.mkdir(parents=True)
    raw = b"@SYSTEM_TITLE\nPRINT winter\nRETURN\n"
    (source / "scene.erb").write_bytes(raw)
    unit, = lower(raw, author=False, aliases={})
    program = lower_unit(unit)
    spans = {s: [("scene.erb", sha256(raw).hexdigest(), s)] for node in program.nodes for s in node.sources}
    receipt = {}
    payload = encode_programs([program], {1: spans}, metrics=receipt)
    pack = tmp_path / "native.etw"
    pack.write_bytes(payload)
    identity = verify_package(payload, tables=())
    mounted = bundle / "mount/n01"
    mounted.mkdir(parents=True)
    (mounted / "native.etw").write_bytes(payload)
    wire = _wire(identity).encode("ascii")
    (mounted / "native.identity").write_bytes(wire)
    tables = bundle / "mount/tables/CSV"
    tables.mkdir(parents=True)
    (tables / "slot.csv").write_bytes(b"1,slot")
    reference = tmp_path / "ref.py"
    reference.write_text("# fixture: never launched\n", encoding="utf-8")
    for key, value in (("PA_SOURCE", source), ("PA_REF", reference), ("PA_BUNDLE", bundle)):
        monkeypatch.setenv(key, str(value))
    receipt.update(publishable=True, pendingRouteRawBudget=0, totalUpperBound=len(payload),
                   packageSha256=identity["packageSha256"])
    return assets, pack, receipt, len(wire) + len(b"1,slot")


def run(pack, receipt, *options):
    pack.with_name("native.etw.report.json").write_text(json.dumps(receipt), encoding="utf-8")
    return main(["--pack", str(pack), "--format", "json", *map(str, options)])


def test_exact_cap_counts_only_shipped_bytes(release, tmp_path, capsys):
    assets, pack, receipt, registered = release
    (assets / "archive.png").write_bytes(b"P" * 10000)
    loose = tmp_path / "frames.aa"
    loose.write_bytes(b" q \n")
    receipt["totalUpperBound"] = LIMIT - loose.stat().st_size
    assert run(pack, receipt, "--extra-assets", loose, loose) == 0
    result = json.loads(capsys.readouterr().out)
    assert (result["status"], result["total_upper_bound_bytes"], result["headroom_bytes"]) == ("PASS", LIMIT, 0)
    assert result["deployed_sidecar_bytes"] == registered + 4
    assert result["script_sidecar_bytes"] == 4
    assert result["categories"]["image"]["raw_bytes"] == 10000


def test_pending_bytes_plus_sidecars_one_byte_over(release, capsys):
    _, pack, receipt, _ = release
    receipt["pendingRouteRawBudget"] = LIMIT + 1 - pack.stat().st_size
    assert run(pack, receipt) == 1
    result = json.loads(capsys.readouterr().out)
    assert (result["status"], result["headroom_bytes"], result["proven_over_bytes"]) == ("FAIL", -1, 1)


def test_source_distribution_and_duplicates_without_pack(tmp_path, capsys):
    assets = tmp_path / "resources"
    (assets / "Snake").mkdir(parents=True)
    for name in ("a.png", "b.webp", "Snake/01.GIF", "z.gif", "bgm.ogg", "frame.aa", "ids.csv"):
        (assets / name).write_bytes(b"same" if name in ("a.png", "b.webp") else name.encode())
    assert main(["--source", str(tmp_path), "--format", "both"]) == 2
    encoded, markdown = capsys.readouterr().out.split("\n", 1)
    result = json.loads(encoded)
    rows = result["categories"]
    assert result["status"] == "UNVERIFIED" and result["headroom_bytes"] is None
    assert rows["image"] == dict(files=3, raw_bytes=13, zlib_bytes=2*len(zlib.compress(b"same")) +
                                 len(zlib.compress(b"z.gif")), duplicate_waste_bytes=4)
    assert [rows[k]["files"] for k in ("snake_gif", "audio", "art_text", "csv")] == [1, 1, 1, 1]
    assert "| SHA-256 waste B |" in markdown and "| UNVERIFIED |" in markdown


def test_layout_only_or_unknown_increment_cannot_pass(release, capsys):
    _, pack, receipt, _ = release
    assert run(pack, dict(receipt, publishable=False)) == 2
    assert json.loads(capsys.readouterr().out)["total_upper_bound_bytes"] is None
    assert run(pack, dict(receipt, totalUpperBound=None)) == 2
    assert json.loads(capsys.readouterr().out)["headroom_bytes"] is None


def test_absent_live_paths_or_wrong_mounted_package(release, monkeypatch, capsys):
    _, pack, receipt, _ = release
    with monkeypatch.context() as m:
        m.delenv("PA_REF")
        m.delenv("PA_BUNDLE")
        assert run(pack, receipt) == 2
        reasons = json.loads(capsys.readouterr().out)["reasons"]
        assert {"PA_REF entry missing", "PA_BUNDLE mounted native.etw missing"} <= set(reasons)
    (pack.parent / "bundle/mount/n01/native.etw").write_bytes(b"not the tested candidate")
    assert run(pack, receipt) == 1
    assert "mounted package SHA-256 differs" in json.loads(capsys.readouterr().out)["reasons"]


def test_pak_member_sizes_hashes_and_no_extraction(release, capsys):
    from zipfile import ZIP_DEFLATED, ZipFile

    assets, pack, receipt, registered = release
    pak = assets.parent / "resources.pak"
    with ZipFile(pak, "w") as z:
        z.mkdir("resources/")
        z.writestr("resources/one.webp", b"x" * 1024)
        z.writestr("resources/two.png", b"x" * 1024, compress_type=ZIP_DEFLATED)
        z.writestr("../outside.csv", b"y" * 1024)
    with ZipFile(pak) as z:
        compressed = sum(i.compress_size for i in z.infolist())
    before = pak.read_bytes()
    assert run(pack, receipt) == 0
    result = json.loads(capsys.readouterr().out)
    info = result["resources_pak"]
    assert (info["entries"], info["files"], info["archive_bytes"]) == (4, 3, len(before))
    assert (info["raw_bytes"], info["compressed_bytes"]) == (3072, compressed)
    assert (info["duplicate_files"], info["duplicate_waste_bytes"]) == (1, 1024)
    assert info["categories"]["image"]["raw_bytes"] == 2048
    assert info["categories"]["csv"]["files"] == 1
    assert result["deployed_sidecar_bytes"] == registered
    assert not list(assets.iterdir()) and not (pack.parent / "outside.csv").exists()
    assert pak.read_bytes() == before
    assert run(pack, receipt, "--extra-assets", pak, pak) == 0
    assert json.loads(capsys.readouterr().out)["deployed_sidecar_bytes"] == registered + len(before)


def test_pak_only_and_markdown(release, capsys):
    from zipfile import ZipFile

    assets, pack, receipt, _ = release
    assets.rmdir()
    with ZipFile(assets.parent / "resources.pak", "w") as z:
        z.writestr("resources/t.txt", b"abc")
    assert run(pack, receipt, "--format", "markdown") == 0
    output = capsys.readouterr().out
    assert "resources.pak" in output and "Compressed B" in output


@pytest.mark.parametrize("corrupt_member", [False, True])
def test_invalid_pak_cannot_pass(release, capsys, corrupt_member):
    from zipfile import ZipFile

    assets, pack, receipt, _ = release
    pak = assets.parent / "resources.pak"
    if corrupt_member:
        with ZipFile(pak, "w") as z:
            z.writestr("image.png", b"asset-bytes")
        pak.write_bytes(pak.read_bytes().replace(b"asset-bytes", b"broken-data"))
    else:
        pak.write_bytes(b"not a zip")
    assert run(pack, receipt) == 2
    result = json.loads(capsys.readouterr().out)
    assert result["resources_pak"] is None
    assert any("resources.pak" in reason for reason in result["reasons"])


def test_script_budget_excludes_registration_runtime_and_media(release, tmp_path, capsys):
    from zipfile import ZipFile, ZIP_DEFLATED

    assets, pack, receipt, registered = release
    media = assets.parent / "resources.pak"
    with ZipFile(media, "w", ZIP_DEFLATED) as z:
        z.writestr("a.png", b"pixels" * 100)
    script = tmp_path / "text.zip"
    with ZipFile(script, "w", ZIP_DEFLATED) as z:
        z.writestr("frames.txt", b"text" * 100)
    (tmp_path / "theme.ogg").write_bytes(b"audio")
    (tmp_path / "library.dll").write_bytes(b"runtime")
    receipt["totalUpperBound"] = LIMIT - script.stat().st_size
    opts = ("--script-resource", script, "--extra-assets", media, tmp_path / "theme.ogg", tmp_path / "library.dll")
    assert run(pack, receipt, *opts) == 0
    row = json.loads(capsys.readouterr().out)
    assert row["script_payload_bytes"] == pack.stat().st_size + script.stat().st_size
    assert row["deployed_sidecar_bytes"] == registered + script.stat().st_size + media.stat().st_size + 12
    assert row["headroom_bytes"] == 0
    receipt["totalUpperBound"] += 1
    assert run(pack, receipt, *opts) == 1
    assert json.loads(capsys.readouterr().out)["proven_over_bytes"] == 1


def test_media_cannot_stand_in_for_missing_script_resource(release, capsys):
    assets, pack, receipt, registered = release
    (assets / "song.mp3").write_bytes(b"music" * 1000)
    receipt["requiredSidecarBytes"] = 1
    assert run(pack, receipt, "--extra-assets", assets / "song.mp3") == 2
    row = json.loads(capsys.readouterr().out)
    assert row["deployed_sidecar_bytes"] > registered
    assert row["script_sidecar_bytes"] == 0 and row["total_upper_bound_bytes"] is None
    assert any("sidecars incomplete" in s for s in row["reasons"])


def test_bound_resource_digest_and_crc_checked_before_scoring(release, tmp_path, capsys):
    from zipfile import ZipFile

    _, pack, receipt, _ = release
    mounted = tmp_path / "bundle/mount/n01/text/art.zip"
    mounted.parent.mkdir()
    original = tmp_path / "art.zip"
    for name, frame in ((original, b"alpha"), (mounted, b"bravo")):
        with ZipFile(name, "w") as archive:
            archive.writestr("text/frame.txt", frame)
    assert run(pack, receipt, "--script-resource", original) == 1
    assert "mounted script resource SHA-256 differs" in str(json.loads(capsys.readouterr().out)["reasons"])
    damaged = original.read_bytes().replace(b"alpha", b"delta")
    original.write_bytes(damaged)
    mounted.write_bytes(damaged)
    assert run(pack, receipt, "--script-resource", original) != 0
    assert json.loads(capsys.readouterr().out)["status"] != "PASS"
    assert run(pack, receipt) != 0


def test_foreign_f002_is_charged_and_cannot_pass(release, capsys):
    _, pack, receipt, _ = release
    companion = pack.with_name("native.etw.f002")
    companion.write_bytes(b"F002AA01" + bytes(32))
    assert run(pack, receipt) != 0
    row = json.loads(capsys.readouterr().out)
    assert row["script_payload_bytes"] == pack.stat().st_size + companion.stat().st_size
    assert any("F002" in s for s in row["reasons"])
