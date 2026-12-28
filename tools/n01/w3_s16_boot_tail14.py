"""Native-import helpers; no author capability, new wire operation or implicit registration."""
from dataclasses import replace
from math import prod
import re

from .batch import EVENTS, SYSTEM, SYSTEM_NUMBER, _procedure_borrows, _try_steps, _w3_target_locations
from .compiler import Op, Private, PrivateRef, PrivateText, _private_dimension
from .kojo_core import _AxisTest
from .symbols import canonical_key
from .terms import (BareActuals, Builtin, Call, Choice, Expr, Index, SharedTextSlot, Slot,
                    Store, TextStore, RandomIndex, RandomRange, _index_shadowed, is_text, query_signature)


def private_shape(directive, extents, symbols, *, system=False):
    """extents are already split by arguments(); fold only authentic native declarations."""
    if (directive not in ('#DIM', '#DIMS') or len(extents) not in (1, 2) or
            directive == '#DIMS' and len(extents) != 1 or not symbols.engine_ordered or
            not symbols.native or not symbols.game or symbols.author_source or not symbols.headers_known):
        raise ValueError('private frame kind/rank')
    shape = []
    for text in extents:
        match = _private_dimension('SIZE,' + text, symbols)
        if match and match[3]:
            n = int(match[3])
        else:
            expr = text.strip()
            if expr.startswith('(') and expr.endswith(')'):
                expr = expr[1:-1].strip()
            m = re.fullmatch(r'(?:(\d{1,7})\s*\*\s*)?VARSIZE\(\s*"(RELATION|ITEM)"\s*(?:,\s*0\s*)?\)', expr, re.I)
            if (m and 'VARIABLESIZE' in symbols.seen_tables and 'VARSIZE' in symbols.builtins
                    and not any(_index_shadowed(k, symbols) for k in ('VARSIZE', m[2].upper()))):
                n = int(m[1] or 1) * symbols.sum_sizes.get(m[2].upper(), 0)
            elif (m := re.fullmatch(r'([1-9]\d{0,6})\s*\*\s*([1-9]\d{0,6})', expr)):
                n = int(m[1]) * int(m[2])
            else:
                raise ValueError('unresolved private extent')
        shape.append(n)
    if min(shape) <= 0 or prod(shape) > (2048 if system else 1000):
        raise ValueError('private frame extent')
    return tuple(shape)

def ordered_store(dest, rhs, axis, at, take, private, *, post=False, operator='=', shared_symbols=None):
    """After ordinary LHS permission/type checking, inside the source guard. take(bank) is a fresh local."""
    ds = {canonical_key(d.name): d for d in private}
    d = ds.get(canonical_key(dest.bank))
    text = is_text(dest)
    if (operator != ("'=" if text else '=') or text != is_text(rhs) or not isinstance(dest, Slot)
            or dest.indices not in ((), (0,)) or dest.bank in ('CALLNAME', 'NICKNAME', 'MASTERNAME')):
        raise ValueError('unproved single assignment')
    if shared_symbols is not None:
        # A static ERH vector and counter from the same authenticated header.
        # E increments even on a bad subscript. Keep the bounds check on
        # the final write, after the RHS, address read and increment.
        from .binary_pack import _ERH, _WRITABLE
        from .terms import stable_index
        if (not post or text or type(axis) is not Slot or axis.indices != (0,) or not stable_index(rhs)
                or dest.bank == axis.bank or shared_symbols.author_source):
            raise ValueError('unproved shared append')
        vector, counter = shared_symbols.shared_decl(dest.bank), shared_symbols.shared_decl(axis.bank)
        for field in (vector, counter):
            if (not field or field.source < 0 or field.kind != 'int' or field.chara or field.second or field.third
                    or field.const_values is not None or field.name in _WRITABLE or 'erh.' + field.name not in _WRITABLE
                    or replace(field, source=-1) != _ERH.get('erh.' + field.name)):
                raise ValueError('unproved shared cell')
        if vector.source != counter.source or vector.size <= 1 or counter.size != 1:
            raise ValueError('unproved shared pair')
    elif ((type(d) is not (PrivateText if text else Private) or d.const)
          and dest.bank not in (('RESULTS', 'LOCALS') if text else ('LOCAL',))):
        raise ValueError('unproved single assignment')
    elif post:
        c = ds.get(canonical_key(axis.bank)) if type(axis) is Slot else None
        if not (type(axis) is Slot and (type(c) is Private and not c.const and c.size == 1 and axis.indices == (0,)
                or axis.bank == 'LOCAL' and len(axis.indices) == 1 and type(axis.indices[0]) is int and axis.indices[0] >= 0)):
            raise ValueError('unproved postfix counter')
    make, kind = (TextStore, 'string-store') if text else (Store, 'store')
    value = take('LOCALS' if text else 'LOCAL')
    index = take('LOCAL')
    ops = [Op(kind, make(value, rhs), at), Op('store', Store(index, axis), at)]
    if post:
        # E: SafeSubtract(PlusValue(1), 1), including saturation at Int64.MaxValue.
        limit = (1 << 63) - 1
        ops.append(Op('store', Store(axis, Choice(Expr('==', (index, limit)), limit, Expr('+', (index, 1)))), at))
        index = Choice(Expr('==', (index, limit)), limit - 1, index)
    return (*ops, Op(kind, make(dest._replace(indices=(Index(index),)), value), at))


def late_query(query, rewrite, take):
    """Emit a v1 conditional, not an eager host argument. take('LOCAL') never aliases script slots."""
    head, needle, *bounds = query.args
    if not isinstance(head, Slot):
        raise ValueError('query head')
    from .binary_pack import _private_terms
    # A value method could mutate CHARANUM between the guard and a host call; not one of these sites.
    if any(not isinstance(v, (int, str, tuple, Expr, RandomIndex, RandomRange)) or
           isinstance(v, tuple) and hasattr(v, '_fields') and not isinstance(v, (Slot, Index, RandomIndex, RandomRange))
           for v in _private_terms(needle)):
        raise ValueError('unproved needle effect')
    name, bank = query.name, head.bank
    char = name in ('FINDCHARA', 'CMATCH')
    if ((name, bank) not in {('FINDCHARA', 'CFLAG'), ('FINDCHARA', 'TALENT'), ('CMATCH', 'NO'),
                             ('MATCH', 'TARGET'), ('FINDELEMENT', 'TARGET'), ('FINDELEMENT', 'RESULT')}
            or len(bounds) > 2
            or is_text(needle) or None in (needle, *bounds)):
        raise ValueError('unaudited lazy query')
    wire = f'query.{name}.{bank}.2'
    if len(head.indices) != len(query_signature(wire)[0]) - 3:
        raise ValueError('query head rank')
    binds = []
    def once(v):
        if type(v) is int:
            return v
        cell = take('LOCAL')
        binds.append((rewrite(v), cell))
        return cell
    def axes():
        return tuple(once(i.value if type(i) is Index else Slot(i, (0,)) if type(i) is str else i)
                     for i in ((0, *head.indices[1:]) if name == 'FINDCHARA' else head.indices))
    size = Slot('CHARANUM', ()) if char else Builtin(f'query.VARSIZE.{bank}.0', ())
    cols = axes() if name == 'FINDCHARA' else ()
    default = once(size) if name == 'FINDCHARA' and len(bounds) < 2 else None
    lo = once(bounds[0]) if bounds else 0
    hi = once(bounds[1]) if len(bounds) == 2 else default if default is not None else once(size)
    cols = cols or axes()
    current = once(size)
    checks = [Expr('>=', (lo, 0)), Expr('<' if char else '<=', (lo, current)),
              Expr('>=', (hi, 0)), Expr('<=', (hi, current))]
    if not char:
        checks += [Expr('>=', (cols[0], 0)), Expr('<', (cols[0], current))]
    guard = checks[0]
    for check in checks[1:]:
        guard = Expr('&&', (guard, check))
    for source, temp in reversed(binds):
        guard = _AxisTest(source, temp, guard)
    args = (lo, hi, *cols)
    # On the invalid path the *same* E overload faults before consulting its needle.
    return Choice(guard, Builtin(wire, (*args, rewrite(needle))), Builtin(wire, (*args, lo)))

_MOB = 'ERB/BBAS_MOB/MOB_SET_COMBINATION.ERB'
_BODY = 'ERB/BODY_INFO/PRINT_STATE_BODYGRAPH.ERB'
_MOD = 'ERB/fromEN/Custom_Commands/Sex Modules/ADD_SEX_MODULES.ERB'
_QOL = 'ERB/魔改内容/qol/qol_item.ERB'
_UFU = 'ERB/魔改内容/UFUFU_LOG.ERB'
_K69 = 'ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB'
_GMF = 'ERB/DLC/GENSOKYO_MAP_FIX/幻想乡地图重修.ERB'
_DIGEST = {
    _MOB: '423eaab5dae155b6fc64a0cc9f7c3c6d3825c9ca5eb2c9989d8d2cccc3dc9d84',
    _BODY: '901c158c4ba26ad0d20b2c92f8ad0071c8ad6e4c49f3b88d85a54bd7f48be8ab',
    _MOD: '89d134004e56aa958a8867ae1583473026b82380a60ba934cb468bd191abb5be',
    _QOL: '168f72077251531f332b3a46a6157092bc8ad260f4579a0d0b2cb5595835f6b8',
    _UFU: '1e731b8b5e5580e1bcc0019a236a92e73971ad0dc10b54fc0c05c0bf24396f42',
    _K69: 'f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a',
    _GMF: 'e5622183b2f3ce178ae15cda190079863708a5c3c29bad7b68bf1ef5439c03cd'}
_BODY_NAMES = frozenset('肉体情報_M ちん遍歴 肉体情報_V 肉体情報_W 肉体情報_B 肉体情報_A 肉体情報_C 肉体情報_BODY 肉体情報_HEART'.split())
_MOD_IDS = dict(zip('1_7_0 10_4 1_9 4_2 1_4 3_6 1_8 1_3 1_5 1_6_3 1_6_2 1_6_0 1_6_4 1_6_1 1_6_5 1_6_12 1_6_9 1_6_8 1_6_11'.split(),
    'A_GENERAL BALL_SUCKING BELLYJOB CUNNILINGUS FELLATIO FINGERING FOOTJOB HANDJOB TITJOB V_COWGIRL V_DOGGY V_GENERAL V_LOTUS V_MISSIONARY V_REVERSE_LOTUS V_REVERSE_SUSPENDED_CONGRESS V_STANDING_FROM_BEHIND V_STANDING_MISSIONARY V_SUSPENDED_CONGRESS'.split(), strict=True))
_ITEMS = {'ITEM_BUY_' + k for k in 'UNIQUE 折畳傘 MATOMEGAI 圣诞节禮物 禁断的知識 技巧UP 技巧DOWN 汚臭耐性UP 汚臭耐性DOWN 施虐狂DOWN 受虐狂DOWN NONE 瓶'.split()}


def route_arm(source, caller, op, target_loc, target, *, names, scopes, domain=(), public=None, shared=(), root=None):
    """Bind a matched arm from the linker's complete site-local domain; never convert a foreign hit to a miss."""
    p, line, key, path = source.path, op.at.line, target.source_name, target_loc[0]
    domain = {n.casefold() for n in domain}
    if (p not in _DIGEST or source.digest != _DIGEST[p] or caller[0][0] != p or caller[1].author or target.author
            or target.issues or target.method or target.name in EVENTS or target.name in SYSTEM or SYSTEM_NUMBER.fullmatch(target.name)
            or key.casefold() != target.name or scopes is None or op.kind not in ('try-form-args', 'try-catch-form-args', 'try-catch-form')
            or _w3_target_locations(target.name, caller[0], names, scopes=scopes, public_actor_nos=public,
                                    shared_edges=shared) != (target_loc,)):
        raise ValueError('unproved callback identity/domain')
    args = getattr(op.value, 'args', ())
    refs = {d.name: d for d in target.private if type(d) is PrivateRef}
    if p == _MOB and line == 13 and key.startswith('SET_MOB_COMBINATION_') and path == p:
        if (caller[1].name != 'set_mob_combination' or len(target.params) not in (2, 3) or len(args) != 3
                or not isinstance(args, BareActuals) or not {0, 1} <= args.bare
                or tuple(args[:2]) != (Slot('COL_DATA', (0,)), Slot('PALETTE', (0,))) or not root
                or tuple(p.dest.bank for p in target.params[:2]) != ('COL_DATA', 'PALETTE')
                or set(refs) != {'COL_DATA', 'PALETTE'} or any(r.text or r.rank != 1 for r in refs.values())):
            raise ValueError('BBAS owner/shape')
        src, parent, edge = root  # The originating frame, not just two alleged lengths.
        vectors = {d.name: d.size for d in parent.private if type(d) is Private and d.dynamic and not d.const}
        if (src.path != 'ERB/BBAS_MOB/MOB_CREATE.ERB' or src.digest != '76c04ce7d32ac44fffb3c2407db874ad2300e9d6bca40776a5eba466d433632a'
                or parent.author or parent.name != 'mob_string_create' or edge not in (*parent.ops, *parent.prefix_calls)
                or edge.kind != 'call' or edge.at.line not in (83, 87) or edge.value.name != caller[1].name
                or tuple(edge.value.args[:2]) != tuple(args[:2]) or not {0, 1} <= getattr(edge.value.args, 'bare', set())
                or (vectors.get('COL_DATA'), vectors.get('PALETTE')) != (10, 128)):
            raise ValueError('unproved BBAS root')
        args = BareActuals(args[:len(target.params)], args.bare & {0, 1})
        fixed = _procedure_borrows(caller[1], target, Call(target.name, args), refs)
        return Call(target.name, tuple(fixed.get(i, v) for i, v in enumerate(args)))
    mod = p == _MOD and line in (208, 311)
    if mod:
        prefix, width = ('ADD_SEX_ABLE_', 1) if line == 208 else ('ADD_SEX_ACTION_', 2)
        valid = (key.startswith(prefix) and key[len(prefix):] in _MOD_IDS and
                 path == p.rpartition('/')[0] + '/Modules/MODULE_' + _MOD_IDS[key[len(prefix):]] + '.ERB' and len(args) == len(target.params) == width)
    elif p == _BODY and line in (28, 33):
        valid = (key.casefold() in domain and key in _BODY_NAMES and domain <= {n.casefold() for n in _BODY_NAMES} and
                 path in ('ERB/BODY_INFO/BODY_INFO.ERB', 'ERB/ステータス表示関連/PRINT_STATE2.ERB'))
    elif p == _QOL and line == 288:
        valid = path == p and key.casefold() in domain and domain <= {n.casefold() for n in _ITEMS}
    elif p == _GMF and line == 123 or p == _K69 and line in (515, 522, 529, 536, 543, 550, 586):
        valid = key.casefold() in domain
    else:
        valid = False
    if not valid or refs or any(is_text(a) for a in args) or any(is_text(p.dest) for p in target.params):
        raise ValueError('unproved value callback')
    if any(p.default is None for p in target.params[len(args):]):
        return None  # Real TRY conversion miss; the caller must retain CATCH and linked dependencies.
    return _try_steps(args, target.params)

_VIEWS = {'print_ufufu_log_list': (182, 534, 4, 556),
          'calc_and_print_ufufu_stats': (185, 466, 2, 490),
          'create_ufufu_log_view_list': (162, 337, 2, None)}


def ufufu_view(source, op, target, incoming, field):
    """Capture only the shared array; REF_COUNT still borrows its caller's live cell."""
    from .binary_pack import _ERH, _private_terms
    from .terms import Fill
    if target.name not in _VIEWS:
        raise ValueError('unknown history view')
    row, header, width, read = _VIEWS[target.name]
    formal = 'ARR_IDS' if read else 'REF_ARR'
    if (source.path != _UFU or source.digest != _DIGEST[_UFU] or op.kind != 'call' or op.at.line != row or
            tuple(incoming) != ((_UFU, 'show_ufufu_history', row),) or target.author or target.issues or target.method or
            target.header.line != header or op.value.name != target.name or op.routes is not None or
            len(op.value.args) != width or op.value.args[0] != Slot('TEMP_LOG_ROWS', (0,)) or
            0 not in getattr(op.value.args, 'bare', ()) or not field or field.size != 10000 or
            field != replace(_ERH['erh.TEMP_LOG_ROWS'], source=field.source) or len(target.params) != width or
            target.params[0].dest != Slot(formal, (0,)) or target.params[0].default is not None or
            any(canonical_key(d.name) == field.name for d in target.private)):
        raise ValueError('unproved shared view')
    refs = [d for d in target.private if type(d) is PrivateRef]
    if ([d.name for d in refs] != ([formal] if read else [formal, 'REF_COUNT']) or
            any(d.text or d.rank != 1 for d in refs)):
        raise ValueError('shared view type')
    args = op.value.args[1:]
    if not read:
        if (args != (Slot('L_LOG_COUNT', (0,)),) or 1 not in op.value.args.bare or
                target.params[1].dest.bank != 'REF_COUNT' or target.params[1].default is not None):
            raise ValueError('unproved count reference')
        args = BareActuals(args, {0})
    expected = {read} if read else {346, 387, 396, 400, 406, 408}
    ops = []
    for item in target.ops:
        v, line = item.value, item.at.line
        if not any(type(a) is str and a == formal for a in _private_terms(v)):
            ops.append(item)
            continue
        if line not in expected:
            raise ValueError('shared view escape/write')
        expected.remove(line)
        if line == 346 and item.kind == 'fill' and v == Fill(formal, 0):
            v = Fill(field.name, 0)
        elif line == 406 and item.kind == 'clear-array' and v == formal:
            v = field.name
        elif item.kind == 'store' and type(v) is Store and v.operator == '=':
            rhs = v.value
            if line in (387, 396):
                index = 3 if line == 387 else 1
                if type(rhs) is not Builtin or rhs.name != ('closed.dt_select' if line == 387 else 'dt.DT_CELL_GET.sisi'):
                    raise ValueError('history table access')
                cell = rhs.args[index]
            else:
                cell = v.dest if line == 408 else rhs
            if (type(cell) is not Slot or cell.bank != formal or
                    (cell.indices != (0,) if line == 387 else cell.indices not in (('L_IDX',), (Index(Slot('L_IDX', (0,))),))) or
                    read and v.dest.bank != 'L_ROW_INDEX'):
                raise ValueError('shared view index')
            bound = cell._replace(bank=field.name)
            if line in (387, 396):
                bound = replace(rhs, args=(*rhs.args[:index], bound, *rhs.args[index+1:]))
            v = v._replace(dest=bound) if line == 408 else v._replace(value=bound)
        else:
            raise ValueError('shared view use')
        if any(type(a) is str and a == formal for a in _private_terms(v)):
            raise ValueError('shared view escape')
        ops.append(item._replace(value=v))
    if expected:
        raise ValueError('missing shared access')
    return (op._replace(value=Call(target.name, args)), replace(target, params=target.params[1:],
            private=tuple(d for d in target.private if d is not refs[0]), ops=tuple(ops)))
