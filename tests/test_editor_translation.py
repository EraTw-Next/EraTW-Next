"""Small synthetic editor service tests; no private ERB or player runtime."""
from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from tools.authoring.editor_translation import (
    build_candidate, build_rule_profile, inspect_source, translate, validate_mod,
)
from tools.n01.batch import Build


class EditorTranslationTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.source = self.root / "author"
        self.source.mkdir()

    def write(self, name, data):
        file = self.source / name
        file.write_bytes(data)
        return file

    def package(self, kind="rules"):
        root = self.root / "mod"
        root.mkdir()
        common = dict(schema=1, id="demo.garden", name="Garden", version="1",
                      kind=kind, requires={}, conflicts=[], load_after=[])
        if kind == "rules":
            common.update(save_binding="required", capabilities=["rules.lifecycle"],
                          entry={"lifecycle": {"EVENTFIRST": "MOD_GARDEN"}})
            (root / "rules.erb").write_bytes(b"@MOD_GARDEN\nPRINTL garden\n")
        else:
            common.update(save_binding="none", capabilities=["resource.table"],
                          entry={"path": "plants.csv"})
            (root / "plants.csv").write_text("name,count\nrose,2", encoding="utf-8")
        (root / "manifest.json").write_text(json.dumps(common), encoding="utf-8")
        return root

    def test_translate_preserves_source_and_draft_compiles(self):
        raw = b"@SYSTEM_TITLE\nPRINTL hello\n"
        file = self.write("opening.erb", raw)
        result = translate(self.source, "opening.erb")
        self.assertEqual(result["status"], "generated", result)
        self.assertEqual(result["draft_status"], "generated", result)
        self.assertEqual(result["source_revision"], sha256(raw).hexdigest())
        self.assertEqual(result["behavior"], "unverified")
        self.assertEqual(file.read_bytes(), raw)
        draft_root = self.root / "story"
        draft_root.mkdir()
        (draft_root / "opening.story").write_text(result["candidate_text"], encoding="utf-8")
        build = build_candidate(draft_root, self.root / "native.json", drafts=True)
        self.assertEqual(build["status"], "generated", build)
        self.assertEqual(build["behavior"], "unverified")
        self.assertNotEqual(build["input_id"], result["input_id"])

    def test_blocked_diagnostic_keeps_byte_range_and_no_candidate(self):
        raw = b"@Garden\nPRINTL hello\nUNKNOWN\n"
        self.write("garden.erb", raw)
        report = inspect_source(self.source)
        self.assertEqual(report["status"], "blocked")
        result = translate(self.source, "garden.erb")
        item = result["diagnostics"][0]
        self.assertEqual(item["path"], "garden.erb")
        self.assertEqual(raw[item["start"]:item["stop"]], b"UNKNOWN")
        self.assertEqual(item["line"], 3)
        self.assertTrue(item["hint"])
        self.assertNotIn("candidate_text", result)
        self.assertEqual(result["draft_status"], "manual_required")

    def test_static_draft_failure_is_not_behavior_failure(self):
        self.write("garden.erb", b"@Garden\nPRINTL hello\n")
        with patch.object(Build, "draft", side_effect=ValueError("cannot round-trip draft")):
            result = translate(self.source, "garden.erb")
        self.assertEqual(result["status"], "generated", result)
        self.assertEqual(result["behavior"], "unverified")
        self.assertEqual(result["draft_status"], "manual_required")
        self.assertEqual(result["diagnostics"][0]["code"], "draft-roundtrip")

    def test_build_does_not_overwrite_or_misreport_mixed_input(self):
        self.write("title.erb", b"@SYSTEM_TITLE\nPRINTL hello\n")
        output = self.root / "native.json"
        output.write_bytes(b"existing")
        result = build_candidate(self.source, output)
        self.assertEqual(result["status"], "blocked")
        self.assertEqual(output.read_bytes(), b"existing")
        self.write("story.story", "invalid".encode())
        result = build_candidate(self.source, self.root / "other.json", drafts=True)
        self.assertEqual(result["status"], "blocked")
        self.assertFalse((self.root / "other.json").exists())

    def test_resource_mod_needs_real_host(self):
        root = self.package("resource")
        result = validate_mod(root)
        self.assertEqual(result["status"], "host_not_checked", result)
        self.assertEqual(result["proof"]["host"], "host_not_checked")

    def test_explicit_community_selection_is_scoped_and_not_fake_validated(self):
        candidate = self.package("resource")
        peer = self.root / "peer"
        peer.mkdir()
        (peer / "manifest.json").write_bytes((candidate / "manifest.json").read_bytes())
        selected = validate_mod(candidate, project_root=self.root, community_packages=["peer"])
        self.assertEqual(selected["status"], "host_not_checked", selected)
        escaped = validate_mod(candidate, project_root=self.root, community_packages=["../outside"])
        self.assertEqual(escaped["status"], "blocked")
        repeated = validate_mod(candidate, project_root=self.root, community_packages=["mod"])
        self.assertEqual(repeated["status"], "blocked")

    def test_rule_syntax_uses_existing_rule_parser(self):
        root = self.package()
        result = validate_mod(root)
        self.assertEqual(result["status"], "syntax_checked", result)
        self.assertEqual(result["proof"]["composition"], "not_checked")
        (root / "rules.erb").write_bytes(b"@MOD_GARDEN\nUNKNOWN\n")
        result = validate_mod(root)
        self.assertEqual(result["status"], "blocked")
        self.assertEqual(result["diagnostics"][0]["line"], 2)

    def test_rule_composition_preserves_base_and_publishes_receipt(self):
        self.write("main.erb", b"@SYSTEM_TITLE\nCALL OPTION\nBEGIN FIRST\n"
                              b"@EVENTFIRST\nPRINTL original\n"
                              b"@OPTION\nINPUT\nSELECTCASE RESULT\nCASE 91\nCALL OPTION_DLC\n"
                              b"CASEELSE\nPRINTL other\nENDSELECT\n@OPTION_DLC\nPRINTL native\n")
        base = self.root / "base.json"
        built = build_candidate(self.source, base)
        self.assertEqual(built["status"], "generated", built)
        base_bytes = base.read_bytes()
        package = self.package()
        output = self.root / "profile"
        result = build_rule_profile(self.source, base, [package], output)
        self.assertEqual(result["status"], "generated", result)
        self.assertEqual(result["proof"]["receipt_sha256"], sha256((output / "receipt.json").read_bytes()).hexdigest())
        self.assertEqual(result["proof"]["player_approval"], "not_granted")
        self.assertEqual(base.read_bytes(), base_bytes)
        self.assertEqual(result["behavior"], "unverified")


if __name__ == "__main__":
    unittest.main()
