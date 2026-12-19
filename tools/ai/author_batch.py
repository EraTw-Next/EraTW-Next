"""Local author jobs. No live VM, library publication or workspace edits."""
from __future__ import annotations

from collections import Counter
from contextlib import closing
from dataclasses import asdict, replace
import os
from pathlib import Path
import re
import sqlite3
import tempfile

from tools.authoring.document import AuthoringError
from tools.authoring.publication import publish_new
from tools.content.catalog import Catalog
from .budget import SharedBudget
from .context import Context, Slot, canonical, digest, parse_json
from .library import make_draft, verify_draft
from .providers import Provider, ProviderConfig, ProviderFailure
from .runtime import HybridRuntime, Policy


def add_author_batch(commands):
    cmd = commands.add_parser("author-batch", allow_abbrev=False,
        help="Preview or draft explicit author slots; never approve or edit sources.",
        description='UTF-8 JSON array: [{"id":"tea","profile":"profile.json","frame":"frame.json",'
                    '"prepared":"text.json"}]. Paths are relative to the jobs file. Use a serve profile '
                    'with slot.bake=true and empty/sparse coverage. Optional job field operation '
                    '(expand or rewrite) also allows authored coverage, requires slot.references '
                    'as exact [start,end) source byte spans, and reuses only a matching pending '
                    'draft for the same job. Network requests are capped at 20000 UTF-8 bytes. '
                    'Save only SessionId, DecisionId, '
                    'RequestId, Revision, SourceFile, SourceLine, FunctionName, Ended=false, Error=null '
                    'and optional World.Values (declared Key, Available=true, Value). Prepared files '
                    'contain text and cues. Missing prepared means preview unless --network is explicit.')
    cmd.add_argument("--jobs", type=Path, required=True)
    cmd.add_argument("--database", type=Path, required=True, help="Existing read-only content catalog.")
    cmd.add_argument("--out", type=Path, required=True, help="Draft directory outside the game.")
    cmd.add_argument("--network", action="store_true", help="Send author notes, selected references and reuse bindings.")
    cmd.add_argument("--provider", type=Path)
    cmd.add_argument("--budget-database", type=Path)
    cmd.add_argument("--budget-account")
    cmd.add_argument("--revise", metavar="ID", help="Only revise this job offline; keep the original draft.")
    cmd.add_argument("--reviewed-id", help="Exact previous draft_id in --out, not approval.")
    cmd.add_argument("--replacement", type=Path, help="New local text/cues JSON for --revise.")


def load(path: Path):
    return parse_json(path.read_text(encoding="utf-8"))


def _input(root, name):
    if not isinstance(name, str) or not name or Path(name).anchor or ":" in name:
        raise ValueError("Expected a relative local file.")
    path = (root / name).resolve(strict=True)
    if not path.is_relative_to(root) or path.suffix.lower() != ".json" or not path.is_file():
        raise ValueError("Job inputs must be JSON files inside the batch directory.")
    return load(path)


def _capture(catalog, profile, frame, operation=None):
    if not isinstance(profile, dict) or set(profile) - {"namespace", "slot", "character_notes"}:
        raise ValueError("Use an installed author profile without private memory.")
    slot = Slot(**profile["slot"])
    coverage = {"empty", "sparse", "authored"} if operation else {"empty", "sparse"}
    if not slot.bake or slot.coverage not in coverage or (operation and not slot.references):
        raise AuthoringError("protected_slot", "This slot is not authorized for the requested authoring task.")
    fields = {"SessionId", "DecisionId", "RequestId", "Revision", "SourceFile", "SourceLine",
              "FunctionName", "Ended", "Error"}
    if (not isinstance(frame, dict) or not fields <= set(frame) <= fields | {"World"} or
            frame["Ended"] is not False or frame["Error"] is not None or
            any(not isinstance(frame[k], str) or not frame[k].strip()
                for k in ("SessionId", "DecisionId", "SourceFile", "FunctionName")) or
            any(type(frame[k]) is not int or frame[k] < 0 for k in ("Revision", "RequestId", "SourceLine"))):
        raise AuthoringError("state", "Use a healthy, minimal saved frame.")
    world = frame.get("World", {"Values": []})
    allowed = set(slot.reuse_keys)
    if slot.actor == "npc":
        allowed.add(slot.actor_key)
    if (not isinstance(world, dict) or set(world) != {"Values"} or not isinstance(world["Values"], list) or
            any(not isinstance(v, dict) or set(v) != {"Key", "Available", "Value"} or
                v["Key"] not in allowed or v["Available"] is not True or type(v["Value"]) not in (str, int)
                for v in world["Values"])):
        raise AuthoringError("scope", "Only declared reusable observations are accepted.")
    context = Context.capture(catalog, frame, slot, namespace=profile["namespace"],
                              character_notes=profile.get("character_notes", ""))
    if operation and not any(ref["text"].strip() for ref in parse_json(context.stable)["references"]):
        raise AuthoringError("protected_slot", "The selected source spans contain no text.")
    # The final function has no following definition to bound a saved line number.
    doc = catalog.document(slot.path, slot.revision)
    if not any(n == frame["SourceLine"] for n, _ in enumerate(doc.lines(), 1)):
        raise AuthoringError("range", "Saved line outside the source document.")
    return context


class _SavedFrame:
    """Read-only observation adapter for the existing serial bake path; no command channel."""
    frame: dict

    def observe(self):
        return {"ok": True, "frame": self.frame}


def _compact(context, operation):
    stable = parse_json(context.stable)
    return replace(context, stable=canonical({
        "operation": operation,
        "instruction": ("Expand the referenced dialogue with presentation detail." if operation == "expand"
                        else "Rephrase the referenced dialogue in the character's voice.") +
                       " Preserve speakers, meaning and outcomes. Use only the listed cues.",
        "character_notes": stable["character_notes"], "references": stable["references"],
        "cues": context.slot.cues,
    }))


class _BatchRuntime(HybridRuntime):
    operation: str | None = None

    def _ask(self, context, task, cancel=None):
        # Project only the wire prompt. step() still bakes against the original installed profile.
        if self.operation and task == "authoring":
            context = _compact(context, self.operation)
        return super()._ask(context, task, cancel)


def _publish(path, draft):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=path.parent) as folder:
        stage = Path(folder) / "draft.json"
        with stage.open("x", encoding="utf-8", newline="\n") as stream:
            stream.write(canonical(draft) + "\n")
            stream.flush()
            os.fsync(stream.fileno())
        publish_new(stage, path)


def _previous(out, prefix, filename, context, operation):
    previous = _input(out, filename)
    verify_draft(previous)
    if (filename != prefix + previous["draft_id"] + ".json" or previous["kind"] != "baked" or
            previous["key"] != context.reuse_key or previous["namespace"] != context.namespace or
            canonical(previous["slot"]) != canonical(asdict(context.slot)) or
            not isinstance(previous["provenance"], dict) or previous["provenance"].get("operation") != operation):
        raise AuthoringError("conflict", "The previous draft does not match this job.")
    return previous


def _draft(args, job, context, root, out, runtime, result):
    prefix = "draft-" + job["id"] + "."
    operation = job.get("operation")
    prepared = "prepared" in job
    if args.revise:
        _previous(out, prefix, prefix + args.reviewed_id + ".json", context, operation)
        result["revises"] = args.reviewed_id
        output = load(args.replacement)
    else:
        existing = list(out.glob(prefix + "*.json"))
        if existing and (not operation or len(existing) != 1 or (not prepared and runtime is None)):
            raise AuthoringError("conflict", "Job already drafted; use explicit revision.")
        if prepared:
            output = _input(root, job["prepared"])
        elif runtime is None:
            result.update(status="preview", coverage=context.slot.coverage, revision=context.slot.revision)
            return None
        if operation:
            # A generation request is stricter than a playback binding. Never persist the prompt/config.
            inputs = {"prepared": output} if prepared else {
                "provider": asdict(runtime.provider.config), "prompt": _compact(context, operation).prompt("authoring")}
            request_id = digest([context.reuse_key, operation, inputs])
            if existing:
                cached = _previous(out, prefix, existing[0].name, context, operation)
                provenance = cached["provenance"]
                model, wire = ("local-prepared", "offline") if prepared else (
                    runtime.provider.config.model, runtime.provider.config.wire)
                if (provenance.get("author_request") != request_id or
                        provenance.get("source_revision") != context.slot.revision or
                        (provenance.get("model"), provenance.get("wire")) != (model, wire) or
                        (prepared and cached["output"] != output)):
                    raise AuthoringError("conflict", "A different request occupies this job.")
                result.update(status="cached", artifact=existing[0].name, draft_id=cached["draft_id"])
                return None

    if args.revise or prepared:
        draft = make_draft(context, output, model="local-revision" if args.revise else "local-prepared",
                           wire="offline", baked=True)
    else:
        runtime.operation = operation
        runtime.native.frame = context.frame
        reply = runtime.step(context.slot, namespace=context.namespace, manual=True, bake=True,
                             character_notes=parse_json(context.stable)["character_notes"])
        if reply.get("budget"):
            result["reservation"] = reply["budget"]["id"]
            result["billing_state"] = reply["budget"]["state"]
        if reply["status"] != "draft":
            raise AuthoringError(reply.get("error", reply["status"]), "Authoring did not produce a draft.")
        draft = reply["draft"]
    if operation:
        draft["provenance"]["operation"] = operation
        if not args.revise:
            draft["provenance"]["author_request"] = request_id
        draft["draft_id"] = digest({k: v for k, v in draft.items() if k != "draft_id"})
    return draft


def author_batch(args):
    """Yield one sanitized result per job. A rejection never publishes or retries that job."""
    if args.revise is not None:
        if (not args.revise or args.network or args.replacement is None or
                not re.fullmatch(r"[0-9a-f]{64}", args.reviewed_id or "")):
            raise AuthoringError("invalid_revision", "Choose a job, its previous hash and a local replacement.")
    elif args.reviewed_id is not None or args.replacement is not None:
        raise AuthoringError("invalid_revision", "Review arguments require --revise.")
    online = (args.provider, args.budget_database, args.budget_account)
    if (args.network and not all(online)) or (not args.network and any(v is not None for v in online)):
        raise AuthoringError("network_not_authorized", "Select network, provider and shared budget together.")
    root, out = args.jobs.resolve(strict=True).parent, args.out.resolve()
    jobs = load(args.jobs)
    if not isinstance(jobs, list) or not jobs:
        raise ValueError("Expected a non-empty list of author jobs.")
    ids = [job.get("id") if isinstance(job, dict) else None for job in jobs]
    counts = Counter(i.casefold() for i in ids if isinstance(i, str))
    if args.revise and args.revise not in ids:
        raise ValueError("Unknown revision job.")
    with closing(Catalog(args.database)) as catalog:
        if out.is_relative_to(catalog.bundle.location) or (out.exists() and not out.is_dir()):
            raise ValueError("Choose a separate draft directory.")
        runtime = None
        if args.network:
            budget = SharedBudget(args.budget_database, args.budget_account)
            if budget.path.is_relative_to(catalog.bundle.location):
                raise ValueError("The budget must be separate from the game.")
            config = ProviderConfig(**load(args.provider))
            provider = Provider(replace(config, max_input_bytes=min(config.max_input_bytes, 20_000)))
            runtime = _BatchRuntime(_SavedFrame(), catalog, Policy("manual", network=True), provider, budget=budget)
        seen = set()
        for row, (job, name) in enumerate(zip(jobs, ids), 1):
            if args.revise and name != args.revise:
                continue
            result = {"row": row, "effects": "none"}
            try:
                if not isinstance(name, str) or not re.fullmatch(r"[A-Za-z0-9_-]{1,64}", name):
                    raise ValueError("Invalid job ID.")
                result["id"] = name
                if counts[name.casefold()] != 1:
                    raise AuthoringError("conflict", "Ambiguous job ID.")
                if set(job) - {"id", "profile", "frame", "prepared", "operation"}:
                    raise ValueError("Unknown job field.")
                if "operation" in job:
                    if job["operation"] not in ("expand", "rewrite"):
                        raise ValueError("Unknown authoring operation.")
                    result["operation"] = job["operation"]
                context = _capture(catalog, _input(root, job["profile"]), _input(root, job["frame"]),
                                   job.get("operation"))
                result["key"] = context.reuse_key
                if context.reuse_key in seen:
                    raise AuthoringError("conflict", "Duplicate author binding.")
                seen.add(context.reuse_key)
                draft = _draft(args, job, context, root, out, runtime, result)
                if draft is not None:
                    verify_draft(draft)
                    if draft["key"] != context.reuse_key or draft["kind"] != "baked":
                        raise AuthoringError("conflict", "Draft binding changed.")
                    catalog.document(context.slot.path, context.slot.revision)
                    # Never use the library's <reuse_key>.json activation filename.
                    path = out / f"draft-{name}.{draft['draft_id']}.json"
                    _publish(path, draft)
                    result.update(status="draft", artifact=path.name, draft_id=draft["draft_id"])
            except FileExistsError:
                result.update(status="error", error="conflict")
            except (AuthoringError, ProviderFailure, ValueError, TypeError, KeyError, OSError, sqlite3.Error) as exc:
                result.update(status="error", error=getattr(exc, "code", type(exc).__name__))
            yield result
