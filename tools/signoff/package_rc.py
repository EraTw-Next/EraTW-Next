"""Assemble a new private RC from a prebuilt Godot shell and a formal native.etw.

python -B -m tools.signoff.package_rc --build BUILD --pack W4/native.etw
    [--source PA_SOURCE] [--game PA_GAME] [--resources-pak resources.pak]
    [--script-resource art.zip ...] [--media MEDIA] [--out PA_OUT/release-candidate]

The default includes engine/, host/, runtime/python, runtime/dotnet and media.
Supply the independent SHA-256 with --expected-sha256 or PA_PACKAGE_SHA256.
The sealed W4 directory supplies native.etw.f002, the runtime identity and script archives.
The compressed ASCII grids count as scripts. The soundtrack and video count as media.
--external-runtime pins an existing PA_RUNTIME instead. This file doubles as
Play.py. Its --check validates the actual mount without calling Godot. The
manifest counts its own bytes in runtime but does not recursively hash itself.
"""
from __future__ import annotations

import argparse
from contextlib import contextmanager
import hashlib
import json
import lzma
import os
from pathlib import Path, PureWindowsPath
import shutil
import stat
import subprocess
import sys
import tempfile
from zipfile import BadZipFile, ZipFile
import zlib

HERE = Path(__file__).resolve()
PLAY = HERE.name == "Play.py"
ROOT = HERE.parent / "runtime" if PLAY else HERE.parents[2]
if __name__ == "__main__":
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(ROOT))

LIMIT = 171_000_000
MANIFEST = "RELEASE_MANIFEST.json"
NATIVE = "mount/n01/native.etw"
REPORT = "provenance/native.etw.report.json"
F002 = NATIVE + ".f002"
FRAMES = "mount/n01/text/bad-apple.zip"
ARCHIVE = "mount/resources.pak"
PYTHON = "runtime/python/python.exe"
LINUX_PYTHON = "runtime/python/bin/python3"
LINUX_ENGINES = ("engine/Godot_v4.7-stable_mono_linux.x86_64", "engine/Godot_v4.7-stable_mono_linux.arm64")
HOST = "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll"
ENGINE = "engine/Godot_v4.7-stable_mono_win64.exe"
TARGETS = {ENGINE: "win-x64", LINUX_ENGINES[0]: "linux-x64", LINUX_ENGINES[1]: "linux-arm64"}
REGISTRIES = ("N01Compat/CompatDispatch.cs", "KojoHost/W3Boot22IoGfx.cs")
YUAN = "host/Next/media/yuan/yuan-zh.int8.onnx"
REQUIRED = ("host/project.godot", "host/main.tscn", "host/Next/NextWorkbench.tscn", HOST,
            HOST[:-4] + ".deps.json", HOST[:-4] + ".runtimeconfig.json")
# The pinned overlay disables editor plug-ins. Its global script class cache
# contains only gdUnit4 classes and would point to the omitted test add-on.
HOST_ITEMS = ("project.godot", "main.tscn", "first_window.tscn", "main.jpg", "main.jpg.import",
              "config.toml", "config.toml.import", "Scripts", "assets", "src", "Next",
              ".next-overlay.json", ".godot/imported", ".godot/uid_cache.bin", ".godot/mono/temp/bin/Debug")
SKIP = {".git", ".svn", ".pytest_cache", "__pycache__", ".cache", "obj", "logs", "tmp", "sav",
        "n01-saves", "n01-checkpoints", "editor_data", "fixture", "fixtures", "thumbs.db", ".ds_store"}
SUFFIXES = (".tmp", ".temp", ".bak", ".old", ".orig", ".log", ".lock", ".part", ".pdb", ".als",
            ".pyc", ".pyo", ".sav", ".erb", ".erh", ".story", ".swp", "~")
MEDIA = (".ogg", ".mp3", ".flac", ".wav", ".opus", ".mp4", ".webm", ".ogv", ".gif", ".avi", ".m4a")
VIDEO = (".mp4", ".webm", ".gif", ".webp", ".apng")
CHECKED = "Preflight only. Godot was not launched."
ARCHIVE_ERRORS = (OSError, ValueError, BadZipFile, RuntimeError, EOFError, zlib.error, lzma.LZMAError)
ERRORS = (*ARCHIVE_ERRORS, ImportError, subprocess.SubprocessError, KeyError, TypeError)


class Unverified(ValueError):
    """A formal publication or its selected external runtime is unavailable."""


def require(condition, message):
    if not condition:
        raise ValueError(message)


def check_budget(size):
    require(type(size) is int and 0 <= size <= LIMIT, f"invalid script_payload {size} B (limit {LIMIT:,} B)")
    return LIMIT - size


def unwanted(relative):
    name = relative.name.casefold()
    # Registered aliases are part of the binary host hash. The launcher
    # verifies the registry, paired CSV and bytes before mounting the game.
    if relative.parent == Path("mount/tables/CSV") and name.endswith(".als"):
        return False
    if name == "temp":
        return relative.as_posix() != "host/.godot/mono/temp"
    return name in SKIP or name.startswith(("~$", ".#")) or name.endswith(SUFFIXES)


def regular(path):
    info = path.lstat()
    require(not stat.S_ISLNK(info.st_mode) and
            not getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0),
            f"linked file: {path}")
    require(stat.S_ISDIR(info.st_mode) or stat.S_ISREG(info.st_mode), f"special file: {path}")
    return info


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read_object(path):
    with path.open(encoding="utf-8-sig") as stream:
        doc = json.load(stream)
    require(isinstance(doc, dict), f"expected JSON object: {path}")
    return doc


def encode(doc):
    return (json.dumps(doc, ensure_ascii=False, sort_keys=True, indent=2) + "\n").encode("utf-8")


def layer(name):
    name = name.casefold()
    if name.startswith("mount/n01/"):
        return "script_payload"
    if (name == ARCHIVE or name.startswith(("mount/media/", "mount/sound/", "mount/font/", "host/next/media/"))
            or name.startswith("host/") and name.endswith(MEDIA)):
        return "media_assets"
    return "runtime"


def inventory(root):
    files = {}

    def visit(directory):
        for path in sorted(directory.iterdir()):
            relative = path.relative_to(root)
            info = regular(path)
            require(not unwanted(relative), f"temporary or unrelated file: {relative}")
            if stat.S_ISDIR(info.st_mode):
                visit(path)
            elif relative.as_posix() != MANIFEST:
                name = relative.as_posix()
                if name in (ARCHIVE, F002) or name.startswith("mount/n01/text/"):
                    require(not info.st_mode & 0o222, f"writable archive: {name}")
                category = layer(name)
                if category == "media_assets" and name != ARCHIVE:
                    with path.open("rb") as stream:
                        require(stream.read(8) not in (b"ETWKJ001", b"F002AA01"),
                                f"script masquerading as media: {name}")
                files[name] = {"bytes": info.st_size, "sha256": sha256(path), "layer": category}

    visit(root)
    return files


def ledger(files, manifest_size):
    totals = {"script_payload": 0, "runtime": manifest_size, "media_assets": 0}
    for row in files.values():
        totals[row["layer"]] += row["bytes"]
    check_budget(totals["script_payload"])
    return totals


def write_manifest(root, external):
    files = inventory(root)
    size = 0
    # The width of two decimal byte counts can grow when including the manifest.
    while True:
        totals = ledger(files, size)
        raw = encode(dict(format="eratw-rc-1", external_runtime=external, limit_bytes=LIMIT,
                          layers=totals, total_bytes=sum(totals.values()), files=files))
        if size == len(raw):
            (root / MANIFEST).write_bytes(raw)
            return
        size = len(raw)


def engine_path(root):
    """Select by target layout, including when inspecting a foreign RC in CI."""
    choices = (ENGINE, *LINUX_ENGINES) if os.name == "nt" else (*LINUX_ENGINES, ENGINE)
    return next((root / item for item in choices if (root / item).is_file()), root / choices[0])


def check_host(project, engine):
    from tools.compose_gemuera import yuan_assets
    from tools.modern_entry import verify_modern_entries
    from tools.n01 import launch

    verify_modern_entries(launch._local(project))
    assets = yuan_assets(launch._local((project / Path(YUAN).relative_to("host")).parent))
    output = (project / Path(HOST).relative_to("host")).parent
    deps = read_object(output / "gemuera-c#.deps.json")
    require({"Microsoft.ML.OnnxRuntime/1.23.2", "Microsoft.ML.Tokenizers/1.0.2"} <=
            deps.get("libraries", {}).keys(), "host lacks the pinned ONNX Runtime or tokenizer")
    managed = ("GodotSharp.dll", "GEmuera.Core.dll", "EraTW.Next.KojoCore.dll",
               "Microsoft.ML.Tokenizers.dll", "Microsoft.ML.OnnxRuntime.dll", "Google.Protobuf.dll",
               "System.Numerics.Tensors.dll", "Microsoft.Data.Sqlite.dll", "SQLitePCLRaw.core.dll",
               "SQLitePCLRaw.batteries_v2.dll", "SQLitePCLRaw.provider.e_sqlite3.dll", "SkiaSharp.dll")
    rid = TARGETS[engine]
    native = ("onnxruntime", "onnxruntime_providers_shared", "e_sqlite3", "SkiaSharp")
    libraries = {}
    for name in REGISTRIES:
        libraries[name] = sha256(launch._local(project / "Next" / name))
        require(libraries[name] == sha256(ROOT / "integrations/gemuera" / name),
                f"host and native verifier registry differ: {name}")
    for name in (*managed, "gemuera-c#.deps.json", "gemuera-c#.runtimeconfig.json"):
        path = launch._local(output / name)
        require(path.is_file() and path.stat().st_size, f"missing managed assembly: {name}")
        libraries[name] = sha256(path)
    for stem in native:
        name = stem + ".dll" if engine == ENGINE else "lib" + stem + ".so"
        path = launch._local(output / "runtimes" / rid / "native" / name)
        require(path.is_file(), f"missing {rid} library: {name}")
        with path.open("rb") as stream:
            head = stream.read(64)
            if engine == ENGINE:
                stream.seek(int.from_bytes(head[60:64], "little"))
                valid = head[:2] == b"MZ" and stream.read(6) == b"PE\0\0\x64\x86"
            else:
                machine = 183 if rid == "linux-arm64" else 62
                valid = head[:6] == b"\x7fELF\x02\x01" and int.from_bytes(head[18:20], "little") == machine
        require(valid, f"wrong architecture for {rid}: {name}")
        libraries[f"{rid}/{name}"] = sha256(path)
    return dict(host_sha256=sha256(output / Path(HOST).name), yuan_sha256=assets[Path(YUAN).name],
                libraries_sha256=hashlib.sha256(encode(libraries)).hexdigest())


def binaries(root):
    from tools.n01 import launch

    engine = engine_path(root).relative_to(root).as_posix()
    linux = engine in LINUX_ENGINES
    for name in (*REQUIRED, engine):
        path = launch._local(root / name)
        require(path.is_file() and path.stat().st_size, f"missing runtime file: {name}")
    if linux:
        require(os.access(root / engine, os.X_OK), "Godot is not executable")
    pins = check_host(root / "host", engine)
    fxr, clr = ("libhostfxr.so", "libcoreclr.so") if linux else ("hostfxr.dll", "coreclr.dll")
    for pattern in ("host/.godot/imported/*", "engine/GodotSharp/**/*.dll",
                    f"runtime/dotnet/host/fxr/*/{fxr}",
                    f"runtime/dotnet/shared/Microsoft.NETCore.App/9.*/{clr}"):
        require(any(p.is_file() and p.stat().st_size for p in root.glob(pattern)), f"missing {pattern}")
    return dict(pins, engine_sha256=sha256(root / engine), engine=engine)


def check_portable(root, files, linux):
    if linux:
        for entry in ("Play", LINUX_PYTHON):
            require(os.access(root / entry, os.X_OK), f"not executable: {entry}")
    for pth in (root / "runtime/python").rglob("*._pth"):
        for line in pth.read_text(encoding="utf-8-sig").splitlines():
            line = line.strip()
            if not line or line.startswith("#") or line == "import site":
                continue
            path = PureWindowsPath(line)
            require(not path.anchor and ".." not in path.parts, f"non-portable Python search path in {pth.name}")
    if any(name.lower().startswith("mount/media/") and name.lower().endswith(VIDEO) for name in files):
        for tool in (("ffmpeg", "ffprobe") if linux else ("ffmpeg.exe", "ffprobe.exe")):
            require(files.get(f"runtime/ffmpeg/{tool}", {}).get("bytes"), f"missing media decoder: {tool}")
            if linux:
                require(os.access(root / "runtime/ffmpeg" / tool, os.X_OK), f"not executable: {tool}")


def verify_rc(root, *, source=None):
    doc = read_object(root / MANIFEST)
    require(doc.get("format") == "eratw-rc-1" and doc.get("limit_bytes") == LIMIT and
            type(doc.get("external_runtime")) is bool, "invalid release manifest")
    files = inventory(root)
    require(files == doc.get("files"), "file list, layer, size or SHA-256 mismatch")
    totals = ledger(files, (root / MANIFEST).stat().st_size)
    require(totals == doc.get("layers") and sum(totals.values()) == doc.get("total_bytes"),
            "release accounting mismatch")
    external = doc["external_runtime"]
    stamp = read_object(root / "candidate.json")
    linux = stamp.get("engine") in LINUX_ENGINES
    required = ("candidate.json", "EXTERNAL_ASSETS.json", "Play.py", "Play" if linux else "Play.cmd", NATIVE, F002, FRAMES, REPORT,
                "mount/n01/native.identity", "runtime/tools/run_mounted_trial.py", "runtime/tools/n01/launch.py",
                "runtime/tools/n01/publication.py", "runtime/tools/n01/scan_routes.py",
                *(f"runtime/integrations/gemuera/{name}" for name in REGISTRIES),
                "runtime/tools/modern_entry.py", "runtime/integrations/gemuera/NextWorkbench.tscn",
                "runtime/tools/authoring/workbench_bridge.py")
    for name in required + (() if external else (ARCHIVE, LINUX_PYTHON if linux else PYTHON)):
        require(name in files, f"missing RC file: {name}")
    if not external:
        models = [name for name, info in files.items()
                  if name.casefold().endswith(".onnx") or info["sha256"] == stamp.get("yuan_sha256")]
        require(models == [YUAN], "expected exactly one bundled Yuan model")
        check_portable(root, files, linux)
    # Do not import bundled code until the installed inventory has been checked.
    from tools.n01 import launch

    runtime = root
    if external:
        approved = os.getenv("PA_RUNTIME")
        if not approved or not Path(approved).is_dir():
            raise Unverified("external runtime missing: PA_RUNTIME")
        require(Path(approved).is_absolute(), "external runtime requires absolute PA_RUNTIME")
        runtime = launch._local(Path(approved))
        require(not runtime.is_relative_to(root) and not root.is_relative_to(runtime),
                "external runtime must be separate from the RC")
    require(stamp.get("pack_format") == "ETWKJ001" and stamp.get("pack_sha256") == files[NATIVE]["sha256"],
            "candidate identity mismatch")
    from tools.n01 import publication as gate
    require(stamp.get("report_sha256") == files[REPORT]["sha256"], "W3 receipt changed")
    identity = launch._receipt((root / "mount/n01/native.identity").read_text(encoding="ascii"))
    require(identity["packageSha256"] == stamp["pack_sha256"], "RC runtime identity differs from package")
    try:
        report = gate.read_report(root / REPORT)
        gate.check_files(root / NATIVE, report, identity)
    except gate.Unverified as exc:
        raise Unverified(str(exc)) from exc
    require(totals["script_payload"] == report["fileBytes"] + report["requiredSidecarBytes"],
            "unregistered script payload")
    original = launch._local(asset_root(root, runtime, source) / "resources.pak")
    require(original.is_file() and stamp.get("resources_sha256") == sha256(original),
            "original resources.pak missing or changed")
    for key, value in binaries(runtime).items():
        require(stamp.get(key) == value, f"runtime mismatch: {key}")
    return doc, runtime, stamp


def verify_host_selection(project, engine, stamp):
    from tools.n01 import launch

    for key, value in check_host(project, stamp["engine"]).items():
        require(value == stamp[key], f"different prebuilt hosts: {key}")
    require(sha256(launch._local(engine)) == stamp["engine_sha256"], "different Godot builds")


def verified_runtime(pack, expected_sha256, bundle, game=None, *, source=None):
    """One admission for measurements, route signoff and live comparisons."""
    from tools.n01 import launch, publication as gate

    if not bundle or not bundle.is_dir():
        raise gate.Unverified("missing PA_BUNDLE")
    bundle = launch._local(bundle)
    mounted = bundle / NATIVE
    receipt = bundle / REPORT if pack and launch._local(pack) == mounted else None
    tables = bundle / "mount/tables"
    report = gate.verify_candidate(pack, expected_sha256, game=game or tables, report_path=receipt)
    try:
        doc, runtime, stamp = verify_rc(bundle, source=source)
    except Unverified as exc:
        raise gate.Unverified(str(exc)) from exc
    # verify_rc checks the mounted sidecars against this exact receipt.
    receipt = receipt or pack.with_name(pack.name + ".report.json")
    require(stamp["pack_sha256"] == expected_sha256 and stamp["report_sha256"] == gate.digest(receipt),
            "RC package or publication receipt differs from W3")
    if game is not None:
        require(launch._csv(game, binary=True) == launch._csv(tables, binary=True), "RC tables differ from PA_GAME")
    require(doc["layers"]["script_payload"] == report["scriptUpperBound"],
            "RC script size differs from closed W3 budget")
    return report, runtime, stamp


def copy_input(src, dst, *, extensions=None, rid=None):
    """Only traverse ordinary, selected build subtrees. Never follow a junction."""
    if unwanted(dst):
        return
    if stat.S_ISDIR(regular(src).st_mode):
        for entry in sorted(src.iterdir()):
            if rid and src.name == "runtimes" and entry.name != rid:
                continue
            if rid and entry.name == "bin" and src.name in ("Core", "kojo-core"):
                continue  # Project references are already in the host's Debug output.
            copy_input(entry, dst / entry.name, extensions=extensions, rid=rid)
    elif extensions is None or src.suffix.casefold() in extensions:
        dst.parent.mkdir(parents=True, exist_ok=True)
        require(not dst.exists(), f"duplicate destination: {dst.name}")
        shutil.copy(src, dst)


def copy_archive(src, dst):
    from tools.n01 import launch

    src = launch._local(src)
    require(src.is_file() and not unwanted(dst), f"invalid archive: {src}")
    copy_input(src, dst)
    from tools.n01.publication import validate_archive
    validate_archive(dst, media=dst.name == "resources.pak")
    dst.chmod(0o444)


def prepare_game(source, game, temporary):
    from tools.n01 import launch
    from tools.n01.symbols import TABLES

    # Use the same top-level alias selection as the compiler, then submit
    # the exact staged bytes to the launcher's normal binary table checks.
    csv = launch._local(source / "CSV")
    target = temporary / "CSV"
    target.mkdir(parents=True)
    for item in csv.iterdir():
        if item.name.casefold() == "chara" or item.suffix.casefold() == ".csv":
            copy_input(item, target / item.name, extensions={".csv"})
        elif item.suffix.lower() == ".als" and item.name.isascii() and item.stem.upper() in TABLES:
            with (target / item.name).open("xb") as alias:
                alias.write(launch._read(item))
    tables = launch._csv(temporary, binary=True)
    if game is None:
        return temporary
    require(launch._csv(game, binary=True) == tables, "PA_GAME and PA_SOURCE tables differ")
    return game


def runtime_files(stage):
    # Binary verification reads the compatibility layout from the same pinned source tree.
    required = ("tools/run_mounted_trial.py", "tools/modern_entry.py", "tools/compose_gemuera.py",
                "tools/kojo_regex_overlay.py", "tools/mod_vm_hooks.py", "integrations/gemuera/NextWorkbench.tscn",
                *(f"integrations/gemuera/{name}" for name in REGISTRIES),
                *(f"tools/authoring/{name}.py" for name in (
                    "__init__", "__main__", "conservation", "document", "editor_service", "file_lock",
                    "preview_diff", "publication", "recovery", "validation", "workbench_bridge", "workspace")))
    for name in required:
        copy_input(ROOT / name, stage / "runtime" / name)
    for path in (ROOT / "tools/n01").glob("*.py"):
        copy_input(path, stage / "runtime/tools/n01" / path.name)


def copy_runtime(stage, build):
    from tools.n01 import launch

    engine = engine_path(build).relative_to(build).as_posix()
    for name in (*("host/" + item for item in HOST_ITEMS), engine, "engine/GodotSharp",
                 "runtime/python", "runtime/dotnet", "runtime/ffmpeg"):
        src = launch._local(build / name)
        if src.exists():
            copy_input(src, stage / name, rid=TARGETS[engine] if name.startswith("host/") else None)


def copy_shell(stage, build, source, media, resources):
    copy_runtime(stage, build)
    copy_archive(resources, stage / ARCHIVE)
    for name, extensions in (("sound", MEDIA), ("font", (".ttf", ".ttc", ".otf"))):
        if (source / name).is_dir():
            copy_input(source / name, stage / "mount" / name, extensions=extensions)
    if media is not None:
        require(media.is_dir(), f"missing media root: {media}")
        copy_input(media, stage / "mount/media", extensions=VIDEO + MEDIA + (".csv", ".json", ".png", ".jpg", ".jpeg"))
    for slot in ("snake", "boot"):
        (stage / "mount/media" / slot).mkdir(parents=True, exist_ok=True)


def preflight(stage, build, external, source):
    interpreter = sys.executable if external else stage / (PYTHON if (stage / ENGINE).is_file() else LINUX_PYTHON)
    env = dict(os.environ, PA_RUNTIME=str(build), PA_SOURCE=str(source))
    result = subprocess.run([str(interpreter), "-I", "-B", "-X", "utf8", str(stage / "Play.py"), "--check"],
                            cwd=stage, capture_output=True, text=True, encoding="utf-8", errors="replace",
                            env=env, timeout=600)
    require(result.returncode == 0 and CHECKED in result.stdout,
            f"Play.py --check failed ({result.returncode}): {result.stderr[-1200:]}")
    print(result.stdout.strip())


def assemble(args):
    from tools.n01 import launch, publication as gate
    from tools.n01.character_art import frame_payload
    from tools.run_mounted_trial import register_candidate

    if not args.pack or not args.pack.is_file() or args.pack.name != "native.etw":
        raise Unverified("missing formal native.etw")
    if not args.expected_sha256:
        raise Unverified("missing independent SHA-256 for native.etw")
    if not args.source or not args.build or not args.build.is_dir() or not args.source.is_dir():
        raise Unverified("missing --source/PA_SOURCE or prebuilt --build/PA_RUNTIME")
    build, source, pack, out = map(launch._local, (args.build, args.source, args.pack, args.out))
    game = launch._local(args.game) if args.game else None
    media = launch._local(args.media) if args.media else next(
        (launch._local(p) for p in (build / "media", build / "mount/media") if p.is_dir()), None)
    resources = launch._local(args.resources_pak or source / "resources.pak")
    scripts = [launch._local(p) for p in args.script_resource]
    require(not out.exists(), f"output already exists: {out}")
    # An empty read-only .git mount at a cloud scratch root is not a checkout.
    for marker in (p / ".git" for p in out.parents):
        if marker.is_mount() and marker.is_dir() and not any(marker.iterdir()):
            continue
        require(not os.path.lexists(marker), "RC must be outside Git")
    for path in (build, source, game, media, pack, resources, *scripts):
        require(path is None or not (out.is_relative_to(path) or path.is_relative_to(out)),
                f"output overlaps input: {path}")
    report_path = launch._local(pack.with_name(pack.name + ".report.json"))
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".rc-", dir=out.parent) as tmp:
        stage = Path(tmp) / "release-candidate"
        stage.mkdir()
        mounted = prepare_game(source, game, Path(tmp) / "game")
        try:
            report = gate.verify_candidate(pack, args.expected_sha256, game=mounted)
        except gate.Unverified as exc:
            raise Unverified(str(exc)) from exc
        gate.check_source(report, source)
        require(len({p.name.casefold() for p in scripts}) == len(scripts), "duplicate script resource")
        for path in scripts:
            name = "native.etw.f002" if path.name == "native.etw.f002" else "text/" + path.name
            require(name in report["sidecars"] and sha256(path) == report["sidecars"][name]["sha256"],
                    f"script resource must be bound by W3: {name}")
        if not resources.is_file() or not (source / "resources.pak").is_file():
            raise Unverified("missing original resources.pak")
        original = sha256(source / "resources.pak")
        require(sha256(resources) == original, "resources.pak differs from PA_SOURCE")
        require(hashlib.sha256(frame_payload(source)).hexdigest() == report["sidecars"]["text/bad-apple.zip"]["sha256"],
                "PA_SOURCE/bad frame bytes differ from W3")
        pins = binaries(build)
        stamp = register_candidate(stage, mounted, pack, publication=report)
        require(stamp["pack_sha256"] == args.expected_sha256, "native.etw changed while mounting")
        copy_input(report_path, stage / REPORT)
        require(gate.read_report(stage / REPORT) == report, "W3 receipt changed while mounting")
        stamp.update(report_sha256=sha256(stage / REPORT), resources_sha256=original)
        external = args.external_runtime
        if not external:
            copy_shell(stage, build, source, media, resources)
        else:
            gate.validate_archive(resources, media=True)
        runtime_files(stage)
        copy_input(HERE, stage / "Play.py")
        if pins["engine"] in LINUX_ENGINES:
            cmd = "python3" if external else '"$dir/runtime/python/bin/python3"'
            launcher = stage / "Play"
            launcher.write_text('#!/bin/sh\ndir=${0%/*}\n' + f'exec {cmd} -I -B -X utf8 "$dir/Play.py" "$@"\n',
                                encoding="utf-8", newline="\n")
            launcher.chmod(0o755)
        else:
            cmd = "python" if external else r'"%~dp0runtime\python\python.exe"'
            (stage / "Play.cmd").write_text(f'@echo off\n{cmd} -I -B -X utf8 "%~dp0Play.py" %*\n',
                                            encoding="ascii", newline="\r\n")
        (stage / "candidate.json").write_bytes(encode({**stamp, **pins}))
        (stage / "EXTERNAL_ASSETS.json").write_bytes(encode({
            "mode": "external" if external else "bundled",
            "resources": "PA_SOURCE/resources.pak" if external else ARCHIVE,
            "sound": "PA_SOURCE/sound" if external else "mount/sound",
            "media": "PA_RUNTIME/media" if external else "mount/media",
        }))
        write_manifest(stage, external)
        receipt = read_object(stage / MANIFEST)
        require(receipt["layers"]["script_payload"] == report["fileBytes"] + report["requiredSidecarBytes"],
                "script payload changed while staging")
        preflight(stage, build, external, source)
        require((stage / MANIFEST).read_bytes() == encode(receipt) and inventory(stage) == receipt["files"],
                "preflight modified the RC")
        require(not out.exists(), f"output already exists: {out}")
        stage.rename(out)
    return out


def asset_root(root, runtime, source=None):
    from tools.n01 import launch

    if root != runtime:
        source = source or os.getenv("PA_SOURCE")
        if not source:
            raise Unverified("external resources missing: PA_SOURCE")
        return launch._local(Path(source))
    return root / "mount"


def soundtrack(assets):
    from tools.n01 import launch

    folder = launch.sound_directory(assets)
    if not folder:
        return None
    tracks = [p for p in folder.iterdir() if p.name.casefold() == "bad-apple-audio.mp3"]
    require(len(tracks) <= 1, "ambiguous Bad Apple soundtrack")
    if not tracks:
        return None
    audio = launch._local(tracks[0])
    info = regular(audio)
    require(stat.S_ISREG(info.st_mode) and 0 < info.st_size <= 16 * 1024 * 1024, "invalid Bad Apple audio")
    return audio


@contextmanager
def mounted_media(root, runtime, game, *, source=None):
    """Expose one private archive to the native background and modern media readers."""
    from tools.n01 import launch

    from tools.n01.character_art import frame_names, check_frame
    assets = asset_root(root, runtime, source)
    archive = launch._local(assets / "resources.pak")
    grids = root / FRAMES
    local = game / "resources.pak"
    require(not os.path.lexists(local), "occupied session archive")
    try:
        if archive.is_file():
            shutil.copyfile(archive, local)
        else:
            require(root != runtime, "missing bundled resources.pak")
        if grids.is_file():
            # Only the disposable copy is extended. Never extract archive member paths.
            track = "sound/bad-apple-audio.mp3"
            audio = soundtrack(assets)
            with ZipFile(grids) as frames, ZipFile(local, "a" if local.exists() else "x") as view:
                original = set(view.namelist())
                names = {name.casefold() for name in original}
                for item in frames.infolist():
                    key = item.filename.casefold()
                    require(key not in names and "resources/" + key not in names,
                            "duplicate Bad Apple frame in resources.pak")
                    view.writestr(item.filename, frames.read(item))
                # BadAppleSource tries both path prefixes and both MP3 suffix spellings.
                existing = [name for name in (track, "resources/" + track, track[:-3] + "MP3",
                                               "resources/" + track[:-3] + "MP3") if name in original]
                require(len(existing) <= 1, "ambiguous Bad Apple soundtrack in resources.pak")
                if audio and not existing:
                    view.write(audio, track)
            with ZipFile(local) as view:
                for name in ("bad_apple1.txt", frame_names()[-1]):
                    check_frame(view.read("bad/" + name), name)
                if audio:
                    entry = view.getinfo(existing[0] if existing else track)
                    require(entry.file_size == audio.stat().st_size and view.read(entry) == audio.read_bytes(),
                            "Bad Apple audio mismatch")
        if local.is_file():
            with launch._stable_pack(local):
                yield game
        else:
            yield assets
    finally:
        local.unlink(missing_ok=True)


@contextmanager
def presentation(root, runtime, session):
    """One media mount, platform environment and scene selection for RC and controlled runs."""
    from tools.n01 import launch
    from tools.run_mounted_trial import mounted_presentation

    external = root != runtime
    assets = asset_root(root, runtime)
    media = runtime / "media" if external else assets / "media"
    if external and not media.is_dir():
        media = runtime / "mount/media"
    dotnet = runtime / "runtime/dotnet"
    env = dict(session.env, DOTNET_ROOT=str(dotnet), DOTNET_ROOT_X64=str(dotnet), DOTNET_MULTILEVEL_LOOKUP="0",
               ERATW_N01_LOCAL_LARGE_PACK="384",
               ERATW_AUTHORING_ROOT=str(root / "runtime"), ERATW_AUTHOR_PYTHON=sys.executable)
    if not external:
        env.pop("PA_SOURCE", None)
    for key in ("ERATW_MEDIA_ROOT", "ERATW_SCENE_MEDIA", "ERATW_BOOT_MEDIA", "ERATW_FFMPEG_DIR"):
        env.pop(key, None)
    if (sound := launch.sound_directory(assets)) is not None:
        env["ERATW_N01_SOUND_ROOT"] = str(sound)
    if (media / "snake").is_dir():
        env["ERATW_SCENE_MEDIA"] = str(launch._local(media / "snake"))
    boot = sorted(p for p in (media / "boot").glob("*") if p.is_file() and p.suffix.lower() in VIDEO)
    if boot:
        env["ERATW_BOOT_MEDIA"] = str(launch._local(boot[0]))
    if (runtime / "runtime/ffmpeg").is_dir():
        env["ERATW_FFMPEG_DIR"] = str(launch._local(runtime / "runtime/ffmpeg"))
    options = mounted_presentation(runtime, False, binary=True, media=media)
    with mounted_media(root, runtime, session.game) as selected:
        env["ERATW_MEDIA_ROOT"] = str(selected)
        yield env, options


def controlled_host(root, session, project, godot, render, options, pin):
    """Run an isolated developer or live replay instance against the selected RC."""
    from tools.n01 import launch
    from tools.run_player import host_command

    root = launch._local(root)
    _, runtime, stamp = verify_rc(root)
    verify_host_selection(project, Path(godot), stamp)
    require(pin and stamp["pack_sha256"] == pin == session.env["ERATW_N01_SHA256"],
            "controlled session differs from independent candidate")
    marker = (root / "mount/n01/native.identity").read_text(encoding="ascii")
    require(session.env["ERATW_N01_IDENTITY"] == marker, "controlled session identity mismatch")
    pack = Path(session.env["ERATW_N01_PACK"])
    if pack != root / NATIVE:
        from tools.n01 import publication as gate
        gate.check_files(pack, gate.read_report(root / REPORT), launch._receipt(marker))
    with presentation(root, runtime, session) as (env, mounted):
        command = host_command(project, godot, session.game, render, [*options, *mounted])
        return session.run(command, cwd=project, env=env)


def run_host(root, runtime, data, home, session):
    from tools.n01 import launch
    from tools.run_mounted_trial import preference_directory

    prefs = preference_directory(home)
    host = runtime / "host"
    cmd = [str(engine_path(runtime)), "--path", str(host), "res://Next/NextWorkbench.tscn", "--",
           f"--game-root={session.game}", f"--next-n01-checkpoint-root={data / 'n01-checkpoints'}"]
    with launch.exclusive(prefs.parent / "mounted-player.lock"):
        with presentation(root, runtime, session) as (env, options):
            env["ERATW_N01_PREFERENCES"] = str(prefs)
            return session.run([*cmd, *options], cwd=host, env=env)


def play(root, argv=None, *, source=None):
    parser = argparse.ArgumentParser(description="Verify and play the registered native RC.", allow_abbrev=False)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--data-root", type=Path)
    args = parser.parse_args(argv)
    doc, runtime, stamp = verify_rc(root, source=source)
    from tools.n01 import launch
    from tools.run_mounted_trial import mounted_session, player_directory

    home = Path(os.getenv("LOCALAPPDATA") or os.getenv("XDG_CONFIG_HOME") or Path.home())
    data = launch._local(player_directory(root, home, args.data_root))
    for path in (root, runtime):
        require(not data.is_relative_to(path) and not path.is_relative_to(data), "data overlaps installation")
    require(not any(p.name.casefold() in ("n01-saves", "n01-checkpoints") for p in (data, *data.parents)),
            "choose a player directory above n01-saves")
    marker = (root / "mount/n01/native.identity").read_text(encoding="ascii")
    with tempfile.TemporaryDirectory(prefix="rc-check-") as scratch:
        store = (Path(scratch) if args.check else data) / "n01-saves"
        with mounted_session(root, stamp, store) as session:
            session.verify()
            require(session.env["ERATW_N01_IDENTITY"] == marker, "native.identity mismatch")
            if args.check:
                if FRAMES in doc["files"]:
                    with mounted_media(root, runtime, session.game, source=source):
                        session.verify()
                print(CHECKED, json.dumps(doc["layers"], sort_keys=True))
                return 0
            return run_host(root, runtime, data, home, session)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--build", type=Path, default=os.getenv("PA_RUNTIME"))
    parser.add_argument("--source", type=Path, default=os.getenv("PA_SOURCE"))
    parser.add_argument("--game", type=Path, default=os.getenv("PA_GAME"))
    parser.add_argument("--pack", type=Path)
    parser.add_argument("--expected-sha256", default=os.getenv("PA_PACKAGE_SHA256"))
    parser.add_argument("--resources-pak", type=Path)
    parser.add_argument("--script-resource", type=Path, action="append", default=[])
    parser.add_argument("--media", type=Path, help="Optional media tree with snake/ and boot/ slots.")
    parser.add_argument("--out", type=Path, default=Path(os.getenv("PA_OUT", ".")) / "release-candidate")
    parser.add_argument("--external-runtime", action="store_true", help="Pin PA_RUNTIME, omit engine and media.")
    parser.add_argument("--verify", type=Path, help="Check an existing RC without launching Godot.")
    args = parser.parse_args(argv)
    try:
        if args.verify:
            root = args.verify.resolve(strict=True)
            if not args.expected_sha256:
                raise Unverified("missing independent SHA-256 for RC verification")
            require(sha256(root / NATIVE) == args.expected_sha256, "RC differs from independent SHA-256")
            return play(root, ["--check"], source=args.source)
        out = assemble(args)
        print(f"Created {out}")
        return 0
    except Unverified as error:
        print(f"UNVERIFIED: {error}", file=sys.stderr)
        return 2
    except ERRORS as error:
        print(f"RC rejected: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    try:
        raise SystemExit(play(HERE.parent) if PLAY else main())
    except Unverified as error:
        print(f"UNVERIFIED: {error}", file=sys.stderr)
        raise SystemExit(2)
    except ERRORS as error:
        print(f"RC rejected: {error}", file=sys.stderr)
        raise SystemExit(1)
