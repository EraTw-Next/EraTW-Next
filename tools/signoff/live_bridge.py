"""W5 paired GUI observations. Real stdio observers, not game executables, accept
phase_a_e2e's request followed by one JSON player intent per line. They must
seed before the first draw, use private saves, and report live source/evidence,
state, complete RNG and presentation events. A signoff frame must identify its
live engine in evidence.enginePid (scripted REF launchers set PA_REF_IMAGE).
"""
from __future__ import annotations
import argparse, itertools, json, math, os, shutil, signal, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor, TimeoutError
from contextlib import ExitStack, contextmanager
from pathlib import Path

if not __package__: sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools import phase_a_e2e as w5
from tools.signoff.package_rc import engine_path
SIDES = ("REF", "NEXT")
AUTHORS = ("120/default", "120/overseas", "97/1", "72/0")
GUI = "menu enter dispatch body-or-silence return exit cold-read public-callback mod-A mod-B"


@contextmanager
def _tree(command, cwd, env):
    """Own a POSIX process group or assign the suspended Windows observer to a job."""
    win = os.name == "nt"
    job = proc = None
    assigned = False
    if win:
        import ctypes
        k = ctypes.WinDLL("kernel32", use_last_error=True)
        k.CreateJobObjectW.restype = ctypes.c_void_p
        job = ctypes.c_void_p(k.CreateJobObjectW(None, None))
        if not job: raise ctypes.WinError(ctypes.get_last_error())
    try:
        flags = {"creationflags": 0x4 | subprocess.CREATE_NO_WINDOW} if win else {"start_new_session": True}
        proc = subprocess.Popen(command, cwd=cwd, env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                text=True, encoding="utf-8", **flags)
        if win:
            handle = ctypes.c_void_p(int(proc._handle))
            if not k.AssignProcessToJobObject(job, handle): raise ctypes.WinError(ctypes.get_last_error())
            assigned = True
            if ctypes.WinDLL("ntdll").NtResumeProcess(handle) < 0: raise OSError("cannot resume observer")
        yield proc, job
    finally:
        if job:
            k.TerminateJobObject(job, 1)
            k.CloseHandle(job)
        elif proc:
            try: os.killpg(proc.pid, signal.SIGKILL)
            except ProcessLookupError: pass
        if proc:
            if win and not assigned and proc.poll() is None: proc.kill()
            proc.wait()
            try: proc.stdin.close()
            except BrokenPipeError: pass  # preserve a first difference/timeout if the other side exited
            proc.stdout.close()


def _live_image(frame, req, proc, job):
    """Bind the observation to a running engine in this observer's own tree."""
    e = frame.get("evidence")
    pid = e.get("enginePid") if isinstance(e, dict) else None
    label = req["side"] + ": missing live engine PID/image evidence"
    w5.need(type(pid) is int and 0 < pid < 2**31, label)
    expected = Path(req["godot"] if req["side"] == "NEXT" else os.getenv("PA_REF_IMAGE", req["entry"]))
    if os.name == "nt":
        import ctypes
        k = ctypes.WinDLL("kernel32", use_last_error=True)
        k.OpenProcess.restype = ctypes.c_void_p
        h = ctypes.c_void_p(k.OpenProcess(0x1000, False, pid))
        w5.need(h, label)
        try:
            member, size, name = ctypes.c_int(), ctypes.c_ulong(32768), ctypes.create_unicode_buffer(32768)
            w5.need(k.IsProcessInJob(h, job, ctypes.byref(member)) and member.value
                    and k.QueryFullProcessImageNameW(h, 0, name, ctypes.byref(size)), label)
            actual = Path(name.value)
        finally: k.CloseHandle(h)
    elif sys.platform.startswith("linux"):
        w5.need(os.getpgid(pid) == proc.pid, label)
        actual = Path(f"/proc/{pid}/exe")
    else:
        raise w5.Gap(f"{req['side']}: live image evidence unavailable on {sys.platform}")
    w5.need(actual.is_file() and expected.samefile(actual), label)


def _exchange(tree, req, step):
    proc, job = tree
    if step is None:
        proc.stdin.close()
        extra = proc.stdout.read()
        w5.need(not extra.strip() and proc.wait() == 0, f"{req['side']}: trailing output or abnormal close")
        return
    if step == "start":
        proc.stdin.write(json.dumps(req, ensure_ascii=False) + "\n")
    proc.stdin.write(json.dumps(step) + "\n")
    proc.stdin.flush()
    line = proc.stdout.readline()
    w5.need(line.endswith("\n"), f"{req['side']}/{step}: incomplete observation")
    frame = json.loads(line)
    if req.get("requireLive"):
        w5.need(isinstance(frame, dict), "observer frame not an object")
        _live_image(frame, req, proc, job)
    return frame

def paired(requests, drivers, folder, identity, preset_hash, pools, actors, ran, timeout=15.0):
    """Drive exactly one scene/seed. Only the comparison consumes the next pair."""
    base = requests["REF"]
    scene, seed, steps = base["scene"], base["seed"], base["steps"]
    w5.need(math.isfinite(timeout) and timeout > 0, "invalid step timeout")
    with ThreadPoolExecutor(2) as workers, ExitStack() as stack:
        endpoints = {}
        for side in SIDES:
            req = dict(requests[side])
            store = folder / side
            store.mkdir(parents=True)
            req["store"] = str(store.resolve())
            if req.get("preset"): req["preset"] = str(shutil.copyfile(req["preset"], store / "initial.sav"))
            env = dict(os.environ)
            if side == "NEXT":
                env["GODOT_BIN"] = req.get("godot") or env.get("GODOT_BIN") or str(engine_path(Path(req["bundle"])))
                req["launch"] = [sys.executable, "-B", str(Path(w5.__file__).resolve()), "--native-instance",
                                 req["entry"], req["game"], req["package"], req["store"]]
            driver = Path(drivers[side]).resolve()
            cmd = ([sys.executable, "-B", "-X", "utf8"] if driver.suffix.lower() == ".py" else []) + [str(driver)]
            trace = stack.enter_context((store / "frames.jsonl").open("x", encoding="utf-8"))
            endpoints[side] = stack.enter_context(_tree(cmd, store, env)), req, trace

        def pairs():
            for i, step in enumerate([*steps, None]):
                deadline = time.monotonic() + timeout
                jobs = {s: workers.submit(_exchange, *endpoints[s][:2], step) for s in SIDES}
                frames = []
                for s in SIDES:
                    try: frame = jobs[s].result(max(0, deadline - time.monotonic()))
                    except TimeoutError as ex: raise w5.Gap(f"{scene}/{seed}/{step}: {s} timed out") from ex
                    if step is not None:
                        trace = endpoints[s][2]
                        trace.write(json.dumps(frame, ensure_ascii=False) + "\n")
                        trace.flush()
                        frames.append(frame)
                if step is None: return
                a, b = frames
                w5.need(all(isinstance(r, dict) and r.get("source") and r.get("evidence") and r.get("step") == step for r in frames),
                        f"{scene}/{seed}/{step}: missing bound live observation")
                if any("popupEvents" in r for r in frames):
                    where = f"{scene}/{seed}/{i}:{step} [{a.get('source')} / {b.get('source')}]"
                    w5.need(all("popupEvents" in r for r in frames), where + ": incomplete popup evidence")
                    w5.diff(a["popupEvents"], b["popupEvents"], where + "/popupEvents")
                yield a, b
        l, r = itertools.tee(pairs())
        w5.compare(scene, seed, steps[1:], (a for a, _ in l), (b for _, b in r),
                   identity, preset_hash, pools, actors, ran)


def paths(args):
    bundle = args.bundle
    mounted = bundle / "mount/n01/native.etw" if bundle else None
    published = Path(os.environ["PA_OUT"]) / "W4/native.etw" if os.getenv("PA_OUT") else None
    package = args.package or (published if published and published.is_file() else mounted)
    host = args.host or (bundle / "host" if bundle else None)
    engine = engine_path(bundle) if bundle else None
    if bundle and args.godot and (bundle / "engine" / args.godot.name).is_file():
        engine = bundle / "engine" / args.godot.name
    godot = args.godot or engine
    dll = Path(".godot/mono/temp/bin/Debug/gemuera-c#.dll")
    files = {"PA_REF":args.reference, "native.etw":package, "PA_BUNDLE/mount":mounted,
             "PA_REF_DRIVER":args.ref_driver, "PA_NEXT_DRIVER":args.next_driver, "GODOT_BIN":godot,
             "bundle engine":engine, "PA_NEXT host":host/dll if host else None,
             "bundle host":bundle/"host"/dll if bundle else None}
    missing = [k for k, v in files.items() if not v or not v.is_file()]
    if not bundle or not bundle.is_dir(): missing.append("PA_BUNDLE")
    if not args.game or not (args.game/"CSV").is_dir(): missing.append("PA_GAME/CSV")
    w5.need(not missing, "missing: " + ", ".join(missing))
    w5.need(set(args.game.iterdir()) == {args.game/"CSV"}, "PA_GAME not CSV-only")
    w5.need(package.name.lower() == "native.etw" and args.expected_sha256, "formal native.etw and independent SHA-256 required")
    check = w5.check_package(package, args.expected_sha256)
    if check["reason"] == "package-sha256-mismatch": raise w5.Difference(check["reason"])
    w5.need(check["status"] == "PASS", check["reason"])
    pin = check["identity"]["sha256"]
    w5.diff(pin, w5.digest(mounted), "mounted package digest")
    receipt = json.loads(Path(str(package)+".report.json").read_text(encoding="utf-8-sig"))
    w5.need(isinstance(receipt, dict) and receipt.get("publishable") is not False
            and receipt.get("bootable") is True and receipt.get("titleBound") is True and receipt.get("compiledUnits", 0) > 0
            and receipt.get("fileBytes") == package.stat().st_size and package.stat().st_size >= 128, "no bootable same-size formal package receipt")
    for left, right, label in ((host/dll,bundle/"host"/dll,"host"), (godot,engine,"engine")):
        if not left.samefile(right): w5.diff(w5.digest(left), w5.digest(right), label+" digest")
    identity = {"REF": w5.digest(args.reference), "NEXT": pin}
    if os.getenv("PA_REF_SHA256"): w5.diff(os.environ["PA_REF_SHA256"].lower(), identity["REF"], "REF digest")
    return package, host, godot, identity


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    for flag, env in (("reference","PA_REF"), ("bundle","PA_BUNDLE"), ("host","PA_NEXT"), ("game","PA_GAME"),
                      ("godot","GODOT_BIN"), ("ref-driver","PA_REF_DRIVER"), ("next-driver","PA_NEXT_DRIVER"),
                      ("source","PA_SOURCE"), ("story","PA_STORY"), ("preset","PA_PRESET")):
        p.add_argument("--"+flag, type=Path, default=os.getenv(env))
    p.add_argument("--package", "--pack", type=Path)
    p.add_argument("--out", type=Path)
    p.add_argument("--expected-sha256", default=os.getenv("PA_PACKAGE_SHA256"))
    p.add_argument("--offset", type=int, default=os.getenv("PA_STORY_OFFSET"))
    p.add_argument("--encoding", choices=["cp932"], default="cp932")
    p.add_argument("--timeout", type=float, default=15)
    p.add_argument("--seeds", nargs=2, type=int, default=w5.SEEDS)
    p.add_argument("--author", action="append")
    args = p.parse_args(argv)
    done, ran, actors, pools = [], set(), {}, {s:set() for s in w5.POOLS}
    report = dict(status="UNVERIFIED", completed=done)
    try:
        package, host, godot, identity = paths(args)
        if os.name == "posix":
            for label, path in (("GODOT_BIN", godot), ("PA_REF_DRIVER", args.ref_driver),
                                ("PA_NEXT_DRIVER", args.next_driver)):
                via_python = label != "GODOT_BIN" and path.suffix.lower() == ".py"
                w5.need(via_python or os.access(path, os.X_OK), f"{label}: missing execute permission: {path}")
        w5.need(args.story and args.story.suffix.lower()==".story", "missing original CP932 .story")
        story = w5.story_roundtrip(args.story, args.offset, args.encoding)
        done.append("U70728-byte")
        authors = args.author or AUTHORS
        w5.need(tuple(args.seeds)==w5.SEEDS and 4 <= len(set(authors)) == len(authors) <= 5
                and set(AUTHORS[:3]) <= set(authors), "both W5 seeds and 4-5 distinct author slots required")
        scenes = {**w5.ACTIONS, **{"gui-"+a:GUI for a in authors}}
        output = args.out or (Path(os.environ["PA_OUT"])/"W5" if os.getenv("PA_OUT") else None)
        if output: output.mkdir(parents=True, exist_ok=True)
        folder = Path(tempfile.mkdtemp(dir=output, prefix="live-")).resolve()
        report["traces"] = str(folder)
        drivers = dict(REF=args.ref_driver, NEXT=args.next_driver)
        for n, (scene, actions) in enumerate(scenes.items()):
            preset = args.preset if scene in w5.POOLS else None
            if scene in w5.POOLS: w5.need(preset and preset.is_file(), f"{scene}: missing legal initial save")
            preset_hash = w5.digest(preset) if preset else None
            for seed in args.seeds:
                requests = {side:dict(side=side, scene=scene, seed=seed, requireLive=True, steps=["start", *actions.split()],
                    preset=str(preset.resolve()) if preset else None, identity=identity[side], storySha256=story,
                    story=str(args.story.resolve()), entry=str((args.reference if side=="REF" else host).resolve()),
                    source=str(args.source.resolve()) if args.source else None, package=str(package.resolve()),
                    game=str(args.game.resolve()), bundle=str(args.bundle.resolve()), godot=str(godot.resolve())) for side in SIDES}
                paired(requests, drivers, folder/f"{n}-{seed}", identity, preset_hash, pools, actors, ran, args.timeout)
                done.append(f"{scene}/{seed}")
        w5.need(all(len(pools[s]) == n for s,n in w5.POOLS.items()), "32 natural pool sites not demonstrated")
        w5.need(len(set(actors.values())) == len(authors), "distinct GUI author slots not demonstrated")
        report["status"] = "PASS"
    except w5.Difference as exc:
        report.update(status="FAIL", firstDifference=str(exc))
    except (OSError, ValueError, KeyError, TypeError, w5.AuthoringError) as exc:
        report["missing"] = [str(exc)]
    report["seeds"] = sorted(ran)
    print(json.dumps(report, ensure_ascii=True))
    return {"PASS":0, "FAIL":1, "UNVERIFIED":2}[report["status"]]


if __name__ == "__main__":
    sys.exit(main())
