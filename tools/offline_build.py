#!/usr/bin/env python3
"""Build the synthetic player or an isolated pinned native host from trusted local NuGet feeds."""
from __future__ import annotations

import argparse
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import sysconfig
import tempfile
from time import perf_counter
import xml.etree.ElementTree as ET
import zipfile

if __package__:
    from .compose_gemuera import sync_existing_sources
else:
    from compose_gemuera import sync_existing_sources

ROOT = Path(__file__).resolve().parents[1]
GENERATED = {'bin', 'obj', '.godot'}


def digest(value) -> str:
    return hashlib.sha256(json.dumps(value, sort_keys=True).encode()).hexdigest()


def inventory(root, files):
    result = {}
    for path in files:
        with path.open('rb') as src:
            result[path.relative_to(root).as_posix()] = hashlib.file_digest(src, 'sha256').hexdigest()
    return result


def files_in(root, exclude=(), skip=None):
    for here, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in exclude and Path(here, d) != skip]
        for name in files:
            yield Path(here, name)


def write_changed(path, data):
    if not path.is_file() or path.read_bytes() != data:
        path.write_bytes(data)


def elapsed(stage, start, status):
    print(f'{stage}: {perf_counter() - start:.3f}s [{status}]', flush=True)


@contextmanager
def exclusive(path):
    # OS releases the checkout/mode lock on exit, including interrupted builds.
    with path.open('a+b') as lock:
        if os.name == 'nt':
            import msvcrt
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def player_snapshot(tree, previous):
    tracked = subprocess.check_output(
        ['git', 'ls-files', '-z', '--', 'apps/player', 'packages/runtime',
         'integrations/gemuera/WaitCheckpointStore.cs'], cwd=ROOT)
    files = [ROOT / e.decode('utf-8') for e in tracked.split(b'\0') if e]
    for source in files:
        if source.is_symlink() or not source.resolve(strict=True).is_relative_to(ROOT):
            raise ValueError(f'Expected local project file: {source}')
    current = inventory(ROOT, files)
    for name, signature in current.items():
        if previous.get(name) != signature:
            (tree / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / name, tree / name)
    for name in previous.keys() - current.keys():
        (tree / name).unlink()
    return tree / 'apps/player/EraTW.Next.Player.csproj', current


def native_snapshot(source, tree, state, previous):
    pin = json.loads((ROOT / 'tools/candidates.lock.json').read_text('utf-8'))['repositories']['gemuera']['commit']
    git = ['git', '-C', str(source)]
    env = dict(os.environ, GIT_NO_LAZY_FETCH='1', GIT_NO_REPLACE_OBJECTS='1')
    head, git_dir = subprocess.check_output(
        [*git, 'rev-parse', 'HEAD', '--absolute-git-dir'], env=env, text=True).splitlines()
    if head != pin:
        raise ValueError(f'Expected gEmuera {pin}, got {head}')
    start = perf_counter()
    fresh = not tree.exists() or state.get('pin') != pin
    if fresh:
        if tree.exists():
            shutil.rmtree(tree)
        tree.mkdir()
        with tempfile.TemporaryFile(dir=tree.parent) as archive:
            subprocess.run([*git, 'archive', '--format=zip', pin], env=env, stdout=archive, check=True)
            with zipfile.ZipFile(archive) as files:
                files.extractall(tree)
    elapsed('upstream archive/extract', start, 'miss' if fresh else 'hit')
    start = perf_counter()
    inputs = [ROOT / 'tools' / name for name in ('compose_gemuera.py', 'mod_vm_hooks.py', 'kojo_regex_overlay.py')]
    inputs.extend(files_in(ROOT / 'integrations/gemuera', GENERATED))
    inputs.extend(p for p in files_in(ROOT / 'packages/kojo-core', GENERATED) if p.suffix in {'.cs', '.csproj'})
    current = inventory(ROOT, inputs)
    changed = fresh or current != state.get('overlay')
    status = 'hit'
    if changed:
        if not fresh and sync_existing_sources(tree, ROOT, state['overlay'], current):
            status = 'delta'
        else:
            subprocess.run([sys.executable, str(inputs[0]), str(tree)],
                           env=dict(env, GIT_DIR=git_dir, GIT_WORK_TREE=str(tree)), check=True)
            status = 'compose'
        previous = inventory(tree, files_in(tree, GENERATED))
    elapsed('overlay sync', start, status)
    state.update(pin=pin, overlay=current)
    return tree / 'gemuera-c#.csproj', previous


def restored(work, tree):
    assets = [p for p in files_in(tree) if p.name in {'project.assets.json', 'project.nuget.cache'}
              or p.name.endswith(('.nuget.g.props', '.nuget.g.targets', '.nuget.dgspec.json'))]
    if not any(p.name == 'project.assets.json' for p in assets):
        return None
    return digest(inventory(work, [*assets, *files_in(work / 'packages')]))


def run_build(args, parser, dotnet, space, feeds, config):
    start = perf_counter()
    if args.clean and space.exists():
        if any(f.is_relative_to(space) for f in feeds):
            parser.error('--source cannot be inside the cache being cleaned.')
        shutil.rmtree(space)
    space.mkdir(parents=True, exist_ok=True)
    sdk = ({'version': '9.0.100', 'rollForward': 'latestFeature', 'allowPrerelease': False} if args.upstream
           else json.loads((ROOT / 'global.json').read_text('utf-8'))['sdk'])
    # Keep SDK selection identical even with --cache-dir outside this checkout.
    write_changed(space / 'global.json', json.dumps({'sdk': sdk}).encode())
    actual = subprocess.check_output([dotnet, '--version'], cwd=space, text=True).strip()
    if actual.split('.')[:2] != sdk['version'].split('.')[:2]:
        parser.error(f"Expected compatible SDK for {sdk['version']}, got {actual}")
    sources = [(str(f), inventory(f, (p for p in files_in(f, skip=space.parent) if p.suffix.lower() in {'.nupkg', '.nuspec'})))
               for f in feeds]
    context = digest([dotnet, actual, sdk, sysconfig.get_platform(), sources])[:20]
    work = space / context
    work.mkdir(exist_ok=True)
    print(f'Build workspace: {work}', flush=True)
    settings = work / 'NuGet.Config'
    xml = ET.tostring(config, encoding='utf-8', xml_declaration=True)
    write_changed(settings, xml)
    env = dict(os.environ, NUGET_PACKAGES=str(work / 'packages'), DOTNET_CLI_TELEMETRY_OPTOUT='1',
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true')
    marker = work / 'offline-cache.json'
    state = json.loads(marker.read_text('utf-8')) if marker.exists() else {}
    elapsed('SDK/feeds', start, 'clean' if args.clean else 'hit' if state else 'miss')
    start = perf_counter()
    tree = work / ('host' if args.upstream else 'player-source')
    previous = inventory(tree, files_in(tree, GENERATED))
    if tree.exists() and previous != state.get('source'):
        raise ValueError('Build inputs in the cached workspace were edited or incomplete; use --clean.')
    if args.upstream:
        project, current = native_snapshot(args.upstream.resolve(strict=True), tree, state, previous)
    else:
        project, current = player_snapshot(tree, previous)
    elapsed('source snapshot', start, 'hit' if state.get('source') == current else 'synced')
    print(f'{project.name}: .NET SDK {actual}, project SDK {ET.parse(project).getroot().get("Sdk")}', flush=True)
    start = perf_counter()
    # Non-C# inputs include project graphs, imported props/targets and lock/config files.
    graph = digest({p: h for p, h in current.items() if not p.endswith('.cs') and p != '.next-overlay.json'})
    receipt = restored(work, tree)
    hit = receipt is not None and state.get('restore') == [graph, receipt]
    state['source'] = current
    write_changed(marker, json.dumps(state, sort_keys=True).encode())
    if not hit:
        # A damaged installed package must not be accepted again by a no-op NuGet restore.
        packages = work / 'packages'
        if state.get('restore') and receipt != state['restore'][1] and packages.exists():
            shutil.rmtree(packages)
        force = ['--force'] if state.get('restore') else []
        subprocess.run([dotnet, 'restore', str(project), '--configfile', str(settings), *force],
                       cwd=work, env=env, check=True)
        state['restore'] = [graph, restored(work, tree)]
        write_changed(marker, json.dumps(state, sort_keys=True).encode())
    elapsed('restore', start, 'hit' if hit else 'miss')
    start = perf_counter()
    subprocess.run([dotnet, 'build', str(project), '-c', 'Debug', '--no-restore'],
                   cwd=work, env=env, check=True)
    elapsed('Debug build', start, 'MSBuild incremental' if previous else 'cold')
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', action='append', type=Path, required=True,
                        help='Trusted local NuGet feed or populated packages folder; repeat for additional feeds.')
    parser.add_argument('--upstream', type=Path,
                        help='Read the pinned gEmuera Git checkout instead of building apps/player.')
    parser.add_argument('--dotnet', default='dotnet', help='SDK executable (native: 9, player: 10).')
    parser.add_argument('--cache-dir', type=Path, default=ROOT / '.local/offline-build-cache')
    parser.add_argument('--clean', action='store_true', help='Discard this checkout/target cache for a cold build.')
    args = parser.parse_args()
    executable = shutil.which(args.dotnet)
    if not executable:
        parser.error('dotnet not found; select the required SDK with --dotnet.')
    config = ET.Element('configuration')
    feeds = ET.SubElement(config, 'packageSources')
    ET.SubElement(feeds, 'clear')
    for index, source in enumerate(args.source):
        if (str(source).startswith(('\\\\', '//')) or not source.is_dir()
                or str(source.resolve()).startswith(('\\\\', '//'))):
            parser.error('--source must be an existing local directory.')
        ET.SubElement(feeds, 'add', key=f'local{index}', value=str(source.resolve()))
    cache = args.cache_dir.resolve()
    cache.mkdir(parents=True, exist_ok=True)
    space = cache / ('b05-' + digest([str(ROOT), bool(args.upstream)])[:16])
    with exclusive(space.with_suffix('.lock')):
        return run_build(args, parser, str(Path(executable).absolute()), space,
                         [f.resolve() for f in args.source], config)


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, ValueError, subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        print(f'Offline build failed: {error}', file=sys.stderr)
        raise SystemExit(1)
