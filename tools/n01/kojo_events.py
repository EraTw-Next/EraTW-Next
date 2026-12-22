"""4.981: author page only commands, and local methods used from event bodies."""
from dataclasses import replace

from . import kojo_calls as kc, kojo_dispatch as kd
from .compiler import Op
from .kojo_delta import digest
from .terms import Call, Literal, Method, Slot, Store, calls


def _commands(root):
    entries = set()
    for line in kd._read(root, 'CSV/Train.csv').decode('utf-8-sig').splitlines():
        number, _, name = line.partition(';')[0].partition(',')
        if number.strip().isdecimal() and name.strip():
            entries.add(number.strip())
    return entries


def restrict(roots, session, incoming, old):
    # A TRY pattern cannot prove that SELECTCOM exists. Remove speculative
    # roots only, not explicit nested calls, prior labels, or retained chains.
    live = _commands(session.old) & _commands(session.new)
    for key, (_, _, body, _) in session.train_callers.items():
        if key not in roots or key in session.retained or body in session.retained:
            continue
        number = key.rsplit('_', 1)[-1]
        side = '_message_scom_k' in key
        page = incoming.get(body)
        reason = None
        if (side and 'scom' + number not in old) or (not side and number not in live):
            reason = 'unproven-command-number'
        elif page and not any(op.kind in ('format', 'call', 'print-data', 'print-data-line',
                                         'data-groups', 'data-groups-wait') or
                              op.kind in ('text', 'default-text', 'default-line', 'default-pause-line')
                              and isinstance(op.value, str) and op.value.strip() not in ('', '「」')
                              for op in page.ops):
            reason = 'unproven-page-output'
        if reason:
            del roots[key]
            session.reasons[key] = reason
            if page:
                session.reasons[body] = reason


def _table(body, ret):
    # Exhaustive final SELECT, with exactly one real RETURNF per arm. Earlier
    # guards may return early; no labels, jumps, loops or other ways out.
    start = next((i for i, op in enumerate(body) if op.kind == 'select'), None)
    if start is None or any(o.kind not in ('store', 'if', 'end', ret) for o in body[:start]):
        return False
    arms = body[start + 1:-1]
    return (body[-1].kind == 'end-select' and len(arms) >= 4 and len(arms) % 2 == 0
            and arms[-2].kind == 'default' and all(o.kind == 'case' for o in arms[:-2:2])
            and all(o.kind == ret for o in arms[1::2]))


def _nature(r, body):
    # This author's mode 3 falls off the end of the numeric method (0).
    # Mode 2 must still execute the real witness query, including its callees.
    return (r['actor'] == 151 and r['author'] == 'YuugenMagan' and r['name'] == 'K151_YM_NATURE'
            and r['raw_hash'] == 'd9449884dd6b2b055a5238dfd4b9325eab7a7528fe79a309ee49723940a9b3c3'
            and [e for op in body for e in calls(op.value)] == [Method('eyewitness', ())]
            and [op.kind for op in body] == ['if', 'return-method', 'elseif', 'if', 'return-method',
                                             'else', 'return-method', 'end', 'end'])


def frames(raw, requests, lookup, eligible, declarations):
    # Only the validator sees this view. Keep the physical method, its typed
    # structural tail, dependencies and complete operands in the frozen group.
    lines = None
    for r in requests:
        k, line = r['name'].casefold(), r['line']
        if k not in eligible or declarations.get(k) is not r or r['status'] != 'added' or r['conflict']:
            continue
        u = lookup.get((k, line))
        if (not u or not u.adapted_return or not u.method or u.returns not in ('int','str')
                or u.private or u.prefix_calls or u.issues or len(u.ops) < 4 or u.source_name != r['name']):
            continue
        body, tail = u.ops[:-1], u.ops[-1]
        ret, zero = ('return-method', 0) if u.returns == 'int' else ('return-text-method', Literal(''))
        if (tail.kind != ret or tail.value != zero or tail.at != body[-1].at
                or not (_table(body, ret) or _nature(r, body))):
            continue
        if lines is None:
            lines = raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
        view = replace(u, adapted_return=False)
        if digest(lines[line-1:r['end']]) == r['raw_hash'] and kc.auxiliary_frame(view):
            lookup[k, line] = view


def plain(planned, leaves, package, scope, original, owners, prefixes, index, incoming, frozen, unique, retained):
    # H already proved the image/scene/cache interfaces. Do not create another
    # dispatcher. This 4.981 family delegates ALL scene work to the outer SEND.
    if kd.TRAIN not in leaves:
        return
    checks = {(kc._book(r), r['key'].casefold()) for r in original
              if '_message_messagecheck_' in r['name'].casefold()}
    prelude = kd._prologue(scope, False)
    paths = set()
    for k, u in incoming.items():
        r = index[k]
        if (k in planned or k in retained or r['status'] != 'added' or not kd._root(r)
                or u.private or u.params or u.prefix_calls or len(u.ops) != 2
                or u.ops[0].kind != 'call' or u.ops[0].value != Call(k + '_1', ())
                or u.ops[0].exact_target or u.ops[1].kind != 'return'
                or u.ops[1].value != Slot('RESULT', (0,))):
            continue
        owner = owners.get((r['actor'], r['author']))
        book = kc._book(r)
        if not owner or not book or kc._book(owner) != book or owner['status'] != 'added':
            continue
        sel = owner['name'].casefold()
        prefix = prefixes.get(sel)
        if not isinstance(prefix, str) or k != 'm_kojo' + prefix + r['key'].casefold()[6:]:
            continue
        paint = f"m_kojo{prefix}_color_k{r['actor']}"
        body = k + '_1'
        if any(n not in incoming or unique[n] != 1 or index[n]['status'] != 'added'
               or kc._book(index[n]) != book for n in (sel, paint, body)):
            continue
        page = incoming[body]
        if (not index[body]['implemented'] or page.params or page.method or page.prefix_calls
                or len(page.ops) < 3 or page.ops[0].kind != 'store'
                or page.ops[0].value != Store(Slot('LOCAL', (0,)), 1)
                or page.ops[1].kind != 'if' or page.ops[1].value != Slot('LOCAL', (0,))):
            continue
        suffixes = (f"m_kojo_message_messagecheck_pri_general_k{r['actor']}",
                    r['key'].casefold().replace('_message_', '_message_messagecheck_', 1))
        if any((book, s) in checks or unique[n] or package.labels[n]
               for s in suffixes for n in ('m_kojo' + prefix + s[6:],)):
            continue
        at = u.ops[0].at
        entry = tuple(op._replace(at=at, value=Call(paint, ()) if op.value == Call('kj98_paint', ())
                                  else op.value) for op in prelude)
        incoming[k] = replace(u, ops=(Op('if', kd.origin(k), at), *entry, Op('end', None, at), *u.ops))
        planned[k] = sel, paint, body, None
        paths.add(r['path'])
    for path in paths:
        raw, group = frozen[path]
        frozen[path] = raw, tuple(incoming[u.name] if u.name in planned else u for u in group)
