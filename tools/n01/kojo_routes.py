"""Proofs for already identity-checked kojo registrations, not a selector VM.

The dispatcher clears RESULTS:0 before calling. Always link the complete Unit;
these facts only restrict which author/event chains may be considered. Unknown
is None, never the empty (default author) prefix. No role/author inference.
"""
from __future__ import annotations

from dataclasses import replace
import re

from .compiler import PRIVATE_RESERVED, SYSTEM_VARIABLES, Unit
from .symbols import HOST_FUNCTIONS, PackageNames, Symbols, canonical_key
from .terms import Expr, Literal, Parameter, Slot, TextStore


def selector_symbols(base: Symbols, package: PackageNames, path: str, declaration: bytes) -> Symbols:
    """Scope one verified, unique book-local integer CONST to selector lowering.

    Caller supplies only the active declaration from the matched book, with
    blank lines for offsets. Do not install a header or shared storage in v17.
    """
    if not re.fullmatch(r'\s*#DIM[ \t]+CONST[ \t]+[A-Z_][A-Z_0-9]*[ \t]*=[ \t]*[0-9]+\s*',
                        declaration.decode('utf-8-sig')):
        raise ValueError('Expected one literal selector column')
    local = Symbols(native=True, engine_ordered=True, macro_names=set())
    local.header(path, declaration, strict=True)
    name, = local.constants
    key = canonical_key(name)
    if (not base.native or not base.engine_ordered or package.opaque or not base.headers_known
            or base.macro_names is None or key in base.macro_names or key in base.reserved
            or key in SYSTEM_VARIABLES or key in PRIVATE_RESERVED or key in HOST_FUNCTIONS
            or package.declarations[key] or package.labels[name.casefold()] or key in base.constant_keys
            or base.has_shared(name) or ('CFLAG', name) in base.names):
        raise ValueError('Uncertain selector column binding')
    return replace(base, kojo_base=False, constants=base.constants | local.constants,
                   constant_keys=base.constant_keys | local.constant_keys, reserved=base.reserved | {key})


def _literal(op):
    if isinstance(op.value, TextStore):
        if op.kind == 'text-store' and type(op.value.value) is str:
            return op.value.value
        if op.kind == 'string-store' and isinstance(op.value.value, Literal):
            return op.value.value.text
    return None


def _initializes_empty(ops):
    # Only a fixed-cell, write-if-empty prologue. Its effect belongs to v17:
    # keeping that registration must keep the guard and the actual write.
    if len(ops) < 3 or ops[0].kind != 'if' or ops[2].kind != 'end' or _literal(ops[1]) is None:
        return False
    dest = ops[1].value.dest
    return (dest.bank == 'CSTR' and len(dest.indices) == 2 and all(type(i) is int for i in dest.indices)
            and ops[0].value == Expr('==', (dest, Literal(''))))


def _guard(op):
    if op.kind == 'if-flag':
        return type(op.value) is int
    value = op.value
    if isinstance(value, Expr):
        if value.op != '==' or len(value.args) != 2 or type(value.args[1]) is not int:
            return False
        value = value.args[0]
    return (isinstance(value, Slot) and value.bank == 'CFLAG' and len(value.indices) == 2
            and all(type(i) is int for i in value.indices))


def selector_routes(unit: Unit | None) -> frozenset[tuple[int, str]] | None:
    """Over-approximate (RETURN, casefolded RESULTS:0) exits on structured IR.

    Both arms are possible. Joins merge only paths that didn't return; a later
    unconditional store kills prior alternatives, including ones inside SIF.
    """
    if (not unit or unit.issues or unit.method or unit.returns or unit.private
            or unit.params not in ((), (Parameter(Slot('ARG', (0,)), 0),))):
        return None
    live = {''}
    stack = []
    exits = set()
    initializer = _initializes_empty(unit.ops)
    for i, op in enumerate(unit.ops):
        if op.kind in ('if', 'if-flag'):
            if not (initializer and i == 0 or _guard(op)):
                return None
            stack.append((live, None))
        elif op.kind == 'else':
            if not stack or stack[-1][1] is not None:
                return None
            entry, _ = stack.pop()
            stack.append((entry, live))
            live = entry
        elif op.kind == 'end':
            if not stack:
                return None
            entry, taken = stack.pop()
            live = live | (entry if taken is None else taken)
        elif op.kind == 'return' and type(op.value) is int and op.value in (0, 1):
            exits.update((op.value, p) for p in live)
            live = set()
        elif initializer and i == 1:
            # The guarded CSTR write cannot alias RESULTS; no IR is removed.
            continue
        elif (text := _literal(op)) is not None:
            dest = op.value.dest
            if dest.bank != 'RESULTS' or dest.indices not in ((0,), (1,), (2,)):
                return None
            if live and dest.indices == (0,):
                live = {text.casefold()}
        else:
            return None
    if stack or live or not any(code == 1 for code, _ in exits):
        return None
    return frozenset(exits)


def selector_prefix(unit: Unit | None) -> str | None:
    """Single successful namespace only; decline is not an event route."""
    prefixes = {p for code, p in selector_routes(unit) or () if code == 1}
    return next(iter(prefixes)) if len(prefixes) == 1 else None


def _routing_ops(ops):
    # Called only after selector_routes proved literal-only writes and guards
    # independent of registration metadata. Compare without source positions.
    rows = [(o.kind, o.value) for o in ops if not (isinstance(o.value, TextStore)
            and o.value.dest.bank == 'RESULTS' and o.value.dest.indices in ((1,), (2,)))]
    if rows[-2:] == [('return', 1), ('return', 1)]:
        rows.pop()  # duplicate terminal after unconditional success
    return rows


def retained_prefix(prior: Unit, incoming: Unit) -> str | None:
    """Proof for KEEPING the full prior unit, not permission to replace it.

    Requires the caller's verified same-role, same-author pairing. Different
    visibility guards are not equivalent even if both exit sets coincide.
    """
    value = selector_prefix(prior)
    if (value is None or value != selector_prefix(incoming) or prior.name != incoming.name
            or prior.source_name != incoming.source_name or prior.params != incoming.params):
        return None
    old = prior.ops
    if _initializes_empty(old) and not _initializes_empty(incoming.ops):
        old = old[3:]  # comparison only; never project this slice into the pack
    return value if _routing_ops(old) == _routing_ops(incoming.ops) else None
