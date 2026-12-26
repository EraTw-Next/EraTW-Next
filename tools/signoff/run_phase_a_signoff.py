"""Sign --pack native.etw using an independent --expected-sha256 or PA_PACKAGE_SHA256.
The six hard gates cover candidate identity, size, loader/hot path, performance,
routes and live story. command-plan is a compatibility self-check, never a launch receipt.
The authorized W3 observer sees benchmark REQUEST lines live on stderr. On its baseline full
samples attach coldPrivate={unvisitedBytes,firstTouchBytes,revisitMatched} for each entry.
On one full sample attach badPackages=[{mutation,motherSha256,firstError,runtimeWrites}, ...] from
actual imports of that mother (mutation names in BAD). Alternatively --loader-probe accepts a trusted
local executable or .py: argv --package PATH --expected-sha256 PIN, stdout JSON {status,packageSha256,
coldPrivate:{developer:{...},mounted:{...}},badPackages:[...]}. No receipt -> UNVERIFIED.
--out sets the report directory (default PA_OUT/W5/signoff for a real run).
An explicit PA_OUT remains the W1/W3/W5 workspace. JSON is also printed to stdout.
"""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
if not __package__:
    sys.path.insert(0, str(ROOT))
from tools.benchmark_kojo import _hot
from tools.n01.scan_routes import DENOMINATOR, _W3_PARAMETER_ROOT_IDS
from tools.phase_a_e2e import ACTIONS, SEEDS
from tools.signoff.asset_budget_audit import LIMIT
from tools.signoff.probe_env import is_launcher

ENV_PATHS = {"reference": "PA_REF", "bundle": "PA_BUNDLE", "game": "PA_GAME", "host": "PA_NEXT",
             "godot": "GODOT_BIN", "rev23": "PA_REV23", "ref_driver": "PA_REF_DRIVER",
             "next_driver": "PA_NEXT_DRIVER", "preset": "PA_PRESET"}

P, F, U = "PASS", "FAIL", "UNVERIFIED"
CODE = {P: 0, F: 1, U: 2}
BAD = dict(truncate127="PACK_BOUNDS", flipBlock="PACK_DIGEST", major2="PACK_VERSION",
           cap63="PACK_CAPABILITY", nodeFlags2="PACK_DECODE")
LABELS = ("W3-size", "W3-loader-hot", "W3-W5-performance", "W4-routes", "W5-live-story", "command-plan")
PAIRS = {f"{e}-{i}" for e in ("developer", "mounted") for i in range(1, 6)}
def verdict(status, evidence): return {"status": status, "evidence": evidence}
def aggregate(rows): return next(s for s in (F, U, P) if any(r["status"] == s for r in rows))
def number(v): return type(v) in (int, float) and v >= 0 and math.isfinite(v)

def commands(a):
    py = [sys.executable, "-B", "-X", "utf8"]
    pkg = ["--package", str(a.package)]
    def opt(k, v): return [k, str(v)] if v is not None else ([k, f"<{k[2:]}>"] if a.dry_run else [])
    shared = opt("--reference", a.reference) + opt("--bundle", a.bundle)
    live = [v for key in ("game", "host", "godot", "ref_driver", "next_driver", "preset")
            for v in opt("--" + key.replace("_", "-"), getattr(a, key))]
    return {
        "budget": py + ["-m", "tools.signoff.asset_budget_audit", "--format", "json", "--pack", str(a.package)]
                  + shared + opt("--source", a.source) + [v for x in a.extra_assets for v in ("--extra-assets", str(x))]
                  + [v for path in a.script_resource for v in ("--script-resource", str(path))],
        **({"loader": (py if a.loader_probe.suffix.lower() == ".py" else []) + [str(a.loader_probe), *pkg]
                       + opt("--expected-sha256", a.expected_sha256)} if a.loader_probe else {}),
        "baseline": py + ["tools/benchmark_kojo.py", *pkg, "--stage", "baseline"],
        "routes": py + ["-m", "tools.n01.scan_routes", *pkg] + opt("--sources", a.sources)
                  + opt("--source", a.source) + opt("--inputs", a.inputs)
                  + (["--missing", str(a.missing)] if a.missing else []),
        "final": py + ["tools/benchmark_kojo.py", *pkg, "--stage", "final"],
        "live": py + ["-m", "tools.signoff.live_bridge", *pkg] + opt("--expected-sha256", a.expected_sha256)
                + shared + live + opt("--source", a.source) + opt("--story", a.story) + opt("--offset", a.offset)
                + ["--timeout", str(a.timeout)],
    }

def execute(key, argv, env):
    if key not in ("baseline", "final"):
        p = subprocess.run(argv, cwd=ROOT, env=env, capture_output=True, encoding="utf8")
        try:
            result = json.loads(p.stdout)
            if isinstance(result, dict):
                return p.returncode, result
        except ValueError:
            pass
        return 2, {"missing": p.stderr.strip()[-500:] or "no machine-readable receipt"}
    rows = []
    with subprocess.Popen(argv, cwd=ROOT, env=env, stdout=subprocess.PIPE, encoding="utf8") as proc:
        for line in proc.stdout:
            try:
                d = json.loads(line)
                if d["status"] == "REQUEST":
                    print(line.rstrip(), file=sys.stderr, flush=True)
                elif d["reason"] == "observer":
                    raw = d["sample"]
                    if raw["mode"] == "full":
                        rows.append({k: raw[k] for k in ("entry", "round", "stage", "packageSha256", "coldPrivate",
                                    "badPackages", "legacyFallbacks", "stringReinterpretations",
                                    "requiredSidecarBytes") if k in raw})
                elif d["reason"] == "hot path":
                    rows.append({"hot": _hot(d["sample"])})
                elif d["reason"] == "layout" or d["status"] not in ("SPEED", "RAW"):
                    rows.append(d)
            except (ValueError, KeyError, TypeError, AttributeError) as exc:
                # Drain the process to retain earlier failures and later control requests.
                rows.append({"status": "MEASURE_INVALID", "reason": f"invalid benchmark row: {exc}"})
        return proc.wait(), rows

def measure(stages, pin, probe=None):
    att, perf, cold, bad = [], [], [], []
    if probe is not None:
        rc, d = probe
        if not isinstance(d, dict) or d.get("packageSha256") != pin:
            att.append(verdict(U, "missing loader receipt for pinned SHA"))
        elif rc == 0 and d.get("status") == P:
            if isinstance(d.get("coldPrivate"), dict):
                cold.extend(d["coldPrivate"].items())
            if isinstance(d.get("badPackages"), list):
                bad.extend(d["badPackages"])
        else: att.append(verdict(F if rc == 1 and d.get("status") == F else U, d.get("reason") or d.get("missing")))
    for stage, (rc, rows) in stages.items():
        rows = rows if isinstance(rows, list) else []
        samples = [d for d in rows if "packageSha256" in d]
        by = lambda k: {d["reason"]: d for d in rows if d.get("status") == k}
        paired, mem, host = by("PAIR"), by("RESIDENT"), by("OPTIMIZE_HOST")
        summary = next((d for d in rows if d.get("reason") == "container"), {})
        matched = [d for d in samples if d.get("stage") == stage and d["packageSha256"] == pin]
        bound = {f"{d.get('entry')}-{d.get('round')}" for d in matched}
        hot = [d["hot"] for d in rows if "hot" in d]
        counters = [d.get(k) for d in matched for k in ("legacyFallbacks", "stringReinterpretations")]
        violation = False in hot or any(type(v) is int and v > 0 for v in counters)
        complete = (bound == PAIRS and len(hot) == len(samples) == 10 and
                    all(type(v) is int and v == 0 for v in counters) and all(v is True for v in hot))
        att.append(verdict(F if violation else P if complete else U, stage + ": steady observations"))
        if stage == "baseline" and probe is None:
            for d in matched:
                if "coldPrivate" in d:
                    cold.append((d.get("entry"), d["coldPrivate"]))
                if isinstance(d.get("badPackages"), list):
                    bad.extend(d["badPackages"])
        missed, failed, notes = [], [], {}
        if bound != PAIRS or len(samples) != 10 or set(paired) != PAIRS or set(mem) != PAIRS:
            missed.append("incomplete paired observations")
        missed.extend(d["reason"] for d in rows if d.get("status") == "MEASURE_INVALID")
        for k, d in paired.items():
            h, t, a = (d.get(v) for v in ("T_host", "T_full", "T_kojo"))
            if not all(map(number, (h,t,a))): missed.append(k); continue
            if h > 650:
                notes[k] = {"T_host":h, "T_full":t, "B":d.get("B"), "optimization":host.get(k)}
                if not host.get(k,{}).get("stages") or not host.get(k,{}).get("rerun"): missed.append(k + ": missing host optimization")
            if t > 1000 and h <= 650: failed.append(k + ": B")
            if t > 1000 and h > 650 and not (host.get(k, {}).get("cause") and summary.get("B_exempt")):
                missed.append(k + ": host attribution/exemption")
        for entry in ("developer", "mounted"):
            times = sorted(d["T_kojo"] for k,d in paired.items() if k.startswith(entry) and number(d.get("T_kojo")))
            if any(t > 400 for t in times) or sum(t > 350 for t in times) >= 2:
                failed.append(entry + ": A")
        if any(type(d.get("stableMax")) is int and d["stableMax"] > 314572800 for d in mem.values()): failed.append("resident")
        if any(type(d.get("stableMax")) is not int for d in mem.values()): missed.append("resident observation")
        if isinstance(summary.get("failures"), list):
            failed.extend(summary["failures"])
        if summary.get("missing"):
            missed.append(summary["missing"])
        if rc == 1 and any(d.get("status") == F for d in rows): failed.append("benchmark FAIL")
        if rc != 0 or summary.get("status") != P: missed.append(summary.get("missing") or (rows[-1] if rows else "benchmark unavailable"))
        perf.append(verdict(F if failed else U if missed else P, {
            "stage":stage, "failed":failed, "missing":missed, "host":notes, "data":summary.get("data"),
            "pairs":paired, "resident":mem, "ranges":[d for d in rows if d.get("status") == "RANGE"],
            "B":summary.get("B"), "B_exempt":summary.get("B_exempt")}))
    cv = [v for _,v in cold]
    observed = [v for v in cv if isinstance(v, dict) and type(v.get("unvisitedBytes")) is int and type(v.get("firstTouchBytes")) is int and type(v.get("revisitMatched")) is bool]
    cold_status = P if {k for k,_ in cold} == {"developer","mounted"} and len(observed) == len(cv) else U
    if any(v["unvisitedBytes"] != 0 or v["firstTouchBytes"] <= 0 or not v["revisitMatched"] for v in observed): cold_status = F
    att.append(verdict(cold_status, {"coldPrivate": cold}))
    valid = [v for v in bad if isinstance(v, dict) and v.get("motherSha256") == pin and isinstance(v.get("mutation"), str) and v["mutation"] in BAD and "firstError" in v and type(v.get("runtimeWrites")) is int]
    bv = F if any(v["firstError"] != BAD[v["mutation"]] or v["runtimeWrites"] != 0 for v in valid) else P
    if bv == P and (len(bad) != 5 or {v["mutation"] for v in valid} != set(BAD)): bv = U
    att.append(verdict(bv, {"badPackages": bad}))
    return verdict(aggregate(att), att), verdict(aggregate(perf), perf)

def contract(key, rc, d, pin):
    if rc != 0 or d.get("status") != P:
        evidence = {k:d[k] for k in ("firstDifference", "missing", "reasons", "invalid", "summary", "traces",
                    "completed", "seeds", "total_upper_bound_bytes", "script_payload_bytes", "bad_apple_bytes",
                    "proven_over_bytes", "resources_pak") if k in d}
        failed = rc == 1 and d.get("status") == F
        return verdict(F if failed else U, evidence or ("reported FAIL" if failed else "incomplete child receipt"))
    if key == "budget":
        n, h = d["total_upper_bound_bytes"], d["headroom_bytes"]
        if type(n) is not int or n < 0 or type(h) is not int or h != LIMIT-n: return verdict(U, "inconsistent total/headroom")
        payload = d.get("script_payload_bytes")
        if payload is not None:
            if type(payload) is not int or payload < 0: return verdict(U, "invalid script_payload_bytes")
            if payload > LIMIT: return verdict(F, {"scriptPayloadBytes": payload, "overBytes": payload - LIMIT})
            if payload > n: return verdict(U, "script payload exceeds reported upper bound")
        return verdict(P if h >= 0 else F, {"totalBytes":n, "headroomBytes":h,
                       "scriptPayloadBytes":payload, "scriptSidecarBytes":d.get("script_sidecar_bytes"),
                       "badAppleBytes":d.get("bad_apple_bytes"), "resources_pak":d.get("resources_pak"),
                       "deployedSidecarBytes":d.get("deployed_sidecar_bytes")})
    if key == "routes":
        summary, roots, slots = d["summary"], d["w3_parameter_roots"], d["slots"]
        if summary["package_identity"]["packageSha256"] != pin: return verdict(F, "scan candidate mismatch")
        unsigned = [s for s in slots if s["actorNO"] == 159 and s["slot"] == "M_KOJO_K159"]
        good = (d["exit_code"] == 0 and d["denominator"]["actual"] == DENOMINATOR and d["denominator"]["match"]
                and summary["slots"] == summary["present"] == len(slots) == 204 and summary["invalid"] == summary["missing"] == 0
                and summary["author_body_missing"] == 0 and len(unsigned) == 1 and unsigned[0]["author"] == ""
                and unsigned[0]["author_kind"] == "BUILTIN_UNSIGNED" and unsigned[0]["display_label"] == "初始剧本")
        registered = {r["function_id"] for r in roots if r["registration"] == "REGISTERED" and r["package_target"] is not None}
        return verdict(P if good and len(roots) == 35 and registered == _W3_PARAMETER_ROOT_IDS else F,
                       {"actual":d["denominator"]["actual"], "159/0":good, "registered":len(registered), "bodyGaps":summary["author_body_missing"]})
    scenes = {*ACTIONS, "gui-120/default", "gui-120/overseas", "gui-97/1", "gui-72/0"}
    expected = {f"{s}/{seed}" for s in scenes for seed in SEEDS} | {"U70728-byte"}
    return verdict(P if expected <= set(d["completed"]) and d["seeds"] == list(SEEDS) and not d.get("missing") else U,
                   {"seeds":d["seeds"], "completed":d["completed"], "traces":d.get("traces")})

def sidecars_over_limit(rows, pin):
    if not isinstance(rows, list):
        return False
    layout = next((d for d in rows if d.get("reason") == "layout"), {})
    size, pending, bound = (layout.get(k) for k in ("fileBytes", "pendingRouteRawBudget", "totalUpperBound"))
    lower = size + pending if type(size) is int and type(pending) is int else 0
    package = max(lower, bound if type(bound) is int else 0)
    for d in rows:
        failures = d.get("failures")
        if isinstance(failures, list) and any(str(f).endswith(": sidecars") for f in failures):
            return True
        extra = d.get("requiredSidecarBytes")
        if d.get("packageSha256") == pin and type(extra) is int and package + extra > LIMIT:
            return True
    return False


def sign(a, run=execute):
    plan, pin = commands(a), (a.expected_sha256 or "").lower()
    env = dict(os.environ)
    if env.get("PA_OUT"):
        env["PA_OUT"] = str(Path(env["PA_OUT"]).resolve())
    elif a.out:
        env["PA_OUT"] = str(a.out)
    for attr, key in {**ENV_PATHS, "source": "PA_SOURCE"}.items():
        if path := getattr(a, attr):
            env[key] = str(path)
    ok = ([k for k in plan if k != "loader"] == ["budget","baseline","routes","final","live"] and
          all(c[c.index("--pack" if k == "budget" else "--package")+1] == str(a.package) for k,c in plan.items())
          and all(plan[s][-2:] == ["--stage", s] for s in ("baseline","final"))
          and [CODE[aggregate([verdict(s, "") for s in states])] for states in ((U,F),(P,U),(P,))] == [1,2,0])
    plan_row = verdict(P if ok else F, "command assembly and status precedence only")
    reason, identity, hashes = "", U, {}
    try:
        ref, bundle = env.get("PA_REF"), env.get("PA_BUNDLE")
        if a.dry_run: reason = "dry-run: no verifier or engine launched"
        elif not ok: reason = "invalid command plan"
        elif not a.package.is_file() or a.package.name.lower() != "native.etw": reason = "missing official native.etw"
        elif not bundle or not (Path(bundle)/"mount/n01/native.etw").is_file(): reason = "missing mounted PA_BUNDLE"
        elif len(pin) != 64 or not set(pin) <= set("0123456789abcdef"): reason = "missing independent package SHA-256"
        else:
            for label, path in (("package", a.package), ("mounted", Path(bundle)/"mount/n01/native.etw")):
                with path.open("rb") as f:
                    if f.read(8) != b"ETWKJ001":
                        reason = "not an ETWKJ001 release"
                        break
                    f.seek(0)
                    hashes[label] = hashlib.file_digest(f, "sha256").hexdigest()
                    if hashes[label] != pin:
                        identity, reason = F, "pinned/mounted package mismatch"
                        break
            if not reason:
                receipt = json.loads(Path(str(a.package)+".report.json").read_text(encoding="utf-8-sig"))
                if (not isinstance(receipt, dict) or receipt.get("bootable") is not True
                        or receipt.get("publishable") is False or receipt.get("titleBound") is False):
                    reason = "trial layout is not a bootable delivery"
                elif receipt.get("packageSha256", pin) != pin:
                    identity, reason = F, "report SHA-256 mismatch"
                else:
                    identity = P
    except (OSError, ValueError) as exc: reason = str(exc)
    identity_row = verdict(identity, {"sha256": hashes, "reason": reason or "independent pin matched"})
    if not reason and (not ref or not Path(ref).is_file()):
        reason = "missing PA_REF"
    rows = [verdict(U, reason or "upstream gate not passed") for _ in range(5)] + [plan_row]
    if reason: rows[0] = verdict(F if identity == F else U, reason)
    else:
        def invoke(k):
            try: return run(k, plan[k], env)
            except (OSError, ValueError, KeyError, TypeError) as exc: return 2, {"missing":str(exc)}
        def check(k):
            try: return contract(k, *invoke(k), pin)
            except (KeyError, TypeError, ValueError, AttributeError) as exc: return verdict(U, f"{k}: missing evidence {exc}")
        rows[0] = check("budget")
        if rows[0]["status"] == P:
            probe = None
            if a.loader_probe:
                probe = invoke("loader") if is_launcher(a.loader_probe) else (2, {"missing":"authorized loader probe"})
            base = invoke("baseline") if probe is None or probe[0] == 0 else (2, [])
            rows[3] = check("routes")
            final = invoke("final") if rows[3]["status"] == P and base[0] == 0 else (2, [])
            try: rows[1], rows[2] = measure({"baseline":base,"final":final}, pin, probe)
            except (KeyError, TypeError, ValueError, AttributeError) as exc: rows[1] = rows[2] = verdict(U, f"incomplete benchmark observation: {exc}")
            for _, data in (base, final):
                if sidecars_over_limit(data, pin):
                    rows[0] = verdict(F, "measured script sidecars put the script payload over 171,000,000 B")
            if all(r["status"] == P for r in rows[:4]): rows[4] = check("live")
    gates = dict(zip(LABELS, rows))
    hard = {"candidate-identity": identity, **{key: gates[key]["status"] for key in LABELS[:-1]}}
    return {"status":aggregate([identity_row, *rows]), "dry_run":a.dry_run, "package":str(a.package),
            "expected_sha256":pin, "identity":identity_row, "hard_gates":hard, "gates":gates, "commands":plan}

def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__, allow_abbrev=False, formatter_class=argparse.RawDescriptionHelpFormatter)
    root = Path(os.getenv("PA_OUT") or ".")
    p.add_argument("--package", "--pack", type=Path)
    for attr, env in ENV_PATHS.items():
        p.add_argument("--" + attr.replace("_", "-"), type=Path, default=os.getenv(env) or None)
    p.add_argument("--timeout", type=float, default=15, help="W5 observer timeout per step in seconds")
    for k, default in (("sources",None),("missing",None),("inputs",os.getenv("INPUT_ROOT")),
                       ("source",os.getenv("PA_SOURCE")),("story",os.getenv("PA_STORY")),("loader-probe",os.getenv("PA_LOADER_PROBE")),("out",None)):
        p.add_argument("--"+k, type=Path, default=default)
    p.add_argument("--expected-sha256", default=os.getenv("PA_PACKAGE_SHA256"))
    p.add_argument("--offset", type=int, default=os.getenv("PA_STORY_OFFSET"))
    p.add_argument("--extra-assets", type=Path, action="extend", nargs="+", default=[])
    p.add_argument("--script-resource", type=Path, action="append", default=[],
                   help="script-bound ZIP or native.etw.f002 as passed to package_rc (repeatable)")
    p.add_argument("--dry-run", action="store_true")
    a = p.parse_args(argv)
    if a.out and not os.getenv("PA_OUT"):
        root = a.out
    a.package = a.package or root / "W4/native.etw"
    a.sources = a.sources or root / "W1/sources.csv"
    if not a.dry_run and not a.out and os.getenv("PA_OUT"):
        a.out = root / "W5/signoff"
    for k, v in vars(a).items():
        if isinstance(v, Path):
            # Keep executable symlink checks meaningful in the benchmark and live bridge.
            path = v.expanduser()
            setattr(a, k, path.absolute() if k in ("reference", "rev23", "package", "loader_probe") else path.resolve())
    a.extra_assets = [v.expanduser().resolve() for v in a.extra_assets]
    a.script_resource = [v.expanduser().resolve() for v in a.script_resource]
    if a.source and (a.out and a.out.is_relative_to(a.source) or
                     os.getenv("PA_OUT") and root.resolve().is_relative_to(a.source)):
        p.error("report and measurement outputs must be outside PA_SOURCE")
    r = sign(a)
    js = json.dumps(r, ensure_ascii=False, indent=2)
    md = [f"# Phase A: {r['status']}", f"Candidate: `{r['package']}` · SHA-256: `{r['expected_sha256'] or 'UNVERIFIED'}`",
          "", "| Gate | Status | Evidence |", "|---|---|---|"]
    for k in r["hard_gates"]:
        v = r["identity"] if k == "candidate-identity" else r["gates"][k]
        detail = json.dumps(v["evidence"], ensure_ascii=False).replace("|","\\|").replace("\n"," ")
        md.append(f"| {k} | {v['status']} | {detail} |")
    md.extend(["", f"Command assembly only · {r['gates']['command-plan']['status']}"])
    if a.out:
        a.out.mkdir(parents=True, exist_ok=True)
        (a.out/"signoff.json").write_text(js+"\n", encoding="utf8")
        (a.out/"signoff.md").write_text("\n".join(md)+"\n", encoding="utf8")
    else: print("\n".join(md), file=sys.stderr)
    print(js)
    return CODE[r["status"]]

if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    raise SystemExit(main())
