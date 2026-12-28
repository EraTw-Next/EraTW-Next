"""W5: 0 signed off, 1 first difference, 2 unverified. Local GUI adapters read a JSON
request (entry/launch, seed, scene, ordered steps, isolated store and preset), then each
JSON step on stdin. Emit one flushed observation line per step; EOF closes that isolated session. Keep native handles in evidence, not observable fields."""
from __future__ import annotations
import argparse, hashlib, json, os, shutil, stat, subprocess, sys, tempfile
from pathlib import Path
from contextlib import ExitStack, contextmanager
ROOT = Path(__file__).resolve().parents[1]
if not __package__: sys.path.insert(0, str(ROOT))
from tools.authoring.document import AuthoringError, Edit, SourceDocument
from tools.n01.scan_routes import scan_author_slots, scan_routes

FORMAT, MAX_BYTES = "ETWKJ001", 171_000_000
SEEDS = (4981, 261127)
def _status(status, reason, **details): return dict(status=status, reason=reason, **details)
def _is_link(path):
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & 0x400)
def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()
def check_package(package, expected_sha256=None):
    if package is None: return _status("UNVERIFIED", "package-not-supplied", identity=None)
    path = Path(package)
    try:
        if _is_link(path) or not stat.S_ISREG(path.lstat().st_mode):
            return _status("FAIL", "package-is-symlink" if _is_link(path) else "package-not-regular-file", path=str(path), identity=None)
        with path.open("rb") as f:
            header = f.read(8).decode("ascii", errors="replace")
            f.seek(0)
            identity = dict(format=header, bytes=os.fstat(f.fileno()).st_size, sha256=hashlib.file_digest(f,"sha256").hexdigest(), expected_sha256=expected_sha256)
    except OSError as exc:
        return _status("FAIL", "package-unreadable", path=str(path), detail=str(exc), identity=None)
    if header != FORMAT: status, reason = "FAIL", "package-format"
    elif expected_sha256 is None: status, reason = "UNVERIFIED", "expected-sha256-not-supplied"
    elif not isinstance(expected_sha256, str) or len(expected_sha256) != 64 or set(expected_sha256.lower()) - set("0123456789abcdef"):
        status, reason = "FAIL", "expected-sha256-invalid"
    elif identity["sha256"] != expected_sha256.lower(): status, reason = "FAIL", "package-sha256-mismatch"
    else: status, reason = "PASS", "package-identity-and-sha256-match"
    return _status(status, reason, path=str(path), identity=identity)
def check_routes(root, routes):
    if root is None or routes is None: return _status("UNVERIFIED", "routes-not-supplied", scan=None)
    scan = scan_routes(root, routes)
    return (_status("PASS", "routes-complete-and-valid", scan=scan) if scan["status"] == "PASS"
            else _status("FAIL", "route-gap-or-invalid-route", scan=scan))
def check_hook_contract(contract=None, checker=None):
    if checker is not None:
        try:
            contract = checker()
        except Exception as exc:
            return _status("FAIL", "hook-checker-error", detail=str(exc))
    if isinstance(contract, (Path, str)) and Path(contract).is_file():
        try:
            contract = json.loads(Path(contract).read_text(encoding="utf8"))
        except (OSError, ValueError, UnicodeError) as exc:
            return _status("FAIL", "hook-contract-unreadable", detail=str(exc))
    if isinstance(contract, dict):
        value = str(contract.get("status")).upper()
        if value not in ("PASS","FAIL","UNVERIFIED"):
            value = contract.get("verified") if type(contract.get("verified")) is bool else None
        if value is None and "expected" in contract and "actual" in contract:
            return _status("PASS" if contract["expected"] == contract["actual"] else "FAIL", "hook-contract-comparison", evidence=contract)
        if value is None and isinstance(contract.get("required"), list) and isinstance(contract.get("present"), list):
            missing = sorted(set(contract["required"]) - set(contract["present"]))
            return _status("FAIL" if missing else "PASS", "hook-contract-membership", missing=missing, evidence=contract)
    else: value = contract
    status = ("PASS" if value else "FAIL") if type(value) is bool else str(value).upper()
    if status in ("PASS", "FAIL", "UNVERIFIED"):
        return _status(status, "injected-hook-contract", **({"evidence": contract} if isinstance(contract, dict) else {}))
    return _status("UNVERIFIED", "hook-contract-not-supplied" if contract is None else "hook-contract-shape-unrecognized")
def check_size(total_size=None, *, source=None, limit=MAX_BYTES):
    if total_size is None and source is not None:
        path = Path(source)
        try:
            info = path.lstat()
            if _is_link(path):
                return _status("FAIL", "size-source-is-symlink")
            if stat.S_ISREG(info.st_mode):
                total_size = info.st_size
            elif path.is_dir():
                total_size = 0
                for folder, dirs, names in os.walk(path):
                    parent = Path(folder)
                    if any(_is_link(parent/n) for n in dirs + names) or any(not (parent/n).is_file() for n in names):
                        total_size = None; break
                    total_size += sum((parent/n).stat().st_size for n in names)
        except OSError as exc:
            return _status("FAIL", "size-source-unreadable", detail=str(exc))
    if type(total_size) is not int or total_size < 0:
        return _status("UNVERIFIED", "total-size-not-supplied")
    return (_status("PASS", "total-size-within-limit", bytes=total_size, limit=limit) if total_size <= limit
            else _status("FAIL", "total-size-over-limit", bytes=total_size, limit=limit))
def preflight(root=None, routes=None, package=None, expected_sha256=None, hook_contract=None, total_size=None, *,
              package_path=None, route_root=None, route_json=None, hook_checker=None, total_bytes=None):
    package = package_path if package is None else package
    checks = dict(package=check_package(package, expected_sha256), hooks=check_hook_contract(hook_contract, hook_checker),
                  size=check_size(total_bytes if total_size is None else total_size, source=package),
                  routes=check_routes(route_root if root is None else root, route_json if routes is None else routes))
    statuses = {v["status"] for v in checks.values()}
    return dict(format=FORMAT, status=next(s for s in ("FAIL", "UNVERIFIED", "PASS") if s in statuses), checks=checks,
                package_sha256=(checks["package"]["identity"] or {}).get("sha256"), total_bytes=checks["size"].get("bytes"),
                claims=dict(baseline="UNVERIFIED", live_machine="UNVERIFIED"), write_performed=False)
run_preflight = preflight
# Actions describe player intent; the observer must resolve the *current* visible control.
ACTIONS = {
    "W1": "title new author init move encounter fork profile com300 unavailable duplicate missing-art save warm-title-load cold-title-load next",
    "W2": "choose-first choose-second gated-refusal shop buy use time-cross event-or-silence cancel sleep next-day yesterday-load change-choice next-day-again",
    "aunn-COM300": "menu-overseas births-one births-many reload-count equip-A equip-B area-low area-high area-out expression pose back99 reconfirm angry normal default-author off",
    "U62094": "battle wait fast-forward review next", "U62140": "daily wait fast-forward review next",
    "U63398": "battle wait fast-forward review next",
    "lily-U57361": "lover302 invalid retry " + " ".join(f"restore-then-choose-{n}" for n in range(10)) + " cancel text narration-0 narration-1 narration-2 narration-3 map-refresh",
    "slots": "save-A change save-B warm-A warm-B warm-A2 cold-A cold-B cold-A2 next",
    "wait": "pure-resume stale-reply mixed-refuse dynamic-refuse interrupted corrupt mod-missing previous",
    "U70728": "sentence condition pool insert-conflict relocate stale-refusal unencodable-refusal human-confirm mount trigger review restore",
    "FONT_AA_49": "trigger show follow-frame clear close cancel reload change-event",
}
POOLS = {"U62094": 10, "U62140": 19, "U63398": 3}
for unit, count in POOLS.items(): ACTIONS[unit] += " " + " ".join(f"play-legal-history-{n+1}" for n in range(count))
FIELDS = "input output options wait effects state rng".split()
class Gap(ValueError): pass
class Difference(Exception): pass

def need(condition, why):
    if not condition: raise Gap(why)

def diff(a, b, path):
    if type(a) is type(b):
        if isinstance(a, (list, dict)):
            keys = dict.fromkeys([*a, *b]) if isinstance(a, dict) else range(max(len(a), len(b)))
            for k in keys:
                has = (lambda v: k in v) if isinstance(a, dict) else (lambda v: k < len(v))
                if not (has(a) and has(b)):
                    raise Difference(f"{path}/{k}: REF={a[k] if has(a) else '<missing>'!r} NEXT={b[k] if has(b) else '<missing>'!r}")
                diff(a[k], b[k], f"{path}/{k}")
            return
        if a == b:
            return
    raise Difference(f"{path}: REF={a!r} NEXT={b!r}")

def _refused_edit(doc, revision, edit, expected):
    try:
        doc.propose(revision, [edit])
    except AuthoringError as exc:
        diff(expected, exc.code, "U70728/rejection")
        return exc.code
    raise Difference(f"U70728: accepted edit requiring {expected}")


def _byte_roundtrip(doc, offset):
    """Exercise the same preview and apply paths without writing the author's file."""
    raw = doc.data
    edit = Edit(offset, offset + 1, "A", "B")
    preview = doc.propose(doc.revision, [edit])
    edited = doc.edit(doc.revision, [edit])
    changed = SourceDocument.load(edited, doc.encoding)
    diff(doc.revision, preview.before_revision, "U70728/preview-before")
    diff(changed.revision, preview.after_revision, "U70728/preview-after")
    diff(True, preview.data == edited, "U70728/preview-apply")
    # Report only byte coordinates and hashes, never the surrounding manuscript.
    diff(True, doc.edit(doc.revision, []) == raw, "U70728/empty-save")
    diff(len(raw), len(edited), "U70728/length")
    diff(b"A", raw[offset:offset+1], "U70728/anchor")
    diff(b"B", edited[offset:offset+1], "U70728/replacement")
    changes = [i for i, (before, after) in enumerate(zip(raw, edited)) if before != after]
    diff([offset], changes, "U70728/one-byte")
    restored = changed.edit(changed.revision, [Edit(offset, offset+1, "B", "A")])
    diff(True, restored == raw, "U70728/restore")
    # Insert a line after the anchor so a stale patch still matches the old text.
    external = SourceDocument.load(raw + "\r\n; external\r\n".encode(doc.encoding), doc.encoding)
    refused = [_refused_edit(external, doc.revision, edit, "conflict")]
    if doc.encoding == "cp932":
        refused.append(_refused_edit(doc, doc.revision, Edit(offset, offset+1, "A", "\U0001f642"), "encoding"))
    return dict(encoding=doc.encoding, sha256=doc.revision, changedOffsets=changes,
                editedSha256=changed.revision, refused=refused)


def story_roundtrip(path, offset, encoding, *, evidence=None):
    need(path and path.is_file() and path.suffix.lower() == ".story" and offset is not None,
         "U70728: provide a CP932 .story and its source-anchored --offset (ASCII A)")
    doc = SourceDocument.load(path.read_bytes(), encoding)
    need(doc.encoding == "cp932", "U70728: CP932 .story required")
    result = _byte_roundtrip(doc, offset)
    need(digest(path) == doc.revision, "U70728: source changed during byte check")
    if evidence is not None:
        evidence.update(result)
    return doc.revision

@contextmanager
def capture(driver, request, directory):
    directory.mkdir()
    preset = request["preset"]
    if preset: request["preset"] = str(shutil.copyfile(preset, directory / "initial.sav"))
    request["store"] = str(directory)
    if request["side"] == "NEXT":
        request["launch"] = [sys.executable, "-B", str(Path(__file__).resolve()), "--native-instance", request["entry"], request["game"], request["package"], str(directory)]
    command = ([sys.executable, "-B", "-X", "utf8"] if driver.suffix.lower() == ".py" else []) + [str(driver.resolve())]
    # EDGE_VERIFY: actual REF and NEXT observers must expose GUI controls, source spans and nondestructive full RNG snapshots via this stdio boundary.
    with subprocess.Popen(command, cwd=directory, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf8") as proc:
        with proc.stdin as feed:
            print(json.dumps(request), file=feed, flush=True)
            def frames():
                for step in request["steps"]:
                    print(json.dumps(step), file=feed, flush=True)
                    line = proc.stdout.readline()
                    need(line, f"{request['side']}/{step}: observer returned no frame")
                    yield json.loads(line)
            yield frames()
        need(not proc.stdout.read().strip() and proc.wait() == 0, f"{request['side']}: observer did not close cleanly")

def compare(scene, seed, steps, left, right, identity, preset, pools, actors, ran=None):
    left, right = iter(left), iter(right)
    snapshots, instances = {}, {"REF": [], "NEXT": []}
    for i, step in enumerate(["start", *steps]):
        where = f"{scene}/{seed}/{i}:{step}"
        a, b = next(left, None), next(right, None)
        for side, r in (("REF", a), ("NEXT", b)):
            need(isinstance(r, dict) and r.get("step") == step and r.get("source") and r.get("evidence"), f"{where}: {side} unbound step")
            need(all(k in r for k in FIELDS) and r["state"] and isinstance(r["output"], list), f"{where}: {side} incomplete frame")
            rng = r["rng"]
            need(rng["algorithm"] and len(rng["words"]) == rng["wordCount"] and rng["wordCount"] > 0 and 0 <= rng["cursor"] <= len(rng["words"]) and "next" in rng and isinstance(rng["draws"], list), f"{where}: {side} incomplete RNG")
            if i == 0:
                need(r["side"] == side and r["scene"] == scene and r["seed"] == seed and r["gui"] is True and r["ai"] is False and r["isolated"] is True and r["identity"] == identity[side] and r["presetSha256"] == preset and "clock" in r["state"], f"{where}: {side} initial identity")
            if scene == "slots" and step.startswith(("warm-", "cold-")):
                instances[side].append(r["instance"])
        if i == 0 and ran is not None: ran.add(seed)
        pos = f"{where} [{a['source']} / {b['source']}; input={a['input']!r}; {a['evidence']} / {b['evidence']}]"
        for key in FIELDS:
            diff(a[key], b[key], pos + "/" + key)
        state = b["state"]
        if scene == "aunn-COM300" and step in ("births-one","births-many","reload-count"): need({"CFLAG:9170","CFLAG:9171"} <= state.keys(), pos + ": missing separate live counters")
        if scene == "W1" and step == "save": snapshots["W1"] = state["savedWorld"]
        if scene == "W1" and step in ("warm-title-load","cold-title-load"): diff(snapshots["W1"], state["savedWorld"], pos + "/resume")
        if scene == "W2" and step == "cancel": snapshots["day"] = state["day"]
        if scene == "W2" and step in ("next-day","next-day-again"): diff(snapshots["day"]+1, state["day"], pos + "/day")
        if scene == "U70728" and step == "human-confirm": need(state["confirmedBy"] == "local-player" and state["diffShown"], pos + ": missing player approval")
        if scene == "lily-U57361" and step == "retry":
            diff(list(range(10)), [x["value"] for x in b["options"]], pos + "/visible-buttons")
        if scene == "lily-U57361" and step.startswith("restore-then-choose-"):
            diff(int(step.rsplit("-",1)[1]), b["input"]["value"], pos + "/selected")
        if scene in POOLS:
            for draw in b["rng"]["draws"]:
                need(all(k in draw for k in ("site", "bound", "value", "group", "cursor", "next")) and 0 <= draw["value"] < draw["bound"], pos + ": invalid draw")
                if draw.get("unit") == scene: pools[scene].add(draw["site"])
        if scene == "slots" and step.startswith(("save-", "warm-", "cold-")):
            slot = step.split("-")[1][0]
            value = state["savedWorld"]
            need(all(k in value for k in ("actor", "author", "time", "room", "items", "flags", "rng")), pos + ": incomplete slot")
            if step.startswith("save"):
                snapshots[slot] = value
            else:
                diff(snapshots[slot], value, pos + "/restored")
        if scene.startswith("gui-") and step in ("dispatch", "cold-read"):
            actor, slot = int(state["actor"]), int(state["slot"])
            wanted = scene[4:].split("/")
            need(actor == int(wanted[0]) and (not wanted[1].isdigit() or slot == int(wanted[1])), pos + ": wrong GUI slot")
            if scene in actors: diff(actors[scene], (actor, slot), pos + "/actor-slot")
            actors[scene] = (actor, slot)
        if scene == "FONT_AA_49" and step in ("show", "follow-frame"):
            need(a["artText"] and b["presentation"] == "CharacterArtPopup" and not b["wrap"] and b["monospace"] is True, pos + ": popup evidence")
            diff(a["artText"], b["artText"], pos + "/artText")
            diff(False, b["inHistory"] or b["inDialogue"], pos + "/text-leak")
        if scene == "FONT_AA_49" and step in ("close", "cancel", "reload", "change-event"):
            diff(False, b["popupVisible"], pos + "/popupVisible")
    need(next(left, None) is None and next(right, None) is None, f"{scene}/{seed}: unexpected trailing frame")
    if scene == "slots":
        need(snapshots["A"] != snapshots["B"] and all(len(set(p[:3])) == 1 and len(set(p)) == 4 for p in instances.values()), f"{scene}/{seed}: cold A/B/A or distinct slots not demonstrated")

def main(argv=None):
    if argv is None and sys.argv[1:2] == ["--native-instance"]:
        from tools.modern_entry import verify_modern_entries
        from tools.n01.launch import prepare
        from tools.run_player import host_command
        host, game, package, store = map(Path, sys.argv[2:])
        verify_modern_entries(host)
        with prepare(game, package, store/"saves") as session:
            options = ["--next-control=" + str(store/"control"), "--next-trial-acceptance"]
            return session.run(host_command(host, os.environ["GODOT_BIN"], session.game, [], options), cwd=host, env=session.env)
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ("root", "routes", "hook-contract", "ref-driver", "next-driver", "story", "preset", "sources", "inputs", "source","out","package"):
        p.add_argument("--"+flag, type=Path)
    for name, env in (("reference", "PA_REF"), ("host", "PA_NEXT"), ("bundle", "PA_BUNDLE"), ("game", "PA_GAME")):
        p.add_argument("--"+name, type=Path, default=os.environ.get(env))
    pa = os.environ.get("PA_OUT")
    p.set_defaults(source=os.environ.get("PA_SOURCE"), inputs=os.environ.get("INPUT_ROOT"))
    if pa: p.set_defaults(sources=Path(pa)/"W1/sources.csv", out=Path(pa)/"W5", package=Path(pa)/"W4/native.etw")
    p.add_argument("--measure-final", action="store_true", help="Run the existing eight-window final benchmark on this candidate")
    for flag, typ in (("expected-sha256",str),("total-size",int),("offset",int),("encoding",str)): p.add_argument("--"+flag,type=typ)
    p.set_defaults(encoding="cp932")
    p.add_argument("--seeds", type=int, nargs=2, default=SEEDS)
    p.add_argument("--author", action="append", help="actor/slot; 4–5 samples, including 120/default, 120/overseas, 97/1")
    args = p.parse_args(argv)
    if any(x is not None for x in (args.root, args.routes, args.hook_contract, args.total_size)) or (args.expected_sha256 and not args.ref_driver):
        report = preflight(args.root,args.routes,args.package,args.expected_sha256,args.hook_contract,args.total_size)
        print(json.dumps(report, ensure_ascii=False))
        return {"PASS":0, "FAIL":1, "UNVERIFIED":2}[report["status"]]
    authors = args.author or ["120/default","120/overseas","97/1","72/0"]
    if tuple(args.seeds) != SEEDS or not (4 <= len(set(authors)) == len(authors) <= 5 and {"120/default","120/overseas","97/1"} <= set(authors)):
        p.error("W5 requires both fixed seeds and 4–5 distinct representative GUI slots")
    gaps, done, ran, pools, actors = [], [], set(), {s:set() for s in POOLS}, {}
    scenes = {**ACTIONS, **{"gui-"+a:"menu enter dispatch body-or-silence return exit cold-read public-callback mod-A mod-B" for a in authors}}
    story_bytes = {}
    try:
        try:
            story = story_roundtrip(args.story, args.offset, args.encoding, evidence=story_bytes)
            done.append("U70728-byte")
        except (Gap, AuthoringError, OSError) as e:
            gaps.append(str(e)); story = None
        if args.package and args.package.is_file() and args.sources and args.inputs:
            routes = scan_author_slots(args.package, args.sources, args.inputs, source=args.source)
            if routes["exit_code"] == 1: raise Difference("W4 route failure: "+str(routes.get("first_gap",routes["summary"])))
            if routes["exit_code"] or not routes["denominator"]["match"] or routes["summary"]["author_body_missing"]: gaps.append("W4: routes incomplete")
            else: done.append("W4-routes")
        else: gaps.append("W4: --package/--sources/--inputs")
        if args.measure_final and args.package and args.package.is_file():
            code = subprocess.call([sys.executable, "-B", str(ROOT/"tools/benchmark_kojo.py"), "--package", str(args.package), "--stage", "final"])
            if code == 1: raise Difference("final performance limits exceeded")
            if code: gaps.append("final performance: UNVERIFIED")
            else: done.append("final-performance")
        else: gaps.append("final performance: --measure-final with real candidate")
        entries = (args.reference, args.host, args.bundle, args.game, args.package, args.ref_driver, args.next_driver)
        if args.out and all(x and x.exists() for x in entries):
            pkg = digest(args.package)
            if args.expected_sha256: diff(args.expected_sha256.lower(), pkg, "W4/pinned-package")
            diff(pkg, digest(args.bundle/"mount/n01/native.etw"), "W4/package")
            dll = ".godot/mono/temp/bin/Debug/gemuera-c#.dll"
            diff(digest(args.host/dll), digest(args.bundle/"host"/dll), "W4/host")
            identity = {"REF": digest(args.reference), "NEXT": pkg}
            if os.environ.get("PA_REF_SHA256"): diff(os.environ["PA_REF_SHA256"].lower(), identity["REF"], "reference executable")
            args.out.mkdir(parents=True, exist_ok=True)
            folder = Path(tempfile.mkdtemp(dir=args.out.resolve(), prefix="paired-"))
            for scene, actions in scenes.items():
                for seed in SEEDS:
                    try:
                        if scene == "U70728": need(story, "no verified U70728 .story/offset")
                        preset = args.preset if scene in POOLS else None
                        with ExitStack() as stack:
                            rows = []
                            for side, driver in (("REF", args.ref_driver),("NEXT", args.next_driver)):
                                req = dict(side=side, scene=scene, seed=seed, steps=["start",*actions.split()], preset=preset, identity=identity[side], storySha256=story, story=str(args.story.resolve()) if args.story else None, entry=str((args.reference if side == "REF" else args.host).resolve()), source=str(args.source.resolve()) if args.source else None, package=str(args.package.resolve()), game=str(args.game.resolve()), bundle=str(args.bundle.resolve()))
                                rows.append(stack.enter_context(capture(driver, req, folder/f"{len(done)}-{seed}-{scene.replace('/','_')}-{side}")))
                            compare(scene,seed,actions.split(),*rows,identity,digest(preset) if preset else None,pools,actors,ran)
                        done.append(f"{scene}/{seed}")
                    except (KeyError, ValueError, TypeError, OSError) as e:
                        gaps.append(f"{scene}/{seed}: {e}")
            for scene, count in POOLS.items():
                if len(pools[scene]) != count: gaps.append(f"{scene}: {len(pools[scene])}/{count} distinct natural pool sites")
            if len(set(actors.values())) != len(authors): gaps.append("GUI: repeated or absent actor/slot")
        else: gaps.append("UNVERIFIED paired scenes: "+", ".join(scenes))
    except Difference as e:
        print(json.dumps(dict(status="FAIL", firstDifference=str(e), completed=done, seeds=sorted(ran),
                              storyBytes=story_bytes or None), ensure_ascii=False)); return 1
    except (KeyError, ValueError, OSError) as e:
        gaps.append(str(e))
    print(json.dumps(dict(status="UNVERIFIED" if gaps else "PASS", completed=done, seeds=sorted(ran),
                          storyBytes=story_bytes or None, missing=gaps), ensure_ascii=False))
    return 2 if gaps else 0

if __name__ == "__main__":
    sys.exit(main())
