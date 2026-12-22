"""Incoming-only, closed forms of reviewed 4.981 public text functions."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import Issue, lower
from .kojo_indices import _read
from .kojo_state import _available
from .terms import Invalid, Literal, RandomRange, TextMethod, calls


_SYN = 'ERB/魔改内容/TRANSLATION/SYNONYMS_CN.ERB'
_PUBLIC = {
    'ERB/COMMON.ERB': {
        'HAS_PENIS': '4cbb57a13c4a458e35200e35899208d0456894f5a58a4c0deff7123dd5470b98',
        'MATCH_SPLIT': 'e22595d0c431582564580a155c21ecdf11bbefcb28f64b87ca8201da4abaaf19',
    },
    'ERB/fromEN/MISC.ERB': {
        'SPLIT_CHECK': '29d9a7909b0bdf2c462231950392341ddc66eb72f9099680047ad91ea970fe5b',
        'SLUR': '1f22dc3d1d037369656b500bd40685fbc64a36e0e53730aed942bf94ad2f1fc4',
    },
    'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB': {
        'CAP_PROCESS': '1680873798ade5ca58615eda092d925a727aace4c1f05bb851d407cee6dbe4de',
        'UNCAPITALIZE': '40ddb891722c5dad0155d9b0f1e412e8592fafbe51734be24ef9bafca14e517f',
    },
    _SYN: {
        'FSYN_CN': '36861b8ae21ee301affc3b3ed1beef8f1099f8f624fc2ff3259cd28697f37f7b',
        'MOAN_CN': 'be043f4f97e26944b5cc8bfdb892fb01b1522b010d785f1351b30bb13e7754b5',
        'GROAN_CN': '7a3bab93cc7caf9641e6f11e113974e49cdc021bf26df03d2cdd38ed3aa5787b',
    },
}

# CAP_PROCESS for modes 0..3 only. The guarded callers never request the
# separate random-case or title-case algorithms.
_CAP = '''SIF ARG == 1
    RETURNF TOLOWER(strOut)
SIF ARG == 2
    RETURNF TOUPPER(strOut)
SIF ARG == 3
    RETURNF CAPITALIZE(strOut)
RETURNF strOut'''


def _specialize(name, block):
    # Physical ranges of a pinned definition, not caller line numbers. Keep
    # real pool data, ordered choices, nested calls and all random expressions.
    lines = block.decode('utf-8').splitlines()
    if name == 'FSYN_CN':
        # One literal argument only: nCharaNum=-1, ARG=0, CJK pools.
        # Omit recursive, kiss and size-description cases. The two actor
        # tests take their explicit default arms (226 and 254..256).
        body = (lines[:50] + lines[52:208] + lines[212:215] + [lines[226]] + lines[228:243]
                + lines[254:257] + lines[301:343] + lines[352:355] + [lines[371]])
        keys = {key for line in body if line.strip().startswith('CASE ')
                for key in re.findall(r'"(\w+)"', line.partition(';')[0])}
        keys.difference_update(('ing', 's', 'ed', 'NULL'))
    elif name == 'MOAN_CN':
        # No name/heart/charname flags. MATCH_SPLIT therefore returns empty;
        # the subsequent one-element SPLIT_G still consumes its original draw.
        # Lower --ARG:1 at the same point, after the entire pool was sampled.
        body = (lines[:10] + [lines[15], lines[18], lines[27], lines[28],
                '''strFlag '= SPLIT_G("", "_")'''] + lines[37:94] + [lines[103]]
                + lines[108:117] + lines[133:136] + ['''IF nCapStatus
    strOut += strPool
ELSE
    strOut += TOLOWER(strPool)
ENDIF
ARG:1 -= 1
SIF ARG:1 > 0
    strOut += strSep
LOOP ARG:1 > 0
SIF nCapStatus && ARG == 1
    RETURNF UNCAPITALIZE(strOut)''', _CAP])
        keys = {'', 'l', 'light', 'm', 'mild', 'h', 'heavy', 'r', 'rand'}
    else:
        # GROAN_CN has a defined empty-mode pool, distinct from an invalid
        # nonempty mode (which emits diagnostics and is never admitted).
        body = lines[:21] + lines[30:32] + ['''strOut += TOLOWER(strPool)
ARG:1 -= 1
SIF ARG:1 > 0
    strOut += ", "
LOOP ARG:1 > 0''', _CAP]
        keys = {'', 'ngh', 'guh', 'ack'}
    return ('\n'.join(body) + '\n').encode(), keys


def _supported(edge, keys):
    if type(edge) is not TextMethod:
        return False
    args = edge.args
    if edge.name == 'fsyn_cn':
        if len(args) != 1 or type(args[0]) is not Literal:
            return False
        parts = args[0].text.split('/')
        # These inflected pools contain only CJK words. The release returns
        # immediately after SPLIT_G; its English conjugator is unreachable.
        # Keep the actual suffix in the input to SPLIT_CHECK, including :s.
        suffixes = {'插入:f', '射精:v', '淫荡:ly', '高潮:s'}
        return len(parts) <= 1000 and all(
            part in keys or (part in suffixes and part.partition(':')[0] in keys)
            for part in parts)
    if len(args) > (4 if edge.name == 'moan_cn' else 3):
        return False
    mode, cap, count, flags = args + (None,) * (4 - len(args))
    if mode is not None:
        if type(mode) is not Literal:
            return False
        parts = mode.text.split(':')
        if len(parts) > 1000 or not all(part in keys for part in parts):
            return False
    if cap is not None and (type(cap) is not int or not 0 <= cap <= 3):
        return False
    if flags is not None and (type(flags) is not Literal or flags.text not in ('', 'dot', '!', 'dot!')):
        return False
    return (count is None or type(count) is int and 0 <= count <= 32 or
            type(count) is RandomRange and type(count.low) is int and type(count.high) is int
            and 0 <= count.low < count.high <= 33)


def guard(group, rules):
    """Every actual edge, including those nested inside formats and choices."""
    def checked(unit):
        if not unit.issues:
            for op in (*unit.ops, *unit.prefix_calls):
                for edge in calls(op.value):
                    if edge.name in rules and not _supported(edge, rules[edge.name]):
                        return replace(unit, issues=(Issue('unproven-text-form', op.at),))
        return unit
    return tuple(map(checked, group)) if rules else group


def prepare(new, scope, folders, package, unique, leaves):
    """After output and common. Add dependencies only; never touch the old binder."""
    rules, added, verified = {}, {}, set()
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not scope.headers_known or scope.macro_names is None or scope.compati_rand is not False):
        return scope, folders, added, rules
    for path, definitions in _PUBLIC.items():
        raw = _read(new, path)
        for name, digest in definitions.items():
            key = name.casefold()
            if not _available(name, scope, package, unique):
                continue
            hits = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
            if len(hits) != 1 or sha256(hits[0][0]).hexdigest() != digest:
                continue
            block = hits[0][0]
            verified.add(name)
            if name in ('CAP_PROCESS', 'MATCH_SPLIT'):
                continue  # proof only, not unrestricted callable methods
            if name == 'HAS_PENIS':
                gender = scope.names.get(('TALENT', '性別'))
                if not gender or gender.number != 2:
                    continue
            if path == _SYN:
                if name == 'MOAN_CN' and not {'MATCH_SPLIT', 'SPLIT_CHECK'} <= verified:
                    continue
                if name != 'FSYN_CN' and 'CAP_PROCESS' not in verified:
                    continue
                block, keys = _specialize(name, block)
                if len(block) > len(hits[0][0]):
                    continue
            local = kc.helper_symbols(scope, [(key, block)])
            view = re.sub(rb'[^\r\n]', b' ', raw[:hits[0].start()]) + block
            group = lower(view, author=False, aliases={}, symbols=local)
            if len(group) != 1:
                continue
            unit, = group
            if unit.source_name != name or not unit.method or not kc.auxiliary_frame(unit):
                continue
            try:
                for op in unit.ops:
                    for edge in calls(op.value):
                        target = added.get(edge.name) or leaves[edge.name]
                        kc.checked_edge(op, edge, target[2], package)
            except (Invalid, KeyError):
                continue
            if path == _SYN:
                rules[key] = keys
            added[key] = path, view, unit
            scope = local
    # The existing folder views carry a book-local constant in addition to
    # the common methods. Preserve it, changing only the parse grants.
    folders = {p: replace(v, methods=v.methods | added.keys(),
                          text_methods=v.text_methods | (scope.text_methods & added.keys()))
               for p, v in folders.items()}
    return scope, folders, added, rules
