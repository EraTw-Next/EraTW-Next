"""Linked game ERB declaration adapters. No new ABI, frame extent or authority."""
from dataclasses import fields, is_dataclass, replace
import re

from . import compiler as c
from .symbols import canonical_key
from .terms import Builtin, Expr, Index, Literal, SharedTextSlot, Slot, arguments, is_text


class TextMatrix(c.PrivateMatrix):
    __slots__ = ()


def _integer(item, symbols):
    # ff3ce7e Creator.Method.cs:1165: powers of two through 2**62 are exact doubles.
    value = c._case_bound(item, symbols)
    if type(value) is Expr and value.op == '-' and value.args[1:] == (1,):
        p = value.args[0]
        if (type(p) is Builtin and p.name == 'POWER' and p.args[:1] == (2,) and len(p.args) == 2
                and type(p.args[1]) is int and 0 <= p.args[1] <= 62):
            return (1 << p.args[1]) - 1
    if type(value) is not int or not -(1 << 63) <= value < 1 << 63:
        raise c.Unsupported('private-initial')
    return value


def declaration(key, arg, symbols, at, *, owner, author):
    """After the existing declaration-position guard: returns IR or None (use original path)."""
    if (author or symbols.author_source or not (symbols.game and symbols.native and symbols.engine_ordered
            and symbols.headers_known) or symbols.macro_names is None or key not in ('#DIM', '#DIMS')):
        return None
    left, eq, initial = arg.partition('=')
    parts = [s.strip() for s in left.split(',')]
    match = re.fullmatch(r'(?:(CONST|DYNAMIC)[ \t]+)?([^\W\d]\w*)', parts[0], re.I)
    if not match:
        return None
    flag, name = (match[1] or '').upper(), match[2]
    bank, text = canonical_key(name), key == '#DIMS'
    const, dynamic = flag == 'CONST', flag == 'DYNAMIC'
    shadow = (not text and not flag and owner == '共用寝室的同居人' and name == '共用寝室'
              and name.casefold() in symbols.methods and parts == [name])
    if not (text and len(parts) == 3 and not eq and not const
            or eq and len(parts) <= 2 and (text or const or shadow)):
        return None
    if (len(name) > 512 or bank in symbols.private or any(canonical_key(p) == bank for p in symbols.private_parameters)
            or bank in c.RESERVED | c.SYSTEM_VARIABLES | c.PRIVATE_RESERVED | c.BUILTINS | c.HOST_FUNCTIONS
            or bank in symbols.reserved or symbols.has_shared(name) or bank in symbols.constant_keys
            or bank in symbols.macro_names or name.casefold() in symbols.methods and not shadow):
        return None
    dims = []
    for token in parts[1:]:
        dim = c._private_dimension(name + ',' + token, symbols)
        if not dim or not dim[3] or not 1 <= int(dim[3]) <= (1000 if const else 2048):
            raise c.Invalid('private-size')
        dims.append(int(dim[3]))
    if len(dims) == 2:
        if dims[0] * dims[1] > 2048:
            raise c.Invalid('private-size')
        record = TextMatrix(name, dims[0], dynamic, at, dims[1])
        extent = tuple(dims)
    else:
        items = arguments(',' + initial.strip())
        # Only claim previously unsupported initializers; keep other dialect paths intact.
        if text:
            if not any(c.NAME.fullmatch(s) for s in items):
                return None
            values = []
            for s in items:
                if c.QUOTED.fullmatch(s):
                    values.append(s[1:-1])
                elif (c.NAME.fullmatch(s) and canonical_key(s) not in symbols.private and canonical_key(s) != bank
                      and canonical_key(s) not in symbols.macro_names and (v := symbols.text_constant(s)) is not None):
                    values.append(v)
                else:
                    raise c.Unsupported('private-text-initial')
        else:
            if not shadow and all(c._static_integer(s, symbols) is not None for s in items):
                return None
            try:
                values = [_integer(s, symbols) for s in items]
            except (c.Invalid, c.Unsupported):
                return None  # Existing hex/GETNUM/specialized initializer rules still get their turn.
        extent = dims[0] if dims else len(items)
        if not 1 <= len(items) <= extent <= (1000 if const else 2048) or const and len(items) != extent:
            raise c.Invalid('private-size')
        # Existing frame binder distinguishes static seeds from activation-local seeds.
        record = (c.PrivateText if text else c.Private)(name, extent, dynamic, at, tuple(values), const)
    symbols.private[bank] = extent
    if text:
        symbols.private_text[bank] = name
    if const:
        (symbols.const_text if text else symbols.const_int).add(name if text else bank)
    return record


# Each original loop bounds the read by real by-value parameters; no array or REF is fabricated.
# CHOICE :48 has a short-circuit INRANGE guard on RESULT. Only the specified read sites qualify.
_ARG_SITES = {
    ('choice', 37, 'ERB/COMMON.ERB', '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c'):
        ('ARGS', 11, {42: ('LOCAL', 1), 44: ('LOCAL', 1), 48: ('RESULT', 1)}),
    ('bcvup', 260, 'ERB/DLC/MEDICINE/Drug_Calculation.ERB',
     '320a011385bed8ebd2072e973ea70ddf7df0553c0aa104ef378638313f1d047c'): ('ARG', 3, {266: ('LOCAL', 0)}),
    ('tagselect', 1642, 'ERB/イベント関連/贈り物関連/贈り物.ERB',
     '9b79f0708bd3a6f5faf66cf86252544ca344cd4dacb76fbf6cfa0b150b4103a1'):
        ('ARGS', 28, dict.fromkeys((1657, 1660, 1664, 1679, 1685), ('LOCAL', 0))),
}


def bind_frames(unit, src, defaults):
    """Before REF/frame binding, with verified ERB source and original source spans."""
    if unit.author or src.kind != 'erb' or defaults is None:
        return unit
    if (src.path, src.digest) == ('ERB/OBJ/CLASS/METH_キャラリスト.ERB',
                                 'f02fcbd834c411f024ef8da72b7aec48d709715e49d1cd42f8c7cf92fc38110b'):
        # Both GETMETHS sites pass ARG and O_DATA. E defaults the unused
        # trailing string. Retain the actual body and its declaration sources.
        from .binary_pack import _private_terms
        from .terms import Parameter
        tail = SharedTextSlot('V_NAME', (0,))
        if (unit.method and unit.returns == 'str' and not unit.issues and unit.ops
                and re.fullmatch(r'Fキャラリスト[0-9]+', unit.source_name)
                and unit.params == (Parameter(Slot('ARG', (0,)), 0),
                                    Parameter(SharedTextSlot('O_DATA', (0,)), Literal('')),
                                    Parameter(tail, Literal('')))
                and len(unit.private) == 2 and all(type(d) is c.PrivateText and
                    d == c.PrivateText(name, 1, False, d.at, (), False) for d, name in zip(unit.private, ('O_DATA', 'V_NAME')))
                and not any(x == 'V_NAME' for x in _private_terms(unit.ops))):
            return replace(unit, params=unit.params[:2])
        return unit
    matrices = {d.name: (i, d) for i, d in enumerate(unit.private, 3) if type(d) is TextMatrix}
    sites = _ARG_SITES.get((unit.name, unit.header.line, src.path, src.digest))
    if not (matrices or sites):
        return unit
    if any(i > 512 or any(type(n) is not int or n <= 0 for n in (d.size, d.second))
           or d.size * d.second > 2048 or d.initial or type(d.dynamic) is not bool for i, d in matrices.values()):
        raise ValueError('SPEC_CONFLICT: text matrix extent')
    if sites:
        bank, count, rows = sites
        occupied = {p.dest for p in unit.params if type(p.dest) is Slot and type(p.default) is
                    (Literal if bank == 'ARGS' else int)}
        cells = tuple(Slot(bank, (n,)) for n in range(count))
        if not all(cell in occupied for cell in cells):
            raise ValueError('SPEC_CONFLICT: missing by-value formal')
    from .binary_pack import _private_read

    def walk(x, line):
        if sites and type(x) is Slot and x.bank == bank and line in rows and len(x.indices) == 1:
            i, = x.indices
            if type(i) is not int:
                base, plus = rows[line]
                source = axis = Slot(base, (0,))
                if plus:
                    source = Expr('+', (plus, axis))
                if i not in ((base, Index(axis)) if not plus else (Index(source), Index(Expr('+', (axis, plus))))):
                    raise ValueError('SPEC_CONFLICT: unproved argument selector')
                return _private_read(source, cells)
        if isinstance(x, Slot) and x.bank in matrices:
            i, d = matrices[x.bank]
            if type(x) is not SharedTextSlot or len(x.indices) != 2:
                raise ValueError('SPEC_CONFLICT: text matrix rank/borrow')
            size, axes = d.size * d.second, []
            for n, limit in zip(x.indices, (d.size, d.second)):
                if type(n) is int and 0 <= n < limit:
                    axes.append(n)
                elif type(n) is Index and not is_text(n.value) and c.stable_index(n.value):
                    axes.append(walk(n.value, line))
                else:
                    raise ValueError('SPEC_CONFLICT: text matrix axis')
            if all(type(n) is int for n in axes):
                offset = axes[0] * d.second + axes[1]
            else:
                # The existing integer offset service checks both axes, never touches bank contents.
                wire = 'frame.' + ('d' if d.dynamic else 's') + '.i.offset'
                offset = Index(Builtin(wire, (i, size, d.second, *axes)))
            return SharedTextSlot(x.bank, (offset,))
        if isinstance(x, (c.Store, c.TextStore)):
            d = x.dest
            if ((d.bank in matrices or sites and d.bank == bank) and any(type(i) is not int for i in d.indices)):
                raise ValueError('CAPABILITY_DENIED: unproved dynamic write')
        if isinstance(x, tuple):
            vals = tuple(walk(v, line) for v in x)
            if all(a is b for a, b in zip(vals, x)):
                return x
            if hasattr(x, '_fields'):
                return type(x)(*vals)
            if type(x) is not tuple:
                raise ValueError('SPEC_CONFLICT: opaque frame operand')
            return vals
        if is_dataclass(x):
            revised = {f.name: y for f in fields(x) if f.init and (y := walk(getattr(x, f.name), line)) is not getattr(x, f.name)}
            return replace(x, **revised) if revised else x
        return x

    private = tuple(c.PrivateText(d.name, d.size * d.second, d.dynamic, d.at, (), False)
                    if type(d) is TextMatrix else d for d in unit.private)
    return replace(unit, private=private, ops=tuple(op._replace(value=walk(op.value, op.at.line)) for op in unit.ops))
