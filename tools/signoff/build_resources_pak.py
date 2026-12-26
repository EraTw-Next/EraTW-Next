"""Rebuild a *new* resources.pak, not a byte-identical original or game signoff.

python -B -m tools.signoff.build_resources_pak --source RESTORED_ROOT --out /tmp/new-pak
--out is a new directory outside Git. Only reference-media/raw/resources is packed;
a raw source with resources/ or that resources directory itself also works. For
a separately kept transfer manifest, pass --manifest EraTW-media-manifest.json.
Exit 0: matched raw inventory and pinned BGI; 1: invalid input; 2: missing source
or unverified inventory/index (a usable format-only ZIP may still be produced).
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import stat
import sys
import tempfile
from zipfile import ZIP_STORED, ZipFile, ZipInfo

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.signoff.asset_budget_audit import pak_inventory
from tools.signoff.package_rc import ARCHIVE, ARCHIVE_ERRORS, encode, layer, regular, require, sha256

RAW = "reference-media/raw"
GROUP = "reference-media-4981/raw"
CATALOG = "EraTW-media-manifest.json"
BGI = "resources/背景图/BGI.csv"
# N01Instructions.BinaryBackground: ZipArchive.GetEntry uses this exact name and pin.
BGI_PIN = "f769a3b0f2bb06b4e8b4193faedc03ecdf35898ded0280d14980007767fc7936"


def sources(source, manifest):
    if (source / RAW).is_dir():
        resources = source / RAW / "resources"
        if manifest is None:
            found = list(source.glob(f"*/{CATALOG}")) + list(source.glob(CATALOG))
            require(len(found) <= 1, "multiple transfer manifests: select one with --manifest")
            manifest = next(iter(found), None)
    else:
        resources = source if source.name == "resources" else source / "resources"
    if not resources.is_dir():
        raise FileNotFoundError(f"missing loose resources: {resources}")
    expected = None
    if manifest is not None:
        doc = json.loads(manifest.read_text(encoding="utf-8"))
        require(doc.get("format") == "EraTW-media-shards-v1", "unknown transfer manifest format")
        group = doc.get("groups", {}).get(GROUP)
        require(isinstance(group, dict), f"missing {GROUP} in transfer manifest")
        expected = {k: v for k, v in group.items() if k.startswith("resources/")}
        require(expected, "empty raw resource inventory")
    return resources, expected


def build(source, out, manifest=None):
    source, out = Path(source).resolve(), Path(out).resolve()
    resources, expected = sources(source, Path(manifest) if manifest is not None else None)
    require(not out.exists() and not out.is_relative_to(source), "use a new output outside the input")
    require(not any(os.path.lexists(p / ".git") for p in (out, *out.parents)), "output must be outside Git")
    out.parent.mkdir(parents=True, exist_ok=True)
    entries, keys, total = {}, set(), 0
    with tempfile.TemporaryDirectory(dir=out.parent, prefix=".pak-") as tmp:
        stage = Path(tmp) / "new"
        stage.mkdir()
        pak = stage / "resources.pak"
        with ZipFile(pak, "x", compression=ZIP_STORED) as archive:
            for path in sorted(resources.rglob("*"), key=lambda p: p.as_posix()):
                st = regular(path)
                if stat.S_ISDIR(st.st_mode):
                    continue
                name = path.relative_to(resources.parent).as_posix()
                key = name.casefold()
                require("\\" not in name and ":" not in name, f"non-portable member: {name}")
                require(key not in keys, f"duplicate member: {name}")
                keys.add(key)
                member = ZipInfo(name)  # Fixed DOS epoch; never copy source mtime/mode.
                member.create_system = 3
                member.external_attr = 0o100444 << 16
                member.file_size = st.st_size
                digest = hashlib.sha256()
                with path.open("rb") as src, archive.open(member, "w") as dst:
                    while chunk := src.read(256 * 1024):
                        dst.write(chunk)
                        digest.update(chunk)
                        total += len(chunk)
                entries[name] = digest.hexdigest()
                if key == BGI.casefold():
                    require(name == BGI and entries[name] == BGI_PIN and st.st_size == 37674,
                            f"wrong 4.981 background index: {name}")
        require(entries, "no resource files")
        if expected is not None:
            require(entries == expected, "raw entry names or SHA-256 differ from transfer manifest")
        observed = pak_inventory(pak)  # CRC + uncompressed hashes using the real audit reader.
        duplicates = len(entries) - len(set(entries.values()))
        require((observed["files"], observed["raw_bytes"], observed["duplicate_files"])
                == (len(entries), total, duplicates), "ZIP audit mismatch")
        receipt = dict(origin="rebuilt-from-loose", layer=layer(ARCHIVE), sha256=sha256(pak),
                       files=len(entries), unique_contents=len(entries)-duplicates,
                       raw_bytes=total, archive_bytes=observed["archive_bytes"],
                       raw_inventory_matched=expected is not None, pinned_bgi=BGI in entries)
        (stage / "resources.pak.sha256.json").write_bytes(encode({**receipt, "entries": entries}))
        stage.rename(out)
    return receipt


def main(argv=None):
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("--source", required=True, type=Path)
    args.add_argument("--out", required=True, type=Path, help="new private output directory")
    args.add_argument("--manifest", type=Path)
    a = args.parse_args(argv)
    try:
        receipt = build(a.source, a.out, a.manifest)
    except FileNotFoundError as exc:
        print(f"UNVERIFIED: {exc}", file=sys.stderr)
        return 2
    except ARCHIVE_ERRORS as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        return 1
    verified = receipt["raw_inventory_matched"] and receipt["pinned_bgi"]
    print(json.dumps({**receipt, "status": "REBUILT" if verified else "UNVERIFIED"}))
    return 0 if verified else 2


if __name__ == "__main__":
    raise SystemExit(main())
