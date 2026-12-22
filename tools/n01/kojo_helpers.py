"""Evidence for typed, nonempty kojo leaves ending at a physical ERB boundary.

A validation view is not an overlay. Keep the adapter flag on the frozen IR,
keep all operations (including stores), and never substitute a failed delta's
old body. The caller still checks ABI, ownership, reachability and binding.
"""
from dataclasses import replace

from . import kojo_calls as kc
from .compiler import lower
from .kojo_delta import digest
from .symbols import Symbols
from .terms import Literal, calls


# Complete 4.981 blocks, not the first RETURNF or a pattern in the caller.
# The last two stature helpers have identical executable bodies. Only K2 was run.
_REVIEWED = {
    'M_KOJO_K70_UFUFU': (70, '小鈴', 'f98d904fc61fd3665b6b4a69bd5d992834176bd098d79a558a212ef79c18a4a8'),
    'M_KOJO_K70_SADISTIC': (70, '小鈴', 'aa0ef4ef0bc317b281f820998435e53762526d36eb7bb796431109759b721018'),
    'M_KOJO_K70_KOSUZUBOOM': (70, '小鈴', 'af387a9e71eb8c0c4766eca2cffbfe140a40f5b82d43a870996d5efa752a96ee'),
    '情感狀態': (67, 'TWけね', '30732f2a36374230868f505771b3b97b8d17e47a616cbe46e4667b4364896a5d'),
    'M_KOJO_MOKA_COUNTER_MESSAGECHECK_K24_ALL': (24, '摩卡橙', 'c0da14ea654754456a1ec4e1c2527807b8ad998bc0de15461aa3cc7df2dd52a4'),
    'K59_HAIR': (59, '小悪魔長髪短髪切り替え', '33770ce8935514e8e9b7df2558b467675a64c225d86a5beb6e4425ffd54233e4'),
    'K30_DRUNK': (30, '映姫様', 'a5a58aeb99033ea8f3402f2ee6468f5814b29e15c8f5e0604645a549c952c521'),
    'K2_EXCESSIVE_STATURE_GAP': (2, 'る～こと', 'a6503fbaa4b8586cafdebf6242e6cc605e7395bf198ce040edf520364a2b708a'),
    'K78_EXCESSIVE_STATURE_GAP': (78, '穣子', '66fa3569fa7709e03abd50fbff29069fff05ae89376a09f00afb708922d3b156'),
}
_COLUMNS = {('TALENT', '恋慕'): 3, ('TALENT', '恋人'): 7, ('TALENT', '思慕'): 8,
            ('TALENT', '体型'): 100, ('TALENT', '愛欲'): 184, ('TALENT', '炮友'): 185,
            ('TCVAR', '発情'): 142, ('ABL', '受虐属性'): 15, ('ABL', '施虐属性'): 16,
            ('BASE', '酒気'): 15}


def _body(u):
    # Discard only physical coordinates: even operands in unexecuted arms,
    # write destinations, argument defaults and the structural tail must match.
    return (u.name, u.source_name, u.params, u.returns, u.local_size, u.locals_size,
            tuple(op._replace(at=None) for op in u.ops))


def _typed_leaf(u):
    if (not u.method or u.returns not in ('int', 'str') or u.private or u.issues or u.prefix_calls
            or u.empty_candidate or not u.adapted_return or len(u.ops) < 3):
        return False
    kind, default = ('return-method', 0) if u.returns == 'int' else ('return-text-method', Literal(''))
    *body, tail = u.ops
    # Only a normal IF/SELECT exit from real source, never a stub, THROW,
    # opaque transfer, procedure fallthrough or implicit-only method.
    allowed = {'if', 'elseif', 'else', 'end', 'select', 'case', 'default', 'end-select', 'store', kind}
    return (tail.kind == kind and tail.value == default and tail.at == body[-1].at
            and body[-1].kind in ('end', 'end-select') and any(op.kind == kind for op in body)
            and all(op.kind in allowed and not any(calls(op.value)) for op in body))


def prepare(declarations, eligible, owners, old, previous, scope, package, read_new):
    """After book_declarations and kojo_indices.prepare, before consuming read_new.

    Return site proofs for eligible deltas and validation-only views of exact
    unchanged leaves. The isolated parse below never grants a new symbol.
    """
    sites, same = {}, {}
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return sites, same
    # Reproduce only the reviewed operand bindings. No folder aliases, macro
    # overrides or user methods: compare against the real projected IR below.
    reference = Symbols(native=True, engine_ordered=True, system_no_target=False, macro_names=set(),
                        builtins=scope.builtins & {'GETBIT'},
                        names={k: d for k, n in _COLUMNS.items() if (d := scope.names.get(k)) and d.number == n},
                        numeric_renames={k: n for k, n in (('小铃', '70'), ('小悪魔', '59'))
                                         if scope.numeric_renames.get(k) == n})
    for name, (actor, author, expected) in _REVIEWED.items():
        key = name.casefold()
        row = declarations.get(key)
        owner = owners.get((actor, author))
        if (not row or row['name'] != name or row['actor'] != actor or row['author'] != author
                or row['kind'] != 'auxiliary' or row['book_type'] != '实装候选' or row['conflict']
                or not owner or owner['conflict'] or owner['status'] == 'ambiguous'
                or not kc._book(row) or kc._book(row) != kc._book(owner) or row['raw_hash'] != expected):
            continue
        if row['status'] == 'same':
            prior = previous.get((row['old_path'], row['old_line']))
            selector = previous.get((owner['old_path'], owner['old_line']))
            if (key not in old or package.labels[key] != 1 or not prior or not selector
                    or prior['conflict'] or selector['conflict'] or prior['kind'] != 'auxiliary'
                    or selector['kind'] != 'resolver' or prior['name'] != name or prior['actor'] != actor
                    or not kc._book(prior) or kc._book(prior) != kc._book(selector)
                    or (old[key][0], old[key][1].header.line) != (row['old_path'], row['old_line'])):
                continue
        elif key not in eligible or row['status'] not in ('added', 'changed'):
            continue
        lines = read_new(row['path']).decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
        block = lines[row['line']-1:row['end']]
        if digest(block) != expected:
            continue
        raw = '\n'.join(block).encode()
        local = kc.helper_symbols(reference, [(key, raw)])
        group = lower(raw, author=False, aliases={}, symbols=local)
        if len(group) != 1 or group[0].source_name != name or not _typed_leaf(group[0]):
            continue
        proof = _body(group[0])
        if row['status'] == 'same':
            u = old[key][1]
            if _typed_leaf(u) and _body(u) == proof:
                view = replace(u, adapted_return=False)
                if kc.auxiliary_frame(view):
                    same[key] = view
        else:
            sites[row['path'], row['line']] = proof
    return sites, same


def frames(path, group, sites, old):
    """Replace the lookup construction only, after projection and boundary checks.

    Return the group to freeze and the corresponding candidate validation map.
    Do not pass the latter to the serializer. No old, failed or foreign helper
    can inherit a delta's proof by spelling.
    """
    frozen, lookup = [], {}
    for u in group:
        proof = sites.get((path, u.header.line))
        view = u
        if proof and _typed_leaf(u) and _body(u) == proof:
            # This pinned SELECT reads BASE/MAXBASE only. Both local arrays are
            # unobservable; preserve the v17 layout rather than relaxing ABI.
            if u.source_name == 'K30_DRUNK' and u.name in old:
                prior = old[u.name][1]
                if ((u.local_size, u.locals_size) == (1, 1) and not u.params
                        and prior.local_size is None and prior.locals_size is None):
                    u = replace(u, local_size=None, locals_size=None)
            view = replace(u, adapted_return=False)
        frozen.append(u)
        lookup[u.name, u.header.line] = view
    return tuple(frozen), lookup
