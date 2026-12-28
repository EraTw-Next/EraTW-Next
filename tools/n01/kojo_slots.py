"""4.981 -> v17 author-slot projection. No source or inventory edits.

Build once from the original inventory and the verified v17 label envelope.
Keep source identities for coverage. Use projected rows AND units in the linker.
"""
from __future__ import annotations

from collections import Counter
from dataclasses import dataclass, replace
import re

from .compiler import BitWrite, Issue, Op
from .kojo_calls import _book
from .kojo_delta import HEAD, QUALIFIED, digest
from .kojo_routes import selector_routes, selector_symbols
from .terms import Call, Invalid, Literal, Parameter, Slot, TextStore, calls


# Reviewed identity envelope, not an event table. (release slot, release
# prefix, previous slot or None, previous prefix). No inference by position.
BOOKS = {
    (1, '霊夢無個性版【別人修正】'): (1, '_無个性', 1, '_無個性'),
    (98, '依姬 自制'): (0, '_STELLARIS', 0, ''),
    (98, '依姫'): (1, '', None, None),
    (140, '龍'): (1, '_POWERED_BY_DARKMAN', 0, ''),
    (140, '夜空的碎片龙'): (0, '', None, None),
}


def identity(row):
    return row['path'], row['line']


AUNN_BOOK = 'ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/'
AUNN_COM = AUNN_BOOK + 'M_KOJO_K120_日常系コマンド.ERB'
AUNN_MENU = AUNN_BOOK + 'M_KOJO_K120_イベント.ERB'
AUNN_PARENT = 'm_kojo_egg_message_com_k120_300'


def aunn_com300_sources(files, digests, symbols):
    """D6 source admissions, not a bypass of package linking or dependency checks.

    Both original intervals travel together. Keep original source ranges; only
    these two exact D6 exclusions can be discharged, never a coincident W1 veto.
    """
    # EDGE_VERIFY: Once full_inventory consumes this pair, require both linked pages in the real package.
    from .kojo_finish_b import pregnancy_reads
    from .terms import Call
    if (digests.get(AUNN_COM) != '095b051bcaad26fc70e926fc1e89566f8a7c361f225f3d0696349caca5408f1b'
            or not symbols or not symbols.game or symbols.system_no_target is not False or not pregnancy_reads(symbols)):
        return {}
    selector = [u for u in files.get(AUNN_MENU, ()) if u.name == 'm_kojo_k120_1']
    if len(selector) != 1 or selector_routes(selector[0]) != {(1, '_egg')}:
        return {}
    pair = [u for u in files.get(AUNN_COM, ()) if u.name in (AUNN_PARENT, AUNN_PARENT + '_1')]
    if ([(u.name, u.header.line) for u in pair] != [(AUNN_PARENT, 17), (AUNN_PARENT + '_1', 24)]
            or any(u.issues or not u.ops or u.params or u.method for u in pair)
            or not any(o.at.line == 21 and o.kind == 'call' and o.value == Call(pair[1].name, ())
                       for o in pair[0].ops)
            or not any(o.at.line == 7791 and o.kind == 'return' and o.value == 1 for o in pair[1].ops)):
        return {}
    return {(AUNN_COM, u.header.line, end, fid):
            ('kojo', 120, '阿吽海外版', 'event', u.source_name, '')
            for u, end, fid in zip(pair, (23, 7795), ('D6:120', 'D6:121'))}


def _owner(row):
    return row['actor'], row['author']


def _selector(actor, slot):
    return f'M_KOJO_K{actor}' + (f'_{slot}' if slot else '')


def _check_row(r, u):
    if (not u or u.issues or not u.ops or u.header.line != r['line']
            or u.source_name != r['name'] or u.name != r['name'].casefold()):
        raise Invalid('slot-source-mismatch')


def _registration(r, u, prefix, *, previous=False):
    """Only the observed straight-line registration language. No lost guards."""
    _check_row(r, u)
    if (r['kind'] != 'resolver' or u.method or u.private or u.returns
            or u.params != (Parameter(Slot('ARG', (0,)), 0),)
            or u.ops[-1].kind != 'return' or u.ops[-1].value != 1):
        raise Invalid('slot-registration')
    fields = {}
    for op in u.ops[:-1]:
        if (not previous and op.kind == 'setbit' and isinstance(op.value, BitWrite)
                and op.value.dest == Slot('RESULT', (1,)) and op.value.bits == (0,)):
            continue
        if not isinstance(op.value, TextStore) or op.value.dest.bank != 'RESULTS':
            raise Invalid('slot-effect')
        cell = op.value.dest.indices
        if cell not in ((0,), (1,), (2,)) or cell in fields:
            raise Invalid('slot-field')
        if op.kind == 'text-store' and type(op.value.value) is str:
            fields[cell] = op.value.value
        elif op.kind == 'string-store' and isinstance(op.value.value, Literal):
            fields[cell] = op.value.value.text
        else:
            raise Invalid('slot-nonliteral')
    if fields.get((0,), '') != prefix or (not previous and not {(1,), (2,)} <= fields.keys()):
        raise Invalid('slot-prefix')


def _route_unit(u, label, prefix):
    # Preserve the old public selection identity and routing, but import the
    # release's author/description and live bit writes, including their order.
    ops = list(u.ops)
    for i, op in enumerate(ops):
        if isinstance(op.value, TextStore) and op.value.dest == Slot('RESULTS', (0,)):
            value = Literal(prefix) if op.kind == 'string-store' else prefix
            ops[i] = op._replace(value=op.value._replace(value=value))
            break
    else:
        if prefix:
            # A new default never wrote a prefix. Its private slot must now do
            # so at the success exit. Attribute both ops to that original span.
            ops.insert(-1, Op('text-store', TextStore(Slot('RESULTS', (0,)), prefix), ops[-1].at))
    return replace(u, source_name=label, name=label.casefold(), ops=tuple(ops))


def _qualified(r, source, target):
    key = r['key']
    match = QUALIFIED.match(key)
    if not match or int(match[3]) != r['actor']:
        return None
    head = match[1]
    suffix = key[len(head):]
    if (head + source + suffix).casefold() != r['name'].casefold():
        return None
    return head + target + suffix


@dataclass(frozen=True)
class Projection:
    # Only affected source coordinates occur in names. A blocked row must not
    # fall back to its release spelling: that may be a different v17 author.
    names: dict
    registrations: dict
    prefixes: dict
    aliases: dict
    blocked: set
    retained_names: dict

    def row(self, r):
        pos = identity(r)
        if pos in self.blocked:
            return dict(r, conflict=True)
        return dict(r, name=self.names[pos]) if pos in self.names else r

    def key(self, r):
        if identity(r) in self.blocked:
            return None
        return self.names.get(identity(r), r['name']).casefold()

    def retained_key(self, receipt):
        """Use only for previous coverage rows with chain=True (CSV actor is text)."""
        owner = (int(receipt['actor']) if receipt['actor'] else None, receipt['author'])
        if owner not in BOOKS:
            return receipt['name'].casefold()
        key = self.retained_names.get((*owner, receipt['name'], receipt['kind'], receipt['status']))
        if not key:
            raise Invalid('slot-retained-identity')
        return key

    def retention(self, receipts, edges):
        """Read old edges in the *receipt's* namespace, then move both endpoints once."""
        moved = {}
        for r in receipts:
            prior = r.get('runtime', r['name']).casefold()
            current = self.retained_key(r)
            if not prior or prior in moved or prior not in (r['name'].casefold(), current):
                raise Invalid('slot-prior-key')
            moved[prior] = current
        retained = set(moved.values())
        if len(moved) != len(retained):
            raise Invalid('slot-retained-collision')
        # A reference to a base-only label is NOT evidence for an incoming
        # edge to a new author with the same source spelling (notably #98).
        mapped = {(moved[src], at, kind, moved.get(dst, dst)) for src, at, kind, dst in edges
                  if src in moved and (dst in moved or dst not in retained and dst not in self.aliases)}
        return retained, mapped

    def group(self, path, units):
        """Do not drop a header: _view masks [header, next header), even on rejection."""
        result = []
        for u in units:
            pos = path, u.header.line
            try:
                v = self.unit(path, u)
            except Invalid as exc:
                if pos in self.registrations:
                    raise
                v = replace(u, issues=u.issues + (Issue(str(exc), u.header),))
            # Keep failed units discoverable by the projected lookup so that
            # they carry their own error rather than someone else's raw name.
            if v.issues and pos in self.names:
                label = self.names[pos]
                v = replace(v, name=label.casefold(), source_name=label)
            result.append(v)
        return tuple(result)

    def unit(self, path, u):
        """Call before linking, on incoming units only, including their callers."""
        pos = path, u.header.line
        if pos in self.blocked:
            raise Invalid('slot-blocked')
        if pos in self.registrations:
            source, projected = self.registrations[pos]
            if u != source:
                raise Invalid('slot-registration-changed')
            return projected
        if u.issues:
            return u
        label = self.names.get(pos, u.source_name)
        if pos in self.names and self.aliases.get(u.name) != (u.source_name, label):
            raise Invalid('slot-unit-mismatch')
        if u.method and label != u.source_name:
            raise Invalid('slot-method')

        def rewrite(op):
            for c in calls(op.value):
                if c.name in self.blocked:
                    raise Invalid('slot-blocked-call')
                if c.name in self.aliases:
                    original, dest = self.aliases[c.name]
                    if original == dest:
                        continue
                    if (c is not op.value or not isinstance(c, Call) or op.routes is not None
                            or op.exact_target and op.exact_target != original):
                        raise Invalid('slot-indirect-call')
                    op = op._replace(value=c._replace(name=dest.casefold()),
                                     exact_target=dest if op.exact_target else None)
            return op

        return replace(u, source_name=label, name=label.casefold(), ops=tuple(map(rewrite, u.ops)),
                       prefix_calls=tuple(map(rewrite, u.prefix_calls)))

    def require_bound(self, selected, chains, owners, conditional=()):
        """Mandatory after _bound_chains on the actual linked build."""
        selectors = {u.name for _, u in self.registrations.values()} | set(conditional)
        for key in selected:
            owner = owners.get(key)
            if key in selectors and (owner != key or key not in chains):
                raise Invalid('slot-unbound-registration')
            if owner in selectors and (owner not in selected or key not in chains):
                raise Invalid('slot-unbound-chain')


def prepare(rows, previous, old, registrations, labels, verified_actors, reachable):
    """Return one simultaneous projection. Never reapply aliases sequentially.

    rows: original new records; previous: original old (path,line) -> record;
    old: unique v17 key -> (path, Unit); registrations: (path,line) -> original
    hash-checked incoming resolver Unit. labels includes rejected v17 definitions.
    verified_actors and reachable come from the base identity and dispatch gates.
    """
    unique = Counter(r['name'].casefold() for r in rows)
    owners = {}
    for r in rows:
        who = _owner(r)
        if who not in BOOKS or r['kind'] != 'resolver':
            continue
        if (who in owners or who[0] not in verified_actors or not _book(r) or r['conflict']
                or r['book_type'] != '实装候选' or unique[r['name'].casefold()] != 1):
            raise Invalid('slot-owner')
        owners[who] = r
    if owners.keys() != BOOKS.keys():
        raise Invalid('slot-missing-owner')

    names, projected, prefixes, old_books = {}, {}, {}, {}
    for who, r in owners.items():
        actor = who[0]
        release, source, prior, target = BOOKS[who]
        pos = identity(r)
        u = registrations.get(pos)
        _registration(r, u, source)
        if r['name'].casefold() != _selector(actor, release).casefold():
            raise Invalid('slot-release-id')
        if prior is not None:
            p = previous.get((r['old_path'], r['old_line']))
            label = _selector(actor, prior)
            key = label.casefold()
            if (not p or _owner(p) != who or not _book(p) or p['conflict'] or p['name'].casefold() != key
                    or r['status'] != 'changed' or r['match'] != '同目录名' or labels[key] != 1
                    or key not in old or old[key][0] != p['path']):
                raise Invalid('slot-previous-owner')
            _registration(p, old[key][1], target, previous=True)
            label = old[key][1].source_name
            old_books[who] = _book(p)
        else:
            # Both reviewed new authors use the first non-default v17 slot.
            # Never search for another number on collision.
            label = _selector(actor, 1)
            target = f'_F{actor}S1'
            roots = tuple((head + target + '_').casefold() for head in ('M_KOJO', 'KOJO'))
            if (r['status'] != 'added' or r['match'] != '单侧' or r['old_path'] or labels[label.casefold()]
                    or any(n.startswith(roots) for n in labels) or any(n.startswith(roots) for n in unique)):
                raise Invalid('slot-occupied')
        if not reachable(label.casefold()):
            raise Invalid('slot-no-dispatch')
        names[pos] = label
        projected[pos] = (u, _route_unit(u, label, target))
        prefixes[who] = target

    blocked = set()
    for r in rows:
        who = _owner(r)
        if who not in owners or r['kind'] == 'resolver':
            continue
        pos = identity(r)
        source = r['name'].casefold()
        dest = _qualified(r, BOOKS[who][1], prefixes[who])
        if dest is None and r['kind'] == 'auxiliary' and not QUALIFIED.match(r['name']):
            continue  # non-namespace helpers remain subject to normal book gates
        if (not dest or not re.fullmatch(r'\w+', dest) or r['conflict']
                or r['status'] not in ('same', 'changed', 'added')
                or unique[source] != 1 or _book(r) != _book(owners[who])):
            blocked.update((pos, source))
            continue
        key = dest.casefold()
        if r['status'] == 'added':
            if labels[key] or r['old_path']:
                blocked.update((pos, source))
                continue
        else:
            p = previous.get((r['old_path'], r['old_line']))
            if (not p or p['conflict'] or p['key'] != r['key'] or p['kind'] != r['kind']
                    or _book(p) != old_books.get(who) or who not in old_books
                    or p['name'].casefold() != key or labels[key] != 1 or key not in old
                    or (old[key][0], old[key][1].header.line) != identity(p)):
                blocked.update((pos, source))
                continue
            dest = old[key][1].source_name
        names[pos] = dest

    counts = Counter(names.get(identity(r), r['name']).casefold() for r in rows if identity(r) not in blocked)
    aliases, retained = {}, {}
    for r in rows:
        pos = identity(r)
        if _owner(r) not in owners or pos in blocked:
            continue
        dest = names.get(pos, r['name'])
        if pos in names:
            if counts[dest.casefold()] != 1 or not re.fullmatch(r'\w+', dest):
                raise Invalid('slot-projection-collision')
            aliases[r['name'].casefold()] = (r['name'], dest)
        if unique[r['name'].casefold()] == 1:
            retained[(*_owner(r), r['name'], r['kind'], r['status'])] = dest.casefold()
    # A missing release callee must not start resolving merely because some
    # other declaration acquired its spelling. Only transform incoming edges.
    blocked.update(dest.casefold() for dest in names.values() if dest.casefold() not in aliases)
    return Projection(names, projected, prefixes, aliases, blocked, retained)


def registration_bytes(r, raw):
    """One complete, digest-bound declaration. Keep byte AND line offsets."""
    lines = raw.splitlines(keepends=True)
    start, stop = r['line'] - 1, r['end']
    if not 0 <= start < stop <= len(lines):
        raise Invalid('slot-source-bounds')
    block = b''.join(lines[start:stop])
    text = block.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').removesuffix('\n')
    head = HEAD.match(text)
    if not head or head[1] != r['name'] or digest(text.split('\n')) != r['raw_hash']:
        raise Invalid('slot-source-digest')
    return re.sub(rb'[^\r\n]', b' ', b''.join(lines[:start])) + block


def build_projection(rows, previous, old, package, old_roles, new_roles, reachable, *, read_new, read_old, lower):
    """Called before indexing incoming labels. Callbacks return bytes (path)
    and unlinked units (bytes); the old side uses the actual build snapshot.
    """
    verified = {n for n, name in old_roles.items() if name and name == new_roles.get(n)}
    regs = {}
    for r in rows:
        who = _owner(r)
        if who not in BOOKS or r['kind'] != 'resolver':
            continue
        actor = who[0]
        folder = _book(r)
        if (actor not in verified or not folder or len(folder[2]) != 2 or folder[2][1] != who[1]
                or not re.match(rf'^0*{actor}\s', folder[2][0])):
            raise Invalid('slot-actor-identity')
        raw = registration_bytes(r, read_new(r['path']))
        units = lower(raw)
        if len(units) != 1:
            raise Invalid('slot-registration-boundary')
        regs[identity(r)] = units[0]
        prior = BOOKS[who][2]
        if prior is None:
            if package.declarations[_selector(actor, 1)]:
                raise Invalid('slot-declared')
            continue
        p = previous.get((r['old_path'], r['old_line']))
        if not p or not _book(p) or _book(p)[2] != (f'【{actor}】{who[1]}',):
            raise Invalid('slot-old-identity')
        registration_bytes(p, read_old(p['path']))
    if not regs and not any(_owner(r) in BOOKS for r in rows):
        return Projection({}, {}, {}, {}, set(), {})
    return prepare(rows, previous, old, regs, package.labels, verified, reachable)


# Reviewed live guards only. The second prefix in each pair names a real
# alternate mode. Never substitute the default when that TRY target is absent.
_CONDITIONAL = {
    (59, '魅影之花'): ('M_KOJO_K59_2', '_魅影之花', '_be'),
    (77, '你好秋姑娘'): ('M_KOJO_K77', '', '_'),
}


def local_symbols(root, selector, symbols, package):
    """The two witnessed #77 CFLAG columns, scoped to this one author."""
    if (not selector or _owner(selector) != (77, '你好秋姑娘') or selector['name'] != 'M_KOJO_K77'
            or selector['status'] != 'added' or selector['conflict'] or not _book(selector)):
        return symbols
    header = (root / selector['path']).with_name('M_KOJO_K77_CUSTOMVARS.ERH')
    if header.resolve() != header or not header.is_file():
        return symbols
    code = [s.partition(';')[0].strip() for s in header.read_text('utf-8-sig').splitlines()]
    if any(s.startswith('[') for s in code):
        return symbols
    for name, column in [('RELATIONBROKEN_PERMANENT', 1006), ('AA_IMAGE_OPEN', 1007)]:
        sites = [i for i, line in enumerate(code) if name in line.upper()]
        if (len(sites) != 1 or code[sites[0]] != f'#DIM CONST {name} = {column}'
                or symbols.sum_sizes.get('CFLAG', 0) <= column or name.casefold() in symbols.methods):
            continue
        declaration = ('\n' * sites[0] + code[sites[0]] + '\n').encode()
        try:
            symbols = selector_symbols(symbols, package, header.relative_to(root).as_posix(), declaration)
        except ValueError:
            continue  # no grant on a conflicting or opaque header
    return symbols


def conditional_prefixes(r, u):
    rule = _CONDITIONAL.get(_owner(r))
    if (not rule or r['kind'] != 'resolver' or r['status'] != 'added' or r['old_path'] or r['conflict']
            or r['name'] != rule[0] or not u or u.source_name != rule[0] or u.header.line != r['line']):
        return None
    if selector_routes(u) == {(1, p) for p in rule[1:]}:
        return rule[1:]
    return None


def event_route(r, selector, prefix, labels, declared):
    """Scalar rules are unchanged. In a two-exit book require the other
    spelling to be absent on both sides; a foreign or rejected label counts.
    """
    key = r['name'].casefold()
    suffix = r['key'].casefold()[len('m_kojo'):]
    if isinstance(prefix, str):
        return key == 'm_kojo' + prefix + suffix
    if _book(r) != _book(selector) or not _book(r) or not r['key'].upper().startswith('M_KOJO_'):
        return False
    actual, alternate = ('m_kojo' + p + suffix for p in prefix)
    return key == actual and not labels[alternate] and not declared[alternate]
