"""Read-only ETWKJ001 route and W4 author-slot scanners.

The legacy :func:`scan_routes` API checks an explicit route-to-file manifest.
The W4 scanner consumes explicit package routes, W1 source ledgers, and an
explicit selector/declaration manifest.  It never invents an author, follows a
link, or treats a route hit as proof of an executable author body.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import os
import stat
import sys
from collections import Counter, defaultdict
from io import BytesIO
from pathlib import Path, PureWindowsPath
from typing import Any

FORMAT = "ETWKJ001"
W4_FORMAT = "ETWKJ001-W4-AUTHOR-SLOTS"
DENOMINATOR = {"declarations": 204, "roles": 137, "slots": 204, "multi_slots": 51}
_PATH_FIELDS = ("path", "file", "source", "sourceFile", "file_path")
_ROUTE_FIELDS = ("route", "id", "key", "name")
_REPARSE_POINT = 0x400
_SOURCE_STATUSES = frozenset({
    "MISSING", "DYNAMIC_CANDIDATE", "DIRECT_SOURCE", "MAPPED", "PACKED", "RETIRED",
})
_GAP_ORDER = (
    "SLOT_DECLARATION_MISSING",
    "EVENT_ROUTE_MISSING",
    "AUTHOR_BODY_MISSING",
    "PUBLIC_DEPENDENCY_MISSING",
    "RETURN_OR_CUTOUT_MISSING",
    "SILENT_UNPROVEN",
    "MISSING_SOURCE_UNVERIFIED",
    "SOURCE_LEDGER_INCOMPLETE",
)
_INPUT_MANIFEST_NAMES = (
    "w4-input.json", "w4_inputs.json", "author_slots.json", "slots.json", "inputs.json",
)
# Wave 41: these W1 bodies compiled, but their nonempty argument lists
# prevent publication as zero-argument roots. Track routes, not body success.
_W3_PARAMETER_ROOT_IDS = {
    *(f"F007.{n:03}" for n in (*range(12, 15), *range(18, 22), *range(24, 30), *range(31, 44))),
    *(f"F094.{n:03}" for n in range(12, 19)), "F024.018", "F040.012",
}
_DEFAULT_SOURCE_DIR = "eraTW4.981-261127-SHISHASOSEI-ref"


def _default_source_root() -> Path:
    configured = os.environ.get("PA_SOURCE")
    if configured:
        return Path(configured)
    return Path(__file__).resolve().parents[2] / _DEFAULT_SOURCE_DIR


class _InputError(ValueError):
    pass


def _unique_object(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    value = dict(pairs)
    if len(value) != len(pairs):
        raise ValueError("duplicate JSON field")
    return value


def _decode_json(path: Path) -> Any:
    try:
        text = path.read_text(encoding="utf-8-sig")
    except (OSError, UnicodeError) as exc:
        raise ValueError(f"cannot read JSON: {exc}") from exc
    try:
        return json.loads(
            text,
            object_pairs_hook=_unique_object,
            parse_constant=lambda value: (_ for _ in ()).throw(
                ValueError(f"invalid JSON constant: {value}")
            ),
        )
    except (TypeError, ValueError, json.JSONDecodeError) as exc:
        raise ValueError(f"invalid JSON: {exc}") from exc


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
    if declared is not None and declared not in (FORMAT, W4_FORMAT):
        raise ValueError(f"unsupported route format: {declared!r}")

    if "routes" in document:
        rows = document["routes"]
        if isinstance(rows, dict):
            rows = [{"route": key, "path": value} for key, value in rows.items()]
        if not isinstance(rows, list):
            raise ValueError("routes must be an array or route-to-path object")
        return rows, declared

    if "route_index" in document:
        rows = document["route_index"]
        if not isinstance(rows, list):
            raise ValueError("route_index must be an array")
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
    return stat.S_ISLNK(info.st_mode) or bool(
        getattr(info, "st_file_attributes", 0) & _REPARSE_POINT
    )


def _root_path(root: Path | str) -> tuple[Path | None, str | None]:
    lexical = Path(root).absolute()
    try:
        for item in (*reversed(lexical.parents), lexical):
            info = item.lstat()
            if stat.S_ISLNK(info.st_mode) or bool(
                getattr(info, "st_file_attributes", 0) & _REPARSE_POINT
            ):
                return None, "root-is-symlink"
    except FileNotFoundError:
        return None, "root-missing"
    except OSError as exc:
        return None, f"root-unreadable: {exc}"
    if not stat.S_ISDIR(info.st_mode):
        return None, "root-not-directory"
    return lexical, None


def _safe_file(path: Path | str, label: str) -> tuple[Path | None, str | None]:
    lexical = Path(path).absolute()
    try:
        for item in (*reversed(lexical.parents), lexical):
            info = item.lstat()
            if stat.S_ISLNK(info.st_mode) or bool(
                getattr(info, "st_file_attributes", 0) & _REPARSE_POINT
            ):
                return None, f"{label}-symlink"
    except FileNotFoundError:
        return None, f"{label}-missing"
    except OSError as exc:
        return None, f"{label}-unreadable: {exc}"
    if not stat.S_ISREG(info.st_mode):
        return None, f"{label}-not-regular-file"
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


def scan_routes(
    root: Path | str | None = None,
    routes: Any = None,
    *,
    package: Path | str | None = None,
    sources: Path | str | None = None,
    inputs: Path | str | None = None,
    missing: Path | str | None = None,
    source: Path | str | None = None,
) -> dict[str, Any]:
    """Scan legacy routes, or dispatch to the explicit W4 scanner.

    The keyword form keeps the historical ``scan_routes(root, routes)`` callers
    intact while exposing the W4 contract through the same public entry point.
    """
    if any(value is not None for value in (package, sources, inputs, missing, source)):
        if package is None or sources is None or inputs is None:
            report = _base_input_report(
                {"package": str(package) if package else None,
                 "sources": str(sources) if sources else None,
                 "inputs": str(inputs) if inputs else None,
                 "source": str(source or _default_source_root())},
                "INPUT_INCOMPLETE", 2,
            )
            report["invalid"] = [{"reason": "package-sources-inputs-required"}]
            report["summary"]["invalid"] = 1
            return report
        return scan_author_slots(package, sources, inputs, missing, source)
    if root is None or routes is None:
        raise TypeError("legacy scan_routes requires root and routes")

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
        result["counts"] = {"present": 0, "missing": 0, "invalid": 1}
        return result
    try:
        document = _load_source(routes)
        rows, _ = _route_rows(document)
    except ValueError as exc:
        result["invalid"] = [{"reason": "route-document", "detail": str(exc)}]
        result["counts"] = {"present": 0, "missing": 0, "invalid": 1}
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
        result[name].sort(
            key=lambda item: (
                _route_key(item.get("route")), item.get("path", ""), item.get("reason", "")
            )
        )
    result["counts"] = {name: len(result[name]) for name in ("present", "missing", "invalid")}
    if not result["missing"] and not result["invalid"]:
        result["status"] = "PASS"
    return result


# ---------- W4 explicit input and identity helpers ----------


def _int_value(value: Any) -> int | None:
    if isinstance(value, bool):
        return None
    if isinstance(value, int):
        return value
    if isinstance(value, str) and value.strip():
        try:
            return int(value.strip(), 10)
        except ValueError:
            return None
    return None


def _six_key(value: Any) -> tuple[str, int, str, str, str, str] | None:
    if isinstance(value, (list, tuple)):
        if len(value) != 6:
            return None
        domain, actor, author, event_class, event_key, variant = value
    elif isinstance(value, dict):
        if "route" in value and not any(
            field in value for field in ("domain", "actorNO", "actor", "author", "eventClass", "eventKey")
        ):
            return _six_key(value["route"])
        domain = value.get("domain")
        actor = value.get("actorNO", value.get("actor", value.get("actor_no")))
        author = value.get("author")
        event_class = value.get("eventClass", value.get("event_class"))
        event_key = value.get("eventKey", value.get("event_key"))
        variant = value.get("variant", "")
        key = value.get("key")
        if key is not None and (domain is None or actor is None or author is None or event_class is None or event_key is None):
            return _six_key(key)
    else:
        return None
    actor_no = _int_value(actor)
    if (
        not isinstance(domain, str)
        or not domain
        or actor_no is None
        or not 0 < actor_no < 0xFFFFFFFF
        or not isinstance(author, str)
        or not isinstance(event_class, str)
        or not event_class
        or not isinstance(event_key, str)
        or not event_key
        or not isinstance(variant, str)
        or any("\x00" in part for part in (domain, author, event_class, event_key, variant))
    ):
        return None
    return domain, actor_no, author, event_class, event_key, variant


def _route_dict(key: tuple[str, int, str, str, str, str] | None) -> dict[str, Any] | None:
    if key is None:
        return None
    return {
        "domain": key[0],
        "actorNO": key[1],
        "author": key[2],
        "eventClass": key[3],
        "eventKey": key[4],
        "variant": key[5],
    }


def _slot_scalar(value: Any) -> str | int | None:
    if isinstance(value, bool):
        return None
    if isinstance(value, (str, int)) and value != "":
        return value
    return None


def _line_range(record: dict[str, Any], source: dict[str, Any] | None = None) -> list[int] | None:
    source = source or record
    value = source.get("source_lines", source.get("lines"))
    if value is None:
        first = _int_value(source.get("first_line", source.get("source_line")))
        last = _int_value(source.get("last_line", first))
        if first is None:
            return None
        return [first, last if last is not None else first]
    if isinstance(value, str) and "-" in value:
        left, right = value.split("-", 1)
        value = (left, right)
    if isinstance(value, (list, tuple)) and len(value) == 2:
        first, last = (_int_value(value[0]), _int_value(value[1]))
        if first is not None and last is not None and first > 0 and first <= last:
            return [first, last]
    return None


def _byte_range(record: dict[str, Any], source: dict[str, Any] | None = None) -> list[int] | None:
    source = source or record
    value = source.get("source_bytes", source.get("bytes"))
    if value is None:
        first = _int_value(source.get("source_byte_start"))
        last = _int_value(source.get("source_byte_end"))
        if first is None or last is None:
            return None
        value = (first, last)
    if isinstance(value, (list, tuple)) and len(value) == 2:
        first, last = (_int_value(value[0]), _int_value(value[1]))
        if first is not None and last is not None and 0 <= first < last:
            return [first, last]
    return None


def _records(value: Any, label: str) -> tuple[list[dict[str, Any]], list[str]]:
    if value is None:
        return [], [f"{label}-missing"]
    if isinstance(value, list):
        rows = value
    elif isinstance(value, dict):
        if any(field in value for field in ("route", "domain", "actorNO", "actor", "author", "slot")):
            rows = [value]
        else:
            rows = []
            for key, item in value.items():
                if not isinstance(item, dict):
                    return [], [f"{label}-entry-not-object"]
                row = dict(item)
                row.setdefault("slot", key)
                rows.append(row)
    else:
        return [], [f"{label}-not-array"]
    errors: list[str] = []
    result: list[dict[str, Any]] = []
    for row in rows:
        if not isinstance(row, dict):
            errors.append(f"{label}-entry-not-object")
        else:
            result.append(dict(row))
    return result, errors


def _manifest_rows(document: Any) -> tuple[list[dict[str, Any]], list[dict[str, Any]], list[str]]:
    if isinstance(document, list):
        document = {"slots": document}
    if not isinstance(document, dict):
        return [], [], ["inputs-document-not-object"]

    errors: list[str] = []
    declarations_raw = document.get("declarations", document.get("author_declarations"))
    menu_raw = document.get("menu", document.get("menu_entries", document.get("selector")))
    slots_raw = document.get("slots", document.get("author_slots"))
    if declarations_raw is None and slots_raw is not None:
        declarations_raw = slots_raw
    declarations, declaration_errors = _records(declarations_raw, "declarations")
    errors.extend(declaration_errors)

    if menu_raw is None and slots_raw is not None:
        slot_rows, slot_errors = _records(slots_raw, "slots")
        errors.extend(slot_errors)
        menu_rows = []
        for row in slot_rows:
            entry = row.get("menu_entry", row.get("menu"))
            if entry is None:
                errors.append("menu-entry-missing")
                continue
            if isinstance(entry, dict):
                menu = dict(entry)
                for field in ("domain", "actorNO", "author", "slot", "route"):
                    if field not in menu and field in row:
                        menu[field] = row[field]
            else:
                menu = {
                    key: row[key]
                    for key in ("domain", "actorNO", "author", "slot", "route")
                    if key in row
                }
                menu["menu_entry"] = entry
            menu_rows.append(menu)
    else:
        menu_rows, menu_errors = _records(menu_raw, "menu")
        errors.extend(menu_errors)

    if not declarations:
        errors.append("declarations-empty")
    if not menu_rows:
        errors.append("menu-empty")
    declared = document.get("denominator")
    if declared is not None:
        if not isinstance(declared, dict) or any(
            _int_value(declared.get(key)) != value for key, value in DENOMINATOR.items()
        ):
            errors.append("denominator-contract-mismatch")
    return declarations, menu_rows, sorted(set(errors))


def _normalise_side(row: dict[str, Any], side: str, source_derived: bool) -> tuple[dict[str, Any] | None, list[str]]:
    errors: list[str] = []
    key = _six_key(row.get("route", row))
    route_keys: list[tuple[str, int, str, str, str, str]] = []
    if key is not None:
        route_keys.append(key)
    raw_routes = row.get("routes")
    if raw_routes is not None:
        if not isinstance(raw_routes, list):
            errors.append(f"{side}-routes-not-array")
        else:
            for raw_route in raw_routes:
                route_key = _six_key(raw_route)
                if route_key is None:
                    errors.append(f"{side}-route-invalid")
                elif route_key not in route_keys:
                    route_keys.append(route_key)
    actor = key[1] if key else _int_value(row.get("actorNO", row.get("actor")))
    author = key[2] if key else row.get("author")
    if actor is None and route_keys:
        actor = route_keys[0][1]
    if not author and route_keys:
        author = route_keys[0][2]
    slot = _slot_scalar(row.get("slot", row.get("slot_id", row.get("runtime_slot"))))
    if actor is None or not 0 < actor < 0xFFFFFFFF:
        errors.append(f"{side}-actor-invalid")
    if not isinstance(author, str) or not (author or (source_derived and row.get("unsigned_default"))):
        errors.append(f"{side}-author-invalid")
    if slot is None:
        errors.append(f"{side}-slot-invalid")
    source_path = row.get("source_path", row.get("path"))
    normalized_path = None
    if source_path is not None:
        normalized_path, path_error = _normal_path(source_path)
        if path_error:
            errors.append(f"{side}-{path_error}")
    elif side == "declaration":
        errors.append("declaration-source-path-missing")
    menu_entry = row.get("menu_entry", row.get("entry", row.get("menu")))
    if side == "menu" and menu_entry is None:
        errors.append("menu-entry-missing")
    source_lines = _line_range(row)
    source_bytes = _byte_range(row)
    if side == "declaration" and not route_keys:
        errors.append("declaration-route-invalid")
    slot_key = (actor, author, slot) if actor is not None and isinstance(author, str) and slot is not None else None
    result = {
        "slot_key": slot_key,
        "route_key": route_keys[0] if route_keys else None,
        "route_keys": route_keys,
        "domain": route_keys[0][0] if route_keys else row.get("domain"),
        "actorNO": actor,
        "author": author,
        "slot": slot,
        "menu_entry": menu_entry,
        "source_path": normalized_path,
        "source_lines": source_lines,
        "source_bytes": source_bytes,
        "source_status": row.get("source_status", row.get("status")),
        "raw": row,
    }
    return result, sorted(set(errors))


def _target_value(value: Any) -> dict[str, int] | None:
    if isinstance(value, dict):
        block = _int_value(value.get("block", value.get("page")))
        node = _int_value(value.get("node", value.get("record", value.get("entry"))))
    elif isinstance(value, (list, tuple)) and len(value) == 2:
        block, node = (_int_value(value[0]), _int_value(value[1]))
    else:
        return None
    if block is None or node is None or block <= 0 or node <= 0:
        return None
    return {"block": block, "node": node}


def _normalise_package_rows(document: Any) -> tuple[dict[tuple[str, int, str, str, str, str], dict[str, Any]], list[str]]:
    if isinstance(document, dict) and "package" in document and isinstance(document["package"], dict):
        document = document["package"]
    rows, _ = _route_rows(document)
    result: dict[tuple[str, int, str, str, str, str], dict[str, Any]] = {}
    errors: list[str] = []
    for row in rows:
        if not isinstance(row, dict):
            errors.append("package-route-entry-not-object")
            continue
        route_value = row.get("package_route", row.get("route", row.get("key", row)))
        key = _six_key(route_value)
        if key is None:
            errors.append("package-route-invalid")
            continue
        target_value = row.get("package_target", row.get("target"))
        if target_value is None and ("block" in row or "node" in row):
            target_value = row
        target = _target_value(target_value) if target_value is not None else None
        if key in result:
            errors.append("duplicate-package-route")
            continue
        result[key] = {"route": _route_dict(key), "target": target}
    return result, sorted(set(errors))


def _binary_package_routes(data: bytes) -> tuple[dict[tuple[str, int, str, str, str, str], dict[str, Any]], list[str], dict[str, Any]]:
    try:
        from .binary_verify import PackageView

        view = PackageView.__new__(PackageView)
        view._open(BytesIO(data))
        result = {key: {"route": _route_dict(key), "target": {"block": block, "node": node}}
                  for key, (block, node) in view.routes()}
        identity = dict(view.header_identity)
        identity["packageSha256"] = hashlib.sha256(data).hexdigest()
        return result, [], identity
    except Exception as exc:  # binary_verify already gives a precise structural error
        raise _InputError(f"package-invalid: {exc}") from exc


def _load_package(path: Path) -> tuple[dict[tuple[str, int, str, str, str, str], dict[str, Any]], list[str], dict[str, Any]]:
    try:
        data = path.read_bytes()
    except OSError as exc:
        raise _InputError(f"package-unreadable: {exc}") from exc
    identity = {
        "path": path.as_posix(),
        "fileBytes": len(data),
        "packageSha256": hashlib.sha256(data).hexdigest(),
    }
    try:
        probe = data.lstrip()
        if probe.startswith((b"{", b"[")):
            document = json.loads(
                data.decode("utf-8-sig"),
                object_pairs_hook=_unique_object,
                parse_constant=lambda value: (_ for _ in ()).throw(
                    ValueError(f"invalid JSON constant: {value}")
                ),
            )
            routes, errors = _normalise_package_rows(document)
            return routes, errors, identity
    except (UnicodeError, TypeError, ValueError, json.JSONDecodeError) as exc:
        raise _InputError(f"package-invalid: {exc}") from exc
    return _binary_package_routes(data)


def _read_csv(path: Path, required: tuple[str, ...], label: str) -> list[dict[str, str]]:
    try:
        with path.open("r", encoding="utf-8-sig", newline="") as stream:
            reader = csv.DictReader(stream)
            if not reader.fieldnames or any(field not in reader.fieldnames for field in required):
                raise _InputError(f"{label}-header-incomplete")
            return [dict(row) for row in reader]
    except _InputError:
        raise
    except (OSError, UnicodeError, csv.Error) as exc:
        raise _InputError(f"{label}-unreadable: {exc}") from exc


def _source_record(row: dict[str, str], missing: bool = False) -> tuple[dict[str, Any] | None, str | None]:
    path, path_error = _normal_path(row.get("source_path", ""))
    function_id = row.get("function_id", "")
    if not function_id or path_error:
        return None, "source-record-invalid"
    first = _int_value(row.get("first_line"))
    last = _int_value(row.get("last_line"))
    start = _int_value(row.get("source_byte_start"))
    end = _int_value(row.get("source_byte_end"))
    if first is None or last is None or first <= 0 or first > last:
        return None, "source-lines-invalid"
    if start is not None and end is not None and (start < 0 or start >= end):
        return None, "source-bytes-invalid"
    actor = _int_value(row.get("actor"))
    status = (row.get("status") or ("MISSING" if missing else "")).strip()
    if status and status not in _SOURCE_STATUSES:
        return None, "source-status-invalid"
    return {
        "function_id": function_id,
        "source_path": path,
        "source_sha256": (row.get("source_sha256") or "").strip(),
        "source_lines": [first, last],
        "source_bytes": [start, end] if start is not None and end is not None else None,
        "source_status": status or None,
        "actor": actor,
        "author": row.get("author") or "",
        "entry": row.get("entry") or "",
        "coverage_kind": row.get("coverage_kind") or "",
        "missing_ledger": missing,
    }, None


def _load_ledger(sources_path: Path, missing_path: Path | None) -> tuple[list[dict[str, Any]], set[str], list[str]]:
    errors: list[str] = []
    try:
        source_rows = _read_csv(
            sources_path,
            ("function_id", "source_path", "source_sha256", "first_line", "last_line"),
            "sources",
        )
    except _InputError as exc:
        return [], set(), [str(exc)]
    rows: list[dict[str, Any]] = []
    ids: set[str] = set()
    for raw in source_rows:
        record, error = _source_record(raw)
        if error:
            errors.append(error)
            continue
        if record["function_id"] in ids:
            errors.append("duplicate-source-function")
        ids.add(record["function_id"])
        rows.append(record)

    if missing_path is None:
        errors.append("missing-ledger-path-missing")
        return rows, set(), sorted(set(errors))
    try:
        missing_rows = _read_csv(
            missing_path,
            ("function_id", "source_path", "source_sha256", "first_line", "last_line"),
            "missing",
        )
    except _InputError as exc:
        return rows, set(), sorted(set(errors + [str(exc)]))
    missing_ids: set[str] = set()
    by_id = {row["function_id"]: row for row in rows}
    for raw in missing_rows:
        record, error = _source_record(raw, missing=True)
        if error:
            errors.append(error)
            continue
        function_id = record["function_id"]
        if function_id in missing_ids:
            errors.append("duplicate-missing-function")
        missing_ids.add(function_id)
        source = by_id.get(function_id)
        if source is None or source["source_path"] != record["source_path"]:
            errors.append("missing-ledger-unmatched-source")
    if not missing_ids <= ids:
        errors.append("missing-ledger-unmatched-source")
    return rows, missing_ids, sorted(set(errors))


def _validate_ledger_root(root: Path, rows: list[dict[str, Any]]) -> tuple[dict[str, bytes], list[str]]:
    cache: dict[str, bytes] = {}
    verified = {}
    errors: list[str] = []
    for row in rows:
        relative = row["source_path"]
        target, path_error = _under_root_without_links(root, relative)
        if path_error:
            errors.append(f"source-{path_error}")
            continue
        try:
            info = target.lstat()
            if not stat.S_ISREG(info.st_mode):
                errors.append("source-path-not-regular-file")
                continue
            if relative not in cache:
                data = cache[relative] = target.read_bytes()
                verified[relative] = hashlib.sha256(data).hexdigest(), len(data.decode("utf-8-sig", errors="replace").splitlines())
            data = cache[relative]
        except OSError as exc:
            errors.append(f"source-unreadable: {exc}")
            continue
        digest = row["source_sha256"]
        if len(digest) == 64 and all(char in "0123456789abcdefABCDEF" for char in digest):
            if verified[relative][0] != digest.casefold():
                errors.append("source-digest-mismatch")
        first, last = row["source_lines"]
        if last > verified[relative][1]:
            errors.append("source-line-range-outside-file")
        if row["source_bytes"] is not None and row["source_bytes"][1] > len(data):
            errors.append("source-byte-range-outside-file")
    return cache, sorted(set(errors))


class CompiledSources:
    """Observe verified frames. Archived text and unused kind-7 rows cannot supply a body."""

    def __init__(self, books, rows, events):
        self.declarations = {}
        self.lines = defaultdict(list)
        for book in books:
            for f in book.functions:
                path, line = f["path"], f["line"]
                self.declarations[path, line] = f
                self.lines[path].append(line)
        for lines in self.lines.values():
            lines.sort()
        self.frames = defaultdict(set)
        self.outputs = defaultdict(set)
        self.calls = defaultdict(set)
        self.call_sites = defaultdict(set)
        self.returns = set()
        self.literals = defaultdict(list)
        self.origins = set()
        self.wanted = {(r["source_path"], *r["source_lines"]) for r in rows}
        self.wanted.update((r["路径相对4.981"], int(r["首行"]), int(r["末行"])) for r in events)
        self.routes = {}

    def literal(self, node, ref):
        self.literals[ref[0]].append((ref[1], node))

    def collect(self, graph, covered):
        from bisect import bisect_right
        from functools import lru_cache
        from struct import unpack_from
        from .binary_verify import SOURCE, records

        view = graph.view
        self.routes = dict(view.routes())
        for child, parents in graph.parents.items():
            for parent in parents:
                self.calls[parent].add(child)
        # Read each text page once. Controls, colours and whitespace aren't dialogue.
        voiced = set()
        for block, uses in self.literals.items():
            literals = list(records(view.block(block)))
            voiced.update(node for index, node in uses if literals[index-1].decode("utf-8").strip())
        self.literals.clear()

        @lru_cache(maxsize=8)
        def sources(block):
            return [SOURCE.unpack(data) for data in records(view.block(block))]

        for block, desc in view.blocks.items():
            if desc[1] == 7:
                for symbol, _, first, last, occurrence, start, stop in sources(block):
                    loc = (graph.symbol(symbol, 7), first, last)
                    if occurrence == 1 and loc in self.wanted:
                        self.origins.add((*loc, start, stop))
            if desc[1] != 1:
                continue
            for index, node in enumerate(records(view.block(block)), 1):
                key = block, index
                frame = covered[key]
                if node[0] == 6:
                    self.returns.add(frame)
                # Only the primary origin owns this node. Adapter nodes also
                # carry the child's declaration as secondary provenance.
                page, row = unpack_from("<II", node, 4)
                symbol, _, first, last, *_ = sources(page)[row-1]
                path = graph.symbol(symbol, 7)
                lines = self.lines.get(path)
                if not lines or first < lines[0]:
                    continue
                loc = path, lines[bisect_right(lines, first)-1]
                if last > self.declarations[loc]["end"]:
                    continue
                self.frames[loc].add(frame)
                if key in voiced:
                    self.outputs[loc].add(frame)
                if node[0] == 7:
                    child = unpack_from("<II", graph.nodes[key][1])
                    self.call_sites[child].add((frame, path, first))

    def walk(self, entries, *, links=None, allowed=None):
        links = self.calls if links is None else links
        seen = set(entries)
        todo = list(seen)
        while todo:
            for target in links[todo.pop()] - seen:
                if allowed is not None and target not in allowed:
                    continue
                seen.add(target)
                todo.append(target)
        return seen

    def target(self, key, loc):
        # A parameter adapter must call the actual event. An unrelated descendant
        # somewhere in a dispatch tree cannot stand in for a route target.
        ref = self.routes.get(key)
        if not ref:
            return set()
        if ref in self.frames[loc]:
            return {ref}
        return {child for child in self.calls[ref] & self.frames[loc]
                if any(parent == ref for parent, _, _ in self.call_sites[child])}

    def prove(self, root, rows, events, hashes, books):
        """Match W1/W4 to the verified binary, independently of historical target names."""
        from .batch import frozen_arms
        from .kojo_dispatch import _COM, _REF
        from .kojo_state import _COMMON
        from .kojo_relink import Original, SENDER, SENDER_SHA
        from .w4_d_pack import _SEND

        parents = defaultdict(set)
        for caller, targets in self.calls.items():
            for child in targets:
                parents[child].add(caller)
        owners = defaultdict(set)
        for loc, frames in self.frames.items():
            f = self.declarations[loc]
            for frame in frames:
                owners[frame].add((f["actor"], f["author"], loc[0]))
        # An unattached cycle cannot certify its own callers. The decoder has
        # checked every typed edge and continuation before this traversal.
        live = self.walk(ref for k, ref in self.routes.items() if k[3] != "compat")
        public = self.walk(ref for k, ref in self.routes.items()
                           if k[0] == "system" and k[3] in ("scene", "dispatch"))
        self.public = {}
        for path in (_COM, _COMMON, SENDER):
            name = Path(path).stem
            refs = {ref for loc, frames in self.frames.items() if loc[0] == path
                    for ref in frames & self.returns & public if self.calls[ref] or parents[ref] & public}
            self.public[name] = {"path": path, "verified": bool(refs) and path in hashes
                                 and (path not in _REF or hashes[path] == _REF[path]), "targets": sorted(refs)}
        senders = {ref for loc, frames in self.frames.items() if loc[0] == SENDER and
                   self.declarations[loc]["name"].upper() == "KOJO_MESSAGE_SEND" and hashes.get(SENDER) == SENDER_SHA
                   for ref in frames & public}

        self.private = set()
        self.frozen = set()
        self.event_keys = {}
        self.pending = []
        self.events = []
        frozen = frozen_arms(hashes, events) or {}
        originals = {}
        for row in events:
            path, line, last = row["路径相对4.981"], int(row["首行"]), int(row["末行"])
            loc = path, line
            if path not in originals:
                originals[path] = Original((root / path).read_bytes())
            raw = originals[path]
            actor, author, name = int(row["角色"]), row["作者"], row["入口"]
            key = "kojo", actor, author, "event", name, ""
            self.event_keys[loc] = key
            record = dict(row=row["跳过CSV行"], tier=row["分层"], path=path, line=line, last=last, key=key)
            function = self.declarations.get(loc)
            if (not function or (function["actor"], function["author"]) != (actor, author)
                    or raw.sha != hashes.get(path) or raw.heads.get(line) != name.casefold()
                    or not 1 <= line <= last < len(raw.offsets)
                    or (path, line, last, raw.offsets[line-1], raw.offsets[last]) not in self.origins):
                self.pending.append(dict(record, reason="original interval or owner"))
                continue
            if row["分层"] == "Tier 2":
                if frozen.get(loc) != (name, actor, author) or self.frames[loc] or key in self.routes:
                    self.pending.append(dict(record, reason="unproved frozen source"))
                    continue
                self.frozen.add(loc)
                self.events.append(dict(record, disposition="FROZEN_SOURCE"))
                continue
            # A private child is only admitted through its actual parent or
            # original public sender. A recursive self-call cannot be a sender.
            frames = self.frames[loc] & live
            site = next((n for n, ids in _SEND.items() if int(record["row"]) in ids), None)
            if site:
                callers = {p for frame in frames for p, src, n in self.call_sites[frame]
                           if p in senders and (src, n) == (SENDER, site)}
            else:
                callers = {p for frame in frames for p in parents[frame] & live - self.frames[loc]
                           if any((a, b) == (actor, author) for a, b, _ in owners[p])}
            if not frames or not frames <= self.returns or (function["direct"] and not self.outputs[loc] & frames):
                self.pending.append(dict(record, reason="missing live body or return"))
            elif record["row"] == "121" and not any(
                    p in self.frames[path, 17] and (src, n) == (path, 21)
                    for frame in frames for p, src, n in self.call_sites[frame]):
                self.pending.append(dict(record, reason="missing COM300 parent call"))
            elif not site and self.target(key, loc):
                self.events.append(dict(record, disposition="ROUTED", target=self.routes[key]))
            elif key not in self.routes and callers:
                self.private.add(loc)
                self.events.append(dict(record, disposition="CALLED", callers=sorted(callers)))
            else:
                self.pending.append(dict(record, reason="unresolved route or sender"))

        self.missing = []
        self.recovered = set()
        for row in rows:
            path, (first, last) = row["source_path"], row["source_lines"]
            loc = path, first
            f = self.declarations.get(loc)
            if (not row["source_bytes"] or (path, first, last, *row["source_bytes"]) not in self.origins
                    or hashes.get(path) != row["source_sha256"] or not f
                    or f["name"].casefold() != row["entry"].casefold()
                    or (f["actor"], f["author"]) != (row["actor"], row["author"])
                    or not (self.frames[loc] or loc in self.frozen)):
                self.missing.append(row["function_id"])
            else:
                self.recovered.add(row["function_id"])

        self.slots = {}
        for book in books:
            if not book.active or book.actor is None or len(book.selectors) != 1:
                continue
            selector = book.selectors[0]
            resolver = next(f for f in book.functions if f["name"].upper() == selector)
            entry = resolver["path"], resolver["line"]
            routes, reachable, wrong = [], set(), []
            local = {ref for f in book.functions for ref in self.frames[f["path"], f["line"]]}
            direct = {ref for f in book.functions if f["direct"] for ref in self.outputs[f["path"], f["line"]]}
            # Propagate only through the same book. A different event cannot
            # replace a lost body unless an actual call connects the two.
            audible = self.walk(direct, links=parents, allowed=local)
            own = []
            for f in book.functions:
                if f["kind"] != "event":
                    continue
                loc = f["path"], f["line"]
                if loc in self.private or loc in self.frozen:
                    continue
                key = self.event_keys.get(loc, ("kojo", book.actor, book.author, "event", f["key"], ""))
                routes.append(key)
                targets = self.target(key, loc)
                if (not targets or f["conflict"] or f["direct"] and not targets & self.outputs[loc]
                        or f["implemented"] and not targets & audible):
                    wrong.append(key)
                else:
                    reachable.update(targets)
                    if targets & audible:
                        own.append(loc)
            self.slots[book.actor, book.author, selector] = dict(
                routes=routes, wrong=wrong, bodies=own, selector=bool(self.frames[entry]),
                returns=bool(reachable) and reachable <= self.returns and
                        all(self.routes.get(key) in self.returns for key in routes),
                cutout=bool(self.frames[entry]) and self.frames[entry] <= self.returns)


def _compiled_evidence(path, root, inputs, books, rows, native):
    from . import trace_sources as w1
    from .batch import game_inputs
    from .binary_verify import verify_package

    if native is None:
        events = w1.effective_events(w1.validate_tables(inputs))
        hashes = {p.relative_to(root).as_posix(): w1.sha256(p.read_bytes()) for p in game_inputs(root)}
        tables = tuple((p, bytes.fromhex(h)) for p, h in hashes.items() if p.startswith("CSV/"))
    else:
        events, hashes, tables = native
    compiled = CompiledSources(books, rows, events)
    actual = {}
    identity = verify_package(path.read_bytes(), native=True, tables=tables, source_digests=actual, observe=compiled)
    if not actual or any(hashes.get(key) != value for key, value in actual.items()):
        raise ValueError("PACK_DIGEST: unexpected binary source")
    compiled.prove(root, rows, events, hashes, books)
    return compiled, identity


def _derive_root_inputs(source_root: Path, parameter_roots: dict) -> tuple[dict[str, Any], list[str]]:
    """Use the read-only selector index from PA_SOURCE when INPUT_ROOT has no manifest."""
    for item in source_root.rglob("*"):
        try:
            info = item.lstat()
        except OSError as exc:
            return {}, [f"source-tree-unreadable: {exc}"]
        if stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & _REPARSE_POINT):
            return {}, ["source-tree-symlink"]
    try:
        from .kojo_delta import read_tree, unsigned_default

        books, _ = read_tree(source_root)
    except Exception as exc:
        return {}, [f"source-selector-unavailable: {exc}"]
    active = sorted(
        (book for book in books if book.actor is not None and book.active),
        key=lambda book: (book.actor, book.author, book.directory),
    )
    if not active:
        return {}, ["inputs-selector-empty"]
    menus: list[dict[str, Any]] = []
    declarations: list[dict[str, Any]] = []
    errors: list[str] = []
    for book in active:
        if len(book.selectors) != 1:
            errors.append("inputs-selector-ambiguous")
            continue
        selector = book.selectors[0]
        resolver = next((item for item in book.functions if item.get("name", "").casefold() == selector.casefold()), None)
        if resolver is None:
            errors.append("inputs-selector-body-missing")
            continue
        routes = []
        for event in sorted(book.events):
            routes.append({
                "domain": "kojo", "actorNO": book.actor, "author": book.author,
                "eventClass": "event", "eventKey": event, "variant": "",
            })
        row = {
            "domain": "kojo", "actorNO": book.actor, "author": book.author,
            "slot": selector, "menu_entry": selector,
            "source_path": resolver.get("path"),
            "source_lines": [resolver.get("line"), resolver.get("end", resolver.get("line"))],
            "routes": routes,
        }
        # The verified slot-0 presence probe returns 1 without writing RESULTS.
        # The menu label is presentation only: never manufacture an author.
        if unsigned_default(book):
            row["unsigned_default"] = True
        if parameter_roots:
            for f in book.functions:
                if f["kind"] != "event" or f["key"] not in book.events:
                    continue
                origin = (book.actor, book.author, f["path"], f["line"], f["name"].upper())
                if origin in parameter_roots:
                    parameter_roots[origin]["route"] = ("kojo", book.actor, book.author, "event", f["key"], "")
        menus.append({key: value for key, value in row.items() if key != "routes"})
        declarations.append(row)
    return {"menu": menus, "declarations": declarations, "derived_from_selector": True, "_books": books}, errors


def _load_inputs(path: Path, source_root: Path | None, parameter_roots: dict, *, original=False
                 ) -> tuple[dict[str, Any], Path | None, list[str]]:
    errors: list[str] = []
    if path.is_file():
        manifest_path, path_error = _safe_file(path, "inputs")
        if path_error:
            return {}, None, [path_error]
        try:
            document = _decode_json(manifest_path)
        except ValueError as exc:
            return {}, None, [f"inputs-invalid: {exc}"]
        base = manifest_path.parent
    else:
        base, path_error = _root_path(path)
        if path_error:
            return {}, None, [f"inputs-{path_error}"]
        manifest_path = None
        # A standalone JSON audit must never override the original selector
        # when compiling or checking a frozen W1 ledger.
        for name in (() if original else _INPUT_MANIFEST_NAMES):
            candidate = base / name
            if candidate.exists():
                manifest_path, candidate_error = _safe_file(candidate, "inputs-manifest")
                if candidate_error:
                    return {}, None, [candidate_error]
                break
        if manifest_path is None:
            if source_root is None:
                return {}, base, ["source-root-missing-for-selector"]
            document, derive_errors = _derive_root_inputs(source_root, parameter_roots)
            return document, base, derive_errors
        try:
            document = _decode_json(manifest_path)
        except ValueError as exc:
            return {}, base, [f"inputs-invalid: {exc}"]
    if isinstance(document, list):
        document = {"slots": document}
    if not isinstance(document, dict):
        return {}, base, ["inputs-document-not-object"]
    # Only read_tree can attest an unsigned selector; a JSON manifest cannot.
    document.pop("derived_from_selector", None)
    selected = document.get("selected_root", document.get("root"))
    if selected is not None:
        if not isinstance(selected, str) or not selected:
            errors.append("inputs-root-invalid")
        else:
            selected_path = Path(selected)
            if not selected_path.is_absolute():
                selected_path = base / selected_path
            selected_root, selected_error = _root_path(selected_path)
            if selected_error:
                errors.append(f"inputs-{selected_error}")
            else:
                base = selected_root
    return document, base, errors


def _evidence_verified(value: Any) -> bool:
    if isinstance(value, bool):
        return value
    if isinstance(value, str):
        return bool(value.strip())
    if isinstance(value, dict):
        if value.get("verified") is True or value.get("proved") is True:
            return True
        status = value.get("status")
        if isinstance(status, str) and status.upper() in {"PASS", "PRESENT", "VERIFIED", "PROVED"}:
            return True
        evidence = value.get("evidence")
        return isinstance(evidence, (str, list, dict)) and bool(evidence)
    return False


def _dependencies_verified(value: Any) -> bool:
    if isinstance(value, dict):
        if _evidence_verified(value):
            return True
        required = ("EVENT_MESSAGE_COM", "COMMON_KOJO", "KOJO_MESSAGE")
        if all(name in value for name in required):
            return all(_evidence_verified(value[name]) for name in required)
        return False
    if isinstance(value, list) and value and all(isinstance(item, dict) for item in value):
        return all(_evidence_verified(item) for item in value)
    return False


def _same_range(left: list[int] | None, right: list[int] | None) -> bool:
    return left is not None and right is not None and left == right


def _body_info(
    declaration: dict[str, Any] | None,
    route_key: tuple[str, int, str, str, str, str] | None,
    package_targets: list[dict[str, int]],
    source: dict[str, Any] | None,
    root: Path,
) -> tuple[str, Any, Any, str | None]:
    if declaration is None:
        return "MISSING_BODY", None, None, "AUTHOR_BODY_MISSING"
    raw = declaration["raw"]
    body = raw.get("body")
    if isinstance(body, str):
        body = {"text": body}
    elif not isinstance(body, dict):
        body = {}
    state = raw.get("body_state", body.get("state"))
    state_text = state.casefold() if isinstance(state, str) else ""
    silent = state_text in {"silent", "native_silent", "native-silent", "native_silent_body"}
    silent_evidence = raw.get("silent_evidence", body.get("silent_evidence", body.get("evidence")))
    if silent:
        if isinstance(silent_evidence, dict):
            command = silent_evidence.get("commands", silent_evidence.get("command_table"))
            guards = silent_evidence.get("guards", silent_evidence.get("guard"))
            senders = silent_evidence.get("senders", silent_evidence.get("sender"))
            if command and guards and senders:
                return "NATIVE_SILENT", None, silent_evidence, None
        return "SILENT_UNPROVEN", None, silent_evidence, "SILENT_UNPROVEN"

    text = body.get("text", body.get("content", raw.get("body_text")))
    empty = state_text in {"empty", "empty_body", "empty-body"} or text == ""
    if isinstance(text, str) and not text.strip():
        empty = True
    if empty:
        return "EMPTY_BODY", body.get("author", raw.get("body_author")), body.get("source", raw.get("body_source")), "AUTHOR_BODY_MISSING"
    if state_text in {"missing", "none", "absent"} or not body and state is None:
        return "MISSING_BODY", None, None, "AUTHOR_BODY_MISSING"

    body_author = body.get("author", raw.get("body_author"))
    body_source = body.get("source", raw.get("body_source"))
    if isinstance(body_source, str):
        body_source = {"path": body_source}
    if not isinstance(body_source, dict):
        body_source = {}
    body_path, body_path_error = _normal_path(body_source.get("path", body_source.get("source_path")))
    expected_path = source.get("source_path") if source else declaration.get("source_path")
    if body_path_error or body_path is None or expected_path != body_path:
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
    body_lines = _line_range(body_source)
    expected_lines = source.get("source_lines") if source else declaration.get("source_lines")
    if expected_lines is not None and not _same_range(body_lines, expected_lines):
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
    target = _target_value(body.get("target", raw.get("body_target")))
    if package_targets and (target is None or any(target != item for item in package_targets)):
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
    if not isinstance(body_author, str) or not route_key or body_author != route_key[2]:
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"

    body_route = _six_key(body.get("route", raw.get("body_route", body)))
    if body_route is not None and body_route != route_key:
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
    body_slot = body.get("slot", raw.get("body_slot"))
    if body_slot is not None and body_slot != declaration.get("slot"):
        return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
    if body_path:
        target_path, path_error = _under_root_without_links(root, body_path)
        if path_error or target_path is None:
            return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
        try:
            if not stat.S_ISREG(target_path.lstat().st_mode):
                return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"
        except OSError:
            return "IDENTITY_CONFLICT", body_author, body_source, "AUTHOR_BODY_MISSING"

    if state_text in {"headless", "headless_body", "headless-body"}:
        return "HEADLESS_BODY", body_author, body_source, None
    if state_text in {"present", "executable", "nonempty", "ok"} or text is not None or body.get("nonempty") is True or body.get("executable") is True:
        return "PRESENT_BODY", body_author, body_source, None
    return "MISSING_BODY", body_author, body_source, "AUTHOR_BODY_MISSING"


def _base_input_report(input_info: dict[str, Any], status: str, exit_code: int) -> dict[str, Any]:
    return {
        "format": W4_FORMAT,
        "status": status,
        "exit_code": exit_code,
        "input": input_info,
        "denominator": {**DENOMINATOR, "actual": {}, "match": False},
        "summary": {
            "slots": 0,
            "present": 0,
            "missing": 0,
            "invalid": 0,
            "author_body_missing": 0,
            "gap_counts": {},
        },
        "present": [],
        "missing": [],
        "invalid": [],
        "author-body-missing": [],
        "slots": [],
        "gaps": [],
    }


def _sort_key(slot: dict[str, Any]) -> tuple[Any, ...]:
    return (
        slot.get("actorNO", 0) if isinstance(slot.get("actorNO"), int) else 0,
        str(slot.get("author", "")),
        str(slot.get("eventClass", "")),
        str(slot.get("eventKey", "")),
        str(slot.get("variant", "")),
        str(slot.get("source_path", "")),
        (slot.get("source_lines") or [0])[0],
    )


def _first_gap(slot: dict[str, Any], reasons: list[str]) -> dict[str, Any] | None:
    if not reasons:
        return None
    reason = next((item for item in _GAP_ORDER if item in reasons), reasons[0])
    return {
        "reason": reason,
        "domain": slot.get("domain"),
        "actorNO": slot.get("actorNO"),
        "author": slot.get("author"),
        "slot": slot.get("slot"),
        "menu_entry": slot.get("menu_entry"),
        "source_path": slot.get("source_path"),
        "source_lines": slot.get("source_lines"),
        "source_status": slot.get("source_status"),
        "source_provenance": slot.get("source_provenance"),
        "missing_ledger_provenance": slot.get("missing_ledger_provenance"),
        "eventClass": slot.get("eventClass"),
        "eventKey": slot.get("eventKey"),
        "variant": slot.get("variant"),
        "package_target": slot.get("package_target"),
    }


def scan_author_slots(
    package: Path | str,
    sources: Path | str,
    inputs: Path | str,
    missing: Path | str | None = None,
    source: Path | str | None = None,
    *, native=None,
) -> dict[str, Any]:
    """Scan explicit menu/declaration slots against a package and W1 ledger.

    ``inputs`` is either a JSON manifest or a directory containing one of the
    fixed manifest names.  The manifest must provide both ``menu`` and
    ``declarations`` (or explicit combined ``slots`` records with
    ``menu_entry``).  This prevents a route index from being used to invent the
    author denominator.
    """
    source_path = Path(source) if source is not None else _default_source_root()
    input_info = {
        "package": str(Path(package).absolute()),
        "sources": str(Path(sources).absolute()),
        "inputs": str(Path(inputs).absolute()),
        "source": str(source_path.absolute()),
        "missing": str(Path(missing).absolute()) if missing is not None else None,
    }
    report = _base_input_report(input_info, "INPUT_INCOMPLETE", 2)
    package_path, package_error = _safe_file(package, "package")
    sources_path, sources_error = _safe_file(sources, "sources")
    source_root, source_error = _root_path(source_path)
    errors = [error for error in (package_error, sources_error) if error]
    ledger: list[dict[str, Any]] = []
    missing_ids: set[str] = set()
    if sources_path is not None:
        missing_path = Path(missing) if missing is not None else sources_path.with_name("missing.csv")
        safe_missing, missing_error = _safe_file(missing_path, "missing")
        if missing_error:
            errors.append(missing_error)
        else:
            ledger, missing_ids, ledger_errors = _load_ledger(sources_path, safe_missing)
            errors.extend(ledger_errors)
    parameter_roots = {
        (r["actor"], r["author"], r["source_path"], r["source_lines"][0], r["entry"].upper()):
        {"function_id": r["function_id"], "source_path": r["source_path"], "line": r["source_lines"][0], "route": None}
        for r in ledger if r["function_id"] in _W3_PARAMETER_ROOT_IDS and r["coverage_kind"] == "ORIGINAL_AUTHOR"
    }
    original = native is not None or (Path(inputs) / "04-functions-2595.csv").is_file()
    document, root, input_errors = _load_inputs(Path(inputs), source_root, parameter_roots, original=original)
    source_derived = document.get("derived_from_selector") is True
    # Standalone manifests resolve their own relative source paths unless overridden.
    if source is None and root is not None and not input_errors and not document.get("derived_from_selector"):
        source_root, source_error = root, None
        input_info["source"] = str(root)
    if source_error:
        errors.append(f"source-{source_error}")
    errors.extend(input_errors)
    if root is None or source_root is None:
        report["invalid"] = [{"reason": error} for error in sorted(set(errors))]
        report["summary"]["invalid"] = len(report["invalid"])
        return report
    input_info["selected_root"] = root.as_posix()
    input_info["source_root"] = source_root.as_posix()
    if document.get("derived_from_selector") is True:
        input_info["selector_source"] = "kojo_delta.read_tree"
    report["input"] = input_info

    package_routes: dict[tuple[str, int, str, str, str, str], dict[str, Any]] = {}
    package_identity: dict[str, Any] = {}
    package_errors = []
    if package_path is not None:
        try:
            package_routes, package_errors, package_identity = _load_package(package_path)
            errors.extend(package_errors)
        except _InputError as exc:
            errors.append(str(exc))
    source_bytes, source_errors = _validate_ledger_root(source_root, ledger)
    errors.extend(source_errors)
    compiled = None
    if source_derived and package_identity.get("format") == FORMAT and not errors:
        try:
            compiled, verified = _compiled_evidence(package_path, source_root, Path(inputs), document["_books"], ledger, native)
            if package_identity["packageSha256"] != verified["packageSha256"]:
                raise ValueError("W4 package changed during verification")
            package_identity.update(verified)
            report.update(pendingEvents=compiled.pending, eventEvidence=compiled.events,
                          missingIntervals=compiled.missing, tracedIntervals=len(compiled.recovered))
            for row in document["declarations"]:
                proof = compiled.slots[row["actorNO"], row["author"], row["slot"]]
                row["routes"] = proof["routes"]
                row["public_dependencies"] = compiled.public
                row["return_evidence"] = {"verified": proof["returns"], "kind": "compiled return"}
                row["cutout_evidence"] = {"verified": proof["cutout"], "kind": "selector return"}
        except (OSError, ValueError, KeyError, IndexError) as exc:
            if native is not None:
                raise
            errors.append(f"compiled-source-check: {exc}")
    if native is not None and compiled is None:
        errors.append("verified binary with original selectors required")
    # EDGE_VERIFY: a registered six-key target in W4/native.etw is not evidence of argument delivery.
    report["w3_parameter_roots"] = []
    for item in sorted(parameter_roots.values(), key=lambda item: item["function_id"]):
        key = item["route"]
        known = key is not None and package_identity and not package_errors and not source_errors
        target = package_routes.get(key, {}).get("target") if known else None
        report["w3_parameter_roots"].append({
            **item, "route": _route_dict(key), "package_target": target,
            "registration": ("REGISTERED" if target is not None else "EVENT_ROUTE_MISSING") if known else "UNVERIFIED",
        })

    declarations, menus, manifest_errors = _manifest_rows(document)
    errors.extend(manifest_errors)
    normal_declarations: list[dict[str, Any]] = []
    normal_menus: list[dict[str, Any]] = []
    for row in declarations:
        normalized, row_errors = _normalise_side(row, "declaration", source_derived)
        errors.extend(row_errors)
        if normalized is not None:
            normal_declarations.append(normalized)
    for row in menus:
        normalized, row_errors = _normalise_side(row, "menu", source_derived)
        errors.extend(row_errors)
        if normalized is not None:
            normal_menus.append(normalized)

    menu_by_slot: dict[tuple[Any, ...], list[dict[str, Any]]] = defaultdict(list)
    declaration_by_slot: dict[tuple[Any, ...], list[dict[str, Any]]] = defaultdict(list)
    for row in normal_menus:
        if row["slot_key"] is not None:
            menu_by_slot[row["slot_key"]].append(row)
    for row in normal_declarations:
        if row["slot_key"] is not None:
            declaration_by_slot[row["slot_key"]].append(row)
    for key, rows in menu_by_slot.items():
        if len(rows) > 1:
            report["invalid"].append({"reason": "duplicate-menu-slot", "slot": list(key)})
    all_slot_keys = sorted(set(menu_by_slot) | set(declaration_by_slot), key=lambda value: (value[0], str(value[1]), str(value[2])))
    ledger_by_path: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for row in ledger:
        ledger_by_path[row["source_path"]].append(row)

    for slot_key in all_slot_keys:
        menu_rows = menu_by_slot.get(slot_key, [])
        declaration_rows = declaration_by_slot.get(slot_key, [])
        menu = menu_rows[0] if menu_rows else None
        declaration = sorted(
            declaration_rows,
            key=lambda row: (
                row.get("route_key") or ("", 0, "", "", "", ""),
                row.get("source_path") or "",
                (row.get("source_lines") or [0])[0],
            ),
        )[0] if declaration_rows else None
        selected = declaration or menu or {}
        route_key = selected.get("route_key")
        if menu and declaration and menu.get("route_key") is not None and declaration.get("route_key") is not None and menu["route_key"] != declaration["route_key"]:
            errors.append("menu-declaration-route-conflict")
        source_path = selected.get("source_path")
        source_lines = selected.get("source_lines")
        source_matches = []
        if source_path:
            candidates = ledger_by_path.get(source_path, [])
            for candidate in candidates:
                if source_lines is not None and candidate["source_lines"] != source_lines:
                    continue
                if selected.get("actorNO") is not None and candidate.get("actor") not in (None, selected["actorNO"]):
                    continue
                if selected.get("author") and candidate.get("author") not in ("", selected["author"]):
                    continue
                source_matches.append(candidate)
        source = source_matches[0] if source_matches else None
        missing_matches = [
            item for item in source_matches if item["function_id"] in missing_ids
        ]
        if source is not None:
            source_path = source["source_path"]
            source_lines = source["source_lines"]
        route_keys = sorted({
            route_key
            for row in declaration_rows
            for route_key in row.get("route_keys", ())
            if route_key is not None
        })
        if not route_keys and route_key is not None:
            route_keys = [route_key]
        package_items = [package_routes.get(key) for key in route_keys]
        present_package_items = [item for item in package_items if item is not None]
        package_targets = [item["target"] for item in present_package_items if item.get("target") is not None]
        body_state, body_author, body_source, body_reason = _body_info(
            declaration, route_key, package_targets, source, source_root
        )
        proof = compiled.slots.get(selected["slot_key"]) if compiled else None
        if proof:
            body_source = proof["bodies"]
            body_author = selected["author"]
            body_reason = None if body_source and not proof["wrong"] else "AUTHOR_BODY_MISSING"
            body_state = "PRESENT_BODY" if not body_reason else "MISSING_BODY"
        package_route: Any
        package_target: Any
        if len(present_package_items) == 1:
            package_route = present_package_items[0]["route"]
            package_target = present_package_items[0]["target"]
        else:
            package_route = [item["route"] for item in present_package_items]
            package_target = [item["target"] for item in present_package_items]
        slot = {
            "domain": route_key[0] if route_key else selected.get("domain"),
            "actorNO": selected.get("actorNO"),
            "author": selected.get("author"),
            "slot": selected.get("slot"),
            "menu_entry": menu.get("menu_entry") if menu else None,
            "source_path": source_path,
            "source_lines": source_lines,
            "source_bytes": source.get("source_bytes") if source else selected.get("source_bytes"),
            "source_status": source.get("source_status") if source else selected.get("source_status"),
            "eventClass": route_key[3] if route_key else None,
            "eventKey": route_key[4] if route_key else None,
            "variant": route_key[5] if route_key else None,
            "package_route": package_route,
            "package_target": package_target,
            "route_evidence": bool(route_keys and len(present_package_items) == len(route_keys) and all(item.get("target") is not None for item in present_package_items)),
            "body_state": body_state,
            "body_author": body_author,
            "body_source": body_source,
            "public_dependencies": selected["raw"].get("public_dependencies") if declaration else None,
            "return_evidence": selected["raw"].get("return_evidence") if declaration else None,
            "cutout_evidence": selected["raw"].get("cutout_evidence") if declaration else None,
            "silent_evidence": selected["raw"].get("silent_evidence") if declaration else None,
            "source_provenance": [item["function_id"] for item in source_matches],
            "missing_ledger_provenance": [item["function_id"] for item in missing_matches],
            "declaration_provenance": [
                {
                    "source_path": item.get("source_path"),
                    "source_lines": item.get("source_lines"),
                    "source_bytes": item.get("source_bytes"),
                    "source_status": item.get("source_status"),
                }
                for item in declaration_rows
            ],
        }
        if source_derived and selected["raw"].get("unsigned_default"):
            slot.update(display_label="初始剧本", author_kind="BUILTIN_UNSIGNED")
        reasons: list[str] = []
        if not menu_rows or not declaration_rows:
            reasons.append("SLOT_DECLARATION_MISSING")
        if menu and declaration and menu.get("route_key") is not None and declaration.get("route_key") is not None and menu["route_key"] != declaration["route_key"]:
            reasons.append("SLOT_DECLARATION_MISSING")
        if not route_keys or len(present_package_items) != len(route_keys) or any(item.get("target") is None for item in present_package_items):
            reasons.append("EVENT_ROUTE_MISSING")
        if body_reason:
            reasons.append(body_reason)
        if not _dependencies_verified(slot["public_dependencies"]):
            reasons.append("PUBLIC_DEPENDENCY_MISSING")
        return_evidence = slot["return_evidence"]
        cutout_evidence = slot["cutout_evidence"]
        if isinstance(return_evidence, dict) and "cutout" in return_evidence and cutout_evidence is None:
            cutout_evidence = return_evidence.get("cutout")
            slot["cutout_evidence"] = cutout_evidence
        if not _evidence_verified(return_evidence) or not _evidence_verified(cutout_evidence):
            reasons.append("RETURN_OR_CUTOUT_MISSING")
        if body_state == "SILENT_UNPROVEN":
            reasons.append("SILENT_UNPROVEN")
        if any(not compiled or item["function_id"] not in compiled.recovered for item in missing_matches):
            reasons.append("MISSING_SOURCE_UNVERIFIED")
        # D3 enumerates the 180 zero-coverage files, not the entire game.
        # For other books require the original selector in the verified core.
        if (not source_matches and not proof) or (proof and not proof["selector"]):
            reasons.append("SOURCE_LEDGER_INCOMPLETE")
        reasons = sorted(set(reasons), key=lambda value: _GAP_ORDER.index(value) if value in _GAP_ORDER else len(_GAP_ORDER))
        slot["first_gap"] = _first_gap(slot, reasons)
        slot["reason"] = reasons[0] if reasons else "OK"
        slot["gaps"] = reasons
        report["slots"].append(slot)

    report["slots"].sort(key=_sort_key)
    report["invalid"].extend({"reason": error} for error in sorted(set(errors)))
    report["invalid"].sort(key=lambda item: (item.get("reason", ""), json.dumps(item, ensure_ascii=False, sort_keys=True)))

    actual = {
        "declarations": len(normal_declarations),
        "roles": len({row["actorNO"] for row in normal_declarations if row.get("actorNO") is not None}),
        "slots": len(all_slot_keys),
        "multi_slots": sum(
            1 for actor in {key[0] for key in all_slot_keys}
            if sum(1 for key in all_slot_keys if key[0] == actor) > 1
        ),
    }
    report["denominator"] = {**DENOMINATOR, "actual": actual, "match": actual == DENOMINATOR}
    gap_counts: Counter[str] = Counter()
    for slot in report["slots"]:
        for reason in slot["gaps"]:
            gap_counts[reason] += 1
    report["gaps"] = []
    for slot in report["slots"]:
        for reason in slot["gaps"]:
            report["gaps"].append({"reason": reason, "slot": slot["first_gap"] if slot["first_gap"] and slot["first_gap"]["reason"] == reason else {**slot, "reason": reason}})
    report["gaps"].sort(key=lambda item: (_sort_key(item["slot"]), item["reason"]))
    report["present"] = [slot for slot in report["slots"] if not slot["gaps"]]
    report["missing"] = [slot for slot in report["slots"] if slot["gaps"]]
    report["author-body-missing"] = [
        slot for slot in report["slots"] if "AUTHOR_BODY_MISSING" in slot["gaps"]
    ]
    report["summary"] = {
        "slots": len(report["slots"]),
        "present": len(report["present"]),
        "missing": len(report["missing"]),
        "invalid": len(report["invalid"]),
        "author_body_missing": len(report["author-body-missing"]),
        "gap_counts": dict(sorted(gap_counts.items())),
        "package_identity": package_identity,
    }
    if errors or not report["denominator"]["match"]:
        report["status"] = "INPUT_INCOMPLETE"
        report["exit_code"] = 2
    elif report["gaps"] or report["invalid"] or (compiled and (compiled.pending or compiled.missing)):
        report["status"] = "FAIL"
        report["exit_code"] = 1
    else:
        report["status"] = "PASS"
        report["exit_code"] = 0
    return report


scan = scan_routes


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Scan explicit ETWKJ001 routes or W4 author slots.")
    parser.add_argument("root", nargs="?", type=Path, help="legacy route-root")
    parser.add_argument("routes", nargs="?", type=Path, help="legacy route JSON")
    parser.add_argument("--package", type=Path, help="explicit ETWKJ001 package or route index")
    parser.add_argument("--route-index", type=Path, help="explicit JSON route index")
    parser.add_argument("--sources", type=Path, help="W1 sources.csv")
    parser.add_argument("--missing", type=Path, help="W1 missing.csv; defaults beside sources.csv")
    parser.add_argument("--inputs", type=Path, help="INPUT_ROOT data directory or explicit W4 input manifest")
    parser.add_argument("--source", type=Path, help="PA_SOURCE source tree; defaults to $PA_SOURCE or the repository reference root")
    args = parser.parse_args(argv)

    new_mode = any(value is not None for value in (args.package, args.route_index, args.sources, args.missing, args.inputs, args.source))
    if new_mode:
        package = args.route_index or args.package
        if package is None or args.sources is None or args.inputs is None:
            report = _base_input_report(
                {"package": str(package) if package else None, "sources": str(args.sources) if args.sources else None, "inputs": str(args.inputs) if args.inputs else None},
                "INPUT_INCOMPLETE",
                2,
            )
            report["invalid"] = [{"reason": "package-sources-inputs-required"}]
            report["summary"]["invalid"] = 1
            print(json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2))
            return 2
        report = scan_author_slots(package, args.sources, args.inputs, args.missing, source=args.source)
        print(json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2))
        return int(report["exit_code"])

    if args.root is None or args.routes is None:
        parser.error("legacy mode requires root and routes, or use --package --sources --inputs")
    report = scan_routes(args.root, args.routes)
    print(json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2))
    return 0 if report["status"] == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
