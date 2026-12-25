"""Build CLI fixtures; Git, compose's cold pass and .NET are process boundaries, not real builds."""
import hashlib
import json
import os
from pathlib import Path
import sys
from types import SimpleNamespace
import xml.etree.ElementTree as ET
import zipfile

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools import offline_build as build


@pytest.fixture
def offline(tmp_path, monkeypatch):
    root, upstream, feed = (tmp_path / k for k in ('checkout', 'upstream', 'feed'))
    upstream.mkdir()
    feed.mkdir()
    pin = '1' * 40
    project = '<Project Sdk="example"/>'
    for name, data in {
        'tools/candidates.lock.json': json.dumps({'repositories': {'gemuera': {'commit': pin}}}),
        'tools/compose_gemuera.py': '', 'tools/mod_vm_hooks.py': '', 'tools/kojo_regex_overlay.py': '',
        'integrations/gemuera/A.cs': 'one', 'integrations/gemuera/B.cs': 'two',
        'global.json': '{"sdk":{"version":"10.0.100"}}',
        'apps/player/EraTW.Next.Player.csproj': project, 'apps/player/Player.cs': 'old player',
        'packages/runtime/Scene.cs': 'old scene',
    }.items():
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(data, encoding='utf-8')
    package = feed / 'example.1.0.nupkg'
    package.write_bytes(b'v1')
    monkeypatch.setattr(build, 'ROOT', root)
    events, builds = [], []

    def output(argv, **kw):
        if argv[1:] == ['--version']:
            return json.loads((kw['cwd'] / 'global.json').read_text())['sdk']['version']
        if argv[1] == 'ls-files':
            return b'\0'.join(p.relative_to(root).as_posix().encode() for d in ('apps/player', 'packages/runtime')
                              for p in (root / d).iterdir() if p.is_file())
        assert argv[1:4] == ['-C', str(upstream), 'rev-parse']
        return f'{pin}\n{upstream}\n'

    def execute(argv, **kw):
        if 'archive' in argv:
            events.append('archive')
            with zipfile.ZipFile(kw['stdout'], 'w') as archive:
                archive.writestr('gemuera-c#.csproj', project)
                archive.writestr('Upstream.cs', 'pinned original')
        elif argv[1].endswith('compose_gemuera.py'):
            events.append('compose')
            host = Path(argv[2])
            (host / 'Next').mkdir(exist_ok=True)
            files = {}
            for path in (root / 'integrations/gemuera').glob('*.cs'):
                data = path.read_bytes()
                name = 'Next/' + path.name
                (host / name).write_bytes(data)
                files[name] = hashlib.sha256(data).hexdigest()
            (host / '.next-overlay.json').write_text(json.dumps({'upstream': pin, 'files': files}), 'utf-8')
        elif argv[1] == 'restore':
            events.append('restore')
            obj = Path(argv[2]).parent / '.godot/mono/temp/obj'
            obj.mkdir(parents=True, exist_ok=True)
            packages = Path(kw['env']['NUGET_PACKAGES'])
            packages.mkdir(exist_ok=True)
            (packages / 'restored.dll').write_bytes(package.read_bytes())
            (obj / 'project.assets.json').write_text('{}')
        else:
            assert argv[1] == 'build' and '--no-restore' in argv
            events.append('build')
            builds.append(Path(argv[2]).parent)
            out = builds[-1] / 'bin'
            out.mkdir(exist_ok=True)
            source = 'Next/A.cs' if (builds[-1] / 'Next').is_dir() else 'Player.cs'
            (out / 'result').write_bytes((builds[-1] / source).read_bytes())

    monkeypatch.setattr(build, 'subprocess', SimpleNamespace(check_output=output, run=execute))

    def invoke(*options, player=False):
        args = ['offline_build.py', '--dotnet', sys.executable, '--source', str(feed), *map(str, options)]
        if not player:
            args += ['--upstream', str(upstream)]
        monkeypatch.setattr(sys, 'argv', args)
        events.clear()
        assert build.main() == 0
        return builds[-1], list(events)

    return invoke, root, feed


def test_existing_native_cli_and_warm_hit(offline, capsys):
    invoke, _, feed = offline
    host, cold = invoke('--source', feed)
    assert cold == ['archive', 'compose', 'restore', 'build']
    assert [s.get('value') for s in ET.parse(host.parent / 'NuGet.Config').findall('.//add')] == [str(feed)] * 2
    (host / 'bin/keep').touch()
    assert invoke('--source', feed) == (host, ['build'])
    assert (host / 'bin/keep').exists() and 'restore:' in capsys.readouterr().out


def test_one_native_source_syncs_without_recomposing(offline):
    invoke, root, _ = offline
    host, _ = invoke()
    other = host / 'Next/B.cs'
    os.utime(other, (100_000_000, 100_000_000))
    before = other.stat().st_mtime_ns
    (root / 'integrations/gemuera/A.cs').write_text('changed')
    assert invoke() == (host, ['build'])
    assert (host / 'bin/result').read_text() == 'changed'
    assert other.stat().st_mtime_ns == before


def test_clean_recreates_workspace_not_cache_parent(offline, tmp_path):
    invoke, _, _ = offline
    cache = tmp_path / 'external'
    host, _ = invoke('--cache-dir', cache)
    (host / 'bin/stale').touch()
    sibling = cache / 'keep'
    sibling.touch()
    assert invoke('--cache-dir', cache, '--clean') == (host, ['archive', 'compose', 'restore', 'build'])
    assert sibling.exists() and not (host / 'bin/stale').exists()


def test_republished_trusted_feed_gets_new_packages(offline):
    invoke, _, feed = offline
    old, _ = invoke()
    (feed / 'example.1.0.nupkg').write_bytes(b'v2')
    new, actions = invoke()
    assert old != new and actions == ['archive', 'compose', 'restore', 'build']
    assert (new.parent / 'packages/restored.dll').read_bytes() == b'v2'


def test_player_reuses_outputs_and_drops_retired_source(offline):
    invoke, root, _ = offline
    player, actions = invoke(player=True)
    assert actions == ['restore', 'build']
    assert invoke(player=True) == (player, ['build'])
    (root / 'packages/runtime/Scene.cs').unlink()
    (root / 'apps/player/Player.cs').write_text('new player')
    assert invoke(player=True) == (player, ['build'])
    assert not (player.parents[1] / 'packages/runtime/Scene.cs').exists()
    assert (player / 'bin/result').read_text() == 'new player'
