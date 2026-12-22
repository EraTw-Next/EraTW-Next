"""Release-only paint fields and the two stateful palette contracts.

The two saved fields belong to the isolated candidate. CSTR:1, in contrast,
is the ONCE ledger itself. Do not manufacture a second flag for its contents.
"""
from dataclasses import replace
from hashlib import sha256
import json
import re

from . import kojo_calls as kc, kojo_state
from .batch import Source, _template
from .compiler import lower
from .equivalence import equal_ir
from .kojo_indices import _read
from .symbols import Symbols
from .terms import FormCall, Format, Invalid, Parameter, Slot, calls


ALICE = 'm_kojo_mas式百合_color_k17'
REMEMBER = 'k17_alicechanged_rmb'
SHIFT = 'm_kojo_別人変身版_color_k69'
RESTORE = 'k69_beforetrain_別人変身版'
CODE = 'k69_colorcode'
_ONCE = 'kjon'
_DECL = 'zz-kojo-delta/paint.erh'
_MAS = '#DIM SAVEDATA MAS_ALICE_ASSUME , 2'
_PAIR = '#DIM CHARADATA SAVEDATA KJ98_SHIFT, 2'
_DIGEST = {
    ALICE: '1f7f337c649cb8636c57072d55c074ee31cd9d91997c0c5ba37915dfab2c1524',
    REMEMBER: 'dad3502f9cfd530a2f134b64c52e9479da87b65560940a35ca82a531eb923c05',
    SHIFT: '52511bacffa77b92ee861c260c73f8f5c47921a9d73582347db6ca10c8cea262',
    RESTORE: '73875efb15dfe16ae5564ab0f5791b88186e089daedbfa126cf8a5a61375f544',
    CODE: 'a48bb39b9fa81ce1f616621612f5a4826a615ba9ab2ef8faed2f7ec732a44db0',
}
_COMMON = 'ERB/COMMON.ERB'
_MISC = 'ERB/魔改内容/Misc.ERB'
_SET = {
    'ONCE': (_COMMON, '65c956883f4701deb02afbe74a53319cbb373850a8ec6725bcd7a48524b56ed9'),
    'COND_STR': (_COMMON, '450154e48c7d9a3f4ac1d0d38e9e7bf83f16305fba5d5d09d9e2d64cbddbb3ba'),
    'SET_UPDATECHECK': (_MISC, '97d9ae43aedbfaf78b491f184ac425f1fa23981843fe872424fb4817f75afd61'),
    'GET_REF_VARNAME': (_MISC, '26de02803e1238adad41758535196eb80a86717e581f0c35f4ee42c8bbfffc60'),
    'SPLIT_F': (_MISC, 'c17efe6ef8e2f269322f33c2a4d5744bfbe1461121e739d4580e7dcef8afd410'),
}
# Only the two pinned ONCE(key) sites. ARG=ARG:1=0, so SET_UPDATECHECK
# receives (key,"CSTR:ONCE", TARGET or MASTER, 1). Keep STRCOUNT and both
# calls: a nonempty ledger without a trailing slash can append twice.
_ONCE_CODE = b'''@KJON(ARGS)
#FUNCTION
#DIM DYNAMIC KJ98_OWNER
#DIMS DYNAMIC KJ98_VALUE
KJ98_OWNER = TARGET == -1 ? MASTER # TARGET
KJ98_VALUE '= CSTR:KJ98_OWNER:1
SIF KJ98_VALUE == ""
    KJ98_VALUE = /
SIF STRCOUNT(KJ98_VALUE,@"/%ARGS%/")
    RETURNF 0
CSTR:KJ98_OWNER:1 = %KJ98_VALUE%%ARGS%/
RETURNF 1
'''
_NUMERIC = re.compile(r'別人変身版_color_k69_[0-9]+')


def _pinned(row):
    return (row and row['status'] == 'added' and not row['conflict'] and row['kind'] == 'auxiliary'
            and row['raw_hash'] == _DIGEST.get(row['name'].casefold()))


def _field(new, path, name, expected):
    code = [s.split(';')[0].strip() for s in _read(new, path).decode('utf-8-sig').splitlines()]
    return (not any(s.startswith('[') for s in code)
            and [s for s in code if name in s.upper()] == [expected])


def _columns(new, path, expected):
    lines = _read(new, path).decode('utf-8-sig').splitlines()
    return all([s for s in lines if s.startswith(n + ',')] == [n + ',' + label]
               for n, label in expected.items())


def _declarations(selected, source):
    lines = []
    if REMEMBER in selected:
        lines.append(_MAS)
    if selected.intersection((SHIFT, RESTORE)):
        lines.append(_PAIR)
    raw = ''.join(s + '\n' for s in lines).encode()
    view = Symbols(native=True, engine_ordered=True, macro_names=set())
    if raw:
        view.header(_DECL, raw, strict=True, source=source)
    if len(view.shared) != len(lines) or any(not d.save or d.size != 2 or d.kind != 'int'
            or d.chara != (d.name == 'KJ98_SHIFT') for d in view.shared.values()):
        raise Invalid('paint-declaration')
    return raw, view.shared


def symbols(scope, selected):
    _, fields = _declarations(selected, 0)
    return replace(scope, shared=scope.shared | fields, reserved=scope.reserved | fields.keys())


def install(build, selected, sources):
    raw, fields = _declarations(selected, len(build.manifest))
    if not raw:
        return build
    if (_DECL in sources or any(s.path.casefold() == _DECL for s in build.manifest)
            or any(build.symbols.has_shared(k) for k in fields)):
        raise Invalid('paint-collision')
    sources[_DECL] = raw
    header = Source(_DECL, sha256(raw).hexdigest(), 'utf-8')
    scope = replace(build.symbols, shared=build.symbols.shared | fields,
                    reserved=build.symbols.reserved | fields.keys())
    return replace(build, symbols=scope, manifest=(*build.manifest, header))


def verify_layout(build, selected, original):
    # Exact old prefix, plus ONLY the reviewed declarations in a new source.
    raw, fields = _declarations(selected, len(build.manifest)-1)
    if raw and build.manifest[-1] != Source(_DECL, sha256(raw).hexdigest(), 'utf-8'):
        raise Invalid('paint-header')
    expected = original + [d.wire() for d in fields.values()]
    # The on-disk JSON contains arrays; wire() may use tuples for constant vectors.
    actual = [d.wire() for d in build.symbols.shared.values()]
    if json.dumps(actual, sort_keys=True) != json.dumps(expected, sort_keys=True):
        raise Invalid('paint-layout')


def prepare(new, scope, package, unique, index, original, leaves):
    """Return grants for exact blocks; nothing is added to ordinary book scope."""
    grants = set()
    def available(*names):
        return all(kojo_state._available(n, scope, package, unique) for n in names)
    def book(k, *names):
        reg = kc._book(index.get(k))
        return reg and all(_pinned(index.get(n)) and kc._book(index[n]) == reg for n in names)
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or scope.sum_sizes.get('CFLAG', 0) <= 1919):
        return grants
    if (book('m_kojo_k17_1', ALICE, REMEMBER) and available('KJON', 'MAS_ALICE_ASSUME', 'KJ98_VALUE', 'KJ98_OWNER')
            and _field(new, index[ALICE]['path'].rpartition('/')[0]+'/M_KOJO_K17_1_DIM变量.ERH', 'MAS_ALICE_ASSUME', _MAS)
            and _columns(new, 'CSV/CSTR.csv', {'1':'ONCE'})):
        for name, (path, digest) in _SET.items():
            found = re.findall(rb'(?ims)^@' + name.encode() + rb'\b.*?(?=^@|\Z)', _read(new,path))
            if len(found) != 1 or sha256(found[0]).hexdigest() != digest:
                break
        else:
            local = kc.helper_symbols(scope, [(_ONCE, _ONCE_CODE)])
            u, = lower(_ONCE_CODE, author=False, aliases={}, symbols=local)
            if u.method and kc.auxiliary_frame(u) and u.name == _ONCE and _ONCE not in leaves:
                leaves[_ONCE] = 'ERB/COMMON.ERB#ONCE', _ONCE_CODE, u
                grants.update((ALICE, REMEMBER))
    if (book('m_kojo_k69_1', SHIFT, CODE) and available('KJ98_SHIFT')
            and _field(new, index[SHIFT]['path'].rpartition('/')[0]+'/M_KOJO_K69_1.ERH', 'K69_CNUM', '#DIM CONST K69_CNUM = 69')
            and _columns(new, 'CSV/CFLAG.csv', {'950':'变化目标','951':'变化源'})
            and _columns(new, 'CSV/CFLAG.als', {'950':'変化先','951':'変化元'})
            and not any(_NUMERIC.fullmatch(k) for k in package.labels)
            and not any(_NUMERIC.fullmatch(r['name'].casefold()) for r in original)):
        grants.add(SHIFT)
        if book('m_kojo_k69_1', RESTORE):
            grants.add(RESTORE)
    return grants


def shift_view(raw):
    # Caller supplies a pinned block or the actual COM358 assignments. These
    # are position operands, not character numbers. Never write legacy 950/951.
    for label, column in [('変化先',0),('変化元',1)]:
        token = re.compile(rb'CFLAG:(K69_CNUM|69|TARGET|NAMENUM|\(LOCAL:1\)):' + label.encode())
        def sub(m):
            owner = b'69' if m[1] == b'K69_CNUM' else m[1]
            return (b'KJ98_SHIFT:' + owner + b':' + str(column).encode()).ljust(len(m[0]))
        raw = token.sub(sub, raw)
    return raw.replace(b'CFLAG:K69_CNUM:1006', b'CFLAG:69:1006      ').replace(
        b'TCVAR:K69_CNUM:360', b'TCVAR:69:360      ')


def project(raw, group, requests, grants, scope):
    """Re-lower just the hash-checked definitions, retaining all source spans."""
    wanted = {r['line']:r['name'].casefold() for r in requests if r['name'].casefold() in grants}
    if not wanted:
        return group
    result = list(group)
    for i,u in enumerate(group):
        k = wanted.get(u.header.line)
        if not k or k != u.name:
            continue
        start = u.header.start
        end = group[i+1].header.start if i+1 < len(group) else len(raw)
        body = raw[start:end]
        local = symbols(scope, {k})
        if k in (ALICE, REMEMBER):
            local = kc.helper_symbols(local, [(_ONCE, _ONCE_CODE)])
            body = body.replace(b'ONCE(', b'KJON(')
        else:
            body = shift_view(body)
        if len(body) != end-start:
            raise Invalid('paint-source-offset')
        view = re.sub(rb'[^\r\n]', b' ', raw[:start]) + body
        units = lower(view, author=False, aliases={}, symbols=local)
        if (len(units) == 1 and units[0].name == k and units[0].header == u.header
                and kc.auxiliary_frame(units[0])):
            result[i] = units[0]
    return tuple(result)


def numeric_try(unit, op):
    return (unit.name == SHIFT and op.kind == 'try-catch-form' and op.value ==
            Format(('別人変身版_COLOR_K69_', Slot('LOCAL', (0,)))))


def closed(row, unit):
    dynamic = [op for op in unit.ops if op.kind.startswith('try')]
    edges = [c.name for op in unit.ops for c in calls(op.value)]
    if unit.name == SHIFT:
        return (_pinned(row) and len(dynamic) == 1 and numeric_try(unit,dynamic[0]) and edges == [CODE]
                and unit.params == (Parameter(Slot('ARG',(0,)),0),))
    if unit.name == ALICE:
        return _pinned(row) and not dynamic and edges == [_ONCE, REMEMBER]
    return not dynamic and not edges


def same_winner(actual, planned):
    if planned.name != SHIFT:
        return equal_ir(actual, planned)
    # The real K70 label ends in _K70. The dynamic suffix is decimal, so
    # Emuera takes CATCH even for 70. Keep the actual TRY and verify the miss.
    sites = [op for op in actual.ops if numeric_try(actual, op)]
    if len(sites) != 1 or sites[0].routes != ():
        return False
    ops = tuple(o._replace(routes=None) if o is sites[0] else o for o in actual.ops)
    return equal_ir(replace(actual, ops=ops), planned)


def paint_entry(row, unit, grants, build):
    """K69 is an ordinary dynamic color entry with one omissible ARG.
    No former helper miss may be captured outside the public color namespace.
    """
    if not unit or unit.name != SHIFT or SHIFT not in grants or not closed(row,unit):
        return False
    for group in build.files.values():
        for caller in group:
            for op in caller.ops:
                if any(c.name == SHIFT for c in calls(op.value)):
                    return False
                if not op.kind.startswith('try') or 'form' not in op.kind:
                    continue
                form,args = op.value if isinstance(op.value, FormCall) else (op.value,())
                if (kc.may_name(kc._procedure_form(form),kc._fold(SHIFT))
                        and (args or _template(form) != ('M_KOJO','*','_COLOR_K','#'))):
                    return False
    return True
