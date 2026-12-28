"""Neutral fixtures for the isolated author tab. No player data or active project."""
import os
import tempfile
from unittest.mock import patch
import unittest
from pathlib import Path

from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService
from tools.authoring.workbench_bridge import Workbench


class AuthorBridgeTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "author"
        service = EditorService.create_project(self.root)
        self.path = "花园/草稿.story"
        self.source = self.root / self.path
        self.raw = b"\xef\xbb\xbf" + "场景 GARDEN\r\n说 春🙂\n返回 0\r\n".encode()
        self.source.parent.mkdir()
        self.source.write_bytes(self.raw)
        service.call("create_document", path="note.json", text="{}")
        self.bridge = Workbench(self.root, writable=True)
        self.doc = self.bridge.call({"action": "open", "path": self.path})

    def send(self, action, text, **kwargs):
        return self.bridge.call(dict(action=action, path=self.path, revision=self.doc["revision"],
                                     text=text, root=kwargs.pop("root", self.doc["root"]), **kwargs))

    def test_project_tree_outline_and_preview(self):
        project = self.bridge.call({"action": "list"})
        self.assertEqual(project["files"], [self.path])
        self.assertTrue(project["writable"])
        self.assertEqual(self.doc["text"], "场景 GARDEN\n说 春🙂\n返回 0\n")
        self.assertEqual(self.doc["analysis"]["scenes"], [{"line": 1, "name": "GARDEN"}])
        self.assertEqual(self.doc["analysis"]["preview"], "春🙂")

    def test_w1_live_diagnostics_leave_disk_unchanged(self):
        for body, code, line in [
            ("若式 FLAG:1 >= 1\n说 春\n另若式 FLAG:1 >= 2\n说 夏\n结束", "branch-shadowed", 4),
            ("若式 FLGA:1 == 1\n说 春\n结束", "expression-symbol", 2),
            ("若式 FLAG:1 == 1\n说 春", "unclosed-if", 2),
            ("调用 MISSING", "unresolved-call", 2),
        ]:
            with self.subTest(code=code):
                review = self.send("review", f"场景 GARDEN\n{body}\n返回 0\n")
                self.assertIn((code, line), [(d["code"], d["line"]) for d in review["diagnostics"]])
                self.assertEqual(self.source.read_bytes(), self.raw)

    def test_reviewed_save_preserves_bytes_and_mixed_eol(self):
        original = self.doc["text"]
        unchanged = self.send("review", original)
        self.assertEqual(unchanged["diff"], "")
        self.send("apply", original, proposal=unchanged["proposal"])
        self.assertEqual(self.source.read_bytes(), self.raw)
        updated = original.replace("春", "秋")
        review = self.send("review", updated)
        self.assertIn("秋", review["diff"])
        with self.assertRaises(AuthoringError):
            self.send("apply", updated.replace("秋", "冬"), proposal=review["proposal"])
        saved = self.send("apply", updated, proposal=review["proposal"])
        self.assertEqual(self.source.read_bytes(), self.raw.replace("春".encode(), "秋".encode()))
        self.assertNotEqual(saved["revision"], self.doc["revision"])
        self.assertEqual(saved["text"], updated)
        self.assertEqual(saved["analysis"]["preview"], "秋🙂")

    def test_session_root_identifies_target_and_rejects_other_project(self):
        other = self.root.parent / "other"
        EditorService.create_project(other)
        candidate = other / self.path
        candidate.parent.mkdir()
        candidate.write_bytes(self.raw)
        self.assertEqual(self.doc.get("root"), str(self.root.resolve()))
        updated = self.doc["text"].replace("春", "秋")
        with self.assertRaises(AuthoringError):
            self.bridge.call(dict(action="review", path=self.path, revision=self.doc["revision"], text=updated))
        with self.assertRaises(AuthoringError):
            self.send("review", updated, root=str(other))
        proposal = self.send("review", updated, root=self.doc["root"])["proposal"]
        with self.assertRaises(AuthoringError):
            self.send("apply", updated, proposal=proposal, root=str(other))
        self.assertEqual(self.source.read_bytes(), self.raw)
        self.assertEqual(candidate.read_bytes(), self.raw)

    def test_stale_revision_does_not_overwrite_external_edit(self):
        updated = self.doc["text"].replace("春", "秋")
        review = self.send("review", updated)
        external = self.raw.replace("春".encode(), "冬".encode())
        self.source.write_bytes(external)
        with self.assertRaises(AuthoringError):
            self.send("apply", updated, proposal=review["proposal"])
        self.assertEqual(self.source.read_bytes(), external)

    @staticmethod
    def link_folder(target, link):
        if os.name == "nt":
            # A junction needs no Developer Mode or administrator rights.
            import _winapi
            _winapi.CreateJunction(str(target), str(link))
        else:
            link.symlink_to(target, target_is_directory=True)

    def test_source_ancestor_descendant_and_named_reference_blocked(self):
        with patch.dict(os.environ, {"PA_SOURCE": str(self.root)}):
            for candidate in [self.root, self.root.parent, self.source.parent]:
                with self.subTest(candidate=candidate), self.assertRaises(AuthoringError):
                    Workbench(candidate, writable=True)
        reference = self.root / "nested/eraTW4.981-261127-SHISHASOSEI-ref"
        reference.mkdir(parents=True)
        for candidate in [self.root, reference.parent, reference]:
            with self.subTest(candidate=candidate), self.assertRaises(AuthoringError):
                Workbench(candidate, writable=True)
        self.assertEqual(self.source.read_bytes(), self.raw)

    def test_redirected_project_and_late_link_cannot_write(self):
        source = self.root.parent / "reference"
        source.mkdir()
        original = source / "never-touch.story"
        original.write_bytes(self.raw)
        link = self.root.parent / "alias"
        self.link_folder(source, link)
        with patch.dict(os.environ, {"PA_SOURCE": str(source)}):
            with self.assertRaises(AuthoringError):
                Workbench(link, writable=True)
            updated = self.doc["text"].replace("春", "秋")
            review = self.send("review", updated)
            self.link_folder(source, self.root / "late")
            with self.assertRaises(AuthoringError):
                Workbench(self.root, writable=True)
            with self.assertRaises(AuthoringError):
                self.send("apply", updated, proposal=review["proposal"])
        with patch.dict(os.environ, {"PA_SOURCE": str(link)}):
            with self.assertRaises(AuthoringError):
                Workbench(source, writable=True)
        self.assertEqual(original.read_bytes(), self.raw)
        self.assertEqual(self.source.read_bytes(), self.raw)
        self.assertEqual([p.name for p in source.iterdir()], [original.name])

    def test_scope_and_authorization(self):
        for action, path in [("open", "../x.story"), ("open", "note.json"), ("anything", self.path)]:
            with self.assertRaises(AuthoringError):
                self.bridge.call(dict(action=action, path=path))
        self.bridge = Workbench(self.root, writable=False)
        updated = self.doc["text"].replace("春", "秋")
        review = self.send("review", updated)
        with self.assertRaises(AuthoringError):
            self.send("apply", updated, proposal=review["proposal"])
        (self.root / ".eratw-next/editor-project.json").unlink()
        self.assertFalse(Workbench(self.root, writable=True).call({"action": "list"})["writable"])
        self.assertEqual(self.source.read_bytes(), self.raw)
