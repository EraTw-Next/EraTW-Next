"""Locate Phase A inputs without executing candidates or changing the environment.

--out is a directory. Discovery is not authorization to launch a reference or
evidence of an operational bundle. Only explicitly configured inputs are used
by the live tools.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import sys


ROOT = Path(__file__).resolve().parents[2]
if not __package__:
    sys.path.insert(0, str(ROOT))
from tools.signoff.package_rc import engine_path

POSIX = os.name == "posix"
SOURCE_NAME = "eraTW4.981-261127-SHISHASOSEI-ref"
HOST_DLL = ".godot/mono/temp/bin/Debug/gemuera-c#.dll"


def is_launcher(path):
    """Recognize reference/loader entries, without attempting execution."""
    if not path or not path.is_file() or path.is_symlink():
        return False
    suffix = path.suffix.lower()
    return suffix in (".exe", ".py") or (
        POSIX and suffix in ("", ".sh", ".x86_64", ".arm64") and os.access(path, os.X_OK))


def probe(source, roots):
    def locate(name, paths, check=Path.is_file, *, tool=False):
        configured = os.getenv(name)
        if configured and check(path := Path(configured).expanduser()):
            return str(path.resolve())
        matches = [Path(p).expanduser() for p in paths if p and check(Path(p).expanduser())]
        # Keep foreign-target inventory possible, but never prefer a .exe or a
        # non-executable copy to a native Linux tool when both are available.
        if POSIX and tool:
            matches.sort(key=lambda p: p.suffix.lower() == ".exe" or
                         not (p.suffix.lower() == ".py" or os.access(p, os.X_OK)))
        return str(matches[0].resolve()) if matches else None

    def candidates(*patterns):
        for directory in roots:
            for pattern in patterns:
                yield from sorted(directory.glob(pattern))

    bundle = locate("PA_BUNDLE", [*roots, *candidates("bundle", "release-candidate", "W3/bundle", "W4/bundle")],
                    lambda p: (p / "mount/n01/native.etw").is_file())
    winlocal = os.getenv("LOCALAPPDATA") or (None if POSIX else Path.home() / "AppData/Local")
    winget = Path(winlocal) / "Microsoft/WinGet/Packages" if winlocal else None
    engines = [*candidates("engine/Godot*mono*.exe", "engine/Godot*/Godot*mono*.exe",
                           ".local/engine/Godot*/Godot*mono*.exe", "Godot*mono*.exe"),
               *(sorted(winget.glob("GodotEngine*/*/Godot*mono*.exe")) if winget else []),
               *(sorted(Path(os.environ["TEMP"]).glob("eratw-godot-*/Godot*/Godot*mono*.exe"))
                 if not POSIX and os.getenv("TEMP") else [])]
    if POSIX:
        engines[:0] = candidates("engine/Godot*mono*linux*", "engine/Godot*/Godot*mono*linux*",
                                 "Godot*mono*linux*", "bin/godot4", "bin/godot", "godot4", "godot")
    if bundle:
        engines.insert(0, engine_path(Path(bundle)))
    ffmpeg_dir = os.getenv("ERATW_FFMPEG_DIR")
    result = {
        "PA_SOURCE": str(source.resolve()) if all(
            any(p.is_file() and p.suffix.lower() == ext for p in (source / sub).rglob("*"))
            for sub, ext in (("CSV", ".csv"), ("ERB", ".erb"))) else None,
        "GODOT_BIN": locate("GODOT_BIN", [*engines, shutil.which("godot4"), shutil.which("godot")], tool=True),
        "PA_REF": locate("PA_REF", sorted(source.glob("Emuera*")), is_launcher, tool=True),
        "PA_BUNDLE": bundle,
        "PA_REV23": locate("PA_REV23", candidates("rev23/launch.py", "rev23/launch", "rev23/*.exe",
                                                 "rev23.py", "rev23", "rev23.exe"), is_launcher, tool=True),
        "ffmpeg": locate("FFMPEG_BIN", [Path(ffmpeg_dir) / "ffmpeg" if POSIX and ffmpeg_dir else None,
                                       Path(ffmpeg_dir) / "ffmpeg.exe" if ffmpeg_dir else None,
                                       shutil.which("ffmpeg"), *candidates("ffmpeg", "bin/ffmpeg", "ffmpeg.exe", "bin/ffmpeg.exe"),
                                       *(sorted(winget.glob("Gyan.FFmpeg*/ffmpeg*/bin/ffmpeg.exe")) if winget else [])], tool=True),
        "PA_NEXT": locate("PA_NEXT", [*roots, *candidates("host", "W3/host")],
                          lambda p: (p / "project.godot").is_file() and (p / HOST_DLL).is_file()),
        "PA_GAME": locate("PA_GAME", candidates("W3/game", "game"), lambda p: (p / "CSV").is_dir()),
    }
    result["missing"] = [key for key, value in result.items() if value is None]
    # Discovery is not acceptance. Leave formal identity and live execution to W5.
    result["status"] = "LOCATED" if result["PA_BUNDLE"] and result["PA_REF"] else "UNVERIFIED"
    return result


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--source", type=Path, default=os.getenv("PA_SOURCE") or ROOT.parent / "ERATW-NEXT" / SOURCE_NAME)
    parser.add_argument("--out", type=Path, default=os.getenv("PA_OUT") or ROOT.parent / "ERATW-NEXT-work/phase-a")
    parser.add_argument("--search-root", action="append", type=Path, default=[],
                        help="additional tool or build directory (repeatable, bounded search)")
    args = parser.parse_args(argv)
    if args.out.resolve().is_relative_to(args.source.resolve()):
        parser.error("--out must be outside PA_SOURCE")
    result = probe(args.source, [*args.search_root, args.out, ROOT])
    text = json.dumps(result, ensure_ascii=False, indent=2)
    args.out.mkdir(parents=True, exist_ok=True)
    (args.out / "LOCAL_ENV_PROBE.json").write_text(text + "\n", encoding="utf-8")
    print(text)
    return 2 if result["status"] == "UNVERIFIED" else 0


if __name__ == "__main__":
    raise SystemExit(main())
