"""Closed, typed W2 IR. Only compiler operands enter here; nothing is evaluated."""
from __future__ import annotations

from dataclasses import dataclass, fields, is_dataclass
from typing import Iterable, NamedTuple

from .builtin_rules import VARIABLE_READS
from .compiler import BitWrite, CaseTest, Inclusive, Op, PrivateText, Span, TR_SITES, Unit, _created_guard, _returns_on_all_branches
from .control_rules import COUNT_EXTREMA
from .format_rules import MAX_WIDTH
from .symbols import canonical_key
from .terms import (AUDIO_EFFECTS, GRAPHICS, graphics_operands, BareSlot, Builtin, Button, Call, Choice, ConditionalText, Counted, CsvText, DataGroups, Draw, Expr, Format,
                    GetNum, Index, KeywordIndex, Literal, Method, TextMethod, NAMES, PaddedInteger, PaddedLiteral, PaddedText, Parameter, Slot, Store,
                    StyleRead, TextChoice, TextStore, is_text, native_signature, pure_signature, pure_wire, stable_index)
from .transfer_rules import LOOP_PAIRS
from .timed_input import WAIT_SETTINGS, wait_marker


class CoreLoweringError(ValueError):
    def __init__(self, detail: str, code: str = 'SPEC_CONFLICT'):
        self.code = code
        super().__init__(f'{code}: {detail}')


VOID, I64, TEXT, BOOL = range(4)


class NodeRef(NamedTuple):
    block: int
    node: int


class Binding(NamedTuple):
    """Resolved host grant, supplied by the caller, never inferred from an operand."""
    id: int
    access: str
    name: str
    parameters: tuple[int, ...]
    result: int
    mode: int
    permission: int
    scope: int = 1
    owner: int = 0
    limit: int = 0


class Entry(NamedTuple):
    flags: int
    signature_id: int
    local_types: tuple[int, ...]


@dataclass(frozen=True, slots=True)
class CoreExpr:
    tag: int
    value: int | str | bool | NodeRef | None
    args: tuple[CoreExpr, ...]
    type: int


class Segment(NamedTuple):
    tag: int
    value: str | CoreExpr | int
    format: int = 0


class Say(NamedTuple):
    template: tuple[Segment, ...]
    style: int
    output_flags: int
    next: NodeRef


class Branch(NamedTuple):
    arms: tuple[tuple[CoreExpr, NodeRef], ...]
    otherwise: NodeRef


class Pool(NamedTuple):
    draw_site: int
    groups: tuple[tuple[int, NodeRef], ...]


class Option(NamedTuple):
    id: int
    value: CoreExpr
    label: tuple[Segment, ...]
    target: NodeRef


class Interact(NamedTuple):
    wait_id: int
    kind: int
    timing: int
    prompt: tuple[Segment, ...]
    deadline: CoreExpr
    default_value: CoreExpr
    options: tuple[Option, ...]
    accepted: NodeRef
    retry: NodeRef | None
    expired: NodeRef | None
    refresh: NodeRef | None


class Effect(NamedTuple):
    capability: int
    args: tuple[CoreExpr, ...]
    destination: int
    next: NodeRef


class Return(NamedTuple):
    kind: int
    value: CoreExpr
    disposition: int = 255


class CoreCall(NamedTuple):
    target: NodeRef
    args: tuple[CoreExpr, ...]
    destination: int
    next: NodeRef


@dataclass(frozen=True, slots=True)
class CoreNode:
    tag: int
    sources: tuple[Span, ...]
    entry: Entry | None
    value: Say | Branch | Pool | Interact | Effect | Return | CoreCall

    @property
    def kind(self):
        return ('say', 'branch', 'pool', 'interact', 'effect', 'return', 'call')[self.tag - 1]


@dataclass(frozen=True, slots=True)
class CoreProgram:
    nodes: tuple[CoreNode, ...]
    entry: int
    source_name: str
    block: int
    parameters: tuple[int, ...]
    result: int

    def node(self, number: int) -> CoreNode:
        if not 1 <= number <= len(self.nodes):
            raise CoreLoweringError(f'node out of range: {number}', 'PACK_DECODE')
        return self.nodes[number - 1]


_BINARY = {'+': 1, '-': 2, '*': 3, '/': 4, '%': 5, '==': 6, '!=': 7, '<': 8,
           '<=': 9, '>': 10, '>=': 11, '&&': 12, '||': 13, '&': 17, '|': 18,
           '^': 19, '<<': 21, '>>': 22}
_UNARY = {'!': 14, '-': 15, '~': 20}
_FRAME = {'ARG', 'ARGS', 'LOCAL', 'LOCALS'}
_BIT_WRITES = {'setbit': '|', 'clearbit': '&', 'invertbit': '^'}


def checked_bit(bit):
    return type(bit) is int and 0 <= bit <= 63


_RETURNS = {'return', 'return-method', 'return-text-method', 'fallthrough'}
_VOID = CoreExpr(0, None, (), VOID)
_ZERO = CoreExpr(1, 0, (), I64)


def _check(ok, message):
    if not ok:
        raise CoreLoweringError(message)


def _condition(value):
    if value.type == BOOL:
        return value
    _check(value.type == I64, 'non-numeric guard')
    return CoreExpr(6, 7, (value, _ZERO), BOOL)


def _operator(name, args):
    if name == '?:':
        if len(args) == 3 and {args[1].type, args[2].type} == {I64, BOOL}:
            args = (args[0], _integer(args[1]), _integer(args[2]))
        _check(len(args) == 3 and args[1].type == args[2].type != VOID, 'choice types')
        return CoreExpr(6, 16, (_condition(args[0]), *args[1:]), args[1].type)
    if name not in ('&&', '||', '!') and any(a.type == BOOL for a in args) and (
            name not in ('==', '!=') or any(a.type == I64 for a in args)):
        args = tuple(map(_integer, args))
    if len(args) == 1 and name == '+' and args[0].type == I64:
        return args[0]
    op = (_UNARY if len(args) == 1 else _BINARY).get(name)
    _check(op and len(args) in (1, 2), f'operator {name}/{len(args)}')
    if op in (12, 13, 14):
        return CoreExpr(6, op, tuple(map(_condition, args)), BOOL)
    if op in (6, 7):
        _check(args[0].type == args[1].type != VOID, 'comparison types')
        return CoreExpr(6, op, args, BOOL)
    if op == 1 and args[0].type == args[1].type == TEXT:
        return CoreExpr(6, 23, args, TEXT)
    _check(all(a.type == I64 for a in args), f'integer operator {name}')
    return CoreExpr(6, op, args, BOOL if 8 <= op <= 11 else I64)


def _bindings(grants):
    result, ids = {}, set()
    for b in grants:
        name = b.name.removeprefix('write.') if b.access == 'write' else b.name
        key = b.access, name
        _check(0 < b.id <= 0xffffffff and b.id not in ids and key not in result and
               name and b.scope in range(1, 6) and 0 <= b.owner <= 0xffffffff and 0 <= b.limit < 1 << 63 and
               b.mode in range(1, 8) and b.permission in range(8) and b.result in range(4) and
               all(t in (I64, TEXT, BOOL) for t in b.parameters), f'invalid/duplicate binding {key}')
        result[key] = b
        ids.add(b.id)
    return result


@dataclass(slots=True)
class _Target:
    unit: Unit
    block: int
    signature: int
    parameters: tuple[int, ...]
    result: int
    pure: bool = False  # unlinked targets may only be entered with explicit Call


_METHOD_OPS = {'store', 'text-store', 'string-store', 'append-text', 'call-method', 'dispatch-method', 'select', 'case',
               'local-goto', 'local-edge', 'continue', 'break', *LOOP_PAIRS, *LOOP_PAIRS.values()}
# Static/dynamic storage is never a pure expression. The host supplies the
# entry or activation; the two leading literals are varId and extent only.
@dataclass(frozen=True)
class _FrameBorrow:
    # Compiler evidence only. The wire Call selects a declared bank in its own
    # frame; no runtime value is a handle, and expressions cannot consume this.
    number: int
    size: int
    columns: int
    text: bool


class _RoleInput(Parameter):
    """Required integer assigned once to the live role cell on entry. Never a REF."""
    __slots__ = ()


FRAME_SERVICES = {'frame.d.i.qolsort': ((I64,) * 11, I64, 2, 2)}
FRAME_SERVICES['frame.s.s.captures'] = ((I64, I64, I64, TEXT, TEXT), I64, 3, 2)
for _life, _mode in (('s', 3), ('d', 2)):
    for _suffix, _kind in (('i', I64), ('s', TEXT)):
        _bank = f'frame.{_life}.{_suffix}.'
        FRAME_SERVICES[_bank + 'lend'] = ((I64,) * 4, VOID, _mode, 2)
        if _mode == 2:
            FRAME_SERVICES[_bank + 'bind'] = ((I64,) * 4, VOID, _mode, 2)
        if _kind == I64:
            FRAME_SERVICES[_bank + 'offset'] = ((I64,) * 5, I64, _mode, 1)
        FRAME_SERVICES[_bank + 'get'] = ((I64, I64, I64), _kind, _mode, 1)
        if _kind == TEXT:
            for _action in ('qolexists', 'qolvalue'):
                FRAME_SERVICES[_bank + _action] = ((I64,) * 3, I64, _mode, 1)
        FRAME_SERVICES[_bank + 'range'] = ((I64,) * 6, I64, _mode, 1)
        FRAME_SERVICES[_bank + 'joinrest'] = ((I64, I64, TEXT, I64), TEXT, _mode, 1)
        FRAME_SERVICES[_bank + 'join'] = ((I64, I64, TEXT, I64, I64), TEXT, _mode, 1)
        for _action in ('match', 'find', 'last'):
            FRAME_SERVICES[_bank + _action] = ((I64, I64, I64, _kind), I64, _mode, 1)
        if _kind == I64:
            if _life == 's':
                for _action in ('preinc', 'predec'):
                    FRAME_SERVICES[_bank + _action] = ((I64, I64, I64), I64, _mode, 2)
            for _action in ('postinc', 'postdec'):
                FRAME_SERVICES[_bank + _action] = ((I64, I64, I64), I64, _mode, 2)
        for _action in ('set', 'seed'):
            FRAME_SERVICES[_bank + _action] = ((I64, I64, I64, _kind), VOID, _mode, 2)
        FRAME_SERVICES[_bank + 'remove'] = ((I64,) * 4, VOID, _mode, 2)
        FRAME_SERVICES[_bank + 'sort'] = ((I64,) * 5, VOID, _mode, 2)
        FRAME_SERVICES[_bank + 'sortrest'] = ((I64,) * 4, VOID, _mode, 2)
        FRAME_SERVICES[_bank + 'msort'] = ((I64,) * 3, I64, _mode, 2)
        FRAME_SERVICES[_bank + 'fill'] = ((I64, I64, I64, I64, _kind), VOID, _mode, 2)
        if _kind == TEXT:
            FRAME_SERVICES[_bank + 'split'] = ((I64, I64, TEXT, TEXT), VOID, _mode, 2)
            FRAME_SERVICES[_bank + 'html'] = ((I64, I64, TEXT), I64, _mode, 2)

_RANDOM = {'RAND', 'RANDDATA', 'RANDRANGE'}
_VALUE_EFFECTS = {
    'host.firsttime': (4, (TEXT, I64, I64)),
    'host.once': (4, (TEXT, I64, I64)),
    'host.random': (7, (I64,)),
    'host.random_range': (7, (I64, I64)),
    'host.clock': (4, ()),
    'host.clock.ms': (4, ()),
    'host.menu.pop': (4, ()), 'host.menu.sequence': (4, (TEXT,)),
    'host.bgi': (4, (I64, TEXT)),
    'host.clock.text': (4, ()),
    **{f'host.xml.{row}': (4, (TEXT,)) for row in (9, 10, 15, 16)},
    'host.gcreated': (4, (I64,)), 'host.bitmap_cache': (4, (I64,)),
}


def link_purity(targets, resolved, grants):
    """Mark a closed graph in place. resolved[block] is that caller's scoped name map.

    Propagate rejection over reverse edges, including back edges, without using
    Python recursion or coalescing same-named procedures from different books.
    The normal lowering pass still checks every signature and binding.
    """
    from .compiler import PrivateRef
    from .terms import BorrowedIntVector, BorrowedTextVector, RandomIndex, RandomRange

    reverse = {}
    for block, t in targets.items():
        t.pure = False
        if (not t.unit.method or block not in resolved or t.unit.issues
                or any(isinstance(d, PrivateRef) for d in t.unit.private)
                or any(p.default is None for p in t.unit.params)):
            continue
        todo = []
        for op in t.unit.ops:
            if op.kind not in _METHOD_OPS | _IF | _RETURNS | _MARKERS:
                break
            if isinstance(op.value, (Store, TextStore)) and op.value.dest.bank not in _FRAME:
                break
            # FOR and REPEAT write their counter even when the body never runs.
            if isinstance(op.value, Counted) and op.value.counter.bank not in _FRAME:
                break
            todo.append(op.value)
        else:
            while todo:
                value = todo.pop()
                if isinstance(value, Method):
                    child = resolved[block].get(value.name.casefold())
                    if child is None or targets.get(child.block) is not child:
                        break
                    reverse.setdefault(child.block, set()).add(block)
                elif isinstance(value, Expr) and value.op == 'predec':
                    break
                elif isinstance(value, (Call, Draw, RandomIndex, RandomRange, BareSlot,
                                        BorrowedIntVector, BorrowedTextVector)):
                    break
                elif isinstance(value, Builtin) and value.name != 'GROUPMATCH':
                    grant = grants.get(('pure', pure_wire(value)))
                    if (value.name.startswith(('host.', 'dt.', 'map.', 'qol.', 'dispatch.')) or value.name.upper() in _RANDOM
                            or value.name in ('GETMILLISECOND', 'GETANIMETIMER') or
                            not grant or grant.mode != 1 or not grant.permission & 4):
                        break
                elif isinstance(value, Slot) and (value.bank.upper() in _RANDOM or value.bank.startswith('frame.')):
                    break
                if isinstance(value, tuple):
                    todo.extend(value)
                elif is_dataclass(value):
                    todo.extend(getattr(value, f.name) for f in fields(value))
            else:
                t.pure = True
    rejected = [b for b in reverse if not targets[b].pure]
    while rejected:
        for parent in reverse.get(rejected.pop(), ()):
            if targets[parent].pure:
                targets[parent].pure = False
                rejected.append(parent)


class _AxisTest(NamedTuple):
    # Compiler-only checked selector; the rest of the choice reads temp.
    source: object
    temp: Slot
    test: Expr


class _PendingAxis(NamedTuple):
    destination: int
    args: tuple
    type = BOOL
    tag = None


class _FindSnapshot(NamedTuple):
    # Compiler-only. Populate private search scratch inside this operand's arm.
    writes: tuple
    search: object
    type = I64
    tag = None


class _DtWrite(NamedTuple):
    # Relocated four-argument DT_SELECT. Only the present-table arm owns this loop.
    ids: Builtin
    buffer: Slot
    total: Builtin
    index: Slot
    capacity: int
    write: Store


class _PendingIds(NamedTuple):
    query: Effect
    total: CoreExpr
    index: CoreExpr
    capacity: CoreExpr
    write: Effect
    type = I64
    tag = None


class _PreDecrement(NamedTuple):
    args: tuple
    type = I64
    tag = None


class _GroupMatch(NamedTuple):
    # Compiler-only, expanded in the selected control-flow arm.
    args: tuple
    type = I64
    tag = None


class _PendingCall(NamedTuple):
    # Compiler-only operand; consumed before a CoreProgram can be published.
    value: NodeRef | int  # static procedure or trusted result-bearing capability
    args: tuple
    type: int
    tag = None


class _FrameRead(_PendingCall):
    # Still an Effect, never a pure call. Only constructed after frame_service.
    __slots__ = ()


def _read_only_rhs(expr):
    if isinstance(expr, (_PendingCall, _PendingIds, _FindSnapshot, _GroupMatch, _PreDecrement)) and not isinstance(expr, _FrameRead):
        return False
    return all(map(_read_only_rhs, expr.args))


def _integer(expr):
    # ERB booleans are numeric at assignment, argument and RETURNF boundaries.
    return CoreExpr(6, 16, (expr, CoreExpr(1, 1, (), I64), _ZERO), I64) if expr.type == BOOL else expr


class _Body:
    def __init__(self, targets, grants, unit=None):
        self.targets = targets
        self.grants = grants
        self.author = unit is not None and unit.author
        self.frame_limit = 1000
        self.pure = False
        self.split = False
        self.slots = {}
        self.mutable_args = set()
        self.types = []
        # Static #DIM cells are host-owned. An unqualified grant for a bank of
        # the same spelling must never authorize access to a private declaration.
        self.private = {}
        if unit is not None:
            for d in unit.private:
                _check(getattr(d, 'dynamic', True) is False and d.name not in _FRAME,
                       'dynamic or borrowed private storage')
                self.private[d.name] = f'{unit.name}::{d.name}'

    def local(self, cell):
        _check(cell.bank in _FRAME and len(cell.indices) == 1 and type(cell.indices[0]) is int
               and cell.indices[0] >= 0, 'frame slot must be fixed and by value')
        if cell not in self.slots:
            self.types.append(TEXT if is_text(cell) else I64)
            self.slots[cell] = len(self.types)
        n = self.slots[cell]
        return CoreExpr(5, n, (), self.types[n - 1])

    def host(self, access, name, args, result):
        if access in ('read', 'write'):
            name = self.private.get(name, name)
        b = self.grants.get((access, name))
        modes, permission = {'read': ((1,), 1), 'pure': ((1,), 4), 'write': ((2, 3), 2),
                             'effect': ((4, 6), 4)}[access]
        if b is None or b.mode not in modes or not b.permission & permission:
            raise CoreLoweringError(f'{access} {name}', 'CAPABILITY_DENIED')
        _check(b.parameters == tuple(a.type for a in args) and b.result == result,
               f'host signature {name}')
        return b.id

    def service(self, name, mode, args, result=VOID):
        access = 'compat' if mode == 5 else 'effect'
        b = self.grants.get((access, name))
        if (self.pure or not b or b.mode != mode or b.permission != 4 or
                b.parameters != tuple(a.type for a in args) or b.result != result or
                (b.scope, b.owner, b.limit) != (1, 0, 0)):
            raise CoreLoweringError(f'{access} {name}', 'CAPABILITY_DENIED')
        return b.id

    def frame_service(self, name, args, result=VOID):
        large = len(args) >= 2 and args[1].tag == 1 and args[1].value > 1000
        wire = 'wide.' + name[6:] if large else name
        b = self.grants.get(('effect', wire))
        spec = WIDE_SERVICES if large else FRAME_SERVICES
        if (self.pure or b is None or (b.parameters, b.result, b.mode, b.permission) != spec.get(wire)
                or (b.scope, b.owner) != (1, 0) or b.limit not in ((2048,) if large else (512, 1000)) or b.result != result
                or len(args) < 2 or any(type(a) is not CoreExpr or a.tag != 1 for a in args[:2])
                or large and (args[0].value, args[1].value) not in WIDE_LAYOUTS
                or large and wire.endswith('.offset') and (len(args) != 5 or args[0].value != 19
                                                         or args[2].tag != 1 or args[2].value != 15)
                or not 1 <= args[0].value <= 512 or not 1 <= args[1].value <= min(
                    b.limit, self.frame_limit if args[0].value > 2 else 1000)
                or tuple(a.type for a in args) != b.parameters):
            raise CoreLoweringError(name, 'CAPABILITY_DENIED')
        return b.id

    def frame_read(self, bank, args, kind):
        self.split = True
        return _FrameRead(self.frame_service(bank + '.get', args, kind), args, kind)

    def value_effect(self, name, actuals):
        mode, signature = _VALUE_EFFECTS[name]
        result = TEXT if name in ('host.clock.text', 'host.menu.pop') or name.startswith('host.xml.') else I64
        b = self.grants.get(('effect', name))
        if (self.pure or b is None or b.mode != mode or b.permission != 4 or
                b.parameters != signature or b.result != result):
            raise CoreLoweringError(f'effect {name}', 'CAPABILITY_DENIED')
        _check(len(actuals) == len(signature), f'host arity {name}')
        args = tuple(_integer(self.expr(v)) if kind == I64 else self.expr(v)
                     for v, kind in zip(actuals, signature))
        _check(tuple(a.type for a in args) == signature, f'host signature {name}')
        self.split = True
        return _PendingCall(b.id, args, result)

    def axes(self, cell):
        # A bare axis such as MARK:ARG:column means a live ARG:0 read, not text.
        def axis(i, v):
            if isinstance(v, KeywordIndex):
                from .terms import _KEYWORD_AXIS, LIVE_COLUMNS
                _check((_KEYWORD_AXIS | LIVE_COLUMNS).get(cell.bank) == i, 'keyword dimension')
                return Builtin('keyword.' + cell.bank, (v.value,))
            return Slot(v, (0,)) if isinstance(v, str) else v.value if isinstance(v, Index) else v
        axes = tuple(_integer(self.expr(axis(i, v))) for i, v in enumerate(cell.indices))
        _check(all(v.type == I64 for v in axes), 'index type')
        return axes

    def call(self, call, *, expression=False, exact=None):
        _check(isinstance(call, (Call, Method)), 'dynamic call')
        target = self.targets.get(call.name.casefold())
        _check(target is not None and (exact is None or exact == target.unit.source_name),
               f'unknown or ambiguous core target {call.name}')
        if self.pure:
            _check(target.pure, f'impure target {call.name}')
        if expression or isinstance(call, Method):
            _check(target.unit.method is not None, f'impure target {call.name}')
        if isinstance(call, Method):
            _check(target.result == (TEXT if is_text(call) else I64), 'method return type')
        _check(len(call.args) <= len(target.parameters) == len(target.unit.params), 'call arity')
        args = []
        for i, param in enumerate(target.unit.params):
            actual = call.args[i] if i < len(call.args) else None
            if type(param) is _RoleInput:
                bank = 'TARGET' if target.unit.method else 'PLAYER'
                _check(actual is not None and not isinstance(actual, _FrameBorrow), f'required {bank} actual')
            elif param.default is None:
                _check(isinstance(actual, _FrameBorrow) and not self.pure and not target.pure,
                       'unproved static frame actual')
                suffix = 'frame.d.' + ('s' if actual.text else 'i') + '.bind'
                _check(any(o.kind == suffix and o.value[1:] == (actual.size, actual.columns, i+1)
                           for o in target.unit.ops), 'frame argument layout')
                args.append(self.expr(actual.number))
                continue
            arg = self.expr(param.default if actual is None else actual)
            args.append(_integer(arg) if target.parameters[i] == I64 else arg)
        _check(tuple(a.type for a in args) == target.parameters, 'call signature')
        return NodeRef(target.block, 1), tuple(args), target.result

    def format_integer(self, field):
        field = _integer(field)
        _check(field.type == I64, 'integer format field')
        if field.tag == 1:
            return self.expr(str(field.value))
        return CoreExpr(7, self.host('pure', 'TOSTR', (field,), TEXT), (field,), TEXT)

    def expr(self, value):
        if value is None:
            return _VOID
        if type(value) is bool:
            return CoreExpr(3, value, (), BOOL)
        if type(value) is int:
            _check(-(1 << 63) <= value < 1 << 63, 'i64 literal')
            return CoreExpr(1, value, (), I64)
        if isinstance(value, Literal):
            value = value.text
        if isinstance(value, str):
            value.encode('utf-8', 'strict')
            return CoreExpr(2, value, (), TEXT)
        if isinstance(value, Slot):
            _check(not isinstance(value, BareSlot), 'unbound bare array argument')
            if value.bank in _FRAME:
                return self.local(value)
            _check(value.bank.upper() not in _RANDOM, 'random read')
            args = self.axes(value)
            result = TEXT if is_text(value) else I64
            if value.bank.startswith('frame.'):
                return self.frame_read(value.bank, args, result)
            return CoreExpr(4, self.host('read', value.bank, args, result), args, result)
        if isinstance(value, Expr):
            args = tuple(map(self.expr, value.args))
            if value.op == 'predec':
                cell, = value.args
                _check(not self.pure and type(cell) is Slot and cell.bank == 'ARG'
                       and args[0].tag == 5 and args[0].type == I64, 'prefix argument')
                self.mutable_args.add(args[0].value)
                self.split = True
                return _PreDecrement(args)
            if value.op == '*' and is_text(value):
                args = tuple(map(_integer, args))
                name = 'text.mult.si' if args[0].type == TEXT else 'text.mult.is'
                return CoreExpr(7, self.host('pure', name, args, TEXT), args, TEXT)
            return _operator(value.op, args)
        if isinstance(value, _FindSnapshot):
            _check(not self.author and value.search.name == 'frame.d.s.find' and
                   all(w.dest.bank == 'frame.d.s' for w in value.writes), 'list search scratch')
            return _FindSnapshot(tuple(self.store(w, None) for w in value.writes), self.expr(value.search))
        if isinstance(value, _DtWrite):
            _check(not self.author and value.ids.name == 'host.dt_ids' and is_text(value.ids)
                   and type(value.capacity) is int and (1 <= value.capacity <= 1000 or
                       value.write.dest.bank in ('frame.d.i', 'frame.s.i') and 1 <= value.capacity <= self.frame_limit or
                       (value.write.dest.bank, value.capacity) in (('TEMP_LOG_ROWS', 10000), ('TEMP_MLOG_ROWS', 5000))),
                   'table ID destination')
            args = tuple(map(self.expr, value.ids.args))
            _check(tuple(a.type for a in args) == (TEXT, TEXT, TEXT), 'table ID operands')
            buffer, index = self.local(value.buffer), self.local(value.index)
            _check(buffer.type == TEXT and index.type == I64, 'table ID temporaries')
            bank = value.write.dest.bank
            if bank not in ('frame.d.i', 'frame.s.i'):
                grant = self.grants.get(('write', bank))
                if not grant or (grant.mode, grant.permission, grant.scope, grant.owner, grant.limit) != (3, 2, 4, 0, 0):
                    raise CoreLoweringError('table ID writer', 'CAPABILITY_DENIED')
            query = Effect(self.service(value.ids.name, 4, args, TEXT), args, buffer.value, None)
            self.split = True
            return _PendingIds(query, self.expr(value.total), index, self.expr(value.capacity),
                               self.store(value.write, None))
        if isinstance(value, _AxisTest):
            axis = self.expr(value.source)
            temp = self.local(value.temp)
            test = self.expr(value.test)
            _check(axis.type == temp.type and temp.type in (I64, TEXT) and test.type == BOOL, 'private axis binding')
            self.split = True
            return _PendingAxis(temp.value, (axis, test))
        if isinstance(value, (Choice, TextChoice, ConditionalText)):
            return _operator('?:', tuple(map(self.expr, (value.test, value.yes, value.no))))
        if isinstance(value, (PaddedLiteral, PaddedInteger, PaddedText)):
            # Only fold constant, language-independent widths. Percent fields
            # otherwise need the host's language-specific display length.
            raw = value.text if isinstance(value, PaddedLiteral) else value.value
            field = self.expr(raw)
            _check(type(value.width) is int and 0 <= value.width <= MAX_WIDTH and
                   value.align in (None, 'LEFT', 'RIGHT'), 'dynamic format width')
            # Every decimal integer occupies at least one column. A width of
            # zero also leaves a live text field (including an empty one) intact.
            if isinstance(value, PaddedInteger) and value.width <= 1:
                return self.format_integer(field)
            if not value.width and field.type == TEXT and not isinstance(value, PaddedInteger):
                return field
            _check(field.tag == 1 if isinstance(value, PaddedInteger) else
                   field.tag == 2 and field.value.isascii(), 'runtime format width')
            text = str(field.value)
            return self.expr(text.ljust(value.width) if value.align == 'LEFT' else text.rjust(value.width))
        if isinstance(value, Format):
            # A format used as a string operand (including conditional arms)
            # needs a real conversion. Plain Say templates keep live insertions.
            result = self.expr('')
            for item in value.fragments:
                part = self.expr(item)
                if part.type in (BOOL, I64):
                    part = self.format_integer(part)
                result = _operator('+', (result, part))
            return result
        if isinstance(value, Method):
            ref, args, result = self.call(value, expression=True)
            if self.targets[value.name.casefold()].pure:
                return CoreExpr(8, ref, args, result)
            self.split = True
            return _PendingCall(ref, args, result)
        if isinstance(value, Draw):
            _check(type(value.bound) is int and 0 < value.bound < 1 << 63, 'random bound')
            draw = self.value_effect('host.random', (value.bound,))
            if value.modulo is None:
                return draw
            # CompatiRAND draws from 0..32767 once, then takes the remainder.
            # RAND:0 is already a literal zero in the source compiler.
            _check(value.bound == 32768 and type(value.modulo) is int and
                   0 < value.modulo < 1 << 63, 'random modulo')
            return _operator('%', (draw, self.expr(value.modulo)))
        if isinstance(value, GetNum):
            value = Builtin('getnum.' + value.bank, (value.key,))
        if isinstance(value, CsvText):
            value = Builtin('CSVCSTR', (value.number, value.index))
        if isinstance(value, StyleRead) and value.name in ('GETCOLOR', 'GETSTYLE'):
            return CoreExpr(7, self.host('pure', value.name, (), I64), (), I64)
        if isinstance(value, Builtin):
            if value.name.startswith('host.ifrand.') or (value.name == 'CHKDATA' and ('effect', 'system.chkdata') in self.grants):
                name = 'system.chkdata' if value.name == 'CHKDATA' else value.name
                args = tuple(_integer(self.expr(arg)) for arg in value.args)
                self.split = True
                return _PendingCall(self.service(name, 4, args, I64), args, I64)
            if value.name in FRAME_SERVICES and value.name.endswith((
                    '.postinc', '.postdec', '.preinc', '.predec', '.range', '.match', '.find', '.last',
                    '.offset', '.qolexists', '.qolvalue', '.qolsort', '.msort', '.join', '.joinrest', '.captures')):
                args = tuple(_integer(self.expr(a)) for a in value.args)
                self.split = True
                pending = _FrameRead if FRAME_SERVICES[value.name][3] == 1 else _PendingCall
                result = FRAME_SERVICES[value.name][1]
                return pending(self.frame_service(value.name, args, result), args, result)
            if value.name.startswith('bulk.'):
                from .binary_pack import _bulk_signature
                args = tuple(_integer(self.expr(a)) for a in value.args)
                _check(_bulk_signature(value.name) == (tuple(a.type for a in args), I64, 4, 4, 1), 'array query')
                self.split = True
                return _PendingCall(self.service(value.name, 4, args, I64), args, I64)
            if value.name.startswith(('dt.', 'map.', 'qol.', 'dispatch.')):
                if self.author and value.name.startswith(('qol.w52.boot22_sprite.', 'qol.w52.boot22_list.')):
                    raise CoreLoweringError(value.name, 'CAPABILITY_DENIED')
                signature = native_signature(value.name)
                _check(signature and len(value.args) == len(signature[0]), 'invalid typed service')
                params, result, mode = signature
                if value.name.startswith('map.'):
                    from .terms import map_writes
                    for write in map_writes(value.name):
                        grant = self.grants.get(('write', write[6:]))
                        if not grant or (grant.mode, grant.permission, grant.scope, grant.owner, grant.limit) != (3, 2, 4, 0, 0):
                            raise CoreLoweringError('map destination', 'CAPABILITY_DENIED')
                args = tuple(_integer(self.expr(a)) if t == I64 else self.expr(a)
                             for a, t in zip(value.args, params))
                _check(tuple(a.type for a in args) == params, 'service operand type')
                self.split = True
                return _PendingCall(self.service(value.name, mode, args, result), args, result)
            wire = pure_wire(value)
            if value.name == 'GROUPMATCH' and ('pure', wire) not in self.grants:
                args = tuple(_integer(self.expr(a)) for a in value.args)
                _check(2 <= len(args) <= 256 and args[0].type in (I64, TEXT) and
                       all(a.type == args[0].type for a in args), 'GROUPMATCH operands')
                self.split = True
                return _GroupMatch(args)
            if value.name == 'GCREATED':
                return self.value_effect('host.gcreated', value.args)
            if value.name in ('host.bgi', 'host.bitmap_cache') or value.name.startswith(('host.xml.', 'host.menu.')) and value.name in _VALUE_EFFECTS:
                return self.value_effect(value.name, value.args)
            if value.name == 'GETTIMES':
                return self.value_effect('host.clock.text', value.args)
            if value.name == 'GETTIME':
                return self.value_effect('host.clock', value.args)
            if value.name == 'GETMILLISECOND':
                return self.value_effect('host.clock.ms', value.args)
            if value.name in ('host.firsttime', 'host.once', 'host.random', 'host.random_range'):
                return self.value_effect(value.name, value.args)
            if value.name.startswith('host.'):
                raise CoreLoweringError(value.name, 'CAPABILITY_DENIED')
            _check(value.name.upper() not in _RANDOM, 'random builtin')
            args = tuple(map(self.expr, value.args))
            binding = self.grants.get(('pure', wire))
            if wire == 'GETANIMETIMER' and (self.author or self.pure or args or not binding
                    or (binding.mode, binding.scope, binding.permission, binding.owner, binding.limit) != (1, 1, 4, 0, 0)):
                raise CoreLoweringError(wire, 'CAPABILITY_DENIED')
            if wire in VARIABLE_READS and (self.author or not binding
                    or pure_signature(wire) != (binding.parameters, binding.result)
                    or (binding.mode, binding.scope, binding.permission, binding.owner, binding.limit) != (1, 1, 4, 0, 0)):
                raise CoreLoweringError(wire, 'CAPABILITY_DENIED')
            if binding and len(binding.parameters) == len(args):
                args = tuple(_integer(a) if t == I64 else a for a, t in zip(args, binding.parameters))
            result = TEXT if is_text(value) else I64
            return CoreExpr(7, self.host('pure', wire, args, result), args, result)
        raise CoreLoweringError(f'unsupported expression {type(value).__name__}')

    def template(self, value):
        if value is None:
            return ()
        items = value.fragments if isinstance(value, Format) else (value,)
        parts = []
        for item in items:
            expr = _integer(self.expr(item))
            _check(expr.type != VOID, 'void template segment')
            parts.append(Segment(1, expr.value) if expr.tag == 2 else Segment(2, expr))
        return tuple(parts)

    def store(self, store, next_ref, *, capture=None, single_cell=False):
        _check(isinstance(store, (Store, TextStore)), 'invalid store')
        return self.assign(store.dest, self.expr(store.value), next_ref, capture=capture,
                           operator=store.operator if isinstance(store, Store) else '=',
                           single_cell=single_cell or isinstance(store, Store) and store.plus_value)

    def assign(self, dest, rhs, next_ref, *, operator='=', capture=None, single_cell=False):
        if not is_text(dest):
            rhs = _integer(rhs)
        if dest.bank in _FRAME:
            local = self.local(dest)
            if operator != '=':
                _check(operator.endswith('='), 'unknown update')
                rhs = _operator(operator[:-1], (local, rhs))
            _check(local.type == rhs.type, 'assignment type')
            return Effect(0, (rhs,), local.value, next_ref)
        axes = self.axes(dest)
        kind = TEXT if is_text(dest) else I64
        if operator != '=':
            _check(operator.endswith('=') and not is_text(dest), 'unknown update')
            if any(type(i) is not int for i in dest.indices):
                # PlusValue and character-update bind once. For a binary update
                # only coalesce stable axes across a side-effect-free RHS.
                # Immediate indices and caller-owned scalar slots cannot be
                # changed by a nested by-value call. Never assume that for host reads.
                local_axes = (dest.bank in ('CUP', 'CDOWN', 'A', 'I')
                              and all(axis.tag in (1, 5) for axis in axes))
                # E may resolve an ordinary binary update twice. A linked
                # integer projection of a fixed frame cell is repeatable across
                # a read-only RHS; purity alone does not exclude live queries.
                projection = False
                if (dest.bank.startswith('erh.') and len(axes) == 1 and axes[0].tag == 8
                        and isinstance(dest.indices[0], Index) and type(dest.indices[0].value) is Method
                        and len(axes[0].args) == 1 and isinstance(axes[0].args[0], _FrameRead)
                        and all(a.tag == 1 for a in axes[0].args[0].args)):
                    target = self.targets[dest.indices[0].value.name.casefold()]
                    ops = target.unit.ops
                    if target.parameters == (I64,) and len(ops) == 1 and ops[0].kind == 'return-method':
                        expr = ops[0].value
                        projection = (isinstance(expr, Expr) and expr.op == '/' and len(expr.args) == 2
                                      and expr.args[0] == target.unit.params[0].dest
                                      and type(expr.args[1]) is int and expr.args[1] > 0)
                # A relocated frame GET/offset is a read, not an arbitrary
                # pending call. Only coalesce if both axes and RHS are reads.
                frame_axes = (any(isinstance(a, _FrameRead) for a in axes)
                              and all(_read_only_rhs(a) and a.tag in (1, 5) or
                                      isinstance(a, _FrameRead) and all(x.tag in (1, 5) for x in a.args)
                                      for a in axes))
                _check(capture and (single_cell or local_axes or (stable_index(dest) or projection or frame_axes) and _read_only_rhs(rhs)),
                       'unproven compound write axes')
                axes = tuple(a if type(i) is int else capture(a) for i, a in zip(dest.indices, axes))
            old = (self.frame_read(dest.bank, axes, kind) if dest.bank.startswith('frame.') else
                   CoreExpr(4, self.host('read', dest.bank, axes, kind), axes, kind))
            rhs = _operator(operator[:-1], (old, rhs))
        return self.host_store(dest, axes, rhs, next_ref)

    def host_store(self, dest, axes, rhs, next_ref):
        kind = TEXT if is_text(dest) else I64
        _check(not self.pure and rhs.type == kind, 'impure or unsupported host assignment')
        args = (*axes, rhs)
        if dest.bank.startswith('frame.'):
            self.split |= axes[-1].tag != 1
            return Effect(self.frame_service(dest.bank + '.set', args), args, 0, next_ref)
        return Effect(self.host('write', dest.bank, args, VOID), args, 0, next_ref)


def lower_expr(value, *, bindings=()) -> CoreExpr:
    body = _Body({}, _bindings(bindings))
    result = body.expr(value)
    _check(not body.split, 'effects need a statement continuation')
    return result


_IF = {'if', 'if-flag', 'elseif'}
_DISPATCH = {'try-form', 'try-catch-form', 'call-form'}
_NF = {'timed-int-nofocus': 3, 'timed-text-nofocus': 4}
_MARKERS = {'catch', 'end-catch', 'else', 'end', 'default', 'end-select', 'do', 'local-label', 'local-point'}
_LABELS = {'local-label', 'local-point'}
_PRINT_EFFECTS = {'format-c', 'format-lc', 'format-ck', 'format-lck', 'format-cd', 'format-lcd',
                  'reuse-line', 'custom-bar', 'single-format'}
_PAUSE = {'pause-line', 'default-pause-line', 'print-string-wait'}
_OUTPUT = {'text', 'format', 'print-string', 'print-string-line', 'print-string-wait', 'line', 'sif-line', 'newline',
           'default-text', 'default-line', 'pause-line', 'default-pause-line'}
_POOLS = {'data-groups', 'data-groups-line', 'data-groups-wait',
          'data-groups-d', 'data-groups-d-line', 'data-groups-d-wait'}
_WAIT = {**_NF, 'wait': 1, 'button-input-int': 3, 'input-int': 3, 'input-text': 4, 'timed-int': 3, 'timed-text': 4,
         'timed-one-text': 4, 'timed-input': 3, 'timed-wait': 1, 'wait-any-key': 1, 'force-wait': 1}


_BUTTONS = {'button', 'button-c', 'button-lc'}


def button_layout(ops):
    # Only the old contiguous PRINTBUTTON + INPUT pattern is an option list.
    # A marker (even a zero-width label) or a styled cell ends that pattern.
    folded, standalone = {}, {}
    start = None
    for i, op in enumerate(ops, 1):
        if op.kind in _BUTTONS:
            if start is None:
                start = i
            continue
        if start is not None:
            if (op.kind in ('input-int', 'input-text', 'timed-int', 'timed-text', *_NF)
                    and all(b.kind == 'button' for b in ops[start-1:i-1])):
                folded[i] = ops[start-1:i-1]
            else:
                standalone.update((j, ops[j-1]) for j in range(start, i))
            start = None
    if start is not None:
        standalone.update((j, ops[j-1]) for j in range(start, len(ops)+1))
    return folded, standalone


def button_wire(op):
    _check(isinstance(op.value, Button), 'untyped button')
    return op.kind + ('.s' if is_text(op.value.value) else '.i')


def _flow(ops):
    """One-based operation positions. Fallthrough skips sibling arms, unlike a false guard."""
    stack, labels, jumps, alternate, selectors = [], {}, {}, {}, {}
    for i, op in enumerate(ops, 1):
        k = op.kind
        if k in _LABELS:
            key = canonical_key(op.value)
            _check(key not in labels, 'duplicate label')
            labels[key] = i
        elif k == 'catch':
            _check(stack and stack[-1][0] == 'try-catch-form' and not stack[-1][2], 'unmatched catch')
            stack[-1][2].append(i)
        elif k == 'end-catch':
            _check(stack and stack[-1][0] == 'try-catch-form' and stack[-1][2], 'unmatched end-catch')
            _, first, (miss,) = stack.pop()
            alternate[first] = miss
            jumps[miss] = i + 1
        elif k in ('if', 'if-flag', 'select', 'try-catch-form') or k in LOOP_PAIRS.values():
            stack.append((k, i, []))
        elif k in ('elseif', 'else', 'case', 'default'):
            allowed = ('select',) if k in ('case', 'default') else ('if', 'if-flag')
            _check(stack and stack[-1][0] in allowed, f'unmatched {k}')
            _, first, arms = stack[-1]
            _check(not arms or ops[arms[-1]-1].kind not in ('else', 'default'), 'arm after fallback')
            arms.append(i)
            if k == 'case':
                selectors[i] = first
        elif k in ('end', 'end-select'):
            _check(stack and stack[-1][0] in (('select',) if k == 'end-select' else ('if', 'if-flag')),
                   f'unmatched {k}')
            _, first, arms = stack.pop()
            for prev, following in zip([first, *arms], [*arms, i]):
                alternate[prev] = following
                if following != i:
                    jumps[following] = i + 1
        elif k in ('break', 'continue'):
            loop = next((s for s in reversed(stack) if s[0] in LOOP_PAIRS.values()), None)
            _check(loop and loop[0] == op.value, f'unbound {k}')
            loop[2].append(i)
        elif k in LOOP_PAIRS:
            _check(stack and stack[-1][0] == LOOP_PAIRS[k], f'unmatched {k}')
            _, first, exits = stack.pop()
            alternate[first] = i + 1
            alternate[i] = first
            for site in exits:
                if k in ('next', 'rend'):
                    alternate[site] = first  # BREAK also advances this counter once.
                else:
                    alternate[site] = i + 1 if ops[site-1].kind == 'break' else first if k == 'wend' else i
    _check(not stack, 'unclosed control flow')
    return labels, jumps, alternate, selectors


def _pending(expr):
    return isinstance(expr, (_PendingCall, _PendingAxis, _PendingIds, _FindSnapshot, _GroupMatch, _PreDecrement)) or any(map(_pending, expr.args))


def _split_calls(nodes, block, types, grants, mutable_args):
    """Keep each original node number as the head of its expanded statement.

    Back edges, entry points, pool picks and skipped arms therefore all enter
    precisely the same prelude. Appended nodes inherit that statement's spans.
    """
    def reserve():
        nodes.append(None)
        return NodeRef(block, len(nodes))

    def put(tag, value):
        nodes[here.node - 1] = CoreNode(tag, source, None, value)

    def temp(kind):
        types.append(kind)
        return CoreExpr(5, len(types), (), kind)

    pending = _pending

    def capture(expr):
        nonlocal here
        if expr.tag in (0, 1, 2, 3) or expr.tag == 5 and expr.value not in mutable_args:
            return expr
        slot, after = temp(expr.type), reserve()
        put(5, Effect(0, (expr,), slot.value, after))
        here = after
        return slot

    def ordered(args):
        # Snapshot earlier reads, computations (including errors), and pure calls
        # before later writes. Leave the suffix to the core's own evaluator.
        last = next((i for i in reversed(range(len(args))) if pending(args[i])), -1)
        if last < 0:
            return args
        return tuple(capture(split(a)) if i < last else split(a) if i == last else a
                     for i, a in enumerate(args))

    def split(expr):
        nonlocal here
        if isinstance(expr, _PreDecrement):
            # LocalInt1DVariableToken.PlusValue saturates; the ordinary Core
            # subtraction must never see MinValue - 1, even in a lazy arm.
            cell, = expr.args
            before = capture(cell)
            minimum = CoreExpr(1, -(1 << 63), (), I64)
            minus = _operator('-', (before, CoreExpr(1, 1, (), I64)))
            result = capture(_operator('?:', (_operator('==', (before, minimum)), minimum, minus)))
            after = reserve()
            put(5, Effect(0, (result,), cell.value, after))
            here = after
            return result
        if isinstance(expr, _PendingAxis):
            axis = split(expr.args[0])
            after = reserve()
            put(5, Effect(0, (axis,), expr.destination, after))
            here = after
            return split(expr.args[1])
        if isinstance(expr, _FindSnapshot):
            # Only literal offsets and authenticated reads. Don't move these
            # across an ELSEIF, a lazy arm, or the RHS of a store.
            for write in expr.writes:
                after = reserve()
                put(5, write._replace(next=after))
                here = after
            return split(expr.search)
        if isinstance(expr, _PendingIds):
            # We enter only after DT_EXIST. Finish filter then sort before the
            # single host call; the returned text and loop state are frame-local.
            args = ordered(expr.query.args)
            after = reserve()
            put(5, expr.query._replace(args=args, next=after))
            here = after
            total = capture(expr.total)
            index = expr.index
            head, write, advance, done = reserve(), reserve(), reserve(), reserve()
            put(5, Effect(0, (_ZERO,), index.value, head))
            here = head
            guard = _operator('&&', (_operator('<', (index, total)), _operator('<', (index, expr.capacity))))
            put(2, Branch(((guard, write),), done))
            here = write
            put(5, expr.write._replace(next=advance))
            here = advance
            step = _operator('+', (index, CoreExpr(1, 1, (), I64)))
            put(5, Effect(0, (step,), index.value, head))
            here = done
            return total
        if isinstance(expr, _GroupMatch):
            # One base read. Evaluate all candidates, including duplicates, in
            # order. A balanced sum keeps 256 operands within the v1 depth bound.
            base = capture(split(expr.args[0]))
            counts = [_integer(_operator('==', (base, a))) for a in ordered(expr.args[1:])]
            while len(counts) > 1:
                counts = [_operator('+', (a, b)) for a, b in zip(counts[::2], counts[1::2])] + (
                    counts[-1:] if len(counts) % 2 else [])
            return counts[0]
        if isinstance(expr, _PendingCall):
            args = ordered(expr.args)
            slot, after = temp(expr.type), reserve()
            if isinstance(expr.value, NodeRef):
                put(7, CoreCall(expr.value, args, slot.value, after))
            else:
                put(5, Effect(expr.value, args, slot.value, after))
            here = after
            return slot
        if expr.tag == 6 and expr.value in (12, 13, 16) and any(map(pending, expr.args[1:])):
            test = split(expr.args[0])
            yes, no, join = reserve(), reserve(), reserve()
            put(2, Branch(((test, yes),), no))
            if expr.value == 16:
                arms = expr.args[1:]
            elif expr.value == 12:
                arms = expr.args[1], CoreExpr(3, False, (), BOOL)
            else:
                arms = CoreExpr(3, True, (), BOOL), expr.args[1]
            slot = temp(expr.type)
            for start, arm in zip((yes, no), arms):
                here = start
                value = split(arm)
                put(5, Effect(0, (value,), slot.value, join))
            here = join
            return slot
        args = ordered(expr.args)
        return expr if args is expr.args else CoreExpr(expr.tag, expr.value, args, expr.type)

    def template(parts, save=False):
        values = tuple(p.value for p in parts if p.tag == 2)
        terms = iter(ordered(values))
        return tuple(p if p.tag != 2 else p._replace(value=capture(next(terms)) if save else next(terms))
                     for p in parts)

    frame_writes = {b.id for b in grants.values() if b.name.endswith('.set')
                    and (b.name in FRAME_SERVICES or b.name in WIDE_SERVICES)}
    writes = frame_writes | {b.id for b in grants.values() if b.access == 'write'}
    for index in range(len(nodes)):
        node = nodes[index]
        here, source, value = NodeRef(block, index + 1), node.sources, node.value
        if isinstance(value, Branch):
            if not any(pending(test) for test, _ in value.arms):
                continue
            for n, (test, target) in enumerate(value.arms, 1):
                guard = split(test)
                other = value.otherwise if n == len(value.arms) else reserve()
                put(2, Branch(((guard, target),), other))
                here = other
            continue
        if isinstance(value, Return):
            value = value._replace(value=split(value.value))
        elif isinstance(value, (CoreCall, Effect)):
            args = value.args
            if isinstance(value, Effect) and value.capability in writes and (
                    any(map(pending, args)) or value.capability in frame_writes and args[2].tag != 1):
                # SET evaluates its RHS before resolving the destination axes.
                rhs = capture(split(args[-1]))
                args = (*ordered(args[:-1]), rhs)
            else:
                args = ordered(args)
            value = value._replace(args=args)
        elif isinstance(value, Say):
            value = value._replace(template=template(value.template))
        elif isinstance(value, Interact):
            # Buttons precede INPUT in source order, caption before selection value.
            if any(pending(o.value) or any(p.tag == 2 and pending(p.value) for p in o.label)
                   for o in value.options) or pending(value.deadline) or pending(value.default_value):
                options = tuple(o._replace(label=template(o.label, True), value=capture(split(o.value)))
                                for o in value.options)
                deadline, fallback = ordered((value.deadline, value.default_value))
                value = value._replace(options=options, deadline=deadline, default_value=fallback)
        put(node.tag, value)


def _native_reachable(nodes, block, ops, labels, ref, *, single_entry):
    # Validate even disconnected components before discarding anything. Calls
    # enter an already linked block at 1; only their continuation is local.
    edges = []
    for node in nodes:
        step = node.value
        if isinstance(step, Branch):
            dests = (*(dest for _, dest in step.arms), step.otherwise)
        elif isinstance(step, Pool):
            dests = tuple(dest for _, dest in step.groups)
        elif isinstance(step, Interact):
            dests = (*(o.target for o in step.options), step.accepted,
                     *(e for e in (step.retry, step.expired, step.refresh) if e is not None))
        elif isinstance(step, (Say, Effect, CoreCall)):
            dests = (step.next,)
        else:
            _check(isinstance(step, Return), 'unknown core successor')
            dests = ()
        for edge in dests:
            _check(isinstance(edge, NodeRef) and edge.block == block and 1 <= edge.node <= len(nodes),
                   'invalid local successor')
        edges.append(dests)

    pending, seen = [NodeRef(block, 1)], set()
    while pending:
        edge = pending.pop()
        if edge not in seen:
            seen.add(edge)
            pending.extend(edges[edge.node - 1])
    if len(seen) == len(nodes):
        return nodes

    # Keep each real entry. A live TRY elsewhere in the function doesn't make
    # a disconnected NEXT reachable. Its hit/miss edges are already in the
    # graph above. CATCH itself is a marker which normal fallthrough skips.
    # When the linker proves the header is the only entry, local labels
    # have no callers except the already checked edges. A disconnected
    # GOTO cycle after RETURN cannot make a second entry into this block.
    _check(single_entry or all(ref(i) in seen for i in labels.values()), 'unreachable core records')
    for i, op in enumerate(ops, 1):
        if op.kind == 'catch':
            _check(ref(i + 1) in seen, 'unreachable catch entry')
        elif op.kind.startswith('try') or op.kind in _DISPATCH or op.routes is not None:
            _check(ref(i) in seen, 'unreachable dispatch entry')
    order = sorted(seen)
    moved = {old: NodeRef(block, i) for i, old in enumerate(order, 1)}
    for i, node in enumerate(nodes, 1):
        wait = node.value
        if not isinstance(wait, Interact) or NodeRef(block, i) in seen:
            continue
        # Only the full linker can prove the sole entry of a native procedure.
        # An ordinary WAIT/INPUT outside its complete CFG can never be parked.
        # Timers, buttons and host continuation sites retain their own identity.
        _check(single_entry and 1 <= wait.wait_id <= len(ops), 'unreachable core records')
        op = ops[wait.wait_id - 1]
        _check(op.kind in ('wait', 'input-int') and op.value is None and node.sources == (op.at,)
               and wait == Interact(wait.wait_id, _WAIT[op.kind], 0, (), _VOID, _VOID, (),
                                    wait.accepted, None, None, None), 'unreachable core records')
    kept = []
    for old in order:
        node = nodes[old.node - 1]
        step = node.value
        if isinstance(step, Branch):
            step = Branch(tuple((test, moved[dest]) for test, dest in step.arms), moved[step.otherwise])
        elif isinstance(step, Pool):
            step = step._replace(groups=tuple((n, moved[dest]) for n, dest in step.groups))
        elif isinstance(step, Interact):
            options = tuple(o._replace(target=moved[o.target]) for o in step.options)
            step = step._replace(options=options, accepted=moved[step.accepted], retry=moved.get(step.retry),
                                 expired=moved.get(step.expired), refresh=moved.get(step.refresh))
        elif isinstance(step, (Say, Effect, CoreCall)):
            step = step._replace(next=moved[step.next])
        kept.append(CoreNode(node.tag, node.sources, node.entry, step))
    return kept


# Only two dynamic integer banks have a verified declaration. The linker and
# both loaders independently check the original owner, source and caller chain.
WIDE_LAYOUTS = {(19, 1500): (100, 15), (10, 1200): (1200,)}
WIDE_SERVICES = {'wide.' + n[6:]: (args, result, mode, 2)
                 for n, (args, result, mode, _) in FRAME_SERVICES.items()
                 if n.startswith('frame.d.i.') and not n.endswith(
                     ('.bind', '.lend', '.preinc', '.predec', '.postinc', '.postdec', '.join', '.joinrest',
                      '.sort', '.sortrest', '.qolsort', '.msort'))}


def _compile(target, targets, grants, *, title_load=False, phase_sites=None, wide_frame=False, store_return=False,
             single_entry=False):
    from .binary_pack import system_port
    from .wait_intent import identify_waits
    from .compiler import DENIED_SITES, TIER_OWNERS, K49_DENIED

    unit, block = target.unit, target.block
    signature, params, result = target.signature, target.parameters, target.result
    body = _Body(targets, grants, unit)
    body.pure = target.pure
    if wide_frame and not unit.author:
        body.frame_limit = 2048
    for n, p in enumerate(unit.params, 1):
        if type(p) is _RoleInput:
            from .w3_boot22_io_gfx import PLAYER_INPUT
            bank = 'TARGET' if unit.method else 'PLAYER'
            entry = (Op('store', Store(Slot(bank, (0,)), p.dest), unit.header) if unit.method else
                     Op(PLAYER_INPUT, p.dest, unit.header))
            _check(not unit.author and not body.pure and len(unit.params) == 1 and unit.ops
                   and p.default is None and p.dest.bank == 'LOCAL' and unit.ops[0] == entry,
                   f'unbound {bank} parameter')
        elif p.default is None:
            _check(not unit.author and not body.pure and any(o.kind in ('frame.d.i.bind', 'frame.d.s.bind')
                   and o.value[3] == n for o in unit.ops), 'unbound frame parameter')
        _check(body.local(p.dest).value == n, 'duplicate parameter')
    ops = unit.ops
    if unit.ordered_compounds and not unit.author:
        # SP_SET's binary source reads the address before the RHS. Its write
        # resolves the destination again afterwards; PlusValue binds only once.
        ops = tuple(op._replace(value=op.value.ordered_set())
                    if op.kind == 'store' and type(op.value) is Store and op.value.operator != '='
                    and op.value.dest.bank not in _FRAME and any(type(a) is not int for a in op.value.dest.indices)
                    else op for op in ops)
    native_proc = not unit.author and not unit.method and unit.native_end is not None
    store_return = native_proc or store_return and not unit.author and not unit.method
    # Do not emit a structural RETURNF behind an unconditional edge. Resolve
    # end-of-body like any other successor, using the declared method type.
    if unit.adapted_return:
        _check(unit.native_method_tail(), 'unproved method falloff')
        ops = ops[:-1]
    elif (unit.method and len(ops) > 1 and ops[-1].kind in _RETURNS and ops[-1].at == ops[-2].at
            and _returns_on_all_branches(list(ops[:-1]))):
        ops = ops[:-1]
    labels, jumps, alternate, selectors = _flow(ops)
    waits = {w.operation_index: w for w in identify_waits(ops)}
    buttons, standalone = button_layout(ops)
    _check(not unit.author or not standalone, 'unbound buttons')
    # Buffered buttons can outlive a callee. Never interpret their authored
    # values as synthetic option IDs at a later ERB wait in the same package.
    if buttons and not unit.author and all(('effect', button_wire(b)) in grants
                                           for group in buttons.values() for b in group):
        for end, group in buttons.items():
            standalone.update(enumerate(group, end - len(group)))
        buttons = {}
    numbers = {}
    count = 0
    for i, op in enumerate(ops, 1):
        if op.kind in _MARKERS:
            continue
        if op.kind in _BUTTONS:
            _check(isinstance(op.value, Button), 'untyped button')
            if i not in standalone:
                continue
        numbers[i] = count + 1
        count += 1
        if op.kind in _DISPATCH and phase_sites and isinstance(phase_sites.get(op.at), tuple):
            count += 3  # capture the actual key once, guard, sealed refusal
        if op.kind in _BIT_WRITES:
            _check(isinstance(op.value, BitWrite) and op.value.bits and isinstance(op.value.dest, Slot)
                   and not is_text(op.value.dest) and not body.pure, 'invalid bit write')
            count += sum(2 if checked_bit(bit) else 4 for bit in op.value.bits) - 1
        if not unit.author and op.kind in _PRINT_EFFECTS | {'return-values', 'print-values', 'method-display'}:
            count += 1
        if not unit.author and op.kind == 'replace-result':
            count += 3  # base, pattern, regex validation, then replacement + write
        if not unit.author and op.kind == 'string-data-groups':
            _check(isinstance(op.value, DataGroups) and op.value.groups and all(op.value.groups)
                   and isinstance(op.value.dest, Slot) and is_text(op.value.dest), 'string data shape')
            count += len(op.value.groups)
        if store_return and op.kind == 'return':
            count += 1 if type(op.value) is int else 2  # write + optional evaluated temporary
        if op.kind in _PAUSE or op.kind in _DISPATCH or op.kind in ('jump', 'tryjump', 'form-jump', 'force-wait', 'wait-any-key', 'print-rect'):
            count += 1
        if (isinstance(op.value, Store) and op.value.operator != '=' and
                op.kind in ('store', 'character-update') and op.value.dest.bank not in _FRAME):
            count += sum(type(a) is not int for a in op.value.dest.indices)
        if op.kind == 'select' and type(op.value) is Store:
            count += 3 + sum(type(a) is not int for a in op.value.dest.indices)
        if op.kind in _WAIT and op.kind.startswith('timed-'):
            marker = wait_marker(op.kind, op.value)
            count += int(marker is not None)
            if len(op.value) > 2 and waits[i].timing & 1:
                count += 3  # sample time/default, then pass presentation settings
            elif marker == 'host.wait_expiry_only' and type(op.value[0]) is not int:
                count += 1  # sample an effectful delay before the marker
        if op.kind in ('for', 'repeat'):
            _check(isinstance(op.value, Counted), 'unproven loop stride')
            step = op.value.step
            live = type(step) in (Slot, Expr) or type(step) is Builtin and step.name in COUNT_EXTREMA
            _check(type(step) is int and step != 0 or op.kind == 'for' and not unit.author and live,
                   'unproven loop stride')
            count += 2 + live  # counter, limit, optional step, test
        if op.kind in ('times', 'append-text'):
            dest = op.value[0]
            _check(isinstance(dest, Slot) and not isinstance(dest, BareSlot), 'update destination')
            if dest.bank not in _FRAME:
                count += sum(type(axis) is not int for axis in dest.indices)
        if op.kind in _POOLS:
            pool = op.value
            _check(isinstance(pool, DataGroups) and pool.groups and all(pool.groups), 'empty pool')
            _check(not unit.author or pool.dest is None and not op.kind.startswith('data-groups-d'),
                   'native print-data only')
            if pool.dest is not None:
                _check(isinstance(pool.dest, Slot) and not isinstance(pool.dest, BareSlot) and not is_text(pool.dest),
                       'print-data destination')
                count += len(pool.groups)
            count += sum(map(len, pool.groups)) + int(not unit.author)  # native SkipPrint guard
            if op.kind.endswith('-wait'):
                count += 1

    fallthrough = False

    def ref(i, *, direct=False):
        nonlocal fallthrough
        _check(type(i) is int and 0 < i <= len(ops) + 1, f'invalid target {i}')
        while i <= len(ops):
            if not direct and i in jumps:
                i = jumps[i]
            elif i in numbers:
                return NodeRef(block, numbers[i])
            else:
                i += 1
            direct = False
        _check(i == len(ops) + 1, f'invalid target {i}')
        if result == VOID or native_proc and result == I64 or unit.adapted_return:
            fallthrough = True
            return NodeRef(block, count + 1)
        raise CoreLoweringError(f'missing successor in {unit.name}')

    def false_edge(i):
        arm = alternate[i]
        return ref(arm, direct=True) if ops[arm-1].kind in ('elseif', 'case') else ref(arm + 1)

    nodes, selected, loops = [], {}, {}
    for i, number in numbers.items():
        op = ops[i-1]
        k, v = op.kind, op.value
        if unit.method:
            _check(k in _IF | _RETURNS | _METHOD_OPS or not body.pure and (
                k in _PRINT_EFFECTS or k in ('string-data-groups', 'replace-result', 'print-values', 'method-display') or
                not unit.author and k in ('foreground', 'reset-foreground', 'debug-format-line', 'debug-clear') or
                k in _BIT_WRITES or k.startswith(('host.', 'fill.', 'bulk.', 'tooltip-')) or k in ('set-font', 'times', 'throw') or k in FRAME_SERVICES or k in _OUTPUT - _PAUSE or k in GRAPHICS or
                k in ('text-bgc-on', 'text-bgc-off', 'redraw', 'get-time', 'print-rect', 'sprite-create', 'plain-text', 'plain-format', 'html-buffer', 'html-print', 'html-printc', 'html-printlc', 'add-bold', 'add-italic')), f'impure {k}')
        sources = (*[b.at for b in buttons.get(i, ())], op.at)

        def emit(tag, value):
            nodes.append(CoreNode(tag, sources, None, value))

        def capture(value):
            body.types.append(value.type)
            emit(5, Effect(0, (value,), len(body.types), NodeRef(block, len(nodes)+2)))
            return CoreExpr(5, len(body.types), (), value.type)

        if k in _IF:
            test = body.expr(Slot('FLAG', (v,)) if k == 'if-flag' else v)
            emit(2, Branch(((_condition(test), ref(i+1)),), false_edge(i)))
        elif k == 'select':
            if type(v) is Store:
                cell = v.dest
                _check(not unit.method and not unit.author and cell.bank == 'CFLAG' and len(cell.indices) == 2
                       and stable_index(cell) and v.operator in ('+=', '-=') and v.value == 1, 'postfix selector')
                axes = tuple(a if type(idx) is int else capture(a)
                             for idx, a in zip(cell.indices, body.axes(cell)))
                old = capture(CoreExpr(4, body.host('read', cell.bank, axes, I64), axes, I64))
                # E IncrementAfterInt returns SafeSubtract(PlusValue(1), 1),
                # not the pre-write value at the saturated endpoint.
                inc = v.operator == '+='
                limit = body.expr((1 << 63) - 1 if inc else -(1 << 63))
                step = _operator(v.operator[0], (old, body.expr(1)))
                new = capture(_operator('?:', (_operator('==', (old, limit)), limit, step)))
                emit(5, body.host_store(cell, axes, new, NodeRef(block, len(nodes)+2)))
                expr = _operator('-' if inc else '+', (new, body.expr(1)))
            else:
                expr = body.expr(v)
            _check(expr.type != VOID and alternate[i] == i+1, 'invalid selection')
            body.types.append(expr.type)
            selected[i] = CoreExpr(5, len(body.types), (), expr.type)
            emit(5, Effect(0, (expr,), len(body.types), false_edge(i)))
        elif k == 'case':
            cell = selected[selectors[i]]
            arms = []
            for item in v:
                if isinstance(item, CaseTest):
                    test = _operator(item.operator, (cell, body.expr(item.value)))
                elif isinstance(item, Inclusive):
                    test = _operator('&&', (_operator('>=', (cell, body.expr(item.low))),
                                           _operator('<=', (cell, body.expr(item.high)))))
                else:
                    test = _operator('==', (cell, body.expr(item)))
                arms.append((test, ref(i+1)))
            _check(arms, 'empty case')
            emit(2, Branch(tuple(arms), false_edge(i)))
        elif k in ('local-edge', 'local-goto'):
            emit(2, Branch((), ref(labels.get(canonical_key(v)))))
        elif k == 'try-miss':
            _check(v is None and not unit.method, 'invalid TRY miss')
            emit(2, Branch((), ref(i+1)))
        elif k in ('for', 'repeat'):
            # E sets the counter before sampling the limit and then the step.
            # Only the comparison is repeated on a NEXT or CONTINUE edge.
            emit(5, body.store(Store(v.counter, v.start), NodeRef(block, number+1)))
            limit = capture(body.expr(v.limit))
            step = body.expr(v.step)
            _check(limit.type == step.type == I64, 'counter bound or step')
            counter = body.expr(v.counter)
            if type(v.step) is int:
                test = _operator('<' if v.step > 0 else '>', (counter, limit))
            else:
                step = capture(step)
                forward = _operator('&&', (_operator('>', (step, _ZERO)), _operator('<', (counter, limit))))
                backward = _operator('&&', (_operator('<', (step, _ZERO)), _operator('>', (counter, limit))))
                test = _operator('||', (forward, backward))
            loops[i] = NodeRef(block, len(nodes) + 1), step
            emit(2, Branch(((test, ref(i+1)),), ref(alternate[i])))
        elif k in ('next', 'rend') or k in ('break', 'continue') and v in ('for', 'repeat'):
            head = alternate[i]
            test_ref, step = loops[head]
            dest = ref(alternate[head]) if k == 'break' else test_ref
            emit(5, body.assign(ops[head-1].value.counter, step, dest, operator='+='))
        elif k in ('continue', 'break', 'wend'):
            emit(2, Branch((), ref(alternate[i])))
        elif k in ('while', 'loop'):
            yes, no = (ref(i+1), ref(alternate[i])) if k == 'while' else (ref(alternate[i]), ref(i+1))
            emit(2, Branch(((_condition(body.expr(v)), yes),), no))
        elif k in ('append-text', 'times'):
            dest, operand = v
            append = k == 'append-text'
            _check(is_text(dest) == append and (isinstance(v, TextStore) if append else type(operand) is str),
                   'update type')
            local = dest.bank in _FRAME
            _check(not unit.author or append and local, 'native update only')
            if local:
                old = body.local(dest)
            else:
                # Bind the destination before the suffix. Reuse the same captured
                # axes even if the suffix calls a method that changes an index.
                _check(stable_index(dest), 'unstable update axes')
                axes = tuple(a if type(index) is int else capture(a)
                             for index, a in zip(dest.indices, body.axes(dest)))
                kind = TEXT if append else I64
                old = (body.frame_read(dest.bank, axes, kind) if dest.bank.startswith('frame.') else
                       CoreExpr(4, body.host('read', dest.bank, axes, kind), axes, kind))
            if append:
                rhs = _operator('+', (old, body.expr(operand)))
                _check(rhs.type == TEXT, 'append type')
            else:
                # Overflow may print a warning. Keep this an ordered result-bearing
                # effect, never a pure conversion or a floating point wire value.
                args = (old, body.expr(operand))
                body.split = True
                rhs = _PendingCall(body.service('host.times', 4, args, I64), args, I64)
            emit(5, Effect(0, (rhs,), old.value, ref(i+1)) if local else body.host_store(dest, axes, rhs, ref(i+1)))
        elif k in _BIT_WRITES:
            for j, bit in enumerate(v.bits, 1):
                # BIT_ARG checks the position before even evaluating the read axes.
                # GETBIT(-1, x) supplies a checked one; v1 shifts alone mask x.
                if checked_bit(bit):
                    mask = body.expr(-(1 << 63) if bit == 63 else 1 << bit)
                else:
                    pos = capture(_integer(body.expr(bit)))
                    args = (body.expr(-1), pos)
                    one = CoreExpr(7, body.host('pure', 'GETBIT', args, I64), args, I64)
                    mask = capture(_operator('<<', (one, pos)))
                if k == 'clearbit':
                    mask = _operator('~', (mask,))
                # GetIntValue and SetValue resolve the destination separately.
                # Commit each write before sampling the next position.
                rhs = capture(_operator(_BIT_WRITES[k], (body.expr(v.dest), mask)))
                after = ref(i+1) if j == len(v.bits) else NodeRef(block, len(nodes)+2)
                if v.dest.bank in _FRAME:
                    emit(5, Effect(0, (rhs,), body.local(v.dest).value, after))
                else:
                    emit(5, body.host_store(v.dest, body.axes(v.dest), rhs, after))
        elif k == 'strlen-form' and not unit.author and isinstance(v, Format):
            emit(5, body.store(Store(Slot('RESULT', (0,)), Builtin('STRLENS', (v,))), ref(i+1)))
        elif not unit.author and (port := system_port(op)) and ('effect', port) in grants:
            if type(v) is Store:
                args = (*body.axes(v.dest), _integer(body.expr(v.value)))
            else:
                if k == 'save':
                    values = (v[0], Literal(v[1]))
                else:
                    values = () if v is None else v if type(v) is tuple else (v,)
                args = tuple(_integer(body.expr(arg)) for arg in values)
            emit(5, Effect(body.service(port, 4, args), args, 0, ref(i+1)))
        elif k in ('store', 'string-store', 'text-store', 'character-update'):
            emit(5, body.store(v, ref(i+1), capture=capture, single_cell=k == 'character-update'))
        elif k == 'return-values' and not unit.author:
            _check(not unit.method and result == I64 and 2 <= len(v) <= 256, 'multi-return shape')
            args = tuple(_integer(body.expr(a)) for a in v)
            cap = body.service(f'host.return.{len(v)}', 4, args, I64)
            body.types.append(I64)
            emit(5, Effect(cap, args, len(body.types), NodeRef(block, number+1)))
            emit(6, Return(I64, CoreExpr(5, len(body.types), (), I64)))
        elif k == 'replace-result' and not unit.author:
            _check(isinstance(v, Builtin) and v.name == 'REPLACE' and len(v.args) == 3, 'replacement shape')
            base = capture(body.expr(v.args[0]))
            pattern = capture(body.expr(v.args[1]))
            cap = body.service('host.pattern', 4, (pattern,))
            emit(5, Effect(cap, (pattern,), 0, NodeRef(block, number+3)))
            args = (base, pattern, body.expr(v.args[2]))
            value = CoreExpr(7, body.host('pure', pure_wire(v), args, TEXT), args, TEXT)
            emit(5, body.host_store(Slot('RESULTS', (0,)), (_ZERO,), value, ref(i+1)))
        elif k in _RETURNS:
            expr = body.expr(None if k == 'fallthrough' else v)
            if result == I64:
                expr = _integer(expr)
            _check(expr.type == result and (k.endswith('-method') == bool(unit.method)), 'return signature')
            if store_return and k == 'return':
                # RETURN evaluates once before SetResultX, including in a
                # dispatched child whose caller only receives a success flag.
                if type(v) is not int:
                    expr = capture(expr)
                args = (_ZERO, expr)
                emit(5, Effect(body.host('write', 'RESULT', args, VOID), args, 0, NodeRef(block, len(nodes)+2)))
            emit(6, Return(3 if unit.method else result, expr))
        elif k in _DISPATCH:
            _check(isinstance(v, Format) and v.fragments, 'parameterized dispatch')
            key = body.expr(v.fragments[0] if len(v.fragments) == 1 and is_text(v.fragments[0]) else v)
            _check(key.type == TEXT, 'dispatch key')
            guard = phase_sites.get(op.at) if phase_sites else None
            if isinstance(guard, tuple):
                wire, frozen = guard
                _check(not unit.author and not unit.method and not body.pure and frozen and
                       k in ('try-form', 'try-catch-form') and unit.source_name == 'KOJO_MESSAGE_SEND'
                       and TIER_OWNERS.get(op.at) == (unit.source_name, unit.header.line) and wire in DENIED_SITES
                       and DENIED_SITES[wire][0] == op.at, 'unbound frozen dispatch')
                key = capture(key)
                refused, invoke = NodeRef(block, number+2), NodeRef(block, number+3)
                # Match the closed SELECT arms; keep the original sampled key for ordinary dispatch.
                upper = CoreExpr(7, body.host('pure', 'TOUPPER', (key,), TEXT), (key,), TEXT)
                emit(2, Branch(tuple((_operator('==', (upper, body.expr(Builtin('TOUPPER', (Literal(label),))))),
                                      refused) for label in frozen), invoke))
                emit(4, Interact(DENIED_SITES[wire][1], 1, 0, (), _VOID, _VOID, (), invoke, None, None, None))
                number += 3
            name = 'dispatch.call' if k == 'call-form' else 'dispatch.try'
            cap = body.service(name, 5, (key,), BOOL)
            body.types.append(BOOL)
            hit = CoreExpr(5, len(body.types), (), BOOL)
            emit(5, Effect(cap, (key,), hit.value, NodeRef(block, number+1)))
            # A plain TRY has no handler; dispatch.call must fault on a miss.
            miss = false_edge(i) if k == 'try-catch-form' else ref(i+1)
            emit(2, Branch(((hit, ref(i+1)),), miss))
        elif k == 'capability-denied':
            wire = phase_sites.get(op.at) if phase_sites else None
            _check(not unit.author and not unit.method and not body.pure and wire in DENIED_SITES
                   and DENIED_SITES[wire][0] == op.at and ('compat', wire) not in grants
                   and (op.at in K49_DENIED and v is None and not params and unit.source_name == 'EVENT_49_1014'
                        and unit.header.line == 5 or type(v) is str
                        and TIER_OWNERS.get(op.at) == (unit.source_name, unit.header.line)),
                   'unbound capability refusal')
            emit(4, Interact(DENIED_SITES[wire][1], 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'callsharp-offline':
            from .compiler import SHARP_SITES
            wire = phase_sites.get(op.at) if phase_sites else None
            _check(not unit.author and not unit.method and not params and not body.pure and v is None
                   and unit.source_name == 'CHAT_ACTION' and unit.header.line == 19
                   and wire in SHARP_SITES and SHARP_SITES[wire][0] == op.at and ('compat', wire) not in grants,
                   'unbound offline CALLSHARP')
            # A sealed rendezvous, never an Effect or an answerable prompt.
            emit(4, Interact(SHARP_SITES[wire][1], 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k in ('load-character', 'load-live'):
            # The host consumes a verified parked cursor. No filename, slot,
            # legacy capability or succeeding UI answer is passed by the core.
            wire = phase_sites.get(op.at) if phase_sites else None
            _check(not unit.author and not unit.method and wire in (k, k + '.mob') and
                   ('compat', wire) not in grants, 'unbound system restore')
            wait = {'load-character': 0xfffffffb, 'load-character.mob': 0xfffffffa, 'load-live': 0xfffffff9}[wire]
            emit(4, Interact(wait, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'save-character':
            _check(not unit.author and not unit.method and not params and unit.source_name == 'COM444'
                   and phase_sites and phase_sites.get(op.at) == 'TEMP_MOB'
                   and v == (Literal('TEMP_MOB'), Literal('刚刚遇到的女孩子'), Slot('RANDOM_CHARANUM', (0,))),
                   'unbound character snapshot')
            emit(4, Interact(0xfffffffc, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'begin':
            # Only the native full linker can prove a scheduler site. The v1
            # wait has a structural successor but is never answered by a user.
            _check(not unit.author and not unit.method and not params and phase_sites
                   and phase_sites.get(op.at) == v, 'unbound system phase')
            emit(4, Interact(0xfffffffe, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'dispatch-method':
            _check(isinstance(v, Builtin) and v.name.startswith('dispatch.'), 'dynamic method')
            # CALLFORMF consumes the return value without touching RESULT(S).
            pending = body.expr(v)
            body.types.append(pending.type)
            emit(5, Effect(pending.value, pending.args, len(body.types), ref(i+1)))
        elif k == 'form-jump':
            dest, args, child_result = body.call(v)
            _check(not targets[v.name].unit.method and result in (VOID, child_result), 'form jump signature')
            # The child owns RESULT. Forward its value without a second write.
            value = _VOID
            if result == I64:
                body.types.append(I64)
                value = CoreExpr(5, len(body.types), (), I64)
            emit(7, CoreCall(dest, args, value.value if result == I64 else 0, NodeRef(block, number+1)))
            emit(6, Return(result, value))
        elif k in ('call', 'call-method', 'trycall', 'jump', 'tryjump'):
            dest, args, child_result = body.call(v, exact=op.exact_target)
            if title_load and v.name.casefold() == 'real_time_save' and unit.source_name == 'USERSHOP':
                saving = phase_sites and phase_sites.get(op.at) == 'shop.save'
                _check(k == 'call' and not unit.author and not unit.method and not params
                       and op.routes is None and op.exact_target is None
                       and (op.at == Span(412, 12735, 12761) and v.args == (1001,) if saving else
                            op.at.line == 415 and not v.args)
                       and len(args) == 2 and all(a.type == I64 for a in args)
                       and tuple(p.default for p in targets['real_time_save'].unit.params) == (0, 0),
                       'shop save contract' if saving else 'shop manage contract')
                emit(4, Interact(0xfffffffd, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
            elif title_load and v.name.casefold() == 'real_time_save':
                # The D1 call, not a script effect, owns the two literals. An
                # owner-only rendezvous retains the ordinary return successor.
                _check(k == 'call' and unit.source_name == 'SYSTEM_TITLE' and op.at.line == 120
                       and len(args) == 2 and all(a.type == I64 for a in args)
                       and v.args in ((1002, -1), (1002, Expr('-', (1,)))), 'title load contract')
                emit(4, Interact(0xffffffff, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
            elif k in ('jump', 'tryjump'):
                # v1 has no tail opcode. A void procedure can return directly
                # after its resolved child; never synthesize a RESULT value.
                _check(result == child_result == VOID and not targets[v.name.casefold()].unit.method, 'jump signature')
                emit(7, CoreCall(dest, args, 0, NodeRef(block, number+1)))
                emit(6, Return(VOID, _VOID))
            else:
                emit(7, CoreCall(dest, args, 0, ref(i+1)))
        elif k in _BUTTONS:
            args = (body.expr(v.text), _integer(body.expr(v.value)))
            _check(args[0].type == TEXT and args[1].type in (I64, TEXT), 'button operands')
            emit(5, Effect(body.service(button_wire(op), 6, args), args, 0, ref(i+1)))
        elif k in ('html-buffer', 'html-print', 'html-printc', 'html-printlc', 'plain-text', 'plain-format', 'add-bold', 'add-italic'):
            args = () if v is None else (body.expr(v),)
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k in ('print-values', 'method-display') and not unit.author:
            if k == 'method-display':
                _check(type(v) is TextMethod, 'unbound PRINTFORMS')
                v = (v,)
            _check(isinstance(v, tuple) and v, 'empty PRINTV')
            skip = _condition(body.expr(Builtin('ISSKIP', ())))
            emit(2, Branch(((skip, ref(i+1)),), NodeRef(block, number+1)))
            emit(1, Say(body.template(Format(v)), 0, 2, ref(i+1)))
        elif k in _OUTPUT:
            flags = 5 if k in _PAUSE or k in ('line', 'sif-line', 'newline', 'default-line', 'print-string-line') else 2
            style = 0
            if k.startswith('default-'):
                style = body.host('effect', 'style.default', (), VOID)
                if grants['effect', 'style.default'].mode != 6:
                    raise CoreLoweringError('style.default', 'CAPABILITY_DENIED')
            pause = k in _PAUSE
            emit(1, Say(body.template(v), style, flags, NodeRef(block, number+1) if pause else ref(i+1)))
            if pause:
                emit(4, Interact(i, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'string-data-groups' and not unit.author:
            # STRDATA isn't a print instruction. Draw once, evaluate only that
            # group's terms in source order, then bind the destination.
            emit(3, Pool(i, tuple((j, NodeRef(block, number+j)) for j in range(1, len(v.groups)+1))))
            for group in v.groups:
                fragments = []
                for line in group:
                    if fragments:
                        fragments.append('\n')
                    fragments.append(line)
                emit(5, body.store(TextStore(v.dest, Format(tuple(fragments))), ref(i+1)))
        elif k in _POOLS:
            wait = k.endswith('-wait')
            newline = wait or k.endswith('-line')
            style = body.service('style.default', 6, ()) if k.startswith('data-groups-d') else 0
            if not unit.author:
                # Skip before the sole draw, the destination address, and every field.
                skip = _condition(body.expr(Builtin('ISSKIP', ())))
                emit(2, Branch(((skip, ref(i+1)),), NodeRef(block, number+1)))
            groups, rows = [], []
            start = len(nodes) + 2  # first record after the Pool
            length = sum(map(len, v.groups)) + (len(v.groups) if v.dest is not None else 0)
            after = NodeRef(block, start + length) if wait else ref(i+1)
            for group_id, group in enumerate(v.groups, 1):
                groups.append((group_id, NodeRef(block, start + len(rows))))
                if v.dest is not None:
                    rows.append((5, body.store(Store(v.dest, group_id - 1), NodeRef(block, start + len(rows) + 1))))
                for j, line in enumerate(group):
                    last = j == len(group) - 1
                    dest = after if last else NodeRef(block, start + len(rows) + 1)
                    rows.append((1, Say(body.template(line), style, 5 if newline or not last else 2, dest)))
            emit(3, Pool(i, tuple(groups)))
            for tag, row in rows:
                emit(tag, row)
            if wait:
                # E calls ReadAnyKey() with anykey=false: ordinary EnterKey, not WAITANYKEY.
                emit(4, Interact(i, 1, 0, (), _VOID, _VOID, (), ref(i+1), None, None, None))
        elif k == 'w4-binput':
            from .w4_d_pack import button_node
            _check(not unit.author and not unit.method and len(sources) == 1, 'invalid W4 button site')
            emit(4, button_node(op, i, ref(i+1), NodeRef(block, number)))
        elif k in _WAIT:
            intent = waits.get(i)
            _check(intent and intent.timing in range(4), 'missing wait intent')
            marker = wait_marker(k, v)
            if k == 'timed-wait':
                _check(len(v) == 2 and type(v[1]) is int and v[1] in (0, 1), 'invalid timed wait')
            elif k.startswith('timed-'):
                _check(2 <= len(v) <= 4 or k == 'timed-text-nofocus' and len(v) == 5 and not unit.author
                       and type(v[4]) is int and v[4] in (0, 1), 'invalid timed options')
                if intent.timing == 2:
                    _check(v[2:] in ((), (0,), (0, Literal(''))), 'unsupported refresh options')
            accepted = ref(intent.accepted if intent.accepted is not None else len(ops)+1)
            retry = ref(intent.retry) if intent.retry is not None else None
            expired = (accepted if intent.expired is None and intent.accepted is None else
                       ref(intent.expired)) if intent.timing & 1 else None
            refresh = ref(intent.refresh) if intent.timing & 2 else None
            deadline = body.expr(intent.refresh_delay if intent.timing == 2 else intent.deadline)
            if k == 'button-input-int' or k == 'input-int' and v is not None:
                _check(not unit.author and not unit.method and not intent.timing and type(v) is tuple
                       and 1 <= len(v) <= 4 and all(type(a) is int for a in v[1:]), 'integer input shape')
                fallback = _integer(body.expr(v[0]))
            elif k == 'input-text' and v is not None:
                _check(not unit.author and type(v) is Literal and not intent.timing, 'unsupported INPUTS default')
                fallback = body.expr(v)
            else:
                fallback = body.expr(intent.default_value)
            _check((deadline.type == I64 if intent.timing & 1 else deadline.type == VOID or
                    intent.timing == 2 and deadline.type == I64) and not (deadline.tag == 1 and deadline.value < 0),
                   'deadline type')
            kind = _WAIT[k]
            required = {1: VOID, 3: I64, 4: TEXT}[kind]
            _check(fallback.type == required or not intent.timing & 1 and fallback.type == VOID, 'wait default')
            options = tuple(Option(j, body.expr(b.value.value), body.template(b.value.text), accepted)
                            for j, b in enumerate(buttons.get(i, ()), 1))
            if options:
                _check(all(o.value.type == required for o in options), 'button value type')
                retry = retry or NodeRef(block, number)
            configured = k.startswith('timed-') and len(v) > 2 and intent.timing & 1
            if marker or configured:
                # A split call must never intervene between the settings or marker
                # and the wait. Sample operands in the same order as SP_TINPUT.
                _check(not options or all(o.value.tag in (1, 2) and all(p.tag == 1 for p in o.label)
                                          for o in options), 'live timed buttons')
                if configured:
                    deadline, fallback = capture(deadline), capture(fallback)
                    settings = (_integer(body.expr(v[2])), *map(body.expr, v[3:]))
                    name = WAIT_SETTINGS[len(v)]
                    _check(tuple(a.type for a in settings) == (I64, TEXT, I64)[:len(settings)], 'wait options')
                    emit(5, Effect(body.service(name, 6, settings), settings, 0, NodeRef(block, len(nodes)+2)))
                elif marker == 'host.wait_expiry_only' and type(v[0]) is not int:
                    deadline = capture(deadline)
                _check(not _pending(deadline) and not _pending(fallback), 'effectful marked wait')
                if marker:
                    emit(5, Effect(body.service(marker, 6, ()), (), 0, NodeRef(block, len(nodes)+2)))
            if k in ('force-wait', 'wait-any-key'):
                emit(5, Effect(body.service(k, 6, ()), (), 0, NodeRef(block, number+1)))
            emit(4, Interact(i, 2 if options else kind, intent.timing, (), deadline, fallback,
                             options, accepted, retry, expired, refresh))
        elif k.startswith('aa.'):
            signature = native_signature(k)
            args = () if v is None else (body.expr(v),)
            _check(signature == (tuple(a.type for a in args), VOID, 6), 'invalid aa service')
            _check((unit.source_name == 'BADAPPLE' and (
                k == 'aa.play' and op.at.line == 145 and v == Literal('BADAPPLE') or
                k == 'aa.close' and op.at.line == 167)) or
                (unit.source_name == 'FONT_AA_49' and (
                    k == 'aa.show' and type(v) is Literal or k == 'aa.close' and op.at.line in (4982, 5872))),
                'unapproved aa source')
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k.startswith('bulk.'):
            from .binary_pack import _bulk_signature
            grant = grants.get(('effect', k))
            args = tuple(_integer(body.expr(a)) for a in v)
            if (unit.author or body.pure or not grant or grant.owner or grant.limit or
                    (grant.parameters, grant.result, grant.mode, grant.permission, grant.scope) != _bulk_signature(k)
                    or grant.result != VOID or grant.parameters != tuple(a.type for a in args)
                    or k.startswith('bulk.msort.') and ('write', 'RESULT') not in grants):
                raise CoreLoweringError(k, 'CAPABILITY_DENIED')
            emit(5, Effect(grant.id, args, 0, ref(i+1)))
        elif k.startswith('fill.'):
            # Unlike a scalar SET the value must remain LAST through _split_calls.
            args = tuple(_integer(body.expr(a)) for a in v)
            grant = grants.get(('effect', k))
            if (unit.author or body.pure or not grant or (grant.mode, grant.permission, grant.scope,
                    grant.owner, grant.limit, grant.result) != (3, 2, 4, 0, 0, VOID)
                    or grant.parameters != tuple(a.type for a in args)):
                raise CoreLoweringError(k, 'CAPABILITY_DENIED')
            emit(5, Effect(grant.id, args, 0, ref(i+1)))
        elif k in FRAME_SERVICES and k.endswith('.html'):
            _check(not unit.author and len(v) == 4 and type(v[3]) is Slot and v[3].bank == 'LOCAL',
                   'html split count slot')
            args = tuple(map(body.expr, v[:3]))
            emit(5, Effect(body.frame_service(k, args, I64), args, body.local(v[3]).value, ref(i+1)))
        elif k in FRAME_SERVICES:
            _check(k.endswith(('.seed', '.fill', '.split', '.remove', '.lend', '.bind')) or
                   not unit.author and k.endswith(('.sort', '.sortrest')) and type(v[2]) is int and v[2] in (0, 1),
                   'invalid frame operation')
            args = tuple(_integer(body.expr(arg)) for arg in v)
            emit(5, Effect(body.frame_service(k, args), args, 0, ref(i+1)))
        elif k == 'throw':
            _check(not unit.author and isinstance(v, Format), f'{unit.name}:{op.at.line}: native throw message')
            args = (body.expr(v),)
            emit(5, Effect(body.service('host.throw', 4, args), args, 0, ref(i+1)))
        elif k == 'host.split_count':
            _check(len(v) == 4 and type(v[2]) is int and 1 <= v[2] <= 1000 and isinstance(v[3], Slot)
                   and v[3].bank == 'LOCAL', 'split preflight')
            args = tuple(map(body.expr, v[:3]))
            _check(tuple(a.type for a in args) == (TEXT, TEXT, I64), 'split operands')
            emit(5, Effect(body.service(k, 4, args, I64), args, body.local(v[3]).value, ref(i+1)))
        elif k == 'animation-await' and not unit.author:
            _check(not unit.method and (v is None or isinstance(v, Slot) or type(v) is int and 0 <= v <= 10000),
                   'animation await context')
            args = () if v is None else (body.expr(v),)
            emit(5, Effect(body.service(k + ('.i' if args else ''), 6, args), args, 0, ref(i+1)))
        elif k == 'skip-display' and not unit.author:
            args = (_integer(body.expr(v)),)
            emit(5, Effect(body.service(k, 4, args), args, 0, ref(i+1)))
        elif k in _PRINT_EFFECTS and not unit.author:
            skip = _condition(body.expr(Builtin('ISSKIP', ())))
            emit(2, Branch(((skip, ref(i+1)),), NodeRef(block, number+1)))
            args = (body.expr(v),)
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k == 'print-rect':
            _check(not unit.author, 'native rect only')
            # SkipPrint is tested before any parameter (including RNG) runs.
            skip = _condition(body.expr(Builtin('ISSKIP', ())))
            emit(2, Branch(((skip, ref(i+1)),), NodeRef(block, number+1)))
            args = tuple(_integer(body.expr(x)) for x in (v if type(v) is tuple else (v,)))
            wire = 'print-rect.' + 'i' * len(args)
            _check(len(args) in (1, 4) and all(a.type == I64 for a in args), 'rectangle signature')
            emit(5, Effect(body.service(wire, 6, args), args, 0, ref(i+1)))
        elif k in GRAPHICS:
            _check(not unit.author, 'native graphics only')
            wire, shape, operands = graphics_operands(k, v)
            if shape.endswith('m'):
                cells = operands[-1]
                _check(type(cells) is tuple and len(cells) == 25 and all(
                    type(c) is Slot and c.bank in ('frame.s.i', 'frame.d.i') for c in cells), 'graphics matrix')
                operands = (*operands[:-1], *cells)
            # E may reject the drawing mode before even reading the ID.
            # Only fixed frame values and cell zero of an independently
            # authorized, non-character state bank are total reads.
            def fixed_operand(a):
                if type(a) is Expr and a.op == '-' and len(a.args) == 1:
                    return fixed_operand(a.args[0])
                if k == 'sprite-dispose' and type(a) is Expr and a.op == '+' and is_text(a):
                    return all(map(fixed_operand, a.args))
                if type(a) is Builtin and len(a.args) == 1 and isinstance(a.args[0], Slot):
                    # No user calls or new samples before the graphics guard.
                    # Size lookups refer to the very sprite being drawn.
                    return (k == 'sprite-dispose' and a.name == 'TOSTR'
                            or a.name == 'TOINT' and k in ('gdispose', 'gdrawg')
                            or k == 'gdraw-sprite' and a.name in ('SPRITEWIDTH', 'SPRITEHEIGHT')
                            and a.args[0] == operands[1]) and fixed_operand(a.args[0])
                if not isinstance(a, Slot):
                    return type(a) in (int, Literal)
                if a.bank in ('LOCAL', 'LOCALS', 'ARG', 'ARGS', 'frame.s.i', 'frame.d.i', 'frame.s.s', 'frame.d.s'):
                    return all(type(index) is int for index in a.indices)
                state = grants.get(('read', a.bank))
                return (a.indices == (0,) and a.bank not in NAMES and a.bank != 'NO'
                        and state is not None and state.parameters == (I64,))

            # SpriteDisposeMethod reads its sole string before lookup. A
            # GCREATED guard on the same stable cell already checked the mode
            # and the address on the only edge into the disposal.
            guarded = (k == 'gdispose' and i > 1 and type(v) is Slot and stable_index(v)
                       and _created_guard(ops[i-2], v))
            _check(guarded or all(map(fixed_operand, operands)), 'graphics lazy operands')
            args = tuple(_integer(body.expr(a)) for a in operands)
            emit(5, Effect(body.service(wire, 6, args), args, 0, ref(i+1)))
        elif k in ('text-bgc-on', 'text-bgc-off'):
            _check(not unit.author, 'native text background only')
            args = tuple(_integer(body.expr(a)) for a in v) if v is not None else ()
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k == 'sprite-create':
            # The engine may return before reading the graphics ID or crop.
            # Only literal or fixed, already range-checked local cells can move.
            _check(not unit.author and len(v) in (2, 6) and all(type(a) is int or (
                type(a) is Slot and (a.bank in ('LOCAL', 'ARG', 'frame.s.i', 'frame.d.i') or
                    unit.source_name == '生成图片' and op.at.line == 151 and a == Slot('erh.NEXT_GID', (0,)))
                and all(type(index) is int for index in a.indices)) for a in v[1:]), 'sprite lazy operands')
            args = tuple(map(body.expr, v))
            _check(tuple(a.type for a in args) == (TEXT,) + (I64,) * (len(args)-1), 'sprite signature')
            wire = 'sprite-create.s' + 'i' * (len(args)-1)
            emit(5, Effect(body.service(wire, 6, args), args, 0, ref(i+1)))
        elif k in AUDIO_EFFECTS:
            _check(not unit.author and not unit.method and type(v) is tuple, 'presentation audio')
            args = tuple(map(body.expr, v))
            _check(tuple(a.type for a in args) == AUDIO_EFFECTS[k][0], 'audio signature')
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k == 'host.play_sound':
            _check(unit.source_name == 'BADAPPLE' and op.at.line == 141 and
                   v == Literal('bad-apple-audio.MP3'), 'unapproved title sound')
            args = (body.expr(v),)
            emit(5, Effect(body.service(k, 4, args), args, 0, ref(i+1)))
        elif k == 'literal-bar':
            _check(not unit.author and type(v) is str and v and not v.startswith(';'), 'literal bar')
            args = (body.expr(v),)
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k.startswith('host.boot22.'):
            from .w3_boot22_io_gfx import PINS, BAD_CONTINUE, PLAYER_INPUT, TIMER_WRITE
            if k == PLAYER_INPUT:
                _check(i == 1 and not unit.method and unit.params and type(unit.params[0]) is _RoleInput
                       and v == unit.params[0].dest, 'unbound PLAYER parameter')
                args = (body.expr(v),)
            elif k == TIMER_WRITE:
                _check(not unit.author and not unit.method and (v == 30 or type(v) is Slot and v.bank == 'LOCAL'),
                       'animation interval')
                args = (body.expr(v),)
            else:
                _check(not unit.author and k in PINS and v is None, 'invalid boot22 presentation')
                args = ()
            mode = 4 if k in (BAD_CONTINUE, PLAYER_INPUT) else 6
            emit(5, Effect(body.service(k, mode, args), args, 0, ref(i+1)))
        elif k in ('stop-sound', 'reset-foreground', 'separator-line') or k == 'debug-clear' and not unit.author:
            _check(v is None, 'unexpected service payload')
            name, mode = ('host.stop_sound', 4) if k == 'stop-sound' else (k, 6)
            emit(5, Effect(body.service(name, mode, ()), (), 0, ref(i+1)))
        elif k == 'debug-format-line':
            args = (body.expr(v),)
            _check(args[0].type == TEXT, 'debug line')
            emit(5, Effect(body.service('host.debug_line', 6, args), args, 0, ref(i+1)))
        elif k in ('host.regex', 'host.regex_results', 'host.regex_photo'):
            _check(type(v) is tuple and len(v) == (3 if k == 'host.regex' else 2), 'regex arity')
            args = tuple(map(body.expr, v[:2]))
            _check(all(a.type == TEXT for a in args), 'regex operands')
            if k == 'host.regex_photo':
                _check(unit.source_name == 'ADD_CUSTOM_MESSAGE_COM101' and op.at.line == 138 and
                       any(type(d) is PrivateText and d.name == 'TEMP_INFO' and d.at.line == 54 and
                           d.size == 1 and not (d.dynamic or d.initial or d.const) for d in unit.private),
                       'unbound photo destination')
                # The host owns both registers and the certified private cell.
                # No second Effect can fail after RESULT was already committed.
            if k == 'host.regex':
                args = (*args, _integer(body.expr(v[2])))
                _check(args[2].type == I64, 'regex flag')
            emit(5, Effect(body.service(k, 4, args), args, 0, ref(i+1)))
        elif k.startswith('host.tr_'):
            _check(not unit.author and not unit.method and not unit.params and unit.source_name == 'QOL_DB_INIT'
                   and TR_SITES.get(k) == op.at and (v is None if k == 'host.tr_connect'
                   else type(v) is tuple and all(type(x) is Literal for x in v)), 'invalid TR_DB site')
            args = tuple(body.expr(x) for x in (v or ()))
            emit(5, Effect(body.service(k, 4, args), args, 0, ref(i+1)))
        elif k.startswith('tooltip-') or k == 'set-font':
            _check(not unit.author, 'native presentation only')
            args = tuple(_integer(body.expr(x)) for x in (v if type(v) is tuple else (v,)))
            emit(5, Effect(body.service(k, 6, args), args, 0, ref(i+1)))
        elif k.startswith('host.') or k in ('foreground', 'background', 'font-style', 'redraw', 'clear-lines', 'get-time'):
            _check(k not in _VALUE_EFFECTS, 'result-bearing service requires a typed operand')
            _check(k != 'host.clear_memory' or v is None, 'unexpected clear_memory payload')
            args = () if v is None else tuple(map(body.expr, v)) if type(v) is tuple else (body.expr(v),)
            if k == 'foreground':
                args = tuple(map(_integer, args))
                grant = grants.get(('effect', k))
                if not grant or (grant.mode, grant.permission, grant.parameters) != (6, 4, (I64,)):
                    raise CoreLoweringError(k, 'CAPABILITY_DENIED')
            emit(5, Effect(body.host('effect', k, args, VOID), args, 0, ref(i+1)))
        else:
            raise CoreLoweringError(f'{unit.name}:{op.at.line}: {k}')
    _check(nodes and len(nodes) == count, 'empty or invalid node layout')
    if fallthrough:
        source = (ops[-1].at,)
        if unit.adapted_return:
            # ReturnF(null) is converted to 0 or "" by SuperUserDefinedMethodTerm;
            # it must not touch either RESULT bank, even in an impure method.
            value = body.expr(unit.ops[-1].value)
            _check(value.type == result, 'method falloff type')
            terminal = Return(3, value)
        else:
            if native_proc:
                effect = body.store(Store(Slot('RESULT', (0,)), 0), NodeRef(block, count + 2))
                nodes.append(CoreNode(5, source, None, effect))
            terminal = Return(result, _ZERO if result == I64 else _VOID)
        nodes.append(CoreNode(6, source, None, terminal))
    if body.split:
        _split_calls(nodes, block, body.types, grants, body.mutable_args)
    if unit.adapted_return or native_proc and result == I64 or (unit.ordered_compounds and not unit.author):
        # Ordered ERB may also have a written final RETURN after a terminal
        # loop body. Keep every operation through binding, lowering and call
        # splits, then relocate exactly the nodes entered by the native CFG.
        nodes = _native_reachable(nodes, block, ops, labels, ref, single_entry=single_entry)
    entry = Entry(3 if body.pure else 1, signature, tuple(body.types))
    first = nodes[0]
    nodes[0] = CoreNode(first.tag, first.sources, entry, first.value)
    return CoreProgram(tuple(nodes), 1, unit.source_name or unit.name, block, params, result)


def lower_units(units: Iterable[Unit], *, bindings=()) -> tuple[CoreProgram, ...]:
    """Resolve every entry and prove transitive purity before lowering."""
    grants = _bindings(bindings)
    targets, signatures = {}, {}
    for block, unit in enumerate(units, 1):
        if unit.issues:
            issue = unit.issues[0]
            raise CoreLoweringError(f'{unit.name}:{issue.at.line}: {issue.code}')
        _check(unit.ops and (not unit.adapted_return or unit.native_method_tail())
               and unit.name not in targets, f'incomplete/duplicate {unit.name}')
        params = tuple(TEXT if is_text(p.dest) else I64 for p in unit.params)
        result = TEXT if unit.returns == 'str' else I64 if unit.method or any(
            o.kind in ('return', 'return-values') for o in unit.ops) else VOID
        signature = signatures.setdefault((params, result), len(signatures) + 1)
        targets[unit.name] = _Target(unit, block, signature, params, result)
    _check(targets, 'empty core package')
    graph = {t.block: t for t in targets.values()}
    link_purity(graph, dict.fromkeys(graph, targets), grants)
    return tuple(_compile(t, targets, grants) for t in targets.values())


def lower_unit(unit: Unit, *, bindings=()) -> CoreProgram:
    return lower_units((unit,), bindings=bindings)[0]


def lower_ops(ops: Iterable[Op], *, source_name: str = '', bindings=()) -> CoreProgram:
    source = tuple(ops)
    _check(source, 'empty operation stream')
    methods = {o.kind for o in source if o.kind in ('return-method', 'return-text-method')}
    _check(len(methods) <= 1, 'method return conflict')
    result = ('str' if 'return-text-method' in methods else 'int') if methods else None
    return lower_unit(Unit(source_name, source[0].at, source, (), method=source[0].at if methods else None,
                           returns=result), bindings=bindings)
