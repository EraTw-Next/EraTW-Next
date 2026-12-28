"""Stage a private Windows trial from an already-built Godot Mono host.

This does not compile, fetch content, export a release, or copy any saves. All
inputs must be trusted, local copies. Launch the resulting Play.cmd on Windows.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import stat
import sys

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.modern_entry import verify_modern_entries
from tools.compose_gemuera import yuan_assets


def no_reparse(path: Path) -> None:
    attributes = getattr(path.lstat(), "st_file_attributes", 0)
    if path.is_symlink() or attributes & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0):
        raise ValueError(f"Linked inputs are not included: {path}")


def copy_regular(source: Path, dest: Path) -> None:
    no_reparse(source)
    if source.is_dir():
        dest.mkdir(parents=True, exist_ok=True)
        for entry in source.iterdir():
            copy_regular(entry, dest / entry.name)
    elif source.is_file():
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, dest)
    else:
        raise ValueError(f"Not a file or directory: {source}")


def digest(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def stage(host: Path, game: Path, engine: Path, dest: Path, revision: str) -> None:
    if not re.fullmatch(r"[a-f0-9]{7,40}", revision):
        raise ValueError("Provide the local source revision used for the host build.")
    for path in (host, game, engine):
        no_reparse(path)
        if dest.is_relative_to(path) or path.is_relative_to(dest):
            raise ValueError("Output must not overlap a source.")
    build = ".godot/mono/temp/bin/Debug"
    binary = f"{build}/gemuera-c#.dll"
    managed = (binary, *(f"{build}/{name}" for name in (
        "gemuera-c#.deps.json", "gemuera-c#.runtimeconfig.json", "GodotSharp.dll",
        "GEmuera.Core.dll", "EraTW.Next.KojoCore.dll")))
    api = ("GodotSharp/Api/Debug/GodotSharp.dll", "GodotSharp/Api/Debug/GodotPlugins.dll",
           "GodotSharp/Api/Debug/GodotPlugins.runtimeconfig.json")
    exe = engine / "Godot_v4.7-stable_mono_win64.exe"
    if not (host / binary).is_file() or not (host / ".godot/imported").is_dir() or not exe.is_file():
        raise ValueError("A prebuilt and imported Godot 4.7 Mono Windows host is required.")
    # Older hosts predate the packaged encoder. Once linked, stage neither a
    # partial CPU runtime nor a source-only (literal fallback) build as a trial.
    deps = host / build / "gemuera-c#.deps.json"
    if not deps.is_file():
        raise ValueError("Missing trial runtime component: gemuera-c#.deps.json")
    no_reparse(deps)
    yuan = b'Microsoft.ML.OnnxRuntime/' in deps.read_bytes()
    if yuan:
        yuan_assets(host / "Next/media/yuan")
        managed += tuple(f"{build}/{name}" for name in (
            "Microsoft.ML.Tokenizers.dll", "Microsoft.ML.OnnxRuntime.dll",
            "Google.Protobuf.dll", "System.Numerics.Tensors.dll",
            "runtimes/win-x64/native/onnxruntime.dll", "runtimes/win-x64/native/onnxruntime_providers_shared.dll"))
    for base, required in ((host, managed), (engine, api)):
        for name in required:
            path = base / name
            if not path.is_file() or not path.stat().st_size:
                raise ValueError(f"Missing or empty trial runtime component: {name}")
            no_reparse(path)
    verify_modern_entries(host)
    if not any(p.name.casefold() == "gamebase.csv" for p in (game / "CSV").iterdir()):
        raise ValueError("The private game must contain its own GameBase CSV.")
    if not (game / "setting.json").is_file():
        raise ValueError("Copy the known effective settings from the isolated game, not a personal profile.")

    dest.mkdir(parents=True, exist_ok=False)
    inputs = ("project.godot", "main.tscn", "first_window.tscn", "main.jpg",
              "main.jpg.import", "config.toml", "config.toml.import",
              "Scripts", "assets", "src", "addons", "Next", ".next-overlay.json",
              ".godot/imported", ".godot/uid_cache.bin", ".godot/global_script_class_cache.cfg",
              ".godot/mono/temp/bin/Debug")
    for item in inputs:
        copy_regular(host / item, dest / "host" / item)

    copy_regular(exe, dest / "engine" / exe.name)
    copy_regular(engine / "GodotSharp", dest / "engine/GodotSharp")
    for item in ("CSV", "ERB", "resources", "lang", "emuera.config", "setting.json"):
        source = game / item
        if source.exists():
            copy_regular(source, dest / "game" / item)

    # Validate the finished copy, then pin the exact entry files for every
    # subsequent launch. No interpreter or compiler from the build is shipped.
    if yuan:
        yuan_assets(dest / "host/Next/media/yuan")
    verify_modern_entries(dest / "host")
    engine_path = f"engine/{exe.name}"
    routes = ("Next/NextWorkbench.tscn", "main.tscn", "first_window.tscn", "Next/NextWorkbench.cs",
              "Scripts/GodotHost/AppBootstrap.cs", "Scripts/GodotHost/PlatformGateway.cs")
    entries = (engine_path, *(f"engine/{path}" for path in api),
               "host/project.godot", *(f"host/{path}" for path in (*managed, *routes)))
    blocked = ("host/project.binary", "host/override.cfg", f"engine/{exe.stem}.pck",
               *(f"host/{path}.remap" for path in routes))
    template = Path(__file__).with_name("release") / "Start-LocalTrial.ps1.in"
    launcher = (template.read_text(encoding="ascii")
                .replace("@@ENTRY_HASHES@@", "\n".join(f"    '{path}' = '{digest(dest / path)}'" for path in entries))
                .replace("@@BLOCKED_PATHS@@", "\n".join(f"    '{path}'" for path in blocked))
                .replace("@@ENGINE@@", engine_path))
    (dest / "Start-LocalTrial.ps1").write_text(launcher, encoding="ascii", newline="\r\n")
    (dest / "Play.cmd").write_text(
        r'''@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%~dp0Start-LocalTrial.ps1"
if errorlevel 1 (
    pause
    exit /b 1
)
''', encoding="ascii", newline="\r\n")
    (dest / "README.txt").write_text(
        "EraTW-Next 本地试开版。双击 Play.cmd。\n"
        "首次启动需全量加载游戏规则；不是在线下载。此目录的 game 和 profile 独立保存进度。\n"
        "仅使用现代绘卷界面。目标素材、口上合流与最终整包验收不在此候选。\n"
        "声音暂空。不要覆盖原游戏或将此含私有内容的目录公开分发。\n",
        encoding="utf-8-sig",
    )
    stamp = {"revision": revision, "host_sha256": digest(dest / "host" / binary),
             "engine_sha256": digest(dest / "engine" / exe.name), "private_prebuilt_trial": True}
    (dest / "candidate.json").write_text(json.dumps(stamp, indent=2) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("host", "game", "engine", "dest"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--revision", required=True)
    args = parser.parse_args()
    stage(args.host.absolute(), args.game.absolute(), args.engine.absolute(),
          args.dest.resolve(), args.revision)


if __name__ == "__main__":
    main()
