import argparse
import hashlib
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from tools.ai.author_batch import add_author_batch, author_batch, load
from tools.ai.budget import Limits, SharedBudget
from tools.ai.context import canonical, parse_json
from tools.ai.library import verify_draft
from tools.ai.providers import Provider, ProviderFailure
from tools.content.catalog import build


class AuthorBatchTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.out = self.root / "drafts"
        game = self.root / "game"
        (game / "ERB").mkdir(parents=True)
        (game / "CSV").mkdir()
        (game / "CSV/GameBase.csv").write_text("コード,1\n", encoding="utf-8")
        self.source = game / "ERB/MAIN.ERB"
        self.original = b"@TEA\nPRINTL\nWAIT\nRETURN\n"
        self.source.write_bytes(self.original)
        build(game, self.root / "catalog.sqlite", {})
        self.profile = {"namespace": "tea", "slot": {"path": "ERB/MAIN.ERB", "function": "TEA",
                        "revision": hashlib.sha256(self.original).hexdigest(), "coverage": "empty",
                        "bake": True, "reuse_keys": ["branch"], "cues": ["smile"]}}
        self.write("profile.json", self.profile)
        self.write("frame.json", {"SessionId": "local-only", "DecisionId": "wait-1", "RequestId": 2,
                   "Revision": 3, "SourceFile": "ERB/MAIN.ERB", "SourceLine": 3, "FunctionName": "TEA",
                   "Ended": False, "Error": None, "World": {"Values": [
                       {"Key": "branch", "Available": True, "Value": 2}]}})
        self.write("text.json", {"text": "茶香正浓。", "cues": []})
        self.job = {"id": "tea", "profile": "profile.json", "frame": "frame.json", "prepared": "text.json"}
        self.parser = argparse.ArgumentParser()
        add_author_batch(self.parser.add_subparsers())

    def write(self, name, value):
        file = self.root / name
        file.write_text(canonical(value), encoding="utf-8")
        return str(file)

    def batch(self, *options):
        args = self.parser.parse_args(["author-batch", "--database", str(self.root / "catalog.sqlite"),
            "--out", str(self.out), "--jobs", self.write("jobs.json", [self.job]), *options])
        result, = author_batch(args)
        return result

    def test_offline_revision_keeps_reviewed_parent_and_binding(self):
        first = self.batch()
        original = self.out / first["artifact"]
        before = original.read_bytes()
        edit = self.write("edit.json", {"text": "茶香轻轻散开。", "cues": ["smile"]})
        revised = self.batch("--revise", "tea", "--reviewed-id", first["draft_id"], "--replacement", edit)
        draft = load(self.out / revised["artifact"])
        verify_draft(draft)
        self.assertEqual((draft["kind"], draft["key"], draft["output"]), ("baked", first["key"], load(Path(edit))))
        self.assertEqual(original.read_bytes(), before)
        self.assertFalse((self.out / (draft["key"] + ".json")).exists())
        self.assertEqual(self.source.read_bytes(), self.original)

    def test_intentional_silence_is_protected_even_with_prepared_text(self):
        self.profile["slot"]["coverage"] = "silent"
        self.write("profile.json", self.profile)
        self.assertEqual(self.batch()["error"], "protected_slot")
        self.assertFalse(self.out.exists())

    def test_transport_failure_retains_shared_reservation_without_retry(self):
        del self.job["prepared"]
        ledger = self.root / "budget.sqlite"
        SharedBudget(ledger, "test").configure(Limits(max_calls=1), expected_revision=0)
        config = self.write("provider.json", {"model": "test", "endpoint": "https://example.invalid/test"})
        with patch.object(Provider, "generate", side_effect=ProviderFailure("transport")) as generate:
            result = self.batch("--network", "--provider", config, "--budget-database", str(ledger),
                                "--budget-account", "test")
        generate.assert_called_once()
        prompt, _ = generate.call_args.args
        self.assertEqual(parse_json(prompt[2]), {"task": "authoring", "observation": {"branch": 2}})
        self.assertNotIn("local-only", canonical(prompt))
        self.assertEqual((result["error"], result["billing_state"]), ("transport", "unknown"))
        self.assertFalse(self.out.exists())

    def test_compact_expand_reuses_pending_draft_and_original_profile(self):
        from contextlib import closing
        from tools.ai.context import Context, Slot
        from tools.ai.library import approve, lookup
        from tools.content.catalog import Catalog

        del self.job["prepared"]
        self.job["operation"] = "expand"
        self.profile["slot"].update(coverage="authored", references=[[1, 4]])
        self.profile["character_notes"] = "语气轻柔。"
        self.write("profile.json", self.profile)
        ledger = self.root / "budget.sqlite"
        SharedBudget(ledger, "test").configure(Limits(max_calls=1), expected_revision=0)
        config = self.write("provider.json", {"model": "test", "endpoint": "https://example.invalid/test"})
        options = ("--network", "--provider", config, "--budget-database", str(ledger), "--budget-account", "test")
        output = {"text": "茶香轻轻散开。", "cues": ["smile"]}
        with patch.object(Provider, "generate", return_value=(output, {"input": 500, "output": 20})) as generate:
            first = self.batch(*options)
            cached = self.batch(*options)
        generate.assert_called_once()
        prompt, _ = generate.call_args.args
        stable = parse_json(prompt[1])
        self.assertEqual((stable["operation"], stable["character_notes"], stable["cues"]),
                         ("expand", "语气轻柔。", ["smile"]))
        self.assertEqual(stable["references"], [{"start": 1, "end": 4, "text": "TEA"}])
        self.assertEqual(parse_json(prompt[2]), {"task": "authoring", "observation": {"branch": 2}})
        self.assertNotIn("local-only", canonical(prompt))
        self.assertNotIn("PRINTL", canonical(prompt))
        self.assertNotIn("ERB/MAIN.ERB", canonical(prompt))
        self.assertEqual((first["status"], first["billing_state"]), ("draft", "settled"))
        self.assertEqual((cached["status"], cached["artifact"]), ("cached", first["artifact"]))
        self.assertNotIn("reservation", cached)
        with closing(Catalog(self.root / "catalog.sqlite")) as catalog:
            context = Context.capture(catalog, load(self.root / "frame.json"), Slot(**self.profile["slot"]),
                                      namespace="tea", character_notes=self.profile["character_notes"])
        self.assertIsNone(lookup(context, self.out))
        library = self.root / "approved"
        approve(load(self.out / first["artifact"]), first["draft_id"], library)
        self.assertEqual(lookup(context, library), output)
        self.assertEqual(self.source.read_bytes(), self.original)

    def test_compact_rewrite_requires_references_and_never_caches_revisions(self):
        self.job["operation"] = "rewrite"
        self.profile["slot"]["coverage"] = "authored"
        self.write("profile.json", self.profile)
        self.assertEqual(self.batch()["error"], "protected_slot")
        self.profile["slot"]["references"] = [[1, 4]]
        self.write("profile.json", self.profile)
        first = self.batch()
        edit = self.write("edit.json", {"text": "茶香渐浓。", "cues": ["smile"]})
        revised = self.batch("--revise", "tea", "--reviewed-id", first["draft_id"], "--replacement", edit)
        self.assertEqual((revised["status"], revised["revises"]), ("draft", first["draft_id"]))
        self.assertNotEqual(first["draft_id"], revised["draft_id"])
        self.assertEqual(self.batch()["error"], "conflict")

    def test_compact_utf8_request_limit_precedes_reservation(self):
        del self.job["prepared"]
        self.job["operation"] = "rewrite"
        self.profile["slot"].update(coverage="sparse", references=[[1, 4]])
        self.profile["character_notes"] = "茶" * 6500
        self.write("profile.json", self.profile)
        ledger = self.root / "budget.sqlite"
        SharedBudget(ledger, "test").configure(Limits(max_calls=1), expected_revision=0)
        config = self.write("provider.json", {"model": "test", "endpoint": "https://example.invalid/test"})
        with patch.object(Provider, "generate") as generate:
            result = self.batch("--network", "--provider", config, "--budget-database", str(ledger),
                                "--budget-account", "test")
        generate.assert_not_called()
        self.assertEqual(result["error"], "input_budget")
        self.assertNotIn("reservation", result)
        self.assertFalse(self.out.exists())
