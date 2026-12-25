"""Profile-bound 4.981 import adapters. None means leave the existing rejection in place."""
from dataclasses import replace
from hashlib import sha256

from . import terms as t
from .symbols import canonical_key

MARK = ('ERB/口上・メッセージ関連/EVENT_MESSAGE_MARK.ERB', '4ba67647366fc6fb293576d26ee780302c6883f216526804a055020d0b0d75b4')
MISC = ('ERB/fromEN/MISC.ERB', 'a49ab9a582fc16a9574fd2984f2e5479dc5c7e080eace77ec3c30ec285e47b33')
COMMON = ('ERB/COMMON.ERB', '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c')
RESET = ('ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB', '32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189')
MARK_UNITS = {'mark_message': 4, 'mark_message_a': 20, 'mark_message_p': 114, 'mark_message_s': 158, 'mark_message_r': 211}

def _game(s):
    return s.native and s.game and s.engine_ordered and s.headers_known and s.macro_names is not None

def diagnostic(d, src, original, *, purpose):
    """Keep the author's actual diagnostic. Only the receipt-bound import changes severity."""
    if (purpose == 'historical-import' and src.kind == 'erb' and src.path.startswith('ERB/')
            and src.path == d['path'] and src.digest and original.get(src.path) == src.digest
            and d['code'] == 'branch-shadowed'):
        return {**d, 'severity': 'warning'}
    return d

def rebound(original, values):
    """The existing binder rewrites every value (including None); lexical evidence is not re-inferred."""
    values = tuple(values)
    typ = type(original)
    if typ is t.BareActuals:
        return t.BareActuals(values, original.bare, original.indexed)
    if typ in (t.BareFirst, t.FormArgs):
        return typ(values)
    if typ is tuple: return values
    if hasattr(original, '_fields'):
        return typ(*values)
    if values == original: return original
    raise ValueError('SPEC_CONFLICT: unresolved private argument binding')

def compound(store):
    """E ArgumentBuilder 1001-1018: literal +/- uses PlusValue; the binary form reads then re-addresses."""
    if type(store) is not t.Store or store.operator == '=' or all(type(x) is int for x in store.dest.indices):
        return store
    if store.operator not in ('+=', '-=', '*=', '/=', '%=', '&=', '|=', '^=', '<<=', '>>='):
        return store
    if store.operator in ('+=', '-=') and (type(store.value) is int or
            type(store.value) is t.Expr and store.value.op in ('+', '-') and
            len(store.value.args) == 1 and type(store.value.args[0]) is int):
        val = store.value if type(store.value) is int else (-1 if store.value.op == '-' else 1) * store.value.args[0]
        if val < 0 and -val < 2**63:
            return store._replace(value=-val, operator='-=' if store.operator == '+=' else '+=')
        return store
    return t.Store(store.dest, t.Expr(store.operator[:-1], (store.dest, store.value)))

def builtin(name, args, s):
    """Invoked before the legacy argument filter; emits existing checked query / frame / E operators."""
    if not _game(s) or name not in s.builtins or t._index_shadowed(name, s) or not args:
        return None
    head = args[0]
    if name == 'VARSIZE' and type(head) is t.Literal and args[1:] in ((), (0,)):
        key = canonical_key(head.text)
        if key in s.macro_names or key in s.macros: return None
        if key in s.private:
            size = s.private[key]
            if isinstance(size, tuple): size = size[0]
            return size if type(size) is int and size > 0 else None
        if decl := s.shared_decl(head.text):
            # E GetLength(0) excludes the character selector (including CHARADATA).
            return decl.size if type(decl.size) is int and decl.size > 0 else None
        if key == 'LOCALS' and not t._index_shadowed(key, s):
            return s.local_sizes.get('#LOCALSSIZE') or s.sum_sizes.get(key)
        if key in ('TARGET', 'EXPLV') and not t._index_shadowed(key, s):
            return t.Builtin(name, args)  # live checked runtime token
    if name == 'CSVTALENT' and len(args) == 2 and type(head) is t.Slot and head.bank == 'NO':
        if (len(head.indices) == 1 and not t._index_shadowed('NO', s)
                and (type(args[1]) is int and 0 <= args[1] < 2**31 or t._talent_lookup(args[1], s))):
            return t.Builtin(name, args)  # template id, NOT the current character index
    if type(head) is not t.Slot or head.indices != (0,) or len(args) < 2 or t.is_text(args[1]):
        return None
    if name == 'MATCH' and len(args) == 2:
        decl = s.shared_decl(head.bank)
        if (decl and decl.kind == 'int' and not decl.chara and decl.second is decl.third is None
                and decl.const_values and 0 < len(decl.const_values) == decl.size <= 255):
            return t.Builtin('GROUPMATCH', (args[1], *decl.const_values))
    if name == 'FINDELEMENT':
        key = canonical_key(head.bank)
        if len(args) == 2 and key in s.private and s.private[key] is None and key not in s.private_text:
            return t.Builtin(name, args)  # the borrow's concrete extent is required by _frame_unit.query
        if (key == 'TARGET' and not t._index_shadowed(key, s) and len(args) == 4 and args[2] == 1
                and args[3] == t.Slot('CHARANUM', ()) and type(args[1]) is t.Method):
            end = args[3]
            ok = t.Expr('<=', (end, t.Builtin('query.VARSIZE.TARGET.0', ())))
            query = 'query.FINDELEMENT.TARGET.2'
            return t.Choice(ok, t.Builtin(query, (1, end, 0, args[1])),
                            t.Builtin(query, (1, end, 0, 0)))  # bad bounds actually go to E
    return None

def pose(bank, indices, s):
    """One TEQUIP read at the real target, using the resolved ERH contents, including unused zeroes."""
    if not _game(s) or bank not in ('POSE_TO_COMNO', 'POSE_A_TO_COMNO') or len(indices) != 1:
        return None
    idx = indices[0]
    if type(idx) is not t.Index or type(idx.value) is not t.Slot:
        return None
    axis = idx.value
    if axis.bank != 'TEQUIP' or len(axis.indices) != 2 or t._index_shadowed('TEQUIP', s):
        return None
    who, column = axis.indices
    col = s.names.get(('TEQUIP', '体位'))
    if (who not in ('TARGET', t.Index(t.Slot('TARGET', (0,)))) or t._index_shadowed('TARGET', s)
            or not col or col.number != column):
        return None
    table = s.shared_decl(bank)
    if (not table or table.kind != 'int' or table.chara or table.second is not None or table.third is not None
            or not table.const_values or table.size != len(table.const_values)):
        return None
    data = t.Literal('/'.join(map(str, table.const_values)))
    return t.Builtin('TOINT', (t.Builtin('SPLIT_ITEM', (data, t.Literal('/'), axis, table.size)),))

def method_policy(src, name, method_line, s, *, author):
    """Only the original CEVENT method may coexist with cEvent, its character string record."""
    if author or not _game(s) or (src.path, src.digest) != MISC or (name, method_line) != ('cevent', 858): return False
    rec = s.shared_decl('cEvent')
    return bool(rec and rec.name == 'cEvent' and rec.kind == 'str' and rec.chara and rec.size == 1
                and rec.second is None and rec.third is None and rec.const_strings is None
                and name in s.methods and name not in s.text_methods and 'split_check_c' in s.methods
                and 'CEVENT' not in s.macro_names and 'CEVENT' not in s.private)

def mark_cell(src, unit, slot, s, csv_digest):
    """Use the existing W3CF registered shared token, never manufacture a frame-local M."""
    from .w3_batch_caps_funcs import CSV_HASH
    if (not unit.author and _game(s) and (src.path, src.digest) == MARK and csv_digest == CSV_HASH
            and MARK_UNITS.get(unit.name) == unit.header.line and type(slot) is t.Slot
            and slot == t.Slot('M', (1,)) and s.sum_sizes.get('M') == 200
            and not t._index_shadowed('M', s) and not any(d.name.upper() == 'M' for d in unit.private)):
        return t.Slot('w52.M', (1,))
    return slot

def recover(src, unit, op, child_src, child):
    """Reuse the existing typed procedure tail path, preserving the child's RESULT and the caller return."""
    if ((src.path, src.digest) == (child_src.path, child_src.digest) == COMMON
            and not (unit.author or unit.method or child.author or child.method)
            and (unit.name, unit.header.line, child.name, child.header.line) == ('recover', 593, 'recover_base', 627)
            and op.kind == 'jump' and op.at.line == 602 and op.value.name == child.name
            and len(op.value.args) == len(child.params) == 5
            and tuple(t.is_text(a) for a in op.value.args) == tuple(t.is_text(p.dest) for p in child.params)
            == (False, False, False, False, True)):
        return op._replace(kind='form-jump')
    return op

def system_site(src, unit, at):
    if unit.author or unit.method: return None
    key = ((src.path,src.digest), unit.name, unit.header.line, tuple(at))
    if key == (RESET,'ca_reset_csv_slot',2,(12,378,410)): return 'reset'
    if key == (('ERB/ステータス表示関連/QOL_能力表示.ERB','8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc'),'qol_sort_list',272,(309,9722,9780)): return 'sort'
    return None

def prepare(root, groups, manifest, diags, s, original, *, purpose='historical-import'):
    """Profile assembly seam, after parse and before first-reject selection. Never edit a diagnostic or source in place."""
    from .compiler import lower
    if not _game(s) or purpose != 'historical-import': return groups, diags
    out, sources, fixed = dict(groups), {f.path: f for f in manifest}, False
    for path, units in groups.items():
        src = sources.get(path)
        if not src or src.kind != 'erb' or not src.digest or original.get(path) != src.digest: continue
        child = next((u for u in units if u.name == 'recover_base'), None) if path == COMMON[0] else None
        changed = []
        for u in units:
            if u.author:
                changed.append(u); continue
            if (u.issues and u.method and method_policy(src, u.name, u.method.line, s, author=False)
                    and any(i.code == 'method-policy' and i.at == u.method for i in u.issues)):
                data = (root / path).read_bytes()
                if sha256(data).hexdigest() == src.digest:
                    parsed = lower(data, author=False, aliases={}, source_path=path,
                                   symbols=replace(s, reserved=s.reserved - {'CEVENT'}))
                    better = next((v for v in parsed if v.header == u.header and v.name == u.name), None)
                    if better and not better.issues:
                        u, fixed = better, True
            ops = []
            for o in u.ops:
                if o.kind == 'store' and type(o.value) is t.Store:
                    v = compound(o.value)
                    if v is not o.value: o = o._replace(value=v)
                if child and u.name == 'recover':
                    o = recover(src, u, o, src, child)
                ops.append(o)
            changed.append(replace(u, ops=tuple(ops)) if tuple(ops) != u.ops else u)
        out[path] = tuple(changed)
    return out, [d for d in diags if not (fixed and d['path'] == MISC[0] and d['line'] == 858
                 and d['code'] == 'method-policy') and (d['path'] not in sources
                 or diagnostic(d, sources[d['path']], original, purpose=purpose) is d)]

def sender_arm(src, op, selected_book, child_src, unit, original, *, resolved_name):
    """A registered, selected-book arm only. A miss stays a TRY/CATCH, not a successful empty target."""
    from .kojo_relink import SENDER, SENDER_SHA, book
    if (not selected_book or book(child_src.path) != selected_book or not child_src.digest
            or original.get(child_src.path) != child_src.digest or unit.method or unit.name != resolved_name.casefold()):
        return None
    if (src.path, src.digest) == (SENDER, SENDER_SHA):
        if (op.at.line != 1244 or op.kind != 'try-catch-form-args' or not isinstance(op.value,t.FormCall)
                or selected_book[:2] != (49, '天空录觉') or unit.header.line != 79
                or unit.name != 'm_kojo_message_messagecheck_pri_general_k49'
                or child_src.digest != '39066786d54f539d4153e3ff123ce7e028715db78bda40cc97ca5dbf16c5754f'
                or op.value.args != (t.Slot('TCVAR', ('TARGET',20)),t.Literal('COUNTER'))): return None
        args = op.value.args
    elif ((src.path, src.digest) == ('ERB/DLC/实用设置补丁/实用设置.ERB','4c304a830000451fdf6d38f074e4989aed77be9d36931c2a8a894f4cd2955432')
          and op.kind == 'try-form' and op.at.line in (667,696)):
        name, sep, command = unit.name.rpartition(f'_message_com_k{selected_book[0]}_')
        allowed = ('0','60','61','65','67','68','79') if op.at.line == 667 else ('0','62','63','66','69','70')
        if not sep or not name.startswith('m_kojo') or command not in allowed: return None
        args = ()
    else: return None
    call = t.Call(unit.name, args)
    call.values_for(unit.params)
    return call
# EDGE_VERIFY: a selected arm is not evidence the whole sender is live or reachable in the current package.
# EDGE_VERIFY: compatibility execution requires the real scheduler activation, not a kojo-core grant.
