"""Price checked, still-unlinked calls without changing the binder's input."""
from dataclasses import replace

from .batch import _explicit_methods, _text_arguments
from .compiler import PrivateRef
from .terms import Call, Expr, Literal, Method, TextMethod, calls


def _default(value):
    # Same wire representation as batch.bind, including unary minus.
    return Expr('-', (-value,)) if type(value) is int and value < 0 else value


def estimate(measure, unit, targets, definitions, package, *, prior=False):
    """Only recover the encoder's positional-hole failure. Charge by original ABI on each side."""
    try:
        return measure(unit, targets)
    except ValueError as error:
        if error.args != ('kojo: unbound argument',) or not package or package.opaque:
            raise
        tails = {}
        for op in unit.ops:
            for edge in calls(op.value):
                method = isinstance(edge, Method)
                if not method and not any(a is None for a in edge.args):
                    continue
                # New calls have already passed checked_edge. Old units have
                # not yet been bound: never borrow defaults from a replacement.
                item = definitions.get(edge.name)
                if item is None:
                    raise
                target = item[1] if prior else item
                params = target.params
                if (target.name != edge.name or target.issues or not target.ops
                        or bool(target.method) != method or (target.returns == 'str') != isinstance(edge, TextMethod)
                        or package.labels[edge.name] > 1 or prior and package.labels[edge.name] != 1
                        or len(edge.args) > len(params) or any(type(p.default) not in (int, Literal) for p in params)
                        or any(isinstance(d, PrivateRef) for d in target.private)
                        or not method and (op.kind != 'call' or edge is not op.value or op.exact_target is not None)):
                    raise
                holes = {i: _default(params[i].default) for i,a in enumerate(edge.args) if a is None}
                args = tuple(holes.get(i, a) for i,a in enumerate(edge.args))
                positions = set()
                if 'TOSTR' in package.builtins:
                    args, positions = _text_arguments(args, params)
                values = Call(edge.name, args).values_for(params)
                extra = tuple(map(_default, values[len(args):])) if method else ()
                if holes or positions or extra:
                    tails[id(edge)] = positions, extra, holes
        if not any(holes for _, _, holes in tails.values()):
            raise
    # Rebuild children before parents, only in this ephemeral cost view.
    return measure(replace(unit, ops=_explicit_methods(unit.ops, tails)), targets)
