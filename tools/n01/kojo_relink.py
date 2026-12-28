"""W4: admit original intervals, not historical targets. Sender-only edges are not UI roots."""
from __future__ import annotations

from bisect import bisect_right
from collections import Counter, defaultdict
from dataclasses import dataclass, field, replace
from functools import lru_cache
from hashlib import sha256
import re

from .kojo_delta import HEAD, QUALIFIED, SLOT, TEMPLATE
from .terms import Call, FormCall, Slot, calls, is_text, strip_comment

SENDER = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
SENDER_SHA = 'a6c1adb407d491797540f31e75492b0e9ef141d61715c1e6087ffde3a18d59c5'
# Hash of the eight directed, byte-identified W1 caller/target pairs in brief 10,
# not a permission for every pair of books with a shared author.
SHARED_SHA = '0e36c7a80072d9c5c880801130a658b9313491f92f805d9fad87af6cb117b57c'
IRAI = re.compile(r'(m_kojo(?:_.*?)?_irai)(?:_(\d+))?(_k\d+)$', re.I)
DECL = re.compile(r'^\s*@([^\s(,;]+)(?:\s*\(([^)]*)\))?', re.I)
PROC = re.compile(r'^(?:TRYC?)?(?:CALL|JUMP)(?:FORM|F)?\s+([^\s(,;]+)', re.I)
QUOTED = re.compile(r'@?"(?:\\.|[^"\\])*"')
TIER = {'02': 'command', '03': 'parent', '04': 'external', '14': 'custom-scom', '42': 'config'}
INPUTS = {106: (('ARG', 3), ('ARG', 4)), 196: (('ARG', 3), ('ARG', 4)),
          194: (('ARGS', 2), ('ARG', 3), ('ARG', 4)), 498: (),
          786: (('ARGS', 1), ('ARGS', 2), ('ARG', 2))}


def book(path):
    head, sep, tail = path.partition('/個人口上/')
    pieces = tail.split('/')
    if not sep or len(pieces) < 3:
        return None
    actor = re.match(r'^(\d+)\s', pieces[0])
    return (int(actor[1]), pieces[1], tuple(pieces[:2])) if actor else None


class Original:
    def __init__(self, data):
        self.sha = sha256(data).hexdigest()
        self.lines = data.splitlines(keepends=True)
        self.offsets = [0]
        self.heads = {}
        skip = 0
        for n, raw in enumerate(self.lines, 1):
            self.offsets.append(self.offsets[-1] + len(raw))
            s = raw.decode('utf-8-sig').strip()
            if s.startswith('['):
                marker = strip_comment(s).strip().upper()
                skip += (marker == '[SKIPSTART]') - (marker == '[SKIPEND]')
            if not skip and (m := HEAD.match(s)):
                self.heads[n] = m[1].casefold()
        self.starts = sorted(self.heads)

    def line(self, n):
        return self.lines[n-1].decode('utf-8-sig').strip() if 1 <= n <= len(self.lines) else ''

    def owner(self, n):
        i = bisect_right(self.starts, n)
        return self.heads[self.starts[i-1]] if i else None

    def matches(self, row):
        n, end = int(row['first_line']), int(row['last_line'])
        return (self.sha == row['source_sha256'] and self.heads.get(n) == row['entry'].casefold()
                and n <= end <= len(self.lines) and self.owner(end) == self.heads[n]
                and (self.offsets[n-1], self.offsets[end]) ==
                (int(row['source_byte_start']), int(row['source_byte_end'])))


@dataclass
class Relinks:
    rows: dict = field(default_factory=dict)       # original coordinate -> verified W1 row + role
    sites: dict = field(default_factory=dict)      # exact caller path/line/name -> provider coordinate
    senders: dict = field(default_factory=dict)    # six-key -> (sender line, provider coordinate)
    held: Counter = field(default_factory=Counter)
    tier: dict = field(default_factory=dict)
    tier_sources: dict = field(default_factory=dict)

    def bind(self, source, line, key, args, target, unit):
        """Called in the actual sender frame. Never pass args to a standalone zero-arg root."""
        entry = self.senders.get(key)
        if not entry or (source, line) != (SENDER, entry[0]):
            return None
        row, _ = self.rows[entry[1]]
        if ((target.path, unit.header.line) != entry[1] or target.digest != row['source_sha256']
                or unit.source_name.casefold() != row['entry'].casefold() or unit.method):
            return None
        expected = tuple(Slot(bank, (i,)) for bank, i in INPUTS[line])
        if tuple(args) != expected:
            return None
        call = Call(unit.name, tuple(args))
        call.values_for(unit.params)  # Reject incompatible types; an omitted argument uses the callee default.
        return call


def plan(root, rows, events=()):
    from .scan_routes import _W3_PARAMETER_ROOT_IDS
    read = lru_cache(maxsize=8)(lambda p: Original((root / p).read_bytes()))
    out, candidates, foreign = Relinks(), defaultdict(list), []
    labels = {}
    for r in rows:
        k = book(r['source_path']), r['entry'].casefold()
        labels[k] = r if k not in labels else None
    sender_pinned = (root / SENDER).is_file() and read(SENDER).sha == SENDER_SHA
    for r in rows:
        if (r.get('status') != 'MISSING' or not r.get('evidence') or
                any(r.get(k) != 'True' for k in ('source_sha256_verified', 'source_rows_verified'))):
            continue
        param = r['function_id'] in _W3_PARAMETER_ROOT_IDS and r['coverage_kind'] == 'ORIGINAL_AUTHOR'
        if not param and r['coverage_kind'] not in ('NO_BOUND_TARGET', 'CHANGED_BODY'):
            continue
        p, n, name, ev = r['source_path'], int(r['first_line']), r['entry'].casefold(), r['activity_evidence']
        owner, file = book(p), read(p)
        if not owner or owner[:2] != (int(r['actor']), r['author']) or not file.matches(r):
            raise ValueError(f"W4 original identity drift: {r['function_id']}")
        tag = '/'.join(owner[2]).casefold()
        q = QUALIFIED.match(name)
        if q and int(q[3]) != owner[0]:
            out.held['owner'] += 1
            continue
        role, loc = '', (p, n)
        if ev.startswith('coverage.csv:') and not TEMPLATE.search(p) and ev.endswith(';selector:' + tag):
            role = 'selector' if SLOT.fullmatch(name) else 'event'
        elif ev == f'author-entry:{tag}:{name}' and q:
            family = IRAI.fullmatch(name)
            role = ('irai-child' if family[2] else 'irai-root') if family else 'author-hook'
        elif ev.startswith('author-dispatch:') and ev.endswith(f':{tag}:{name}') and sender_pinned:
            site = ev[len('author-dispatch:'):].removesuffix(f':{tag}:{name}')
            if q and site in (f'{SENDER}:485', f'{SENDER}:565', f'{SENDER}:1080'):
                line = int(site.rsplit(':', 1)[1])
                kind = {485:'message_palamcng_messagecheck_f',565:'message_com',1080:'com'}[line]
                if q[2] == kind or q[2].endswith('_'+kind):
                    role = {485:'author-hook',565:'event',1080:'custom-com'}[line]
        elif ev.startswith('call:'):
            cp, ln, chain = ev[5:].rsplit(':', 2)
            ln, names = int(ln), chain.split('->')
            if not cp.startswith('ERB/口上・メッセージ関連/個人口上/') or not book(cp) or '..' in cp.split('/'):
                out.held['caller'] += 1
                continue
            caller = read(cp)
            stmt = strip_comment(caller.line(ln)).strip().casefold()
            if names[-1] != name or caller.owner(ln) != names[0]:
                out.held['caller'] += 1
                continue
            direct = PROC.match(stmt)
            method_site = (not direct and not stmt.startswith(('print', 'data', 'html_print', ';'))
                           and ('=' in stmt or re.match(r'^(?:if|elseif|sif|returnf?|while|selectcase)\s', stmt)))
            if len(names) == 3 and direct and direct[1] == names[1] and book(cp) == owner:
                # Only the empty infix arm is described by this W1 witness. Keep the original
                # selector, other suffixes and missing-target CATCH; never replace the call.
                mid = labels.get((owner, names[1]))
                literals = re.match(r'[^()]+\(\s*"([\w.]+)"\s*,\s*"([\w.]*)"', stmt)
                if (mid and literals and ''.join(literals.groups()) == name
                        and read(mid['source_path']).matches(mid)
                        and mid['source_sha256'] == 'f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a'):
                    role = 'forwarded'
            elif len(names) == 2 and (direct and direct[1] == name or method_site and
                    re.search(r'(?<![\w.])'+re.escape(name)+r'\s*\(', QUOTED.sub('', stmt))):
                role = 'file-helper' if p == cp else 'book-helper'
                if book(cp) != owner:
                    if not direct or book(cp)[1] != owner[1]:
                        out.held['foreign'] += 1
                        continue
                    foreign.append(('|'.join((ev, p, str(n), file.sha, caller.sha)), (cp, ln, name), loc, r))
                    continue
                out.sites[cp, ln, name] = loc
        elif ev.startswith('D6:'):
            out.held['D6'] += 1
            continue
        if not role:
            out.held['witness'] += 1
            continue
        if role == 'irai-child' and not labels.get((owner, family[1] + family[3])):
            out.held['irai-parent'] += 1
            continue
        out.rows[loc] = r, role
        if param or role == 'irai-root':
            if not sender_pinned or not q or not (m := DECL.match(file.line(n))):
                continue
            args = tuple(part.strip().upper() for part in (m[2] or '').split(',') if part.strip())
            tail = name[q.end(2):].upper()
            family = q[2].upper().split('_')
            if role == 'irai-root' and args == ('ROLE', 'SCENE', 'IRAI_ID'):
                ln, event = 786, 'IRAI'
            elif family[-1] == 'SPEVENT' and args == ('ARG', 'ARG:1'):
                ln, event = 106, 'SPEVENT'
            elif family[-1] == 'EVENT' and args in (('ARG', 'ARG:1'), ('ARGS','ARG','ARG:1')):
                ln, event = (194 if args[0] == 'ARGS' else 196), 'EVENT'
            elif family[-3:] == ['MESSAGE','PALAMCNG','F'] and args == ('ARG',):
                ln, event = 498, 'MESSAGE_PALAMCNG_F'
            else:
                continue
            key = ('kojo', owner[0], owner[1], 'event' if param else 'irai', 'M_KOJO_'+event+tail, '')
            candidates[key].append((ln, loc))
    if foreign:
        evidence = '\n'.join(sorted(x[0] for x in foreign))
        if sha256(evidence.encode()).hexdigest() == SHARED_SHA:
            for _, site, loc, r in foreign:
                out.sites[site] = loc
                out.rows[loc] = r, 'shared-helper'
        else:
            out.held['foreign'] += len(foreign)
    out.senders = {k: v[0] for k, v in candidates.items() if len(v) == 1}
    tier_pins = []
    for e in events:
        group = str(e['共因组']).zfill(2)
        if group in TIER and e['分层'] == 'Tier 1':
            p, n, name = e['路径相对4.981'], int(e['首行']), e['入口'].casefold()
            f, domain = read(p), book(p)
            if (not domain or domain[:2] != (int(e['角色']), e['作者']) or f.heads.get(n) != name
                    or f.owner(int(e['末行'])) != name):
                continue
            related = []
            if group == '02':
                train = (root / 'CSV/TRAIN.CSV').read_text(encoding='utf-8-sig').splitlines()
                cmd = name.rsplit('_', 2)[-2]
                related = [('CSV/TRAIN.CSV', i, 'disabled' if line.lstrip().startswith(';') else 'enabled')
                           for i, line in enumerate(train, 1) if re.match(r'^\s*;?\s*'+re.escape(cmd)+r'\s*,', line)]
            elif group in ('03', '14'):
                parent = name.rsplit('_', 1)[0]
                for begin, decl in f.heads.items():
                    if decl == parent:
                        end = next((ln for ln in f.starts if ln > begin), len(f.lines)+1)
                        for ln in range(begin+1, end):
                            op = PROC.match(strip_comment(f.line(ln)).strip())
                            if op:
                                related.append((p, ln, op[1].casefold()))
            elif group == '42':
                related = [(p, ln, op[1].casefold()) for ln in range(n+1, int(e['末行'])+1)
                           if (op := PROC.match(strip_comment(f.line(ln)).strip()))]
            else:  # An interior jump in the same event is not an external sender.
                related = [(cp, ln, target) for (cp, ln, target), _ in out.sites.items()
                           if target == name and book(cp) != domain]
            out.tier[p, n] = (TIER[group], tuple(related))
            out.tier_sources[p,n] = f.sha
            tier_pins.append('|'.join((e['跳过CSV行'], p, str(n), e['末行'], f.sha)))
    if sha256('\n'.join(sorted(tier_pins)).encode()).hexdigest() != '7faeaf5c34b59128616e0951afd1ad3594d96c230cfe77c8262ad63acd0dd10b':
        out.tier_sources.clear()  # unchanged 4.981 cohort only; otherwise retain D6 exclusions
    return out

def install(inventory, links):
    """Extend source ownership, never license a failed body or grant a new wire opcode."""
    inventory.w4_links = links
    targets, positions, requests = {}, {}, defaultdict(list)
    names = Counter(u.name for _, u, _ in inventory.units)
    for i, (src, u, cause) in enumerate(inventory.units):
        loc = src.path, u.header.line
        if '_irai_' in u.name:
            requests[book(src.path)].append(u)
        if loc in links.tier_sources:
            if src.digest != links.tier_sources[loc]:
                raise ValueError(f'W4 Tier 1 source changed: {loc}')
            # Keep original branches, alternate targets, RESULT and version writes. A private
            # page may be CALLED normally but is never made an independent public event.
            if links.tier[loc][0] != 'config':
                inventory.events.pop(loc, None)
        if loc in links.rows:
            row, role = links.rows[loc]
            if (src.digest != row['source_sha256'] or u.name != row['entry'].casefold()
                    or inventory.owners.get(loc) != (int(row['actor']), row['author'])):
                raise ValueError('W4 inventory identity drift: ' + row['function_id'])
            targets[loc] = (src, u, cause)
            positions[loc] = i
            inventory.source_ranges[loc] = (int(row['last_line']), int(row['source_byte_start']),
                                            int(row['source_byte_end']))
            if role != 'event':
                inventory.events.pop(loc, None)  # private helper/condition/IRAI branch, never a public root
    prior = {r['function_id'] for r in inventory.original_intervals}
    inventory.original_intervals += tuple(r for r, _ in links.rows.values() if r['function_id'] not in prior)
    # Tier 1's sender/guard is a separate acceptance obligation from a compiled body.
    # No substitute entry for an inactive command, unselected child, internal-only call,
    # ordinary-vs-custom SCOM, or config reload. D6 runtime evidence remains pending.
    inventory.w4_pending_tier = links.tier.copy()

    by_site = defaultdict(list)
    for key, (ln, loc) in links.senders.items():
        if loc in targets and (inventory.events.get(loc) == key or key[3] == 'irai'):
            by_site[ln].append((key, loc))

    allowed = defaultdict(dict)
    public = ('public', 0xffffffff)
    for (path, line, name), loc in links.sites.items():
        if book(path) != book(loc[0]):
            allowed[book(path), name][(path, line)] = loc
    for ln, entries in by_site.items():
        for _, loc in entries:
            u = targets[loc][1]
            if names[u.name] == 1:
                allowed[public, u.name][SENDER, ln] = loc
    selected_scopes = {scope for scope, _ in allowed}
    introduced = defaultdict(set)
    qualified = {}  # hot linker hook: exact source site + selected spelling, never a global name alias
    for i, (src, u, cause) in enumerate(inventory.units):
        changed = {}
        scope = (inventory.scopes or {}).get((src.path, u.header.line))
        if scope not in selected_scopes and src.path != SENDER:
            continue
        for j, op in enumerate(u.ops):
            for name in ({c.name.casefold() for c in calls(op.value)}
                         | {name.casefold() for name, _ in op.routes or ()}):
                if (scope, name) in allowed:
                    introduced[scope, name].add((src.path, op.at.line))
            if (src.path != SENDER or src.digest != SENDER_SHA or cause or op.at.line not in by_site
                    or op.kind not in ('try-form', 'try-form-args')):
                continue
            args = op.value.args if isinstance(op.value, FormCall) else ()
            arms = dict(op.routes or ())
            for key, loc in by_site[op.at.line]:
                target, child, _ = targets[loc]
                call = links.bind(src.path, op.at.line, key, args, target, child)
                if call is None:
                    continue
                if names[call.name] != 1:
                    continue  # a six-key selection is never equivalent to a duplicate global spelling
                qualified[src.path, op.at.line, key] = loc
                if op.routes is not None:
                    introduced[public, call.name].add((src.path, op.at.line))
                if op.routes is not None and call.name not in arms:
                    arms[call.name] = ('pass',) * len(args) + ('default',) * (len(child.params)-len(args))
            # Do not close an open dynamic site with just the W1 subset, or drop non-W1 arms.
            if op.routes is not None and len(arms) > len(op.routes):
                form = op.value.form if isinstance(op.value, FormCall) else op.value
                changed[j] = op._replace(kind='try-form-args', value=FormCall(form, args), routes=tuple(arms.items()))
        if changed:
            inventory.units[i] = src, replace(u, ops=tuple(changed.get(j, op) for j, op in enumerate(u.ops))), cause
    for k, sites in allowed.items():
        scopes = {book(loc[0]) for loc in sites.values()}
        # The existing v1 resolver accepts (caller book, name). Only use that shortcut
        # if its actual call sites exactly equal the approved source sites.
        if introduced[k] == sites.keys() and len(scopes) == 1:
            inventory.shared_edges[k] = scopes.pop()
    for loc, (r, role) in links.rows.items():
        if role != 'irai-root' or loc not in targets:
            continue
        prefix, _, suffix = IRAI.fullmatch(r['entry']).groups()
        prefix, suffix = prefix.casefold()+'_', suffix.casefold()
        src, unit, cause = targets[loc]
        if cause:
            continue
        # CHK_ID/IRAI_NAME is evaluated by the original guarded TRYCALLFORM.
        # A numeric page keeps CLIENT_ID, not the original composite IRAI_ID.
        children = [(child.name, child) for child in requests[book(src.path)]
                    if child.name.startswith(prefix) and child.name.endswith(suffix)
                    and len(child.name) > len(prefix)+len(suffix)]
        from .batch import _try_steps
        revised = []
        for op in unit.ops:
            if op.kind in ('try-form-args', 'try-catch-form-args') and isinstance(op.value, FormCall):
                form, args = op.value
                parts = form.fragments
                if (len(parts) == 3 and type(parts[0]) is type(parts[-1]) is str
                        and parts[0].casefold() == prefix and parts[-1].casefold() == suffix):
                    arms = dict(op.routes or ())
                    for name, child in children:
                        if not child.method:
                            arms.setdefault(name, _try_steps(args, child.params))
                    op = op._replace(routes=tuple(arms.items()))
            revised.append(op)
        if tuple(revised) != unit.ops:
            i = positions[loc]
            inventory.units[i] = src, replace(unit, ops=tuple(revised)), cause
    inventory.w4_sender_sites = qualified
    inventory.w4_sender_keys = {k: loc for entries in by_site.values() for k, loc in entries}


def frame_adapter(links, key, target, unit, program, block, sender_span):
    """Zero-argument v1 entry for a verified sender frame. Returns adapter and mandatory input layout."""
    from .kojo_core import CoreCall, CoreExpr, CoreNode, CoreProgram, Entry, NodeRef, Return, I64, TEXT, VOID
    from .terms import Literal
    if key not in links.senders:
        return None
    line, _ = links.senders[key]
    layout = INPUTS[line]
    actual = tuple(Slot(bank, (i,)) for bank, i in layout)
    call = links.bind(SENDER, sender_span.line, key, actual, target, unit)
    if call is None or program.source_name.casefold() != unit.name or program.result not in (VOID, I64):
        return None
    kinds = tuple(TEXT if b == 'ARGS' else I64 for b, _ in layout)
    types = tuple(TEXT if is_text(p.dest) else I64 for p in unit.params)
    if program.parameters != types or kinds != types[:len(kinds)]:
        return None
    args = [CoreExpr(5, n, (), t) for n,t in enumerate(kinds, 1)]
    for param,t in zip(unit.params[len(args):], types[len(args):]):
        value = param.default
        if type(value) is int:
            args.append(CoreExpr(1, value, (), t))
        elif isinstance(value, Literal):
            args.append(CoreExpr(2, value.text, (), t))
        else:
            return None
    result = program.result
    ret = len(kinds)+1 if result else 0
    slots = kinds + ((result,) if result else ())
    nodes = (CoreNode(7, (sender_span,), Entry(1, 0, slots), CoreCall(
        NodeRef(program.block, program.entry), tuple(args), ret, NodeRef(block, 2))),
             CoreNode(6, (sender_span,), None, Return(result, CoreExpr(5 if ret else 0, ret or None, (), result))))
    # EDGE_VERIFY: publish frame-backed shims only when the host supplies THIS sender's typed locals;
    # never expose a naked Start(route) that could observe zero-filled inputs. No v1/D1 changes.
    return CoreProgram(nodes, 1, 'W4.SENDER.' + str(block), block, (), result), layout


def register_frame_routes(inventory, programs, provenance, routes, host_frames=()):
    """After full_layout's title check, before pending-key accounting: unpack this triple into
    encode_programs; keep original programs/inventory for compilation counts. host_frames comes
    only from the host's sender-gated Run path, never an untrusted package or a CLI toggle.
    """
    if not inventory.linked:
        return inventory, programs, provenance
    programs, provenance = list(programs), dict(provenance)
    links = inventory.w4_links
    live = {p.block:p for p in programs}
    entries, spans = {}, {}
    for i, (src, unit, _) in enumerate(inventory.units, 1):
        if i not in live:
            continue
        entries[src.path, unit.header.line] = i
        if (src.path, src.digest) == (SENDER, SENDER_SHA):
            spans.update((op.at.line, op.at) for op in unit.ops
                         if op.kind in ('try-form','try-form-args') and op.at.line in INPUTS)
    extra = []
    published = {key for key,_ in routes}
    for key, loc in sorted(inventory.w4_sender_keys.items()):
        ln = links.senders[key][0]
        if (key in published or loc not in entries or ln not in spans or
                (INPUTS[ln] and (key, SENDER_SHA, ln, INPUTS[ln]) not in host_frames)):
            continue
        n = entries[loc]
        source = inventory.units[n-1]
        block = len(inventory.units)+len(extra)+1
        adapter = frame_adapter(links,key,*source[:2],live[n],block,spans[ln])
        if adapter:
            p, layout = adapter
            origins = [(SENDER, SENDER_SHA, spans[ln])]
            if layout:
                # Keep the exact child declaration and compiled first statement
                # beside the selected physical arm, using only v1 source refs.
                # Multiple logical programs can share one physical node page.
                src, unit, _ = source
                body = live[n].node(live[n].entry).sources[0]
                first = provenance[n][body][0]
                if first != (src.path, src.digest, body) or body.line < unit.header.line:
                    continue
                origins.extend(((src.path, src.digest, unit.header), first))
            programs.append(p)
            routes.append((key,p.block))
            provenance[p.block] = {spans[ln]: origins}
            extra.append(source)  # layout-only owner for the new block; no extra W1 compilation unit
    return (replace(inventory, units=inventory.units+extra) if extra else inventory), programs, provenance
