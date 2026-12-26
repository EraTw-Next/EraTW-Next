"""Wait edges over the compiler's one-based, structured operation stream."""
from __future__ import annotations

from dataclasses import dataclass
from typing import Any, Iterable

from .compiler import Op, Span
from .terms import Builtin, Expr, Literal, Slot, Store
from .timed_input import presentation_period


@dataclass(frozen=True, slots=True)
class WaitIntent:
    operation_index: int
    kind: str
    timing: int
    deadline: Any
    default_value: Any
    accepted: int | None
    retry: int | None
    expired: int | None
    refresh: int | None
    source: Span
    result_slot: str | None = None
    refresh_delay: Any = None
    refresh_period: Any = None
    continuation: int | None = None
    guard: int | None = None
    ordinary: int | None = None

    @property
    def dual_clock(self) -> bool:
        return self.timing == 3


_INPUTS = {'input-int': 'RESULT', 'button-input-int': 'RESULT', 'input-text': 'RESULTS', 'timed-int': 'RESULT',
           'timed-input': 'RESULT', 'timed-text': 'RESULTS', 'timed-one-text': 'RESULTS',
           'timed-int-nofocus': 'RESULT', 'timed-text-nofocus': 'RESULTS'}
_WAITS = {*_INPUTS, 'wait', 'timed-wait', 'wait-any-key', 'force-wait', 'default-pause-line', 'pause-line'}
_OPEN = {'if', 'if-flag', 'select', 'do', 'while', 'for', 'repeat', 'try-catch-form'}
_ARMS = {'elseif', 'else', 'case', 'default', 'catch'}
_CLOSE = {'end', 'end-select', 'loop', 'wend', 'next', 'rend', 'end-catch'}


def _identity(op):
    return (op.kind == 'store' and isinstance(op.value, Store) and op.value.operator == '=' and
            op.value.dest == op.value.value and all(type(i) is int for i in op.value.dest.indices))


class _Flow:
    def __init__(self, ops):
        self.ops = ops
        self.groups = {}
        self.parent = {}
        self.end = {}
        self.labels = {}
        stack = []
        for pc, op in enumerate(ops):
            if stack:
                self.parent[pc] = stack[-1]
            if op.kind in _OPEN:
                stack.append(pc)
                self.groups[pc] = [pc]
            elif op.kind in _ARMS and stack:
                self.groups[stack[-1]].append(pc)
            elif op.kind in _CLOSE and stack:
                head = stack.pop()
                for arm in self.groups[head]:
                    self.end[arm] = pc
            elif op.kind in {'local-point', 'local-label'}:
                self.labels[op.value] = pc

    def after(self, pc):
        # Falling off a selected arm skips its siblings, including the ordinary
        # INPUT in the disabled-animation branch. SELECT itself is executable.
        pc += 1
        while pc < len(self.ops):
            kind = self.ops[pc].kind
            if kind in _ARMS:
                if pc not in self.end:
                    return None
                pc = self.end[pc] + 1
            elif kind in {'end', 'end-select', 'local-point', 'local-label'}:
                pc += 1
            else:
                return pc
        return None

    def back_edge(self, pc, wait):
        op = self.ops[pc]
        if op.kind == 'break' and op.value == 'do':
            loop = self.parent.get(pc)
            while loop is not None and self.ops[loop].kind not in {'do', 'while', 'repeat', 'for'}:
                loop = self.parent.get(loop)
            if loop is None or self.ops[loop].kind != 'do' or loop not in self.end or loop >= wait:
                return None
            # BREAK leaves this DO, then the author's post-loop guard owns the back edge.
            guard = self.after(self.end[loop])
            if guard is None or self.ops[guard].kind != 'if' or guard not in self.end:
                return None
            body = self.ops[guard + 1:self.end[guard]]
            if len(body) != 1:
                return None
            op = body[0]
        if op.kind not in {'local-edge', 'local-goto'}:
            return None
        target = self.labels.get(op.value)
        return target if target is not None and target < wait else None

    def repaint(self, arm, stop, wait):
        # Effects on the timeout arm must be presentation-only. A random later
        # clear, an unrelated GOTO or a write to a result register is not proof.
        saved = cleared = False
        for pc in range(arm + 1, stop):
            op = self.ops[pc]
            if op.kind == 'store' and isinstance(op.value, Store):
                dest, value, operator = op.value
                if (operator != '=' or dest.bank in {'RESULT', 'RESULTS'} or saved or cleared or
                        value != Builtin('CURRENTREDRAW', ())):
                    return None
                saved = True
            elif op.kind == 'redraw' and saved and not cleared and type(op.value) is int:
                continue
            elif op.kind == 'clear-lines' and saved and not cleared:
                value = op.value
                if not (isinstance(value, Expr) and value.op == '-' and len(value.args) == 2 and
                        isinstance(value.args[0], Slot) and value.args[0].bank == 'LINECOUNT' and
                        isinstance(value.args[1], Slot)):
                    return None
                cleared = True
            elif cleared:
                target = self.back_edge(pc, wait)
                if target is not None:
                    return arm + 1, target
                return None
            else:
                return None
        return None

    def presentation(self, wait, accepted, slot, fallback):
        gate = self.parent.get(wait)
        if gate is None or self.ops[gate].kind != 'if' or gate not in self.end:
            return None
        condition = self.ops[gate].value
        if not isinstance(condition, Expr) or condition.op != '&&':
            return None
        arms = self.groups[gate]
        if len(arms) != 2 or self.ops[arms[1]].kind != 'else' or wait >= arms[1]:
            return None
        if any(o.kind != 'redraw' and not _identity(o) for o in self.ops[gate + 1:wait]):
            return None
        if any(not _identity(o) for o in self.ops[wait + 1:arms[1]]):
            return None
        ordinary = arms[1] + 1
        if ordinary + 1 != self.end[gate] or self.ops[ordinary].kind != ('input-text' if slot == 'RESULTS' else 'input-int'):
            return None
        pc = accepted
        result = Slot(slot, (0,))
        while pc is not None:
            op = self.ops[pc]
            if op.kind == 'tooltip-delay' or _identity(op):
                pc = self.after(pc)
                continue
            if op.kind not in {'if', 'select'} or pc not in self.end:
                return None
            siblings = self.groups[pc]
            for i, arm in enumerate(siblings):
                test = self.ops[arm]
                if op.kind == 'select':
                    matched = op.value == result and test.kind == 'case' and fallback in test.value
                else:
                    matched = test.kind in {'if', 'elseif'} and isinstance(test.value, Expr) and test.value.op == '==' and (
                        test.value.args == (result, fallback) or test.value.args == (fallback, result))
                if matched:
                    stop = siblings[i + 1] if i + 1 < len(siblings) else self.end[pc]
                    route = self.repaint(arm, stop, wait)
                    return (*route, gate, ordinary) if route is not None else None
            # Only the miss edge of a guard with no ELSE can reach a later
            # dispatch with the same input. Never scan bodies containing calls.
            if op.kind == 'select' or self.ops[siblings[-1]].kind == 'else':
                return None
            pc = self.after(self.end[pc])
        return None


def identify_waits(ops: Iterable[Op]) -> tuple[WaitIntent, ...]:
    stream = tuple(ops)
    flow = _Flow(stream)
    intents = []
    for index, op in enumerate(stream):
        if op.kind not in _WAITS:
            continue
        timed = op.kind.startswith('timed-')
        slot = _INPUTS.get(op.kind)
        time = op.value[0] if timed else None
        fallback = op.value[1] if timed and slot else None
        following = flow.after(index)
        accepted = following + 1 if following is not None else len(stream) + 1
        period = presentation_period(time) if op.kind in {'timed-int', 'timed-text'} else None
        route = None
        if period is not None and isinstance(fallback, (int, Literal)):
            route = flow.presentation(index, following, slot, fallback)
        if route is not None:
            paint, target, gate, ordinary = route
            intents.append(WaitIntent(index + 1, op.kind, 2, None, None, accepted, None, None,
                                      paint + 1, op.at, slot, time, period, target + 1, gate + 1, ordinary + 1))
        else:
            # A deadline commits the evaluated fallback, then performs the same
            # authored result dispatch as an answer, never a guessed RETURN.
            intents.append(WaitIntent(index + 1, op.kind, int(timed), time, fallback, accepted,
                                      None, accepted if timed else None, None, op.at, slot))
    return tuple(intents)
