"""Closed-world, per-call-site REF proofs. The native lend/bind ABI owns each alias."""
from collections import Counter, defaultdict, deque
from dataclasses import dataclass, replace
from math import prod

from .batch import _candidates, _template, _try_steps
from .binary_pack import _frame_unit, dispatch_name
from .dispatch import may_name
from .gates import _fold
from .compiler import (EVENTS, SYSTEM, SYSTEM_NUMBER, BareTextPair, Private, PrivateMatrix,
                       PrivateRef, PrivateText)
from .symbols import canonical_key as key
from .terms import (BareFirst, BorrowedIntVector, BorrowedTextVector, Call, FormCall, SharedTextSlot,
                    Method, Slot, TextMethod, calls, is_text)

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
        self.variants = {}  # (logical caller, span, physical child) -> complete shape
        self.destinations, self.entries, self.origins = {}, {}, {}
        # Several nested methods can share a source span. Keep the exact
        # expression identity until relocation, never select by span alone.
        self.method_names, self.method_targets = defaultdict(dict), {}
    def get(self, block): return self.shapes.get(block)
    def frame_for(self, site, *, defaults, symbols=None, closed=None, checked_erh=None):
        _, u, cause = self.units[site[2]-1]
        if cause or u.issues: raise ValueError('SPEC_CONFLICT: rejected REF implementation')
        if closed is None:
            closed = self.closed(self.destinations[site], u, {x.name for _, x, _ in self.units}, True)
        frame = _frame_unit(closed, defaults=defaults, symbols=symbols, ref_shapes=self.variants[site],
                            checked_erh=checked_erh, method_names=self.method_names.get(self.destinations[site]))
        if self.destinations[site] in self.origins:
            # Static banks are keyed by entry, not by declaration. Only clone
            # cells whose previous activation cannot affect this call.
            from .binary_pack import _private_terms, _prove_static_cells
            from .compiler import BitWrite
            from .terms import Builtin
            static = {}
            for op in frame.ops:
                if op.kind.startswith('frame.s.') or (isinstance(op.value, BitWrite)
                        and op.value.dest.bank.startswith('frame.s.')):
                    raise ValueError('SPEC_CONFLICT: shared static REF bank')
                for cell in _private_terms(op.value):
                    if isinstance(cell, Builtin) and cell.name.startswith('frame.s.'):
                        raise ValueError('SPEC_CONFLICT: shared static REF operation')
                    if isinstance(cell, Slot) and cell.bank.startswith('frame.s.'):
                        if not all(type(i) is int for i in cell.indices):
                            raise ValueError('SPEC_CONFLICT: indexed static REF cell')
                        static[cell] = u
            _prove_static_cells(frame.params, frame.ops, static)
        return frame
    def closed(self, block, unit, names, ordered):
        from .binary_pack import _closed_unit
        origin = self.origins.get(block, block)
        ops = []
        for op in unit.ops:
            if (envelope := self.envelopes.get((origin, op.at))) is not None:
                op = op._replace(routes=envelope)
            if (arms := self.arms.get((origin, op.at))) and op.routes:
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
        _, owner, cause = self.units[self.origins.get(caller, caller)-1]
        return (not cause and not owner.issues and (caller, op.at, callee) in self.edges
                and op.routes is None and op.kind in _DIRECT)
    def bind(self, block, unit):
        result = []
        for op in unit.ops:
            child = self.targets.get((self.origins.get(block, block), op.at, op.value.name.casefold())) if type(op.value) is Call else None
            if child is None:
                result.append(op)
                continue
            if not self.allows(block, op, child): raise ValueError(f'SPEC_CONFLICT: unproved frame actual at {op.at.line}')
            call = op.value
            name, raw, arguments = self.edges[block, op.at, child]
            if self.arms.get((self.origins.get(block, block), op.at)):
                raw = tuple(SharedTextSlot(a.bank, (0,)) if type(a) is BorrowedTextVector else
                            Slot(a.bank, (0,)) if type(a) is BorrowedIntVector else a for a in raw)
            elif (type(call.args) is not type(raw) or getattr(call.args, 'bare', ()) != getattr(raw, 'bare', ())
                  or getattr(call.args, 'indexed', ()) != getattr(raw, 'indexed', ())):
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
        if (not u.author and i not in events and u.name not in EVENTS
                and u.name not in SYSTEM and not SYSTEM_NUMBER.fullmatch(u.name) and (f := _formals(u))):
            params[i] = f
    wanted = {units[i-1][1].name.casefold() for i in params if not units[i-1][1].method}
    methods = {units[i-1][1].name.casefold() for i in params if units[i-1][1].method}
    # Complete case table, including known misses; never project by name prefix alone.
    counts = Counter(u.name.casefold() for _, u, _ in units)
    index = sorted((_fold(n), n) for n in counts)
    pending = {}
    def edges(i, u):
        for op in (*u.ops, *u.prefix_calls):
            if methods and op.routes is None:
                for method in calls(op.value):
                    if isinstance(method, Method) and method.name.casefold() in methods:
                        yield op, method, None
            if u.method:
                continue
            if op.kind in _DIRECT and op.routes is None and type(op.value) is Call:
                yield op, op.value, None
            elif (type(op.value) is FormCall and op.kind in
                  ('call-form-args', 'call-compound-args', 'try-form-args', 'try-catch-form-args', 'try-catch-jump-form-args')):
                rows = op.routes
                retired = units[i-1][2] or u.issues
                if rows is None or retired:
                    form = op.value.form
                    folded = form._replace(fragments=tuple(_fold(v) if isinstance(v, str) else v
                                                           for v in form.fragments))
                if rows and retired:
                    # batch.bind replaces lexical BareActuals with loan tokens
                    # before propagating a failed sibling. Only a surviving
                    # route matching this site's own FORM is storage evidence.
                    for n, steps in rows:
                        if (steps is not None and n in wanted and counts[n] == 1
                                and dispatch_name(n) and may_name(folded, _fold(n))):
                            yield op, Call(n, op.value.args), steps
                    continue
                if rows is None:
                    # An unlinked compound CALL needs the linker's exact spelling
                    # and conversion proof. Never infer it from a name prefix.
                    if op.kind == 'call-compound-args':
                        continue
                    if not form.fragments or not isinstance(form.fragments[0], str) or not form.fragments[0]:
                        continue
                    candidates = tuple(_candidates(_template(folded, exact=True), index))
                    if len({_fold(n) for n in candidates}) != len(candidates):
                        continue
                    if retired:
                        # A retired body contributes storage evidence only. Enumerate
                        # its actual FORM, not just a prefix. A failed unrelated
                        # by-value arm cannot erase a different, unique REF owner.
                        for n in candidates:
                            if (n in wanted and counts[n] == 1 and dispatch_name(n)
                                    and may_name(folded, _fold(n))):
                                yield op, Call(n, op.value.args), ()
                        continue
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
    sites, outgoing = {}, defaultdict(list)
    for i, (_, u, _) in enumerate(units, 1):
        if u.author or isinstance(scopes[i], tuple) and scopes[i][0] in ('unscoped', 'unassigned'):
            continue
        for op, call, steps in edges(i, u):
            name = call.name.casefold()
            method = isinstance(call, Method)
            if not method and name not in wanted:
                continue
            dests = labels.get((scopes[i], name)) or labels.get((_PUBLIC, name), ())
            if len(dests) != 1 or (child := dests[0]) not in params or len(decl[i]) != len(u.private):
                continue
            target = units[child-1][1]
            local = scopes[i] == scopes[child] and books[i] == books[child]
            if method:
                if (not local or counts[name] != 1 or not target.method
                        or type(call) is not (TextMethod if target.returns == 'str' else Method)):
                    continue
            else:
                if (target.method or not local and not (scopes[child] == _PUBLIC and books[child] is None)
                        or op.exact_target is not None and op.exact_target != target.source_name):
                    continue
                proof.targets[i, op.at, name] = child
            formals, args = params[child], call.args
            if (len(args) > len(target.params) or any(p.default is None for p in target.params[len(args):])
                    or any(pos >= len(args) for pos in formals)):
                continue
            if steps is None and any(pos not in formals and arg is not None and (
                    isinstance(arg, (BorrowedIntVector, BorrowedTextVector)) or is_text(arg) != is_text(param.dest))
                    for pos, (arg, param) in enumerate(zip(args, target.params))):
                continue
            loans = {pos: _owner(u, decl[i], args[pos], args, pos, ref, defaults)
                     for pos, ref in formals.items()}
            if name in ('card_trigger', 'card_effect_blank', 'card_effect_trade_winds', 'card_effect_centipede'):
                # batch.bind authenticates these calls. A blocked DANMAKU_BATTLE
                # may instead retain its original bare actual in prefix_calls.
                src, dest = units[i-1][0], units[child-1][0]
                if (not src or not dest or counts[name] != 1 or len(args) != 3 or set(formals) != {1}
                        or (dest.path, dest.digest) != ('ERB/魔改内容/qol/qol_card_effect.ERB',
                            '03c4c7dc3d4df7ddd0bb641bb095812b047f578dfddbb409a845add6340064fa')):
                    continue
                if name == 'card_trigger':
                    if (u.name != 'danmaku_battle' or op.kind != 'call' or formals[1].name != 'MOD_VALUE'
                            or (src.path, src.digest) != ('ERB/コマンド関連/COMF/日常系/DANMAKU.ERB',
                                '79c7dee36e4b399323a3d63451c0fec4e915d6d8f86fc2a8b1d2e82f79372c65')):
                        continue
                    bank = 'CARD_TRIGGER_DUMMY'
                    if op.at.line in (218, 485, 544, 658, 726) and bank not in decl[i] and (
                            args[1] == BorrowedIntVector(bank) or 1 in getattr(args, 'bare', ())
                            and type(args[1]) is Slot and args[1] == Slot(bank, (0,))):
                        loans[1] = _Loan(bank, False, (1,))
                    elif op.at.line != 324 or loans[1] != _Loan('プレイヤー修正値', False, (1,)):
                        continue
                elif (src != dest or u.name != 'card_trigger' or op.at.line != 77
                      or loans[1] != _Loan('L_OUT', False, (1,))):
                    continue
            if steps == ():
                if len(args) != len(target.params) or any((is_text(v) or type(v) is BorrowedTextVector) != is_text(p.dest) for v, p in zip(args, target.params)):
                    continue
                steps = tuple('borrow' if i in formals else 'pass' for i in range(len(args)))
            if not all(loans.values()) or steps is not None and (
                    len(steps) < len(args) or any(steps[pos] not in ('borrow', 'pass') for pos in formals)
                    or any(s in ('drop', 'text') for s in steps[:len(args)])):
                continue
            if method and not (units[i-1][2] or u.issues) and any(
                    type(args[pos]) is not (BorrowedTextVector if ref.text else BorrowedIntVector)
                    for pos, ref in formals.items()):
                continue  # Live method borrows require the linker's explicit operand.
            site = i, (op.at, id(call)) if method else op.at, child
            sites[site] = call, loans, steps
            outgoing[i].append(site)
    # Propagate whole tuples, not independent unions of dimensions. Re-enter
    # a cycle only for a newly witnessed shape, never for an unanchored REF.
    layouts = defaultdict(dict)
    queue = deque((i, i, {}) for i in outgoing if i not in params)
    # Only after all anchored callers: a REF owner with no incoming shape can
    # still supply a separate, fully declared tuple to a same-book child. Walk
    # the child's reborrows, but never grant the owner an executable edge.
    independent = deque(i for i in outgoing if i in params)
    while queue or independent:
        if queue:
            origin, caller, incoming = queue.popleft()
        else:
            caller = origin = independent.popleft()
            if origin in layouts:
                continue
            incoming = None
        for raw_site in outgoing.get(origin, ()):
            _, span, child = raw_site
            call, loans, steps = sites[raw_site]
            if incoming is None and (steps is not None or child == origin or scopes[origin] != scopes[child]
                                     or books[origin] != books[child]):
                continue
            args, shape = list(call.args), {}
            for pos, loan in loans.items():
                axes = loan.dimensions or (incoming and incoming.get(loan.bank))
                if not axes:
                    break
                shape[key(params[child][pos].name)] = axes
                args[pos] = (BorrowedTextVector if loan.text else BorrowedIntVector)(call.args[pos].bank)
            else:
                site = caller, span, child
                group = layouts[child]
                layout = tuple(sorted(shape.items()))
                if layout not in group:
                    block = child if not group else len(units) + len(proof.origins) + 1
                    if block != child:
                        proof.origins[block] = child
                    group[layout] = block
                    proof.entries[block] = site
                    queue.append((child, block, shape))
                proof.destinations[site] = group[layout]
                proof.variants[site] = shape
                # Prefixes may anchor layouts and their nested reborrows but
                # never install callable dispatch arms for a retired caller.
                if incoming is None or units[origin-1][2] or units[origin-1][1].issues:
                    continue
                if isinstance(call, Method):
                    dest = group[layout]
                    name = label = call.name.casefold()
                    if dest != child:
                        label = f'{name}\0{dest}'
                        proof.method_names[caller][id(call)] = label
                    proof.method_targets[caller, label] = name, dest
                    continue
                proof.edges[site] = call.name, call.args, tuple(args)
                if steps is not None:
                    proof.arms[origin, span][call.name] = frozenset(loans)
    for child, group in layouts.items():
        if len(group) == 1:
            proof.shapes[child] = dict(next(iter(group)))
    for site, rows in pending.items():
        if all(n not in wanted or n in proof.arms[site] for n, _ in rows):
            proof.envelopes[site] = tuple((n, sites[(*site, proof.targets[site + (n,)])][2] if n in wanted else r) for n, r in rows)
    return proof
