"""Static, by-value kojo edges. Selection is still event-rooted in KojoSession.

A parse grant is not a dependency, and a known signature is not a fallback
body. Keep changed labels in the required closure even when lowering fails.
"""
from __future__ import annotations

from dataclasses import replace

from .batch import _candidates, _template, _text_arguments, _try_steps
from .compiler import EVENTS, PRIVATE_RESERVED, SYSTEM, SYSTEM_NUMBER, SYSTEM_VARIABLES, PrivateRef
from .dispatch import may_name
from .gates import _fold
from .kojo_delta import BASE, PERSONAL
from .symbols import BUILTINS, HOST_FUNCTIONS, PackageNames, builtin_conflicts
from .terms import (Call, Choice, ConditionalText, Format, FormCall, Invalid, Literal,
                    Method, NAME, TextChoice, TextMethod, calls)


_RESERVED = BUILTINS | HOST_FUNCTIONS | PRIVATE_RESERVED | SYSTEM_VARIABLES


def _book(row):
    # Same directory identity as kojo_delta.read_tree, not a filename prefix.
    if not row or row['actor'] is None:
        return None
    prefix = (BASE / PERSONAL).as_posix() + '/'
    if not row['path'].startswith(prefix):
        return None
    parts = row['path'][len(prefix):].split('/')
    if len(parts) < 2:
        return None
    folder = parts[:1] if parts[0].startswith('【') or len(parts) == 2 else parts[:2]
    return row['actor'], row['author'], tuple(folder)


def auxiliary_candidate(row, selector, previous, symbols, package):
    """Additional labels only, after the normal actor, unique-name and resolver checks."""
    if (row['kind'] != 'auxiliary' or row['book_type'] != '实装候选' or row['conflict']
            or row['actor'] is None or row['status'] not in ('added', 'changed')
            or not selector or selector['kind'] != 'resolver' or selector['conflict']
            or selector['status'] == 'ambiguous' or not _book(row) or _book(selector) != _book(row)):
        return False
    spelling = row['name']
    key = spelling.casefold()
    upper = key.upper()
    if (not NAME.fullmatch(spelling) or spelling.lower() != key or len(spelling) != len(key)
            or spelling.upper() != upper or key in SYSTEM or key in EVENTS or SYSTEM_NUMBER.fullmatch(key)
            or package.opaque or not symbols.headers_known or symbols.macro_names is None
            or upper in _RESERVED or upper in symbols.reserved or upper in symbols.macro_names
            or upper in symbols.constant_keys or symbols.has_shared(spelling) or package.declarations[upper]):
        return False
    if row['status'] == 'added':
        return not package.labels[key]
    # A stable label alone cannot transfer a previous author's implementation.
    before = previous.get((row['old_path'], row['old_line']))
    owner = previous.get((selector['old_path'], selector['old_line']))
    return bool(package.labels[key] == 1 and before and owner and not before['conflict']
                and before['kind'] == 'auxiliary' and owner['kind'] == 'resolver'
                and before['name'].casefold() == key and before['actor'] == owner['actor'] == row['actor']
                and not owner['conflict'] and _book(before) and _book(before) == _book(owner))


def helper_symbols(symbols, blocks):
    """Read only verified added auxiliary blocks; never mutate the base parse environment.

    blocks yields (casefolded name, bytes) after auxiliary_candidate and the
    inventory hash check. A declaration only permits parsing incoming calls;
    checked_edge and the final binder still require the actual typed definition.
    """
    integer, text = set(), set()
    for key, raw in blocks:
        if b'#FUNCTION' not in raw.upper():
            continue
        local = PackageNames()
        conflicts = builtin_conflicts(raw, local, erb=True, numeric_renames=symbols.numeric_renames)
        if conflicts or local.opaque or local.labels != {key: 1} or local.declarations[key.upper()]:
            continue
        if key in local.methods(symbols.reserved | _RESERVED, macro_names=symbols.macro_names):
            (text if key in local.strings else integer).add(key)
    return replace(symbols, methods=frozenset(symbols.methods) | integer | text,
                   text_methods=symbols.text_methods | text)


def auxiliary_frame(unit):
    """Only local by-value parameters. A replacement additionally needs the original ABI."""
    if (not unit.ops or unit.issues or unit.empty_candidate or unit.adapted_return
            or any(op.kind in ('placeholder', 'fallthrough') for op in unit.ops)
            or any(isinstance(d, PrivateRef) or d.name.upper() in _RESERVED for d in unit.private)):
        return False
    local = {'ARG', 'ARGS'} | {d.name for d in unit.private}
    return all(p.default is not None and p.dest.bank in local for p in unit.params)


def _procedure_form(value):
    # Fold literal fragments in both arms, never the live operand or the IR.
    if isinstance(value, str):
        return _fold(value)
    if isinstance(value, Literal):
        return Literal(_fold(value.text))
    if isinstance(value, Format):
        return Format(tuple(map(_procedure_form, value.fragments)))
    if isinstance(value, (Choice, TextChoice, ConditionalText)):
        return Choice(value.test, _procedure_form(value.yes), _procedure_form(value.no))
    return value


def foreign_helpers(build, previous, index, *, incoming=None):
    """Only B extensions. Run after lowering, before granting any candidate edges."""
    owners = {}
    added = []
    for key, row in index.items():
        if row['kind'] != 'auxiliary':
            continue
        owners[key] = _book(previous.get((row['old_path'], row['old_line'])))
        # A dynamic procedure TRY cannot invoke a method. A changed label
        # already existed; this test concerns only newly activated misses.
        if row['status'] == 'added' and (incoming is None or not incoming[key].method):
            added.append((_fold(key), key))
    added.sort()
    blocked = set()
    # Track foreign entries through existing auxiliary chains, even when the
    # final call comes from an unchanged helper in the expected book.
    links = {}
    for caller in previous.values():
        if caller['kind'] != 'auxiliary':
            continue
        key = caller['name'].casefold()
        owner = _book(caller)
        if owners.setdefault(key, owner) != owner or caller['conflict']:
            owners[key] = None
        links.setdefault(key, set())
    for path, group in build.files.items():
        for unit in group:
            caller = previous.get((path, unit.header.line))
            for op in unit.ops:
                for edge in calls(op.value):
                    if edge.name not in owners:
                        continue
                    if not owners[edge.name] or _book(caller) != owners[edge.name]:
                        blocked.add(edge.name)
                    if unit.name in links:
                        links[unit.name].add(edge.name)
                if not added or not op.kind.startswith('try') or 'form' not in op.kind:
                    continue
                form, args = op.value if isinstance(op.value, FormCall) else (op.value, ())
                folded = _procedure_form(form)
                shape = tuple(map(_fold, _template(form, exact=True)))
                for key in _candidates(shape, added):
                    if (may_name(folded, _fold(key)) and
                            (incoming is None or _try_steps(args, incoming[key].params) is not None)):
                        blocked.add(key)
    pending = list(blocked)
    while pending:
        for key in links.get(pending.pop(), ()):
            if key not in blocked:
                blocked.add(key)
                pending.append(key)
    return blocked & index.keys()


def book_declarations(rows, unique, old):
    """Reject ambiguous or mislocated intermediaries rather than choosing the last row."""
    result = {}
    for row in rows:
        if row['kind'] != 'auxiliary':
            continue
        key = row['name'].casefold()
        prior = old.get(key)
        if (unique[key] != 1 or row['conflict'] or row['status'] == 'ambiguous' or not _book(row)
                or row['status'] != 'added' and (not prior or
                    (prior[0], prior[1].header.line) != (row['old_path'], row['old_line']))):
            result[key] = dict(row, conflict=True)
        else:
            result[key] = row
    return result


def book_dependencies(deps, unchanged, changed):
    """Ownership view only: include intermediaries that _through_unchanged elides."""
    seen, pending = set(), list(deps)
    while pending:
        key = pending.pop()
        if key not in seen:
            seen.add(key)
            if key not in changed:
                pending.extend(unchanged.get(key, ()))
    return seen


def same_book(row, needs, index):
    """Use the personal declaration index, not just the successful deltas."""
    return all(other['kind'] != 'auxiliary' or (not other.get('conflict') and _book(other) == _book(row))
               for key in needs if (other := index.get(key)))


def certified_methods(build, package):
    """Look up already certified equivalent old definitions without making them replaceable."""
    result = {}
    for name, sites in build.method_groups.items():
        if package.opaque or not sites or len(sites) != package.labels[name]:
            continue
        units = [build.files[path][i] for path, i in sites]
        if all(u.name == name and u.method and not u.issues and u.ops for u in units):
            result[name] = units[0]
    return result


def checked_edge(op, edge, target, package, *, extensions=None, existing=False):
    """extensions maps B-only keys to the actual incoming unit or None on rejection."""
    method = isinstance(edge, Method)
    if (not target or target.name != edge.name or target.issues or not target.ops
            or target.ops[0].kind == 'placeholder' or target.name in EVENTS or bool(target.method) != method
            or isinstance(edge, TextMethod) != (target.returns == 'str')):
        raise Invalid('missing-or-ambiguous-call')
    if extensions is not None and edge.name in extensions:
        if target is not extensions[edge.name] or not auxiliary_frame(target):
            raise Invalid('invalid-helper-definition')
    elif not existing and (target.empty_candidate or target.adapted_return
            or any(item.kind in ('placeholder', 'fallthrough') for item in target.ops)):
        raise Invalid('invalid-helper-definition')
    if any(isinstance(d, PrivateRef) for d in target.private) or any(p.default is None for p in target.params):
        raise Invalid('reference-target')
    if op.exact_target and edge is op.value and op.exact_target != target.source_name:
        raise Invalid('call-spelling')
    args = edge.args
    if len(args) > len(target.params):
        raise Invalid('arity')
    if any(arg is None for arg in args):
        args = tuple(p.default if arg is None else arg for p, arg in zip(target.params, args))
    # A new unique procedure has zero old labels until _merge installs it.
    # Ordinary TRY/JUMP do not inherit CALL's argument conversion policy.
    direct = (op.kind == 'call' and edge is op.value and op.exact_target is None
              and package.labels[edge.name] <= 1 and edge.name not in SYSTEM
              and not SYSTEM_NUMBER.fullmatch(edge.name))
    if (method or direct) and not package.opaque and 'TOSTR' in package.builtins:
        args, _ = _text_arguments(args, target.params)
    Call(edge.name, args).values_for(target.params)
