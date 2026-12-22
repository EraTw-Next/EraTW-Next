"""Incoming kojo only: reviewed expression leaves and a literal-interval IFRAND lowering."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import lower
from .kojo_indices import _read
from .kojo_state import _available
from .terms import Literal, Method, calls, is_text


_PUBLIC = {
    'ERB/COMMON.ERB': {
        'IS_FALLEN': 'e05990de9f7ed4d6c5460681670626438ed91c1ce09191352767d2a38e365537',
        'IS_HERE': '5e84a77b5e43b423a8092352231d47c47d87ab1c2a00cb3c0fd81ab553563c2e',
        'COND_STR': '450154e48c7d9a3f4ac1d0d38e9e7bf83f16305fba5d5d09d9e2d64cbddbb3ba',
    },
    'ERB/ステータス表示関連/PRINT_TALENTNAME.ERB': {
        'IS_NONHUMAN': '8cd053499a5b8c6b5022aca9ff08e41e0abfa7c0a2e12636de6844225854c8c7',
    },
    'ERB/fromEN/lib/IFRAND.ERB': {
        'IFRAND': '0f0cdf3b019e6f0c9f3f0266c11b373924f4d5da9f1b7266daa435e9c94b1035',
    },
}
_COLUMNS = {
    'IS_FALLEN': {'思慕': 8, '恋慕': 3, 'セフレ': 185, '愛欲': 184},
    'IS_NONHUMAN': {'人間': 190, '半白澤': 166, '人形': 196, '追加種族': 197, '氷精': 164,
                    '妖精': 192, '神霊': 193, '幽霊': 194, '狐': 90, '妖狐': 91, '妖怪': 191,
                    '付喪神': 195, '動物耳': 143},
    'IS_HERE': {'現在位置': 300},
}
_PICK = 'KJ98_INTERVAL_PICK'


def _picker():
    # For each source pair pass (condition, width, low). All conditions have
    # already been evaluated exactly once, in source order. The reviewed
    # SPLIT/TOINT path only builds a vector and restores RESULT. Walk its
    # ordered intervals instead: overlaps count twice, and draw exactly once.
    params = ', '.join(f'ARG:{i}' for i in range(60))
    return f'''@{_PICK}({params})
#LOCALSIZE 3
#LOCALSSIZE 1
#FUNCTION
LOCAL:2 = 0
FOR LOCAL, 0, 60, 3
    SIF ARG:LOCAL
        LOCAL:2 += ARG:(LOCAL + 1)
NEXT
LOCAL:1 = RAND:(LOCAL:2)
LOCAL = 0
WHILE !ARG:LOCAL || LOCAL:1 >= ARG:(LOCAL + 1)
    SIF ARG:LOCAL
        LOCAL:1 -= ARG:(LOCAL + 1)
    LOCAL += 3
WEND
RETURNF ARG:(LOCAL + 2) + LOCAL:1
'''.encode()


def prepare(new, scope, package, unique):
    """Before folder views. Never publish the interval helper to source callers."""
    leaves = {}
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return scope, leaves
    for path, methods in _PUBLIC.items():
        raw = _read(new, path)
        for name, digest in methods.items():
            bank = 'CFLAG' if name == 'IS_HERE' else 'TALENT'
            if (not _available(name, scope, package, unique)
                    or any(not (d := scope.names.get((bank, label))) or d.number != number
                           for label, number in _COLUMNS.get(name, {}).items())):
                continue
            hits = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
            if len(hits) != 1 or sha256(hits[0][0]).hexdigest() != digest:
                continue
            block = hits[0][0]
            local = kc.helper_symbols(scope, [(name.casefold(), block)])
            if name.casefold() not in local.methods:
                continue
            label = name
            if name == 'COND_STR':
                # The reference's false fallthrough is an empty string. Make
                # it explicit here, not a blanket waiver of adapted_return.
                block = block[:block.index(b'IF CONDITION')] + b'SIF CONDITION\r\nRETURNF ARGS\r\nRETURNF ""\r\n'
            elif name == 'IFRAND':
                if (not _available(_PICK, scope, package, unique) or scope.compati_rand is not False
                        or scope.sum_sizes.get('ARG', 0) < 60):
                    continue
                label, block = _PICK, _picker()
            view = re.sub(rb'[^\r\n]', b' ', raw[:hits[0].start()]) + block
            # Compile the private label with its own declaration; the caller
            # view still sees IFRAND alone, never this lower-level ABI.
            owner = local if label == name else kc.helper_symbols(scope, [(label.casefold(), block)])
            group = lower(view, author=False, aliases={}, symbols=owner)
            if len(group) != 1:
                continue
            unit, = group
            if (unit.source_name != label or not unit.method or not kc.auxiliary_frame(unit)
                    or any(any(calls(op.value)) for op in unit.ops)):
                continue
            leaves[unit.name] = path, view, unit
            scope = local
    return scope, leaves


def _intervals(op):
    # Only a direct SELECTCASE. Anything else still refers to the missing
    # original IFRAND and fails normal closure, never the specialized helper.
    call = op.value
    if op.kind != 'select' or type(call) is not Method or call.name != 'ifrand':
        return op
    args = call.args
    if not 2 <= len(args) <= 40 or len(args) % 2:
        return op
    packed = []
    total = 0
    nonempty = False
    for text, test in zip(args[::2], args[1::2]):
        if type(text) is not Literal or test is None or is_text(test):
            return op
        match = re.fullmatch(r'([0-9]{1,9})(?:TO([0-9]{1,9}))?', text.text)
        if not match:
            return op
        a, b = int(match[1]), int(match[2] or match[1])
        width = abs(b - a) + 1
        packed.extend((test, width, min(a, b)))
        total += width
        nonempty |= type(test) is int and test == 1
    if total > 10000 or not nonempty:
        return op
    return op._replace(value=Method(_PICK.casefold(), tuple(packed)))


def project(group, leaves):
    if _PICK.casefold() not in leaves:
        return group
    return tuple(replace(u, ops=tuple(map(_intervals, u.ops)))
                 if any(o.kind == 'select' and type(o.value) is Method and o.value.name == 'ifrand'
                        for o in u.ops) else u for u in group)
