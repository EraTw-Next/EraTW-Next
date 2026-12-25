"""Closed-world, per-call-site REF proofs. The native lend/bind ABI owns each alias."""
from collections import Counter, defaultdict, deque
from dataclasses import dataclass, replace
from math import prod

from .batch import _candidates, _template, _try_steps
from .binary_pack import _frame_unit, dispatch_name
from .compiler import (EVENTS, SYSTEM, SYSTEM_NUMBER, BareTextPair, Private, PrivateMatrix,
                       PrivateRef, PrivateText)
from .symbols import canonical_key as key
from .terms import (BareFirst, BorrowedIntVector, BorrowedTextVector, Call, FormCall, SharedTextSlot,
                    Slot, is_text)

_PUBLIC = ('public', 0xffffffff)
_DIRECT = {'call', 'trycall', 'jump', 'tryjump', 'try-catch-call', 'try-catch-jump', 'form-jump'}
@dataclass(frozen=True)
class _Loan:
    bank: str
    text: bool
    dimensions: tuple   # () is a reborrow, not a zero-length array

class _Proof:
    def __init__(self, units):
        self.units = units
        self.shapes, self.edges, self.targets, self.arms, self.envelopes = {}, {}, {}, defaultdict(dict), {}
        self.variants = {}  # Complete per-site owner shapes, including polymorphic callees.
    def get(self, block): return self.shapes.get(block)
    def frame_for(self, site, *, defaults, symbols=None):
        _, u, cause = self.units[site[2]-1]
        if cause or u.issues: raise ValueError('SPEC_CONFLICT: rejected REF implementation')
        return _frame_unit(self.bind(site[2], u), defaults=defaults, symbols=symbols, ref_shapes=self.variants[site])
    def closed(self, block, unit, names, ordered):
        from .binary_pack import _closed_unit
        ops = []
        for op in unit.ops:
            if (envelope := self.envelopes.get((block, op.at))) is not None:
                op = op._replace(routes=envelope)
            if (arms := self.arms.get((block, op.at))) and op.routes:
                # Preserve the linker's closed key set, order, CATCH and conversion failures.
                routes = tuple((n, tuple('pass' if s == 'borrow' and i in arms.get(n, ()) else s
                                         for i, s in enumerate(row or ('borrow',)*len(op.value.args)))
                                if row is not None else None) for n, row in op.routes)
                args = tuple(SharedTextSlot(a.bank, (0,)) if type(a) is BorrowedTextVector else
                             Slot(a.bank, (0,)) if type(a) is BorrowedIntVector else a for a in op.value.args)
                op = op._replace(routes=routes, value=op.value._replace(args=args))
            ops.append(op)
        return self.bind(block, _closed_unit(replace(unit, ops=tuple(ops)), names, ordered))
    def allows(self, caller, op, callee):
        return (caller, op.at, callee) in self.edges and op.routes is None and op.kind in _DIRECT
    def bind(self, block, unit):
        result = []
        for op in unit.ops:
            child = self.targets.get((block, op.at, op.value.name.casefold())) if type(op.value) is Call else None
            if child is None:
                result.append(op)
                continue
            if not self.allows(block, op, child): raise ValueError(f'SPEC_CONFLICT: unproved frame actual at {op.at.line}')
            call = op.value
            name, raw, arguments = self.edges[block, op.at, child]
            if self.arms.get((block, op.at)):
                raw = tuple(SharedTextSlot(a.bank, (0,)) if type(a) is BorrowedTextVector else
                            Slot(a.bank, (0,)) if type(a) is BorrowedIntVector else a for a in raw)
            elif type(call.args) is not type(raw) or getattr(call.args, 'bare', ()) != getattr(raw, 'bare', ()):
                raise ValueError('SPEC_CONFLICT: changed frame source')
            if call.name.casefold() != name.casefold() or call.args != raw:
                raise ValueError('SPEC_CONFLICT: changed frame call')
            result.append(op._replace(value=Call(call.name, tuple(a if isinstance(a, (BorrowedIntVector, BorrowedTextVector))
                                                       else v for a, v in zip(arguments, call.args)))))
        return replace(unit, ops=tuple(result))

def _formals(u):
    refs = {key(d.name): d for d in u.private if type(d) is PrivateRef}
    found = {}
    for i, p in enumerate(u.params):
        ref = refs.get(key(p.dest.bank))
        if ref:
            # EDGE_VERIFY: v1 rejects text matrices/third axes; never encode them as a narrower loan.
            if (p.default is not None or p.dest.indices != (0,) or is_text(p.dest) != ref.text
                    or (ref.rank, ref.text) not in ((1, True), (1, False), (2, False)) or ref in found.values()):
                return None
            found[i] = ref
    return found if len(found) == len(refs) else None

def _owner(unit, declarations, actual, args, pos, ref, defaults):
    typ = BorrowedTextVector if ref.text else BorrowedIntVector
    if type(actual) is not typ:
        bare = {0, 1} if isinstance(args, BareTextPair) else {0} if isinstance(args, BareFirst) else getattr(args, 'bare', ())
        if (pos not in bare or type(actual) is not (SharedTextSlot if ref.text else Slot)
                or actual.indices != (0,) * ref.rank):
            return None
    bank = key(actual.bank)
    d = declarations.get(bank)
    if type(d) is PrivateRef:
        return _Loan(bank, d.text, ()) if (d.text, d.rank) == (ref.text, ref.rank) else None
    if type(d) in (Private, PrivateText, PrivateMatrix):
        axes = (d.size, d.second) if type(d) is PrivateMatrix else (d.size,)
        text = type(d) is PrivateText
        if getattr(d, 'const', False):
            return None
    elif d is None and bank in ('LOCAL', 'LOCALS'):
        text = bank == 'LOCALS'
        size = unit.locals_size if text else unit.local_size
        axes = (defaults.get(bank) if size is None else size,)
    else:
        return None
    if (text != ref.text or len(axes) != ref.rank or any(type(n) is not int or n < 1 for n in axes)
            or prod(axes) > 1000):
        return None
    return _Loan(bank, text, axes)


def prove_ref_closure(units, defaults, scopes, books, events):
    """Require complete native inventory; a blocked caller is shape evidence, not executable."""
    proof = _Proof(units)
    labels, decl, params = defaultdict(list), {}, {}
    for i, (_, u, _) in enumerate(units, 1):
        labels[scopes[i], u.name.casefold()].append(i)
        decl[i] = {key(d.name): d for d in u.private}
        if (not u.author and not u.method and i not in events and u.name not in EVENTS
                and u.name not in SYSTEM and not SYSTEM_NUMBER.fullmatch(u.name) and (f := _formals(u))):
            params[i] = f
    wanted = {units[i-1][1].name.casefold() for i in params}
    # Complete case table, including known misses; never project by name prefix alone.
    counts = Counter(u.name.casefold() for _, u, _ in units)
    index = sorted((n.upper(), n) for n in counts)
    pending = {}
    def edges(i, u):
        for op in (*u.ops, *u.prefix_calls):
            if op.kind in _DIRECT and op.routes is None and type(op.value) is Call:
                yield op, op.value, None
            elif (type(op.value) is FormCall and op.kind in
                  ('call-form-args', 'try-form-args', 'try-catch-form-args', 'try-catch-jump-form-args')):
                rows = op.routes
                if rows is None:
                    form = op.value.form
                    if not form.fragments or not isinstance(form.fragments[0], str) or not form.fragments[0]:
                        continue
                    candidates = tuple(_candidates(_template(form), index))
                    rows = []
                    if not wanted.intersection(candidates) or any(counts[n] != 1 or not dispatch_name(n) for n in candidates):
                        continue
                    for n in candidates:
                        visible = labels.get((scopes[i], n)) or labels.get((_PUBLIC, n), ())
                        if len(visible) != 1: break
                        t = units[visible[0]-1][1]
                        if t.method and op.kind != 'call-form-args' and t.name not in EVENTS: continue  # TRY cannot call a method
                        if t.author or t.method or t.name in SYSTEM or t.name in EVENTS or visible[0] in events: break
                        if n not in wanted and (op.kind == 'call-form-args' or t.issues or _formals(t) is None): break
                        rows.append((n, () if n in wanted else _try_steps(op.value.args, t.params)))
                    else:
                        pending[i, op.at] = tuple(rows)
                    if (i, op.at) not in pending: continue
                for n, steps in rows:
                    if steps is not None:
                        yield op, Call(n, op.value.args), steps
    sites, forwards, sizes = {}, defaultdict(set), defaultdict(set)
    for i, (_, u, _) in enumerate(units, 1):
        if u.author or u.method or isinstance(scopes[i], tuple) and scopes[i][0] in ('unscoped', 'unassigned'):
            continue
        for op, call, steps in edges(i, u):
            name = call.name.casefold()
            if name not in wanted:
                continue
            dests = labels.get((scopes[i], name)) or labels.get((_PUBLIC, name), ())
            if len(dests) != 1 or (child := dests[0]) not in params:
                continue
            target = units[child-1][1]
            if not (scopes[i] == scopes[child] and books[i] == books[child] or
                    scopes[child] == _PUBLIC and books[child] is None):
                continue
            if len(decl[i]) != len(u.private) or op.exact_target is not None and op.exact_target != target.source_name:
                continue
            proof.targets[i, op.at, name] = child
            formals, args = params[child], call.args
            if (len(args) > len(target.params) or any(p.default is None for p in target.params[len(args):])
                    or any(pos >= len(args) for pos in formals)):
                continue
            loans = {pos: _owner(u, decl[i], args[pos], args, pos, ref, defaults)
                     for pos, ref in formals.items()}
            if steps == ():
                if len(args) != len(target.params) or any((is_text(v) or type(v) is BorrowedTextVector) != is_text(p.dest) for v, p in zip(args, target.params)):
                    continue
                steps = tuple('borrow' if i in formals else 'pass' for i in range(len(args)))
            if not all(loans.values()) or steps is not None and (
                    len(steps) < len(args) or any(steps[pos] not in ('borrow', 'pass') for pos in formals)
                    or any(s in ('drop', 'text') for s in steps[:len(args)])):
                continue
            site = i, op.at, child
            sites[site] = call, loans, steps
            if all(loan.dimensions for loan in loans.values()):
                proof.variants[site] = {key(formals[p].name): loan.dimensions for p, loan in loans.items()}
            for pos, loan in loans.items():
                dest = child, key(formals[pos].name)
                if loan.dimensions:
                    sizes[dest].add(loan.dimensions)
                else:
                    forwards[i, loan.bank].add(dest)
    # Anchored facts only: cycles cannot invent extents or pick a winning owner.
    queue = deque(sizes)
    while queue:
        src = queue.popleft()
        for dest in forwards[src]:
            if not sizes[src] <= sizes[dest]:
                sizes[dest].update(sizes[src])
                queue.append(dest)
    ready, queue, dependent = set(), deque(), defaultdict(list)
    executable = {}
    for site, (call, loans, steps) in sites.items():
        i, span, child = site
        args = list(call.args)
        for pos, loan in loans.items():
            expected = sizes[child, key(params[child][pos].name)]
            incoming = {loan.dimensions} if loan.dimensions else sizes[i, loan.bank]
            if len(expected) != 1 or incoming != expected:
                break
            args[pos] = (BorrowedTextVector if loan.text else BorrowedIntVector)(call.args[pos].bank)
        else:
            executable[site] = call.name, call.args, tuple(args)
            if i in params:
                dependent[i].append(site)
            else:
                queue.append(site)
    while queue:
        site = queue.popleft()
        child = site[2]
        proof.edges[site] = executable[site]
        call, loans, steps = sites[site]
        if steps is not None:
            proof.arms[site[:2]][call.name] = frozenset(loans)
        if child not in ready:
            ready.add(child)
            proof.shapes[child] = {key(ref.name): next(iter(sizes[child, key(ref.name)]))
                                   for ref in params[child].values()}
            queue.extend(dependent[child])
        proof.variants[site] = proof.shapes[child]
    for site, rows in pending.items():
        if all(n not in wanted or n in proof.arms[site] for n, _ in rows):
            proof.envelopes[site] = tuple((n, sites[(*site, proof.targets[site + (n,)])][2] if n in wanted else r) for n, r in rows)
    return proof
