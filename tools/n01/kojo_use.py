"""Use-site proof for local, by-value lookup tables and party searches.

The incoming block, not an installed fallback, must witness every operand.
Only the candidate lookup sees the proof. Never rewrite the frozen unit.
"""
from dataclasses import replace

from . import kojo_calls as kc
from .compiler import CaseTest, Inclusive, Private
from .equivalence import equal_ir
from .kojo_delta import digest
from .symbols import Symbols
from .terms import Builtin, Counted, Draw, Expr, Invalid, Literal, Slot, calls


_COLUMNS = {('TALENT', '恋人'): 7, ('TALENT', '恋慕'): 3, ('BASE', '酒気'): 15,
            ('ABL', '親密'): 9, ('FLAG', '口上色'): 1031}
_COLORS = {'C_CREAM': 0xFFFFCC, 'C_AQUA': 0x66FFFF}


def _reference(scope):
    # No other methods, folder constants, writable shared state or user macros.
    # project_in still witnesses OPR text cases from the new DIM.ERH.
    colors = {k: scope.constants[k] for k, v in _COLORS.items()
              if k in scope.constants and scope.constant(k) == v}
    return Symbols(native=True, engine_ordered=True, macro_names=set(), compati_rand=False,
                   system_no_target=False, builtins=scope.builtins & {'GETDEFCOLOR'},
                   constants=colors, constant_keys={k:k for k in colors},
                   names={k:d for k,n in _COLUMNS.items() if (d := scope.names.get(k)) and d.number == n},
                   numeric_renames={'小铃':'70'} if scope.numeric_renames.get('小铃') == '70' else {})


def _read(value, actor, params):
    if type(value) in (int, Literal):
        return True
    if type(value) is Slot:
        if value in params or value in (Slot('TIME', (0,)), Slot('FLAG', (1031,))):
            return True
        cols = {'BASE': (15,), 'MAXBASE': (15,), 'TALENT': (3, 7), 'ABL': (9,)}
        return (len(value.indices) == 2 and value.indices[0] in (actor, 'TARGET')
                and value.indices[1] in cols.get(value.bank, ()))
    if type(value) is Expr:
        return (value.op in ('!', '==', '!=', '>', '<', '>=', '<=', '*', '/')
                and (value.op != '/' or type(value.args[-1]) is int and value.args[-1] > 0)
                and all(_read(a, actor, params) for a in value.args))
    if type(value) is Inclusive:
        return type(value.low) is type(value.high) is int and value.low <= value.high
    return type(value) is CaseTest and _read(value.value, actor, params)


def _table(unit, actor, body, ret):
    # Only guards and nested SELECTs. Each actual case must end in a typed
    # return, possibly through an exhaustive IF or nested table. An unmatched
    # outer selector may reach the original, typed ERB default. No empty arms.
    if body[-1].kind != 'end-select':
        return False
    params = {p.dest for p in unit.params}
    if (any(type(d) is not Private or not d.dynamic or d.size != 1 or d.initial or d.const
            or Slot(d.name, (0,)) not in params for d in unit.private)
            or any(p.indices != (0,) for p in params)):
        return False
    returned = False
    stack = []
    for op in body:
        kind, v = op.kind, op.value
        if kind == ret:
            if not (type(v) in (int, Literal) or v == Builtin('GETDEFCOLOR', ())):
                return False
            returned = True
        elif kind in ('select', 'if'):
            if not (_read(v, actor, params) or kind == 'select' and type(v) is Draw
                    and v.bound > 0 and v.modulo is None):
                return False
            stack.append((kind == 'if', False))
            returned = False
        elif kind in ('case', 'default', 'else', 'elseif'):
            started, fallback = stack[-1]
            if fallback or started and not returned:
                return False
            if kind == 'case' and (not v or not all(_read(x, actor, params) for x in v)):
                return False
            if kind == 'elseif' and not _read(v, actor, params):
                return False
            stack[-1] = True, kind in ('default', 'else')
            returned = False
        elif kind in ('end', 'end-select'):
            started, fallback = stack.pop()
            if not started or not returned:
                return False
            returned = fallback or not stack and kind == 'end-select'
        else:
            return False
    return returned and not stack


def _search(unit, actor, body):
    # Read TARGET[1..count], skipping the excluded actor. Only LOCAL:0
    # advances. No successful return on exhaustion: the real default is 0.
    arg, exclude = Slot('ARG', (0,)), Slot('ARG', (1,))
    item = Slot('TARGET', ('LOCAL',))
    return (not unit.private and unit.returns == 'int' and unit.local_size == 1
            and tuple((p.dest, p.default) for p in unit.params) == ((arg, 2), (exclude, actor))
            and equal_ir(tuple((o.kind, o.value) for o in body), (
                ('if', Expr('<', (arg, 2))), ('return-method', 0), ('end', None),
                ('for', Counted(Slot('LOCAL', (0,)), 1, Expr('+', (arg, 1)), 1)),
                ('if', Expr('==', (item, exclude))), ('continue', 'for'), ('end', None),
                ('return-method', item), ('next', None))))


def prove(raw, requests, lookup, eligible, declarations, scope, project_in):
    """After kojo_helpers.frames. Modify only its per-file validation lookup."""
    searches = set()
    if (not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return searches
    lines = None
    for row in requests:
        key, line = row['name'].casefold(), row['line']
        if key not in eligible or declarations.get(key) is not row or row['conflict']:
            continue
        u = lookup.get((key, line))
        if (not u or not u.adapted_return or not u.method or u.returns not in ('int', 'str')
                or u.source_name != row['name'] or u.prefix_calls or len(u.ops) < 4):
            continue
        view = replace(u, adapted_return=False)
        if not kc.auxiliary_frame(view):
            continue
        body, tail = u.ops[:-1], u.ops[-1]
        ret, zero = ('return-method', 0) if u.returns == 'int' else ('return-text-method', Literal(''))
        if tail.kind != ret or tail.at != body[-1].at or not equal_ir(tail.value, zero):
            continue
        search = row['status'] == 'added' and _search(u, row['actor'], body)
        if not search and not _table(u, row['actor'], body, ret):
            continue
        if lines is None:
            lines = raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
        block = lines[line-1:row['end']]
        if digest(block) != row['raw_hash']:
            continue
        source = '\n'.join(block).encode()
        ref = kc.helper_symbols(_reference(scope), [(key, source)])
        parsed = project_in(source, folder='', aliases={}, symbols=ref)
        if len(parsed) == 1 and equal_ir(parsed[0], u):
            lookup[key, line] = view
            if search:
                searches.add(key)
    return searches


def check_searches(unit, searches):
    # An added method has no pre-existing method edges. For each new edge
    # require the witnessed omission or an in-bounds constant in both editions.
    if searches:
        for op in unit.ops:
            for edge in calls(op.value):
                if edge.name in searches and edge.args and edge.args[0] is not None:
                    n = edge.args[0]
                    if type(n) is not int or not 0 <= n < 300:
                        raise Invalid('unproved-target-bound')
