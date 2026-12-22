"""The paired 4.981 predecessor book uses v17's existing K158 dispatcher.

This is a declaration/edge view, not an actor-ID conversion. In particular the
character tables, old selector, caller's TARGET and all operands stay in v17.
"""
from __future__ import annotations

from collections import Counter
from dataclasses import dataclass
import re

from .kojo_calls import _book
from .kojo_delta import role_key
from .kojo_slots import Projection, identity, registration_bytes
from .terms import Invalid, Parameter, Slot, calls


_PRIOR = (158, '先代', ('【158】先代',))
_RELEASE = (159, '159 先代', ('159 先代',))
_MATCH = '换号同名及多事件同输出'
_REG = 'm_kojo_k158'
_ROLE = re.compile(r'(?:^|_)k(158|159|160)(?=_|$)', re.I)


def _registered(u):
    return (not u.issues and not u.private and not u.method and not u.returns
            and u.params == (Parameter(Slot('ARG', (0,)), 0),) and len(u.ops) == 1
            and u.ops[0].kind == 'return' and u.ops[0].value == 1)


def _sensitive(value):
    # Reject ambiguous constants, including nested call arguments and slot
    # indices. Source spans are deliberately not part of this inspection.
    if type(value) is int:
        return value in (158, 159, 160)
    if isinstance(value, tuple):
        return any(_sensitive(v) for v in value)
    if hasattr(value, '__dataclass_fields__'):
        return any(_sensitive(getattr(value, k)) for k in value.__dataclass_fields__ if k != 'at')
    return False


@dataclass(frozen=True)
class Alternate(Projection):
    sites: dict
    edges: frozenset
    events: frozenset
    selector: tuple

    def row(self, r):
        row = super().row(r)
        if identity(r) not in self.sites:
            return row
        return dict(row, actor=158, author='先代', key=role_key(r['key'], 159, 158))

    def retained_key(self, receipt):
        if (str(receipt['actor']), receipt['author']) != ('159', '159 先代'):
            return super().retained_key(receipt)
        key = self.retained_names.get((159, receipt['author'], receipt['name'], receipt['kind'], receipt['status']))
        if not key or receipt.get('runtime', '').casefold() != key:
            raise Invalid('alternate-receipt')
        return key

    def unit(self, path, u):
        site = path, u.header.line
        if u.issues:
            return super().unit(path, u)
        if site in self.sites:
            if self.sites[site] != u.source_name or u.method or _sensitive(u.params) or _sensitive(u.private):
                raise Invalid('alternate-frame')
            if u.name == 'm_kojo_k159' and not _registered(u):
                raise Invalid('alternate-selector')
            for op in (*u.ops, *u.prefix_calls):
                if _sensitive(op.value):
                    raise Invalid('alternate-role-operand')
                for c in calls(op.value):
                    if _ROLE.search(c.name) and c.name not in self.edges:
                        raise Invalid('alternate-unpaired-call')
        elif any(c.name.startswith('m_kojo_') and (role := _ROLE.search(c.name)) and role[1] in ('158', '159')
                 for op in (*u.ops, *u.prefix_calls) for c in calls(op.value)):
            # Another author's K158 refers to a different character in 4.981;
            # neither that call nor a foreign K159 may bind to v17's predecessor.
            raise Invalid('alternate-foreign-call')
        return super().unit(path, u)


def identified(view, r):
    """Exception to same-number identity only for this exact projected row."""
    pos = identity(r)
    return (isinstance(view, Alternate) and pos in view.sites and (r['actor'], r['author']) == _PRIOR[:2]
            and r['name'] == view.names[pos] and _book(r)[2] == _RELEASE[2])


def _pair(r, previous, old, package):
    """Use the scanner's paired event identity, never just an available label."""
    if (_book(r) != _RELEASE or r['match'] != _MATCH or r['book_type'] != '实装候选' or r['conflict']
            or r['status'] not in ('same', 'changed') or not r['name'].startswith('M_KOJO_')
            or not re.fullmatch(r'\w+', r['name']) or _ROLE.findall(r['name']) != ['159']):
        return None
    if r['kind'] == 'resolver':
        if r['name'] != 'M_KOJO_K159' or r['key'] != '@resolver' or r['status'] != 'changed':
            return None
    elif r['kind'] not in ('event', 'auxiliary') or r['key'] != r['name'].upper():
        return None
    name = role_key(r['name'], 159, 158)
    key = name.casefold()
    if name == r['name']:
        return None
    coord = r['old_path'], r['old_line']
    p = previous.get(coord)
    if (not p or _book(p) != _PRIOR or p['conflict'] or p['match'] != _MATCH or p['kind'] != r['kind']
            or p['status'] != r['status'] or p['key'] != r['key'] or p['name'] != name
            or package.labels[key] != 1 or key not in old):
        return None
    path, u = old[key]
    if (path, u.header.line) != coord or u.source_name != name or u.name != key or u.issues:
        return None
    return name


def extend(base, original, previous, old, package, old_roles, new_roles, reachable, *, read_new, read_old, lower):
    rows = [r for r in original if r['actor'] == 159 and _book(r) == _RELEASE]
    if not rows:
        return base
    if (package.opaque or old_roles.get(158) != '先代' or old_roles.get(159) != '行きずり'
            or new_roles.get(159) != '先代' or new_roles.get(158) != '瑞霊'
            or not reachable(_REG)):
        raise Invalid('alternate-actor-identity')
    resolvers = [r for r in rows if r['kind'] == 'resolver']
    if len(resolvers) != 1 or _pair(resolvers[0], previous, old, package) != 'M_KOJO_K158':
        raise Invalid('alternate-previous-owner')
    reg, = resolvers
    p = previous[reg['old_path'], reg['old_line']]
    registration_bytes(p, read_old(p['path']))
    units = lower(registration_bytes(reg, read_new(reg['path'])))
    if (len(units) != 1 or units[0].source_name != reg['name'] or units[0].header.line != reg['line']
            or not _registered(units[0]) or not _registered(old[_REG][1])):
        raise Invalid('alternate-registration-effect')

    counts = Counter(r['name'].casefold() for r in original)
    names, aliases = base.names.copy(), base.aliases.copy()
    blocked, retained = base.blocked.copy(), base.retained_names.copy()
    sites, edges, events = {}, set(), set()
    for r in rows:
        pos = identity(r)
        source = r['name'].casefold()
        dest = _pair(r, previous, old, package)
        if (not dest or counts[source] != 1 or counts[dest.casefold()] or source in aliases
                or pos in names or pos in blocked or source in blocked):
            blocked.add(pos)
            continue
        key = dest.casefold()
        sites[pos] = r['name']
        names[pos] = dest
        aliases[source] = (r['name'], dest)
        edges.add(source)
        retained[(159, r['author'], r['name'], r['kind'], r['status'])] = key
        if r['kind'] == 'event':
            events.add(key)
    if identity(reg) not in sites:
        raise Invalid('alternate-ambiguous-selector')
    return Alternate(names, base.registrations, base.prefixes, aliases, blocked, retained,
                     sites, frozenset(edges), frozenset(events), (p['path'], p['line']))


def verify(view, files, selected, owners, routed, chains):
    if not isinstance(view, Alternate):
        return
    active = view.events & selected
    if not active:
        return
    path, line = view.selector
    matches = [u for u in files[path] if u.name == _REG]
    if (len(matches) != 1 or matches[0].header.line != line or not _registered(matches[0])
            or _REG in selected or _REG not in routed or active - chains
            or any(owners.get(key) != _REG for key in active)):
        raise Invalid('alternate-unbound-or-replaced-selector')
