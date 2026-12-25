"""Wave 55 game-input seams. The editor, the seven core tags and D1 stay unchanged."""
from collections import defaultdict
from dataclasses import replace
from hashlib import sha256
from . import terms as t
from .symbols import canonical_key


MARK = 'ERB/口上・メッセージ関連/EVENT_MESSAGE_MARK.ERB'
MISC = 'ERB/fromEN/MISC.ERB'
RESET = 'ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB'
SORT = 'ERB/ステータス表示関連/QOL_能力表示.ERB'
COMMON = 'ERB/COMMON.ERB'
PINS = {MARK: '4ba67647366fc6fb293576d26ee780302c6883f216526804a055020d0b0d75b4',
        MISC: 'a49ab9a582fc16a9574fd2984f2e5479dc5c7e080eace77ec3c30ec285e47b33',
        RESET: '32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189',
        SORT: '8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc', COMMON: '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c'}

def game(s):
    return s and s.native and s.game and s.engine_ordered and s.headers_known and s.macro_names is not None

def rewritten_actuals(original, items):
    if type(original) is t.BareActuals:
        return t.BareActuals(items, original.bare, original.indexed)
    if type(original) in (t.BareFirst, t.FormArgs, tuple):
        return type(original)(items)
    if items == original:
        return original
    raise ValueError('SPEC_CONFLICT: unresolved private argument binding')

def pose(bank, subs, symbols):
    key = canonical_key(bank)
    if (not game(symbols) or key not in ('POSE_TO_COMNO', 'POSE_A_TO_COMNO') or len(subs) != 1
            or type(subs[0]) is not t.Index or key in symbols.macro_names or key in symbols.private):
        return None
    axis = subs[0].value
    column = symbols.names.get(('TEQUIP', '体位'))
    decl = symbols.shared_decl(bank)
    if not (column and decl and decl.kind == 'int' and not decl.chara and decl.second is None
            and decl.third is None and decl.size == 14 and decl.const_values and len(decl.const_values) == 14
            and not any(t._index_shadowed(k, symbols) for k in ('TEQUIP', 'TARGET'))
            and type(axis) is t.Slot and axis.bank == 'TEQUIP'
            and axis.indices in (('TARGET', column.number), (t.Index(t.Slot('TARGET', (0,))), column.number))):
        return None
    return t.Builtin('TOINT', (t.Builtin('SPLIT_ITEM', (t.Literal('/'.join(map(str, decl.const_values))),
                                                        t.Literal('/'), axis, decl.size)),))

def builtin(name, args, s):
    if not game(s) or t._index_shadowed(name, s) or not args:
        return None
    head, *rest = args
    if name == 'VARSIZE' and type(head) is t.Literal and rest in ([], [0]):
        bank = canonical_key(head.text)
        if bank in s.macro_names or bank in s.constant_keys:
            return None
        if bank in s.private:
            size = s.private[bank]
            if isinstance(size, tuple):
                size = size[0]
            return size if type(size) is int and size > 0 else None
        if (d := s.shared_decl(head.text)) is not None:
            return d.size
        if bank in ('LOCAL', 'LOCALS'):
            return s.local_sizes.get(bank, s.sum_sizes.get(bank))
        if (bank in s.sum_sizes or bank in ('EXPLV', 'TARGET')) and not t._index_shadowed(bank, s):
            return t.Builtin('VARSIZE', args)
    if (name == 'CSVTALENT' and len(rest) == 1 and type(head) is t.Slot and head.bank == 'NO'
            and not t._index_shadowed('NO', s) and len(head.indices) == 1 and t.stable_index(head)
            and (type(rest[0]) is int or t._talent_lookup(rest[0], s))):
        return t.Builtin(name, args)
    if not isinstance(head, t.Slot) or not rest or any(t.is_text(a) for a in args):
        return None
    if (name == 'MATCH' and len(rest) == 1 and head.indices == (0,) and (d := s.shared_decl(head.bank))
            and not d.chara and d.second is None and d.const_values and 0 < d.size == len(d.const_values) <= 255):
        return t.Builtin('GROUPMATCH', (rest[0], *d.const_values))
    if name == 'FINDELEMENT' and head.indices == (0,):
        if len(rest) == 1 and s.private.get(canonical_key(head.bank), -1) is None:
            # The existing frame.range checks bounds BEFORE frame.find evaluates the needle.
            return t.Builtin(name, args)
        if (head.bank == 'TARGET' and not t._index_shadowed('TARGET', s)
                and len(rest) == 3 and rest[1:] == [1, t.Slot('CHARANUM', ())]
                and type(rest[0]) is t.Method and rest[0].name == 'dokudim_real_target' and not rest[0].args):
            end = rest[2]
            wire = 'query.FINDELEMENT.TARGET.2'
            # An empty range performs E's head and upper-bound validation without reading any cell.
            # Its native -1 yields start=1. Both bound reads precede the single ordered needle call.
            start = t.Expr('+', (2, t.Builtin(wire, (end, end, 0, 0))))
            return t.Builtin(wire, (start, end, 0, rest[0]))
    return None

def term_readers(resolve, existing):
    def read(token, parts, symbols, string, **kw):
        found = pose(token, parts, symbols) if not string and 'price_field' in kw else None
        return resolve(token, parts, symbols, string, **kw) if found is None else found

    def call(name, args, symbols):
        found = builtin(name, args, symbols)
        return existing(name, args, symbols) if found is None else found
    return read, call

def blocks(diagnostic, *, historical_erb):
    return not (historical_erb and diagnostic['code'] == 'branch-shadowed'
                and diagnostic['path'].lower().endswith('.erb'))

def sources(root, manifest, groups, diagnostics, symbols, *, historical_root):
    """For the full, read-only game inventory only. Keep the original report, including warnings."""
    from .compiler import lower
    by_path = {src.path: src for src in manifest}
    historical = game(symbols) and root.resolve() == historical_root.resolve()
    src = by_path.get(MISC)
    admitted = False
    if (historical and src and src.digest == PINS[MISC] and MISC in groups and 'cevent' in symbols.methods
            and 'cevent' not in symbols.text_methods and 'CEVENT' not in symbols.macro_names
            and 'CEVENT' not in symbols.constant_keys and (bank := symbols.shared_decl('cEvent'))
            and bank.kind == 'str' and bank.chara):
        raw = (root / MISC).read_bytes()
        if sha256(raw).hexdigest() != src.digest:
            raise ValueError('WRITE_CONFLICT: ' + MISC)
        # Only this declaration loses the variable's self-reservation. Preserve byte/line coordinates.
        physical = raw.splitlines(keepends=True)
        prefix = b''.join(bytes(32 if c not in (10, 13) else c for c in line) for line in physical[:854])
        (unit,) = lower(prefix + b''.join(physical[854:865]), author=False, aliases={}, source_path=MISC,
                        symbols=replace(symbols, reserved=symbols.reserved - {'CEVENT'}))
        admitted = not unit.issues and unit.name == 'cevent' and unit.returns == 'int' and unit.method
        if admitted:
            groups = {**groups, MISC: tuple(unit if u.header.line == 855 and u.name == 'cevent' else u for u in groups[MISC])}
    problems = defaultdict(dict)
    for d in diagnostics:
        src = by_path.get(d['path'])
        if admitted and (d['path'], d['line'], d['code']) == (MISC, 858, 'method-policy'):
            continue
        if blocks(d, historical_erb=historical and src and src.kind == 'erb'):
            problems[d['path']].setdefault(d['line'], d['code'])
    return groups, problems

def native_ops(target, targets, inventory=None):
    """After frame allocation: no source LOCAL can address the fresh compiler temporary."""
    from .binary_pack import _private_terms
    from .compiler import Op
    u = target.unit
    if u.author:
        return u.ops
    extra = None
    ops = []
    for op in u.ops:
        v = op.value
        if (op.kind == 'store' and type(v) is t.Store and v.operator in ('+=','-=') and type(v.value) is t.Expr
                and v.value.op in ('+','-') and len(v.value.args) == 1 and type(v.value.args[0]) is int):
            v = v._replace(value=v.value.args[0] * (-1 if v.value.op == '-' else 1))
            op = op._replace(kind='character-update', value=v)
        if (op.kind == 'store' and type(v) is t.Store and v.operator != '='
                and any(type(i) is not int for i in v.dest.indices)
                and not (v.operator in ('+=', '-=') and type(v.value) is int)):
            # E ReduceBinaryTerm: read original cell, then RHS (possibly mutates index), THEN resolve write.
            if extra is None:
                used = [x.indices[0] for x in _private_terms((u.params, tuple(o.value for o in u.ops)))
                        if isinstance(x, t.Slot) and x.bank == 'LOCAL' and len(x.indices) == 1 and type(x.indices[0]) is int]
                extra = t.Slot('LOCAL', (max(used, default=-1) + 1,))
            ops.append(Op('store', t.Store(extra, t.Expr(v.operator[:-1], (v.dest, v.value))), op.at))
            op = op._replace(value=t.Store(v.dest, extra))
        elif (op.kind == 'jump' and u.name == 'recover' and u.source_name == 'RECOVER' and u.header.line == 593
              and op.at.line == 602 and isinstance(v, t.Call) and v.name.casefold() == 'recover_base'
              and (child := targets.get('recover_base')) and not u.method and not child.unit.method
              and not child.unit.author and child.unit.source_name == 'RECOVER_BASE' and child.unit.header.line == 627
              and inventory and all((src := inventory.units[x.block-1][0]).path == COMMON and src.digest == PINS[COMMON]
                                    for x in (target, child))
              and target.result == child.result == 1 and target.parameters == (1, 1, 2, 2)
              and child.parameters == (1, 1, 1, 1, 2) and len(v.args) == 5
              and op.exact_target in (None, child.unit.source_name)):
            op = op._replace(kind='form-jump')  # Existing CoreCall + forwarding Return; no RESULT rewrite.
        ops.append(op)
    return tuple(ops)

def compat_site(src, unit, line, *, system_compat):
    if system_compat and src.kind == 'erb' and PINS.get(src.path) == src.digest and not unit.author and not unit.method:
        return {(RESET,'CA_RESET_CSV_SLOT',2): {12:'COPYCHARA'},
                (SORT,'QOL_SORT_LIST',272): {300:'EXISTVAR',302:'GETVAR',309:'ARRAYMSORTEX'}}.get(
                    (src.path,unit.source_name,unit.header.line),{}).get(line)

def link_mark(inventory, targets, bindings):
    from .binary_pack import _private_terms
    from .w3_batch_caps_funcs import link_batch
    names = {'MARK_MESSAGE', 'MARK_MESSAGE_A', 'MARK_MESSAGE_P', 'MARK_MESSAGE_S', 'MARK_MESSAGE_R'}
    def mark(block, target):
        src, original, _ = inventory.units[block - 1]
        return ((src.path, src.digest, src.kind) == (MARK, PINS[MARK], 'erb') and not original.author
                and original.source_name in names and all(v.indices == (1,) for op in target.unit.ops
                    for v in _private_terms(op.value) if isinstance(v, t.Slot) and v.bank == 'M'))
    return link_batch(inventory, {b: t for b, t in targets.items() if mark(b,t)}, bindings)

def counter_target(src, line, rendered, selected_scope, inventory, live):
    """The :1244 TRY/CATCH arm, not the shared caller's lexical book or a same-named outsider."""
    from .kojo_relink import SENDER, SENDER_SHA
    if ((src.path, src.digest, line) != (SENDER, SENDER_SHA, 1244) or not inventory.linked
            or not selected_scope or len(selected_scope) != 3 or type(selected_scope[0]) is not int
            or not rendered.casefold().endswith(f'_message_messagecheck_pri_general_k{selected_scope[0]}')):
        return None
    hits = [block for block, target in live.items()
            if target.unit.source_name.casefold() == rendered.casefold() and not target.unit.method
            and target.parameters == (1, 2) and inventory.scopes.get((inventory.units[block-1][0].path,
                target.unit.header.line)) == selected_scope]
    if len(hits) > 1:
        raise ValueError('SPEC_CONFLICT: ambiguous active author')
    return hits[0] if hits else None

# EDGE_VERIFY: QOL_SORT_LIST and CSV reset require the original, admitted system frame (not a core port).
# EDGE_VERIFY: :667/:696 keep their scoped TRY; a proved lookup does not prove every computed FORM arm.
