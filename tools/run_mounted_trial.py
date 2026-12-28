"""Run the already-built merged native trial with its private N01 handoff.

The runtime shipped with this script supplies N01 session validation and the
slot vault. This launcher does not build, use original ERB, or fall back to a
reference game if inputs are missing.
"""
from __future__ import annotations

import argparse
from contextlib import ExitStack
import errno
import hashlib
import json
import os
import stat
from pathlib import Path
import re
import subprocess
import sys


def sha256(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def local(path: Path) -> Path:
    result = Path(os.path.abspath(path))
    if result.drive.startswith("\\\\"):
        raise ValueError("Use a local path, not a network share or device path.")
    for entry in (result, *result.parents):
        attrs = getattr(entry.lstat(), "st_file_attributes", 0)
        if entry.is_symlink() or attrs & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0):
            raise ValueError(f"Linked paths are not a private handoff: {entry}")
    return result


def checked(root: Path, path: Path) -> Path:
    result = local(path)
    if not result.is_relative_to(root):
        raise ValueError(f"Input is outside the private handoff: {path}")
    return result


def preference_directory(home: Path) -> Path:
    """Keep only player preferences out of the disposable VM profile."""
    if not home.is_absolute():
        raise ValueError("Expected an absolute user profile path.")
    base = local(home)
    for part in ("EraTW-Next", "preferences"):
        folder = base / part
        folder.mkdir(mode=0o700, exist_ok=True)
        base = local(folder)
    return base


def player_directory(bundle: Path, home: Path, requested: Path | None) -> Path:
    if requested is not None:
        if not requested.is_absolute():
            raise ValueError("--data-root must be an absolute private directory.")
        return requested
    # An older portable installation must not silently appear to have lost saves.
    if any(os.path.lexists(bundle / name) for name in ("n01-saves", "n01-checkpoints")):
        return bundle
    if not home.is_absolute():
        raise ValueError("No absolute user directory; specify --data-root.")
    return home / "EraTW-Next" / "player"


def manifest(root: Path, relative: str) -> dict:
    path = checked(root, root / relative)
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (UnicodeError, json.JSONDecodeError) as error:
        raise ValueError(f"Damaged {relative}; restore it from the same release.") from error
    if not isinstance(data, dict):
        raise ValueError(f"Expected a JSON object in {relative}.")
    return data


def check_watch(path: Path) -> None:
    # Mirror NativeObservation.Configure without starting Godot for --check.
    try:
        rows = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(rows, list):
            raise ValueError("配置必须为数组")
        keys = set()
        for number, row in enumerate(rows, 1):
            if not isinstance(row, dict):
                raise ValueError(f"第 {number} 项不是对象")
            key, name, indices = (row.get(field) for field in ("Key", "Variable", "Indices"))
            if not isinstance(key, str) or not key.strip() or key in keys:
                raise ValueError(f"第 {number} 项 Key 无效或重复")
            keys.add(key)
            if (not isinstance(name, str) or not name.strip() or
                    name.upper() in ("LOCAL", "LOCALS", "LOCALF", "ARG", "ARGS", "ARGF") or
                    any(c in name for c in ":@()[]")):
                raise ValueError(f"第 {number} 项 Variable 必须是非局部变量名")
            if (not isinstance(indices, list) or len(indices) > 4 or
                    any(type(i) is not int or not 0 <= i < 2**63 for i in indices)):
                raise ValueError(f"第 {number} 项 Indices 必须为最多四个非负 Int64 整数")
            if row.get("Character") not in (None, "master", "target"):
                raise ValueError(f"第 {number} 项 Character 只支持 null、master 或 target")
    except (OSError, ValueError) as error:
        raise ValueError(f"请检查观察配置 {path}：{error}") from error


def mounted_presentation(content: Path, preflight: bool, *, binary=False, media: Path | None = None) -> list[str]:
    # Absent artwork is normal. The scroll resolves partial indexes and draws
    # its paper scene for missing assets. Existing paths still require validation.
    options = ["--next-region=n01-tw-a-4910"]
    if not binary:
        options.append("--next-h07-live-preview")
    media = media or content / "mount/media"
    if not os.path.lexists(media):
        return options
    media = checked(content, media)
    if not media.is_dir():
        raise ValueError(f"Expected a mounted media directory: {media}")
    indexes = ("actors/index.json", "scenes/index.json", "scenes/bindings.json", "scroll/gensokyo_map.png")
    present = [checked(media, media / index) for index in indexes if os.path.lexists(media / index)]
    # A movie-only pack must not displace the built-in illustrated stage.
    if binary and not present:
        return options
    options.append(f"--next-media={media}")
    if binary:
        return options  # Do not grant an observation profile from a content bundle.
    watch = media / "watch.json"
    if os.path.lexists(watch):
        watch = checked(content, watch)
        if preflight:
            check_watch(watch)
        options.append(f"--next-watch={watch}")
    return options


def register_candidate(bundle: Path, game: Path, pack: Path, *, publication=None) -> dict:
    """Stage data only, into a fresh mount. Never replace an existing release or engine."""
    import tempfile
    from tools.n01 import launch
    bundle, game, pack = map(launch._local, (bundle, game, pack))
    if (bundle / 'mount').exists() or bundle.is_relative_to(game) or game.is_relative_to(bundle) or pack.is_relative_to(bundle):
        raise ValueError('Expected a separate bundle with no existing mount')
    tables = launch._csv(game, binary=True)
    with launch._stable_pack(pack):
        raw = launch._read(pack, limit=171_000_000)
        identity = launch.verify_native(raw, tables)
    bundle.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=bundle) as tmp:
        stage = Path(tmp) / 'mount'
        (stage / 'n01').mkdir(parents=True)
        (stage / 'n01/native.etw').write_bytes(raw)
        (stage / 'n01/native.identity').write_text(launch._wire(identity), encoding='ascii')
        if publication is not None:
            from tools.n01 import publication as gate
            import shutil
            paths = gate.sidecar_files(pack)
            gate.require(set(paths) == set(publication['sidecars']), 'W3 sidecar list changed')
            for name in paths:
                if name == 'native.identity':
                    continue
                target = stage / 'n01' / name
                target.parent.mkdir(exist_ok=True)
                shutil.copyfile(launch._local(paths[name]), target)
                target.chmod(0o444)
            gate.check_files(stage / 'n01/native.etw', publication, identity)
        for name, data in tables.items():
            target = stage / 'tables/CSV' / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        stage.rename(bundle / 'mount')
    return {'pack_format': identity['format'], 'pack_sha256': identity['packageSha256']}


def mounted_session(content: Path, selected: dict, store: Path):
    from tools.n01 import launch
    pack, declared = mounted_candidate(content, selected)
    return launch.prepare(checked(content, content / 'mount/tables'), pack, store,
                          sound_root=launch.sound_directory(content / 'mount'), expected_sha256=declared)


def mounted_candidate(content: Path, selected: dict) -> tuple[Path, str]:
    pack = content / 'mount/n01/native.etw'
    if not pack.is_file():
        raise ValueError(f'PACK_MISSING file={pack}')
    declared = selected.get('pack_sha256')
    if selected.get('pack_format') != 'ETWKJ001' or not isinstance(declared, str) or not re.fullmatch('[0-9a-f]{64}', declared):
        raise ValueError(f'PACK_DIGEST invalid candidate file={pack}')
    return checked(content, pack), declared


def main(argv: list[str] | None = None) -> int:
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    cli.add_argument("--bundle", type=Path, required=True,
                     help="Private trial root containing candidate.json, host/ and engine/.")
    cli.add_argument("--integration-root", type=Path,
                     help="Optional trusted local integration tree outside the bundle; defaults to this script's runtime.")
    cli.add_argument("--content-bundle", type=Path,
                     help="Use mount/ from this trusted local bundle; engine and code always come from --bundle.")
    cli.add_argument("--data-root", type=Path, help="Absolute player directory containing n01-saves/ and n01-checkpoints/.")
    cli.add_argument("--keep-history", action="store_true",
                     help="Keep plaintext game history locally per content version (default: off).")
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="Check binding and print data paths without starting Godot.")
    mode.add_argument("--list-recovery", action="store_true", help="List same-content recovery sources, without loading them.")
    mode.add_argument("--recover", metavar="ID", help="Export a selected native snapshot into a new private directory.")
    cli.add_argument("--recover-to", type=Path, help="New absolute player directory for --recover; never an existing profile.")
    cli.add_argument("--rule-profile", type=Path,
                     help="Opt into a separately compiled, trusted local rule profile.")
    cli.add_argument("--approve-rules", help="Profile ID obtained independently from its trusted build.")
    args = cli.parse_args(argv)
    if (args.recover is None) != (args.recover_to is None) or args.recover == "":
        cli.error("Specify --recover ID and --recover-to together.")
    if (args.rule_profile is None) != (args.approve_rules is None):
        cli.error("Use --rule-profile and --approve-rules together.")
    if args.approve_rules is not None and not re.fullmatch(r"[0-9a-f]{64}", args.approve_rules):
        cli.error("Expected a full approved rule profile ID.")
    if args.recover_to is not None and not args.recover_to.is_absolute():
        cli.error("--recover-to must be absolute.")
    with ExitStack() as stack:
        return _mounted(args, stack)


def _mounted(args: argparse.Namespace, stack: ExitStack) -> int:
    root = local(args.bundle)
    content = local(args.content_bundle) if args.content_bundle else root
    runtime = Path(__file__).resolve().parents[1]
    source = local(args.integration_root if args.integration_root is not None else runtime).resolve()
    # The only in-bundle import root is the runtime containing this launcher.
    # A legacy override must not put the bundle, media or mods on sys.path.
    bundle = root.resolve()
    if source.is_relative_to(bundle) or bundle.is_relative_to(source):
        if source != runtime or source != bundle / "runtime":
            raise ValueError("Use the bundled runtime or a separate local integration tree.")
    if not checked(source, source / "tools/n01/launch.py").is_file():
        raise ValueError("Missing N01 runtime launcher.")
    for init in (source / "tools/__init__.py", source / "tools/n01/__init__.py"):
        if init.exists():
            checked(source, init)

    if content != root and (content.is_relative_to(source) or source.is_relative_to(content)):
        raise ValueError("The content bundle must be separate from the trusted runtime.")
    sys.path.insert(0, str(source))
    from tools.n01 import launch

    # A second bundle contributes data only. Never use its runtime, host or EXE.
    stamp = manifest(root, "candidate.json")
    selected = stamp if content == root else manifest(content, "candidate.json")
    if any(selected.get(key) != stamp.get(key) for key in ("host_sha256", "engine_sha256")):
        raise ValueError("Incompatible content bundle: select the matching engine and host release.")
    marker = content / 'mount/n01/native.identity'
    if marker.exists():
        registered = launch._receipt(launch._read(checked(content, marker), limit=1024).decode('ascii'))
        # A fresh engine-only shell can receive a data registration. Never
        # override a pre-existing release pin or reinterpret a legacy mount.
        for key, value in (('pack_format', registered['format']), ('pack_sha256', registered['packageSha256'])):
            if key in selected and selected[key] != value:
                raise ValueError(f'PACK_DIGEST conflicting registration file={marker}')
            selected[key] = value
    pack_format = selected.get("pack_format")
    binary_pack = pack_format == 'ETWKJ001'
    if not binary_pack and (content / 'mount/n01/native.etw').exists():
        raise ValueError(f'PACK_VERSION unregistered binary file={content / "mount/n01/native.etw"}')
    game = checked(content, content / "mount/tables")
    if binary_pack:
        pack, declared = mounted_candidate(content, selected)
        selection = {}
    else:
        pack = checked(content, content / "mount/n01/native.json")
        receipt = manifest(content, "mount/n01/receipt.json")
        declared = receipt.get("pack_sha256")
        if (not isinstance(declared, str) or not re.fullmatch(r"[a-f0-9]{64}", declared)
                or declared != selected.get("pack_sha256") or sha256(pack) != declared):
            raise ValueError("Content receipt mismatch. Restore mount/ and candidate.json from the same bundle.")
        if pack_format != receipt.get("pack_format") or pack_format not in (None, "n01-native-1", "n01-kojo-pair-1"):
            raise ValueError("Content pack format mismatch. Restore matching candidate and receipt.")
        selection = {"kojo_pair_sha256": declared} if pack_format == "n01-kojo-pair-1" else {}

    # An executable profile is never selected by the Phase 1 directory scan.
    # Freeze it before the existing check, recovery and play paths diverge.
    if args.rule_profile is not None:
        if binary_pack or selection:
            raise ValueError("Rule profiles for paired native packs require a compatible native extension.")
        from tools.n01.rule_profile import selected as approved_profile
        pack = stack.enter_context(approved_profile(args.rule_profile, args.approve_rules, pack,
                                                    expected_base=declared))

    home = Path(os.environ.get("LOCALAPPDATA") or os.environ.get("XDG_CONFIG_HOME") or Path.home())
    data = launch._local(player_directory(root, home, args.data_root))
    portable = data == root and args.data_root is None
    if not portable and any(data.is_relative_to(p) or p.is_relative_to(data) for p in (root, content, source)):
        raise ValueError("Choose --data-root outside the installation, runtime and content trees.")
    def reject_nested_store(path: Path) -> None:
        if any(p.name.casefold() in {"n01-saves", "n01-checkpoints"} or (p / "session.lock").is_file()
               for p in (path, *path.parents)):
            raise ValueError("Choose the player directory above n01-saves, not a save store or its contents.")

    reject_nested_store(data)
    store = launch._local(data / "n01-saves")
    checkpoints = launch._local(data / "n01-checkpoints")
    if binary_pack and (args.list_recovery or args.recover is not None):
        stack.enter_context(launch._stable_pack(pack))
        identity, _, _ = launch._binary_selection(pack, store, launch._csv(game, binary=True))
        if identity['packageSha256'] != declared:
            raise ValueError(f'PACK_DIGEST file={pack} mismatched recovery version')
    if args.list_recovery:
        sources = launch.recovery_sources(game, pack, store, **selection) if store.exists() else []
        print(json.dumps({"store": str(store), "checkpoints": str(checkpoints), "sources": sources}, ensure_ascii=False))
        return 0
    if args.recover is not None:
        target = launch._local(args.recover_to)
        if any(target.is_relative_to(p) for p in (data, root, content, source)):
            raise ValueError("Choose a new recovery directory outside the installation and the current profile.")
        reject_nested_store(target)
        target.mkdir(mode=0o700, exist_ok=False)
        try:
            launch.recover_to(game, pack, store, args.recover, target / "n01-saves", **selection)
        except Exception:
            # Only remove the empty directory we just created. Never touch partial evidence.
            try:
                target.rmdir()
            except OSError:
                pass
            raise
        print(f'Native save copy only, not play-verified. Use --data-root "{target}" to try it.')
        return 0

    if checkpoints.exists() and not checkpoints.is_dir():
        raise ValueError(f"绘卷等待点路径不是目录：{checkpoints}。保留现有文件，另选玩家目录。")
    # Only startup needs executable components. Missing binaries must not prevent rescue.
    required = ("host/project.godot", "host/Next/NextWorkbench.tscn",
                "host/.godot/mono/temp/bin/Debug/gemuera-c#.dll",
                "host/.godot/mono/temp/bin/Debug/gemuera-c#.runtimeconfig.json",
                "host/.godot/mono/temp/bin/Debug/gemuera-c#.deps.json",
                "engine/Godot_v4.7-stable_mono_win64.exe")
    missing = [name for name in required if not launch._local(root / name).is_file()]
    if missing:
        raise ValueError("启动组件不完整：" + ", ".join(missing) + "。请将同版完整包解压到新目录，保留原玩家数据。")
    host = checked(root, root / "host")
    from tools.modern_entry import verify_modern_entries
    verify_modern_entries(host)
    binary = checked(root, host / ".godot/mono/temp/bin/Debug/gemuera-c#.dll")
    exe = checked(root, root / "engine/Godot_v4.7-stable_mono_win64.exe")
    if sha256(binary) != stamp.get("host_sha256") or sha256(exe) != stamp.get("engine_sha256"):
        raise ValueError("Staged binaries do not match the candidate receipt. Re-extract the original host and engine.")
    presentation = mounted_presentation(content, args.check, binary=binary_pack)
    startup_status = os.environ.get("ERATW_STARTUP_STATUS") == "1" and not args.check
    if startup_status:
        print("ERATW_STARTUP:preparing-session", flush=True)
    with ExitStack() as play_stack:
        selected_session = mounted_session(content, selected, store) if binary_pack else launch.prepare(
            game, pack, store, sound_root=launch.sound_directory(content / "mount"), **selection)
        session = play_stack.enter_context(selected_session)
        if startup_status:
            print("ERATW_STARTUP:verifying-session", flush=True)
        session.verify()
        history = launch._local(data / "history" / session.vault.name) if args.keep_history else None
        if args.check:
            print(f"Preflight only; Godot was not launched.\n"
                  f"Content: {content}\nData: {data}\nNative: {session.vault}\nCheckpoints: {checkpoints}\n"
                  f"History: {history or 'temporary'}")
            return 0
        env = {**session.env, "ERATW_N01_LOCAL_LARGE_PACK": "384"}
        if binary_pack and (content / "mount/resources.pak").is_file():
            env["ERATW_MEDIA_ROOT"] = str(checked(content, content / "mount/resources.pak"))
        if history is not None:
            history.mkdir(mode=0o700, parents=True, exist_ok=True)
            env["ERATW_N01_HISTORY"] = str(checked(data, history))
        # The source-side Windows panel does not pass through the bundled EXE.
        dotnet = root / "runtime/dotnet"
        if dotnet.is_dir():
            dotnet = checked(root, dotnet)
            env.update(DOTNET_ROOT=str(dotnet), DOTNET_ROOT_X64=str(dotnet), DOTNET_MULTILEVEL_LOOKUP="0")
        try:
            prefs = preference_directory(home)
        except (OSError, ValueError):
            prefs = None
            print("User preferences unavailable; using session defaults.", file=sys.stderr)
        if prefs is not None:
            env["ERATW_N01_PREFERENCES"] = str(prefs)
        # Only this launcher's own runtime can supply official adapters. Content
        # bundles, --integration-root and player folders are not sources of trust.
        for key, parent, leaf in (("ERATW_N01_MOD_OFFICIAL", runtime, "official"),
                                  ("ERATW_N01_MOD_COMMUNITY", data, "community")):
            path = parent / "mods" / leaf
            try:
                if path.is_dir():
                    env[key] = str(checked(parent, path))
            except (OSError, ValueError):
                print(f"Ignoring unavailable or linked mods/{leaf}.", file=sys.stderr)
        # The normal host lock still protects interoperability with older launchers.
        # A read-only installation without a lock file also needs a common, writable lock.
        host_lock = host / ".next-player.lock"
        if prefs is not None:
            play_stack.enter_context(launch.exclusive(prefs.parent / "mounted-player.lock"))
        try:
            play_stack.enter_context(launch.exclusive(host_lock, read_only_ok=True))
        except OSError as error:
            if prefs is None or os.path.lexists(host_lock) or error.errno not in (errno.EROFS, errno.EACCES):
                raise
        command = [str(exe), "--path", str(host), "res://Next/NextWorkbench.tscn",
                   "--", f"--game-root={session.game}", f"--next-n01-checkpoint-root={checkpoints}"]
        command.extend(presentation)
        if startup_status:
            print("ERATW_STARTUP:starting-godot", flush=True)
        result = session.run(command, cwd=host, env=env)
        if result:
            print("Game exited abnormally. Use --list-recovery with the same bundle and data root.", file=sys.stderr)
        return result


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except FileNotFoundError as error:
        print(f"Missing path: {error.filename}. Check --bundle, --content-bundle or the recovery destination parent.", file=sys.stderr)
        raise SystemExit(1)
    except PermissionError as error:
        print(f"Access denied: {error.filename}. Close other instances or choose a writable --data-root.", file=sys.stderr)
        raise SystemExit(1)
    except OSError as error:
        if error.errno == errno.ENOSPC:
            print(f"磁盘空间不足：{error}。请释放空间后再试；若刚退出游戏，先列出可恢复快照，勿删除会话。", file=sys.stderr)
        else:
            print(f"Native trial: {error}. For preserved slots use --list-recovery.", file=sys.stderr)
        raise SystemExit(1)
    except (ValueError, subprocess.CalledProcessError) as error:
        print(f"Native trial: {error}. For preserved slots use --list-recovery.", file=sys.stderr)
        raise SystemExit(1)
