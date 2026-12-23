"""Drive the existing W3 launchers and preserve raw host observations.

Launches require --execute. This observation entry cannot certify cold conditions,
matched workload, resident-memory deltas or allocation attribution.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from typing import Any

_BASELINE = ("title", "interactive", "authors", "reload", "rotation")
_REQUIRED = ("PA_GAME", "PA_BUNDLE", "PA_NEXT", "PA_REF", "PA_REV23", "GODOT_BIN")


def _emit(status: str, reason: str, **values: Any) -> None:
    print(json.dumps({"status": status, "reason": reason, **values}, ensure_ascii=False), flush=True)


def _path(raw: str, root: Path) -> Path:
    path = Path(raw).expanduser()
    return (path if path.is_absolute() else root / path).resolve()


def _run(name: str, command: list[str], root: Path, env: dict[str, str]) -> dict[str, Any]:
    try:
        completed = subprocess.run(command, cwd=root, env=env, capture_output=True,
                                   text=True, encoding="utf-8", errors="replace", timeout=300,
                                   check=False)
    except subprocess.TimeoutExpired as error:
        _emit("MEASURE_INVALID", "launcher timed out; descendant shutdown is unverified", entry=name)
        return {"name": name, "status": "MEASURE_INVALID", "cause": str(error),
                "descendant_shutdown": "UNVERIFIED"}
    except OSError as error:
        _emit("MEASURE_INVALID", "launcher could not start", entry=name, cause=str(error))
        return {"name": name, "status": "MEASURE_INVALID", "cause": str(error)}
    samples = []
    for line in completed.stdout.splitlines():
        print(line, flush=True)
        try:
            sample = json.loads(line)
        except json.JSONDecodeError:
            continue
        if isinstance(sample, dict) and sample.get("schema") == "w3-host-observation-v1":
            samples.append(sample)
    if completed.stderr:
        print(completed.stderr, file=sys.stderr, end="", flush=True)
    valid = completed.returncode == 0 and bool(samples) and all(
        sample.get("status") != "MEASURE_INVALID" and sample.get("probePoints")
        and sample.get("projection_samples_ms") for sample in samples)
    return {"name": name, "status": "UNVERIFIED" if valid else "MEASURE_INVALID",
            "returncode": completed.returncode, "command": command, "samples": samples}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--stage", choices=("baseline", "final"), required=True)
    parser.add_argument("--case", action="append", default=[], help="Eight actual W5 windows for --stage final.")
    parser.add_argument("--execute", action="store_true", help="Explicitly launch the prebuilt local entries.")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    cases = list(_BASELINE) if args.stage == "baseline" else args.case
    if (args.stage == "baseline" and args.case) or (args.stage == "final" and
            (len(cases) != 8 or len(set(cases)) != 8 or any(not case.strip() for case in cases))):
        _emit("MEASURE_INVALID", "baseline uses five fixed windows; final requires eight distinct --case values")
        return 2
    missing = [name for name in _REQUIRED if not os.environ.get(name)]
    if missing:
        _emit("MEASURE_INVALID", "missing authorized local inputs", missing=missing)
        return 2
    paths = {name: _path(os.environ[name], root) for name in _REQUIRED}
    package = _path(str(args.package), root)
    for name, path in paths.items():
        is_directory = name in ("PA_GAME", "PA_BUNDLE", "PA_NEXT")
        if not (path.is_dir() if is_directory else path.is_file()):
            _emit("MEASURE_INVALID", "authorized input has wrong type or is missing", input=name, path=str(path))
            return 2
    if package.suffix.lower() != ".etw" or not package.is_file():
        _emit("MEASURE_INVALID", "an existing ETWKJ001 candidate is required", package=str(package))
        return 2
    host = paths["PA_NEXT"]
    mounted_pack = paths["PA_BUNDLE"] / "mount/n01/native.etw"
    if not (host / ".godot/mono/temp/bin/Debug/gemuera-c#.dll").is_file() or not mounted_pack.is_file():
        _emit("UNVERIFIED", "prebuilt host or registered mounted candidate is missing")
        return 2
    if not args.execute:
        _emit("UNVERIFIED", "launch not requested; no measurement was executed", stage=args.stage,
              cases=cases, probePoints=[], references={name: str(paths[name]) for name in ("PA_REF", "PA_REV23")})
        return 2
    # Both production launchers also verify package binding. Check the two actual
    # package files before starting so this script never compares different candidates.
    def digest(path: Path) -> bytes:
        with path.open("rb") as stream:
            return hashlib.file_digest(stream, "sha256").digest()
    if digest(package) != digest(mounted_pack):
        _emit("MEASURE_INVALID", "developer and mounted package bytes differ")
        return 1
    output = _path(os.environ.get("PA_OUT", "D:/AI_studio/ERATW-NEXT-work/phase-a"), root)
    output.mkdir(parents=True, exist_ok=True)
    run_root = Path(tempfile.mkdtemp(prefix="w3-observations-", dir=output))
    env = os.environ.copy()
    env.update(ERATW_W3_MEASURE="1", PA_NEXT=str(host), GODOT_BIN=str(paths["GODOT_BIN"]))
    commands = (
        ("developer", [sys.executable, str(root / "tools/run_player.py"), "--upstream", str(host),
                       "--game", str(paths["PA_GAME"]), "--n01-pack", str(package),
                       "--n01-save-root", str(run_root / "developer")]),
        ("mounted", [sys.executable, str(root / "tools/run_mounted_trial.py"),
                     "--bundle", str(paths["PA_BUNDLE"]), "--data-root", str(run_root / "mounted")]),
    )
    runs = []
    for name, command in commands:
        observed = _run(name, command, root, env)
        runs.append(observed)
        if observed["status"] == "MEASURE_INVALID":
            break
    invalid = any(run["status"] == "MEASURE_INVALID" for run in runs)
    _emit("MEASURE_INVALID" if invalid else "UNVERIFIED",
          "raw observations only; controlled workload, cold pairs and allocation evidence remain unavailable",
          stage=args.stage, requested_cases=cases, runs=runs, data_root=str(run_root),
          cold_start="UNVERIFIED", resident_memory="UNVERIFIED", workloadMatched="UNVERIFIED",
          allocations="UNVERIFIED", reference_comparison="UNVERIFIED")
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
