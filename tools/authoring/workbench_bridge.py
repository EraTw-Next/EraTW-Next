"""UTF-8 line protocol for the local .story tab. The workspace is fixed at launch."""
from __future__ import annotations

import argparse
from difflib import SequenceMatcher
import json
import os
import stat
from pathlib import Path
import re
import sys

if __name__ == "__main__" and not __package__:
    # Started by absolute filename with Python isolated mode, never from the draft tree.
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from integrations.kojo.pro03.editor import buffer_edits, literal_preview
from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService
from tools.n01.compiler import lower
from tools.n01.trace_sources import SOURCE_DEFAULT


def _independent_root(root: Path) -> Path:
    """Reject redirected inputs and metadata before opening a project or authorizing a save."""
    if not root.is_absolute() or str(root).replace("\\", "/").startswith("//"):
        raise AuthoringError("path", "请选择本机工程的绝对路径。")
    root = Path(os.path.abspath(root))
    reserved = SOURCE_DEFAULT.name.casefold()

    def check(name, info):
        if name.casefold() == reserved:
            raise AuthoringError("path", "请选择与游戏原件分离的作者工程。")
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise AuthoringError("path", "工程或其上级路径含目录联接、符号链接或其他重定向。")

    for parent in reversed((root, *root.parents)):
        check(parent.name, parent.lstat())
    root = root.resolve(strict=True)
    for key in ("PA_SOURCE", "ERATW_MEDIA_ROOT"):
        value = os.environ.get(key)
        if not value or value.replace("\\", "/").startswith("//"):
            continue
        source = Path(value).resolve()
        if root.is_relative_to(source) or source.is_relative_to(root):
            raise AuthoringError("path", f"作者工程不能与 {key} 重叠。")
    # Check metadata as well. A junction in the lock or backup directory could
    # redirect writes even if the selected .story was a regular file.
    pending = [root]
    while pending:
        with os.scandir(pending.pop()) as entries:
            for entry in entries:
                check(entry.name, entry.stat(follow_symlinks=False))
                if entry.is_dir(follow_symlinks=False):
                    pending.append(entry.path)
    return root


def _lf(text: str) -> str:
    return text.replace("\r\n", "\n").replace("\r", "\n")


def _original_endings(original: str, edited: str) -> str:
    """Godot exposes LF. Retain source separators, even for mixed-ending documents."""
    edited = _lf(edited)
    if _lf(original) == edited:
        return original
    endings = re.findall(r"\r\n|\r|\n", original)
    if not endings:
        return edited
    rows = edited.split("\n")
    if len(rows) != len(endings) + 1:
        old = _lf(original).split("\n")
        mapped = [endings[0]] * (len(rows) - 1)
        for _, a, b, c, d in SequenceMatcher(None, old, rows).get_opcodes():
            for i, j in zip(range(a, min(b, len(endings))), range(c, min(d, len(mapped)))):
                mapped[j] = endings[i]
        endings = mapped
    return "".join(line + eol for line, eol in zip(rows, endings)) + rows[-1]


def _analysis(text: str, result: dict) -> dict:
    report = result["validation"]
    # Only W1 determines diagnostics. Compiler headers supply navigation and the
    # standalone editor supplies the literal-only preview, with no execution.
    units = lower(text.encode("utf-8"), author=True, aliases={})
    return dict(status=report["status"], diagnostics=report["diagnostics"],
                scenes=[dict(name=u.source_name, line=u.header.line) for u in units if u.source_name],
                preview=literal_preview(text), diff=result.get("diff", ""), proposal=result.get("proposal_id"))


class Workbench:
    def __init__(self, root: Path, *, writable: bool):
        root = _independent_root(root)
        self.editor = EditorService(root)
        if writable and self.editor.call("status")["project"]:
            self.editor = EditorService(root, writable=True)

    def call(self, request: dict) -> dict:
        action = request["action"]
        if action == "list":
            index = self.editor.call("list_documents")
            return dict(**self.editor.call("status"),
                        files=[item["path"] for item in index["files"] if item["kind"] == "story"],
                        errors=[item["message"] for item in index["errors"] if item["path"].lower().endswith(".story")])
        path = request["path"]
        if action not in ("open", "review", "apply") or not isinstance(path, str) or not path.lower().endswith(".story"):
            raise AuthoringError("operation", "仅支持本工程内的 .story 文稿。")
        # A same-named document can have exactly the same bytes in another project.
        # Require the root returned by open before resolving a review or save.
        if action != "open" and request.get("root") != str(self.editor.root):
            raise AuthoringError("conflict", "当前工程与打开文稿的工程不一致，请核对保存目标。")
        doc = self.editor.call("read", path=path)
        args = dict(path=path, expected_revision=doc["revision"], encoding=doc["encoding"])
        if action == "open":
            result = self.editor.call("check", **args)
        else:
            if request["revision"] != doc["revision"]:
                raise AuthoringError("conflict", "磁盘版本已变化。请保留草稿并重新打开核对。")
            text = request["text"]
            if not isinstance(text, str):
                raise AuthoringError("request", "无效的文稿内容。")
            args["edits"] = buffer_edits(doc, _original_endings(doc["text"], text))
            if action == "review":
                return _analysis(text, self.editor.call("propose", **args))
            _independent_root(self.editor.root)
            result = self.editor.call("apply", **args, proposal_id=request["proposal"])
            doc = self.editor.call("read", path=path, encoding=doc["encoding"])
            if result["revision"] != doc["revision"]:
                raise AuthoringError("conflict", "保存后的文稿已被修改，请重新核对。")
        normalized = _lf(doc["text"])
        return dict(root=str(self.editor.root), path=path, revision=doc["revision"], encoding=doc["encoding"],
                    text=normalized, analysis=_analysis(normalized, result))


def main() -> int:
    for stream in (sys.stdin, sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--workspace", type=Path, required=True)
    parser.add_argument("--allow-write", action="store_true")
    args = parser.parse_args()
    try:
        workbench = Workbench(args.workspace, writable=args.allow_write)
    except (OSError, AuthoringError, ValueError) as error:
        print(str(error), file=sys.stderr)
        return 2
    for line in sys.stdin:
        try:
            result = workbench.call(json.loads(line))
            reply = {"ok": True, "result": result}
        except (OSError, AuthoringError, ValueError, KeyError, TypeError, RecursionError) as error:
            reply = {"ok": False, "code": getattr(error, "code", "request"), "error": str(error)}
        print(json.dumps(reply, ensure_ascii=False), flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
