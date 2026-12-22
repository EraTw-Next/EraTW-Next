"""4.981 command text. Never redirect or replace v17's stateful TRAIN_MESSAGE.

Only accept the closed set of ordinary CHARA_TEXT call sites. PRINT_STR* needs
buffered HTML (not N01's single-argument HTML_PRINT); those callers must stay
blocked, never fall back to the ordinary text case.
"""
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_state
from .compiler import lower
from .kojo_indices import _read
from .terms import Call, Invalid, Literal, calls


_FILE = 'ERB/魔改内容/PRINT系/Print_&_Input.ERB'
_DIGEST = {
    'PRINT_SPECIAL': '6a73b6c6a6915aca2f9e823996082b32e9db2a0c3d772e782fddfb81c9d9e3c7',
    'CHARA_TEXT': '6902d037f179405b66665e13aca379a6412b264ccc8d327c5000b7621cbd98ad',
}


def _plain(new, scope, package, unique, leaves):
    if ('set_kojo_color' not in leaves or any(not kojo_state._available(name, scope, package, unique)
                                              for name in _DIGEST)):
        return {}
    raw = _read(new, _FILE)
    result = {}
    for name, digest in _DIGEST.items():
        hits = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
        if len(hits) != 1 or sha256(hits[0].group()).hexdigest() != digest:
            return {}
        block = hits[0].group()
        if name == 'PRINT_SPECIAL':
            # The caller proof below excludes all three token modes. Keep the
            # actual lowercase selection, W wait, L newline and inline branch.
            start = block.index(b'CASE "str"')
            end = block.index(b'CASEELSE', start)
            block = block[:start] + re.sub(rb'[^\r\n]', b' ', block[start:end]) + block[end:]
        view = re.sub(rb'[^\r\n]', b' ', raw[:hits[0].start()]) + block
        group = lower(view, author=False, aliases={}, symbols=scope)
        if len(group) != 1:
            return {}
        unit, = group
        if unit.source_name != name or unit.method or not kc.auxiliary_frame(unit):
            return {}
        try:
            for op in unit.ops:
                for edge in calls(op.value):
                    target = leaves[edge.name] if edge.name == 'set_kojo_color' else result[edge.name]
                    kc.checked_edge(op, edge, target[2], package)
        except (Invalid, KeyError):
            return {}
        result[unit.name] = _FILE, view, unit
    return result


def _closed(unit):
    # Only procedure CALLs can bind these labels. Incoming computed routes are
    # independently forbidden by _dependencies. Refuse the whole unit on any
    # unproven edge, including direct calls bypassing the CHARA_TEXT wrapper.
    for op in unit.ops:
        call = op.value
        if not isinstance(call, Call) or call.name not in ('chara_text', 'print_special'):
            continue
        if call.name != 'chara_text' or op.kind != 'call' or not 2 <= len(call.args) <= 4:
            return False
        if len(call.args) > 2:
            mode = call.args[2]
            if type(mode) is not Literal or mode.text not in ('', 'L', 'l', 'W', 'w'):
                return False
    return True


def protected(build, previous, helpers, incoming, leaves, *, new, scope, package, unique):
    """Replace I's guard at its existing call site. Remove all returned callers.

    No public partial definition is offered independently of its caller proof.
    Share the existing installed-script pass; inspect only incoming IR for modes.
    """
    text = _plain(new, scope, package, unique, leaves)
    checks = {key: dict(kind='auxiliary', status='added', old_path=None, old_line=None) for key in text}
    extra = {key: row[2] for key, row in text.items()}
    blocked = kojo_state.protected(build, previous, helpers | checks, incoming | extra, leaves)
    rejected = {key: 'foreign-caller' for key in blocked & helpers.keys()}
    if text and not blocked.intersection(text) and 'set_kojo_color' in leaves:
        rejected.update((key, 'unproven-chara-text-mode') for key, unit in incoming.items() if not _closed(unit))
        leaves.update(text)
    return rejected
