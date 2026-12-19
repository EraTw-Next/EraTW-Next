"""One serial, locally armed decision at a time. No native grants or story journal."""
from __future__ import annotations

from time import monotonic

from tools.authoring.document import AuthoringError
from .context import Slot, canonical, live_guard, parse_json


def _text(value):
    return isinstance(value, str) and bool(value.strip())


def _scalar(value):
    return type(value) is int or _text(value)


def _registry(config):
    """Only the installed file declares safety, never a request, button label or model."""
    fields = {"target_key", "target", "day_key", "source_line", "max_steps", "ttl_seconds", "actions"}
    if (not isinstance(config, dict) or set(config) != fields or
            not _text(config["target_key"]) or not _scalar(config["target"]) or
            not _text(config["day_key"]) or config["day_key"] == config["target_key"] or
            type(config["source_line"]) is not int or config["source_line"] < 1 or
            type(config["max_steps"]) is not int or not 1 <= config["max_steps"] <= 32 or
            type(config["ttl_seconds"]) is not int or not 1 <= config["ttl_seconds"] <= 3600 or
            not isinstance(config["actions"], list) or not config["actions"]):
        raise ValueError("Invalid local director scope or limits.")
    actions = {}
    for item in config["actions"]:
        if (not isinstance(item, dict) or set(item) != {
                "value", "label", "cost", "side_effects", "irreversible", "when"} or
                not _text(item["value"]) or item["value"] in actions or not _text(item["label"]) or
                type(item["cost"]) is not int or item["cost"] != 0 or
                item["side_effects"] is not False or item["irreversible"] is not False or
                not isinstance(item["when"], dict) or not item["when"] or
                not all(_text(k) and _scalar(v) for k, v in item["when"].items())):
            raise ValueError("Expected unique, free, reversible, side-effect-free registered choices.")
        actions[item["value"]] = (item["label"], dict(item["when"]))
    return actions


def _fact(values, key):
    matches = [v for v in values if v.get("Key") == key]
    if (len(matches) == 1 and matches[0].get("Available") is True and
            matches[0].get("Error") is None and _scalar(matches[0].get("Value"))):
        return matches[0]["Value"]
    return None


class Director:
    def __init__(self, runtime, slot: Slot, *, namespace, character_notes, config):
        self._actions = _registry(config)
        if (not isinstance(slot, Slot) or slot.actor not in ("npc", "player") or
                not _text(namespace) or not isinstance(character_notes, str) or
                (slot.actor == "npc" and slot.actor_key != config["target_key"])):
            raise ValueError("Bind a decision slot and a native target.")
        self._runtime, self._slot = runtime, slot
        self._namespace, self._notes = namespace, character_notes
        self._target_key, self._target = config["target_key"], config["target"]
        self._line, self._day_key = config["source_line"], config["day_key"]
        self._limit, self._ttl = config["max_steps"], config["ttl_seconds"]
        # Stop/re-arm cannot reset a one-shot native decision or a lost delivery.
        self._decisions = set()
        self._permits = set()
        self._wait = None
        self.stop()

    def _end(self, reason):
        if self._wait is not None:
            self._permits.add(self._wait[3])  # Re-arming also needs a fresh grant after stop/expiry.
        self._branch = self._wait = None
        self._remaining = self._deadline = 0
        self._state = reason
        return self._summary()

    def stop(self) -> dict:
        return self._end("stopped")

    def _summary(self):
        return {"status": self._state, "armed": self._branch is not None,
                "remaining_steps": self._remaining, "effects": "none"}

    def status(self) -> dict:
        if self._branch is not None and monotonic() >= self._deadline:
            return self._end("expired")
        return self._summary()

    def _observe(self):
        f = self._runtime._observe()
        slot = self._slot
        source = f["SourceFile"].replace("\\", "/")
        # Context.capture still resolves basename uniqueness, revision and occurrence.
        if (not _text(f["SessionId"]) or not _text(f["DecisionId"]) or
                f["Ended"] is not False or f.get("Error") is not None or f.get("AtBuiltInTitle") or
                type(f["RequestId"]) is not int or f["RequestId"] < 0 or
                type(f["TimeoutMs"]) is not int or f["TimeoutMs"] not in (-1, 0) or
                f["InputType"] not in ("IntValue", "StrValue") or
                type(f["SourceLine"]) is not int or f["SourceLine"] != self._line or
                f["FunctionName"].casefold() != slot.function.casefold() or
                not (source == slot.path or source.endswith("/" + slot.path) or
                     source.casefold() == slot.path.rsplit("/", 1)[-1].casefold())):
            raise ValueError("Unbound wait.")
        branch = (f["SessionId"], f["LoadEpoch"], f.get("ContentEpoch", 0))
        if any(type(n) is not int or n < 0 for n in branch[1:]):
            raise ValueError("Missing native generation.")
        values = f["World"]["Values"]
        day = _fact(values, self._day_key)
        if type(day) is not int or day < 0 or _fact(values, self._target_key) != self._target:
            raise ValueError("Native day or target unavailable.")
        actor, access = f["InputActor"], f["InputControl"]
        permit = access["Permit"]
        if (actor["Kind"] != slot.actor or actor.get("Error") is not None or
                access["Owner"] != "agent" or access["Actor"] != actor or permit["Actor"] != actor or
                not _text(permit["Id"]) or permit["SessionId"] != f["SessionId"] or
                permit["DecisionId"] != f["DecisionId"] or type(access["Epoch"]) is not int or
                type(permit["Epoch"]) is not int or permit["Epoch"] <= 0 or permit["Epoch"] != access["Epoch"]):
            raise ValueError("No matching native permit.")
        if slot.actor == "npc":
            identity = parse_json(actor["Identity"])
            if actor["Key"] != slot.actor_key or not _scalar(identity) or identity != self._target:
                raise ValueError("NPC identity changed.")
        elif actor.get("Key") is not None or actor.get("Identity") is not None:
            raise ValueError("Ambiguous player wait.")
        wait = (f["RequestId"], f["DecisionId"], permit["Epoch"], permit["Id"])
        return f, branch, wait, day

    def _choices(self, frame, day):
        region, choices = frame.get("Region"), frame["Choices"]
        # A source-bound NPC question can exist without a map profile. The native
        # actor and one-shot permit were verified above. Never infer an NPC role
        # from a player's unclassified menu or override an existing projection.
        npc_prompt = region is None and self._slot.actor == "npc"
        if not npc_prompt and (not region or region["Status"] != "observed" or region.get("Error") is not None):
            raise ValueError("Unobserved native menu.")
        allowed, facts = [], {}
        for value, (label, when) in self._actions.items():
            indices = [i for i, c in enumerate(choices) if c["Value"] == value]
            if len(indices) != 1 or choices[indices[0]]["Label"] != label:
                continue
            if set(choices[indices[0]]) - {"Label", "Value", "Source"}:
                continue
            if not npc_prompt:
                matches = [c for c in region["Candidates"] if c["ChoiceIndex"] == indices[0] or c["Value"] == value]
                if len(matches) != 1:
                    continue
                c = matches[0]
                if (set(c) - {"Id", "ChoiceIndex", "Value", "Label", "Kind", "Area", "Room", "Character",
                              "Unambiguous", "Availability", "Source", "Unknown"} or
                        type(c["ChoiceIndex"]) is not int or c["ChoiceIndex"] != indices[0] or
                        c["Value"] != value or c["Label"] != label or c["Kind"] != "command" or
                        c["Unambiguous"] is not True or c["Availability"] != "advertised" or
                        c["Unknown"] is not None or (c.get("Character") is not None and
                        (type(c["Character"]) is not int or c["Character"] != self._target))):
                    continue
            observed = {k: _fact(frame["World"]["Values"], k) for k in when}
            if observed == when:
                allowed.append(value)
                facts.update(observed)
        # Only the current native projection, never a receipt, proposal or previous branch.
        facts.pop(self._day_key, None)
        return tuple(allowed), canonical({"day": day, "conditions": facts})

    def arm(self) -> dict:
        if self.status()["armed"]:
            return self.status()
        return self._advance(arm=True)

    def is_set(self) -> bool:
        # HybridRuntime checks cancellation before spending and again after I/O.
        return self._branch is None or monotonic() >= self._deadline

    def tick(self) -> dict:
        state = self.status()
        return self._advance(arm=False) if state["armed"] else state

    def _advance(self, *, arm):
        try:
            frame, branch, wait, day = self._observe()
            request, decision, epoch, permit_id = wait
            if not arm:
                if branch != self._branch or day < self._day:
                    return self._end("branch_changed")
                previous_request, previous_decision, previous_epoch, previous_id = self._wait
                if wait != self._wait and (request <= previous_request or decision == previous_decision or
                                           epoch <= previous_epoch or permit_id == previous_id):
                    return self._end("stale")
            if (branch, decision) in self._decisions or permit_id in self._permits:
                if not arm and wait == self._wait:
                    return {**self.status(), "status": "already_attempted"}
                return self._end("already_attempted")
            access = frame["InputControl"]
            permit = access["Permit"]
            if access["Pending"] is not False or permit["Submitted"] is not False or permit["Started"] is not False:
                return self._end("control_not_authorized")
            allowed, memory = self._choices(frame, day)
            guard = live_guard(frame)
        except (AuthoringError, ValueError, TypeError, KeyError, AttributeError, OSError):
            return self._end("control_not_authorized")
        self._wait, self._day = wait, day
        if arm:
            self._branch, self._state = branch, "armed"
            self._remaining, self._deadline = self._limit, monotonic() + self._ttl
            return self.status()
        if monotonic() >= self._deadline:
            return self._end("expired")
        if not allowed:
            return {**self.status(), "status": "no_eligible_choice"}
        self._decisions.add((branch, decision))
        self._permits.add(permit_id)
        self._remaining -= 1
        result = self._runtime.step(self._slot, namespace=self._namespace, character_notes=self._notes,
                                    memory=memory, action=True, cancel=self, delegated_choices=allowed, expected_guard=guard)
        status = result["status"]
        if status not in ("queued", "native_default"):
            self._end("stopped")
        elif not self._remaining:
            self._end("exhausted")
        return {**self.status(), "status": status, "effects": result.get("effects", "none")}
