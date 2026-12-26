"""Wave64: bind named matrix axes, immutable lookups and fixed-owner array operations."""
from dataclasses import replace

from .compiler import Op, Private, PrivateText
from .kojo_core import _AxisTest
from .symbols import canonical_key
from .terms import (Builtin, Choice, CopyArray, Counted, Expr, Index, Literal, SharedTextSlot,
                    Slot, SplitText, Fill, arguments, expression, is_text, stable_index)


def native(sym):
    return (sym and sym.native and sym.game and sym.engine_ordered and sym.headers_known
            and sym.macro_names is not None and not sym.author_source)


def spell_axis(sym, path, stem, raw):
    """batch.game_symbols: before the existing @2 branch. Use the real two CSVs."""
    if not native(sym) or stem not in ('M_SPELL@1', 'M_SPELL@2') or path != f'CSV/{stem}.csv':
        return False
    from .binary_pack import _ERH
    decl = sym.shared_decl('M_SPELL')
    if not decl or replace(decl, source=-1) != _ERH.get('erh.M_SPELL'):
        return False
    sym.game_columns(path, raw, replace(decl, name=stem, size=(decl.size, decl.second)[int(stem[-1])-1],
                                        second=None))
    return True


def syntax(key, arg, sym, at):
    """Additional native spellings; never parse an array identity from live text."""
    if not native(sym) or key not in ('ARRAYSHIFT', 'ARRAYCOPY', 'VARSET') or key in (
            sym.private.keys() | sym.reserved | sym.macro_names) or key.casefold() in sym.methods or sym.has_shared(key):
        return None
    from .compiler import _write_slot
    fields = arguments(',' + arg)
    if key == 'VARSET':
        if len(fields) != 1:
            return None
        parts = fields[0].split(':')
        if len(parts) != 3 or parts[-1] != '0':
            return None
        name, row, _ = parts
        d = sym.shared_decl(name)
        from .binary_pack import _ERH, _FILLS
        wire = 'erh.' + name
        if (not d or replace(d, source=-1) != _ERH.get(wire) or 'fill.0.' + wire not in _FILLS
                or d.chara or d.third is not None or d.second is None or d.kind not in ('int', 'str')
                or not (row == '0' or sym.private.get(canonical_key(row)) == 1 and row.isidentifier()
                        and canonical_key(row) not in sym.private_text)):
            return None
        # For 2-D non-character tokens SetValueAll fills the entire matrix. A literal
        # or proved private I64 scalar head has no effects; never erase a computed row.
        return Op('fill', Fill(name, Literal('') if d.kind == 'str' else 0), at)
    if key == 'ARRAYCOPY':
        # DIM.ERH:489: literal CONST text, not a normal variable-name expression.
        if tuple(fields) != ('OPR_目标', '"TARGET_LIST"'):
            return None
        d = sym.shared_decl('OPR_目标')
        if (not d or d.kind != 'str' or d.chara or d.size != 1 or d.const_strings != ('TARGET',)
                or sym.has_shared('TARGET') or 'TARGET' in sym.private or 'TARGET' in sym.macro_names
                or type(sym.private.get('TARGET_LIST')) is not int or 'TARGET_LIST' in sym.private_text
                or 'TARGET_LIST' in sym.const_int):
            return None
        return Op('copy-array', CopyArray('TARGET', 'TARGET_LIST'), at)
    if len(fields) != 4 or fields[1] != '-1' or fields[2] not in ('0', '""'):
        return None
    name = fields[0]
    if not name.isidentifier():
        return None
    is_str = fields[2] == '""'
    local = canonical_key(name)
    shared = sym.shared_decl(name)
    if shared:
        from .binary_pack import _bulk_signature
        if (not _bulk_signature('bulk.shift1.' + name) or shared.kind != ('str' if is_str else 'int')
                or shared.chara or shared.second is not None):
            return None
    elif local not in sym.private or local in sym.const_text | sym.const_int or is_str != (local in sym.private_text):
        return None
    head = _write_slot(name, sym, string=is_str)
    start = expression(fields[3], sym)
    if head.indices != (0,) or is_text(start):
        return None
    return Op('array-shift', (head, -1, Literal('') if is_str else 0, start), at)


def const_operand(value, declarations, rewrite, fresh, checked_erh=None):
    """In _frame_unit.rewrite, before generic slot/builtin handling. No access to write grants."""
    find = type(value) is Builtin and value.name == 'FINDELEMENT' and len(value.args) == 2
    head = value.args[0] if find else value
    if not isinstance(head, Slot) or len(head.indices) != 1:
        return None
    if (find and type(head) is SharedTextSlot and head == SharedTextSlot('SORT_TARGET', (0,))
            and head.bank not in declarations and checked_erh and checked_erh('erh.SORT_TARGET')
            and type(value.args[1]) is SharedTextSlot and value.args[1].bank == 'COLUMN_NAME'
            and 'COLUMN_NAME' not in declarations and checked_erh('erh.COLUMN_NAME')):
        return Builtin('bulk.FINDELEMENT0.SORT_TARGET', (rewrite(value.args[1]),))
    d, shape, text = declarations.get(canonical_key(head.bank), (None, (), False))
    if (type(d) not in (Private, PrivateText) or not d.const or len(shape) != 1 or is_text(head) != text
            or type(d.size) is not int or not 1 <= d.size <= 1000 or len(d.initial) > d.size):
        return None
    cells = d.initial + (('' if text else 0),) * (d.size - len(d.initial))
    if not find:
        axis, = head.indices
        if text or d.size <= 64 or not isinstance(axis, (str, Index)):
            return None
        x = rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value)
        if is_text(x):
            return None
        # Signed decimal literals are lossless; SPLIT_ITEM checks the logical bound before selection.
        return Builtin('TOINT', (Builtin('SPLIT_ITEM', (Literal('/'.join(map(str, cells))),
                                                       Literal('/'), x, len(cells))),))
    if head.indices != (0,) or is_text(value.args[1]) != text:
        return None
    needle = value.args[1]
    if text:
        # Plain alphanumeric patterns only: ordinal substring equals E's unanchored .NET regex.
        if type(needle) is Literal and needle.text.isalnum():
            return next((i for i, s in enumerate(cells) if needle.text in s), -1)
        return None
    if type(needle) is int:
        return cells.index(needle) if needle in cells else -1
    first = {}
    for i, n in enumerate(cells):
        first.setdefault(n, i)
    keys = sorted(first)
    temp = fresh()
    def tree(lo, hi):
        if hi - lo == 1:
            n = keys[lo]
            return Choice(Expr('==', (temp, n)), first[n], -1)
        mid = (lo + hi) // 2
        return Choice(Expr('<', (temp, keys[mid])), tree(lo, mid), tree(mid, hi))
    result = tree(0, len(keys))
    return Choice(_AxisTest(rewrite(needle), temp, result.test), result.yes, result.no)


def emit(op, *, sym, defaults, declarations, hosted, vector, checked_erh, rewrite, save, fresh, put, ops):
    """_frame_unit op loop, native system units only. No package-originated grants."""
    if not native(sym) or defaults is None:
        return False
    from .binary_pack import _ERH, _WRITABLE, _private_selector
    v = op.value
    def private(name):
        return canonical_key(name) in declarations
    if op.kind == 'array-shift' and len(v) == 4:
        head, delta, fill, start = v
        key = canonical_key(head.bank)
        if key not in hosted or key not in declarations or head.indices != (0,) or delta != -1 or is_text(start):
            return False
        bank, number, shape = hosted[key]
        if len(shape) != 1 or not 1 <= shape[0] <= 1000 or fill != (Literal('') if bank.endswith('.s') else 0):
            return False
        # SHIFT faults even for strings at start == length; REMOVE allows that case, so check first.
        checked = _private_selector(Expr('&', (rewrite(start), 0xffffffff)), shape[0])
        ops.append(Op(bank + '.remove', (number, shape[0], Builtin('TOINT', (checked,)), 1), op.at))
        return True
    if op.kind == 'swap-int' and len(v) == 2 and all(type(x) is Slot and len(x.indices) == 1 for x in v):
        name = v[0].bank
        wire = 'erh.' + name
        d = _ERH.get(wire)
        if (v[1].bank != name or private(name) or not d or d.chara or d.second is not None or d.kind != 'int'
                or wire not in _WRITABLE or not checked_erh or not checked_erh(wire)
                or not all(stable_index(x) for x in v)):
            return False
        # Match _frame_unit: an existing writable game bank has one wire,
        # even when its declaration was authenticated via its ERH record.
        if name in _WRITABLE:
            if not checked_erh(name):
                return False
            wire = name
        pair = []
        for x in v:
            axis, = x.indices
            if type(axis) is not int:
                axis = Index(save(rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value)))
            pair.append(Slot(wire, (axis,)))
        left, right = pair
        a, b = save(left), save(right)
        put(left, b)
        put(right, a)
        return True
    if isinstance(v, CopyArray):
        if not private(v.dest) and not (v.dest == 'RESULTS' and defaults.get('RESULTS') == 200
                                        and not sym.has_shared('RESULTS') and v.source == 'RESULTS_TASTE'):
            return False  # Scalar write rights are not whole-array rights.
        if private(v.source) and v.dest != 'RESULTS':
            return False
        if private(v.source):
            src = vector(v.source)
        elif v.source == 'TARGET' and not sym.has_shared('TARGET') and not private('TARGET') and defaults.get('TARGET') == 300:
            src = tuple(Slot('TARGET', (i,)) for i in range(300))
        else:
            d = sym.shared_decl(v.source)
            if not d or d.chara or d.second is not None or not 1 <= d.size <= 1000:
                return False
            if d.const_strings is not None and d.kind == 'str' and len(d.const_strings) == d.size:
                src = tuple(map(Literal, d.const_strings))
            else:
                wire = 'erh.' + d.name
                if wire not in _ERH or not checked_erh or not checked_erh(wire):
                    return False
                if d.name in _WRITABLE:
                    if not checked_erh(d.name):
                        return False
                    wire = d.name
                slot = SharedTextSlot if d.kind == 'str' else Slot
                src = tuple(slot(wire, (i,)) for i in range(d.size))
        dst = vector(v.dest) if private(v.dest) else tuple(Slot('RESULTS', (i,)) for i in range(200))
        if is_text(src[0]) != is_text(dst[0]):
            raise ValueError('SPEC_CONFLICT: ARRAYCOPY element type')
        for dest, item in zip(dst, src):
            put(dest, item)
        return True
    if (type(v) is SplitText and v.dest == 'RESULTS'
            and not any(private(n) or sym.has_shared(n) or n in sym.macro_names for n in ('RESULT', 'RESULTS'))
            and defaults.get('RESULTS') == 200 and v.count is None and is_text(v.text)
            and type(v.delimiter) is Literal and v.delimiter.text):
        text = save(rewrite(v.text))
        count, i = fresh(), fresh()
        ops.append(Op('host.split_count', (text, v.delimiter, 200, count), op.at))
        put(Slot('RESULT', (0,)), count)
        # Fixed RESULTS owner; only the compiler's private induction variable can select [0,200).
        stop = Choice(Expr('<', (count, 200)), count, 200)
        ops.append(Op('for', Counted(i, 0, stop, 1), op.at))
        put(Slot('RESULTS', (Index(i),)), Builtin('SPLIT_ITEM', (text, v.delimiter, i, 200)))
        ops.append(Op('next', None, op.at))
        return True
    return False
