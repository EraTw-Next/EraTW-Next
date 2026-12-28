"""The 4.981 equipment list has 2,000 live cells. Keep its logical length
through REF resolution, then lend two ordinary banks in the same activation."""
from dataclasses import replace
from math import prod

from .compiler import Op, Private, PrivateRef, Span
from .kojo_core import _AxisTest
from .terms import BorrowedIntVector, Call, Choice, Expr, Index, Method, Parameter, Slot, Store


SOURCE = ('ERB/魔改内容/qol/qol_card_COMF640-641.ERB',
          'a4ea0b6af2af3d41d2b8b9eeab9ec9a13bcde47ed52b3e8a093c2805e0de04ff')
HEADER = ('ERB/魔改内容/qol/qol_card.ERH',
          'bbc7be2020646860b20556359e68b4d9a6af13567689f04fddfb1da0aa5ac8b3')
OWNER = 'qol_card_equip_ui'
VECTOR = Private('L_CARD_IDS', 2000, True, Span(54, 1787, 1827))
HALF = VECTOR.size // 2
UPPER = ':CARD:UPPER'
# call, formal index, arity, physical header, formal declaration
SITES = {
    'card_list_build': (Span(115, 3654, 3702), 0, 3, 2451, PrivateRef('L_IDS', False, Span(2454, 66663, 66680))),
    'card_list_sort': (Span(116, 3704, 3776), 0, 6, 2482, PrivateRef('L_IDS', False, Span(2485, 67356, 67373))),
    'qol_card_ui_draw_list': (Span(126, 3950, 4064), 4, 9, 314, PrivateRef('LIST_IDS', False, Span(321, 8667, 8687))),
}


def _fits(decls, shapes):
    return sum(prod(shapes[d.name]) if type(d) is PrivateRef else d.size * getattr(d, 'second', 1)
               for d in decls) <= 2048


def proves(src, owner, op, target, inventory):
    from .binary_pack import PUBLIC
    from .w3_boot22_arrays import native
    at, pos, arity, line, formal = SITES[target.name]
    if (not src or (src.path, src.digest) != SOURCE or not inventory or not inventory.linked
            or not native(inventory.symbols) or inventory.symbols.constant('CARD_SLOT_TOTAL') != VECTOR.size
            or [s for s in inventory.manifest if s.path.casefold() == src.path.casefold()] != [src]
            or [(s.path, s.digest) for s in inventory.manifest if s.path.casefold() == HEADER[0].casefold()] != [HEADER]
            or not inventory.scopes or not inventory.public_actor_nos
            or any(u.author or u.method or u.issues or not u.ops
                   or inventory.scopes.get((src.path, u.header.line)) != ('public', PUBLIC)
                   or inventory.public_actor_nos.get((src.path, u.header.line)) != PUBLIC for u in (owner, target))
            or owner.source_name != OWNER.upper() or owner.header != (37, 1376, 1394) or owner.params
            or any(type(d) is not Private for d in owner.private)
            or VECTOR not in owner.private or op.at != at or op.kind != 'call' or op.exact_target is not None
            or type(op.value) is not Call or op.value.name != target.name or op.routes is not None
            or type(op.value.args) is not tuple or len(op.value.args) != arity
            or op.value.args[pos] != BorrowedIntVector(VECTOR.name)
            or target.source_name != target.name.upper() or target.header.line != line
            or formal not in target.private or len(target.params) != arity
            or target.params[pos] != Parameter(Slot(formal.name, (0,)), None)):
        return False
    # Count the complete allocation before choosing a representation.
    return _fits(owner.private, {})


def owner_banks(unit):
    from .binary_pack import _private_terms
    seen, ops = set(), []
    for op in unit.ops:
        if VECTOR.name in _private_terms(op.value):
            call = op.value
            if op.kind != 'call' or type(call) is not Call or call.name not in SITES or call.name in seen:
                raise ValueError('SPEC_CONFLICT: card list escapes')
            at, pos, arity, *_ = SITES[call.name]
            if op.at != at or len(call.args) != arity or call.args[pos] != BorrowedIntVector(VECTOR.name) or sum(
                    x == VECTOR.name for x in _private_terms(call.args)) != 1:
                raise ValueError('SPEC_CONFLICT: changed card list call')
            seen.add(call.name)
            op = op._replace(value=Call(call.name, (*call.args, BorrowedIntVector(UPPER))))
        ops.append(op)
    if seen != SITES.keys():
        raise ValueError('SPEC_CONFLICT: incomplete equipment list')
    banks = tuple(d._replace(size=HALF) if d == VECTOR else d for d in unit.private)
    return replace(unit, private=(*banks, VECTOR._replace(name=UPPER, size=HALF)), ops=tuple(ops))


def borrower_banks(unit, shapes):
    from .binary_pack import _private_terms
    formal = SITES[unit.name][-1]
    key = formal.name
    if (shapes.get(key) != (VECTOR.size,) or UPPER in shapes
            or {d.name for d in unit.private if type(d) is PrivateRef} != shapes.keys()):
        raise ValueError('SPEC_CONFLICT: unproved card loan')
    banks = [*unit.private, formal._replace(name=UPPER)]
    params = (*unit.params, Parameter(Slot(UPPER, (0,)), None))
    ops = []

    def temp():
        name = f':CARD:{len(banks)}'
        banks.append(Private(name, 1, True, formal.at))
        return Slot(name, (0,))

    def address(cell):
        if (type(cell) is not Slot or cell.bank != key or len(cell.indices) != 1
                or type(cell.indices[0]) is not Index or type(cell.indices[0].value) is not Slot
                or cell.indices[0].value.indices != (0,) or cell.indices[0].value.bank == key):
            raise ValueError('SPEC_CONFLICT: unproved card index')
        index = temp()
        # Capture once. A negative index faults in the first bank and an
        # excessive one in the second. Never wrap or clamp an index.
        test = _AxisTest(cell.indices[0].value, index, Expr('<', (index, HALF)))
        return test, Slot(key, (Index(index),)), Slot(UPPER, (Index(Expr('-', (index, HALF))),))

    def read(v):
        if key not in _private_terms(v):
            return v
        if type(v) is Call:
            return Call(v.name, tuple(map(read, v.args)))
        if type(v) is Method:
            return replace(v, args=tuple(map(read, v.args)))
        return Choice(*address(v))

    for op in unit.ops:
        v = op.value
        if key not in _private_terms(v):
            ops.append(op)
        elif op.kind == 'store' and type(v) is Store and v.operator == '=':
            rhs = read(v.value)
            if v.dest.bank != key:
                if key in _private_terms(v.dest):
                    raise ValueError('SPEC_CONFLICT: nested card address')
                ops.append(op._replace(value=Store(v.dest, rhs)))
                continue
            saved = temp()
            test, low, high = address(v.dest)
            # Native SET resolves the destination after evaluating its RHS.
            ops.extend((Op('store', Store(saved, rhs), op.at), Op('if', test, op.at),
                        Op('store', Store(low, saved), op.at), Op('else', None, op.at),
                        Op('store', Store(high, saved), op.at), Op('end', None, op.at)))
        elif op.kind == 'call' and type(v) is Call:
            ops.append(op._replace(value=read(v)))
        else:
            raise ValueError('SPEC_CONFLICT: unproved card array operation')
    shapes = {**shapes, key: (HALF,), UPPER: (HALF,)}
    if not _fits(banks, shapes):
        raise ValueError('SPEC_CONFLICT: card list frame size')
    return replace(unit, ops=tuple(ops), private=tuple(banks), params=params), shapes
