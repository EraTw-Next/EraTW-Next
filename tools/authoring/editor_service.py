"""Shared, explicit author-project facade for the editor and MCP.

The project marker identifies a newly created independent author copy; it is
not a credential or a sandbox against other local processes.  Each caller
still opts into writing, and Workspace owns revision checks and recovery.
"""
from __future__ import annotations

from dataclasses import asdict
import base64
import binascii
from hashlib import sha256
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory

from .__main__ import dispatch
from .document import AuthoringError, Edit
from .publication import publish_new
from .workspace import Workspace
from . import conservation, validation


_MARKER = {"format": "eratw-next-editor-project", "version": 1}
_TYPES = {".story": "story", ".erb": "erb", ".erh": "header",
          ".csv": "table", ".json": "json"}
_IMAGES = {".png", ".jpg", ".webp"}
_EXCLUDED = {".git", ".eratw-next", "exports"}
_WRITE_OPERATIONS = {"create_document", "import_document", "create_resource", "apply", "restore", "recover", "export", "export_mod"}


def buffer_edits(document: dict, replacement: str) -> list[dict]:
    """Map common prefix/suffix to checked byte offsets, not Tk character indices."""
    original = document["text"]
    if original == replacement:
        return []
    encoding = document["encoding"]
    boms = {"utf-8": b"\xef\xbb\xbf", "utf-16-le": b"\xff\xfe", "utf-16-be": b"\xfe\xff"}
    bom = boms.get(encoding, b"") if document["bom_length"] else b""
    try:
        source = bom + original.encode(encoding)
        if len(bom) != document["bom_length"] or sha256(source).hexdigest() != document["revision"]:
            raise AuthoringError("encoding", "原始字节不能精确重建；使用旧稿兼容路径或另存规范稿。")
        prefix = 0
        while prefix < min(len(original), len(replacement)) and original[prefix] == replacement[prefix]:
            prefix += 1
        suffix = 0
        while (suffix < min(len(original), len(replacement)) - prefix
               and original[-suffix - 1] == replacement[-suffix - 1]):
            suffix += 1
        end = len(original) - suffix
        new = replacement[prefix:len(replacement) - suffix]
        new.encode(encoding)
        return [{"start": len(bom) + len(original[:prefix].encode(encoding)),
                 "end": len(bom) + len(original[:end].encode(encoding)),
                 "expected": original[prefix:end], "replacement": new}]
    except UnicodeError as error:
        raise AuthoringError("encoding", "当前编码不能表示编辑内容；请另存 UTF-8 规范稿。") from error


def literal_preview(text: str) -> str:
    """Visual-only preview of literal lines; deliberately not execution."""
    return "\n".join(line.strip()[2:] for line in text.splitlines() if line.strip().startswith("说 "))


class EditorService:
    """Keep a single project root and give all human/AI callers identical edits."""

    def __init__(self, root: Path, *, writable: bool = False):
        self.workspace = Workspace(Path(root), writable=writable)
        self.root = self.workspace.root
        if writable and not self._is_project():
            raise AuthoringError(
                "read_only", "Select a new independent author project or reopen one created by this editor.")

    @classmethod
    def create_project(cls, root: Path) -> EditorService:
        """Create only an absent root. Never mark or unlock an existing directory."""
        root = Path(root).absolute()
        if root.exists() or root.is_symlink():
            raise AuthoringError("exists", "Author project must be a new directory.")
        try:
            root.mkdir()
        except FileExistsError as exc:
            raise AuthoringError("exists", "Author project must be a new directory.") from exc
        # On failure retain the author's new directory, not an unrelated tree.
        metadata = root / ".eratw-next"
        metadata.mkdir()
        with (metadata / "editor-project.json").open("x", encoding="utf-8") as marker:
            json.dump(_MARKER, marker)
        return cls(root, writable=True)

    def _is_project(self) -> bool:
        metadata = self.root / ".eratw-next"
        marker = metadata / "editor-project.json"
        if metadata.is_symlink() or marker.is_symlink() or not marker.is_file():
            return False
        if not marker.resolve().is_relative_to(self.root):
            return False
        try:
            return json.loads(marker.read_text("utf-8")) == _MARKER
        except (OSError, ValueError):
            return False

    def _write_gate(self):
        if not self.workspace.writable or not self._is_project():
            raise AuthoringError("read_only", "Explicit independent author-project write authorization is required.")

    def _member(self, relative: str, *, allow_image=False) -> tuple[Path, str]:
        if not isinstance(relative, str) or any(
                part.casefold() in _EXCLUDED or ":" in part or part.endswith((".", " "))
                for part in relative.split("/")):
            raise AuthoringError("path", "Choose a canonical member in the authorized author project.")
        path = self.workspace.path(relative)
        kind = "mod_manifest" if path.name.casefold() == "manifest.json" else _TYPES.get(path.suffix.casefold())
        if allow_image and path.suffix.casefold() in _IMAGES:
            kind = "resource_image"
        if kind is None:
            raise AuthoringError("path", "Choose a supported author document or image.")
        return path, kind

    def _document(self, relative: str) -> tuple[Path, str]:
        return self._member(relative)

    def _read_resource(self, path: str, expected_revision: str | None = None) -> dict:
        target, kind = self._member(path, allow_image=True)
        if kind != "resource_image":
            raise AuthoringError("path", "Choose a supported image resource.")
        if not target.is_file() or target.stat().st_size > 12 * 1024 * 1024:
            raise AuthoringError("resource", "Missing image or image exceeds the existing Mod size limit.")
        data = target.read_bytes()
        revision = sha256(data).hexdigest()
        if expected_revision is not None and expected_revision != revision:
            raise AuthoringError("conflict", "Resource changed since inspection.")
        return {"path": path, "kind": kind, "revision": revision, "size": len(data),
                "content_base64": base64.b64encode(data).decode("ascii")}

    def _read(self, path: str, encoding: str | None = None) -> dict:
        _, kind = self._document(path)
        value = dispatch(self.workspace, {"operation": "read", "path": path, "encoding": encoding})
        return {"path": path, "kind": kind, **value}

    def _list(self) -> dict:
        files, errors = [], []
        for folder, dirs, names in os.walk(self.root, followlinks=False):
            dirs[:] = sorted(name for name in dirs
                             if name.casefold() not in _EXCLUDED
                             and not (Path(folder) / name).is_symlink()
                             and (Path(folder) / name).resolve().is_relative_to(self.root))
            for name in sorted(names):
                if Path(name).suffix.casefold() not in _TYPES and Path(name).suffix.casefold() not in _IMAGES:
                    continue
                relative = (Path(folder) / name).relative_to(self.root).as_posix()
                try:
                    path, kind = self._member(relative, allow_image=True)
                    data = path.read_bytes()
                    row = {"path": relative, "kind": kind, "revision": sha256(data).hexdigest(),
                           "size": len(data)}
                    if kind != "resource_image":
                        try:
                            row["encoding"] = self.workspace.read(relative).encoding
                        except AuthoringError as error:
                            row["encoding"] = None
                            errors.append({"path": relative, "code": error.code, "message": str(error)})
                    files.append(row)
                except (OSError, AuthoringError) as error:
                    errors.append({"path": relative, "code": getattr(error, "code", "io"),
                                   "message": str(error)})
        return {"files": files, "errors": errors, "validation": "lexical-only"}

    def import_selected(self, path, source_path, data, expected_revision):
        """Local file picker or fixed-source adapter only, never a request method."""
        self._write_gate()
        _, kind = self._member(path, allow_image=True)
        if len(data) > (12 if kind == 'resource_image' else 64) * 1024 * 1024:
            raise AuthoringError('resource', 'Import content exceeds its supported size.')
        if sha256(data).hexdigest() != expected_revision:
            raise AuthoringError('conflict', 'The selected source changed before import.')
        return self._publish_member(path, data, allow_image=True, source_path=source_path)

    def _publish_member(self, path: str, data: bytes, *, allow_image=False, source_path=None) -> dict:
        target, kind = self._member(path, allow_image=allow_image)
        with self.workspace._lock(path) as metadata:
            if target.exists():
                raise AuthoringError('exists', 'Document already exists; read and propose edits instead.')
            record = conservation.binding(self.workspace, path)
            if (allow_image and kind in ('story', 'erb') and not record
                    and (record is None or source_path is not None)):
                # An import establishes the source, never an approval of later edits.
                report = validation.validate_candidate(self.workspace, path, data, 'missing', 'import')
                report.require()
                conservation.pin_original(self.workspace, metadata, path, data, source_path)
                report['mode'] = 'faithful'
            else:
                report = validation.save_report(self.workspace, path, None, data)
            target.parent.mkdir(parents=True, exist_ok=True)
            target, _ = self._member(path, allow_image=allow_image)
            temporary = self.workspace._write_temporary(target.parent, data)
            try:
                publish_new(temporary, target)
            except FileExistsError as exc:
                raise AuthoringError('WRITE_CONFLICT', 'Document appeared during creation.') from exc
            finally:
                temporary.unlink(missing_ok=True)
            return {'path': path, 'kind': kind, 'revision': report['revision'],
                    'size': len(data), **self.workspace.verified(path, data, report)}

    def _create(self, path: str, text: str) -> dict:
        if not isinstance(text, str):
            raise AuthoringError("request", "Document text must be a string.")
        return {**self._publish_member(path, text.encode("utf-8")), "encoding": "utf-8"}

    def _import_document(self, path: str, content_base64: str, expected_revision: str) -> dict:
        _, kind = self._member(path, allow_image=True)
        limit = 12 * 1024 * 1024 if kind == "resource_image" else 64 * 1024 * 1024
        if not isinstance(content_base64, str) or len(content_base64) > (limit + 2) // 3 * 4:
            raise AuthoringError("resource", "Import content exceeds its supported size.")
        try:
            data = base64.b64decode(content_base64, validate=True)
        except (ValueError, binascii.Error) as exc:
            raise AuthoringError("request", "Import content must be valid base64.") from exc
        if sha256(data).hexdigest() != expected_revision:
            raise AuthoringError("conflict", "Imported source bytes do not match the selected revision.")
        if len(data) > limit:
            raise AuthoringError("resource", "Import content exceeds its supported size.")
        return self._publish_member(path, data, allow_image=True)

    def _create_resource(self, path: str, content_base64: str) -> dict:
        _, kind = self._member(path, allow_image=True)
        if kind != "resource_image":
            raise AuthoringError("path", "Resource import requires png, jpg or webp.")
        if not isinstance(content_base64, str) or len(content_base64) > 16 * 1024 * 1024:
            raise AuthoringError("resource", "Image exceeds the existing Mod size limit.")
        try:
            data = base64.b64decode(content_base64, validate=True)
        except (ValueError, binascii.Error) as exc:
            raise AuthoringError("request", "Resource content must be valid base64.") from exc
        return self._import_document(path, content_base64, sha256(data).hexdigest())

    def _mod_files(self, package: str) -> dict:
        manifest_path = package + "/manifest.json"
        manifest_file, _ = self._document(manifest_path)
        raw = manifest_file.read_bytes()
        if not 0 < len(raw) <= 32768:
            raise AuthoringError("manifest", "Invalid manifest size.")
        try:
            value = json.loads(raw.decode("utf-8"))
            kind, entry = value["kind"], value["entry"]
            if kind == "resource":
                paths = [entry["path"]]
                if Path(entry["path"]).suffix.casefold() not in _IMAGES | {".json", ".csv"}:
                    raise AuthoringError("manifest", "Resource must reference a supported local image or table.")
            elif kind == "rules":
                paths = ["rules.erb"]
            elif kind == "native_adapter":
                paths = []
            else:
                raise AuthoringError("manifest", "Unsupported community package kind; no official module export.")
        except (KeyError, ValueError, TypeError) as exc:
            raise AuthoringError("manifest", "Invalid manifest kind or entry.") from exc
        files = {manifest_path: sha256(raw).hexdigest()}
        for name in paths:
            if not isinstance(name, str) or any(not part or part in {".", ".."} for part in name.split("/")):
                raise AuthoringError("path", "Resource path must be relative to the selected package.")
            relative = package + "/" + name
            target, _ = self._member(relative, allow_image=True)
            if not target.is_file():
                raise AuthoringError("resource", f"Missing declared package member: {relative}")
            files[relative] = sha256(target.read_bytes()).hexdigest()
        return {"package": package, "kind": kind, "files": files, "manifest_revision": files[manifest_path],
                "proof": {"host": "not_checked", "mount": "not_checked", "behavior": "unverified"}}

    def _export_mod(self, package: str, output: str, expected_revisions: dict[str, str]) -> dict:
        receipt = self._mod_files(package)
        if receipt["files"] != expected_revisions:
            raise AuthoringError("conflict", "Package members changed; review the new exact manifest.")
        if (not isinstance(output, str) or not output.startswith("exports/")
                or any(part.casefold() in {".git", ".eratw-next"} or ":" in part or part.endswith((".", " "))
                       for part in output.split("/"))):
            raise AuthoringError("path", "Package output must be a new folder under exports/.")
        destination = self.workspace.path(output)
        destination.parent.mkdir(parents=True, exist_ok=True)
        if destination.exists():
            raise AuthoringError("exists", "Package destination already exists.")
        report = validation.publication(self.workspace, receipt['files'])
        report.require()
        with TemporaryDirectory(prefix='author-mod-', dir=destination.parent) as folder:
            staged = Path(folder) / "package"
            staged.mkdir()
            for relative, expected in receipt["files"].items():
                source, _ = self._member(relative, allow_image=True)
                data = source.read_bytes()
                if sha256(data).hexdigest() != expected:
                    raise AuthoringError("conflict", f"Package member changed: {relative}")
                target = staged / relative[len(package) + 1:]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
            if receipt['kind'] == 'rules':
                from tools.n01.rule_pack import _manifest, _rules
                try:
                    _, functions = _manifest((staged / 'manifest.json').read_bytes())
                    _rules((staged / 'rules.erb').read_bytes(), functions)
                except (ValueError, OSError) as error:
                    report.problem(error, package + '/rules.erb')
                    report.require()
            try:
                publish_new(staged, self.workspace.path(output))
            except FileExistsError as exc:
                raise AuthoringError("exists", "Package destination appeared during export.") from exc
        for relative, revision in receipt['files'].items():
            if sha256((destination / relative[len(package) + 1:]).read_bytes()).hexdigest() != revision:
                raise AuthoringError('WRITE_CONFLICT', 'Mod readback mismatch.')
        report['writes'] = True
        return {**receipt, 'output': str(destination), 'status': 'candidate_exported',
                'writes': True, 'validation': report,
                "runtime_ready": False, "behavior": "unverified"}

    def _proposal(self, path: str, expected_revision: str, edits: list[dict],
                  encoding: str | None = None) -> dict:
        value, identity = self._prepare(path, expected_revision, edits, encoding)
        report = validation.validate_candidate(self.workspace, path, value.data, expected_revision, 'free')
        return {'path': path, 'changed': value.changed, 'before_revision': value.before_revision,
                'after_revision': value.after_revision, 'proposal_id': identity,
                'diff': value.diff, **report, 'validation': report}

    def _prepare(self, path, expected_revision, edits, encoding):
        self._document(path)
        if not isinstance(expected_revision, str) or not isinstance(edits, list):
            raise AuthoringError("request", "A source revision and source-range edits are required.")
        try:
            parsed = [Edit(**edit) for edit in edits]
        except TypeError as exc:
            raise AuthoringError("request", "Each edit must contain start/end/expected/replacement.") from exc
        value = self.workspace.propose(path, expected_revision, parsed, encoding)
        payload = json.dumps({"project": str(self.root), "path": path, "encoding": encoding,
                              "before_revision": value.before_revision,
                              "after_revision": value.after_revision,
                              "edits": [asdict(item) for item in parsed]},
                             ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        return value, sha256(payload.encode('utf-8')).hexdigest()

    def _apply(self, path: str, expected_revision: str, edits: list[dict], proposal_id: str,
               encoding: str | None = None) -> dict:
        _, identity = self._prepare(path, expected_revision, edits, encoding)
        if identity != proposal_id:
            raise AuthoringError("conflict", "Proposal identity changed; review the actual new diff.")
        result = dispatch(self.workspace, {"operation": "apply", "path": path, "encoding": encoding,
                                           "expected_revision": expected_revision, "edits": edits})
        return {"path": path, "proposal_id": proposal_id, "writes": result["changed"], **result}

    def _export(self, files: dict[str, str], output: str, *, author: str,
                license: str, baseline: str) -> dict:
        # Existing authoring-draft envelope, not a runtime package. A Mod
        # manifest belongs in its own project subdirectory to avoid collision
        # with the envelope's reserved top-level manifest.json.
        if not isinstance(files, dict):
            raise AuthoringError("request", "Export requires explicit paths and current revisions.")
        for path in files:
            self._member(path, allow_image=True)
        if (not isinstance(output, str) or not output.startswith("exports/")
                or not output.casefold().endswith(".zip")):
            raise AuthoringError("path", "Draft exports must be new ZIP files under exports/.")
        destination = self.workspace.path(output)
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination = self.workspace.path(output)
        result = dispatch(self.workspace, {"operation": "export", "files": files,
                                           "output": str(destination), "author": author,
                                           "license": license, "baseline": baseline})
        return {**result, "kind": "authoring-draft", "runtime_ready": False}

    def call(self, operation: str, **args) -> dict:
        if operation in _WRITE_OPERATIONS:
            self._write_gate()
        methods = {
            "status": lambda: {"root": str(self.root), "project": self._is_project(),
                               "writable": self.workspace.writable and self._is_project()},
            "list_documents": self._list, "read": self._read, "create_document": self._create,
            "propose": self._proposal, "apply": self._apply, "export": self._export,
            "import_document": self._import_document, "create_resource": self._create_resource,
            "read_resource": self._read_resource, "inspect_mod_files": self._mod_files, "export_mod": self._export_mod,
        }
        try:
            if operation in {'check', 'summary'}:
                if operation == 'summary' and self.workspace.path(args['path']).is_dir():
                    if any(part.casefold() in _EXCLUDED for part in args['path'].split('/')):
                        raise AuthoringError('path', 'Choose an authorized candidate directory.')
                else:
                    self._document(args['path'])
                return dispatch(self.workspace, {'operation': operation, **args})
            if operation in methods:
                return methods[operation](**args)
            if operation in {"restore", "recoveries", "read_recovery", "recover"}:
                self._document(args["path"])
                allowed = {
                    "restore": {"path", "expected_revision", "backup_revision", "encoding"},
                    "recoveries": {"path"},
                    "read_recovery": {"path", "recovery_id", "material", "material_revision", "encoding"},
                    "recover": {"path", "expected_revision", "recovery_id", "material", "material_revision", "encoding"},
                }
                if args.keys() - allowed[operation]:
                    raise AuthoringError("request", "Unexpected recovery arguments.")
                return dispatch(self.workspace, {"operation": operation, **args})
        except (KeyError, TypeError) as exc:
            raise AuthoringError("request", "Invalid or missing authoring operation arguments.") from exc
        raise AuthoringError("operation", "Unknown editor operation.")
