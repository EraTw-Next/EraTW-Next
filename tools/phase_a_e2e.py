"""Offline Phase A preflight for a local ETWKJ001 candidate.

This module observes files and injected contract evidence only.  It does not
build, pack, launch, modify, or claim baseline/live-machine validation.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import stat
import sys
from pathlib import Path
from typing import Any, Callable

from tools.n01.scan_routes import scan_routes

FORMAT = "ETWKJ001"
MAX_BYTES = 171_000_000
_REPARSE_POINT = 0x400
_HEX64 = frozenset("0123456789abcdefABCDEF")


def _is_link(path: Path) -> bool:
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & _REPARSE_POINT)


def _status(status: str, reason: str, **details: Any) -> dict[str, Any]:
    return {"status": status, "reason": reason, **details}


def check_package(package: Path | str | None, expected_sha256: str | None = None) -> dict[str, Any]:
    """Check ETWKJ001 magic, regular-file identity, and an optional SHA256 pin."""
    if package is None:
        return _status("UNVERIFIED", "package-not-supplied", identity=None)
    path = Path(package)
    if _is_link(path):
        return _status("FAIL", "package-is-symlink", path=str(path), identity=None)
    try:
        info = path.lstat()
    except OSError as exc:
        return _status("FAIL", "package-unreadable", path=str(path), detail=str(exc), identity=None)
    if not stat.S_ISREG(info.st_mode):
        return _status("FAIL", "package-not-regular-file", path=str(path), identity=None)

    digest = hashlib.sha256()
    try:
        with path.open("rb") as stream:
            header = stream.read(8)
            digest.update(header)
            while chunk := stream.read(1024 * 1024):
                digest.update(chunk)
    except OSError as exc:
        return _status("FAIL", "package-unreadable", path=str(path), detail=str(exc), identity=None)
    actual = digest.hexdigest()
    identity = {
        "format": header.decode("ascii", errors="replace"),
        "bytes": info.st_size,
        "sha256": actual,
        "expected_sha256": expected_sha256,
    }
    if header != FORMAT.encode("ascii"):
        return _status("FAIL", "package-format", path=str(path), identity=identity)
    if expected_sha256 is None:
        return _status("UNVERIFIED", "expected-sha256-not-supplied", path=str(path), identity=identity)
    if (not isinstance(expected_sha256, str) or len(expected_sha256) != 64
            or any(char not in _HEX64 for char in expected_sha256)):
        return _status("FAIL", "expected-sha256-invalid", path=str(path), identity=identity)
    if actual.casefold() != expected_sha256.casefold():
        return _status("FAIL", "package-sha256-mismatch", path=str(path), identity=identity)
    return _status("PASS", "package-identity-and-sha256-match", path=str(path), identity=identity)


def check_routes(root: Path | str | None, routes: Any) -> dict[str, Any]:
    if root is None or routes is None:
        return _status("UNVERIFIED", "routes-not-supplied", scan=None)
    scan = scan_routes(root, routes)
    if scan["status"] == "PASS":
        return _status("PASS", "routes-complete-and-valid", scan=scan)
    return _status("FAIL", "route-gap-or-invalid-route", scan=scan)


def check_hook_contract(contract: Any = None, checker: Callable[[], Any] | None = None) -> dict[str, Any]:
    """Evaluate injected hook evidence without discovering or changing hooks."""
    if checker is not None:
        try:
            contract = checker()
        except Exception as exc:  # injected evidence is a boundary, not a host
            return _status("FAIL", "hook-checker-error", detail=str(exc))
    if contract is None:
        return _status("UNVERIFIED", "hook-contract-not-supplied")
    if isinstance(contract, (Path, str)) and Path(contract).is_file():
        try:
            contract = json.loads(Path(contract).read_text(encoding="utf-8"))
        except (OSError, ValueError, UnicodeError) as exc:
            return _status("FAIL", "hook-contract-unreadable", detail=str(exc))
    if isinstance(contract, bool):
        return _status("PASS" if contract else "FAIL", "injected-hook-contract")
    if isinstance(contract, str) and contract.upper() in {"PASS", "FAIL", "UNVERIFIED"}:
        return _status(contract.upper(), "injected-hook-contract")
    if isinstance(contract, dict):
        declared = contract.get("status")
        if isinstance(declared, str) and declared.upper() in {"PASS", "FAIL", "UNVERIFIED"}:
            return _status(declared.upper(), "injected-hook-contract", evidence=contract)
        if "verified" in contract and type(contract["verified"]) is bool:
            return _status("PASS" if contract["verified"] else "FAIL",
                           "injected-hook-contract", evidence=contract)
        if "expected" in contract and "actual" in contract:
            same = contract["expected"] == contract["actual"]
            return _status("PASS" if same else "FAIL", "hook-contract-comparison", evidence=contract)
        if isinstance(contract.get("required"), list) and isinstance(contract.get("present"), list):
            missing = sorted(set(contract["required"]) - set(contract["present"]))
            return _status("PASS" if not missing else "FAIL", "hook-contract-membership",
                           missing=missing, evidence=contract)
    return _status("UNVERIFIED", "hook-contract-shape-unrecognized", evidence=contract)


def _directory_size(root: Path) -> int | None:
    if _is_link(root):
        return None
    try:
        info = root.lstat()
    except OSError:
        return None
    if not stat.S_ISDIR(info.st_mode):
        return None
    total = 0
    for current, directories, files in os.walk(root, followlinks=False):
        current_path = Path(current)
        kept = []
        for name in directories:
            candidate = current_path / name
            if _is_link(candidate):
                return None
            kept.append(name)
        directories[:] = kept
        for name in files:
            candidate = current_path / name
            if _is_link(candidate):
                return None
            try:
                file_info = candidate.lstat()
            except OSError:
                return None
            if not stat.S_ISREG(file_info.st_mode):
                return None
            total += file_info.st_size
    return total


def check_size(total_size: int | None = None, *, source: Path | str | None = None,
               limit: int = MAX_BYTES) -> dict[str, Any]:
    if total_size is None and source is not None:
        path = Path(source)
        try:
            info = path.lstat()
        except OSError as exc:
            return _status("FAIL", "size-source-unreadable", detail=str(exc))
        if _is_link(path):
            return _status("FAIL", "size-source-is-symlink")
        total_size = info.st_size if stat.S_ISREG(info.st_mode) else _directory_size(path)
    if type(total_size) is not int or total_size < 0:
        return _status("UNVERIFIED", "total-size-not-supplied")
    if total_size > limit:
        return _status("FAIL", "total-size-over-limit", bytes=total_size, limit=limit)
    return _status("PASS", "total-size-within-limit", bytes=total_size, limit=limit)


def preflight(root: Path | str | None = None, routes: Any = None,
              package: Path | str | None = None, expected_sha256: str | None = None,
              hook_contract: Any = None, total_size: int | None = None, *,
              package_path: Path | str | None = None, route_root: Path | str | None = None,
              route_json: Any = None, hook_checker: Callable[[], Any] | None = None,
              total_bytes: int | None = None) -> dict[str, Any]:
    """Return structured PASS/FAIL/UNVERIFIED offline evidence.

    Keyword aliases make the boundary explicit for callers that name paths by
    their role.  No alias changes the checks or writes to the candidate.
    """
    if package is None:
        package = package_path
    if root is None:
        root = route_root
    if routes is None:
        routes = route_json
    if total_size is None:
        total_size = total_bytes

    package_check = check_package(package, expected_sha256)
    route_check = check_routes(root, routes)
    size_source = package if total_size is None else None
    size_check = check_size(total_size, source=size_source)
    hook_check = check_hook_contract(hook_contract, hook_checker)
    checks = {
        "package": package_check,
        "routes": route_check,
        "hooks": hook_check,
        "size": size_check,
    }
    statuses = [item["status"] for item in checks.values()]
    overall = "FAIL" if "FAIL" in statuses else ("UNVERIFIED" if "UNVERIFIED" in statuses else "PASS")
    identity = package_check.get("identity")
    return {
        "format": FORMAT,
        "status": overall,
        "checks": checks,
        "package_sha256": identity.get("sha256") if identity else None,
        "total_bytes": size_check.get("bytes"),
        "claims": {"baseline": "UNVERIFIED", "live_machine": "UNVERIFIED"},
        "write_performed": False,
    }


run_preflight = preflight


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Run offline Phase A ETWKJ001 preflight.")
    parser.add_argument("--root", type=Path)
    parser.add_argument("--routes", type=Path)
    parser.add_argument("--package", type=Path)
    parser.add_argument("--expected-sha256")
    parser.add_argument("--hook-contract", type=Path)
    parser.add_argument("--total-size", type=int)
    args = parser.parse_args(argv)
    report = preflight(root=args.root, routes=args.routes, package=args.package,
                       expected_sha256=args.expected_sha256,
                       hook_contract=args.hook_contract, total_size=args.total_size)
    print(json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2))
    return {"PASS": 0, "FAIL": 1, "UNVERIFIED": 2}[report["status"]]


if __name__ == "__main__":
    sys.exit(main())
