"""Bind the pinned kojo TRY sites to an installation, never to a caller's NO.

The linker still evaluates NO:ARG, CFLAG:ARG:998 and RESULTS at run time.
This module only proves which extra bodies an event bundle has to include.
"""
from collections import Counter, defaultdict
import re

from . import kojo_author, kojo_routes, kojo_paint_state
from .batch import _template, _try_steps
from .kojo_calls import _book
from .terms import Invalid


_REG = re.compile(r'm_kojo_k([0-9]+)(?:_([0-9]+))?')
_PAINT = re.compile(r'm_kojo.*_color_k([0-9]+)')


def _targets(build):
    # Same precedence as batch._bind: engine enumeration, source line, unit
    # ordinal. A legacy duplicate is NOT evidence for replacing either copy.
    result, counts = {}, Counter()
    for path in build.engine_order:
        relevant = [u for u in build.files[path] if _REG.fullmatch(u.name) or _PAINT.fullmatch(u.name)]
        for unit in sorted(relevant, key=lambda u: u.header.line):
            key = unit.name
            if (unit.issues or not unit.ops or unit.ops[0].kind == 'placeholder'
                    or unit.method or unit.source_name.casefold() != key
                    or unit.source_name.upper() != key.upper() or _try_steps((), unit.params) is None):
                raise Invalid('palette-unbound:' + key)
            counts[key] += 1
            result.setdefault(key, (path, unit))
    return result, counts


def _empty(unit):
    return (not unit.issues and not unit.params and not unit.private and not unit.method
            and len(unit.ops) == 1 and unit.ops[0].kind == 'fallthrough')


class Palette:
    """Created after ordinary author, ABI, ownership and dependency filtering."""

    def __init__(self, build, package, rows, previous, resolver, incoming, edges, frozen, prefix):
        self.base, self.counts = _targets(build)
        if self.counts != Counter({k: v for k, v in package.labels.items()
                                   if _REG.fullmatch(k) or _PAINT.fullmatch(k)}):
            raise Invalid('palette-incomplete-base')
        self.rows = defaultdict(list)
        for r in rows:
            key = r['name'].casefold()
            if _REG.fullmatch(key) or _PAINT.fullmatch(key):
                self.rows[key].append(r)
        self.previous = previous
        self.resolver = resolver
        self.prefix = prefix
        self.incoming = {k: u for k, u in incoming.items() if _REG.fullmatch(k) or _PAINT.fullmatch(k)}
        self.registrations = {k for k in self.base.keys() | self.incoming.keys() if _REG.fullmatch(k)}
        self.available = self.incoming.keys() & edges.keys()
        # Signature-only LOCAL size changes on a genuine empty/empty pair do
        # not authorize installation. They can prove the legacy no-op exact.
        self.same_empty = set()
        for key, (_, old) in self.base.items():
            if _PAINT.fullmatch(key) and _empty(old) and len(self.rows[key]) == 1:
                row, = self.rows[key]
                group = frozen.get(row['path'], (None, ()))[1]
                if any(u.name == key and u.header.line == row['line'] and _empty(u) for u in group):
                    self.same_empty.add(key)

    def _paired(self, key, row):
        """Return the matched legacy book, or the new book for an addition."""
        if key not in self.base:
            return _book(row) if row['status'] == 'added' and not row['old_path'] else None
        path, unit = self.base[key]
        at = path, unit.header.line
        before = self.previous.get(at)
        if (self.counts[key] == 1 and row['status'] in ('same', 'changed')
                and (row['old_path'], row['old_line']) == at and before and not before['conflict']
                and before['name'].casefold() == key and before['kind'] == row['kind']
                and before['actor'] == row['actor']):
            return _book(before)

    def _owner(self, key):
        if len(self.rows[key]) != 1:
            return None
        row, = self.rows[key]
        if (row['kind'] == 'resolver' and row['book_type'] == '实装候选' and not row['conflict']
                and str(row['actor']) == _REG.fullmatch(key)[1] and _book(row)
                and self.resolver.get((row['actor'], row['author'])) == key and self._paired(key, row)):
            return row

    def _candidate(self, selector, owner, handler, revised):
        # Absence from both tables is a real miss (e.g. an alternate mode).
        # A present but rejected body is not a miss. Never select an author
        # just because a handler for it occurs in the release directory.
        rows = self.rows[handler]
        if not rows and handler not in self.base:
            return False
        if not rows:
            # The release removed some labels which are truly empty on the
            # old side. Keep these existing records, never create a filler.
            # SET_KOJO_COLOR's last TRY has no result consumer. A retained
            # empty leaf cannot change any color, string or RESULT:1.
            path, unit = self.base[handler]
            prior = self.previous.get((path, unit.header.line))
            if (prior and prior['status'] == 'removed' and not prior['conflict']
                    and prior['kind'] == 'auxiliary' and prior['name'].casefold() == handler
                    and self.counts[handler] == 1 and _empty(unit) and selector in self.base
                    and _book(prior) == self._paired(selector, owner)):
                return False
            raise Invalid('palette-removed-handler:' + handler)
        if len(rows) != 1 or rows[0]['conflict'] or rows[0]['status'] == 'ambiguous':
            if revised:
                raise Invalid('palette-ambiguous:' + handler)
            return False
        row, = rows
        if (row['kind'] != 'auxiliary' or _book(row) != _book(owner) or not self._paired(handler, row)):
            raise Invalid('palette-foreign:' + handler)
        if handler in self.base:
            if selector not in self.base or self._paired(handler, row) != self._paired(selector, owner):
                raise Invalid('palette-old-owner:' + handler)
            if row['status'] == 'same' or handler in self.same_empty:
                return False
        if handler not in self.available:
            raise Invalid('palette-missing:' + handler)
        unit = self.incoming[handler]
        if (unit.method or unit.issues or not unit.ops or _try_steps((), unit.params) is None
                or not kojo_paint_state.closed(row, unit)):
            raise Invalid('palette-open:' + handler)
        return True

    def required(self, active):
        """active = approved + proposed labels. Return mandatory color dependencies."""
        required, preserve = set(), set()
        for key in sorted(self.registrations):
            if key not in active and key not in self.base:
                continue
            owner = self._owner(key)
            if key in active:
                if not owner or key not in self.available:
                    raise Invalid('palette-no-owner:' + key)
                unit = self.incoming[key]
            else:
                unit = self.base[key][1]
            # The certified fixed CSTR:142:3 store does not assign RESULTS.
            # Check the real installed unit and retain the store in full.
            if key == kojo_author.WORK and owner and kojo_author.work(owner, unit):
                prefix = ''
            else:
                prefix = self.prefix(unit)
            # Include RETURN 0: SET_KOJO_COLOR tries the computed color even
            # when registration declines. Missing nonzero slots leave RESULTS
            # empty and hit the ordinary default label, never a second resolver.
            exits = kojo_routes.selector_routes(unit) if prefix is None else {(1, prefix)}
            if not exits:
                raise Invalid('palette-unknown-exits:' + key)
            for _, suffix in exits:
                handler = f'm_kojo{suffix}_color_k{_REG.fullmatch(key)[1]}'
                if owner and self._candidate(key, owner, handler, key in active):
                    required.add(handler)
                else:
                    preserve.add(handler)
        # A missing numbered slot (also a missing default registration) leaves
        # RESULTS empty. A selector need never explicitly return '' for this
        # edge to exist. Walk all installed identities AND orphan default colors.
        installed = self.base.keys() | active
        actors = {m[1] for key in installed if (m := _REG.fullmatch(key) or _PAINT.fullmatch(key))}
        for actor in sorted(actors):
            key, handler = 'm_kojo_k' + actor, 'm_kojo_color_k' + actor
            if handler in required or handler in preserve and handler in self.base:
                continue
            owner = self._owner(key) if key in installed else None
            if owner and self._candidate(key, owner, handler, key in active):
                required.add(handler)
            elif handler not in self.base and self.rows.get(handler):
                raise Invalid('palette-missing-default:' + handler)
            else:
                preserve.add(handler)
        if preserve & required or any(_PAINT.fullmatch(k) and k not in required for k in active):
            raise Invalid('palette-unowned-replacement')
        return required

    def expected(self, selected):
        active = selected & self.incoming.keys()
        if not self.required(active) <= active:
            raise Invalid('palette-incomplete')
        result = self.base.copy()
        for key in active:
            row, = self.rows[key]
            result[key] = row['path'], self.incoming[key]
        return result, self.counts + Counter(active - self.base.keys())


def verify(build, session, routed):
    """Check bound labels, positional actions, winning source and executable IR."""
    if 'kojo_active_info' not in session.selected:
        return
    expected, counts = session.palette.expected(session.selected)
    actual, loaded = _targets(build)
    if loaded != counts:
        raise Invalid('palette-domain-changed')
    for key, (path, unit) in actual.items():
        origin, planned = expected[key]
        if (session.provenance.get(path, path) != origin or unit.header.line != planned.header.line
                or not kojo_paint_state.same_winner(unit, planned)):
            raise Invalid('palette-wrong-winner:' + key)
    selectors = {k for k in actual if _REG.fullmatch(k)}
    if not selectors.intersection(session.selected) <= routed:
        raise Invalid('palette-inactive-selector')
    sites = {('M_KOJO_K', '#'): {k for k in selectors if _REG.fullmatch(k)[2] is None},
             ('M_KOJO_K', '#', '_', '#'): {k for k in selectors if _REG.fullmatch(k)[2] is not None}}
    if 'set_kojo_color' in session.selected:
        sites['M_KOJO', '*', '_COLOR_K', '#'] = actual.keys() - selectors
    for path in session.provenance:
        for unit in build.files[path]:
            if unit.name not in ('kojo_active_info', 'set_kojo_color'):
                continue
            for op in unit.ops:
                if op.kind != 'try-form':
                    continue
                keys = sites.pop(_template(op.value), None)
                routes = op.routes or ()
                if (keys is None or {k for k, _ in routes} != keys or len(routes) != len(keys)
                        or any(action is None or action != _try_steps((), actual[k][1].params)
                               for k, action in routes)):
                    raise Invalid('palette-route:' + unit.name)
    if sites:
        raise Invalid('palette-missing-site')
