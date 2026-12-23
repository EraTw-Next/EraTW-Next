"""Synthetic MCP sessions through the shared editor service; no live game."""
from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService
from tools.authoring.editor_translation import build_candidate
from tools.authoring.editor_mcp import EditorServer, EditorTools


class EditorMcpTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.project = self.root / "author"
        self.service = EditorService.create_project(self.project)

    def server(self, writable=True, **config):
        service = self.service if writable else EditorService(self.project)
        server = EditorServer(EditorTools(service, **config))
        result = server.handle({"jsonrpc": "2.0", "id": 1, "method": "initialize",
            "params": {"protocolVersion": "2025-06-18", "clientInfo": {}, "capabilities": {}}})
        self.assertEqual(result["result"]["serverInfo"]["name"], "eratw-author-editor")
        server.handle({"jsonrpc": "2.0", "method": "notifications/initialized"})
        return server

    def call(self, server, name, **arguments):
        response = server.handle({"jsonrpc": "2.0", "id": 2, "method": "tools/call",
                                  "params": {"name": name, "arguments": arguments}})
        if "error" in response:
            return response["error"]
        result = response["result"]
        if result["isError"]:
            return json.loads(result["content"][0]["text"])
        return result["structuredContent"]

    def test_read_only_tools_hide_write_and_game_controls(self):
        server = self.server(writable=False)
        listing = server.handle({"jsonrpc": "2.0", "method": "tools/list", "id": 2,
                                 "params": {}})
        names = {tool["name"] for tool in listing["result"]["tools"]}
        self.assertIn("propose", names)
        self.assertFalse({"create_document", "apply", "export", "build_candidate", "native_input"} & names)
        self.assertEqual(self.call(server, "apply")["code"], -32602)
        self.assertFalse(self.call(server, "status")["writable"])

    def test_real_edit_and_stale_proposal(self):
        server = self.server()
        created = self.call(server, "create_document", path="story/garden.story", text="Hello")
        revision = created["revision"]
        args = dict(path="story/garden.story", expected_revision=revision,
                    edits=[dict(start=0, end=5, expected="Hello", replacement="Welcome")])
        proposal = self.call(server, "propose", **args)
        self.assertFalse(proposal["writes"])
        self.assertEqual(self.call(server, "read", path=args["path"])["text"], "Hello")
        applied = self.call(server, "apply", proposal_id=proposal["proposal_id"], **args)
        self.assertTrue(applied["writes"], applied)
        self.assertEqual(self.call(server, "read", path=args["path"])["text"], "Welcome")
        stale = self.call(server, "apply", proposal_id=proposal["proposal_id"], **args)
        self.assertEqual(stale["code"], "conflict")

    def test_author_draft_export_and_path_scope(self):
        server = self.server()
        created = self.call(server, "create_document", path="story/garden.story", text="Hello")
        files = {created["path"]: created["revision"]}
        args = dict(files=files, author="Demo", license="MIT", baseline="demo")
        export = self.call(server, "export", output="exports/draft.zip", **args)
        self.assertEqual(export["kind"], "authoring-draft")
        self.assertFalse(export["runtime_ready"])
        bad = self.call(server, "export", output="../outside.zip", **args)
        self.assertEqual(bad["code"], "path")
        path = self.call(server, "read", path="../outside")
        self.assertEqual(path["code"], "path")

    def test_readonly_source_config_cannot_be_replaced(self):
        source = self.root / "original"
        source.mkdir()
        raw = b"@Garden\nPRINTL hello\n"
        (source / "garden.erb").write_bytes(raw)
        server = self.server(source=source)
        candidate = self.call(server, "translate", path="garden.erb")
        self.assertEqual(candidate["status"], "generated", candidate)
        self.assertEqual(candidate["source_revision"], sha256(raw).hexdigest())
        self.assertEqual(candidate["behavior"], "unverified")
        scoped = self.call(server, "translate", path="garden.erb", source="other")
        self.assertEqual(scoped["code"], "request")
        self.assertEqual((source / "garden.erb").read_bytes(), raw)
        with self.assertRaises(AuthoringError):
            EditorTools(self.service, source=self.project)

    def test_fixed_source_member_import_preserves_bytes_and_revision(self):
        source = self.root / "original"
        source.mkdir()
        original = b"@Garden\r\nPRINTL " + bytes((0x82, 0xA0)) + b"\r\n"
        (source / "garden.erb").write_bytes(original)
        server = self.server(source=source)
        listed = self.call(server, "list_source_members")
        item = next(x for x in listed["files"] if x["path"] == "garden.erb")
        revision = item["revision"]
        self.assertEqual(revision, sha256(original).hexdigest())
        stale = self.call(server, "import_document", source_path="garden.erb", path="legacy/other.erb",
                          expected_revision="0" * 64)
        self.assertEqual(stale["code"], "conflict")
        imported = self.call(server, "import_document", source_path="garden.erb", path="legacy/garden.erb",
                             expected_revision=revision)
        self.assertEqual(imported["revision"], revision, imported)
        self.assertEqual((self.project / "legacy/garden.erb").read_bytes(), original)
        mismatch = self.call(server, "import_document", source_path="garden.erb", path="legacy/garden.story",
                             expected_revision=revision)
        self.assertEqual(mismatch["code"], "path")
        escape = self.call(server, "import_document", source_path="../outside.erb", path="legacy/outside.erb",
                           expected_revision=revision)
        self.assertEqual(escape["code"], "path")

    def test_mod_resource_export_is_separate_from_draft(self):
        server = self.server()
        manifest = dict(schema=1, id="demo.garden", name="Garden", version="1", kind="resource",
                        save_binding="none", requires={}, conflicts=[], load_after=[],
                        capabilities=["resource.background"], entry={"target": "title", "path": "garden.png"})
        self.call(server, "create_document", path="mod/manifest.json", text=json.dumps(manifest))
        image = ("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a"
                 "6R8AAAAASUVORK5CYII=")
        created = self.call(server, "create_resource", path="mod/garden.png", content_base64=image)
        self.assertTrue(created.get("revision"), created)
        inspected = self.call(server, "inspect_mod_files", package="mod")
        self.assertEqual(set(inspected["files"]), {"mod/manifest.json", "mod/garden.png"})
        result = self.call(server, "export_mod", package="mod", output="exports/mod",
                           expected_revisions=inspected["files"])
        self.assertTrue((self.project / "exports/mod/garden.png").is_file(), result)
        self.assertTrue((self.project / "exports/mod/manifest.json").is_file(), result)
        readonly = self.server(writable=False)
        self.assertEqual(self.call(readonly, "export_mod")["code"], -32602)

    def test_validate_mod_accepts_only_explicit_project_relative_peers(self):
        server = self.server()
        manifest = dict(schema=1, id="demo.garden", name="Garden", version="1", kind="resource",
                        save_binding="none", requires={"demo.peer": "1"}, conflicts=[], load_after=[],
                        capabilities=["resource.table"], entry={"path": "notes.csv"})
        self.call(server, "create_document", path="mod/manifest.json", text=json.dumps(manifest))
        manifest.update(id="demo.peer", requires={})
        self.call(server, "create_document", path="peer/manifest.json", text=json.dumps(manifest))
        result = self.call(server, "validate_mod", package="mod", community_packages=["peer"])
        self.assertEqual(result["status"], "host_not_checked", result)
        unsafe = self.call(server, "validate_mod", package="mod", community_packages=["../peer"])
        self.assertEqual(unsafe["status"], "blocked")
        injected = self.call(server, "validate_mod", package="mod", project_root="elsewhere")
        self.assertEqual(injected["code"], "request")

    def test_candidate_and_profile_are_detached_outputs(self):
        source = self.root / "original"
        source.mkdir()
        raw = (b"@SYSTEM_TITLE\nCALL OPTION\nBEGIN FIRST\n"
               b"@EVENTFIRST\nPRINTL original\n"
               b"@OPTION\nINPUT\nSELECTCASE RESULT\nCASE 91\nCALL OPTION_DLC\n"
               b"CASEELSE\nPRINTL other\nENDSELECT\n@OPTION_DLC\nPRINTL native\n")
        (source / "main.erb").write_bytes(raw)
        base = self.root / "base.json"
        self.assertEqual(build_candidate(source, base)["status"], "generated")
        server = self.server(source=source, base=base)
        self.call(server, "create_document", path="story/main.erb", text="@SYSTEM_TITLE\nPRINTL welcome\n")
        compiled = self.call(server, "build_candidate", input="story", mode="erb",
                             output="exports/candidate.json")
        self.assertEqual(compiled["status"], "generated", compiled)
        self.assertEqual(compiled["behavior"], "unverified")
        manifest = dict(schema=1, id="demo.garden", name="Garden", version="1", kind="rules",
                        save_binding="required", requires={}, conflicts=[], load_after=[],
                        capabilities=["rules.lifecycle"], entry={"lifecycle": {"EVENTFIRST": "MOD_GARDEN"}})
        self.call(server, "create_document", path="mod/manifest.json", text=json.dumps(manifest))
        self.call(server, "create_document", path="mod/rules.erb", text="@MOD_GARDEN\nPRINTL garden\n")
        checked = self.call(server, "validate_mod", package="mod")
        self.assertEqual(checked["status"], "syntax_checked", checked)
        rules = self.call(server, "build_rule_profile", packages=["mod"], output="exports/profile")
        self.assertEqual(rules["status"], "generated", rules)
        self.assertEqual(rules["proof"]["player_approval"], "not_granted")
        self.assertTrue((self.project / "exports/profile/receipt.json").is_file())
        self.assertEqual((source / "main.erb").read_bytes(), raw)


def test_confirmed_text_diff(tmp_path, monkeypatch):
    import pytest

    source = tmp_path / "source"
    source.mkdir()
    original = "场景 SYSTEM_TITLE\n说 A\n说 B\n返回 0\n".encode()
    (source / "demo.story").write_bytes(original)
    root = tmp_path / "author"
    editor = EditorService.create_project(root)
    tools = EditorTools(editor, source=source)
    path = "drafts/demo.story"
    target = root / path
    revision = sha256(original).hexdigest()
    tools.call("import_document", dict(path=path, source_path="demo.story", expected_revision=revision))
    before_pack = tmp_path / "original.pack"
    assert build_candidate(target.parent, before_pack, drafts=True)["status"] == "generated"
    previous = before_pack.read_bytes()
    start = original.index(b"B")
    change = dict(path=path, expected_revision=revision, edits=[
        dict(start=start, end=start + 1, expected="B", replacement="C")])
    change["proposal_id"] = tools.call("propose", change)["proposal_id"]
    with pytest.raises(AuthoringError) as refused:
        tools.call("apply", change)
    assert refused.value.code == "APPROVAL_REQUIRED"
    assert any(d["code"] == "SLOT_CHANGED" for d in refused.value.details["validation"]["diagnostics"])
    assert target.read_bytes() == original and before_pack.read_bytes() == previous

    # Only the local editor owns this callback. No request can supply it.
    corrected = original.replace(b"B", b"C")
    def confirm(review):
        assert review["project"] == str(editor.root) and review["path"] == path
        assert review["before_sha256"] == revision and review["after_sha256"] == sha256(corrected).hexdigest()
        assert "-说 B" in review["diff"] and "+说 C" in review["diff"]
        slot, = review["slots"]
        assert slot["before"]["line"] == 3 and slot["after"]["raw"] == "说 C\n"
        return True

    monkeypatch.setattr(editor.workspace, "confirm", confirm)
    assert editor.call("apply", **change)["writes"] is True
    assert target.read_bytes() == corrected

    concurrent = corrected.replace(b"C", b"D")
    def concurrent_edit(review):
        assert review["before_sha256"] == sha256(corrected).hexdigest()
        target.write_bytes(concurrent)
        return True

    monkeypatch.setattr(editor.workspace, "confirm", concurrent_edit)
    edit = dict(path=path, expected_revision=sha256(corrected).hexdigest(), edits=[
        dict(start=start, end=start + 1, expected="C", replacement="E")])
    proposal = editor.call("propose", **edit)
    with pytest.raises(AuthoringError) as conflict:
        editor.call("apply", **edit, proposal_id=proposal["proposal_id"])
    assert conflict.value.code == "WRITE_CONFLICT"
    assert target.read_bytes() == concurrent and before_pack.read_bytes() == previous
    assert (source / "demo.story").read_bytes() == original


if __name__ == "__main__":
    unittest.main()
