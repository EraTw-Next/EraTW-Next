"""Wave64: bind named matrix axes, immutable lookups and fixed-owner array operations."""
from dataclasses import replace

from .compiler import Op, Private, PrivateText
from .kojo_core import WIDE_LAYOUTS, _AxisTest
from .symbols import canonical_key
from .terms import (Builtin, Choice, CopyArray, Counted, Expr, Index, Literal, SharedTextSlot,
                    Slot, SplitText, Fill, arguments, expression, is_text, stable_index)


def bounded_disposal(ops, i, checked_erh, symbols, declarations):
    """Prove the ID read at the head of a counted clear loop."""
    from .binary_pack import _ERH
    from .terms import Format, Store, TextStore, _index_shadowed
    from .w3_boot22_io_gfx import SPRITE
    gid = ops[i].value
    if not (i and checked_erh and type(gid) is Slot and len(gid.indices) == 2 and ops[i-1].kind == 'for'):
        return False
    row, col = gid.indices
    loop = ops[i-1].value
    if not (loop.step == 1 and type(loop.start) is type(loop.limit) is int and 0 <= loop.start < loop.limit):
        return False
    if gid.bank == 'CFLAG':
        # The guard checks the live character and drawing mode. Between it
        # and the loop only pinned sprite releases may write RESULT.
        def scalar(cell):
            return (type(cell) is Slot and cell.indices == (0,) and
                    type(declarations.get(canonical_key(cell.bank), (None,))[0]) is Private)

        if (type(row) is not Index or not scalar(row.value) or not scalar(loop.counter)
                or canonical_key(row.value.bank) == canonical_key(loop.counter.bank)
                or type(col) is not Index or type(col.value) is not Expr or col.value.op != '+'
                or len(col.value.args) != 2 or col.value.args[1] != loop.counter
                or any(_index_shadowed(n, symbols) for n in ('CFLAG', 'GCREATED', 'RESULT'))):
            return False
        start = col.value.args[0]
        if type(start) is not int or not 0 <= start < start + loop.limit <= symbols.sum_sizes.get('CFLAG', 0):
            return False
        first = Slot('CFLAG', (row, start))
        guard = Expr('&&', (Expr('!=', (first, 0)), Builtin('GCREATED', (first,))))
        j = i - 2
        while j >= 0 and ops[j].kind == 'store':
            store = ops[j].value
            if (store.dest != Slot('RESULT', (0,)) or store.operator != '=' or type(store.value) is not Builtin
                    or not store.value.name.startswith(SPRITE + '.') or len(store.value.args) != 1
                    or type(store.value.args[0]) is not Format
                    or not all(type(x) is str or x == row.value for x in store.value.args[0].fragments)):
                return False
            j -= 1
        return (j >= 0 and ops[j][:2] == ('if', guard) and i + 3 < len(ops)
                and ops[i+1][:2] == ('store', Store(gid, 0)) and ops[i+2].kind == 'next' and ops[i+3].kind == 'end')
    bank = 'erh.' + gid.bank
    field = _ERH.get(bank)
    if not (field and field.kind == 'int' and not field.chara and field.second and field.third is None
            and type(row) is int and 0 <= row < field.size and col == Index(Slot('COUNT', (0,)))
            and loop.counter == col.value and loop.limit <= field.second and checked_erh(bank)
            and not _index_shadowed('COUNT', symbols)):
        return False
    # No other entry, callback or counter mutation before the back edge.
    for j in range(i+1, len(ops)):
        op = ops[j]
        if op.kind == 'next':
            return True
        if not (op.kind in ('store', 'text-store') and isinstance(op.value, (Store, TextStore))
                and op.value.dest.indices == gid.indices and type(op.value.value) in (int, str)
                and getattr(op.value, 'operator', '=') == '='):
            return False
    return False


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
    if len(fields) != 4 or fields[1] != '-1':
        return None
    name = fields[0]
    if not name.isidentifier():
        return None
    is_str = fields[2] == '""'
    local = canonical_key(name)
    shared = sym.shared_decl(name)
    if not is_str and fields[2] != '0':
        # E checks the signed start before reading fill. Only another literal
        # spelling of zero can take this path, never a computed fill or a REF.
        from .binary_pack import _ERH_HEADERS, _GAME_STATE
        from .w3_boot22_io_gfx import _list_decl
        if (not fields[2].startswith(('0x', '0X')) or name not in _GAME_STATE
                or _ERH_HEADERS.get('erh.' + name) != _ERH_HEADERS.get('erh.LIST_COLOR')
                or not _list_decl(sym, name) or shared.save or shared.global_save
                or expression(fields[2], sym) != 0):
            return None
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


def list_find(value, declarations, rewrite, checked_erh):
    """Use the frame regex engine: E checks the length of the *first* match."""
    from .binary_pack import _ERH
    from .kojo_core import _FindSnapshot
    from .terms import TextStore
    head, needle, *bounds = value.args
    banks = ('SORT_TARGET', 'FILTER_TARGET', 'C_FILTEROPR_PRESET')
    if (type(head) is not SharedTextSlot or head.bank not in banks or head.indices != (0,)
            or not is_text(needle) or not stable_index(needle)):
        return None
    if head.bank == 'C_FILTEROPR_PRESET':
        d, shape, _ = declarations.get(head.bank, (None, (), False))
        if bounds or type(d) is not PrivateText or not d.const or shape != (len(d.initial),):
            return None
        cells = tuple(map(Literal, d.initial))
    else:
        wire = 'erh.' + head.bank
        if (bounds != [0, None, 1] or head.bank in declarations or not checked_erh
                or wire not in _ERH or not checked_erh(wire)):
            return None
        cells = tuple(SharedTextSlot(wire, (i,)) for i in range(_ERH[wire].size))
    # After all declared frame IDs, below the reserved card loan. Each
    # expression repopulates its own activation, including both axes of SET.
    number, size = len(declarations) + 3 + banks.index(head.bank), len(cells)
    if number >= 512 or not 1 <= size <= 1000:
        return None
    writes = tuple(TextStore(SharedTextSlot('frame.d.s', (number, size, i)), cell)
                   for i, cell in enumerate(cells))
    span = Builtin('frame.d.s.range', (number, size, 0, size, int(bool(bounds)), 0))
    return _FindSnapshot(writes, Builtin('frame.d.s.find', (number, size, span, rewrite(needle))))


def const_cell(cells, text, axis):
    """One checked lookup, including when the index itself is effectful."""
    if type(axis) is int:
        if 0 <= axis < len(cells):
            return Literal(cells[axis]) if text else cells[axis]
    elif not is_text(axis):
        # SPLIT_ITEM is ordinal. A single absent character cannot overlap a
        # cell boundary, even with empty cells or repeated punctuation.
        separator = '/'
        if text and any(separator in s for s in cells):
            used = set().union(*cells)
            separator = next((c for c in map(chr, range(33, 0xd800)) if c not in used), None)
            if separator is None:
                raise ValueError('SPEC_CONFLICT: no lossless CONST separator')
        data = separator.join(cells if text else map(str, cells))
        item = Builtin('SPLIT_ITEM', (Literal(data), Literal(separator), axis, len(cells)))
        return item if text else Builtin('TOINT', (item,))
    raise ValueError('SPEC_CONFLICT: unsupported CONST selector')


def const_operand(value, declarations, rewrite, fresh, checked_erh=None, symbols=None):
    """In _frame_unit.rewrite, before generic slot/builtin handling. No access to write grants."""
    find = type(value) is Builtin and value.name == 'FINDELEMENT' and 2 <= len(value.args) <= 5
    head = value.args[0] if find else value
    if not isinstance(head, Slot) or len(head.indices) != 1:
        return None
    if (find and len(value.args) == 2 and type(head) is SharedTextSlot and head == SharedTextSlot('SORT_TARGET', (0,))
            and head.bank not in declarations and checked_erh and checked_erh('erh.SORT_TARGET')
            and type(value.args[1]) is SharedTextSlot and value.args[1].bank == 'COLUMN_NAME'
            and 'COLUMN_NAME' not in declarations and checked_erh('erh.COLUMN_NAME')):
        return Builtin('bulk.FINDELEMENT0.SORT_TARGET', (rewrite(value.args[1]),))
    d, shape, text = declarations.get(canonical_key(head.bank), (None, (), False))
    if (type(d) in (Private, PrivateText) and d.const and len(shape) == 1 and is_text(head) == text
            and type(d.size) is int and 1 <= d.size <= 1000 and len(d.initial) <= d.size):
        cells = d.initial + (('' if text else 0),) * (d.size - len(d.initial))
    elif (find and d is None and native(symbols) and type(head) is SharedTextSlot
            and (table := symbols.shared_decl(head.bank)) and table.kind == 'str' and not table.chara
            and table.second is None and table.third is None and table.const_strings
            and table.size == len(table.const_strings)):
        cells, text = table.const_strings, True
    else:
        return None
    if not find:
        axis, = head.indices
        if text or d.size <= 64 or not isinstance(axis, (str, Index)):
            return None
        x = rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value)
        if is_text(x):
            return None
        return const_cell(cells, False, x)
    if head.indices != (0,) or is_text(value.args[1]) != text:
        return None
    needle, *bounds = value.args[1:]
    if text:
        # Without regex operators the first match has the literal's length.
        # Keep the last legal start (size) and let const_cell check the
        # signed index once. No transient copy of the table in a private frame.
        if type(needle) is not Literal or any(c in r'\.^$|?*+()[]{}' for c in needle.text):
            return None
        start, end, exact = (bounds[i] if i < len(bounds) and bounds[i] is not None else default
                             for i, default in enumerate((0, len(cells), 0)))
        if type(end) is not int or not 0 <= end <= len(cells) or type(exact) is not int:
            return None
        first = [-1] * (len(cells) + 1)
        for i in reversed(range(end)):
            match = needle.text == cells[i] if exact else needle.text in cells[i]
            first[i] = i if match else first[i + 1]
        return const_cell(first, False, rewrite(start))
    if bounds:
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


def swap_cells(left, right, save, put):
    """Both addresses are fixed. Check both reads before changing either cell."""
    a, b = save(left), save(right)
    put(left, b)
    put(right, a)


def emit(op, *, sym, defaults, declarations, hosted, vector, checked_erh, rewrite, save, fresh, put, ops):
    """_frame_unit op loop, native system units only. No package-originated grants."""
    if not native(sym) or defaults is None:
        return False
    from .binary_pack import _ERH, _WRITABLE, _private_selector
    from .terms import _index_shadowed
    v = op.value
    def private(name):
        return canonical_key(name) in declarations

    def shared_vector(name, kind):
        wire = 'erh.' + name
        d = _ERH.get(wire)
        if (not d or d.kind != kind or d.chara or d.second is not None or d.third is not None
                or d.const_values is not None or d.const_strings is not None
                or private(name) or _index_shadowed(name, sym, shared=True)
                or wire not in _WRITABLE or not checked_erh or not checked_erh(wire)):
            return None
        # Existing game banks have one wire, including for their ERH declarations.
        if name in _WRITABLE:
            if not checked_erh(name):
                return None
            wire = name
        return wire, d.size

    if op.kind == 'array-shift' and len(v) == 4:
        head, delta, fill, start = v
        key = canonical_key(head.bank)
        if key not in hosted or key not in declarations or head.indices != (0,) or delta != -1 or is_text(start):
            return False
        bank, number, shape = hosted[key]
        if (len(shape) != 1 or not 1 <= shape[0] <= 2048 or fill != (Literal('') if bank.endswith('.s') else 0)
                or shape[0] > 1000 and (bank != 'frame.d.i' or WIDE_LAYOUTS.get((number, shape[0])) != shape)):
            return False
        # SHIFT faults even for strings at start == length; REMOVE allows that case, so check first.
        checked = _private_selector(Expr('&', (rewrite(start), 0xffffffff)), shape[0])
        ops.append(Op(bank + '.remove', (number, shape[0], Builtin('TOINT', (checked,)), 1), op.at))
        return True
    if op.kind in ('swap-int', 'swap-text') and len(v) == 2 and all(type(x) is Slot and len(x.indices) == 1 for x in v):
        name = v[0].bank
        if op.kind == 'swap-text':
            size = defaults.get('RESULTS')
            if (size != 200 or private('RESULTS') or _index_shadowed('RESULTS', sym)
                    or any(x.bank != 'RESULTS' or type(x.indices[0]) is not int or not 0 <= x.indices[0] < size
                           for x in v)):
                return False
            swap_cells(*v, save, put)
            return True
        if (v[1] == Slot('RESULT', (0,)) and v[0].indices == (0,) and name in hosted
                and name in declarations and type(declarations[name][0]) is Private
                and hosted[name][0] == 'frame.s.i' and hosted[name][2] == (1,)
                and not private('RESULT') and not _index_shadowed('RESULT', sym)):
            swap_cells(rewrite(v[0]), v[1], save, put)
            return True
        if (v[1].bank != name or not all(stable_index(x) for x in v)
                or not (owner := shared_vector(name, 'int'))):
            return False
        wire, _ = owner
        pair = []
        for x in v:
            axis, = x.indices
            if type(axis) is not int:
                axis = Index(save(rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value)))
            pair.append(Slot(wire, (axis,)))
        swap_cells(*pair, save, put)
        return True
    if isinstance(v, CopyArray):
        # Only these authenticated buffers accept a whole frame vector.
        # Other shared arrays retain their existing scalar write rights.
        read = v.source == 'nTempScoreInfo'
        name, local = (v.source, v.dest) if read else (v.dest, v.source)
        if (name == 'nTempScoreInfo' and (private(local) or local == 'LOCAL')
                or name == 'COM641_AC_記録配列_特殊効果' and private(local)):
            wire = 'erh.' + name
            declared = sym.shared_decl(name)
            if (op.kind != 'copy-array' or private(name) or canonical_key(name) in sym.macro_names
                    or sym.has_shared(local) or local == 'LOCAL' and _index_shadowed(local, sym)
                    or not declared or declared != replace(_ERH[wire], source=declared.source)
                    or wire not in _WRITABLE or not checked_erh or not checked_erh(wire)):
                raise ValueError('SPEC_CONFLICT: copy buffer owner')
            cells = vector(local)
            if not 1 <= len(cells) <= 1000 or any(is_text(x) for x in cells):
                raise ValueError('SPEC_CONFLICT: copy vector layout')
            # VariableEvaluator.CopyArray takes the common prefix in ascending
            # order. Keep the unselected tail and the activation's REF alias.
            for i, cell in enumerate(cells[:declared.size]):
                shared = Slot(wire, (i,))
                if read:
                    put(cell, shared)
                else:
                    put(shared, cell)
            return True
        if v.source == 'RESULT' or 'RESULTS' in v and any(private(n) or n == 'LOCALS' for n in v):
            # VariableEvaluator.CopyArray reads and writes in ascending order.
            # The system inventory authenticates each result bank separately
            # from the frame bounds. Numeric RESULT is a source only.
            text = v.source != 'RESULT'
            name, capacity, frame = ('RESULTS', 200, 'LOCALS') if text else ('RESULT', 500, 'LOCAL')
            read = v.source == name
            local = v.dest if read else v.source
            key = canonical_key(local)
            if (op.kind != 'copy-array' or defaults.get(name) != capacity or private(name)
                    or _index_shadowed(name, sym) or sym.has_shared(key)
                    or not (private(local) or key == frame and key in hosted and not _index_shadowed(key, sym))):
                return False
            cells = vector(local)
            if not cells or is_text(cells[0]) != text or len(cells) > 1000:
                raise ValueError(f'SPEC_CONFLICT: {name} copy owner')
            count = min(len(cells), capacity)
            if count == 1:
                cell, result = cells[0], Slot(name, (0,))
            else:
                if key not in hosted:
                    raise ValueError(f'SPEC_CONFLICT: {name} copy layout')
                bank, number, shape = hosted[key]
                banks = ('frame.d.s', 'frame.s.s') if text else ('frame.d.i', 'frame.s.i')
                if bank not in banks or shape != (len(cells),):
                    raise ValueError(f'SPEC_CONFLICT: {name} copy layout')
                i = fresh()
                ops.append(Op('for', Counted(i, 0, count, 1), op.at))
                cell = (SharedTextSlot if text else Slot)(bank, (number, len(cells), Index(i)))
                result = Slot(name, (Index(i),))
            if read:
                put(cell, result)
            else:
                put(result, cell)
            if count > 1:
                ops.append(Op('next', None, op.at))
            return True
        if v == CopyArray('LIST_COLOR_DEFAULT', 'LIST_COLOR'):
            src = sym.shared_decl(v.source)
            dst = sym.shared_decl(v.dest)
            if (private(v.source) or private(v.dest) or not src or not dst or src.source != dst.source
                    or src.kind != 'int' or src.chara or src.second is not None or src.third is not None
                    or src.size != 2 or not src.const_values or len(src.const_values) != src.size
                    or not checked_erh or v.dest not in _WRITABLE or not checked_erh(v.dest)):
                return False
            # Same authenticated ERH as the destination. CopyArray replaces only
            # the common prefix; clearing the tail belongs to the preceding VARSET.
            for i, item in enumerate(src.const_values):
                put(Slot(v.dest, (i,)), item)
            return True
        if not private(v.dest) and not (v.dest == 'RESULTS' and defaults.get('RESULTS') == 200
                                        and not _index_shadowed('RESULTS', sym) and v.source == 'RESULTS_TASTE'):
            return False  # Scalar write rights are not whole-array rights.
        if private(v.source):
            return False
        if v.source == 'TARGET' and not sym.has_shared('TARGET') and defaults.get('TARGET') == 300:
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
    if (type(v) is SplitText and v.count is None and is_text(v.text)
            and not private('RESULT') and not _index_shadowed('RESULT', sym)
            and type(v.delimiter) is Literal and v.delimiter.text):
        if v.dest == 'RESULTS':
            if defaults.get('RESULTS') != 200 or private(v.dest) or _index_shadowed(v.dest, sym):
                return False
            bank, size, cell = v.dest, 200, Slot
        else:
            owner = shared_vector(v.dest, 'str')
            if not owner or not 1 <= owner[1] <= 1000:
                return False
            bank, size = owner
            cell = SharedTextSlot
        text = save(rewrite(v.text))
        count, i = fresh(), fresh()
        ops.append(Op('host.split_count', (text, v.delimiter, size, count), op.at))
        put(Slot('RESULT', (0,)), count)
        # E reports the full field count, then replaces only the fitting prefix.
        stop = Choice(Expr('<', (count, size)), count, size)
        ops.append(Op('for', Counted(i, 0, stop, 1), op.at))
        put(cell(bank, (Index(i),)), Builtin('SPLIT_ITEM', (text, v.delimiter, i, size)))
        ops.append(Op('next', None, op.at))
        return True
    return False
