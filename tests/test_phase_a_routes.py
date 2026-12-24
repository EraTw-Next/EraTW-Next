import hashlib
import json
import os
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from tools.n01.scan_routes import scan_author_slots, scan_routes
from tools.phase_a_e2e import MAX_BYTES, preflight


class PhaseARoutes(unittest.TestCase):
    def test_missing_route_fails_and_output_is_sorted(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "z.erb").write_text("z", encoding="utf-8")
            (root / "a.erb").write_text("a", encoding="utf-8")
            route_json = root / "routes.json"
            route_json.write_text(json.dumps({
                "format": "ETWKJ001",
                "routes": [
                    {"route": "z", "path": "z.erb"},
                    {"route": "missing", "path": "none.erb"},
                    {"route": "a", "path": "a.erb"},
                ]
            }), encoding="utf-8")
            result = scan_routes(root, route_json)
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual([item["route"] for item in result["present"]], ["a", "z"])
            self.assertEqual([item["route"] for item in result["missing"]], ["missing"])

    def test_duplicate_route_is_invalid(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            result = scan_routes(root, {"routes": [
                {"route": "same", "path": "a.erb"},
                {"route": "same", "path": "a.erb"},
            ]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual([item["reason"] for item in result["invalid"]],
                             ["duplicate-route", "duplicate-route"])

    def test_path_escape_is_invalid(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            result = scan_routes(root, {"routes": [
                {"route": "up", "path": "../outside.erb"},
                {"route": "absolute", "path": str(root.parent / "outside.erb")},
            ]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual({item["reason"] for item in result["invalid"]},
                             {"path-traversal", "path-outside-root"})

    def test_symlink_is_not_a_present_regular_file(self):
        with TemporaryDirectory() as folder, TemporaryDirectory() as outside:
            root = Path(folder)
            target = Path(outside) / "real.erb"
            target.write_text("real", encoding="utf-8")
            link = root / "link.erb"
            try:
                os.symlink(target, link)
            except OSError as exc:
                self.skipTest(f"symlink unavailable: {exc}")
            result = scan_routes(root, {"routes": [{"route": "link", "path": "link.erb"}]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual(result["invalid"][0]["reason"], "path-symlink")

    def test_preflight_accepts_matching_package_and_exact_size_ceiling(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            package = root / "candidate.etw"
            package.write_bytes(b"ETWKJ001\x00")
            digest = hashlib.sha256(package.read_bytes()).hexdigest()
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]},
                               package, digest, True, MAX_BYTES)
            self.assertEqual(result["status"], "PASS")
            self.assertFalse(result["write_performed"])

    def test_preflight_rejects_size_above_ceiling(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            package = root / "candidate.etw"
            package.write_bytes(b"ETWKJ001\x00")
            digest = hashlib.sha256(package.read_bytes()).hexdigest()
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]},
                               package, digest, True, MAX_BYTES + 1)
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual(result["checks"]["size"]["reason"], "total-size-over-limit")

    def test_missing_evidence_is_unverified_not_pass(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]})
            self.assertEqual(result["status"], "UNVERIFIED")
            self.assertEqual(result["claims"]["baseline"], "UNVERIFIED")
            self.assertEqual(result["claims"]["live_machine"], "UNVERIFIED")

    def test_w4_missing_author_body_is_explicit(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "ERB" / "author.erb"
            source.parent.mkdir()
            source.write_text("@EVENT\nPRINTFORM headless\n", encoding="utf-8")
            digest = hashlib.sha256(source.read_bytes()).hexdigest()
            (root / "sources.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end,actor,author,entry,status\n"
                f"F001,{source.relative_to(root).as_posix()},{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n",
                encoding="utf-8",
            )
            (root / "missing.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end\n",
                encoding="utf-8",
            )
            package = root / "package.json"
            package.write_text(json.dumps({"routes": [{
                "route": {"domain": "kojo", "actorNO": 1, "author": "A",
                          "eventClass": "event", "eventKey": "EVENT", "variant": ""},
                "target": {"block": 1, "node": 1},
            }]}), encoding="utf-8")
            inputs = root / "inputs.json"
            inputs.write_text(json.dumps({"slots": [{
                "domain": "kojo", "actorNO": 1, "author": "A", "slot": "slot",
                "menu_entry": "menu",
                "route": {"domain": "kojo", "actorNO": 1, "author": "A",
                          "eventClass": "event", "eventKey": "EVENT", "variant": ""},
                "source_path": "ERB/author.erb", "source_lines": [1, 2],
                "body_state": "empty", "public_dependencies": {"verified": True},
                "return_evidence": {"verified": True}, "cutout_evidence": {"verified": True},
            }]}), encoding="utf-8")
            result = scan_author_slots(package, root / "sources.csv", inputs)
            self.assertEqual(result["status"], "INPUT_INCOMPLETE")
            self.assertEqual(result["exit_code"], 2)
            self.assertEqual(result["summary"]["author_body_missing"], 1)
            self.assertEqual(result["slots"][0]["body_state"], "EMPTY_BODY")
            self.assertIn("AUTHOR_BODY_MISSING", result["slots"][0]["gaps"])

    def test_w4_duplicate_package_route_is_not_pass(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "author.erb"
            source.write_text("@EVENT\nbody\n", encoding="utf-8")
            digest = hashlib.sha256(source.read_bytes()).hexdigest()
            (root / "sources.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end,actor,author,entry,status\n"
                f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n",
                encoding="utf-8",
            )
            (root / "missing.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end\n",
                encoding="utf-8",
            )
            route = {"domain": "kojo", "actorNO": 1, "author": "A",
                     "eventClass": "event", "eventKey": "EVENT", "variant": ""}
            package = root / "package.json"
            package.write_text(json.dumps({"routes": [
                {"route": route, "target": {"block": 1, "node": 1}},
                {"route": route, "target": {"block": 1, "node": 2}},
            ]}), encoding="utf-8")
            inputs = root / "inputs.json"
            inputs.write_text(json.dumps({"slots": [{
                **route, "slot": "slot", "menu_entry": "menu",
                "source_path": "author.erb", "source_lines": [1, 2],
            }]}), encoding="utf-8")
            result = scan_author_slots(package, root / "sources.csv", inputs)
            self.assertEqual(result["status"], "INPUT_INCOMPLETE")
            self.assertEqual(result["exit_code"], 2)
            self.assertIn("duplicate-package-route", {item["reason"] for item in result["invalid"]})


def test_w4_missing_ledger_provenance_blocks_present_slot():
    with TemporaryDirectory() as folder:
        root = Path(folder)
        source = root / "author.erb"
        source.write_text("@EVENT\nbody\n", encoding="utf-8")
        digest = hashlib.sha256(source.read_bytes()).hexdigest()
        header = (
            "function_id,source_path,source_sha256,first_line,last_line,"
            "source_byte_start,source_byte_end,actor,author,entry,status\n"
        )
        row = f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n"
        (root / "sources.csv").write_text(header + row, encoding="utf-8")
        missing_header = (
            "function_id,source_path,source_sha256,first_line,last_line,"
            "source_byte_start,source_byte_end,actor,author,entry\n"
        )
        missing_row = f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot\n"
        (root / "missing.csv").write_text(missing_header + missing_row, encoding="utf-8")
        route = {
            "domain": "kojo", "actorNO": 1, "author": "A",
            "eventClass": "event", "eventKey": "EVENT", "variant": "",
        }
        package = root / "package.json"
        package.write_text(json.dumps({"routes": [{
            "route": route, "target": {"block": 1, "node": 1},
        }]}), encoding="utf-8")
        inputs = root / "inputs.json"
        inputs.write_text(json.dumps({"slots": [{
            **route, "slot": "slot", "menu_entry": "menu",
            "source_path": "author.erb", "source_lines": [1, 2],
            "body_state": "present",
            "body": {
                "text": "body", "author": "A", "route": route,
                "source": {"path": "author.erb", "lines": [1, 2]},
                "target": {"block": 1, "node": 1},
            },
            "public_dependencies": {"verified": True},
            "return_evidence": {"verified": True},
            "cutout_evidence": {"verified": True},
        }]}), encoding="utf-8")
        result = scan_author_slots(package, root / "sources.csv", inputs)
        assert result["slots"][0]["body_state"] == "PRESENT_BODY"
        assert result["slots"][0]["missing_ledger_provenance"] == ["F001"]
        assert "MISSING_SOURCE_UNVERIFIED" in result["slots"][0]["gaps"]
        assert result["present"] == []
        assert result["slots"][0]["first_gap"]["missing_ledger_provenance"] == ["F001"]


if __name__ == "__main__":
    unittest.main()
