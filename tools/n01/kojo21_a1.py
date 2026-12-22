"""V21 A1. After kojo_bulk_routes.wire, update counter_ports with wire(...).

Only literal tea/meal sites can enter this specialization. The original
TFDV_ROUTE and all performance calls retain the real TFDV_STAGE dependency.
"""
from dataclasses import replace

from . import kojo_calls as kc, kojo_fairies as fair, kojo_finish
from .terms import Call, Invalid, _index_shadowed, calls

_KEY = 'v21a1_daily'
_PATH = fair.TF + 'DAILY_VARIANTS.ERB'
_SITES = {
    'm_kojo_三妖精_message_com_k5_301_1': (5, 301),
    'm_kojo_三妖精_message_com_k5_414_1': (5, 414),
    'm_kojo_三妖精_message_com_k5_415_1': (5, 415),
    'm_kojo_三妖精_message_com_k6_301_1': (6, 301),
    'm_kojo_三妖精_message_com_k6_414_1': (6, 414),
    'm_kojo_三妖精_message_com_k6_415_1': (6, 415),
    'm_kojo_三妖精_message_com_k7_301_1': (7, 301),
    'm_kojo_三妖精_message_com_k7_414_1': (7, 414),
    'm_kojo_三妖精_message_com_k7_415_1': (7, 415),
}


def _daily(raw, scope, project_in, aliases, lexicon):
    # frozen holds the inventory-checked fair.project stream. It already has
    # a checked NO:TARGET switch at each CALLFORM, including all three books.
    header = b'@TFDV_ROUTE(TFDV_COM)\n'
    if raw.count(header) != 1:
        return
    body = raw.split(header, 1)[1].split(b'\n@', 1)[0]
    start, end = b'\nIF TFDV_COM == 416\n', b'\nELSEIF TFDV_COM == 301\n'
    if body.count(start) != 1 or body.count(end) != 1:
        return
    common, arm = body.split(start)
    performance, sep, daily = arm.partition(end)
    if (not sep or common.count(b'TFDV_COM') != 2 or b'#DIM DYNAMIC TFDV_COM\n' not in common
            or b'SIF !GROUPMATCH(TFDV_COM, 301, 414, 415, 416) || !TFDP_CONTEXT_OK()' not in common
            or b'TFDV_P = TFDV_STAGE(TFI_SLOT(TARGET))' not in performance):
        return
    # TFDV_COM is an unchanged by-value integer. Only the impossible arm is
    # omitted; context, results, RAND ordering, per-listener score and WAIT stay live.
    source = b'@V21A1_DAILY(TFDV_COM)\n' + common + b'\nIF TFDV_COM == 301\n' + daily
    source = lexicon.project(source)
    units = project_in(source, folder=_PATH.rpartition('/')[0], aliases=dict(aliases),
                       symbols=replace(scope, dialogue_operands=True))
    if len(units) != 1:
        return
    u, = units
    if u.name != _KEY or u.method or len(u.params) != 1 or u.prefix_calls or not kc.auxiliary_frame(u):
        return
    targets = {c.name for op in u.ops for c in calls(op.value)}
    if targets != {'tfdp_context_ok', 'tfdv_bond', 'tfdv_dish_kind',
                   'tfdv_text_k5', 'tfdv_text_k6', 'tfdv_text_k7'}:
        return
    return _PATH + '#' + _KEY, source, u


def wire(incoming, index, frozen, old, package, unique, retained, views, project_in, aliases, lexicon):
    """Return a checked message port and redirect only its proven incoming callers."""
    row = index.get('tfdv_route')
    if (not row or row['path'] != _PATH or kc._book(row) != fair.BOOKS[5]
            or row['status'] != 'added' or row['conflict'] or unique['tfdv_route'] != 1
            or 'tfdv_route' in retained or 'tfdv_route' not in incoming or _PATH not in frozen
            or package.opaque or unique.get(_KEY) or _KEY in old or _KEY in incoming
            or package.labels[_KEY] or package.declarations[_KEY.upper()]):
        return {}
    scope = views.get(_PATH.rpartition('/')[0])
    if not scope or _index_shadowed(_KEY.upper(), scope):
        return {}
    try:
        port = _daily(frozen[_PATH][0], scope, project_in, aliases, lexicon)
    except Invalid:
        return {}
    if not port:
        return {}
    edits = {}
    for key, (actor, com) in _SITES.items():
        r, u = index.get(key), incoming.get(key)
        if (not r or not u or key in retained or key in old or unique[key] != 1
                or kc._book(r) != fair.BOOKS[actor] or r['kind'] != 'event' or r['conflict']
                or r['status'] != 'added' or u.issues or r['path'] not in frozen):
            continue
        sites = [o for o in u.ops if type(o.value) is Call and o.value.name == 'tfdv_route']
        if (len(sites) != 1 or sites[0].kind != 'call' or sites[0].exact_target
                or sites[0].value.args != (com,)):
            continue
        revised, = kojo_finish.project_calls((u,), {'tfdv_route': _KEY}, retained)
        edits.setdefault(r['path'], {})[key] = revised
    for path, changes in edits.items():
        raw, group = frozen[path]
        frozen[path] = raw, tuple(changes.get(u.name, u) for u in group)
        incoming.update(changes)
    return {_KEY: port} if edits else {}
