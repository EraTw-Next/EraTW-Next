"""Closed-world, per-call-site REF proofs. The native lend/bind ABI owns each alias."""
from collections import Counter, defaultdict, deque
from dataclasses import dataclass, replace
from math import prod

from .batch import _candidates, _template, _try_steps
from .binary_pack import _form_values, _frame_unit, dispatch_name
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
    shared: str = ''     # exact ERH wire captured by a static specialization


def _roster_loans(src, owner, op, dest, target, symbols, *, sources=None, inventory=None):
    """One pinned CALL, checked first on bare syntax and again on linked identities."""
    from hashlib import sha256
    from .binary_pack import _ERH, _ERH_HEADERS, _WRITABLE
    from .symbols import Shared
    from .terms import BareActuals, Builtin, TextChoice
    from .w3_boot22_io_gfx import ROSTER, SOURCES

    wire = 'erh.CHRLIST'
    header = ('ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERH',
              '901d6e5e17b23117b6406a526361c046eb17f3c2d3a778d97f44b719045e2eef')
    if (not src or not dest or (src.path, src.digest) != (ROSTER, SOURCES[ROSTER][0])
            or (dest.path, dest.digest) != ('ERB/CHARA_LIST.ERB',
                '2266472faeaf88cecc85611ef57e08ac655e800135aa377136e3c2e6b8dd51f7')
            or (owner.source_name, owner.header.line) != ('SHOW_CHARA_LIST_DT', 51)
            or (target.source_name, target.header.line) != ('MAKE_CHARA_LIST', 4)
            or owner.name != 'show_chara_list_dt' or target.name != 'make_chara_list'
            or any(u.author or u.method or u.issues or not u.ops for u in (owner, target))
            or op.kind != 'call' or op.at != (254, 11277, 11390) or op.routes is not None
            or op.exact_target is not None or type(op.value) is not Call or op.value.name != target.name
            or [o for o in owner.ops if o.at == op.at] != [op]
            or not symbols or not (symbols.game and symbols.native and symbols.engine_ordered and symbols.headers_known)
            or symbols.macro_names is None or 'CHRLIST' in symbols.macro_names or symbols.readonly_integer('CHRLIST')):
        return None
    field = symbols.shared_decl('CHRLIST')
    if (not field or field.source < 0 or field != Shared('CHRLIST', 'int', 310, False, field.source, 25)
            or replace(field, source=-1) != _ERH.get(wire) or wire not in _WRITABLE or _ERH_HEADERS.get(wire) != header):
        return None
    args = op.value.args
    banks = ('L_LIST_CLASS', 'CHRLIST', 'L_CHRLIST_NUM')
    if inventory is None:
        if (not sources or sha256(sources.get(header[0]) or b'').hexdigest() != header[1]
                or type(args) is not BareActuals or args.bare != {1, 2, 3} or args.indexed
                or any(type(a) is not Slot for a in args[1:]) or args[1:] != tuple(Slot(n, (0,)) for n in banks)):
            return None
    else:
        manifest = inventory.manifest
        locs = ((src.path, owner.header.line), (dest.path, target.header.line))
        if (not inventory.linked or src not in manifest or dest not in manifest or field.source >= len(manifest)
                or (manifest[field.source].path, manifest[field.source].digest) != header
                or not inventory.scopes or not inventory.public_actor_nos
                or any(inventory.scopes.get(p) != _PUBLIC or inventory.public_actor_nos.get(p) != _PUBLIC[1] for p in locs)
                or type(args) is not tuple or args[1:] != tuple(BorrowedIntVector(n) for n in banks)):
            return None
    text = SharedTextSlot('L_LIST_TYPE', (0,))
    refs = _formals(target)
    if (args[0] != TextChoice(Builtin('STRLENS', (text,)), text, SharedTextSlot('ARG_LIST_TYPE', (0,)))
            or not refs or set(refs) != {1, 2, 3} or len(target.params) != 4
            or len({key(d.name) for d in target.private}) != len(target.private)
            or tuple(p.dest.bank for p in target.params) != ('LIST_TYPE', 'L_ID', 'CHARA_LIST', 'CHARA_CNT')
            or type(target.params[0].dest) is not SharedTextSlot or target.params[0].default is None
            or any(d.text or d.rank != 1 or type(target.params[i].dest) is not Slot for i, d in refs.items())):
        return None
    private = {key(d.name): d for d in owner.private}
    if (len(private) != len(owner.private) or 'CHRLIST' in private or any(type(d) is PrivateRef for d in owner.private)):
        return None
    for name, line in (('L_LIST_CLASS', 91), ('L_CHRLIST_NUM', 88)):
        d = private.get(name)
        if type(d) is not Private or d.at.line != line or d != Private(name, 1, False, d.at):
            return None
    return {1: _Loan(banks[0], False, (1,)), 2: _Loan(field.name, False, (field.size,), wire),
            3: _Loan(banks[2], False, (1,))}


def _shared_loan(src, caller, dest, target, args, pos):
    from .binary_pack import _ERH, _GAME_STATE, _WRITABLE
    # Only direct, non-forwarding integer references whose entire target body
    # uses ordinary indexed cells. The actual must still carry lexical evidence.
    actual = args[pos]
    if (not src or not dest or caller.method or type(target.params[pos].dest) is not Slot
            or pos in getattr(args, 'indexed', ())
            or type(actual) is not BorrowedIntVector and not (type(actual) is Slot and actual.indices == (0,)
                and (pos == 0 and isinstance(args, BareFirst) or pos in getattr(args, 'bare', ())))):
        return None
    wire = 'erh.' + actual.bank
    field = _ERH.get(wire)
    if (not field or wire not in _WRITABLE or field.kind != 'int' or field.global_save or field.chara
            or type(field.size) is not int or not 1 <= field.size <= 1000 or field.name != actual.bank
            or field.second is not None or field.third is not None or field.const_values is not None
            or caller.author or target.author or any(key(d.name) == key(actual.bank) for d in caller.private)):
        return None
    signature = (target.source_name, target.header.line, bool(target.method), len(target.params), pos,
                 key(target.params[pos].dest.bank))
    if signature in (('IFOn', 40, False, 2, 0, 'VALUE'), ('ValSetF', 54, True, 2, 0, 'VALUE')):
        if (not field.save or field.size != 1 or not caller.name.startswith('getinfo_dlc_')
                or (src.path, src.digest) != ('ERB/DLC/GETINFODLC.ERB',
                    '1cacb3b8aa6c2452dacd322de45f39119f7ede7e0a73c40e50a8b589a8a93223')
                or (dest.path, dest.digest) != ('ERB/DLC/DLCCHIOSEMENU.ERB',
                    '4c1a447d97635ac1d7a2dbceee210fffcf28325bf576a968d16488b861e6d639')):
            return None
    elif signature == ('SET_DATES', 432, False, 4, 1, 'C_IDS'):
        if (actual.bank != 'Datees' or not field.save or field.size != 300
                or (dest.path, dest.digest) != ('ERB/fromEN/Addition/Group Dates/MOREDATES_HELPERS.ERB',
                    '4d344906453c379dfe042f89d4147f6552cc21d41767dd7c9a4d667753cd1ba7')):
            return None
    elif signature == ('ADD_GAME_LIST_NAMES', 364, True, 1, 0, 'MEMBERS'):
        if (actual.bank not in ('ADD_GAME_WINNERS', 'ADD_GAME_LOSERS') or field.save or field.size != 10
                or (src.path, src.digest) != ('ERB/fromEN/Custom_Commands/Add_CUSTOM_COM0 Game List.ERB',
                    '066e9e1a00fa14c3dd83c8ee0bbe923c327181e7fa56b6cd6146dc33f6ea6a8e')
                or (dest.path, dest.digest) != ('ERB/fromEN/Custom_Commands/Add_CUSTOM_COM0 Play Game.ERB',
                    'c094952a996ea88375c9328b94439aa118ad8292aa9416ac0b45f730774a7039')):
            return None
    else:
        return None
    return _Loan(actual.bank, False, (field.size,), actual.bank if actual.bank in _GAME_STATE else wire)


class _Proof:
    def __init__(self, units):
        self.units = units
        self.shapes, self.edges, self.targets, self.arms, self.envelopes = {}, {}, {}, defaultdict(dict), {}
        self.variants = {}  # (logical caller, span, physical child) -> complete shape
        self.destinations, self.entries, self.origins = {}, {}, {}
        # Several nested methods can share a source span. Keep the exact
        # expression identity until relocation, never select by span alone.
        self.method_names, self.method_targets = defaultdict(dict), {}
        self.shared = {}  # Logical entry -> (formal position, ERH wire), never a frame copy.
    def get(self, block): return self.shapes.get(block)
    def frame_for(self, site, *, defaults, symbols=None, closed=None, checked_erh=None):
        _, u, cause = self.units[site[2]-1]
        if cause or u.issues: raise ValueError('SPEC_CONFLICT: rejected REF implementation')
        if closed is None:
            closed = self.closed(self.destinations[site], u, {x.name for _, x, _ in self.units}, True)
        dest = self.destinations[site]
        if self.shared.get(dest) == (2, 'erh.CHRLIST') and site not in self.edges:
            raise ValueError('SPEC_CONFLICT: inactive roster borrow')
        frame = _frame_unit(closed, defaults=defaults, symbols=symbols, ref_shapes=self.variants[site],
                            checked_erh=checked_erh, method_names=self.method_names.get(dest),
                            shared_ref=self.shared.get(dest))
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
    def roster_lifetime(self, dest, graph, targets, compiled, phase_sites):
        """Prove the actual borrow interval, not the caller's later menu loop."""
        from .binary_pack import _private_terms, system_port
        from .terms import Builtin
        site = self.entries[dest]
        owner, _, origin = site
        if (site not in self.edges or owner not in compiled
                or not any(t.block == dest for t in graph[owner].values())):
            return False
        pending, seen = [dest], set()
        while pending:
            block = pending.pop()
            if block in seen:
                continue
            seen.add(block)
            if block not in compiled or phase_sites.get(block):
                return False
            # Check the resolved methods as well as every emitted procedure edge.
            children = {t.block for t in graph[block].values()}
            if any(n.tag == 4 or n.tag == 7 and n.value.target.block not in children for n in compiled[block].nodes):
                return False
            if any(self.origins.get(child, child) in (owner, origin) for child in children):
                return False
            # An open dispatch or checkpoint port cannot prove a closed interval.
            if any(system_port(o) or o.kind in ('try-form', 'try-catch-form', 'call-form')
                   or any(isinstance(v, Builtin) and v.name.startswith('dispatch.') for v in _private_terms(o.value))
                   for o in targets[block].unit.ops):
                return False
            pending.extend(children - seen)
        return True

    def closed(self, block, unit, names, ordered):
        from .binary_pack import _closed_unit
        origin = self.origins.get(block, block)
        ops = []
        for op in unit.ops:
            if (envelope := self.envelopes.get((origin, op.at))) is not None:
                op = op._replace(routes=envelope)
            if (arms := self.arms.get((origin, op.at))) and op.routes:
                # Preserve the linker's closed key set, order, CATCH and conversion failures.
                routes = tuple((n, tuple('pass' if s == 'borrow' else s for s in arms[n])
                                if n in arms and row is not None else row) for n, row in op.routes)
                args = tuple(SharedTextSlot(a.bank, (0,)) if type(a) is BorrowedTextVector else
                             Slot(a.bank, (0,)) if type(a) is BorrowedIntVector else a for a in op.value.args)
                op = op._replace(routes=routes, value=op.value._replace(args=args))
            ops.append(op)
        return self.bind(block, _closed_unit(replace(unit, ops=tuple(ops)), names, ordered))
    def allows(self, caller, op, callee):
        _, owner, cause = self.units[self.origins.get(caller, caller)-1]
        site = caller, op.at, callee
        if self.shared.get(self.destinations.get(site)) == (2, 'erh.CHRLIST'):
            if op.kind != 'call' or op.exact_target is not None or type(op.value) is not Call or op.value.name != 'make_chara_list':
                return False
        return not cause and not owner.issues and site in self.edges and op.routes is None and op.kind in _DIRECT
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
            if steps := self.arms.get((self.origins.get(block, block), op.at), {}).get(name):
                raw = tuple(SharedTextSlot(a.bank, (0,)) if type(a) is BorrowedTextVector else
                            Slot(a.bank, (0,)) if type(a) is BorrowedIntVector else a for a in raw)
                raw = _form_values(raw, steps)
                arguments = tuple(arguments[i] if steps[i] == 'borrow' else v for i, v in enumerate(raw))
            elif (type(call.args) is not type(raw) or getattr(call.args, 'bare', ()) != getattr(raw, 'bare', ())
                  or getattr(call.args, 'indexed', ()) != getattr(raw, 'indexed', ())):
                raise ValueError('SPEC_CONFLICT: changed frame source')
            if call.name.casefold() != name.casefold() or call.args != raw:
                raise ValueError('SPEC_CONFLICT: changed frame call')
            capture = self.shared.get(self.destinations[block, op.at, child])
            # Drop only the captured ERH position; surviving REF positions still
            # carry the proved vector identities, in the new parameter order.
            values = tuple(a if isinstance(a, (BorrowedIntVector, BorrowedTextVector)) else v
                           for i, (a, v) in enumerate(zip(arguments, call.args)) if not capture or i != capture[0])
            result.append(op._replace(value=Call(call.name, values)))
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
    if pos in getattr(args, 'indexed', ()):
        return None
    if type(actual) is not typ:
        bare = {0, 1} if isinstance(args, BareTextPair) else {0} if isinstance(args, BareFirst) else getattr(args, 'bare', ())
        if (pos not in bare or type(actual) not in (Slot, SharedTextSlot) or is_text(actual) != ref.text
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


def ref_form_steps(owner, target, args, defaults, *, optional=False):
    """Per-arm ConvertArg proof. Keep the original bare actuals until relocation."""
    refs = _formals(target)
    if (not refs or owner.author or target.author or owner.method or target.method
            or target.name in EVENTS or target.name in SYSTEM or SYSTEM_NUMBER.fullmatch(target.name)
            or not optional and len(args) > len(target.params)):
        return None
    declarations = {key(d.name): d for d in owner.private}
    if len(declarations) != len(owner.private):
        return None
    steps = []
    for pos, p in enumerate(target.params):
        arg = args[pos] if pos < len(args) else None
        if pos in refs:
            if arg is None or not _owner(owner, declarations, arg, args, pos, refs[pos], defaults):
                return None
            steps.append('borrow')
        elif p.default is None:
            return None
        elif arg is None:
            steps.append('default')
        elif (is_text(arg) or type(arg) is BorrowedTextVector) == is_text(p.dest):
            steps.append('pass')
        elif optional and is_text(p.dest):
            steps.append('text')
        else:
            return None
    return tuple(steps) + ('drop',) * (len(args) - len(steps))


def prove_ref_closure(units, defaults, scopes, books, events, *, inventory=None):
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
        retired = bool(units[i-1][2] or u.issues)
        # Only a retired caller may contribute non-executable prefix evidence.
        for op in ((*u.ops, *u.prefix_calls) if retired else u.ops):
            if methods and (op.routes is None or retired):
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
                    # A live compound CALL needs the linker's exact routes.
                    # Retired sites may witness a tuple, never a callable arm.
                    if op.kind == 'call-compound-args' and not retired:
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
    roster_site = None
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
            optional = steps is not None and op.kind in ('try-form-args', 'try-catch-form-args', 'try-catch-jump-form-args')
            if (not optional and len(args) > len(target.params)
                    or any(pos >= len(args) or args[pos] is None for pos in formals)
                    or any(p.default is None for p in target.params[len(args):])):
                continue
            if steps is None and any(pos not in formals and arg is not None and (
                    isinstance(arg, (BorrowedIntVector, BorrowedTextVector)) or is_text(arg) != is_text(param.dest))
                    for pos, (arg, param) in enumerate(zip(args, target.params))):
                continue
            loans = {pos: _owner(u, decl[i], args[pos], args, pos, ref, defaults)
                     for pos, ref in formals.items()}
            if u.name == 'show_chara_list_dt' and name == 'make_chara_list':
                # Unlike plain frame layouts, this capture must never be installed
                # from a retired prefix, an unlinked inventory or a public fallback.
                if (not local or scopes[i] != _PUBLIC or books[i] is not None or inventory is None
                        or counts[name] != 1 or counts[u.name] != 1 or i in events or steps is not None
                        or units[i-1][2] or u.issues or units[child-1][2] or target.issues):
                    continue
                src, dest = units[i-1][0], units[child-1][0]
                loans = _roster_loans(src, u, op, dest, target, inventory.symbols, inventory=inventory)
                if not loans:
                    continue
                # No incoming REF or forwarding. Allocate this variant last so
                # private callers retain their original static entry, not a clone.
                roster_site = i, op.at, child
            elif (local and scopes[i] == _PUBLIC and books[i] is None and len(formals) == 1
                    and counts[name] == counts[u.name] == 1
                    and not units[child-1][2] and not target.issues and steps is None
                    and (method or op.kind == 'call') and i not in events):
                # A digest-pinned prefix can still identify the exact ERH wire;
                # the worklist never installs a live edge for a retired caller.
                pos, ref = next(iter(formals.items()))
                if not loans[pos] and not ref.text and ref.rank == 1:
                    src, dest = units[i-1][0], units[child-1][0]
                    loan = _shared_loan(src, u, dest, target, args, pos)
                    if (loan and inventory is not None and not (units[i-1][2] or u.issues)
                            and target.source_name in ('IFOn', 'SET_DATES')):
                        # The existing specialization owns the bank. Check the live
                        # caller's exact site and ERH identity, never a second loan.
                        from .w3_s16_preproc_batch92 import batch92
                        cell = batch92(src, u, op, scope=scopes[i], book=books[i], symbols=inventory.symbols,
                                       manifest=inventory.manifest, target=target, target_src=dest,
                                       target_scope=scopes[child], target_book=books[child])
                        if not cell or (cell.formal, cell.wire, (cell.extent,)) != (pos, loan.shared, loan.dimensions):
                            continue
                    loans[pos] = loan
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
            if not all(loans.values()):
                continue
            if steps is not None:
                # A FORM can mix REF and value positions, including omitted
                # defaults. Validate every position before lending any bank.
                converted = ref_form_steps(u, target, args, defaults, optional=optional)
                if converted is None or steps and (len(steps) != len(converted) or any(
                        s != converted[j] and not (s == 'pass' and j in formals) for j, s in enumerate(steps))):
                    continue
                steps = converted
            if method and not (units[i-1][2] or u.issues) and any(
                    type(args[pos]) is not (BorrowedTextVector if ref.text else BorrowedIntVector)
                    for pos, ref in formals.items()):
                continue  # Live method borrows require the linker's explicit operand.
            site = i, (op.at, id(call)) if method else op.at, child
            sites[site] = call, loans, steps
            if site != roster_site:
                outgoing[i].append(site)
    # Propagate whole tuples, not independent unions of dimensions. Re-enter
    # a cycle only for a newly witnessed shape, never for an unanchored REF.
    layouts = defaultdict(dict)
    queue = deque((i, i, {}) for i in outgoing if i not in params)
    # Only after all anchored callers: a REF owner with no incoming shape can
    # still supply a separate, fully declared tuple to a same-book child. Walk
    # the child's reborrows, but never grant the owner an executable edge.
    independent = deque(i for i in outgoing if i in params)
    while queue or independent or roster_site:
        if queue:
            origin, caller, incoming = queue.popleft()
        elif independent:
            caller = origin = independent.popleft()
            if origin in layouts:
                continue
            incoming = None
        else:
            caller = origin = roster_site[0]
            incoming = {}
            outgoing[origin] = (roster_site,)
            roster_site = None
        for raw_site in outgoing.get(origin, ()):
            _, span, child = raw_site
            call, loans, steps = sites[raw_site]
            # Unrelated incoming REFs do not erase a complete local tuple,
            # including a verified FORM arm. A single reborrow needs its parent.
            if incoming is None and (child == origin or scopes[origin] != scopes[child]
                                     or books[origin] != books[child] or any(not l.dimensions for l in loans.values())):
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
                shared = next(((pos, loan.shared) for pos, loan in loans.items() if loan.shared), None)
                layout = shared, tuple(sorted(shape.items()))
                if layout not in group:
                    block = child if not group else len(units) + len(proof.origins) + 1
                    if block != child:
                        proof.origins[block] = child
                    group[layout] = block
                    proof.entries[block] = site
                    if shared:
                        proof.shared[block] = shared
                    else:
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
                    if dest != child or shared:
                        label = f'{name}\0{dest}'
                        proof.method_names[caller][id(call)] = label, id(call.args[0]) if shared else None
                    proof.method_targets[caller, label] = name, dest
                    continue
                proof.edges[site] = call.name, call.args, tuple(args)
                if steps is not None:
                    proof.arms[origin, span][call.name] = steps
    for child, group in layouts.items():
        if len(group) == 1 and child not in proof.shared:
            proof.shapes[child] = dict(next(iter(group))[1])
    for site, rows in pending.items():
        if all(n not in wanted or n in proof.arms[site] for n, _ in rows):
            proof.envelopes[site] = tuple((n, sites[(*site, proof.targets[site + (n,)])][2] if n in wanted else r) for n, r in rows)
    return proof
