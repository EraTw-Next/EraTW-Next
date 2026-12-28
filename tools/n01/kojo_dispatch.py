"""Private 4.981 command dispatch on the v17 command/Counter service ABI.

Keep v17 TRAIN_MESSAGE and the real outer TRY. Specialize only closed, selected
COM/SCOM wrappers. The per-position, per-turn guard belongs to a native method.
"""
from collections import Counter
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_state
from .compiler import Op, Private, lower
from .kojo_indices import _read
from .kojo_delta import digest
from .terms import Call, Expr, Fill, Format, Invalid, Literal, Method, Slot, Store, _index_shadowed, calls


TRAIN = 'kj98_train_message'
_GUARD = 'kj98_once'
_ORIGIN = 'kj98_origin'
# Freeze the selected dynamic target before the image service can touch RESULTS.
# Only the first instruction of that unique wrapper can consume this key.
# A miss, a different old entry, or a nested direct call cannot claim it.
_ORIGIN_CODE = b'''@KJ98_ORIGIN(ARG, ARGS, ARGS:1, ARG:1, ARG:2)
#FUNCTION
#DIMS KJ98_SITE
IF ARG == 1
    KJ98_SITE = M_KOJO%ARGS%_MESSAGE_%ARGS:1%_K{ARG:1}_{ARG:2}
    RETURNF 0
ELSEIF ARG == 2
    KJ98_SITE =
    RETURNF 0
ENDIF
SIF TOUPPER(KJ98_SITE) != ARGS
    RETURNF 0
KJ98_SITE =
RETURNF 1
'''
_COMMAND = Format(('M_KOJO', Slot('RESULTS', (0,)), '_MESSAGE_', Slot('LOCALS', (0,)),
                   '_K', Slot('NO', ('TARGET',)), '_', Slot('LOCAL', (0,))))


# Format is an instruction operand, not a quoted method argument. Pass the
# four original live fragments by value and format them inside the method.
_MARK = Method(_ORIGIN, (1, *_COMMAND.fragments[1::2]))
_CLEAR = Method(_ORIGIN, (2, Literal(''), Literal(''), 0, 0))


def arm(unit):
    # Only the normal, registered COMMAND branch. LOCAL:1 is free between
    # 194 and 225 (source pinned in prepare); the dispatch frame owns it.
    # A miss must still execute the v17 display, TCVAR exclusion and fallback.
    ops = unit.ops
    hits = [i for i, op in enumerate(ops) if op.kind == 'try-catch-form'
            and op.value == _COMMAND and op.at.line == 208]
    if len(hits) != 1:
        raise Invalid('train-command-anchor')
    i, = hits
    j = i - 8
    k = next((n for n in range(i, len(ops)) if ops[n].at.line == 222), -1)
    if (j < 0 or k < i or ops[j].at.line != 201 or ops[j].kind != 'call'
            or ops[j].value.name != 'display_com_image' or ops[i-1].kind != 'else'
            or ops[i+1].kind != 'catch' or ops[k].kind != 'end-catch'
            or ops[k+1].kind != 'end' or ops[k+1].at.line != 223
            or ops[k+3].at.line != 225 or ops[k+3].kind != 'reset-foreground'):
        raise Invalid('train-command-boundaries')
    at, tail = ops[j].at, ops[k].at
    active = Slot('LOCAL', (1,))
    target, requested = Slot('TARGET', (0,)), Slot('ARG', (2,))
    clear = Op('call-method', _CLEAR, at)
    return replace(unit, ops=(
        *ops[:j], clear, Op('store', Store(active, 0), at),
        Op('if', Expr('==', (requested, target)), at),
        Op('store', Store(active, _MARK), at), Op('end', None, at),
        Op('if', Expr('!', (active,)), at), *ops[j:i-1],
        Op('end', None, ops[i-1].at), Op('end', None, ops[i-1].at),
        *ops[i:i+2], clear._replace(at=ops[i+1].at), *ops[i+2:k+1],
        Op('if', active, tail), Op('store', Store(target, requested), tail),
        ops[k+3]._replace(at=tail), Op('return', Slot('RESULT', (0,)), tail),
        Op('end', None, tail), *ops[k+2:]))


def finalize(leaves, selected, scope, targets, size):
    # Generate membership from the *final* closure, never tentative requests.
    # Case mismatch is resolved by the same upper-cased full label as origin().
    path, raw, old = leaves[_ORIGIN]
    labels = sorted(selected)
    if not labels or any(not re.fullmatch(r'\w+', k) or k.upper().casefold()!=k for k in labels):
        raise Invalid('train-table-label')
    table = ['    SELECTCASE TOUPPER(KJ98_SITE)']
    for start in range(0,len(labels),12):
        table.extend(('    CASE ' + ','.join('"'+k.upper()+'"' for k in labels[start:start+12]),
                      '        RETURNF 1'))
    table.extend(('    ENDSELECT', '    KJ98_SITE =', ''))
    body = raw.replace(b'    RETURNF 0', '\n'.join(table).encode()+b'    RETURNF 0', 1)
    unit, = lower(body, author=False, aliases={}, symbols=kc.helper_symbols(scope,[(_ORIGIN,body)]))
    if (unit.name != _ORIGIN or unit.params != old.params or not kc.auxiliary_frame(unit)
            or unit.returns != old.returns or unit.private != old.private):
        raise Invalid('train-table-abi')
    leaves[_ORIGIN] = path, body, unit
    return max(0, size(unit,targets)-size(old,targets))


def origin(key):
    return Method(_ORIGIN, (0, Literal(key.upper()), Literal(''), 0, 0))

_INFO = 'ERB/ステータス表示関連/INFO.ERB'
_COM = 'ERB/口上・メッセージ関連/EVENT_MESSAGE_COM.ERB'
_SEND = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
_LATE = 'ERB/ステータス計算関連/COUNTER/COUNTER_脱衣.ERB'
_COUNTER = 'ERB/ステータス計算関連/COUNTER/COUNTER_SELECT.ERB'
_CALLERS = {'source_check': ('ERB/ステータス計算関連/SOURCE/SOURCE.ERB', 489),
            'scom61': ('ERB/コマンド関連/SCOMF/SCOMF61 抱きまくら.ERB', 16)}
_V17 = {
    _INFO: 'eaa324a31425095ec0b6f8e39ad0e765d79ca86032da3521861d31657d4a6d57',
    _COM: 'c2115f2ba5672442d85268f004f4828b2ee6ed324e3ff0d961fd47d51d0f4cfd',
    _SEND: '3ba446cbfd78365b6f85dd748c6934fc3bd2fff957744c92ba01698b6ba29fd1',
    _LATE: '831d00fe6b9a78a1ce387543c65337c251dee0f2cf808716cc5b8d17144968f2',
    _COUNTER: '41c603af4d31a0d78da5a59e9a1d0fe0b1a2245352d0216a5f34e73d432dcfba',
}
_REF = {
    _INFO: '2436e7874bd1e3c9887c156aba2225ec88be13e24c56378cf6aee1afc8127bf2',
    _COM: '4e0b9642a56776db1c1fa448a57be2655be454a3f4d9bc6a3c3785b1685c0f5a',
    _SEND: 'a6c1adb407d491797540f31e75492b0e9ef141d61715c1e6087ffde3a18d59c5',
    _LATE: '276cc645c147eb4fd575433e64f3396fd1f6b94670fde940e593a420dcfb5378',
}
# These are mandatory *installed* v17 ports, not new leaf procedures. Counter
# here means the retained v17 system (not a port of the new Counter subsystem).
PORTS = {'datui_bottom_late': (_LATE, 67), 'datui_top_late': (_LATE, 132),
         'datui_top_t_late': (_LATE, 152), 'counter呼び出し処理': (_COUNTER, 1)}
_PLUGINS = {'kj98_equip11', 'kj98_equip12', 'set_kojo_color'}


def _reset(status):
    if (status.name != 'show_status' or status.header.line != 8 or status.issues or status.method
            or not status.ops or status.ops[0].kind != 'fill' or status.ops[0].value != Fill('LOCAL', 0)
            or tuple(status.ops[0].at) != (11, 243, 255)):
        raise Invalid('train-reset-anchor')
    # CALLF does not publish an ordinary procedure RESULT. Reuse the exact
    # VARSET LOCAL source span; no v17 jumps, storage or old spans are moved.
    first, *tail = status.ops
    hook = Op('call-method', Method(_GUARD, (0, 1)), first.at)
    return replace(status, ops=(first, hook, *tail))


def _lower(new, scope):
    raw = {p: _read(new, p) for p in _REF}
    if any(sha256(raw[p]).hexdigest() != h for p, h in _REF.items()):
        raise Invalid('train-reference-source')
    dim = _read(new, 'ERB/DIM.ERH').decode('utf-8-sig').splitlines()
    if (len(dim) < 986 or dim[211].strip() != '#DIM CONST 人物数量上限 = 300'
            or dim[985].strip() != '#DIM DOUBLE_MESSAGE_BLOCKED, 人物数量上限'
            or raw[_INFO].splitlines()[36].strip() != b'VARSET DOUBLE_MESSAGE_BLOCKED'):
        raise Invalid('train-storage')
    for bank, key, n in (('TEQUIP', '吸乳头', 41), ('TEQUIP', '揉胸', 42), ('CFLAG', '诶嘿嘿', 317)):
        cell = scope.names.get((bank, key))
        if not cell or cell.number != n or _index_shadowed(key, scope):
            raise Invalid('train-column')
    # The reset discriminator is separate: no invalid TARGET, including -1,
    # can be mistaken for an instruction to clear every other character.
    code = b'''@KJ98_ONCE(ARG, ARG:1)
#FUNCTION
#DIM KJ98_SEEN, 300
IF ARG:1
    VARSET KJ98_SEEN
    RETURNF 0
ENDIF
SIF KJ98_SEEN:ARG
    RETURNF 1
KJ98_SEEN:ARG = 1
RETURNF 0
'''
    local = kc.helper_symbols(scope, [(_GUARD, code), (_ORIGIN, _ORIGIN_CODE)])
    # No executable statement separates the original false exit and SETBIT.
    # Keep original line numbers for both TRYCCALLFORMs and all calls.
    lines = raw[_COM].splitlines(keepends=True)[:53]
    for line, text in ((2, '@KJ98_TRAIN_MESSAGE'), (7, 'IF KJ98_ONCE(TARGET,0)'),
                       (11, ''), (30, '        CALL KJ98_EQUIP11(LOCAL)'),
                       (32, '        CALL KJ98_EQUIP12(LOCAL)')):
        lines[line - 1] = text.encode() + b'\n'
    units = {}
    for key, path, body in ((_GUARD, 'ERB/DIM.ERH', code), (_ORIGIN, _SEND, _ORIGIN_CODE),
                            (TRAIN, _COM, b''.join(lines))):
        group = lower(body, author=False, aliases={}, symbols=local)
        if len(group) != 1 or group[0].name != key or not kc.auxiliary_frame(group[0]):
            raise Invalid('train-lowering:' + key + ':' + str([u.issues for u in group]))
        units[key] = path, body, group[0]
    method, unit = units[_GUARD][2], units[TRAIN][2]
    if (not method.method or method.returns != 'int' or len(method.private) != 1
            or not isinstance(method.private[0], Private) or method.private[0].size != 300
            or method.private[0].dynamic or method.private[0].const or method.private[0].initial
            or unit.method or unit.params or unit.private or unit.local_size != 1 or unit.locals_size != 1
            or [o.at.line for o in unit.ops if o.kind == 'try-catch-form'] != [37, 42]):
        raise Invalid('train-layout')
    return units


def _forms(unit):
    return [(o.value, o.routes) for o in unit.ops if o.kind == 'try-catch-form']


def prepare(new, scope, package, unique, old, sources):
    """Before the existing foreign-caller pass; no old miss can capture TRAIN."""
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not all(kojo_state._available(k.upper(), scope, package, unique) for k in (TRAIN, _GUARD, _ORIGIN, 'kj98_site'))
            or _index_shadowed('KJ98_SEEN', scope) or package.declarations['KJ98_SEEN']):
        return {}
    if any(sha256(sources.get(p, b'')).hexdigest() != h for p, h in _V17.items()):
        return {}
    for k, (path, line) in (PORTS | {'train_message': (_COM, 2), 'show_status': (_INFO, 8),
                                     'kojo_message_send': (_SEND, 16)}).items():
        if (k not in old or old[k][0] != path or old[k][1].header.line != line
                or not kc.auxiliary_frame(old[k][1]) or old[k][1].method):
            return {}
    for k, (path, line) in _CALLERS.items():
        if k not in old or old[k][0] != path:
            return {}
        site = [op.value for op in old[k][1].ops if op.at.line == line and op.kind == 'call']
        if (len(site) != 1 or site[0].name != 'kojo_message_send' or len(site[0].args) != 5
                or getattr(site[0].args[0], 'text', None) != 'COMMAND' or site[0].args[2] != Slot('TARGET', (0,))):
            return {}
    try:
        _reset(old['show_status'][1])
        arm(old['kojo_message_send'][1])
        units = _lower(new, scope)
        if _forms(units[TRAIN][2]) != _forms(old['train_message'][1]):
            return {}
        for op in units[TRAIN][2].ops:
            for edge in calls(op.value):
                if edge.name not in _PLUGINS:
                    target = units[_GUARD][2] if edge.name == _GUARD else old[edge.name][1]
                    kc.checked_edge(op, edge, target, package)
    except (Invalid, KeyError):
        return {}
    return units


def _prologue(scope, check, *, paint=True):
    # No priority handler is the release's sentinel -1 branch. A specific
    # checker receives NO arguments. Never infer omission from its text count.
    # Test both bits before DISPLAY/scene overwrite RESULT, without borrowing
    # the wrapper's LOCAL, RESULT:1, or introducing any persistent scratch.
    # The admitted selectors only set metadata or bits; restore the release
    # foreground before cache/check/display, never on an unarmed direct call.
    actions = ["@KJ98_ENTRY", 'RESETCOLOR', 'SIF RESULTS:1 == ""', '    RESULTS:1 = 初始',
               'SIF INRANGE(TARGET, 0, 299)', '    CALLF I4981_KC(TARGET,1,RESULTS)', 'RESULT = 0']
    display = 'CALL DISPLAY_COM_IMAGE(SELECTCOM)'
    if check:
        actions += ['CALL KJ98_CHECK', 'IF GETBIT(RESULT,1)',
                    '    IF !GETBIT(RESULT,0) && FLAG:6 > 0', display,
                    '        CALL KJ98_TRAIN_MESSAGE', '    ELSE', display, '    ENDIF',
                    '    RETURN 0', 'ENDIF', 'IF !GETBIT(RESULT,0) && FLAG:6 > 0',
                    display, '    CALL KJ98_TRAIN_MESSAGE', 'ELSE', display, 'ENDIF']
    else:
        actions += [display, 'SIF FLAG:6 > 0', '    CALL KJ98_TRAIN_MESSAGE']
    actions += ['RESULT = 0']
    if paint:
        actions += ['SIF FLAG:1031', '    CALL KJ98_PAINT', 'RESULT = 0']
    cache = kojo_state._CACHE.casefold()
    local = replace(scope, methods=scope.methods | {cache}, text_methods=scope.text_methods | {cache})
    entry, = lower(('\n'.join(actions)+'\n').encode(), author=False, aliases={}, symbols=local)
    if entry.issues or entry.ops[0].kind != 'reset-foreground' or entry.ops[5].kind != 'call-method':
        raise Invalid('train-cache-prelude')
    return entry.ops


def _redirect(unit, paint, check, prelude, *, body_only=False):
    # Keep every actual branch and the author's return, including omitted
    # TRAIN, SIF, RETURN 1 and side effects. Change only exact zero-arg calls.
    if (unit.method or unit.params or unit.private or unit.issues or not unit.ops
            or unit.prefix_calls or any(o.kind in ('goto','restart','jump') for o in unit.ops)):
        return None
    ops = list(unit.ops)
    body = False
    trains = 0
    for i, op in enumerate(ops):
        if op.kind == 'call' and op.value == Call(unit.name + '_1', ()):
            body = True
        for edge in calls(op.value):
            if edge.name != 'train_message':
                continue
            if op.kind != 'call' or edge != Call('train_message', ()) or op.exact_target:
                return None
            ops[i] = op._replace(value=Call(TRAIN, ()))
            trains += 1
    if not body or not (trains or check or body_only and paint and len(ops) == 2
                        and ops[0].kind == 'call' and ops[1][:2] == ('return', Slot('RESULT', (0,)))):
        return None
    at = unit.ops[0].at
    edges = {Call('kj98_paint', ()): Call(paint, ()), Call('kj98_check', ()): Call(check, ())}
    entry = tuple(o._replace(at=at, value=edges.get(o.value, o.value) if o.kind == 'call' else o.value)
                  for o in prelude)
    return replace(unit, ops=(Op('if', origin(unit.name), at), *entry, Op('end', None, at), *ops))


def _prior(row, old, previous):
    if not row or row['status'] not in ('changed', 'same'):
        return None
    pos = row['old_path'], row['old_line']
    before = previous.get(pos)
    label = row['name'].casefold()
    if (not before or before['conflict'] or before['kind'] != row['kind']
            or before['name'].casefold() != label or before['actor'] != row['actor']
            or label not in old or (old[label][0], old[label][1].header.line) != pos):
        return None
    return kc._book(before)


def _root(row):
    return (row['kind']=='event' and row['implemented'] and not row['conflict']
            and row['status'] in ('added','changed','same') and row['book_type']=='实装候选'
            and re.fullmatch(r'm_kojo_message_s?com_k'+str(row['actor'])+r'_(?:0|[1-9]\d*)',row['key'].casefold()))


def activate(units, leaves, package, scope, rows, owners, prefixes, index, incoming, frozen,
             old, previous, resolver, unique, reasons, original, *, absent_colors=None):
    """Work in the approved runtime namespace. Retain source-side vetoes too."""
    from . import kojo21_b1 as b1, kojo21_b3 as b3, kojo21_b4 as b4
    from .w4_abcd_facade import project_command
    if not units or not _PLUGINS <= leaves.keys() or 'display_com_image' not in old:
        return {}
    for op in units[TRAIN][2].ops:
        for edge in calls(op.value):
            if edge.name in _PLUGINS:
                target = leaves[edge.name][2]
                if target.method or len(target.params) != 1:
                    return {}
                kc.checked_edge(op, edge, target, package)
    # In particular, a rejected or ambiguous checker is NOT a miss. Compare
    # physical books before projection too; another book's old spelling may
    # now name the default runtime (#98). Only ordinary COM/SCOM checks apply.
    sources = {(r['path'], r['line']): r for r in original if _root(r)}
    source_checks = Counter((kc._book(r), r['key'].casefold()) for r in original
                            if '_message_messagecheck_' in r['name'].casefold())
    declared = {r['name'].casefold(): r for r in rows if unique[r['name'].casefold()] == 1}
    # Templates are shared only within this symbol table. Checker names,
    # command number and COM/SCOM remain specific to the physical book.
    templates = {}
    moved, paths, groups = {}, set(), {}
    for r in rows:
        if not _root(r):
            continue
        who = r['actor'], r['author']
        key = r['name'].casefold()
        owner = owners.get(who)
        book = kc._book(r)
        selector = resolver.get(who)
        prefix = prefixes.get(selector)
        if (not book or book != kc._book(owner) or not selector or owner['conflict']
                or not isinstance(prefix,str) or declared.get(key) is not r
                or key != 'm_kojo'+prefix+r['key'].casefold()[6:]):
            continue
        prior = _prior(owner, old, previous)
        if (owner['status']=='added' and selector not in incoming
                or owner['status']!='added' and not prior):
            continue
        def peer(name):
            row = declared.get(name)
            if not row or row['conflict'] or kc._book(row)!=book:
                return None
            if row['status']!='added' and (not prior or _prior(row,old,previous)!=prior):
                return None
            if name in incoming:
                return incoming[name]
            if row['status']=='same' or reasons.get(name)=='unchanged-ir':
                return old[name][1]
            return None
        unit = peer(key)
        body, paint = key+'_1', f'm_kojo{prefix}_color_k{r["actor"]}'
        if absent_colors is not None:
            body = b1.body_for(r, unit, body, peer)
        if not unit or not peer(body):
            continue
        if not peer(paint):
            # A missing optional color TRY is not a missing author. Never
            # substitute a different edition's callback or a failing body.
            if (not absent_colors or absent_colors.get(body) != paint
                    or unique[paint] or package.labels[paint] or paint in old):
                continue
            paint = None
        if key not in incoming:
            # A proven IR-identical old wrapper is a live bridge only when its
            # same-book replacement body is actually under consideration.
            # Reuse the ordinary projection group, never fabricate a new root.
            path = r['path']
            if body not in incoming or path not in frozen:
                continue
            if path not in groups:
                raw, group = frozen[path]
                groups[path] = ({v.name:v for v in group}, raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n'))
            lookup, lines = groups[path]
            if digest(lines[r['line']-1:r['end']]) != r['raw_hash']:
                raise Invalid('train-wrapper-digest')
            fresh = lookup.get(key)
            if (not fresh or fresh.issues or fresh.source_name!=r['name'] or fresh.header.line!=r['line']
                    or unit.params or unit.private or unit.method or fresh.local_size!=unit.local_size
                    or fresh.locals_size!=unit.locals_size or fresh.returns!=unit.returns
                    or tuple(o._replace(at=None) for o in fresh.ops)!=tuple(o._replace(at=None) for o in unit.ops)):
                continue
            unit = fresh
        # A rejected declaration can be absent from the projected view. Use
        # the actual source-side key as a veto even if its actor spelling also
        # changed. Only the already projected label can become a call edge.
        source = sources.get((r['path'], r['line']))
        if not source:
            continue
        ambiguous = False
        def present(priority):
            nonlocal ambiguous
            def suffix(row):
                if priority:
                    return f'm_kojo_message_messagecheck_pri_general_k{row["actor"]}'
                return row['key'].casefold().replace('_message_', '_message_messagecheck_', 1)
            label = 'm_kojo' + prefix + suffix(r)[6:]
            count = source_checks[kc._book(source), suffix(source)]
            if count > 1 or package.labels[label] > 1:
                ambiguous = True
            if unique[label] or package.labels[label] or count:
                return label
            return None
        command = project_command(r, scope, present, peer, declared, paint, templates=templates)
        if ambiguous or command is None:
            continue
        check = command.specific or (command.calls[0].name if command.calls else None)
        entry = command.entry
        adapted = b1.redirect(unit, paint, check, entry, body)
        if adapted is None:
            from .kojo_slots import AUNN_COM, AUNN_PARENT
            if (key == AUNN_PARENT and r['path'] == AUNN_COM and who == (120, '阿吽海外版')
                    and prefix == '_egg' and body == key + '_1'):
                adapted = _redirect(unit, paint, check, entry, body_only=True)
        if adapted is None and absent_colors is not None and body == key + '_1':
            from . import kojo22_p
            adapted = (b3.redirect(r, unit, paint, check, entry) or b4.redirect(r, unit, paint, check, entry)
                       or kojo22_p.redirect(r, unit, paint, check, entry))
        if adapted is None:
            continue
        index[key] = r
        incoming[key] = adapted
        reasons.pop(key,None)
        paths.add(r['path'])
        moved[key] = selector, paint, body, command
    for path in paths:
        raw, group = frozen[path]
        frozen[path] = raw, tuple(incoming[u.name] if u.name in moved else u for u in group)
    if moved:
        leaves.update(units)
    return moved


def hook(files):
    """After selection, before native binding. No change if TRAIN was not selected."""
    group = files[_INFO]
    status, = [u for u in group if u.name == 'show_status']
    updated = _reset(status)
    files[_INFO] = tuple(updated if u is status else u for u in group)
    files[_SEND] = tuple(arm(u) if u.name == 'kojo_message_send' else u for u in files[_SEND])


def bound(files, wrappers, planned, owners, chains, *, absent_colors=None):
    """Both generic catch tables must retain v17 winners, including misses."""
    from . import kojo21_b1 as b1
    required = {'train_message', TRAIN, 'kojo_message_send', 'show_status'}
    found = {u.name: u for group in files.values() for u in group if u.name in required}
    if (found.keys() != required or _forms(found[TRAIN]) != _forms(found['train_message'])
            or not all(routes for _, routes in _forms(found[TRAIN]))
            or found['show_status'].ops[1].value != Method(_GUARD, (0, 1))):
        raise ValueError('Unproven training service routes or reset')
    site, = [op for op in found['kojo_message_send'].ops if op.at.line == 208 and op.kind == 'try-catch-form']
    ops = found['kojo_message_send'].ops
    entries = [u for group in files.values() for u in group if u.name in wrappers]
    if (site.value != _COMMAND or sum(o.value == Store(Slot('LOCAL', (1,)), _MARK) for o in ops)!=1
            or len(entries) != len(wrappers) or any(not u.ops or u.ops[0].kind != 'if'
            or u.ops[0].value != origin(u.name) for u in entries)):
        raise ValueError('Missing exact one-shot command origin')
    if not wrappers or not wrappers <= {n for n, steps in site.routes or () if steps is not None}:
        raise ValueError('Missing COMMAND branch for 4.981 training')

    # Do not award a chain just because the switch contains a matching name.
    # Verify the installed author's original selector, body and check calls.
    selected = {n for o in ops if o.kind == 'try-form' and o.at.line in (180,182)
                for n, steps in o.routes or () if steps is not None}
    for unit in entries:
        owner, paint, body, command = planned[unit.name]
        required = {TRAIN, 'display_com_image'} | b1.required(unit, body)
        if paint is None:
            missing = (absent_colors or {}).get(body)
            if not missing or any(u.name == missing for group in files.values() for u in group):
                raise ValueError('Color miss changed after binding: '+unit.name)
        else:
            required.add(paint)
        if command is not None:
            required.update(command.required(unit))
        direct = {o.value.name for o in unit.ops if o.kind=='call'}
        if (owner not in selected or owners.get(unit.name)!=owner or unit.name not in chains
                or 'train_message' in direct or not required <= direct
                or any(k in owners and (owners[k]!=owner or k not in chains) for k in required)):
            raise ValueError('Incomplete bound COMMAND: '+unit.name)
