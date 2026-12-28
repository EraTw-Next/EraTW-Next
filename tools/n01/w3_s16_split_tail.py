"""S16 adapters for native ERB; use only with the linker's resolved frame and call graph."""
from collections import defaultdict
from dataclasses import replace

from .compiler import Op, Private, PrivateRef, PrivateText
from .kojo_core import I64
from .terms import (BareTextSlot, Builtin, Call, Expr, Index, Literal, Parameter,
                    SharedTextSlot, Slot, SplitText, Store, TextChoice, TextStore)


def _split_single(unit):
    # Only this entire straight-line, nonescaping DYNAMIC split is a read-only view.
    # In particular, a later write or a second reader cannot acquire this shortcut.
    if (not unit.method or unit.returns != 'str' or len(unit.private) != 1 or len(unit.ops) != 4
            or any(o.routes is not None or o.exact_target for o in unit.ops)):
        return unit
    text, index, sep = Slot('ARGS', (0,)), Slot('ARG', (0,)), Slot('ARGS', (1,))
    local, result = Slot('LOCAL', (0,)), Slot('RESULT', (0,))
    keep, split, restore, ret = unit.ops
    d, = unit.private
    if (type(d) is not PrivateText or not d.dynamic or d.const or d.initial or not 1 <= d.size <= 1000
            or tuple(p.dest for p in unit.params) != (text, index, sep)
            or keep[:2] != ('store', Store(local, result)) or restore[:2] != ('store', Store(result, local))
            or split[:2] != ('split-text', SplitText(text, sep, d.name, None))
            or ret.kind != 'return-text-method' or type(ret.value) is not SharedTextSlot
            or ret.value.bank != d.name or ret.value.indices not in ((Index(index),), ('ARG',))):
        return unit

    # Source and separator are immutable by-value arguments in this motif. Snapshot the
    # effective separator once. The empty separator never splits (even for empty input).
    # Internal scratch declarations are scalar DYNAMIC locals, not new host capabilities.
    delimiter = SharedTextSlot('S16_SEP', (0,))
    count = Slot('S16_COUNT', (0,))
    at = split.at
    saved_sep = TextChoice(Expr('==', (sep, Literal(''))), Expr('+', (text, Literal(':'))), sep)
    ops = (keep, Op('string-store', TextStore(delimiter, saved_sep), at),
           Op('host.split_count', (text, delimiter, 1, count), at),
           Op('store', Store(result, count), at), restore,
           ret._replace(value=Builtin('SPLIT_ITEM', (text, delimiter, index, d.size))))
    return replace(unit, private=(PrivateText(delimiter.bank, 1, True, d.at, (), False),
                                  Private(count.bank, 1, True, d.at)), ops=ops)


def _htmlcchk(unit, shapes):
    # The batch binder already turns the caller's lexical bare actual into
    # BorrowedTextVector. _ref_layouts supplies an extent only for a same-scope,
    # same-book linked owner. Never manufacture it from COLOR_STR's spelling.
    key = 'COLOR_STR'
    if (not unit.method or unit.returns != 'int' or unit.source_name != 'HTMLCCHK'
            or not shapes or set(shapes) != {key} or len(shapes[key]) != 1
            or type(shapes[key][0]) is not int or not 1 <= shapes[key][0] <= 1000
            or unit.params != (Parameter(SharedTextSlot(key, (0,)), None),
                               Parameter(Slot('DEFAULT_HEX', (0,)), -1))
            or [d.name for d in unit.private if type(d) is PrivateRef and d.text and d.rank == 1] != [key]):
        return unit
    # Mixed REF/value formals leave a lexical BareTextSlot on scalar uses in
    # the callee too. Resolve only these typed cell-zero uses, never a call
    # argument, array head, nested owner, global slot or another REF.
    def cell(v):
        return SharedTextSlot(*v) if type(v) is BareTextSlot and v.bank == key and v.indices == (0,) else v

    def scalar(v):
        if type(v) is Expr:
            return replace(v, args=tuple(scalar(a) for a in v.args))
        if type(v) is Builtin and v.name in ('STRCOUNT', 'COLOR_FROMNAME') and v.args:
            return replace(v, args=(cell(v.args[0]), *v.args[1:]))
        return v

    ops = []
    for op in unit.ops:
        v = op.value
        if op.kind in ('string-store', 'text-store') and type(v) is TextStore:
            v = TextStore(cell(v.dest), cell(v.value))
        elif op.kind in ('if', 'sif', 'elseif', 'sif-return-method'):
            v = scalar(v)
        ops.append(op._replace(value=v))
    return replace(unit, ops=tuple(ops))


def prepare_frame(unit, defaults, ref_shapes=None):
    """Run before _frame_unit's normal borrow/owner checks; a missing proof never grants access."""
    if defaults is None or unit.author or unit.issues:
        return unit
    if unit.name == 'split_single':
        return _split_single(unit)
    if unit.name == 'htmlcchk':
        return _htmlcchk(unit, ref_shapes)
    return unit


def forward_i64_tails(targets, graph):
    """Run after scoped call resolution. Reuse the native I64 Call→Return emitter.

    A tail edge inside a recursive component stays rejected. An unrelated cycle
    elsewhere in the child's graph doesn't disqualify an otherwise ordinary call.
    """
    # Nonrecursive Kosaraju: resolution is by physical block, not case-folded name.
    edges = {b: {t.block for t in sites.values() if t.block in graph} for b, sites in graph.items()}
    incoming = defaultdict(list)
    for b, children in edges.items():
        for c in children:
            incoming[c].append(b)
    seen, order = set(), []
    for root in edges:
        if root in seen:
            continue
        seen.add(root)
        stack = [(root, iter(edges[root]))]
        while stack:
            b, children = stack[-1]
            c = next(children, None)
            if c is None:
                order.append(b)
                stack.pop()
            elif c not in seen:
                seen.add(c)
                stack.append((c, iter(edges[c])))
    component = {}
    for root in reversed(order):
        if root in component:
            continue
        component[root] = root
        todo = [root]
        while todo:
            for parent in incoming[todo.pop()]:
                if parent not in component:
                    component[parent] = root
                    todo.append(parent)
    for b, resolved in graph.items():
        t = targets[b]
        if t.unit.author or t.unit.method or t.unit.issues or t.result != I64:
            continue
        ops = []
        for op in t.unit.ops:
            if op.kind in ('jump', 'tryjump') and op.routes is None and type(op.value) is Call:
                call = op.value
                child = resolved.get(call.name)
                if (child and child.block in component and component[child.block] != component[b]
                        and not child.unit.method and not child.unit.author and not child.unit.issues
                        and child.result == I64 and (op.exact_target is None
                            or op.exact_target == child.unit.source_name)):
                    op = op._replace(kind='form-jump')
            ops.append(op)
        if tuple(ops) != t.unit.ops:
            t.unit = replace(t.unit, ops=tuple(ops))
