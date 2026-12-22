"""Local author-editor adapter to the native compiler and rule-profile builder.

The editor does not interpret ERB, validate game behavior, or write source files.
All successful compilation results require a separate behavioral comparison.
"""
from __future__ import annotations

from dataclasses import asdict
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from tools.authoring.publication import publish_new
from tools.n01.batch import Profile, Session
from tools.n01.compiler import COMPILER, IR_VERSION, State
from tools.n01.launch import _decode, _local, _read
from tools.n01.pack import _pack
from tools.n01.review import input_id
from tools.n01.rule_pack import _manifest, _rules
from tools.n01.rule_profile import build as compose_profile


def _hint(code: str) -> str:
    if code == "encoding":
        return "Inspect the original encoding; save an explicit UTF-8 author copy without replacing the source."
    if code in {"callee", "dependency", "dynamic", "dynamic-coverage"}:
        return "Inspect the referenced definitions and selected author variant. Resolve the call target or express the supported behavior explicitly."
    if code.startswith(("unclosed-", "dangling-", "signature", "ref-signature", "control")):
        return "Inspect the indicated declaration or enclosing control structure; repair its paired syntax and check again."
    if code == "draft-roundtrip":
        return "Write an editable native story manually, compile it, and compare behavior with the original."
    if code == "source-mode":
        return "Keep ERB and .story compilation in separate candidate inputs; retain the original source unchanged."
    return "Review the indicated operation, describe the intended behavior, choose a supported native form, and recheck. Do not drop the operation."


def _diagnostic(code, severity="blocked", *, message=None, path=None, span=None, via=None, hint=None):
    line, start, stop = span if span is not None else (None, None, None)
    return dict(code=code, severity=severity, message=message or code, path=path,
                line=line, start=start, stop=stop, via=via, hint=hint or _hint(code))


def _problem(error, code, path=None):
    message = str(error)
    match = re.match(r"^(.+?):([1-9][0-9]*): (.+)$", message)
    if match:
        path, line, message = match.groups()
        span = (int(line), None, None)
    else:
        span = None
    return _diagnostic(code, message=message, path=path, span=span)


def _identity(build):
    if any(src.digest is None for src in build.manifest):
        return None
    if all(src.kind != "story" for src in build.manifest):
        return input_id(build.manifest)
    # Existing B01 identity is for ERB-only manifests. Use a distinct domain
    # for editable story input, never call it B01 or claim identical bytes.
    data = json.dumps([(s.path, s.digest) for s in build.manifest],
                      ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    return sha256(b"ERATW-author-story-v1\0" + data).hexdigest()


def _base(build=None):
    return dict(compiler=build.compiler if build else COMPILER,
                ir=build.ir_version if build else IR_VERSION,
                input_id=_identity(build) if build else None,
                behavior="unverified")


def _row(build, path):
    source = next(s for s in build.manifest if s.path == path)
    units = build.files[path]
    if path in build.inactive_paths:
        status = "inactive"
    elif path in build.inert:
        status = "inert"
    else:
        status = max(u.state for u in units).name.lower()
    diagnostics = []
    for unit in units:
        for issue in unit.issues:
            via = None
            if issue.via is not None:
                target, ordinal = issue.via
                via = {"path": target, "unit": ordinal}
            diagnostics.append(_diagnostic(issue.code, issue.state.name.lower(),
                                           message=f"{unit.source_name or '[source]'}: {issue.code}",
                                           path=path, span=issue.at, via=via))
    return dict(source_path=path, source_revision=source.digest, encoding=source.encoding,
                status=status, diagnostics=diagnostics)


def _inspect(source, drafts=False, method_source=None, *, strict=False):
    return Session().build(_local(Path(source)), Profile.native_rules(), drafts=drafts,
                           native=strict, method_source=method_source)


def inspect_source(source: Path, *, drafts=False, method_source=None) -> dict:
    """Inspect a selected author input tree; report source-bound frontend facts."""
    try:
        build = _inspect(source, drafts, method_source)
        rows = [_row(build, path) for path in build.files]
        diagnostics = [d for row in rows for d in row["diagnostics"]]
        if drafts:
            for row in rows:
                if Path(row["source_path"]).suffix.casefold() != ".story":
                    row["status"] = "blocked"
                    d = _diagnostic("source-mode", path=row["source_path"])
                    row["diagnostics"].append(d)
                    diagnostics.append(d)
        states = {row["status"] for row in rows}
        status = "blocked" if "blocked" in states or not rows else (
            "legacy" if "legacy" in states else "generated")
        if not rows:
            diagnostics.append(_diagnostic("empty-source", hint="Select an input with ERB or editable story files."))
        return {**_base(build), "status": status, "files": rows,
                "diagnostics": diagnostics, "profile": asdict(build.profile),
                "proof": {"frontend": "inspected", "native_pack": "not_checked"}}
    except (OSError, ValueError) as error:
        return {**_base(), "status": "blocked", "files": [],
                "diagnostics": [_problem(error, "source-inspection")],
                "proof": {"frontend": "blocked", "native_pack": "not_checked"}}


def translate(source: Path, path: str, *, method_source=None) -> dict:
    """Propose a detached native .story draft for one exact source, never apply it."""
    result = {**_base(), "status": "blocked", "source_path": path, "source_revision": None,
              "draft_status": "not_applicable", "diagnostics": []}
    try:
        build = _inspect(source, method_source=method_source)
        result.update(_base(build))
        if path not in build.files or Path(path).suffix.casefold() != ".erb":
            result["diagnostics"] = [_diagnostic("source-path", path=path,
                hint="Choose an exact ERB path from the current inspection result.")]
            return result
        result.update(_row(build, path))
        if result["status"] == "generated":
            try:
                text = build.draft(path)
                header = build.shared_header()
            except ValueError as error:
                result["draft_status"] = "manual_required"
                result["diagnostics"].append(_diagnostic("draft-roundtrip", "manual_required",
                    message=str(error), path=path))
            else:
                result.update(candidate_text=text, shared_header=header, draft_status="generated")
        elif result["status"] in {"blocked", "legacy"}:
            result["draft_status"] = "manual_required"
        result["proof"] = {"frontend": "inspected", "native_pack": "not_checked"}
    except (OSError, ValueError) as error:
        result["diagnostics"].append(_problem(error, "source-inspection", path))
    return result


def _new_output(output, *inputs):
    output = _local(Path(output))
    if output.exists() or any(output.is_relative_to(_local(Path(p))) for p in inputs):
        raise ValueError("Expected a fresh output outside the input trees.")
    if not output.parent.is_dir():
        raise ValueError("Expected an existing output parent directory.")
    return output


def build_candidate(source: Path, output: Path, *, drafts=False, method_source=None) -> dict:
    """Strictly compile one complete source mode; publish only a new native pack."""
    result = {**_base(), "status": "blocked", "diagnostics": [],
              "proof": {"native_pack": "not_checked"}}
    try:
        output = _new_output(output, source)
        build = _inspect(source, drafts, method_source, strict=True)
        result.update(_base(build))
        for path in build.files:
            result["diagnostics"].extend(_row(build, path)["diagnostics"])
        if any(u.state is not State.GENERATED for group in build.files.values() for u in group):
            return result
        data = _pack(build)
        with TemporaryDirectory(prefix='author-pack-', dir=output.parent) as folder:
            staged = Path(folder) / 'native.json'
            staged.write_bytes(data)
            publish_new(staged, output)
        result.update(status="generated", output=str(output),
                      proof={"native_pack": "compiled", "sha256": sha256(data).hexdigest(),
                             "profile": asdict(build.profile)})
    except (OSError, ValueError) as error:
        result["diagnostics"].append(_problem(error, "candidate-build"))
    return result


def validate_mod(package: Path, *, assembly_path=None, official_root=None,
                 project_root: Path | None = None, community_packages: list[str] | None = None) -> dict:
    """Inspect rule source with its true parser; other kinds need the real host bridge."""
    result = {"status": "blocked", "behavior": "unverified", "diagnostics": [],
              "proof": {"host": "host_not_checked", "composition": "not_checked"}}
    try:
        root = _local(Path(package))
        peers = [] if community_packages is None else community_packages
        if not isinstance(peers, list) or len(peers) > 127:
            raise ValueError("Select at most 127 other community package directories.")
        project = _local(Path(project_root)) if project_root is not None else None
        if peers and project is None:
            raise ValueError("Community package selection requires a fixed author project root.")
        if project is not None:
            if not project.is_dir() or not root.is_relative_to(project):
                raise ValueError("Candidate must belong to the configured author project.")
            selected = {root.relative_to(project).as_posix().casefold()}
            for peer in peers:
                if (not isinstance(peer, str) or not peer or "\\" in peer
                        or any(not part or part in {".", ".."} or ":" in part
                               or part.casefold() in {".git", ".eratw-next", "exports"}
                               or part.endswith((".", " ")) for part in peer.split("/"))
                        or peer.casefold() in selected):
                    raise ValueError("Select distinct canonical community directories inside the author project.")
                directory = _local(project / peer)
                if not directory.is_dir() or not directory.is_relative_to(project):
                    raise ValueError("Selected community package directory is unavailable.")
                selected.add(peer.casefold())
        manifest_path = root / "manifest.json"
        if not 0 < manifest_path.stat().st_size <= 32768:
            raise ValueError("Invalid Mod manifest size.")
        raw = _read(manifest_path)
        manifest = _decode(raw)
        if not isinstance(manifest, dict) or not isinstance(manifest.get("kind"), str):
            raise ValueError("Missing Mod manifest kind.")
        result.update(kind=manifest["kind"], manifest_revision=sha256(raw).hexdigest())
        if manifest["kind"] == "rules":
            if peers:
                raise ValueError("Rules packages use offline rule-profile composition; select dependencies there.")
            if {p.name for p in root.iterdir()} != {"manifest.json", "rules.erb"}:
                raise ValueError("Expected only manifest.json and rules.erb.")
            rules = root / "rules.erb"
            if not 0 < rules.stat().st_size <= 65536:
                raise ValueError("Invalid rule file size.")
            _, functions = _manifest(raw)
            rule_bytes = _read(rules)
            _rules(rule_bytes, functions)
            result.update(status="syntax_checked", rule_revision=sha256(rule_bytes).hexdigest())
            result["proof"]["rule_source"] = "parsed"
            result["diagnostics"].append(_diagnostic("rule-composition-pending", "pending",
                path="manifest.json", hint="Compose with the exact base and dependency packages before testing behavior."))
            return result
        bridge = Path(__file__).with_name("validate_mod.ps1")
        if assembly_path is None or not bridge.is_file() or not Path(assembly_path).is_file():
            result["status"] = "host_not_checked"
            result["diagnostics"].append(_diagnostic("host-not-checked", "pending",
                hint="Configure a trusted built host validator; this is not a mount acceptance."))
            return result
        command = ["pwsh", "-NoProfile", "-File", str(bridge), "-AssemblyPath", str(_local(Path(assembly_path))),
                   "-ManifestPath", str(manifest_path)]
        if official_root is not None:
            command.extend(["-OfficialRoot", str(_local(Path(official_root)))])
        if project is not None:
            command.extend(["-ProjectRoot", str(project)])
        if peers:
            command.extend(["-CommunityPathsJson", json.dumps(peers, ensure_ascii=False)])
        completed = subprocess.run(command, capture_output=True, timeout=30,
                                   check=False)
        if not completed.stdout:
            result["status"] = "host_not_checked"
            result["diagnostics"].append(_diagnostic("host-not-checked", "pending",
                message=completed.stderr.decode("utf-8", errors="replace"),
                hint="Check the configured PowerShell host and validator script; no runtime validation was obtained."))
            return result
        host = json.loads(completed.stdout)
        if not isinstance(host, dict) or host.get("status") not in {"accepted", "blocked"}:
            raise ValueError("Invalid host validator response.")
        result["host_result"] = host
        result["proof"]["host"] = host["status"] if (host.get("proof", {}).get("host") == "checked" and (completed.returncode == 0 or host["status"] == "blocked")) else "host_not_checked"
        result["status"] = result["proof"]["host"]
        for item in host.get("diagnostics", []):
            result["diagnostics"].append(_diagnostic(item["code"], message=item["message"],
                                                     path=item.get("path"), hint=item.get("hint")))
    except (OSError, ValueError, TypeError, KeyError, subprocess.SubprocessError) as error:
        result["diagnostics"].append(_problem(error, "mod-validation", "manifest.json"))
    return result


def build_rule_profile(source, base, packages, output, method_source=None, *, counter_filter=False):
    """Compose a detached rules profile; approval hash is not an approval grant."""
    result = {"status": "blocked", "behavior": "unverified", "diagnostics": [],
              "proof": {"composition": "not_checked"}}
    try:
        packages = list(packages)
        output = _new_output(output, source, base, *packages)
        with TemporaryDirectory(prefix="author-rules-", dir=output.parent) as folder:
            staged = Path(folder) / "profile"
            digest = compose_profile(Path(source), Path(base), [Path(p) for p in packages], staged,
                                     method_source=method_source, counter_filter=counter_filter)
            receipt = json.loads((staged / "receipt.json").read_bytes())
            publish_new(staged, output)
        result.update(status="generated", output=str(output),
                      proof={"composition": "compiled", "receipt_sha256": digest,
                             "receipt": receipt, "player_approval": "not_granted"})
    except (OSError, ValueError) as error:
        result["diagnostics"].append(_problem(error, "rule-profile-build"))
    return result
