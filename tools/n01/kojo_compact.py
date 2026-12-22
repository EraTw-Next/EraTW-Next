"""Optional, post-link literal line folding for the private kojo overlay only."""
from collections import Counter
from dataclasses import replace
import re

from .terms import Literal


# No op-index edges, single-instruction skips, retry points, handlers or restarts.
# Assemble reconstructs structured blocks from delimiters. DATA groups stay atomic.
_KINDS = frozenset({
    'text', 'newline', 'wait', 'format', 'default-text', 'default-line', 'default-pause-line',
    'if', 'if-flag', 'elseif', 'else', 'end', 'select', 'case', 'default', 'end-select',
    'return', 'store', 'text-store', 'call', 'foreground', 'reset-foreground',
    'print-string-line', 'separator-line', 'input-int', 'do', 'loop', 'break', 'continue',
    'print-data', 'print-data-line', 'data-groups', 'data-groups-wait',
})


def _lines(unit):
    if (unit.method or unit.private or unit.issues or len(unit.ops) > 1_000_000
            or any(op.kind not in _KINDS for op in unit.ops)):
        return unit
    ops = []
    for op in unit.ops:
        if (op.kind == 'newline' and op.value is None and op.exact_target is None and not op.routes
                and ops and ops[-1].kind == 'text' and ops[-1].at == op.at):
            prev = ops[-1]
            text = prev.value
            if (prev.exact_target is None and not prev.routes and type(text) is str
                    and len(text) <= 256 and '"' not in text and '\\' not in text
                    and all(c == '\u3000' or c.isprintable() for c in text)):
                # Native newline is already PRINTL "". Keep the complete span and
                # any following WAIT; never strip or normalize actual whitespace.
                if text == '':
                    ops[-1] = op
                else:
                    fields = dict(kind='print-string-line', value=Literal(text))
                    ops[-1] = prev._replace(**fields) if isinstance(prev, tuple) else replace(prev, **fields)
                continue
        ops.append(op)
    return replace(unit, ops=tuple(ops)) if len(ops) != len(unit.ops) else unit


def compact(build, provenance):
    """Pass the result only to _pack, after validating the original bound chains."""
    counts = Counter(u.name for group in build.files.values() for u in group)
    files = dict(build.files)
    for path in provenance:
        if not re.fullmatch(r'zz-kojo-delta/[0-9]{5}\.erb', path):
            raise ValueError('Expected a kojo overlay source')
        # A second declaration can own parallel origin spans or a placeholder.
        files[path] = tuple(_lines(u) if counts[u.name] == 1 else u for u in files[path])
    return replace(build, files=files)
