"""Private 4.981 method closures. No replacement of a legacy public label."""
from dataclasses import fields, is_dataclass, replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .batch import Source
from .compiler import lower
from .equivalence import equal_ir
from .kojo_indices import _read
from .kojo_state import _available
from .symbols import Symbols
from .terms import Invalid, Method, calls


NAME = 'k30_c_name'
_OLD = '4e451e45a21010d26ce92e5727a1c5b1eb9d090db8f697cbb06bb6acddf30b0e'
_NEW = '48acb837e9eede07f30a2a657e04437c83833694926025c354595c1a2fc68641'
_MAP = 'ERB/MOVEMENTS/物件関連/COMMON2.ERB'
_GMF = 'ERB/DLC/GENSOKYO_MAP_FIX/幻想乡地图重修.ERB'
_TOUCH = 'ERB/fromEN/Addition/ADD_ACTIVE_TOUCH.ERB'
# Each row pins the whole release definition including its unreachable arms.
_COUNT = {'GET_TARGETNUM': ('ERB/COMMON.ERB', '3e96deefb3795ece05d1d92adf915fd09e8e23900cecda62325b5ec967ee6ab2')}
_ADDRESS = {
    'GMF_ERROR_INFO_PRINT': (_GMF, 'd25bab21fdad93ac7cc6dff8ddfd7ceae6b628807f77447d6adaf850678cc944'),
    'GMF_GETBIT': (_GMF, '43aa3024abe56b76a441f449f9da087f580e3efee8b43341293b848fdd2f40a1'),
    'GET_HOME_MAP': (_MAP, '5a98f8ad3392452c74c8dd11002ce8c887ba4e26ab071c3ab5bd53c92252c4ca'),
    'CHK_DATENOW': (_MAP, '72301037177a7e042758b2e44f6fe2d61c6d209b7add65a45eafd0dc684d0dda'),
    'GET_TRIBENAME': ('ERB/ステータス表示関連/PRINT_TALENTNAME.ERB',
                      '5c842aa9625cac3e56828f16741f5864e7a9a9036e826cf8797e6e419447f7ec'),
}
_POSE = {
    'ADD_TEMPTOUCH_MASTER_POSE_TR': (_TOUCH, '0cf542939352df45fda7ae164b3750c94f932a74cc828ee5c8f17c2f32009e49'),
    'ADD_MASTER_POSE_TR': (_TOUCH, '6d58ab4ebbd6d02604a5dbcadd42fc8aa902bd690f0a4d93ca32cb0fff548b4f'),
    'MASTER_POSE': ('ERB/ステータス計算関連/SOURCE/SOURCE_POSE.ERB',
                    '64f5c33b4dd0bc10ac7740a0808e0bc5564aea95e34db44558157ecdd28c323b'),
}
_NAMES = {n: 'G98' + n[3:] for n in _COUNT | _ADDRESS | _POSE}
_NAME_CALLS = {k.casefold(): _NAMES[k].casefold() for k in ('GET_TARGETNUM','CHK_DATENOW','GET_TRIBENAME')}
_POSE_CALL = {'master_pose': _NAMES['MASTER_POSE'].casefold()}
_DECL = 'zz-kojo-delta/map-g.erh'
_MAP_DATA = {'GENSOKYO_MAP_FIX': 'ERB/DLC/DLC.ERH', 'GMF_HOME_MAP': _GMF.rpartition('/')[0]+'/GENSOKYO_MAP_FIX.ERH'}
_MAP_RAW = ''.join(f'#DIM SAVEDATA {k}\n' for k in _MAP_DATA).encode()


def _fields(source):
    header = Symbols(native=True, engine_ordered=True, macro_names=set())
    header.header(_DECL, _MAP_RAW, strict=True, source=source)
    if list(header.shared) != list(_MAP_DATA):
        raise Invalid('map-fields')
    return header.shared


def _extend(scope, extra):
    return replace(scope, shared=scope.shared | extra, reserved=scope.reserved | extra.keys())


def install(build, selected, sources):
    if _NAME_CALLS['chk_datenow'] not in selected:
        return build
    if (_DECL in sources or _DECL <= build.manifest[-1].path
            or any(build.symbols.has_shared(k) for k in _MAP_DATA)):
        raise Invalid('map-field-collision')
    sources[_DECL] = _MAP_RAW
    header = Source(_DECL, sha256(_MAP_RAW).hexdigest(), 'utf-8')
    return replace(build, symbols=_extend(build.symbols, _fields(len(build.manifest))),
                   manifest=(*build.manifest, header))


def expected_layout(build, selected, original):
    if _NAME_CALLS['chk_datenow'] in selected:
        # The optional options/paint headers are verified independently.
        pos = next((i for i, src in enumerate(build.manifest) if src.path == _DECL), -1)
        if build.manifest[pos] != Source(_DECL, sha256(_MAP_RAW).hexdigest(), 'utf-8'):
            raise Invalid('map-header')
        original = original + [d.wire() for d in _fields(pos).values()]
    return original


def _saved(scope, key, size=1):
    d = scope.shared_decl(key)
    return (d and d.name == key and d.save and not d.global_save and not d.chara and d.kind == 'int'
            and d.size == size and d.second is None and d.third is None and d.const_values is None)


def _touch_ready(scope):
    # Do NOT create zero-filled copies. v17 TEQUIP cannot recover actor, ordering,
    # duplicates or reset tombstones. Require an actual 4.981 state provider.
    if not _saved(scope, 'ADD_TEMPTOUCHMODE'):
        return False
    for prefix, cap, extra in [('TOUCH', 50, 'HISTORY'), ('TEMPTOUCH', 10, 'RESET')]:
        if (scope.constant('ADD_MAX'+prefix) != cap or not all(
                _saved(scope, 'ADD_'+prefix+'_'+k, cap)
                for k in ('ACTIVE', 'ACTOR', 'TARGET', 'TARGET_PART', 'ACTOR_PART', extra))):
            return False
    return True


def _tribe(new, block):
    # Only the CASE discriminants are constant. The actual index and each
    # TALENT:CHARA:ARG read stay live. v17 lacks two release name lookups.
    dim = _read(new, 'ERB/DIM.ERH').decode('utf-8-sig')
    table = {}
    for ext in ('csv', 'als'):
        for line in _read(new, 'CSV/Talent.'+ext).decode('utf-8-sig').splitlines():
            pair = line.split(';')[0].split(',')
            if len(pair) >= 2 and pair[0].isdigit():
                table.setdefault(pair[1].strip(), set()).add(int(pair[0]))
    def column(m):
        key = m[1].decode()
        if len(table.get(key, ())) != 1:
            raise Invalid('tribe-key:'+key)
        n, = table[key]
        return str(n).encode().ljust(len(m[0]))
    def constant(m):
        matches = re.findall(r'(?m)^#DIMS CONST '+re.escape(m[1].decode())+r'\s*=\s*("[^"\r\n]*")', dim)
        if len(matches) != 1 or len(matches[0].encode()) > len(m[0]):
            raise Invalid('tribe-value')
        return matches[0].encode().ljust(len(m[0]))
    block = re.sub(rb'GETNUM\(TALENT, "([^"]+)"\)', column, block)
    return re.sub(rb'(TALENTVALUE_[^\s;]+)', constant, block)


def _compile(new, specs, scope, package, unique):
    result, sources = {}, {}
    for name, (path, digest) in specs.items():
        label = _NAMES[name]
        if not _available(label, scope, package, unique):
            raise Invalid('support-name:'+label)
        if path not in sources:
            sources[path] = _read(new, path)
        raw = sources[path]
        hits = list(re.finditer(rb'(?ims)^@'+name.encode()+rb'\b.*?(?=^@|\Z)', raw))
        if len(hits) != 1 or sha256(hits[0][0]).hexdigest() != digest:
            raise Invalid('support-source:'+name)
        block = hits[0][0]
        if name == 'GET_TRIBENAME':
            block = _tribe(new, block)
        if name == 'GET_TARGETNUM':
            # FINDELEMENT defaults to the source vector length (v17 has 1000).
            block = block.replace(b'FINDELEMENT(TARGET, 0)', b'FINDELEMENT(TARGET, 0, 0, 300)')
        for old, private in _NAMES.items():
            block = re.sub(rb'\b'+old.encode()+rb'(?=\()', private.encode(), block)
        # Make only pinned typed exits explicit. In particular preserve the
        # unconditional PLAYER delegation *and* its entire dead trailing body.
        if name in ('GET_TRIBENAME', 'GMF_GETBIT', 'MASTER_POSE', 'ADD_MASTER_POSE_TR'):
            block += b'\nRETURNF ""\n' if name == 'GET_TRIBENAME' else b'\nRETURNF 0\n'
        key = label.casefold()
        scope = kc.helper_symbols(scope, [(key,block)])
        view = re.sub(rb'[^\r\n]', b' ', raw[:hits[0].start()]) + block
        group = lower(view, author=False, aliases={}, symbols=scope)
        if len(group) != 1 or key not in scope.methods:
            raise Invalid('support-declaration:'+name)
        u, = group
        if u.source_name != label or not u.method or not kc.auxiliary_frame(u):
            raise Invalid(f'support-body:{name}:{[(e.code,e.at.line) for e in u.issues[:2]]}')
        for op in u.ops:
            for edge in calls(op.value):
                if edge.name not in result:
                    raise Invalid('support-edge:'+edge.name)
                kc.checked_edge(op,edge,result[edge.name][2],package)
        # An explicit structural tail can extend past the original source interval.
        result[key] = path+'#'+name, view, u
    return result


def prepare(new, scope, package, unique, eligible, leaves):
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return
    pose = _touch_ready(scope)
    address = NAME in eligible
    if not (address or pose):
        return
    if not re.search(rb'(?m)^TARGET,300\s*$', _read(new, 'CSV/VariableSize.csv')):
        raise Invalid('target-capacity')
    specs = dict(_COUNT)
    if address:
        for k, path in _MAP_DATA.items():
            decls = [s.partition(';')[0].strip() for s in _read(new,path).decode('utf-8-sig').splitlines()]
            if not _available(k,scope,package,unique) or decls.count('#DIM SAVEDATA '+k) != 1:
                raise Invalid('map-declaration:'+k)
        if not _saved(scope,'MAIN_MAP') or not _saved(scope,'RANDOM_CHARANUM'):
            raise Invalid('map-state')
        for bank, key, n in [('CFLAG','デート中',12),('CFLAG','現在位置',300),('CFLAG','ブチギレ',318),
                             ('MARK','反発刻印',3),('TALENT','恋慕',3),('TALENT','人类',190),
                             ('TALENT','妖怪',191),('TALENT','追加種族',197)]:
            d = scope.names.get((bank,key))
            if not d or d.number != n:
                raise Invalid('support-column:'+key)
        specs.update(_ADDRESS)
        scope = _extend(scope, _fields(0))
    if pose:
        specs.update(_POSE)
    result = _compile(new, specs, scope, package, unique)
    if result.keys() & leaves.keys():
        raise Invalid('support-collision')
    leaves.update(result)


def _redirect(value, names):
    # Type-preserving alpha conversion, including calls inside format, index,
    # short-circuit and argument nodes. Do not rewrite strings or procedure TRY.
    if isinstance(value, tuple):
        parts = tuple(_redirect(v, names) for v in value)
        return type(value)(*parts) if hasattr(value,'_fields') else parts
    if not is_dataclass(value):
        return value
    changes = {f.name:_redirect(getattr(value,f.name),names) for f in fields(value) if f.init}
    if isinstance(value, Method) and value.name in names:
        changes['name'] = names[value.name]
    return replace(value, **changes)


def project(group, leaves):
    pose = _POSE_CALL if _POSE_CALL['master_pose'] in leaves else {}
    def redirect(u):
        names = pose
        if u.name == NAME and set(_NAME_CALLS.values()) <= leaves.keys():
            names = names | _NAME_CALLS
        if not names or u.issues:
            return u
        ops = tuple(o._replace(value=_redirect(o.value,names)) if any(
            isinstance(c,Method) and c.name in names for c in calls(o.value)) else o for o in u.ops)
        return replace(u,ops=ops) if ops != u.ops else u
    return tuple(map(redirect,group))


def compatible(row, previous, prior, unit):
    if unit.name != NAME:
        return False
    before = previous.get((row['old_path'],row['old_line']))
    # The inventory gate has verified the exact incoming raw hash. The changed
    # frame is internal: no ref formals, old/new private declarations identical.
    # VARSET and both SPLITs execute with the *new* capacities, including RESULT.
    return (row['raw_hash'] == _NEW and row['actor'] == 30 and row['author'] == '映姫様'
            and row['kind'] == 'auxiliary' and row['status'] == 'changed' and not row['conflict']
            and before and before['raw_hash'] == _OLD and not before['conflict']
            and before['name'] == prior.source_name == row['name'] == unit.source_name
            and prior.header.line == row['old_line'] and unit.header.line == row['line']
            and prior.method and unit.method and prior.returns == unit.returns == 'str'
            and kc.auxiliary_frame(prior) and kc.auxiliary_frame(unit)
            and equal_ir(prior.params,unit.params) and equal_ir(prior.private,unit.private)
            and (prior.local_size,prior.locals_size) == (None,None)
            and (unit.local_size,unit.locals_size) == (1,2)
            and {c.name for o in unit.ops for c in calls(o.value)} == set(_NAME_CALLS.values()))
