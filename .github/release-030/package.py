"""Build the exact merged main Windows package from the pinned public carrier."""
import importlib.util
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import stat
import subprocess
import sys
import tempfile
import time
import zipfile

RC_SHA = '07ec24537f5303fbf4754d9d076db2f97b8cab435784874c7f5349218e2ed786'
OLD = 'EraTW-Next-v0.2.2-win-x64'
NAME = 'EraTW-Next-v0.3.0-win-x64'
PIN = 'ff3ce7e090f33c8f935878765e345e9cf1b8904c'
OLD_REVISION = 'a321b18b5c2be9c4e6e87a28f9baac16e9417c30'
RUNTIME_TOOLS = ('run_mounted_trial.py','modern_entry.py','native_client.py','compose_gemuera.py','kojo_regex_overlay.py','mod_vm_hooks.py',
                 'n01/launch.py','n01/rule_profile.py','authoring/document.py',
                 'authoring/file_lock.py','authoring/preview_diff.py')

def stage_runtime_tools(source, put):
    for name in RUNTIME_TOOLS:
        put(source/'tools'/name, 'runtime/tools/'+name)
    # The verifier is imported from the extracted runtime. Its reference
    # scene must be independent of all three host files under inspection.
    scene = 'integrations/gemuera/NextWorkbench.tscn'
    put(source/scene, 'runtime/'+scene)


def recipe():
    os.environ['SOURCE_SHA'] = os.environ['GITHUB_SHA']
    spec = importlib.util.spec_from_file_location('release022', Path('old-recipe/.github/release-021/package.py').resolve())
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.RC_SHA = RC_SHA
    module.OLD_ROOT = OLD
    return module

def smoke(bundle, scratch, engine, require):
    # Import the staged shipping runtime, not the checkout's copy.
    sys.path.insert(0, str(bundle/'runtime'))
    from tools.n01 import launch
    from tools.native_client import NativeClient
    from tools.modern_entry import verify_modern_entries
    data = scratch/'native-smoke'
    data.mkdir()
    mount, host = bundle/'mount', bundle/'host'
    verify_modern_entries(host)
    media, runtime, endpoint = mount/'media', bundle/'runtime/dotnet', data/'endpoint.json'
    with launch.prepare(mount/'tables', mount/'n01/native.json', data/'saves') as staged:
        staged.verify()
        child = {**staged.env, 'DOTNET_ROOT': str(runtime), 'DOTNET_ROOT_X64': str(runtime),
                 'DOTNET_MULTILEVEL_LOOKUP': '0', 'ERATW_N01_LOCAL_LARGE_PACK': '384',
                 'ERATW_N01_MOD_OFFICIAL': str(bundle/'runtime/mods/official')}
        child.pop('ERATW_N01_MOD_COMMUNITY', None)
        cmd = [str(bundle/engine), '--headless', '--path', str(host), 'res://Next/NextWorkbench.tscn', '--',
               f'--game-root={staged.game}', f'--next-media={media}', f'--next-watch={media/"watch.json"}',
               '--next-region=n01-tw-a-4910', '--next-h07-live-preview',
               '--next-trial-acceptance', f'--next-control={endpoint}']
        log_path = data/'host.log'
        with log_path.open('wb') as log, subprocess.Popen(cmd, cwd=host, env=child, stdout=log, stderr=subprocess.STDOUT) as proc:
            deadline = time.monotonic()+240
            client = None
            def wait(pred):
                nonlocal client
                while time.monotonic() < deadline and proc.poll() is None:
                    if endpoint.is_file():
                        try:
                            if client is None:
                                client = NativeClient(endpoint, timeout=8)
                            frame = client.observe().get('frame')
                            if frame and pred(frame):
                                return frame
                        except (TimeoutError, ConnectionError):
                            pass
                    time.sleep(.12)
                raise RuntimeError(f'Shipping host wait timed out (exit={proc.poll()})')
            try:
                frame = wait(lambda f: f.get('FunctionName')=='SYSTEM_TITLE' and f['RequestId']>=0)
                require(sum(c['Value']=='0' for c in frame['Choices'])==1, 'No exact native start choice')
                require(client.submit(frame, '0').get('queued'), 'Native title start not accepted')
                successor = wait(lambda f: f['RequestId']>frame['RequestId'])
                receipt = successor.get('Receipt') or {}
                require(successor['SessionId']==frame['SessionId'] and
                        receipt.get('RequestId')==frame['RequestId'] and receipt.get('Value')=='0' and
                        receipt.get('Outcome')=='handled', 'Missing native start consumption receipt')
                require(client.request('close').get('ok') and proc.wait(timeout=30)==0, 'Shipping host did not shut down cleanly')
            finally:
                if proc.poll() is None:
                    proc.kill()
                    proc.wait()
        evidence = log_path.read_text(encoding='utf-8', errors='replace')
        require('ERATW_NATIVE_SHUTDOWN:PASS' in evidence, 'No clean native shutdown marker')
    print('ERATW_030_HEADLESS_PASS title-start-successor-close')

def assemble(old, rc, build, source, output):
    require, digest = old.require, old.digest
    def git(*args):
        return subprocess.check_output(['git','-C',str(source),*args], text=True, encoding='utf-8').strip()
    revision, tree = git('rev-parse','HEAD'), git('rev-parse','HEAD^{tree}')
    require(revision==os.environ['GITHUB_SHA'] and os.environ['GITHUB_REF']=='refs/heads/main'
            and digest(rc)==RC_SHA, 'Wrong main/carrier identity')
    output.mkdir(exist_ok=False)
    dll=PurePosixPath(old.DLL)
    bindir, deps=dll.parent.as_posix(), dll.with_suffix('.deps.json').as_posix()
    with tempfile.TemporaryDirectory(prefix='eratw-030-') as d:
        scratch=Path(d)
        bundle=scratch/NAME
        bundle.mkdir()
        members=set()
        with zipfile.ZipFile(rc) as z:
            seen=set()
            for item in z.infolist():
                raw=item.filename
                parts=PurePosixPath(raw).parts
                require(parts and parts[0]==OLD and not {'..','.'}.intersection(raw.split('/'))
                        and not any(x in raw for x in ('\\',':')) and raw.casefold() not in seen
                        and not stat.S_ISLNK(item.external_attr>>16), 'Unsafe carrier member')
                seen.add(raw.casefold())
                if item.is_dir():
                    continue
                rel='/'.join(parts[1:])
                require(bool(rel), 'Empty carrier path')
                if rel.startswith(('host/'+bindir+'/', 'host/Next/fixture/', 'runtime/mods/official/')):
                    continue
                if any(x.casefold() in {'.git','.local','.planning','saves','n01-saves','history','logs','reference-media-4981'}
                       for x in parts[1:]) or PurePosixPath(rel).suffix.casefold() in {'.erb','.erh','.pdb','.log'}:
                    continue
                p=bundle/rel
                p.parent.mkdir(parents=True, exist_ok=True)
                with z.open(item) as src, p.open('xb') as dst:
                    shutil.copyfileobj(src,dst)
                members.add(rel)
            stamp=json.loads((bundle/'candidate.json').read_bytes())
            def original(rel):
                import hashlib
                with z.open(OLD+'/'+rel) as f:
                    return hashlib.file_digest(f,'sha256').hexdigest()
            require(stamp['revision']==OLD_REVISION and original('host/'+old.DLL)==stamp['host_sha256']
                    and digest(bundle/old.ENGINE)==stamp['engine_sha256']
                    and digest(bundle/'mount/n01/native.json')==stamp['pack_sha256']
                    and json.loads((bundle/'mount/n01/receipt.json').read_bytes())['pack_sha256']==stamp['pack_sha256'],
                    'Invalid public carrier receipt')
        def put(src,rel):
            dst=bundle/rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src,dst)
            members.add(rel)
        host=bundle/'host'
        manifest=json.loads((build/'.next-overlay.json').read_text('utf-8'))
        require(manifest['upstream']==PIN,'Wrong composed upstream')
        previous_overlay=host/'.next-overlay.json'
        if previous_overlay.is_file():
            obsolete=set(json.loads(previous_overlay.read_bytes())['files'])-manifest['files'].keys()
            for rel in obsolete:
                require(rel.startswith('Next/') and '..' not in PurePosixPath(rel).parts,
                        'Unexpected obsolete upstream path')
                if 'host/'+rel in members:
                    (host/rel).unlink()
                    members.remove('host/'+rel)
        for rel,sha in manifest['files'].items():
            require(digest(build/rel)==sha,'Compose mismatch: '+rel)
            if PurePosixPath(rel).suffix.lower() not in {'.erb','.erh'} and not rel.startswith('Next/fixture/'):
                put(build/rel,'host/'+rel)
        put(build/'.next-overlay.json','host/.next-overlay.json')
        for p in (build/bindir).rglob('*'):
            if p.is_file() and (p.suffix in {'.dll','.so','.dylib','.a'} or
                                p.name.endswith(('.deps.json','.runtimeconfig.json'))):
                put(p,'host/'+p.relative_to(build).as_posix())
        require(digest(host/old.DLL)==digest(build/old.DLL) and digest(host/deps)==digest(build/deps),
                'Wrong managed build output')
        put(Path(os.environ['NEW_LAUNCHER']),'EraTW-Next.exe')
        stage_runtime_tools(source, put)
        mods={}
        for rel in git('ls-files','--','mods/official').splitlines():
            p=source/rel
            require(p.suffix=='.json' and not p.is_symlink(),'Unexpected official data: '+rel)
            put(p,'runtime/'+rel)
            if p.name=='manifest.json':
                data=json.loads(p.read_text(encoding='utf-8-sig'))
                mods[rel]={'sha256':digest(p),'requires':data.get('requires',[]),'load_after':data.get('load_after',[])}
        require(len(mods)==72,'Official manifest count differs from reviewed source')
        bgm=host/'Next/media/bgm'
        require({p.name for p in bgm.glob('*.ogg')}==old.AUDIO and
                all(digest(bgm/n)==digest(build/'Next/media/bgm'/n) for n in old.AUDIO),
                'Invalid 55-track BGM set')
        scene_assets=build/'Next/media/gensokyo'
        shipped_scenes=host/'Next/media/gensokyo'
        scene_files={p.relative_to(scene_assets).as_posix():digest(p)
                     for p in scene_assets.rglob('*') if p.is_file()}
        require(len([n for n in scene_files if n.lower().endswith('.jpg')])==60 and
                all(digest(shipped_scenes/n)==sha for n,sha in scene_files.items()),
                'Current 0.3.0 scene/map assets do not match the final source')
        for n in old.AUDIO:
            with (bgm/n).open('rb') as stream:
                header=stream.read(128)
            require((bgm/n).stat().st_size <= 2*1024*1024 and header.startswith(b'OggS')
                    and b'\x01vorbis' in header,'Wrong BGM format')
        (bundle/'试玩说明.txt').write_text('EraTW-Next 0.3.0 · Windows x64 试玩版\n请完整解压到新的可写目录，双击 EraTW-Next.exe；不要覆盖旧安装，升级前备份存档。许可见 notices/。\n',encoding='utf-8-sig')
        members.add('试玩说明.txt')
        stamp.update(revision=revision,tree=tree,version='0.3.0',upstream=PIN,
                     host_sha256=digest(host/old.DLL),launcher_sha256=digest(bundle/'EraTW-Next.exe'),
                     previous_trial_sha256=RC_SHA,bgm_tracks=55,scene_assets=scene_files,official_mod_manifests=mods,
                     managed_deps_sha256=digest(host/deps),
                     acceptance='windows-x64-launcher-check-and-headless-native-title-start-close')
        (bundle/'candidate.json').write_text(json.dumps(stamp,indent=2)+'\n',encoding='utf-8')
        inventory={n:{'bytes':(bundle/n).stat().st_size,'sha256':digest(bundle/n)} for n in sorted(members)}
        env={**os.environ,'APPDATA':str(scratch/'roaming'),'LOCALAPPDATA':str(scratch/'local')}
        subprocess.run([str(bundle/'EraTW-Next.exe'),'--check'],cwd=bundle,env=env,check=True,timeout=180)
        smoke(bundle,scratch,old.ENGINE,require)
        require(all(digest(bundle/n)==info['sha256'] for n,info in inventory.items()),
                'Accepted package files changed during smoke')
        (bundle/'release-files.json').write_text(json.dumps(inventory,sort_keys=True)+'\n',encoding='utf-8')
        members.add('release-files.json')
        artifact=output/(NAME+'.zip')
        with zipfile.ZipFile(artifact,'x',zipfile.ZIP_DEFLATED,compresslevel=2) as z:
            for n in sorted(members):
                z.write(bundle/n,NAME+'/'+n)
        with zipfile.ZipFile(artifact) as z:
            require(z.testzip() is None and len(z.namelist())==len(members),'Bad final ZIP')
        (output/(artifact.name+'.sha256')).write_text(f'{digest(artifact)}  {artifact.name}\n',encoding='ascii')
        print(f'ERATW_030_PASS {revision} {tree} {artifact.name} {artifact.stat().st_size} bytes')

if __name__=='__main__':
    old=recipe()
    if sys.argv[1:2]==['--prepare-feed']:
        old.prepare_feed(*(Path(arg).resolve() for arg in sys.argv[2:]))
    else:
        assemble(old, *(Path(arg).resolve() for arg in sys.argv[1:]))
