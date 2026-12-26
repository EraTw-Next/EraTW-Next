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


ROOT = Path(__file__).resolve().parents[2]
SOURCE_NAME = "eraTW4.981-261127-SHISHASOSEI-ref"
HOST_DLL = ".godot/mono/temp/bin/Debug/gemuera-c#.dll"


def probe(source, roots):
    def locate(name, paths, check=Path.is_file):
        configured = os.getenv(name)
        for path in [configured, *paths]:
            if path and check(Path(path).expanduser()):
                return str(Path(path).expanduser().resolve())
        return None

    def candidates(*patterns):
        for directory in roots:
            for pattern in patterns:
                yield from sorted(directory.glob(pattern))

    def launcher(p):
        return p.suffix.lower() in (".exe", ".py") and p.is_file()

    bundle = locate("PA_BUNDLE", [*roots, *candidates("bundle", "release-candidate", "W3/bundle", "W4/bundle")],
                    lambda p: (p / "mount/n01/native.etw").is_file())
    winget = Path(os.getenv("LOCALAPPDATA") or Path.home() / "AppData/Local") / "Microsoft/WinGet/Packages"
    engines = [*candidates("engine/Godot*mono*.exe", "engine/Godot*/Godot*mono*.exe",
                           ".local/engine/Godot*/Godot*mono*.exe", "Godot*mono*.exe"),
               *sorted(winget.glob("GodotEngine*/*/Godot*mono*.exe")),
               *(sorted(Path(os.environ["TEMP"]).glob("eratw-godot-*/Godot*/Godot*mono*.exe"))
                 if os.getenv("TEMP") else [])]
    if bundle:
        engines.insert(0, Path(bundle) / "engine/Godot_v4.7-stable_mono_win64.exe")
    ffmpeg_dir = os.getenv("ERATW_FFMPEG_DIR")
    result = {
        "PA_SOURCE": str(source.resolve()) if source.is_dir() else None,
        "GODOT_BIN": locate("GODOT_BIN", [*engines, shutil.which("godot4"), shutil.which("godot")]),
        "PA_REF": locate("PA_REF", sorted(source.glob("Emuera*.exe")), launcher),
        "PA_BUNDLE": bundle,
        "PA_REV23": locate("PA_REV23", candidates("rev23/launch.py", "rev23/*.exe", "rev23.py", "rev23.exe"), launcher),
        "ffmpeg": locate("FFMPEG_BIN", [Path(ffmpeg_dir) / "ffmpeg.exe" if ffmpeg_dir else None,
                                       shutil.which("ffmpeg"), *candidates("ffmpeg.exe", "bin/ffmpeg.exe"),
                                       *sorted(winget.glob("Gyan.FFmpeg*/ffmpeg*/bin/ffmpeg.exe"))]),
        "PA_NEXT": locate("PA_NEXT", [*roots, *candidates("host", "W3/host")],
                          lambda p: (p / "project.godot").is_file() and (p / HOST_DLL).is_file()),
        "PA_GAME": locate("PA_GAME", candidates("W3/game", "game"), lambda p: (p / "CSV").is_dir()),
    }
    result["missing"] = [key for key, value in result.items() if value is None]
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
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
