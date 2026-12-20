"""Build the 0.2.2 Windows hotfix using the verified 0.2.1 trial content."""
import base64
import hashlib
import json
import os
import shutil
import stat
import subprocess
import sys
import tempfile
from pathlib import Path, PurePosixPath
from urllib.request import urlopen
from xml.sax.saxutils import quoteattr
import zipfile

SOURCE = os.environ["SOURCE_SHA"]
BASE = "46bc1b754664910e7ac35e8784a36d4c11ec3650"
RC_SHA = "c5cb57c42d5762c74b8c68730074a29d360dc9fd23f09fa6af36e54630b7f152"
OLD_ROOT = "EraTW-Next-v0.2.1-win-x64"
NAME = "EraTW-Next-v0.2.2-win-x64"
DLL = ".godot/mono/temp/bin/Debug/gemuera-c#.dll"
ENGINE = "engine/Godot_v4.7-stable_mono_win64.exe"
GODOT_ZIP_URL = "https://github.com/godotengine/godot-builds/releases/download/4.7-stable/Godot_v4.7-stable_mono_win64.zip"
GODOT_ZIP_SHA = "73087f2ef4940be2c0bff358280053912182aca82b85891d6e42d9ebc5c26880"
AUDIO = {f"{n:02d}-{mode}.ogg" for n in range(11)
         for mode in ("day", "dusk", "night", "lively", "tense")}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def require(condition, label):
    if not condition:
        raise RuntimeError(label)


def package_identities(manifest):
    # NuGet IDs are case-insensitive; the content hash detects repackaging
    # independently of the runtime manifest's informational metadata.
    return {name.casefold(): metadata["sha512"] for name, metadata in manifest["libraries"].items()
            if metadata["type"] == "package"}


def prepare_feed(rc, build, feed):
    require(digest(rc) == RC_SHA, "Published RC archive does not match its pinned digest")
    member = f"{OLD_ROOT}/host/{PurePosixPath(DLL).with_suffix('.deps.json')}"
    with zipfile.ZipFile(rc) as archive:
        baseline = package_identities(json.loads(archive.read(member)))
    # Restore non-Godot packages from normal NuGet.org using project references.
    # Godot's build-time packages must come from the same editor as the bundled engine.
    feed.mkdir(parents=True, exist_ok=False)
    engine_archive = feed.parent / "godot-mono-4.7-official.zip"
    with urlopen(GODOT_ZIP_URL, timeout=90) as response, engine_archive.open("xb") as target:
        shutil.copyfileobj(response, target)
    require(digest(engine_archive) == GODOT_ZIP_SHA, "Official Godot Windows Mono archive SHA mismatch")
    with zipfile.ZipFile(engine_archive) as archive:
        entries = {PurePosixPath(member.filename).name.casefold(): member for member in archive.infolist()
                   if "/GodotSharp/Tools/nupkgs/" in member.filename and member.filename.endswith(".nupkg")}
        require(entries, "Official editor archive contains no build packages")
        for filename, member in entries.items():
            (feed / filename).write_bytes(archive.read(member))
    for identity, content_hash in baseline.items():
        if not identity.startswith(("godotsharp/", "godotsharpeditor/")):
            continue
        name, version = identity.split("/")
        with (feed / f"{name}.{version}.nupkg").open("rb") as stream:
            actual = "sha512-" + base64.b64encode(hashlib.file_digest(stream, "sha512").digest()).decode("ascii")
        require(actual == content_hash, f"Official Godot package does not match RC: {identity}")
    (build / "NuGet.Config").write_text(
        '<configuration><packageSources><clear/><add key="engine" value=' + quoteattr(str(feed))
        + '/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/>'
        '</packageSources><packageSourceMapping>'
        '<packageSource key="engine"><package pattern="Godot*"/></packageSource>'
        '<packageSource key="nuget.org"><package pattern="*"/></packageSource>'
        '</packageSourceMapping></configuration>\n', encoding="utf-8")


def main():
    rc, build, source, output = map(lambda s: Path(s).resolve(), sys.argv[1:])
    require(digest(rc) == RC_SHA, "Published RC archive does not match its pinned digest")
    revision = subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip()
    require(revision == SOURCE, "Wrong source checkout")
    output.mkdir(exist_ok=False)
    with tempfile.TemporaryDirectory(prefix="eratw-022-") as scratch:
        scratch = Path(scratch)
        with zipfile.ZipFile(rc) as archive:
            seen = set()
            for member in archive.infolist():
                name = member.filename
                parts = PurePosixPath(name).parts
                require(parts and parts[0] == OLD_ROOT and ".." not in parts and
                        "\\" not in name and ":" not in name and
                        name.casefold() not in seen and
                        not stat.S_ISLNK(member.external_attr >> 16), "Unexpected RC archive member")
                seen.add(name.casefold())
            archive.extractall(scratch)
        previous = scratch / OLD_ROOT
        bundle = previous.rename(scratch / NAME)
        host = bundle / "host"
        stamp_path = bundle / "candidate.json"
        stamp = json.loads(stamp_path.read_bytes())
        require(stamp["revision"] == BASE and digest(host / DLL) == stamp["host_sha256"] and
                digest(bundle / ENGINE) == stamp["engine_sha256"] and
                digest(bundle / "mount/n01/native.json") == stamp["pack_sha256"], "RC component receipt mismatch")

        # Keep the launcher, engine, .NET runtime and content unchanged.  Stage
        # the managed host and its dependency metadata from the same build.
        bin_dir = Path(DLL).parent
        deps = bin_dir / Path(DLL).with_suffix(".deps.json").name
        old_deps, new_deps = (json.loads((root / deps).read_bytes()) for root in (host, build))
        expected, actual = package_identities(old_deps), package_identities(new_deps)
        # Build-only generator metadata or System.Memory metadata may exist
        # in the new manifest without introducing any redistributable assets.
        metadata_only = {"godot.sourcegenerators", "system.memory"}
        for identity in actual.keys() - expected.keys():
            if identity.split("/")[0] not in metadata_only:
                continue
            nodes = [entry for target in new_deps["targets"].values()
                     for name, entry in target.items() if name.casefold() == identity]
            require(nodes and all(PurePosixPath(file).name == "_._" for entry in nodes
                                  for kind in ("runtime", "runtimeTargets", "native", "resources")
                                  for file in entry.get(kind, {})),
                    f"New runtime assets need separate release review: {identity}")
            del actual[identity]
        require(expected == actual, "Resolved NuGet closure differs from RC: "
                + json.dumps({"missing": sorted(expected.keys() - actual.keys()),
                              "additional": sorted(actual.keys() - expected.keys()),
                              "changed_content": sorted(k for k in expected.keys() & actual.keys()
                                                        if expected[k] != actual[k])}))
        shipped = {p.relative_to(host) for p in (host / bin_dir).rglob("*") if p.is_file()}
        built = {p.relative_to(build) for p in (build / bin_dir).rglob("*")
                 if p.is_file() and (p.suffix in (".dll", ".so", ".dylib", ".a")
                                     or p.name.endswith((".deps.json", ".runtimeconfig.json")))}
        require(shipped <= built, f"Managed build missing shipped files: {sorted(shipped - built)}")
        new_runtime_files = built - shipped
        require(all(p.parent == bin_dir and p.name.startswith("GEmuera.Core.")
                    and p.suffix == ".json" for p in new_runtime_files),
                f"Unexpected additional runtime files: {sorted(new_runtime_files)}")
        for relative in shipped:
            shutil.copy2(build / relative, host / relative)
        desired = build / "Next/media/bgm"
        require({p.name for p in desired.glob("*.ogg")} == AUDIO, "Incomplete 55-track BGM set")
        for name in AUDIO:
            p = desired / name
            with p.open("rb") as stream:
                header = stream.read(128)
            require(p.stat().st_size <= 2 * 1024 * 1024 and header.startswith(b"OggS") and
                    b"\x01vorbis" in header, f"Music does not meet runtime reader limits: {name}")
        changed = subprocess.check_output(["git", "-C", str(source), "diff", "--name-only",
                                           BASE, SOURCE], text=True, encoding="utf-8").splitlines()
        for path in changed:
            prefix = "integrations/gemuera/"
            require(path.startswith(prefix) and path.endswith(".cs"),
                    f"Unexpected source change in narrow 0.2.2 hotfix: {path}")
            relative = PurePosixPath(path).relative_to(prefix)
            shutil.copy2(build / "Next" / relative, host / "Next" / relative)
        shutil.copy2(build / ".next-overlay.json", host / ".next-overlay.json")
        shutil.copy2(source / "docs/reports/SCENE_BGM.md", bundle / "notices/SCENE_BGM.md")
        instructions = bundle / "试玩说明.txt"
        previous_notes = instructions.read_text(encoding="utf-8-sig")
        instructions.write_text(
            "EraTW-Next 0.2.2 · Windows x64 试玩版\n"
            "修复动态地图反复刷新导致的新档选区和住处卡死，并复用现代绘卷。\n"
            "请完整解压到新目录，双击 EraTW-Next.exe，不覆盖旧安装。\n\n"
            "--- 0.2.1 的基础使用说明（其中验证描述仅适用于旧包）---\n" + previous_notes,
            encoding="utf-8-sig")
        stamp.update(revision=SOURCE, host_sha256=digest(host / DLL),
                     previous_trial_sha256=RC_SHA, bgm_tracks=55,
                     managed_deps_sha256=digest(host / deps),
                     acceptance="windows-x64-launcher-check-and-headless-native-fixture-no-audio-device")
        stamp_path.write_text(json.dumps(stamp, indent=2) + "\n", encoding="utf-8")

        # Run the existing packaged launcher in check-only mode against the retained staged mount.
        env = {**os.environ, "APPDATA": str(scratch / "roaming"), "LOCALAPPDATA": str(scratch / "local")}
        subprocess.run([str(bundle / "EraTW-Next.exe"), "--check"], cwd=bundle, env=env, check=True, timeout=180)

        # Run the new assembled host, with the actual packaged engine and an isolated upstream fixture.
        sys.path.insert(0, str(source))
        from tools.ci.native import validate_run, write_backdrop_probe
        probe = scratch / "native-probe"
        probe.mkdir()
        shutil.copytree(host / "Next/fixture", probe / "game")
        profile, watch = write_backdrop_probe(probe)
        log = probe / "native.log"
        runtime = bundle / "runtime/dotnet"
        smoke_env = {**env, "DOTNET_ROOT": str(runtime), "DOTNET_ROOT_X64": str(runtime),
                     "DOTNET_MULTILEVEL_LOOKUP": "0"}
        run = subprocess.run([str(bundle / ENGINE), "--headless", "--path", str(host), "--log-file", str(log),
                              "res://Next/NextWorkbench.tscn", "--", "--next-self-test",
                              f"--game-root={probe / 'game'}", "--expected-welcome=NEXT_READY",
                              f"--next-watch={watch}", f"--next-background-map={profile}",
                              f"--next-appearance-test-file={probe / 'appearance.json'}",
                              "--next-appearance-test-mode=write"],
                             cwd=host, env=smoke_env, timeout=180)
        evidence = log.read_text(encoding="utf-8", errors="replace")
        print(evidence)
        validate_run(subprocess.CompletedProcess(run.args, run.returncode, evidence, ""))
        require({p.name for p in (host / "Next/media/bgm").glob("*.ogg")} == AUDIO and
                all(digest(desired / n) == digest(host / "Next/media/bgm" / n) for n in AUDIO),
                "Packaged audio bytes differ from main")
        require(digest(host / DLL) == stamp["host_sha256"], "Packaged host changed during smoke")

        from native_atlas_probe import probe as verify_production_atlas
        verify_production_atlas(bundle, source, scratch, bundle / ENGINE)

        # Copy only members already in the public RC and those added above, never test outputs.
        with zipfile.ZipFile(rc) as archive:
            members = {PurePosixPath(n.filename).relative_to(OLD_ROOT).as_posix()
                       for n in archive.infolist() if not n.is_dir()}
        members.update("host/Next/" + str(PurePosixPath(name).relative_to("integrations/gemuera"))
                       for name in changed)
        artifact = output / (NAME + ".zip")
        with zipfile.ZipFile(artifact, "x", zipfile.ZIP_DEFLATED, compresslevel=2) as archive:
            for name in sorted(members):
                archive.write(bundle / name, NAME + "/" + name)
        with zipfile.ZipFile(artifact) as archive:
            require(archive.testzip() is None and len(archive.namelist()) == len(members), "Final ZIP integrity")
        (output / (artifact.name + ".sha256")).write_text(f"{digest(artifact)}  {artifact.name}\n", encoding="ascii")
        print(f"ERATW_022_PASS {artifact.name} bytes={artifact.stat().st_size}")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--prepare-feed"]:
        prepare_feed(*(Path(arg).resolve() for arg in sys.argv[2:]))
    else:
        main()
