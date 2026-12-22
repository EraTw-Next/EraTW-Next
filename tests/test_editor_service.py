"""Original author-project fixtures; no game data or runtime launch."""
import base64
from hashlib import sha256
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService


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
