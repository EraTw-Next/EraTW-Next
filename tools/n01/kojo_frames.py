"""Extra kojo frame proofs, not a selector, route or call-edge grant.

Apply to already lowered units. Install the incoming unit intact: the native
binder, not the selector, is responsible for omissions and argument order.
"""
from dataclasses import fields, is_dataclass

from .compiler import Private, PrivateText, Unit
from .equivalence import equal_ir
from .kojo_calls import auxiliary_frame
from .terms import Builtin, Literal, SharedTextSlot, Slot


def _bounded(unit, defaults=(1, 1)):
    # A missing local declaration proves only cell zero here. In particular
    # the two editions do not have the same CSV default for LOCAL.
    limits = {'LOCAL': unit.local_size, 'LOCALS': unit.locals_size}
    if any(n is not None and (type(n) is not int or not 1 <= n <= 65536) for n in limits.values()):
        return False
    limits = {bank: n or fallback for (bank,n), fallback in zip(limits.items(), defaults)}
    for d in unit.private:
        if type(d) not in (Private, PrivateText) or d.name in limits:
            return False
        limits[d.name] = d.size

    # Include nested indices, format fields and both conditional arms. A
    # vector head, range or list destination isn't evidence for one cell.
    for op in unit.ops:
        if op.kind in ('integer-list-store', 'text-list-store', 'fill-row') and op.value[0].bank in limits:
            return False
        pending = [op.value]
        while pending:
            value = pending.pop()
            if isinstance(value, Slot):
                if value.bank in limits:
                    if (len(value.indices) != 1 or type(value.indices[0]) is not int
                            or not 0 <= value.indices[0] < limits[value.bank]):
                        return False
                else:
                    pending.extend(value.indices)
            elif (isinstance(value, Builtin) and value.name in ('SUMARRAY', 'MAXARRAY', 'MATCH', 'FINDELEMENT')
                  and isinstance(value.args[0], Slot) and value.args[0].bank in limits):
                return False
            elif isinstance(value, tuple):
                pending.extend(value)
            elif is_dataclass(value):
                pending.extend(getattr(value, f.name) for f in fields(value))
            elif isinstance(value, str) and value in limits:
                # Whole-bank operands (e.g. SPLIT, ARRAYCOPY) carry raw names.
                return False
    return True


def compatible_replacement(prior: Unit, unit: Unit) -> bool:
    """Only explicit LOCAL(S) capacity changes, including ordinary color labels."""
    if (prior.name != unit.name or prior.issues or not prior.ops or not auxiliary_frame(unit)
            or bool(prior.method) != bool(unit.method) or prior.returns != unit.returns
            or not equal_ir(prior.params, unit.params) or not equal_ir(prior.private, unit.private)):
        return False
    old = prior.local_size, prior.locals_size
    new = unit.local_size, unit.locals_size
    return (old != new and all(b is not None or a is None for a, b in zip(old, new))
            and _bounded(unit))


# Built-in targets identify exact cells. I/S denote distinct, owned private
# scalar destinations. The daily string arguments deliberately start at 1.
_EVENT_LAYOUTS = {
    (), ('ARG:0',), ('ARG:0', 'ARG:1'), ('ARG:0', 'I'), ('ARG:0', 'ARGS:0'),
    ('ARGS:0', 'ARG:0', 'ARG:1'),
    ('ARG:0', 'I', 'I', 'S', 'S'), ('I', 'I', 'I', 'S', 'S'),
    ('ARG:0', 'ARG:1', 'ARG:2', 'ARG:3', 'ARG:4', 'ARGS:1', 'ARGS:2'),
    ('I', 'I', 'I', 'I', 'I', 'S', 'S'),
}


def new_event_frame(unit: Unit) -> bool:
    """For added event rows only; never reinterpret an existing public ABI."""
    if (not unit.name.startswith('m_kojo_') or unit.method or unit.returns is not None
            or not auxiliary_frame(unit) or not (unit.private or unit.params)):
        return False
    owned = {d.name: d for d in unit.private}
    if any(type(d) not in (Private, PrivateText) or d.size != 1 or d.const for d in unit.private):
        return False
    layout = []
    seen = set()
    for p in unit.params:
        dest = p.dest
        if dest in seen:
            return False
        seen.add(dest)
        if dest.bank in ('ARG', 'ARGS'):
            if type(dest) is not Slot:
                return False
            layout.append(dest.render())
            text = dest.bank == 'ARGS'
        else:
            decl = owned.get(dest.bank)
            if decl is None or decl.initial or dest.indices != (0,):
                return False
            text = type(decl) is PrivateText
            if type(dest) is not (SharedTextSlot if text else Slot):
                return False
            layout.append('S' if text else 'I')
        if not equal_ir(p.default, Literal('') if text else 0):
            return False
    return tuple(layout) in _EVENT_LAYOUTS and _bounded(unit)


def value_event(unit, prior=None):
    """The entry ABI consists of by-value formals, not body-local scratch.

    Only for the 4.981 overlay: defaults 200/100 fit v17's 500/100.
    Preserve old persistent private cells, reject references, aliases and
    whole-array operations for which a different default length is observable.
    """
    if (unit.method or unit.returns or unit.prefix_calls or not auxiliary_frame(unit)
            or not _bounded(unit, (200, 100))):
        return False
    owned = {d.name: d for d in unit.private}
    if prior is not None:
        if (prior.name != unit.name or prior.method or prior.returns or prior.issues
                or not equal_ir(prior.params, unit.params)):
            return False
        for d in prior.private:
            if type(d) not in (Private, PrivateText):
                return False
            if not d.dynamic and not equal_ir(d, owned.get(d.name)):
                return False
    seen = set()
    for p in unit.params:
        dest = p.dest
        if dest in seen or len(dest.indices) != 1 or type(dest.indices[0]) is not int:
            return False
        seen.add(dest)
        if dest.bank in ('ARG', 'ARGS'):
            text = dest.bank == 'ARGS'
            if type(dest) is not Slot or not 0 <= dest.indices[0] < (100 if text else 200):
                return False
        else:
            d = owned.get(dest.bank)
            if not d or d.const or not 0 <= dest.indices[0] < d.size:
                return False
            text = type(d) is PrivateText
            if type(dest) is not (SharedTextSlot if text else Slot):
                return False
        if not equal_ir(p.default, Literal('') if text else 0):
            return False
    return True


def scratch_layout(prior, unit):
    """Transient declarations are not part of the caller ABI. Keep persistent ones identical."""
    if (unit.name != prior.name or prior.issues or not prior.ops or not auxiliary_frame(unit)
            or bool(unit.method) != bool(prior.method) or unit.returns != prior.returns
            or not equal_ir(unit.params, prior.params) or unit.prefix_calls
            or (unit.local_size, unit.locals_size) != (prior.local_size, prior.locals_size)):
        return False
    if any(type(d) not in (Private, PrivateText) for d in (*prior.private, *unit.private)):
        return False
    def stable(u):
        return tuple(d._replace(at=None) for d in u.private if not d.dynamic and not d.const)
    before, after = stable(prior), stable(unit)
    if equal_ir(before, after):
        return True
    # A removed scalar declared only to parse a built-in table subscript is
    # not a caller argument. Keep all other persistent slots and their order.
    used = {p.dest.bank.upper() for p in prior.params}
    if any(o.kind in ('call-method','call-form-method') for o in prior.ops):
        return False
    removed = [d for d in before if d.name not in {x.name for x in after}]
    if not removed or not all(type(d) is Private and d.size==1 and not d.initial
                              and d.name.upper()=='TOTALEX' and d.name.upper() not in used for d in removed):
        return False
    if any(getattr(getattr(o.value,'dest',None),'bank','').upper()=='TOTALEX' for o in prior.ops):
        return False
    return equal_ir(tuple(d for d in before if d not in removed),after)
