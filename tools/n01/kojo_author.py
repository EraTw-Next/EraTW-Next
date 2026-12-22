"""Two book-local, effectful registrations. Never synthesize a store or a selector."""
from dataclasses import replace
from hashlib import sha256

from .kojo_calls import _book
from .kojo_indices import _read
from .kojo_slots import registration_bytes
from .symbols import Symbols
from .terms import Invalid, Parameter, Slot, Store, TextStore, _index_shadowed


WORK = 'm_kojo_k142'
REG = 'm_kojo_k50_2'
HOOK = 'm_kojo_flandre_tokikorin_flagsetting_k50'
PREFIX = '_flandre_tokikorin'
_AUTHOR = '芙兰-白泽球(23.3.5) 修复'
_M = (142, 'Momoyo', ('142 Momoyo [百々世]', 'Momoyo'))
_F = (50, _AUTHOR, ('050 Flandre [フラン]', _AUTHOR))
_V17 = (50, _AUTHOR, ('【50】' + _AUTHOR,))
_DISPATCH = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
# v17 CASE FLAGSETTING, lines 524–555: guard -> registration -> clear -> TRYCCALL.
_DISPATCH_HASH = '3ba446cbfd78365b6f85dd748c6934fc3bd2fff957744c92ba01698b6ba29fd1'
_WRITES = (Store(Slot('CFLAG', (50, 371)), 0), Store(Slot('CFLAG', (50, 372)), 1))


def _frame(r, u, kind):
    return (r['kind'] == kind and not r['conflict'] and r['book_type'] == '实装候选'
            and u and not u.issues and not u.method and not u.private and not u.returns
            and u.params == ((Parameter(Slot('ARG', (0,)), 0),) if kind == 'resolver' else ())
            and u.source_name == r['name'] and u.name == r['name'].casefold()
            and u.header.line == r['line'])


def _work_book(r):
    return (r and r['name'] == 'M_KOJO_K142' and _book(r) == _M and r['kind'] == 'resolver'
            and r['status'] == 'added' and not r['conflict'] and r['match'] == '单侧'
            and r['path'].endswith('/M_KOJO_K142_events.ERB') and r['line'] == 25)


def work_symbols(old, new, row, symbols, package):
    """A view of v17 CSTR column 3 for the actual incoming Momoyo source only."""
    if not _work_book(row):
        return symbols
    key = '工作情报'
    prior = symbols.names.get(('CSTR', '工作情報'))
    if (not prior or prior.number != 3 or not symbols.native or not symbols.engine_ordered
            or package.opaque or package.labels[key] or package.declarations[key]
            or _index_shadowed(key, symbols) or ('CSTR', key) in symbols.names):
        return symbols
    for root, spelling in ((old, '工作情報'), (new, key)):
        path = 'CSV/CSTR.csv'
        table = Symbols(native=True, engine_ordered=True)
        table.table(path, _read(root, path), strict=False)
        field = table.names.get(('CSTR', spelling))
        sizes = [s.split(';', 1)[0].strip() for s in _read(root, 'CSV/VariableSize.csv').decode('utf-8-sig').splitlines()
                 if s.partition(',')[0].strip().upper() == 'CSTR']
        if not field or field.number != 3 or sizes != ['CSTR,100']:
            return symbols
    return replace(symbols, names=symbols.names | {('CSTR', key): prior})


def work(r, u):
    if not (_work_book(r) and _frame(r, u, 'resolver') and len(u.ops) == 2):
        return False
    store, end = u.ops
    return (store.kind == 'text-store' and isinstance(store.value, TextStore)
            and store.value.dest == Slot('CSTR', (142, 3)) and type(store.value.value) is str
            and store.value.value and store.at.line == 32 and end.kind == 'return' and end.value == 1)


def _registration(ops, count):
    return (len(ops) == count + 1 and ops[-1].kind == 'return' and ops[-1].value == 1
            and all(op.kind == 'text-store' and isinstance(op.value, TextStore)
                    and op.value.dest == Slot('RESULTS', (i,)) and type(op.value.value) is str
                    for i, op in enumerate(ops[:count])) and ops[0].value.value == PREFIX)


def moved_flags(r, lookup, index, old, previous, sources, reachable):
    """A move across two real labels, not permission to discard the earlier writes.

    The ordinary selector must NOT run the hook. On initialization the same
    dispatcher clears both cells after registration, before entering the hook.
    """
    h = index.get(HOOK)
    if (not h or REG not in old or HOOK not in old or r['name'] != 'M_KOJO_K50_2'
            or h['name'] != 'M_KOJO_flandre_tokikorin_FLAGSETTING_K50'
            or r['path'] != h['path'] or not reachable(REG) or not reachable(HOOK)
            or sha256(sources.get(_DISPATCH, b'')).hexdigest() != _DISPATCH_HASH):
        return False
    pair = []
    for row, key, kind in ((r, REG, 'resolver'), (h, HOOK, 'auxiliary')):
        path, before = old[key]
        p = previous.get((row['old_path'], row['old_line']))
        after = lookup.get((key, row['line']))
        if (not p or path != p['path'] or p['name'] != row['name'] or _book(p) != _V17
                or _book(row) != _F or row['match'] != '同目录名' or row['status'] != 'changed'
                or p['key'] != row['key'] or not _frame(p, before, kind) or not _frame(row, after, kind)):
            return False
        registration_bytes(p, sources[path])
        pair.append((before.ops, after.ops))
    (a, b), (empty, hook) = pair
    return (len(a) == 5 and _registration(a[:2] + a[-1:], 2) and _registration(b, 3)
            and a[1].value == b[1].value and len(empty) == 1 and empty[0].kind == 'fallthrough'
            and all(len(ops) == 2 and all(o.kind == 'store' for o in ops)
                    and tuple(o.value for o in ops) == _WRITES for ops in (a[2:4], hook)))


def verify(selected, owners, chains, routed):
    if REG in selected or HOOK in selected:
        if (not {REG, HOOK} <= selected & chains & routed or owners.get(HOOK) != REG
                or owners.get(REG) != REG):
            raise Invalid('author-incomplete-flag-move')
    if WORK in selected and (WORK not in routed or WORK not in chains or owners.get(WORK) != WORK):
        raise Invalid('author-unbound-work')
