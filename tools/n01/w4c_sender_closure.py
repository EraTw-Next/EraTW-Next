"""4.981 W4C sender leaves, before frame relocation. No new wire or host capability."""
from dataclasses import fields, is_dataclass, replace

from . import terms as t
from .binary_pack import system_port
from .w3_batch_caps_funcs import CSV_HASH

MARK = ('ERB/口上・メッセージ関連/EVENT_MESSAGE_MARK.ERB', '4ba67647366fc6fb293576d26ee780302c6883f216526804a055020d0b0d75b4')
MISC = ('ERB/fromEN/MISC.ERB', 'a49ab9a582fc16a9574fd2984f2e5479dc5c7e080eace77ec3c30ec285e47b33')
RESET = ('ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB', '32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189')
POSTURE = ('ERB/fromEN/SEX_CONSTANTS.ERH', '7a1bfd9708a7e7f9e633406da4e73f06727514a961fbd15baf9e24601e7b2130')
EVENT = ('ERB/fromEN/TR_VARS.ERH', 'eaee7c861bacb6bf8ed8cf4e369b0c8239435014d19ced0ad2c5ab06fe365d4d')
POSE_SITES = {
    ('ERB/DLC/实用设置补丁/实用设置.ERB', '4c304a830000451fdf6d38f074e4989aed77be9d36931c2a8a894f4cd2955432'):
        {667: 'POSE_TO_COMNO', 696: 'POSE_A_TO_COMNO'},
    ('ERB/魔改内容/qol/qol_CLOTHES.ERB', 'a1c4c9255ba92d32562a570b4824b6b615d4039216186e21c8211416e6e141bd'):
        {504: 'POSE_TO_COMNO', 505: 'POSE_TO_COMNO'},
}
MARKS = {'mark_message': 4, 'mark_message_a': 20, 'mark_message_p': 114,
         'mark_message_s': 158, 'mark_message_r': 211}


def _id(source):
    return source.path, source.digest


def _visit(x, leaf):
    y = leaf(x)
    if y is not x:
        return y
    if is_dataclass(x):
        new = {f.name: v for f in fields(x) if (v := _visit(getattr(x, f.name), leaf)) is not getattr(x, f.name)}
        return replace(x, **new) if new else x
    if isinstance(x, tuple):
        items = tuple(_visit(v, leaf) for v in x)
        if all(a is b for a, b in zip(items, x)):
            return x
        if isinstance(x, t.BareActuals):
            return t.BareActuals(items, x.bare, x.indexed)
        return type(x)(*items) if hasattr(x, '_fields') else type(x)(items)
    return x


def _pose(x, name, symbols, manifest):
    # TRYCALLFORM keeps a Format; an @"..." image operand becomes text + TOSTR(cell).
    is_form = type(x) is t.Format
    if not is_form and not (type(x) is t.Builtin and x.name == 'TOSTR' and len(x.args) == 1):
        return x
    d = symbols.shared_decl(name)
    if not (d and d.name == name and d.kind == 'int' and not d.chara and d.second is d.third is None
            and d.size == 14 and d.const_values and len(d.const_values) == d.size and 0 <= d.source < len(manifest)
            and _id(manifest[d.source]) == POSTURE and name not in symbols.private
            and name not in symbols.macro_names and name not in symbols.constant_keys):
        return x
    column = symbols.names.get(('TEQUIP', '体位'))
    if not column or any(t._index_shadowed(k, symbols) for k in ('TEQUIP', 'TARGET', 'SPLIT_ITEM')):
        return x
    axis = t.Slot('TEQUIP', ('TARGET', column.number))
    cell = t.Slot(name, (t.Index(axis),))
    # Both graphics use string interpolation, just like TRYCALLFORM. SPLIT_ITEM
    # checks the signed bound; zero cells remain "0", not a missing TRY target.
    pieces = x.fragments if is_form else x.args
    if not any(type(f) is t.Slot and f == cell for f in pieces):
        return x
    value = t.Builtin('SPLIT_ITEM', (t.Literal('/'.join(map(str, d.const_values))), t.Literal('/'), axis, d.size))
    return t.Format(tuple(value if type(f) is t.Slot and f == cell else f for f in pieces)) if is_form else value


def _cevent(unit, inv):
    # Use the actual callee defaults, never manufacture a Boolean or implement
    # slash membership: SPLIT_CHECK_C uses E's STRCOUNT regex including NULL.
    decl = inv.symbols.shared_decl('cEvent')
    if not (decl and decl.name == 'cEvent' and decl.kind == 'str' and decl.chara and decl.size == 1
            and decl.second is decl.third is None and 0 <= decl.source < len(inv.manifest)
            and _id(inv.manifest[decl.source]) == EVENT and decl.line == 31):
        return unit
    candidates = [(s, u, err) for s, u, err in inv.units if u.name == 'split_check_c']
    if len(candidates) != 1:
        return unit
    src, callee, error = candidates[0]
    if (error or callee.issues or callee.author or not callee.method or callee.returns != 'int'
            or _id(src) != MISC or callee.header.line != 506 or len(callee.params) != 11
            or any(p.dest != t.Slot('ARGS', (i,)) for i, p in enumerate(callee.params))
            or any(p.default != t.Literal('NULL') for p in callee.params[3:])):
        return unit
    read = t.SharedTextSlot('cEvent', (t.Index(t.Slot('ARG', (0,))), 0))
    call = t.Method('split_check_c', (read, t.Literal('/'), t.Slot('ARGS', (0,))))
    default_args = tuple(p.default for p in callee.params[3:])
    return replace(unit, ops=tuple(o._replace(value=replace(call, args=call.args + default_args))
                   if o.kind == 'return-method' and o.at.line == 865 and o.value == call else o for o in unit.ops))


def reset_port(source, unit, *, public_system):
    """Only the original guarded reset transaction may request the existing host copy port."""
    if not (public_system and _id(source) == RESET and not unit.author and not unit.issues
            and unit.name == 'ca_reset_csv_slot' and unit.header.line == 2):
        return None
    kinds = tuple((o.kind, o.at.line) for o in unit.ops)
    if kinds != (('if', 6), ('return', 7), ('end', 6), ('if', 8), ('return', 9), ('end', 8),
                 ('store', 10), ('add-character', 11), ('copy-character', 12), ('delete-character', 13), ('return', 14)):
        return None
    tmp, dst, csv = (t.Slot(n, (0,)) for n in ('SOURCE_SLOT', 'CHARACTER', 'CSV_NO'))
    guard_csv, _, _, guard_tail, _, _, save, add, copy, drop, ok = unit.ops
    count = t.Slot('CHARANUM', ())
    minus_one = t.Expr('-', (count, 1))
    invalid = t.Expr('!', (t.Builtin('INRANGE', (dst, 1, minus_one)),))
    off = t.Expr('!', (t.Slot('CA_ENABLED', (0,)),))
    csv_guard = t.Expr('||', (t.Expr('||', (off, invalid)), t.Expr('!', (t.Builtin('EXISTCSV', (csv,)),))))
    if not (guard_csv.value == csv_guard and isinstance(guard_tail.value, t.Expr) and guard_tail.value.op == '||'
            and guard_tail.value.args[0] == t.Method('ca_entity_valid', (dst,))
            and guard_tail.value.args[1] == t.Expr('>=', (count, 300))  # DIM.ERH:212 人物数量上限
            and tuple(o.value for o in (unit.ops[1], unit.ops[4], ok)) == (0, 0, 1)
            and save.value == t.Store(tmp, count) and add.value == csv and copy.value == (tmp, dst)
            and drop.value == tmp and tuple(copy.at) == (12, 378, 410)):
        return None
    return system_port(copy)  # N01Loader owns master/tail/activation checks, CopyTo and rollback.


def prepare_sender(inv, source, unit, *, public_system):
    """Return pre-frame Unit and required existing bindings; leave all other ABIs unchanged.

    public_system is full_layout.system_unit's result, never derived from a naked source name.
    """
    key = _id(source)
    if key not in POSE_SITES and key not in (MISC, MARK, RESET):
        return unit, ()
    if not inv.linked or unit.author or unit.issues or not public_system:
        return unit, ()
    s = inv.symbols
    if not (s.native and s.game and s.engine_ordered and s.headers_known and s.macro_names is not None):
        return unit, ()
    if key == RESET and unit.name == 'ca_reset_csv_slot':
        if not reset_port(source, unit, public_system=public_system):
            raise ValueError('CAPABILITY_DENIED: unproved CSV reset transaction')
        return unit, ()  # The existing system-only, stack-scoped request pass collects the actual port.
    if key == MISC and unit.name == 'cevent' and unit.header.line == 855 and unit.method and unit.returns == 'int':
        return _cevent(unit, inv), ()
    if key in POSE_SITES:
        sites = POSE_SITES[key]
        ops = tuple(op._replace(value=_visit(op.value, lambda v: _pose(v, sites[op.at.line], s, inv.manifest)))
                    if op.at.line in sites else op for op in unit.ops)
        return replace(unit, ops=ops), ()
    if key == MARK and MARKS.get(unit.name) == unit.header.line:
        if (s.sum_sizes.get('M') != 200 or t._index_shadowed('M', s)
                or any(d.name.upper() == 'M' for d in unit.private)
                or sum(_id(src) == ('CSV/VariableSize.csv', CSV_HASH) for src in inv.manifest) != 1):
            return unit, ()
        cell, shared, grants = t.Slot('M', (1,)), t.Slot('w52.M', (1,)), set()
        def mark(v):
            if type(v) is t.Store and v.dest == cell:
                grants.update(('write.w52.M', 'w52.M'))
                return v._replace(dest=shared, value=_visit(v.value, mark))
            if type(v) is t.Slot and v == cell:
                grants.add('w52.M')
                return shared
            return v
        ops = tuple(op._replace(value=_visit(op.value, mark)) for op in unit.ops)
        return replace(unit, ops=ops), tuple(sorted(grants))
    return unit, ()
