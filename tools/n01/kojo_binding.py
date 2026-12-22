"""Evidence for existing author-local bodies. Never add a route or replace a body."""
from dataclasses import replace

from . import kojo_calls as kc, kojo_helpers as kh
from .compiler import lower
from .kojo_delta import digest
from .symbols import Symbols
from .terms import Call


_LEVEL = 'k62_aegi_level'
_DIGEST = 'f41ab5c1f22f90e328aff5cace09e02cac97ef671c231a085f1fdc10ce685994'


def _same(row, owner, previous):
    """book_declarations already checked uniqueness and the old physical site."""
    if (not row or row['conflict'] or row['status'] != 'same' or row['kind'] != 'auxiliary'
            or row['book_type'] != '实装候选' or not owner or owner['conflict']
            or owner['status'] not in ('same', 'changed') or owner['kind'] != 'resolver'
            or not kc._book(row) or kc._book(row) != kc._book(owner)):
        return False
    prior = previous.get((row['old_path'], row['old_line']))
    selector = previous.get((owner['old_path'], owner['old_line']))
    return bool(prior and selector and not prior['conflict'] and not selector['conflict']
                and prior['name'] == row['name'] and prior['kind'] == 'auxiliary'
                and prior['raw_hash'] == row['raw_hash'] and prior['actor'] == row['actor']
                and selector['kind'] == 'resolver' and selector['name'] == owner['name']
                and kc._book(prior) and kc._book(prior) == kc._book(selector))


def level_view(declarations, owners, old, previous, scope, package, read_new):
    """Validation only: a total SELECT with a real CASEELSE, not an implicit zero."""
    row = declarations.get(_LEVEL)
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None or package.labels[_LEVEL] != 1
            or _LEVEL not in old or not _same(row, owners.get((62, '輝夜')), previous)
            or row['raw_hash'] != _DIGEST):
        return {}
    path, unit = old[_LEVEL]
    if (path, unit.header.line) != (row['old_path'], row['old_line']) or not kh._typed_leaf(unit):
        return {}
    lines = read_new(row['path']).decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
    block = lines[row['line']-1:row['end']]
    if digest(block) != _DIGEST:
        return {}
    # Reparse the reviewed block with only the five PALAM columns CUP reads.
    names = {}
    for number, suffix in enumerate('ＣＶＡＢＭ'):
        key = 'PALAM', '快' + suffix
        column = scope.names.get(key)
        if not column or column.number != number:
            return {}
        names[key] = column
    raw = '\n'.join(block).encode()
    reference = Symbols(native=True, engine_ordered=True, system_no_target=False,
                        macro_names=set(), builtins=set(), names=names)
    local = kc.helper_symbols(reference, [(_LEVEL, raw)])
    parsed = lower(raw, author=False, aliases={}, symbols=local)
    if len(parsed) != 1 or not kh._typed_leaf(parsed[0]) or kh._body(parsed[0]) != kh._body(unit):
        return {}
    expected = ['store', 'select'] + ['case', 'return-method'] * 6
    expected += ['default', 'return-method', 'end-select', 'return-method']
    if [op.kind for op in unit.ops] != expected:
        return {}
    # The compiler's synthetic tail remains in the serialized original method.
    view = replace(unit, adapted_return=False)
    return {_LEVEL: view} if kc.auxiliary_frame(view) else {}


def _direct(unit):
    return {op.value.name for op in unit.ops if op.kind == 'call' and type(op.value) is Call}


def bridges(declarations, registrations, old, previous, unchanged, owners):
    """Retain only unchanged private procedures directly calling a selected peer."""
    sites = {}
    for key, row in declarations.items():
        if key in owners or key not in unchanged or unchanged[key].isdisjoint(owners):
            continue
        owner = registrations.get((row['actor'], row['author']))
        if not _same(row, owner, previous):
            continue
        path, unit = old[key]
        if (unit.method or not kc.auxiliary_frame(unit) or unit.source_name != row['name']
                or (path, unit.header.line) != (row['old_path'], row['old_line'])):
            continue
        selector = owner['name'].casefold()
        targets = {n for n in _direct(unit) if owners.get(n) == selector}
        if targets:
            sites[key] = selector, unit.header, targets
    return sites


def through_same(by_name, owners, chains, sites):
    """One bound CALL hop through an unchanged procedure; never a new root.

    The incoming caller must already have the selector+entry proof. Neither
    the intermediary nor another author's entry gets coverage by association.
    """
    found = set()
    for caller in chains:
        unit = by_name.get(caller)
        if not unit or unit.issues:
            continue
        for key in _direct(unit) & sites.keys():
            selector, header, targets = sites[key]
            bridge = by_name.get(key)
            if (owners.get(caller) != selector or not bridge or bridge.header != header
                    or bridge.method or not kc.auxiliary_frame(bridge)):
                continue
            for name in _direct(bridge) & targets:
                leaf = by_name.get(name)
                if (owners.get(name) == selector and leaf and not leaf.method
                        and kc.auxiliary_frame(leaf)):
                    found.add(name)
    return found
