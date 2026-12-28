"""Read-only Phase A size preflight. Source and per-file zlib estimates are NOT deployment bytes."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import sys
import zlib

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.n01 import publication as gate
from tools.n01.binary_pack import LIMIT
from tools.signoff.package_rc import verified_runtime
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

def inventory(source, extras, excluded, gaps):
    rows = {k: dict(files=0, raw_bytes=0, zlib_bytes=0, duplicate_waste_bytes=0)
            for k in (*TYPES, "snake_gif", "other")}
    paths, hashes, deployed = {}, set(), 0
    roots = [(p, True) for p in extras]
    if source and (source / "resources").is_dir():
        roots.append((source / "resources", False))
    elif source and (source / "resources.pak").is_file():
        roots.append((source / "resources.pak", False))
    else:
        gaps.append("PA_SOURCE resource inventory missing")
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
            digest = h.digest()
            row["duplicate_waste_bytes"] += raw if digest in hashes else 0
            hashes.add(digest)
            deployed += raw if extra else 0
        except OSError as e:
            gaps.append(str(e))
    return rows, deployed

def audit(source=None, pack=None, extras=(), bundle=None, reference=None, expected_sha256=None):
    gaps, failures = [], []
    if not reference or not reference.is_file() or reference.suffix.lower() not in (".exe", ".py"):
        gaps.append("PA_REF entry missing")
    size = pack.stat().st_size if pack and pack.is_file() else None
    side = upper = None
    lower = size
    deployed = []
    try:
        report, _, stamp = verified_runtime(pack, expected_sha256, bundle, source=source)
        paths = gate.sidecar_files(bundle / "mount/n01/native.etw")
        deployed = list(paths.values())
        for item in extras:
            for path in files(item):
                gate.require(any(path.name == target.name and gate.digest(path) == gate.digest(target)
                                 for target in deployed), f"unregistered script resource: {path}")
        if source and (source / "resources.pak").is_file():
            gate.require(gate.digest(source / "resources.pak") == stamp["resources_sha256"], "resources.pak changed")
        side = report["requiredSidecarBytes"]
        lower = size + side
        upper = report["scriptUpperBound"]
    except (OSError, gate.Unverified) as exc:
        gaps.append(str(exc))
    except (ValueError, KeyError, TypeError) as exc:
        failures.append(str(exc))
    rows, measured = inventory(source, deployed, set(), gaps)
    if side is not None and measured != side:
        failures.append("deployed script resource total changed")
    if lower is not None and lower > LIMIT:
        failures.append("171,000,000 B exceeded")
    return dict(status="FAIL" if failures else "UNVERIFIED" if gaps else "PASS", reasons=failures + gaps,
                limit_bytes=LIMIT, pack_bytes=size, deployed_sidecar_bytes=side, lower_bound_bytes=lower,
                total_upper_bound_bytes=upper, headroom_bytes=None if upper is None else LIMIT-upper,
                proven_over_bytes=max(0, (lower or 0)-LIMIT), categories=rows)


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    for flag, env in (("source", "PA_SOURCE"), ("bundle", "PA_BUNDLE"), ("reference", "PA_REF")):
        p.add_argument("--"+flag, type=Path, default=os.getenv(env) or None)
    p.add_argument("--expected-sha256", default=os.getenv("PA_PACKAGE_SHA256"))
    p.add_argument("--pack", type=Path, help="formal native.etw with its adjacent .report.json")
    p.add_argument("--extra-assets", type=Path, nargs="+", action="extend", default=[],
                   help="actual required deployed sidecars, files or folders (not speculative source assets)")
    p.add_argument("--format", choices=("json", "markdown", "both"), default="both")
    a = p.parse_args(argv)
    r = audit(a.source, a.pack, a.extra_assets, a.bundle, a.reference, a.expected_sha256)
    if a.format != "markdown":
        print(json.dumps(r, ensure_ascii=True))
    if a.format != "json":
        print("| Category | Files | Raw B | zlib estimate B | SHA-256 waste B |\n|---|---:|---:|---:|---:|")
        for name, v in r["categories"].items():
            print("| " + " | ".join([name, *map(str, v.values())]) + " |")
        print("\n| Gate | Limit B | Pack B | Deployed sidecars B | Upper bound B | Headroom B | Proven over B |")
        print("|---|---:|---:|---:|---:|---:|---:|")
        print("| " + " | ".join(str(r[k]) if r[k] is not None else "?" for k in ("status", "limit_bytes",
              "pack_bytes", "deployed_sidecar_bytes", "total_upper_bound_bytes", "headroom_bytes", "proven_over_bytes")) + " |")
        if r["reasons"]:
            print("; ".join(r["reasons"]))
    return {"PASS": 0, "FAIL": 1, "UNVERIFIED": 2}[r["status"]]

if __name__ == "__main__":
    sys.exit(main())
