"""Director contract only: no provider, native process or side effects."""
import unittest
from unittest.mock import patch

from tools.ai.context import Slot, live_guard, parse_json
from tools.ai.director import Director


class Recorder:
    def __init__(self, role):
        self.calls = []
        self.actor = {"Kind": role, "Key": "npc" if role == "npc" else None,
                      "Identity": "7" if role == "npc" else None, "Error": None}
        self.wait(1, day=1, recorded=0)

    def wait(self, number, *, day, recorded):
        actor = self.actor
        permit = {"Id": f"private-{number}", "Epoch": number, "Actor": actor, "SessionId": "session",
                  "DecisionId": f"decision-{number}", "Submitted": False, "Started": False}
        choices = [{"Label": "Greet", "Value": "0"}, {"Label": "Follow up", "Value": "1"},
                   {"Label": "Purchase", "Value": "2"}]
        facts = {"npc": 7, "day": day, "meeting_recorded": recorded, "private": "never forward"}
        self.frame = {
            "SessionId": "session", "LoadEpoch": 1, "DecisionId": permit["DecisionId"], "RequestId": number,
            "InputType": "IntValue", "TimeoutMs": 0, "Ended": False, "Error": None, "InputActor": actor,
            "SourceFile": "ERB/MAIN.ERB", "FunctionName": "SCENE", "SourceLine": 3, "Choices": choices,
            "InputControl": {"Owner": "agent", "Actor": actor, "Pending": False, "Permit": permit, "Epoch": number},
            "World": {"Values": [{"Key": k, "Available": True, "Value": v} for k, v in facts.items()]},
            "Region": {"Status": "observed", "Candidates": [
                {**c, "ChoiceIndex": i, "Kind": "command", "Unambiguous": True, "Availability": "advertised",
                 "Unknown": None} for i, c in enumerate(choices)]}}

    def _observe(self):
        return self.frame

    def step(self, slot, **kwargs):
        self.calls.append((slot, kwargs))
        return {"status": "queued", "effects": "pending", "native": {"private": True}}


def setup(role="npc"):
    runtime = Recorder(role)
    slot = Slot("ERB/MAIN.ERB", "SCENE", "a" * 64, actor=role, actor_key="npc" if role == "npc" else "")
    safe = {"cost": 0, "side_effects": False, "irreversible": False}
    config = {"target_key": "npc", "target": 7, "source_line": 3, "day_key": "day",
              "max_steps": 2, "ttl_seconds": 60, "actions": [
                  {**safe, "value": "0", "label": "Greet", "when": {"day": 1}},
                  {**safe, "value": "1", "label": "Follow up", "when": {"day": 2, "meeting_recorded": 1}}]}
    return runtime, slot, Director(runtime, slot, namespace="save-A", character_notes="Reserved", config=config)


class DirectorTests(unittest.TestCase):
    def test_npc_next_day_requires_native_fact_not_queue_ack(self):
        runtime, slot, director = setup()
        self.assertFalse(director.tick()["armed"])
        self.assertTrue(director.arm()["armed"])
        self.assertEqual(director.tick()["effects"], "pending")
        self.assertEqual(director.tick()["status"], "already_attempted")
        runtime.wait(2, day=2, recorded=0)
        self.assertEqual(director.tick()["status"], "no_eligible_choice")
        self.assertEqual(len(runtime.calls), 1)
        runtime.wait(3, day=2, recorded=1)
        runtime.frame["Region"] = None  # Native NPC story points need not have a map projection.
        self.assertEqual(director.tick()["status"], "queued")
        self.assertFalse(director.status()["armed"])
        self.assertEqual([kw["delegated_choices"] for _, kw in runtime.calls], [("0",), ("1",)])
        bound, kwargs = runtime.calls[-1]
        self.assertIs(bound, slot)
        self.assertIs(kwargs.pop("cancel"), director)
        self.assertTrue(director.is_set())  # Last step exhausted; late work cannot be adopted.
        self.assertEqual(parse_json(kwargs.pop("memory")), {"day": 2, "conditions": {"meeting_recorded": 1}})
        self.assertEqual(kwargs, {"namespace": "save-A", "character_notes": "Reserved", "action": True,
                                  "delegated_choices": ("1",), "expected_guard": live_guard(runtime.frame)})

    def test_player_wait_needs_endorsement_and_continuous_permits(self):
        runtime, _, director = setup("player")
        runtime.frame["Region"]["Candidates"][0]["Unknown"] = "cost-and-outcome-require-native-execution"
        director.arm()
        self.assertEqual(director.tick()["status"], "no_eligible_choice")
        runtime.wait(2, day=1, recorded=0)
        self.assertEqual(director.tick()["status"], "queued")
        self.assertNotIn("manual", runtime.calls[0][1])
        self.assertEqual(runtime.calls[0][1]["delegated_choices"], ("0",))
        runtime.frame["InputControl"].update(Owner="player", Permit=None)
        self.assertFalse(director.tick()["armed"])
        runtime.wait(3, day=1, recorded=0)
        self.assertFalse(director.tick()["armed"])
        self.assertEqual(len(runtime.calls), 1)

    def test_branch_and_local_expiry_end_authority(self):
        runtime, _, director = setup()
        director.arm()
        runtime.frame["LoadEpoch"] += 1
        self.assertEqual(director.tick()["status"], "branch_changed")
        runtime.wait(2, day=1, recorded=0)
        with patch("tools.ai.director.monotonic", return_value=100) as clock:
            self.assertTrue(director.arm()["armed"])
            clock.return_value = 160
            self.assertEqual(director.tick()["status"], "expired")
        self.assertFalse(director.stop()["armed"])
        self.assertFalse(runtime.calls)
