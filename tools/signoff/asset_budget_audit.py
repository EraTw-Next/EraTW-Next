"""Read-only Phase A size preflight. Source and per-file zlib estimates are NOT deployment bytes."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import sys
import zipfile
import zlib

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.signoff.package_rc import (
    ARCHIVE_ERRORS, F002, FRAMES, LIMIT, frame_payload, layer, regular, script_inputs, script_target,
    validate_archive, validate_f002, validate_frames,
)
from tools.signoff.probe_env import is_launcher

PARTS = ("coreBytes", "compatBytes", "textBytes", "indexBytes", "metadataBytes")
TYPES = {"image": ".png .jpg .jpeg .webp .bmp .gif .svg .avif .tif .tiff .ico",
         "audio": ".wav .mp3 .ogg .oga .opus .flac .m4a .aac .mid .midi .wma",
         "art_text": ".txt .aa .asc .ans .art .md .erb .erh .story .utf8", "csv": ".csv"}

def category(path):
    name = path.as_posix().casefold()
    ext = path.suffix.casefold()
    if ext == ".gif" and any(tag in name for tag in ("snake", "蛇版", "スネーク")):
        return "snake_gif"
    return next((k for k, v in TYPES.items() if ext in v.split()), "other")

def files(root):
    if root.is_file():
        yield root
        return
    if not root.is_dir():
        raise FileNotFoundError(str(root))

    def stop(error):
        raise error
    for parent, _, names in os.walk(root, onerror=stop):
        yield from (Path(parent) / n for n in names)

def pak_inventory(path):
    """ZIP central-directory sizes, plus CRC-checked streaming hashes. Never extract."""
    rows = {key: dict(files=0, raw_bytes=0, compressed_bytes=0, duplicate_waste_bytes=0)
            for key in (*TYPES, "snake_gif", "other")}
    hashes = set()
    duplicates = 0
    with zipfile.ZipFile(path, "r") as archive:
        entries = archive.infolist()
        for entry in entries:
            name = entry.filename.replace("\\", "/")
            if name.endswith("/") and not entry.file_size:
                continue
            with archive.open(entry) as stream:
                sha = hashlib.file_digest(stream, "sha256").digest()
            row = rows[category(Path(name))]
            row["files"] += 1
            row["raw_bytes"] += entry.file_size
            row["compressed_bytes"] += entry.compress_size
            if sha in hashes:
                row["duplicate_waste_bytes"] += entry.file_size
                duplicates += 1
            hashes.add(sha)
    totals = {key: sum(row[key] for row in rows.values()) for key in rows["other"]}
    return dict(format="zip", archive_bytes=path.stat().st_size, entries=len(entries),
                duplicate_files=duplicates, categories=rows, **totals)


def restored_inventory(root):
    """Inspect restored views, not transport ZIPs, manifests, or deployment inputs."""
    groups, archives = {}, {}
    def pak(path):
        if path.name.casefold() == "resources.pak":
            archives[path.relative_to(root).as_posix()] = pak_inventory(path)

    for path in (root / "resources.pak", root / "mount/resources.pak"):
        if path.is_file():
            regular(path)
            pak(path)
    for name in ("reference-media/raw", "mount/media", "repo-media", "PA_SOURCE-media"):
        directory = root / name
        if not directory.is_dir():
            continue
        regular(directory)
        count = size = 0
        for path in files(directory):
            size += regular(path).st_size
            count += 1
            pak(path)
        groups[name] = {"files": count, "bytes": size}
    if not groups and not archives:
        raise ValueError(f"no restored media views or resources.pak at {root}")
    return {"directories": groups, "resources_pak": archives,
            "resources_pak_status": "INSPECTED" if archives else "UNVERIFIED"}


def script_asset(path, bundle, scripts):
    if path in scripts:
        return True
    if bundle and path.is_relative_to(bundle):
        return layer(path.relative_to(bundle).as_posix()) == "script_payload"
    # Legacy --extra-assets can also name individual text frames/archives.
    return (path.name.casefold() != "resources.pak" and
            (category(path) == "art_text" or path.suffix.lower() in (".zip", ".pak", ".xz", ".gz", ".zst")))


def inventory(source, extras, excluded, gaps, *, bundle, scripts, pack):
    rows = {k: dict(files=0, raw_bytes=0, zlib_bytes=0, duplicate_waste_bytes=0)
            for k in (*TYPES, "snake_gif", "other")}
    paths, hashes, deployed, text_bytes = {}, set(), 0, 0
    roots = ([(source / "resources", False)] if source and (source / "resources").is_dir() else []) + [(p, True) for p in extras]
    for root, extra in roots:
        try:
            for p in files(root):
                p = p.resolve()
                if p not in excluded:
                    paths[p] = extra or paths.get(p, False)
        except OSError as e:
            gaps.append(str(e))
    for p, extra in sorted(paths.items()):
        try:
            h, z, raw, zipped = hashlib.sha256(), zlib.compressobj(), 0, 0
            with p.open("rb") as f:
                while chunk := f.read(256 * 1024):
                    h.update(chunk)
                    raw += len(chunk)
                    zipped += len(z.compress(chunk))
            row = rows[category(p)]
            row["zlib_bytes"] += zipped + len(z.flush())
            row["files"] += 1
            row["raw_bytes"] += raw
            fingerprint = h.digest()
            row["duplicate_waste_bytes"] += raw if fingerprint in hashes else 0
            hashes.add(fingerprint)
            if extra:
                deployed += raw
                if script_asset(p, bundle, scripts):
                    text_bytes += raw
                    if script_target(p) == F002:
                        validate_f002(p, digest(pack) if pack and pack.is_file() else None)
                    elif p in scripts or (bundle and p.is_relative_to(bundle / "mount/n01/text")):
                        validate_archive(p)
        except ARCHIVE_ERRORS as e:
            gaps.append(str(e))
    return rows, deployed, text_bytes

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def audit(source=None, pack=None, extras=(), bundle=None, reference=None, *, script_resources=(), media_root=None):
    gaps, failures = [], []
    restored = None
    if media_root is not None:
        try:
            restored = restored_inventory(media_root)
        except ARCHIVE_ERRORS as exc:
            gaps.append(f"restored media: {exc}")
    mounted = bundle / "mount/n01/native.etw" if bundle else None
    marker = mounted.with_name("native.identity") if mounted else None
    manifest = bundle / "candidate.json" if bundle else None
    registration = [p for p in (marker, manifest) if p and p.is_file()]
    excluded = {x.resolve() for p in (pack, mounted) if p for x in (p, p.with_name(p.name + ".report.json"))}
    installed = [p for p in (mounted.parent, bundle / "mount/tables") if p.is_dir()] if mounted else []
    pak = None
    if source and (source / "resources.pak").is_file():
        try:
            pak = pak_inventory(source / "resources.pak")
        except ARCHIVE_ERRORS as e:
            gaps.append(f"resources.pak: {e}")
    elif not source or not (source / "resources").is_dir():
        gaps.append("PA_SOURCE/resources missing")
    scripts = {}
    for src in script_inputs(pack, script_resources):
        try:
            path = src.resolve(strict=True)
            key = path.name.casefold()
            if key == "resources.pak" or (source and path == (source / "resources.pak").resolve()):
                raise ValueError("resources.pak belongs to media_assets")
            if key == Path(FRAMES).name:
                raise ValueError("bad-apple.zip is reserved for PA_SOURCE/bad")
            if key in scripts:
                raise ValueError(f"duplicate script resource name: {key}")
            if not path.is_file():
                raise ValueError(f"invalid script archive: {path}")
            target = bundle / script_target(path) if bundle else None
            if target and target.is_file() and target.resolve() != path:
                if digest(path) != digest(target):
                    failures.append(f"mounted script resource SHA-256 differs: {key}")
                excluded.add(path)
                path = target.resolve()
            scripts[key] = path
        except (OSError, ValueError) as exc:
            gaps.append(str(exc))
    mounted_frames = bundle / FRAMES if bundle else None
    frame_bytes = 0
    try:
        frames = frame_payload(source)
        frame_bytes = len(frames)
        if frames and extras:
            excluded.update(p.resolve() for p in (source / "bad").iterdir())
        if mounted_frames and mounted_frames.is_file():
            frame_bytes = mounted_frames.stat().st_size
            excluded.add(mounted_frames.resolve())
            validate_frames(mounted_frames)
            if frames and digest(mounted_frames) != hashlib.sha256(frames).hexdigest():
                failures.append("mounted Bad Apple frames differ from PA_SOURCE")
        elif frames and bundle and (bundle / "RELEASE_MANIFEST.json").is_file():
            failures.append("release missing Bad Apple frames")
    except ARCHIVE_ERRORS as exc:
        gaps.append(f"Bad Apple: {exc}")
    rows, deployed, side = inventory(source, [*extras, *installed, *registration, *scripts.values()],
                                      excluded, gaps, bundle=bundle.resolve() if bundle else None,
                                      scripts=set(scripts.values()), pack=pack)
    required_side = side
    side += frame_bytes
    deployed += frame_bytes
    complete = not gaps
    size = upper = lower = None
    if not is_launcher(reference):
        gaps.append("PA_REF entry missing")
    if not mounted or not mounted.is_file():
        gaps.append("PA_BUNDLE mounted native.etw missing")
    if not pack or not pack.is_file():
        gaps.append("formal --pack missing")
    else:
        try:
            from tools.n01.binary_pack import HEADER, MAGIC
            from tools.n01.launch import _receipt
            with pack.open("rb") as f:
                header = f.read(HEADER.size)
                size = os.fstat(f.fileno()).st_size
            fields = HEADER.unpack(header) if len(header) == HEADER.size else ()
            if pack.name.lower() != "native.etw" or fields[:8] != (MAGIC, 1, 0, 0, size, 128, 320, 5) or not fields[8]:
                raise ValueError("invalid native.etw v1 package header")
            lower = size + side
            report = json.loads(pack.with_name(pack.name + ".report.json").read_text(encoding="utf-8-sig"))
            if report.get("bootable") is not True or report.get("publishable") is False:
                raise ValueError("non-bootable or isolated layout; not a formal package")
            def n(key):
                v = report.get(key)
                if type(v) is not int or v < 0:
                    raise ValueError("missing/invalid " + key)
                return v
            if n("fileBytes") != size or sum(n(k) for k in PARTS) != size:
                raise ValueError("package byte breakdown mismatch")
            lower += n("pendingRouteRawBudget")
            bound = n("totalUpperBound")
            if bound < size:
                raise ValueError("totalUpperBound smaller than package")
            if "requiredSidecarBytes" in report and n("requiredSidecarBytes") > required_side:
                gaps.append("deployed sidecars incomplete")
                lower += n("requiredSidecarBytes") - required_side
                complete = False
            upper = max(lower, bound + side) if complete else None
            if mounted and mounted.is_file():
                sha = digest(pack)
                if mounted.resolve() != pack.resolve() and digest(mounted) != sha:
                    failures.append("mounted package SHA-256 differs")
                pins = []
                if marker in registration:
                    pins.append(_receipt(marker.read_text(encoding="ascii"))["packageSha256"])
                if manifest in registration:
                    meta = json.loads(manifest.read_text(encoding="utf-8-sig"))
                    if "pack_sha256" in meta:
                        pins.append(meta["pack_sha256"] if meta.get("pack_format") == "ETWKJ001" else "")
                if not pins:
                    gaps.append("missing mounted package registration")
                if any(pin != sha for pin in pins) or report.get("packageSha256", sha) != sha:
                    failures.append("registered package SHA-256 differs")
        except (OSError, ValueError, TypeError, AttributeError) as e:
            gaps.append(str(e))
    measured = upper if upper is not None else lower
    if measured is not None and measured > LIMIT:
        failures.append("171,000,000 B exceeded")
    return dict(status="FAIL" if failures else "UNVERIFIED" if gaps else "PASS", reasons=failures + gaps,
                limit_bytes=LIMIT, pack_bytes=size, deployed_sidecar_bytes=deployed, script_sidecar_bytes=side,
                bad_apple_bytes=frame_bytes,
                script_payload_bytes=size + side if size is not None else None, lower_bound_bytes=lower,
                total_upper_bound_bytes=upper, headroom_bytes=None if upper is None else LIMIT-upper,
                proven_over_bytes=max(0, (measured or 0)-LIMIT), categories=rows, resources_pak=pak, restored_media=restored)

def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    for flag, env in (("source", "PA_SOURCE"), ("bundle", "PA_BUNDLE"), ("reference", "PA_REF")):
        p.add_argument("--"+flag, type=Path, default=os.getenv(env) or None)
    p.add_argument("--pack", type=Path, help="formal native.etw with its adjacent .report.json")
    p.add_argument("--extra-assets", type=Path, nargs="+", action="extend", default=[],
                   help="actual required deployed sidecars, files or folders (not speculative source assets)")
    p.add_argument("--media-root", type=Path, help="read-only media restore directory (not PA_SOURCE or an RC)")
    p.add_argument("--script-resource", type=Path, action="append", default=[],
                   help="script-bound ZIP or native.etw.f002 as passed to package_rc (repeatable)")
    p.add_argument("--format", choices=("json", "markdown", "both"), default="both")
    a = p.parse_args(argv)
    r = audit(a.source, a.pack, a.extra_assets, a.bundle, a.reference, script_resources=a.script_resource, media_root=a.media_root)
    if a.format != "markdown":
        print(json.dumps(r, ensure_ascii=True))
    if a.format != "json":
        print("| Category | Files | Raw B | zlib estimate B | SHA-256 waste B |\n|---|---:|---:|---:|---:|")
        for name, v in r["categories"].items():
            print("| " + " | ".join([name, *map(str, v.values())]) + " |")
        if view := r["restored_media"]:
            print("\n| Restored view (not deployment bytes) | Files | Bytes |\n|---|---:|---:|")
            for name, row in view["directories"].items():
                print(f"| {name} | {row['files']} | {row['bytes']} |")
            if not view["resources_pak"]:
                print("| resources.pak (UNVERIFIED: not present) | 0 | ? |")
            for name, row in view["resources_pak"].items():
                print(f"| {name} (archive) | {row['files']} | {row['archive_bytes']} |")
        if pak := r["resources_pak"]:
            print("\n| Source | Archive B | Entries | Files | Raw B | Compressed B | Duplicates | SHA-256 waste B |")
            print("|---|---:|---:|---:|---:|---:|---:|---:|")
            print("| resources.pak | " + " | ".join(str(pak[k]) for k in ("archive_bytes", "entries", "files",
                  "raw_bytes", "compressed_bytes", "duplicate_files", "duplicate_waste_bytes")) + " |")
        print("\n| Gate | Limit B | Pack B | Deployed sidecars B | Script payload B | Script upper bound B | Headroom B | Proven over B |")
        print("|---|---:|---:|---:|---:|---:|---:|---:|")
        print("| " + " | ".join(str(r[k]) if r[k] is not None else "?" for k in ("status", "limit_bytes",
              "pack_bytes", "deployed_sidecar_bytes", "script_payload_bytes", "total_upper_bound_bytes", "headroom_bytes", "proven_over_bytes")) + " |")
        if r["reasons"]:
            print("; ".join(r["reasons"]))
    return {"PASS": 0, "FAIL": 1, "UNVERIFIED": 2}[r["status"]]

if __name__ == "__main__":
    sys.exit(main())
