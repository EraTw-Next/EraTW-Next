"""Original author-project fixtures; no game data or runtime launch."""
import base64
from hashlib import sha256
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

import pytest

from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService
from tools.authoring.editor_translation import build_candidate, inspect_source


@pytest.mark.parametrize("case,body,code,line", [
    ("good", "说 A", None, None),
    ("unknown", "若式 FLGA:1 == 1\n说 A\n结束", "expression-symbol", 2),
    ("talent", "若式 TALENT:TARGET:NotARealTalent == 1\n说 A\n结束", "expression-index", 2),
    ("validIndex", "若式 TALENT:TARGET:细心 == 1\n说 A\n结束", None, None),
    ("shadow", "若式 FLAG:1 >= 1\n说 A\n另若式 FLAG:1 >= 2\n说 B\n结束", "branch-shadowed", 4),
    ("missing", '按钮 "[1] A", 1\n输入整数\n选择 RESULT\n取值 1\n调用 NOWHERE\n结束选择', "unresolved-call", 6),
    ("forward", '按钮 "[1] A", 1\n输入整数\n选择 RESULT\n取值 1\n前跳 999\n结束选择', "unsupported-transfer", 6),
    ("unhandled", '按钮 "[1] A", 1\n输入整数\n选择 RESULT\n取值 2\n说 B\n结束选择', "button-unhandled", 2),
    ("syntax", "若式 FLAG:1 == 0\n说 A", "unclosed-if", 2),
    ("badwrite", "赋值 CHARANUM = 7\n说 A", "symbol", 2),
    ("erased", "说 A", "SLOT_LOSS", 3),
    ("overlap", "若式 FLAG:1 >= 2\n说 A\n另若式 FLAG:1 >= 1\n说 B\n结束", None, None),
    ("default", '按钮 "[1] A", 1\n输入整数\n选择 RESULT\n取值 2\n说 B\n其余\n说 A\n结束选择', None, None),
    ("retry", '重试定点 AGAIN\n按钮 "[1] A", 1\n输入整数\n选择 RESULT\n取值 2\n返回 1\n结束选择\n重试转往 AGAIN', None, None),
    ("optional", "尝试调用 NOWHERE\n说 A", None, None),
], ids=lambda value: value if isinstance(value, str) and value.isascii() else None)
def test_story_diagnostics(tmp_path, case, body, code, line):
    path = "drafts/demo.story"
    original = "说 A\n说 B" if case == "erased" else "说 plain"
    initial = f"场景 SYSTEM_TITLE\n{original}\n返回 0\n".encode()
    candidate = f"场景 SYSTEM_TITLE\n{body}\n返回 0\n".encode()
    request = dict(path=path, expected_revision=sha256(initial).hexdigest(), edits=[
        dict(start=0, end=len(initial), expected=initial.decode(), replacement=candidate.decode())])
    python = [sys.executable, "-B", "-X", "utf8", "-m"]
    for channel in ("cli", "editor"):
        root = tmp_path / channel
        editor = EditorService.create_project(root)
        if case == "erased":
            editor.call("import_document", path=path, content_base64=base64.b64encode(initial).decode(),
                        expected_revision=request["expected_revision"])
        else:
            editor.call("create_document", path=path, text=initial.decode())
        if case in ("validIndex", "talent"):
            table = root / "drafts/CSV/Talent.csv"
            table.parent.mkdir()
            table.write_bytes("7,细心\n".encode())
        if channel == "cli":
            proc = subprocess.run([*python, "tools.authoring", "--workspace", root, "--allow-write"],
                                  input=json.dumps(dict(operation="apply", **request)),
                                  capture_output=True, encoding="utf-8", timeout=30)
            assert proc.returncode == (2 if case == "erased" else 0), (proc.stdout, proc.stderr)
            reply = json.loads(proc.stdout)
            result = reply["result"] if reply["ok"] else reply["error"]["details"]
        else:
            proposal = editor.call("propose", **request)
            if case == "erased":
                with pytest.raises(AuthoringError) as error:
                    editor.call("apply", proposal_id=proposal["proposal_id"], **request)
                result = error.value.details
            else:
                result = editor.call("apply", proposal_id=proposal["proposal_id"], **request)
        report = result["validation"]
        assert report["spec"] == "PA-1" and report["revision"] == sha256(candidate).hexdigest()
        assert report["writes"] is (case != "erased")
        assert (root / path).read_bytes() == (initial if case == "erased" else candidate)
        if code:
            issue = next(d for d in report["diagnostics"] if d["code"] == code)
            assert issue["source"]["line"] == line
            if case in ("shadow", "unhandled"):
                assert [item["line"] for item in issue["related"]] == ([2] if case == "shadow" else [3, 4, 5])
            if case != "erased":
                assert report["status"] == "draft-with-errors"
        else:
            assert report["syntax_validation"] == "passed"

    drafts = root / "drafts"
    if case == "erased":
        # Simulate an external edit, not an approved save. The packer must re-read it.
        (root / path).write_bytes(candidate)
    checked = inspect_source(drafts, drafts=True)
    built = build_candidate(drafts, tmp_path / "service.pack", drafts=True)
    output = tmp_path / "cli.pack"
    proc = subprocess.run([*python, "tools.n01.pack", drafts, output, "--drafts", "--native-rules"],
                          stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", timeout=30)
    if code:
        for stage in (checked, built):
            assert any(d["code"] == code for d in stage["diagnostics"]), stage
        assert built["status"] == "blocked" and not (tmp_path / "service.pack").exists()
        assert proc.returncode == 2 and not output.exists()
        assert "N01: pack failed:" in proc.stderr and code in proc.stderr and f"demo.story:{line}" in proc.stderr
    else:
        assert checked["status"] == built["status"] == "generated", (checked, built)
        assert proc.returncode == 0, proc.stderr
        assert output.read_bytes() == (tmp_path / "service.pack").read_bytes() != b""
        if case == "validIndex":
            from tools.n01.batch import Profile, Session
            bound = Session().build(drafts, Profile.native_rules(), drafts=True, native=True)
            assert "TALENT:TARGET:7" in bound.draft("demo.story")


class EditorServiceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name) / "author"
        self.editor = EditorService.create_project(self.root)

    def tearDown(self):
        self.temp.cleanup()

    def error(self, code, operation, **args):
        with self.assertRaises(AuthoringError) as caught:
            self.editor.call(operation, **args)
        self.assertEqual(caught.exception.code, code)

    def test_project_independent_and_explicit_authorization(self):
        existing = Path(self.temp.name) / "existing"
        existing.mkdir()
        (existing / "one.erb").write_text("PRINTL Garden", encoding="utf-8")
        with self.assertRaises(AuthoringError):
            EditorService.create_project(existing)
        with self.assertRaises(AuthoringError):
            EditorService(existing, writable=True)
        reader = EditorService(existing)
        self.assertEqual(reader.call("read", path="one.erb")["text"], "PRINTL Garden")
        with self.assertRaises(AuthoringError):
            reader.call("create_document", path="new.story", text="new")
        self.assertTrue(EditorService(self.root, writable=True).call("status")["writable"])
        self.assertFalse(EditorService(self.root).call("status")["writable"])

    def test_create_list_and_no_clobber(self):
        story = self.editor.call("create_document", path="story/one.story", text="场景 GARDEN\n说 早上好")
        manifest = self.editor.call("create_document", path="mods/demo/manifest.json", text="{}")
        self.assertEqual(manifest["kind"], "mod_manifest")
        files = self.editor.call("list_documents")["files"]
        self.assertEqual({item["path"] for item in files}, {"story/one.story", "mods/demo/manifest.json"})
        self.assertEqual(self.editor.call("read", path=story["path"])["revision"], story["revision"])
        self.error("exists", "create_document", path=story["path"], text="bad")
        self.assertIn("早上好", self.editor.call("read", path=story["path"])["text"])

    def test_path_and_scope_rejection(self):
        for path in ("../escape.story", ".git/x.json", ".eratw-next/x.json", "foo.exe", "exports/x.json"):
            with self.subTest(path=path):
                self.error("path", "create_document", path=path, text="bad")

    def test_revision_identity_and_restore(self):
        path = "story/one.story"
        before = self.editor.call("create_document", path=path, text="说 Garden")
        start = len("说 ".encode("utf-8"))
        body = {"path": path, "expected_revision": before["revision"],
                "edits": [{"start": start, "end": start + 6, "expected": "Garden", "replacement": "庭院"}]}
        proposal = self.editor.call("propose", **body)
        self.assertFalse(proposal["writes"])
        self.assertEqual(self.editor.call("read", path=path)["revision"], before["revision"])
        self.error("conflict", "apply", **body, proposal_id="wrong")
        applied = self.editor.call("apply", **body, proposal_id=proposal["proposal_id"])
        self.assertEqual(applied["revision"], proposal["after_revision"])
        self.error("conflict", "apply", **body, proposal_id=proposal["proposal_id"])
        restored = self.editor.call("restore", path=path, expected_revision=applied["revision"],
                                    backup_revision=before["revision"])
        self.assertEqual(restored["revision"], before["revision"])

    def test_legacy_noop_bom_preserved(self):
        raw = b"\xef\xbb\xbf@GARDEN\r\nPRINTL neutral\r\n"
        (self.root / "source.erb").write_bytes(raw)
        doc = self.editor.call("read", path="source.erb")
        body = {"path": doc["path"], "expected_revision": doc["revision"], "edits": []}
        proposal = self.editor.call("propose", **body)
        result = self.editor.call("apply", **body, proposal_id=proposal["proposal_id"])
        self.assertFalse(result["changed"])
        self.assertEqual((self.root / "source.erb").read_bytes(), raw)

    def test_export_draft_not_runtime(self):
        path = "mods/demo/manifest.json"
        row = self.editor.call("create_document", path=path, text="{}")
        args = {"files": {path: row["revision"]}, "output": "exports/demo.zip",
                "author": "Neutral", "license": "MIT", "baseline": "neutral-fixture"}
        result = self.editor.call("export", **args)
        self.assertFalse(result["runtime_ready"])
        with zipfile.ZipFile(result["path"]) as archive:
            self.assertEqual(set(archive.namelist()), {"manifest.json", path})
        self.error("exists", "export", **args)
        self.error("path", "export", **{**args, "output": "../outside.zip"})

    def test_removed_marker_revokes_current_write_scope(self):
        (self.root / ".eratw-next" / "editor-project.json").unlink()
        self.assertFalse(self.editor.call("status")["writable"])
        self.error("read_only", "create_document", path="new.story", text="new")

    def test_selected_import_and_declared_mod_export(self):
        raw = b"\xef\xbb\xbf@GARDEN\r\nPRINTL neutral\r\n"
        text = base64.b64encode(raw).decode("ascii")
        self.editor.call("import_document", path="source/garden.erb", content_base64=text,
                         expected_revision=sha256(raw).hexdigest())
        self.assertEqual((self.root / "source/garden.erb").read_bytes(), raw)
        self.error("conflict", "import_document", path="source/other.erb",
                   content_base64=text, expected_revision="wrong")
        package = "mods/demo"
        image = b"original-image-fixture-not-decode-proof"
        self.editor.call("create_resource", path=package + "/art.png",
                         content_base64=base64.b64encode(image).decode("ascii"))
        self.editor.call("create_document", path=package + "/manifest.json",
                         text=json.dumps({"kind": "resource", "entry": {"path": "art.png"}}))
        self.editor.call("create_document", path=package + "/unrelated.story", text="draft")
        selected = self.editor.call("inspect_mod_files", package=package)
        self.assertEqual(set(selected["files"]), {package + "/manifest.json", package + "/art.png"})
        result = self.editor.call("export_mod", package=package, output="exports/demo",
                                  expected_revisions=selected["files"])
        self.assertFalse(result["runtime_ready"])
        dest = Path(result["output"])
        self.assertEqual({p.name for p in dest.iterdir()}, {"manifest.json", "art.png"})
        self.assertEqual((dest / "art.png").read_bytes(), image)
        self.error("exists", "export_mod", package=package, output="exports/demo",
                   expected_revisions=selected["files"])
