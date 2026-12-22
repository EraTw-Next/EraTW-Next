"""Incoming K73: one computed bit position, without extending the VM dialect."""
from dataclasses import replace
import re

from . import kojo_calls as kc
from .kojo_delta import digest
from .terms import Expr, Invalid, Literal, Method, calls, is_text, stable_index


KEY = 'k73_crand'
_BODY = '7b40a43b228c076fe7c935c407877309c0364e918510babf5c59a4dae5201e5b'


def project(raw, group, requests, eligible, declarations, scope, project_in):
    row = declarations.get(KEY)
    if (KEY not in eligible or not row or not any(r is row for r in requests)
            or row['status'] != 'added' or row['raw_hash'] != _BODY or row['conflict']
            or row['actor'] != 73 or row['author'] != 'TW赤蛮奇'
            or not scope.engine_ordered or scope.kojo_base or scope.compati_rand is not False
            or scope.sum_sizes.get('LOCAL', 0) < 64 or KEY not in scope.methods):
        return group
    u = next((v for v in group if v.name == KEY and v.header.line == row['line']), None)
    if (not u or not u.issues or u.issues[0].code != 'bit-position'
            or u.source_name != row['name'] or not u.method or u.returns != 'int'):
        return group
    # Recompile only this complete method, keeping the original byte coordinates.
    lines = raw.split(b'\n')[:row['end']]
    body = lines[row['line']-1:]
    if digest([s.removesuffix(b'\r').decode('utf-8') for s in body]) != _BODY:
        return group
    at = u.issues[0].at
    original = raw[at.start:at.stop]
    store = b'RANGE_CNUM_COUNT = TOINT(CNUM:LOCAL)'
    if original.strip() != 'CLEARBIT 总控制, TOINT(CNUM:LOCAL)'.encode() or len(store) > len(original):
        return group
    block = b'\n'.join(lines)
    view = (re.sub(rb'[^\r\n]', b' ', block[:u.header.start]) + block[u.header.start:at.start]
            + store.ljust(len(original)) + block[at.stop:])
    parsed = project_in(view, folder=row['path'].rpartition('/')[0], aliases={}, symbols=scope)
    if len(parsed) != 1:
        return group
    v, = parsed
    if (v.header != u.header or v.name != KEY or v.method != u.method or v.params != u.params
            or v.private != u.private or v.returns != 'int' or not kc.auxiliary_frame(v)
            or any(any(calls(o.value)) for o in v.ops)):
        return group
    # In this body the range cursor is private, cleared on entry, and assigned
    # before every range read. The other arm already contains the exact bit op.
    stores = [i for i, o in enumerate(v.ops) if o.at == at and o.kind == 'store']
    clears = [o for o in v.ops if o.kind == 'clearbit']
    if len(stores) != 1 or len(clears) != 1:
        return group
    i, = stores
    clear, = clears
    dest = v.ops[i].value.dest
    if (dest.bank != 'RANGE_CNUM_COUNT' or clear.value.bits != (dest,)
            or clear.value.dest.bank != '总控制' or clear.at.line <= at.line):
        return group
    fixed = replace(v, ops=v.ops[:i+1] + (clear._replace(at=at),) + v.ops[i+1:])
    return tuple(fixed if item is u else item for item in group)


def _bounded(args):
    # Reject empty draws, including domains whose non-emptiness depends on
    # runtime state. A complementary pair of stable tests is sufficient too.
    if not 3 <= len(args) <= 17 or not len(args) % 2:
        return False
    n = args[0]
    if type(n) is not int or not 1 <= n <= 63 or len(args) // 2 > n:
        return False
    covered = 0
    for text, test in zip(args[1::2], args[2::2]):
        if type(text) is not Literal or test is None or is_text(test):
            return False
        match = re.fullmatch(r'([0-9]{1,2})(?:TO([0-9]{1,2}))?', text.text)
        if not match:
            return False
        lo, hi = int(match[1]), int(match[2] or match[1])
        if not 0 <= lo <= hi < n:
            return False
        if type(test) is not int or not test:
            covered |= (1 << (hi + 1)) - (1 << lo)
    if covered & ((1 << n) - 1) != (1 << n) - 1:
        return True
    if len(args) != 5:
        return False
    a, b = args[2], args[4]
    return (stable_index(a) and stable_index(b)
            and (a == Expr('!', (b,)) or b == Expr('!', (a,)))
            and int(args[1].text.split('TO')[-1]) < lo)


def check_calls(unit):
    for op in (*unit.ops, *unit.prefix_calls):
        for edge in calls(op.value):
            if edge.name == KEY and (type(edge) is not Method or not _bounded(edge.args)):
                raise Invalid('unproved-local-bit-domain')
