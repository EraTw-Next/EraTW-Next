"""Offline ETWKJ001 route manifest scanner.

The scanner only reads an explicit route document and the selected root.  It
never creates, follows, or repairs a route.  A missing route is a failed scan,
not an empty success.
"""
from __future__ import annotations

import argparse
import json
import stat
import sys
from pathlib import Path, PureWindowsPath
from typing import Any

FORMAT = "ETWKJ001"
_PATH_FIELDS = ("path", "file", "source", "sourceFile", "file_path")
_ROUTE_FIELDS = ("route", "id", "key", "name")
_REPARSE_POINT = 0x400


def _unique_object(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    value = dict(pairs)
    if len(value) != len(pairs):
        raise ValueError("duplicate JSON field")
    return value


def _decode_json(path: Path) -> Any:
    try:
        text = path.read_text(encoding="utf-8-sig")
    except (OSError, UnicodeError) as exc:
        raise ValueError(f"cannot read route JSON: {exc}") from exc
    try:
        return json.loads(text, object_pairs_hook=_unique_object,
                          parse_constant=lambda value: (_ for _ in ()).throw(
                              ValueError(f"invalid JSON constant: {value}")))
    except (TypeError, ValueError, json.JSONDecodeError) as exc:
        raise ValueError(f"invalid route JSON: {exc}") from exc


def _load_source(source: Any) -> Any:
    if isinstance(source, (Path, str)):
        path = Path(source)
        if path.exists():
            return _decode_json(path)
        if isinstance(source, str):
            try:
                return json.loads(source, object_pairs_hook=_unique_object)
            except (TypeError, ValueError, json.JSONDecodeError) as exc:
                raise ValueError(f"route source is neither a file nor JSON: {exc}") from exc
        raise ValueError(f"route JSON does not exist: {path}")
    return source


def _route_key(value: Any) -> str:
    if isinstance(value, str):
        return value
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":"))


def _route_rows(document: Any) -> tuple[list[Any], str | None]:
    if isinstance(document, list):
        return document, None
    if not isinstance(document, dict):
        raise ValueError("route document must be an object or array")

    declared = document.get("format")
    if declared is not None and declared != FORMAT:
        raise ValueError(f"unsupported route format: {declared!r}")

    if "routes" in document:
        rows = document["routes"]
        if isinstance(rows, dict):
            rows = [{"route": key, "path": value} for key, value in rows.items()]
        if not isinstance(rows, list):
            raise ValueError("routes must be an array or route-to-path object")
        return rows, declared

    if "route" in document and any(field in document for field in _PATH_FIELDS):
        return [document], declared

    # A bare route-to-path object is an explicit structure too.  Metadata keys
    # are not accepted here, so an incomplete record becomes a document error.
    if document and all(isinstance(value, str) for value in document.values()):
        return [{"route": key, "path": value} for key, value in document.items()], declared
    raise ValueError("route document must contain routes")


def _is_link(path: Path) -> bool:
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & _REPARSE_POINT)


def _root_path(root: Path | str) -> tuple[Path | None, str | None]:
    lexical = Path(root).absolute()
    try:
        for item in (*reversed(lexical.parents), lexical):
            info = item.lstat()
            if stat.S_ISLNK(info.st_mode) or bool(
                getattr(info, "st_file_attributes", 0) & _REPARSE_POINT
            ):
                return None, "root-is-symlink"
    except OSError as exc:
        return None, f"root-unreadable: {exc}"
    if not stat.S_ISDIR(info.st_mode):
        return None, "root-not-directory"
    return lexical, None


def _normal_path(raw: Any) -> tuple[str | None, str | None]:
    if not isinstance(raw, str) or not raw:
        return None, "path-required"
    if "\x00" in raw:
        return None, "path-nul"
    windows = PureWindowsPath(raw)
    if windows.is_absolute() or windows.drive or raw.startswith(("/", "\\")):
        return None, "path-outside-root"
    parts = raw.replace("\\", "/").split("/")
    if any(part in ("", ".") for part in parts):
        return None, "path-not-canonical"
    if any(part == ".." for part in parts):
        return None, "path-traversal"
    return "/".join(parts), None


def _route_value(row: Any) -> tuple[Any, Any, str | None]:
    if not isinstance(row, dict):
        return None, None, "route-entry-not-object"
    route = next((row[field] for field in _ROUTE_FIELDS if field in row), None)
    path = next((row[field] for field in _PATH_FIELDS if field in row), None)
    if route is None:
        return None, path, "route-required"
    if isinstance(route, (dict, list)) and not route:
        return route, path, "route-required"
    if not isinstance(route, (str, int, float, bool, dict, list)):
        return route, path, "route-invalid"
    return route, path, None


def _under_root_without_links(root: Path, relative: str) -> tuple[Path | None, str | None]:
    target = root.joinpath(*relative.split("/"))
    current = root
    for part in relative.split("/"):
        current = current / part
        if _is_link(current):
            return None, "path-symlink"
        try:
            current.lstat()
        except FileNotFoundError:
            break
        except OSError as exc:
            return None, f"path-unreadable: {exc}"
    try:
        resolved = target.resolve(strict=False)
        resolved.relative_to(root.resolve(strict=True))
    except (OSError, ValueError):
        return None, "path-outside-root"
    return target, None


def scan_routes(root: Path | str, routes: Any) -> dict[str, Any]:
    """Scan explicit ETWKJ001 routes under *root* deterministically.

    ``routes`` may be a JSON path, a JSON string, an array of records, an
    object containing ``routes``, or a route-to-relative-path mapping.  A route
    record uses ``route`` (or ``id``/``key``) and ``path`` (or ``file``/
    ``source``/``sourceFile``).
    """
    result: dict[str, Any] = {
        "format": FORMAT,
        "status": "FAIL",
        "present": [],
        "missing": [],
        "invalid": [],
    }
    root_path, root_error = _root_path(root)
    if root_error:
        result["invalid"] = [{"reason": root_error}]
        return result
    try:
        document = _load_source(routes)
        rows, _ = _route_rows(document)
    except ValueError as exc:
        result["invalid"] = [{"reason": "route-document", "detail": str(exc)}]
        return result

    parsed: list[tuple[str, Any, str | None, str | None]] = []
    for row in rows:
        route, raw_path, error = _route_value(row)
        key = _route_key(route) if route is not None else ""
        normalized, path_error = _normal_path(raw_path)
        parsed.append((key, route, normalized, error or path_error))

    counts: dict[str, int] = {}
    for key, route, _, _ in parsed:
        if route is not None:
            counts[key] = counts.get(key, 0) + 1

    for key, route, relative, error in parsed:
        item: dict[str, Any] = {"route": route}
        if relative is not None:
            item["path"] = relative
        if route is not None and counts[key] > 1:
            item["reason"] = "duplicate-route"
            result["invalid"].append(item)
            continue
        if error:
            item["reason"] = error
            result["invalid"].append(item)
            continue
        target, path_error = _under_root_without_links(root_path, relative)
        if path_error:
            item["reason"] = path_error
            result["invalid"].append(item)
            continue
        try:
            info = target.lstat()
        except FileNotFoundError:
            result["missing"].append(item)
            continue
        except OSError as exc:
            item["reason"] = f"path-unreadable: {exc}"
            result["invalid"].append(item)
            continue
        if not stat.S_ISREG(info.st_mode):
            item["reason"] = "path-not-regular-file"
            result["invalid"].append(item)
        else:
            result["present"].append(item)

    for name in ("present", "missing", "invalid"):
        result[name].sort(key=lambda item: (
            _route_key(item.get("route")), item.get("path", ""), item.get("reason", "")
        ))
    result["counts"] = {name: len(result[name]) for name in ("present", "missing", "invalid")}
    if not result["missing"] and not result["invalid"]:
        result["status"] = "PASS"
    return result


scan = scan_routes


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Scan ETWKJ001 route JSON under a local root.")
    parser.add_argument("root", type=Path)
    parser.add_argument("routes", type=Path)
    args = parser.parse_args(argv)
    report = scan_routes(args.root, args.routes)
    print(json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2))
    return 0 if report["status"] == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
