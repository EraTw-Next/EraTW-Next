"""Incoming kojo procedures with state. Bind TRY sites against the installed authors."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import PrivateText, lower
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Invalid, _index_shadowed, calls


_COMMON = 'ERB/口上・メッセージ関連/COMMON_KOJO.ERB'
_UI = 'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB'
_INFO = 'KOJO_ACTIVE_INFO'
_COLOR = 'SET_KOJO_COLOR'
_CACHE = 'I4981_KC'
_STORAGE = 'KOJO_ACTIVE_NAME'
_LIMIT = '人物数量上限'
_DIGEST = {
    _INFO: 'f67a52a21b087176a5268af9abbcbfc501de504890d915a0a0fbf134f9f23147',
    _COLOR: 'c91935d0d8226a23fe330c38a1dd7784faf6842d90cb99b98606872498de6eae',
    'D_LINE': '5d64a8df3ce7e4640e587b0f6ea74e96fe0931b6bbf061287e2970ba8f2253a2',
}


def _available(name, scope, package, unique):
    key = name.casefold()
    return (unique.get(key, 0) == int(name in (_INFO, _COLOR)) and not package.labels[key]
            and not package.declarations[name] and not _index_shadowed(name, scope))


def _block(raw, name):
    matches = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
    if len(matches) == 1 and sha256(matches[0].group()).hexdigest() == _DIGEST[name]:
        return re.sub(rb'[^\r\n]', b' ', raw[:matches[0].start()]) + matches[0].group()


def _cache(new, scope):
    # Only the new writer and its private array see the reference extent. The
    # legacy limit is different and must never change in the caller or binder.
    path = 'ERB/DIM.ERH'
    lines = _read(new, path).decode('utf-8-sig').splitlines()
    limits = [s.split(';')[0].strip() for s in lines if re.match(r'^#DIM CONST 人物数量上限\b', s)]
    if len(limits) != 1 or not re.fullmatch(r'#DIM CONST 人物数量上限\s*=\s*[1-9]\d{0,4}', limits[0]):
        return None
    header = Symbols(native=True, engine_ordered=True, macro_names=set())
    header.header(path, limits[0].encode(), strict=True)
    cap = header.constant(_LIMIT)
    storage = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERH'
    lines = _read(new, storage).decode('utf-8-sig').splitlines()
    decls = [s.split(';')[0].strip() for s in lines if re.match(r'^#DIMS\s+KOJO_ACTIVE_NAME\b', s)]
    if (cap != 300 or decls != ['#DIMS KOJO_ACTIVE_NAME, 人物数量上限']
            or _LIMIT in scope.macro_names or scope.has_shared(_LIMIT) or _index_shadowed(_STORAGE, scope)):
        return None
    # One non-save, non-dynamic bank shared by all incoming writes. Omitting
    # ARG:1 reads it. CALLF does not create an ordinary procedure return slot.
    code = (f'@{_CACHE}(ARG, ARG:1, ARGS)\n#FUNCTIONS\n{decls[0]}\n'
            'SIF ARG:1\n    KOJO_ACTIVE_NAME:ARG \'= ARGS\nRETURNF KOJO_ACTIVE_NAME:ARG\n').encode()
    scoped = replace(scope, constants=scope.constants | header.constants,
                     constant_keys=scope.constant_keys | header.constant_keys, reserved=scope.reserved | {_LIMIT})
    scoped = kc.helper_symbols(scoped, [(_CACHE.casefold(), code)])
    return scoped, code, cap


def prepare(new, scope, package, unique):
    """After kojo_indices.prepare; add to G's dependency pool, not to event roots."""
    units = {}
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not scope.headers_known or scope.macro_names is None):
        return units

    def admit(name, path, view, symbols, *, tries=0):
        if not view:
            return False
        group = lower(view, author=False, aliases={}, symbols=symbols)
        if len(group) != 1:
            return False
        unit, = group
        if (unit.source_name != name or bool(unit.method) != (name == _CACHE)
                or not kc.auxiliary_frame(unit) or sum(op.kind == 'try-form' for op in unit.ops) != tries):
            return False
        # Do not resolve a dynamic name to any particular author's handler here.
        # Only these two complete, pinned procedures have late-bound TRY sites.
        try:
            for op in unit.ops:
                for edge in calls(op.value):
                    kc.checked_edge(op, edge, units[edge.name][2], package)
        except (Invalid, KeyError):
            return False
        units[unit.name] = path, view, unit
        return True

    if _available('D_LINE', scope, package, unique):
        admit('D_LINE', _UI, _block(_read(new, _UI), 'D_LINE'), scope)
    random = scope.shared_decl('RANDOM_CHARANUM')
    if (not all(_available(n, scope, package, unique) for n in (_CACHE, _INFO, _COLOR))
            or not random or not random.save or random.chara or random.kind != 'int'
            or random.size != 1 or random.second is not None or scope.sum_sizes.get('CFLAG', 0) <= 1000):
        return units
    for bank, key, column in [('FLAG', '口上色', 1031), ('CFLAG', '口上セレクタ', 998)]:
        entry = scope.names.get((bank, key))
        if not entry or entry.number != column or _index_shadowed(key, scope):
            return units
    raw = _read(new, _COMMON)
    info = _block(raw, _INFO)
    color = _block(raw, _COLOR)
    cache = _cache(new, scope)
    if not cache or not info or not color:
        return units
    private, code, cap = cache
    if not admit(_CACHE, 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERH', code, private):
        return units
    unit = units[_CACHE.casefold()][2]
    if (unit.returns != 'str' or len(unit.private) != 1 or not isinstance(unit.private[0], PrivateText)
            or unit.private[0].size != cap or unit.private[0].dynamic or unit.private[0].const):
        raise ValueError('Incorrect kojo cache storage')
    write = b'KOJO_ACTIVE_NAME:ARG = %RESULTS%'
    invoke = f'CALLF {_CACHE}(ARG,1,RESULTS)'.encode()
    if info.count(write) != 1 or len(invoke) > len(write):
        raise ValueError('Unexpected kojo cache writer')
    info = info.replace(write, invoke.ljust(len(write)))
    if not (admit(_INFO, _COMMON, info, private, tries=2) and admit(_COLOR, _COMMON, color, scope, tries=1)):
        units.pop(_CACHE.casefold(), None)
        units.pop(_INFO.casefold(), None)
    return units


def protected(build, previous, helpers, incoming, leaves):
    """Share B's existing legacy pass. No older direct call or TRY miss may be captured."""
    added = {k: u for k, (_, _, u) in leaves.items() if not u.method and u.source_name in _DIGEST}
    # An auxiliary with no previous owner is inaccessible from every legacy book.
    check = {k: dict(kind='auxiliary', status='added', old_path=None, old_line=None) for k in added}
    blocked = kc.foreign_helpers(build, previous, helpers | check, incoming=incoming | added)
    if 'kojo_active_info' in blocked:
        leaves.pop('set_kojo_color', None)
    for key in blocked & added.keys():
        leaves.pop(key, None)
    return blocked & helpers.keys()
