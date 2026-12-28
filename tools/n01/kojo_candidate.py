"""Build a private, separately identified native package from one kojo inventory.

No ERB export or runtime interpreter. Reuse the target's symbols, VM operations,
method selection, final whole-program linker and native serializer.
"""
from __future__ import annotations

import argparse
import csv
from collections import Counter, defaultdict, deque
from dataclasses import asdict, dataclass, field, replace
from hashlib import sha256
import json
from pathlib import Path
import re

from . import kojo_calls as kc, kojo_common, kojo_indices, kojo_output, kojo_routes, kojo_slots, kojo_state
from . import kojo_support, kojo_touch, kojo_wardrobe
from .w3_f0d1 import CounterArm, counter_arm
from . import kojo_dialect
from . import kojo_expressions
from . import kojo_finish_c, kojo_public_events, kojo_public_status, kojo_counter
from . import kojo_bulk_routes, kojo_bulk_state, kojo_bulk_terms
from . import kojo_tail_services, kojo_tail_forms, kojo_tail_dispatch
from . import kojo21_a1 as a1, kojo21_a2 as a2, kojo21_a3 as a3, kojo21_a4 as a4
from . import kojo21_b1 as b1, kojo21_b2 as b2, kojo21_b3 as b3, kojo21_b4 as b4
from . import kojo22_g as v22g
from . import kojo22_state as ext22, kojo22_f as v22f, kojo22_w as v22w, kojo22_h as v22h
from . import kojo22_s as v22s, kojo22_p as v22p, kojo22_r as v22r, kojo22_v as v22v, kojo22_t as v22t
from . import kojo21_c1 as c1, kojo21_c2 as c2, kojo21_c3 as c3, kojo21_c4 as c4
from . import kojo_fairies as fair
from . import kojo_binding, kojo_text, kojo_use
from . import kojo_palette, kojo_paint_state, kojo_relations, kojo_producers
from . import kojo_characters
from . import kojo_alternate, kojo_forms
from . import kojo_local, kojo_phrase
from . import kojo_author, kojo_lexical, kojo_private
from . import kojo_dispatch, kojo_equipment
from . import kojo_events, kojo_finish, kojo_finish_a as kfa
from . import kojo_battle, kojo_kitchen
from . import kojo_frames, kojo_functions, kojo_helpers, kojo_train
from .batch import Profile, Session, Source, _template, _try_steps
from .compiler import BitWrite, COMPILER, IR_VERSION, PrivateRef, lower
from .inert import inert_reason
from .kojo_delta import BASE, PERSONAL, digest, write_csv
from . import kojo_parts
from .pack import PackReceipt, _encode, _full_gate, _pack, _publish
from .review import input_id
from .terms import Call, Format, FormCall, Invalid, Slot, TextStore, calls


LIMIT = 384 * 1024 * 1024


def _read(root, relative):
    parts = relative.split('/')
    if (not relative.startswith((BASE / PERSONAL).as_posix() + '/') or not relative.lower().endswith('.erb')
            or any(not part or part in ('.', '..') or ':' in part or '\\' in part for part in parts)):
        raise ValueError('Invalid personal source')
    path = root.joinpath(*parts)
    if path.resolve(strict=True) != path or not path.is_file():
        raise ValueError('Linked or missing personal source')
    return path.read_bytes()


def _characters(root):
    # A role number alone is not stable across releases. Use the canonical
    # filename stem as well as the actual number in the character table.
    chars = defaultdict(list)
    for file in (root / 'CSV' / 'Chara').glob('*.csv'):
        match = re.fullmatch(r'Chara(\d+)[ _]+(.+)', file.stem, re.I)
        if match and file.resolve(strict=True) == file:
            numbers = re.findall(r'(?m)^\s*番号\s*,\s*(\d+)\b', file.read_text('utf-8-sig'))
            if len(numbers) == 1 and int(numbers[0]) == int(match[1]):
                chars[int(match[1])].append(match[2])
    return {n: names[0] for n, names in chars.items() if len(names) == 1}


def _signature(unit):
    return unit.params, unit.returns, bool(unit.method), unit.local_size, unit.locals_size, tuple(
        d._replace(at=None) for d in unit.private)


def _previous_edges(retain, names, *, kojo_pair=False):
    """A previous caller never authorizes a different edge in its new body."""
    if kojo_pair:
        from .launch import _read as read_native
        raw = read_native(retain / 'native.json', limit=kojo_parts.PART_LIMIT)
    else:
        raw = (retain / 'native.json').read_bytes()
    receipt = json.loads((retain / 'receipt.json').read_bytes())
    if sha256(raw).hexdigest() != receipt['pack_sha256']:
        raise ValueError('Mismatched retained package')
    raw, disk_size = kojo_parts.restore(retain / 'native.json', raw, kojo_pair=kojo_pair)
    # Read individual canonical unit records to avoid expanding a second full IR.
    units = list(re.finditer(rb'\{"source":\d+,"name":"([^"\n]+)","header":', raw))
    labels = [m[1].decode().casefold() for m in units]
    result = set()
    for i, match in enumerate(units):
        if labels[i] not in names:
            continue
        end = units[i+1].start()-1 if i+1 < len(units) else raw.rindex(b'],"shared":[')
        entry = json.loads(raw[match.start():end])
        for op in entry['ops']:
            pending = [op['value']]
            while pending:
                item = pending.pop()
                if isinstance(item, list):
                    pending.extend(item)
                elif isinstance(item, dict):
                    if item.get('type') in ('Call', 'Method', 'TextMethod'):
                        ref = item.get('target')
                        if type(ref) is int and 0 <= ref < len(labels) and labels[ref] == item['name']:
                            result.add((labels[i], tuple(op['at']), item['type'], item['name']))
                    pending.extend(item.values())
    return (result, disk_size) if kojo_pair else result


def _optional_miss(unit, op, targets, declared=()):
    return (op.kind in ('trycall', 'tryjump') and type(op.value) is Call
            and op.value.name not in targets and op.value.name not in declared and None not in op.value.args
            or b1.optional_miss(op, targets, unit) or b2.optional_miss(unit, op, targets)
            or b4.optional_miss(unit, op, targets))


def _native_queries(group, held, redirects):
    # Call the installed native state owners, including inside expressions.
    # Never replace a text literal or execute an argument during import.
    def project(unit):
        if unit.issues or unit.name in held:
            return unit
        ops = tuple(op._replace(value=kojo_support._redirect(op.value, redirects))
                    if any(edge.name in redirects for edge in calls(op.value)) else op for op in unit.ops)
        return replace(unit, ops=ops) if ops != unit.ops else unit
    return tuple(project(unit) for unit in group)


def _dependencies(unit, known, package, extensions, failures, previous_edges, *, empty_color=None, c_sites=None,
                  counter_keys=(), declared=(), optional=None):
    result = set()
    for op in unit.ops:
        if op.kind in ('begin', 'restart', 'call-form', 'call-form-args', 'call-form-method',
                       'call-compound-args', 'try-form', 'try-form-args', 'try-catch-form',
                       'try-catch-form-args', 'try-catch-jump-form', 'try-catch-jump-form-args'):
            if color := kojo_battle.color(unit, op, known) or kfa.color(unit, op, known):
                result.add(color)
            elif c_sites and (family := c_sites[0].route(c_sites[1],unit,op,known)):
                result.update(family)
            elif c_sites and (family := kojo_bulk_routes.route(c_sites[1], unit, op, known, package)):
                result.update(family)
            elif c_sites and (family := a4.route(c_sites[1], unit, op, known, package)):
                result.update(family)
            elif c_sites and (family := v22h.route(c_sites[1], unit, op, known, package)):
                result.update(family)
            elif c_sites and v22r.transition(c_sites[1], unit, op, known):
                continue
            elif counter_keys and kojo_counter.site(op):
                result.update(counter_keys)
            elif c_sites and kojo_dispatch.TRAIN in known and kojo_finish.numbered_message(op):
                # The existing training service owns the two generic tables.
                # This TRY does not execute the service's one-shot prologue.
                result.add(kojo_dispatch.TRAIN)
            elif c_sites and kojo_finish.participant(unit, op):
                # Optional participant selection is a VM TRY. Never replace it
                # by a direct call on the current speaker or force a hit.
                continue
            elif c_sites and kojo_finish.default_color(op):
                # The VM resolves the live TARGET or NO:TARGET. Use the same
                # complete palette and prove the final subset after binding.
                result.add('kojo_active_info')
            elif not kojo_paint_state.numeric_try(unit, op):
                raise Invalid('dynamic-target')
        for edge in calls(op.value):
            if (edge is op.value and not package.opaque and not package.labels[edge.name]
                    and _optional_miss(unit, op, known, declared)):
                # The executable TRY remains; nested argument calls are still checked.
                if optional is not None:
                    optional.add((unit.name, op.at.line, edge.name))
                continue
            try:
                # An author's actual no-op color callback is a legitimate CALL, not a missing helper.
                silent = (edge.name == empty_color and op.kind == 'call' and edge is op.value
                          and not edge.args and not op.exact_target)
                kfa.checked_edge(unit, op, edge, known.get(edge.name), package,
                                extensions=None if silent else extensions,
                                existing=silent or (edge.name not in extensions and
                                (unit.name, tuple(op.at), type(edge).__name__, edge.name) in previous_edges))
            except Invalid:
                failures[unit.name] = (op.at.line, edge.name)
                raise
            result.add(edge.name)
    return result


def _selector_signature(unit):
    # Native authors generally declare (ARG) even though the dispatcher omits
    # the actual. Keep that formal and let the normal binder supply zero.
    return not unit.params or (len(unit.params) == 1 and unit.params[0].dest == Slot('ARG', (0,))
                               and type(unit.params[0].default) is int and unit.params[0].default == 0)


def _event_args(unit):
    # Plain by-value integer formals. Keep the caller's argument order and
    # omission semantics; no alias, private cell or reference is synthesized.
    return 1 <= len(unit.params) <= 2 and all(
        p.dest == Slot('ARG', (i,)) and type(p.default) is int and p.default == 0
        for i, p in enumerate(unit.params))


def _registration_bit(op):
    return (op.kind == 'setbit' and isinstance(op.value, BitWrite)
            and op.value.dest == Slot('RESULT', (1,)) and len(op.value.bits) == 1
            and type(op.value.bits[0]) is int and 0 <= op.value.bits[0] < 64)


def _prefix(u):
    """The dispatcher receives RESULTS:0, not the folder name or selector number."""
    if (not u or u.issues or not _selector_signature(u) or not u.ops
            or u.ops[-1].kind != 'return' or u.ops[-1].value != 1):
        return None
    prefix = ''
    for op in u.ops[:-1]:
        if op.kind == 'text-store' and isinstance(op.value, TextStore) and op.value.dest.bank == 'RESULTS':
            if op.value.dest.indices == (0,):
                if type(op.value.value) is not str:
                    return None
                prefix = op.value.value.casefold()
            elif op.value.dest.indices not in ((1,), (2,)):
                return None
        elif _registration_bit(op):
            # Only prefix analysis ignores the bit. The emitted selector retains
            # the original read/modify/write and the RETURN that follows it.
            continue
        elif op.kind != 'store' or op.value.dest != Slot('RESULT', (1,)):
            return None
    return prefix


def _dispatch(files, *, linked=False):
    # Only consider entry points actually referenced from outside a personal
    # book. Patterns are a prefilter. The final proof uses the bound TRY rows.
    keys, shapes = set(), set()
    for path, units in files.items():
        if PERSONAL in path.split('/') or path.startswith('zz-kojo-delta/'):
            continue
        for u in units:
            for op in u.ops:
                if isinstance(op.value, Call) and op.value.name.startswith('m_kojo_'):
                    keys.add(op.value.name)
                if not op.kind.startswith('try') or 'form' not in op.kind:
                    continue
                form = op.value.form if isinstance(op.value, FormCall) else op.value
                if not isinstance(form, Format) or not form.fragments or not isinstance(form.fragments[0], str):
                    continue
                if not form.fragments[0].upper().startswith('M_KOJO'):
                    continue
                if linked:
                    keys.update(n for n, steps in op.routes or () if steps is not None)
                else:
                    actuals = op.value.args if isinstance(op.value, FormCall) else ()
                    if _try_steps(actuals, ()) is not None:
                        shapes.add(_template(form))
    return keys, [re.compile(''.join('[0-9]+' if p == '#' else '.*' if p == '*' else re.escape(p)
                                    for p in shape)) for shape in shapes]


def _through_unchanged(deps, unchanged, changed):
    pending, seen, required = list(deps), set(), set()
    while pending:
        key = pending.pop()
        if key in seen:
            continue
        seen.add(key)
        if key in changed:
            required.add(key)
        elif key in unchanged:
            pending.extend(unchanged[key])
    return required


def _closure(root, edges, approved, *, missing=None):
    """Select complete call chains, including cycles, or leave the caller untouched."""
    pending, found = [root], set()
    while pending:
        key = pending.pop()
        if key in found or key in approved:
            continue
        if key not in edges:
            if missing is None:
                return None
            missing.add(key)
            continue
        found.add(key)
        pending.extend(edges[key])
    return None if missing else found


def _size(unit, targets):
    # Reserve space for native spans, labels, source records and route expansion.
    # This is a selection estimate, not an override of the final byte limit.
    ops = [dict(kind=o.kind, value=(dict(type='Call', name=o.value.name, target=None,
                                          args=_encode(o.value.args, targets, 'kojo', 6))
                      if _optional_miss(unit, o, targets) else _encode(o.value, targets, 'kojo', 5)), at=list(o.at),
                exact_target=o.exact_target) for o in unit.ops]
    return 420 + len(json.dumps(ops, ensure_ascii=False, separators=(',', ':')).encode())


def _view(raw, group, keep):
    # The binder audits literal dispatch sites in source bytes. Its evidence
    # must represent the same selection as the operation graph, at original offsets.
    masked = bytearray(raw)
    for i, u in enumerate(group):
        if u.name in keep:
            continue
        end = group[i+1].header.start if i+1 < len(group) else len(raw)
        start = u.header.start
        if not 0 <= start < end <= len(raw):
            raise ValueError('Invalid source boundary')
        masked[start:end] = re.sub(rb'[^\r\n]', b' ', raw[start:end])
    return bytes(masked)


class KojoSession(Session):
    def __init__(self, old, new, inventory, baseline, budget):
        super().__init__()
        self.old, self.new = old, new
        self.inventory = inventory
        self.baseline = baseline
        self.budget = budget
        self.unit_limit = 100000
        self.retained = set()
        self.retained_rows = []
        self.previous_edges = set()
        self.selected = set()
        self.reasons = {}
        self.provenance = {}
        self.failures = {}
        self.owners = {}
        self.diagnostics = []
        self.complete = False
        self.optional_misses = set()

    def _collect_diagnostics(self, rows, unchanged, incoming):
        # Selection collapses unchanged wrappers and closure failures. Walk direct
        # edges backwards instead, once per first cause, including rejected roots.
        sites = {r['name'].casefold(): r for r in rows if not r['conflict']}
        parents = defaultdict(set)
        for caller, targets in unchanged.items():
            for target in targets:
                parents[target].add(caller)
        for caller in (self.unresolved.keys() | incoming.keys()) - self.selected:
            targets = {target for _, reason, target in self.unresolved.get(caller, ())
                       if target and reason != 'blocked-closure'}
            if caller in incoming and caller not in self.trace.blocked:
                direct = {c.name for op in incoming[caller].ops for c in calls(op.value)
                          if (caller, op.at.line, c.name) not in self.optional_misses}
                wrappers = direct & unchanged.keys()
                if wrappers:
                    targets -= _through_unchanged(wrappers, unchanged, targets)
                targets.update(direct)
            for target in targets - self.selected:
                parents[target].add(caller)

        def source(name, path, line):
            row = sites.get(name, {})
            return dict(path=path, first=line, last=line, actor=row.get('actor'),
                        author=row.get('author'), event=row.get('name', name))

        causes = {k: (error['path'], error['line'], error['cause']) for k, error in self.trace.errors.items()}
        for key, (line, target) in self.failures.items():
            if key in self.selected or key in causes or key in self.trace.blocked:
                continue
            reason = self.reasons.get(key)
            if reason == 'blocked-closure' or target and target in self.failures:
                continue
            row = sites.get(key, {})
            causes[key] = row.get('path'), line, reason
        for key, (path, line, cause) in causes.items():
            paths = {key: [key]}
            pending = deque([key])
            while pending:
                node = pending.popleft()
                for parent in sorted(parents[node]):
                    if parent not in paths:
                        paths[parent] = [parent, *paths[node]]
                        pending.append(parent)
            entries = [k for k in paths if sites.get(k, {}).get('kind') == 'event']
            projection = key in self.trace.errors
            if not entries and not projection:
                continue
            target = self.failures.get(key, (None, ''))[1]
            code = self.trace.errors[key]['code'] if projection else 'REQUIRED_DEPENDENCY' if target else cause
            if target:
                for entry in entries:
                    if target not in paths[entry]:
                        paths[entry].append(target)
            self.diagnostics.append(dict(
                code=code, severity='error' if entries else 'warning', stage='projection' if projection else 'link',
                source=source(key, path, line), related=[source(k, sites[k]['path'], sites[k]['line']) for k in entries],
                via=[paths[k] for k in entries] or [[key]], cause=cause, message=f'{key}: {cause}',
                hint='修复首个失败依赖后重新绑定受影响入口'))
        self.diagnostics.sort(key=lambda d: (d['source']['path'] or '', d['source']['first'] or 0, d['code']))

    def _known_train(self, manifest, profile):
        if not self.baseline:
            return False
        if (self.baseline['compiler'] != COMPILER or self.baseline['ir'] != IR_VERSION or
                self.baseline['input_id'] != input_id(manifest) or self.baseline['variants'] != profile.variants or
                not profile.variants.startswith('method-source:')):
            raise ValueError('The selected base no longer matches its receipt')
        return True

    def _prepare_link(self, build, package, sources):
        if not package or not sources or package.opaque or not build.engine_order:
            raise ValueError('A complete ordered native environment is required')
        if self.baseline and not build.symbols.kojo_base:
            raise ValueError('Receipt-bound symbols required')
        old_roles, new_roles = _characters(self.old), _characters(self.new)
        lexicon = kojo_finish.Lexicon(self.new, old_roles, new_roles, self.old) if self.baseline else None
        previous = {(r['path'], r['line']): r for r in self.inventory['old']}
        self.selected.clear()
        self.reasons.clear()
        self.provenance.clear()
        self.failures.clear()
        self.trace = v22h.ProjectionTrace()
        self.diagnostics.clear()
        self.optional_misses.clear()
        self.complete = False
        self.unresolved = defaultdict(set)
        self.private_runtime = {}
        old = {u.name: (path, u) for path, group in build.files.items() for u in group
               if package.labels[u.name] == 1 and not u.issues}
        direct, patterns = _dispatch(build.files)
        def has_route(name):
            return name in direct or any(p.fullmatch(name.upper()) for p in patterns)

        # Materialize real headers before indexing the projected names. Keep
        # the same source bytes for both declaration checks and full lowering.
        original = self.inventory['new']
        source_bytes = {}
        def read_new(path):
            if path not in source_bytes:
                source_bytes[path] = _read(self.new, path)
            return source_bytes[path]

        projection = self.projection = kojo_slots.build_projection(
            original, previous, old, package, old_roles, new_roles, has_route,
            read_new=read_new, read_old=sources.__getitem__,
            lower=lambda raw: lower(raw, author=False, aliases=dict(build.profile.aliases), symbols=build.symbols))
        projection = self.projection = kojo_alternate.extend(
            projection, original, previous, old, package, old_roles, new_roles, has_route,
            read_new=read_new, read_old=sources.__getitem__,
            lower=lambda raw: lower(raw, author=False, aliases=dict(build.profile.aliases), symbols=build.symbols))
        self.character_tables = kojo_characters.prepare(
            self.old, self.new, original, old_roles, new_roles, package, build.symbols, read_new)
        if self.character_tables:
            old_roles = {**old_roles, 160: '麟'}  # verified candidate only; v17 projection already closed
        if self.retained_rows:
            self.retained, self.previous_edges = projection.retention(self.retained_rows, self.previous_edges)
        rows = [projection.row(r) for r in original if projection.key(r) is not None]
        private_names = {}
        if self.baseline:
            if any(r['name'].casefold() == 'train_message1' for r in rows):
                rows = kojo_bulk_routes.prepare(rows, package, self.retained)
            rows = b3.qualify(rows, previous, package, self.retained, self.private_runtime)
            rows = v22p.qualify(rows, previous, old, build, package, self.retained)
            rows, private_names = kojo_finish.private_rows(rows, package)
        self.conditional = set()
        active = [r for r in rows if r['book_type'] == '实装候选' and r['actor'] is not None]
        unique = Counter(r['name'].casefold() for r in rows)
        owners = {(r['actor'], r['author']): r for r in active if r['kind'] == 'resolver'}
        resolver = {key: r['name'].casefold() for key, r in owners.items() if
                    r['status'] != 'ambiguous' and not r['conflict'] and
                    (r['status'] != 'added' or not package.labels[r['name'].casefold()])}
        for key, slot in list(resolver.items()):
            r = owners[key]
            if r['status'] == 'added':
                continue
            before = previous.get((r['old_path'], r['old_line']))
            if not before or before['actor'] != key[0] or before['name'].casefold() != slot or slot not in old:
                del resolver[key]
        # Some real calls end in a write, a conditional wait, or RETURN. They
        # can be dependencies without becoming display roots or counting as events.
        children = {r['name'].casefold() + '_1' for r in active if r['implemented'] and
                    r['kind'] == 'event' and not r['conflict'] and r['status'] in ('added', 'changed')}
        if self.baseline:
            children.update(b4.children(active, unique, self.retained))
            children.update(v22t.writers(active, self.new, has_route))
            # Only actual SELECTCOM uses request silent display dependencies.
            # They remain non-roots and never contribute to the event count.
            pages=set()
            for r in active:
                k=r['name'].casefold()
                if (r['kind']!='event' or '_message_scom_k' not in k
                        or not r['implemented'] or r['status'] not in ('added','changed')):continue
                stem=k.split('_message_scom_k')[0]+'_message_com_k'+str(r['actor'])+'_'
                if stem in pages:continue
                marker=(stem+'{selectcom}_1').upper().encode()
                if marker in read_new(r['path']).upper():pages.add(stem)
            for r in active:
                if r['implemented'] or r['kind']!='event':continue
                k=r['name'].casefold()
                m=re.fullmatch(r'(m_kojo\w*?_message_com_k\d+_)\d+_1',k)
                if m and m[1] in pages:children.add(k)
        by_file = defaultdict(list)
        index, incoming, eligible = {}, {}, set()
        for r in active:
            if r['status'] not in ('added', 'changed'):
                continue
            k = r['name'].casefold()
            actor, author = r['actor'], r['author']
            helper = kc.auxiliary_candidate(r, owners.get((actor, author)), previous, build.symbols, package)
            reason = None
            if ((actor not in old_roles or old_roles[actor] != new_roles.get(actor))
                    and not kojo_alternate.identified(projection, r)):
                reason = 'actor-identity'
            elif (actor, author) not in resolver or not _candidate_name_unique(r, rows) or r['conflict']:
                reason = 'ambiguous-owner'
            elif not helper and (not k.startswith('m_kojo_') or not re.fullmatch(r'\w+', k) or k.upper() != r['name'].upper()):
                reason = 'outside-kojo'
            elif r['status'] == 'changed':
                if k not in old or (old[k][0], old[k][1].header.line) != (r['old_path'], r['old_line']):
                    reason = 'old-route-mismatch'
                elif not r['implemented'] and r['kind'] == 'event' and k not in children:
                    reason = 'keep-old-no-output'
            elif package.labels[k] or k.upper() in build.symbols.builtins or k.upper() in package.declarations:
                reason = 'existing-label'
            elif r['kind'] == 'event' and not r['implemented'] and k not in children:
                reason = 'no-output'
            if reason:
                self.reasons[k] = reason
                continue
            if helper:
                eligible.add(k)
            index[k] = r
            by_file[r['path']].append(r)

        # Changed registrations must first prove the same old author route.
        prefixes = {k: _prefix(old[k][1]) for who, k in resolver.items()
                    if k in old and owners[who]['status'] == 'same'}
        updated_selectors = set()
        frozen, methods = {}, defaultdict(list)
        for path, requests in by_file.items():
            raw = read_new(path)
            lines = raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
            for r in requests:
                block = lines[r['line']-1:r['end']]
                if digest(block) != r['raw_hash']:
                    raise ValueError('Inventory no longer matches a requested block')
                k = r['name'].casefold()
                if k in eligible and k not in old:
                    owner = kc._book(r)
                    aliases = private_names.get(owner,{})
                    raw_key = k[4:] if k.startswith('kfd_') and aliases.get(k[4:])==k else k
                    methods[owner].append((raw_key, '\n'.join(block).encode()))

        # The old binder and shared layout always use the original symbols.
        scope = kojo_indices.prepare(self.old, self.new, build.symbols)
        scope = kojo_lexical.prepare(self.old, self.new, build.symbols, scope)
        declarations = kc.book_declarations(rows, unique, old)
        rng, face_proof = kojo_functions.prepare(self.old, self.new, scope, package, unique, old, eligible)
        helper_sites, same_leaves = kojo_helpers.prepare(
            declarations, eligible, owners, old, previous, scope, package, read_new)
        same_leaves.update(kojo_binding.level_view(
            declarations, owners, old, previous, scope, package, read_new))
        project_in = kojo_indices.prepare_lower(self.old, self.new, scope, package, original=build.symbols)
        relations = kojo_relations.prepare(build, self.new, package, unique) if self.baseline else None
        rel_ports = {}
        if relations:
            rel_raw, rel_decl, rel_ports = relations
            scope = kojo_relations.scope_for(scope, rel_raw, rel_decl)
        scope, public = kojo_common.prepare(self.new, scope, package, unique)
        scope, text_leaves = kojo_text.prepare(self.new, scope, package, unique)
        if self.baseline:
            scope = kojo_expressions.prepare(self.new, scope, package, unique, text_leaves)
        scope, dialect = kojo_dialect.prepare(self.new, scope, package, unique, old) if self.baseline else (scope, {})
        wardrobe, wardrobe_names = {}, {}
        if self.baseline:
            scope, wardrobe, wardrobe_names = kojo_wardrobe.prepare(self.old,self.new,scope,package,unique)
        scope, folders, leaves = kojo_output.prepare(self.new, scope, package, unique, index)
        leaves.update(public)
        leaves.update(dialect)
        # The fixed date producers also need IS_FALLEN. Use one 4.981 definition.
        if 'is_fallen' in rel_ports:
            text_leaves.pop('is_fallen', None)
        leaves.update(text_leaves)
        leaves.update(rng)
        scope, folders, form_leaves, form_rules = kojo_forms.prepare(
            self.new, scope, folders, package, unique, leaves)
        leaves.update(form_leaves)
        scope, folders, phrase_leaves, project_in = kojo_phrase.prepare(
            self.old, self.new, scope, folders, package, unique, leaves, project_in)
        leaves.update(phrase_leaves)
        if self.baseline:
            project_in = kojo_kitchen.prepare(self.old, self.new, scope, package, project_in)
        if wardrobe.keys() & leaves.keys():
            raise ValueError('Wardrobe leaf collision')
        leaves.update(wardrobe)
        touch = kojo_touch.prepare(build, self.new, package, unique) if relations else None
        support_scope = scope
        if touch:
            if touch[2].keys() & rel_ports.keys():
                raise ValueError('Touch port overlaps relations')
            rel_ports = rel_ports | touch[2]
            support_scope = kojo_touch.extend(scope, touch[1])
        kojo_support.prepare(self.new, support_scope, package, unique, eligible, leaves)
        # No public color dispatch until all possible installed targets are certified.
        state = kojo_state.prepare(self.new, scope, package, unique)
        paint_grants = kojo_paint_state.prepare(self.new, scope, package, unique, index, original, leaves)
        if 'd_line' in state:
            leaves['d_line'] = state['d_line']
        shared = kojo_common.share(methods, index, unique, package, scope)
        fair_grants, wife_users, fairies = set(), set(), None
        if relations and fair.REG <= index.keys():
            fair_grants = fair.share(methods, shared, index, unique, eligible)
            writer_scope = kojo_relations.scope_for(build.symbols, rel_raw, rel_decl)
            fairies = fair.prepare(self.new, writer_scope, package, unique, dict(build.profile.aliases))
            fair_raw, fair_decl, fair_ports = fairies
            if rel_ports.keys() & fair_ports.keys():
                raise ValueError('Relation/fairy name overlap')
            rel_ports = rel_ports | fair_ports
            writer_scope = fair.scope_for(writer_scope, fair_raw, fair_decl)
        self.finish_c = kojo_finish_c.Lane(self.new,scope,package,unique,self.retained,dict(build.profile.aliases)) if self.baseline else None
        if self.finish_c:
            if self.finish_c.ports.keys() & rel_ports.keys(): raise Invalid('finish-c-overlap')
            self.finish_c.prepare_routes(rows,package)
            rel_ports = rel_ports | self.finish_c.ports
        party_searches = set()
        field_a = kfa.load(self.new, scope, package, index if self.baseline else {},
                           rel_ports | {k: item[2] for k, item in leaves.items()}, fairies)
        public_added = {r['name'].casefold() for r in rows if r['kind']=='public' and r['status']=='added'
                        and not r['conflict'] and unique[r['name'].casefold()]==1}
        shared_methods = {k:'kfa_'+k for k in kojo_finish.SHARED_METHODS
                          if 'kfa_'+k in field_a.units and field_a.units['kfa_'+k].method
                          and (not unique[k] or k in public_added) and not package.declarations[k.upper()]}
        shared_methods.update({name:target for name,target in kojo_finish.OUTPUT.items()
                               if target in field_a.units and not field_a.units[target].method})
        event_modes, event_ports = kojo_public_events.prepare(
            self.new,scope,package,project_in,build.profile.aliases
        ) if self.baseline else (frozenset(), {})
        status_ports = kojo_public_status.prepare(
            self.new,scope,package,project_in,dict(build.profile.aliases)
        ) if self.baseline else {}
        if status_ports:
            shared_methods.update(kojo_public_status.REDIRECT)
        counter_ports = kojo_counter.prepare(self.new,original,scope,package,project_in,
                                             dict(build.profile.aliases),lexicon) if self.baseline else {}
        if self.baseline:
            counter_ports.update(kojo_tail_services.prepare(
                self.new, scope, package, project_in, dict(build.profile.aliases), counter_ports))
            service_args = self.new, scope, package, project_in, dict(build.profile.aliases)
            counter_ports.update(c1.prepare(*service_args))
            counter_ports.update(c2.prepare(*service_args))
            counter_ports.update(v22g.prepare(*service_args, old))
            counter_ports.update(c4.prepare(*service_args, rng))
            counter_ports.update(b4.prepare(*service_args))
            b3_ports = b3.prepare(*service_args, rows, unique, self.retained, rel_ports)
            counter_ports.update(b3_ports)
            counter_ports.update(a3.prepare(*service_args, unique, counter_ports))
            counter_ports.update(a4.prepare(*service_args, unique, counter_ports, rel_ports, old))
        a2_ports = a2.prepare(*service_args, unique, leaves, counter_ports) if self.baseline else {}
        counter_ports.update(a2_ports)
        if self.baseline:
            self.extension_header = ext22.declarations(self.new)
            extra = ext22.fields(self.extension_header, 0)
            extended = kojo_relations._extend(scope, extra)
            args22 = self.new, extended, package, project_in, dict(build.profile.aliases)
            ready = v22v.providers(build)
            for module in (v22s, v22p, v22r, v22t, v22v):
                counter_ports.update(module.prepare(*args22))
            counter_ports.update(v22w.prepare(*args22, old))
            counter_ports.update(v22h.prepare(*args22, counter_ports, trace=self.trace))
            if fairies:
                counter_ports.update(v22f.prepare(self.new, fair.scope_for(extended, fair_raw, fair_decl),
                                                  package, project_in, dict(build.profile.aliases)))
            native_redirects = {source: target for source, target in (
                ('get_map_replacement', 'v22f_map'),
                ('add_master_pose_tr', kojo_support._NAMES['ADD_MASTER_POSE_TR'].casefold()),
                ('挿入不可', 'v22g_挿入不可'),
                ('source_revision1', 'v22w_base_revision'),
            ) if target in leaves or target in counter_ports}
        counter_keys = {k for k in counter_ports if kojo_counter.NUMBER.fullmatch(k)}
        family_users = set()
        views, helpers = {}, set()
        for path, requests in sorted(by_file.items()):
            raw = source_bytes.pop(path)
            folder = path.rpartition('/')[0]
            book = kc._book(requests[0])
            if any(kc._book(r) != book for r in requests):
                raise ValueError('Mixed author scope')
            if relations:
                raw = kojo_relations.incoming(raw, book)
            if fairies and book in fair.BOOKS.values():
                raw, requests = fair.project(path, raw, requests, wife_users)
            physical = raw
            raw = field_a.rewrite(raw, requests, self.retained)
            if folder not in views:
                view = kc.helper_symbols(folders.get(folder, scope), methods.get(book, ()))
                view = kojo_expressions.grant(view, rel_ports)
                selector = owners.get((requests[0]['actor'], requests[0]['author']))
                if book and kc._book(selector) == book:
                    view = kojo_slots.local_symbols(self.new, selector, view, package)
                    view = kojo_lexical.local_symbols(
                        self.old, self.new, selector, view, package)
                if self.character_tables and book == kojo_characters.BOOK:
                    view = kojo_characters.local_symbols(view)
                if fairies and book in fair.BOOKS.values():
                    view = fair.scope_for(view, fair_raw, fair_decl)
                    if field_a.family_slots:
                        view = kojo_relations._extend(view,kfa._fields(kfa._declaration(kfa.FAMILY),0))
                view = field_a.scope(view, requests[0])
                if self.baseline:
                    view = kojo_finish.grant(view, field_a.units, rel_ports)
                views[folder] = view
            rng_row = next((r for r in requests if r['name'] == 'M_KOJO_K103_RANDNR'), None)
            method_scope = kojo_functions.method_scope(views[folder], rng_row, rng)
            if any(r['name'] == 'M_KOJO_K142' for r in requests):
                method_scope = kojo_author.work_symbols(self.old, self.new, index[kojo_author.WORK], method_scope, package)
            if self.finish_c:
                raw = self.finish_c.project(path,raw,requests)
                method_scope = self.finish_c.view(method_scope,path,requests)
            if fairies and book in fair.BOOKS.values() and field_a.family_slots:
                capacity = scope.shared['CHILDNAME'].size - 1
                raw = fair.family_fields(raw.decode('utf8'),self.new,capacity).encode()
                if b'KFA_INDEPENDENT:' in raw:
                    lines=raw.split(b'\n')
                    family_users.update(r['name'].casefold() for r in requests if any(
                        b'KFA_INDEPENDENT:' in line for line in lines[r['line']-1:r['end']]))
            if self.baseline:
                method_scope = replace(method_scope, dialogue_operands=True)
                raw = lexicon.project(raw)
                method_scope = kojo_bulk_state.view(
                    method_scope, requests, self.retained, field_a, self.finish_c, paint_grants)
                raw = kojo_bulk_state.project(raw, requests, self.retained)
                raw = kojo_bulk_routes.project(raw, requests, self.retained)
                held = self.retained.intersection(r['name'].casefold() for r in requests)
                raw = kojo_bulk_terms.project(raw, requests, held)
                method_scope, redirects = kojo_bulk_terms.view(
                    method_scope, field_a.units, requests, held, package, unique)
                raw = kojo_tail_forms.project(raw, requests, held)
                method_scope = kojo_tail_forms.view(
                    method_scope, requests, held, package, unique, field_a.units)
                raw = b2.project(raw, requests, held)
                raw, method_scope = b3.project(raw, requests, held, method_scope, b3_ports, projection)
                raw = c1.project(raw, requests, held, counter_ports)
                raw, method_scope = v22g.project(raw, requests, held, method_scope, counter_ports)
                raw, method_scope = c2.project_incoming(raw, requests, held, counter_ports, method_scope)
                raw, method_scope = c3.project_incoming(raw, requests, held, method_scope, build.symbols, rel_ports)
                raw, method_scope = c4.project_incoming(raw, requests, held, method_scope, field_a.units, counter_ports)
                raw, method_scope = a2.project(raw, requests, held, method_scope, counter_ports)
                raw, method_scope = a3.project(raw, requests, held, method_scope, counter_ports,
                                               field_a.units, rel_ports, leaves)
                raw, method_scope = a4.project(raw, requests, held, method_scope, counter_ports,
                                               field_a.units, self.new, package, unique)
                method_scope = kojo_relations._extend(method_scope, extra)
                if fairies:
                    raw, method_scope = v22f.project(raw, requests, held, method_scope, counter_ports)
                raw, method_scope = v22v.project(raw, requests, held, method_scope, counter_ports, ready)
                for module in (v22t, v22w, v22h, v22r, v22p, v22s):
                    options = {'trace': self.trace} if module is v22h else {}
                    raw, method_scope = module.project(raw, requests, held, method_scope, counter_ports, **options)
                group = a4.lower(raw, requests, held, self.new, package, unique, project_in,
                                 folder=folder, aliases=dict(build.profile.aliases), symbols=method_scope)
            else:
                group = project_in(raw, folder=folder, aliases=dict(build.profile.aliases), symbols=method_scope)
            if self.baseline and redirects:
                group = kojo_bulk_terms.project_ast(group, redirects, requests, held)
            group = kojo_local.project(raw, group, requests, eligible, declarations, method_scope, project_in)
            group = kojo_text.project(group, text_leaves)
            group = kojo_expressions.project(group, text_leaves)
            group = kojo_paint_state.project(raw, group, requests, paint_grants, method_scope)
            group = projection.group(path, group)
            if book in private_names:
                group = tuple(kojo_finish.renamed(group,private_names[book],self.retained))
            if shared_methods:
                group = tuple(kojo_finish.project_calls(group, shared_methods, self.retained,
                                                         event_modes=event_modes))
            if counter_keys and b'EVENT_COUNTER_MESSAGE{' in raw:
                group=tuple(kojo_counter.project_caller(u) if u.name not in self.retained else u for u in group)
            group = field_a.guard(group, form_rules)
            group = kojo_support.project(group, leaves)
            group = kojo_wardrobe.project(group, wardrobe_names)
            if self.baseline:
                group = kojo_tail_services.project(group, self.retained, counter_ports)
                group = _native_queries(group, self.retained, native_redirects)
            if raw != physical:
                group = kojo_finish.physical_spans(group, physical, raw, field_a.source_lines)
                raw = physical
            if (any(not u.name for u in group) or len({u.name for u in group}) != len(group)
                    or any(a.header.start >= b.header.start for a, b in zip(group, group[1:]))):
                for r in requests:
                    self.reasons[r['name'].casefold()] = 'uncertain-boundary'
                continue
            group, lookup = kojo_helpers.frames(path, group, helper_sites, old)
            group = field_a.frame_group(group, lookup)
            kojo_events.frames(raw, requests, lookup, eligible, declarations)
            party_searches.update(kojo_use.prove(
                raw, requests, lookup, eligible, declarations, method_scope, project_in))
            if self.baseline:
                kojo_dialect.prove(raw, requests, lookup, eligible, declarations, method_scope)
                group = kojo_dialect.project(group, lookup, dialect)
            frozen[path] = raw, group
            for r in requests:
                key = r['name'].casefold()
                u = lookup.get((key, r['line']))
                if kojo_slots.identity(r) in projection.registrations:
                    # The complete projected resolver was proved against the
                    # v17 ABI; only its private routing encoding changed.
                    if u is None or u.issues or u.source_name != r['name']:
                        raise Invalid('slot-registration-lost')
                    prefixes[key] = projection.prefixes[r['actor'], r['author']].casefold()
                    if key in old:
                        updated_selectors.add(key)
                elif key == kojo_author.WORK and kojo_author.work(r, u):
                    prefixes[key] = ''
                    self.conditional.add(key)
                elif key == kojo_author.REG and kojo_author.moved_flags(
                        r, lookup, index, old, previous, sources, has_route):
                    prefixes[key] = kojo_author.PREFIX
                    updated_selectors.add(key)
                    self.conditional.add(key)
                elif r['kind'] == 'resolver':
                    value = _prefix(u)
                    if key not in old and value is None:
                        value = kojo_routes.selector_prefix(u)
                        if value is None:
                            value = kojo_slots.conditional_prefixes(r, u)
                            if value is not None:
                                self.conditional.add(key)
                    if key in old:
                        prior = old[key][1]
                        if u and (value is None or _prefix(prior) is None):
                            keep = kojo_routes.retained_prefix(prior, u)
                            if keep is not None:
                                prefixes[key] = keep
                                self.reasons[key] = 'keep-old-selector'
                                continue
                        if value is None or value != _prefix(prior):
                            self.reasons[key] = 'selector-prefix-or-route'
                            continue
                        if not any(_registration_bit(op) for op in u.ops):
                            prefixes[key] = value
                            self.reasons[key] = 'keep-old-selector'
                            continue
                        # Only enrich an otherwise bare RETURN 1 selector. No old
                        # metadata or effects may be lost. Local sizes are immaterial
                        # when the complete body touches only literal result cells.
                        if (len(prior.ops) != 1 or prior.params != u.params or prior.private or u.private
                                or prior.method or u.method or prior.returns != u.returns
                                or any(not (_registration_bit(op) or op.kind == 'text-store'
                                            and type(op.value.value) is str) for op in u.ops[:-1])):
                            self.reasons[key] = 'selector-effect-conflict'
                            continue
                        updated_selectors.add(key)
                    prefixes[key] = value
                extension = key in eligible and u and (not key.startswith('m_kojo_') or u.method
                             or key not in old and (u.private or u.params))
                if key in (kojo_paint_state.SHIFT, kojo_paint_state.RESTORE, kojo_paint_state.ALICE,
                           kojo_paint_state.REMEMBER) and key not in paint_grants:
                    self.reasons[key] = 'unproven-paint-state'
                    continue
                if extension and kojo_paint_state.paint_entry(r, u, paint_grants, build):
                    # A real public color with omitted ARG, not a private
                    # helper. All other potential captures were rejected.
                    extension = False
                if key in self.trace.blocked:
                    self.reasons[key] = 'blocked-dependency'
                    continue
                if not u or u.source_name != r['name'] or not u.ops or u.issues:
                    self.reasons[key] = u.issues[0].code if u and u.issues else 'unsupported-unit'
                    if u and u.issues:
                        self.failures[key] = (u.issues[0].at.line, '')
                        self.unresolved[key].update((e.at.line,e.code,'') for e in u.issues)
                elif (r['kind'] == 'event' and not r['implemented'] and
                                  (not kc.auxiliary_frame(u) or u.prefix_calls)):
                    self.reasons[key] = 'unbound-silent-body'
                elif extension and not kc.auxiliary_frame(u):
                    self.reasons[key] = 'helper-frame'
                elif (u.method and not extension) or any(isinstance(d, PrivateRef) for d in u.private) or any(
                        p.default is None for p in u.params):
                    self.reasons[key] = 'non-procedure-or-ref'
                elif (key in old and key not in updated_selectors and _signature(old[key][1]) != _signature(u)
                      and not kojo_frames.compatible_replacement(old[key][1], u)
                      and not (self.baseline and r['kind'] != 'resolver' and kojo_frames.scratch_layout(old[key][1], u))
                      and not kojo_battle.accepts(r, u, old[key][1])
                      and not field_a.compatible(r, u, old[key][1])
                      and not (self.baseline and kojo_bulk_routes.frame(r, u, self.retained, old[key][1]))
                      and not (self.baseline and v22h.frame(r, previous, u, self.retained, old[key][1]))
                      and not (self.baseline and (a3.frame(r, u, self.retained, old[key][1])
                               or a4.frame(r, u, self.retained, old[key][1])
                               or b2.frame(r, previous, old[key][1], u)
                               or b4.frame(r, u, self.retained, old[key][1])))
                      and not (self.baseline and r['kind'] == 'event' and kojo_frames.value_event(u, old[key][1]))
                      and not (extension and kojo_support.compatible(r, previous, old[key][1], u))
                      and not (extension and kojo_functions.compatible(
                          r, previous, old[key][1], u, method_scope, raw))):
                    self.reasons[key] = 'signature-change'
                elif (key not in old and not extension and (u.private or u.params)
                      and not (key == kojo_paint_state.SHIFT and key in paint_grants and kojo_paint_state.closed(r,u))
                      and not (r['kind'] == 'event' and kojo_frames.new_event_frame(u))
                      and not kojo_battle.accepts(r, u)
                      and not field_a.compatible(r, u)
                      and not (self.baseline and kojo_bulk_routes.frame(r, u, self.retained))
                      and not (self.baseline and v22h.frame(r, previous, u, self.retained))
                      and not (self.baseline and (a3.frame(r, u, self.retained) or b4.frame(r, u, self.retained)))
                      and not (self.baseline and r['kind'] == 'event' and kojo_frames.value_event(u))
                      and not (not u.private and (r['kind'] == 'resolver' and _selector_signature(u)
                               or r['kind'] == 'event' and _event_args(u)))):
                    self.reasons[key] = 'new-frame-layout'
                elif key in old and old[key][1].ops == u.ops and _signature(old[key][1]) == _signature(u):
                    self.reasons[key] = 'unchanged-ir'
                elif any(op.kind == 'placeholder' for op in u.ops):
                    self.reasons[key] = 'placeholder'
                else:
                    incoming[key] = u
                    if extension:
                        helpers.add(key)

        if self.baseline:
            kojo_bulk_routes.wire(incoming, index, frozen, rows, old, package, unique, self.retained)
            counter_ports.update(a1.wire(incoming, index, frozen, old, package, unique, self.retained,
                                         views, project_in, dict(build.profile.aliases), lexicon))
            b3.wire(incoming, index, frozen, rows, package, unique, self.retained, declarations)
            promoted = b4.wire(incoming, index, frozen, rows, old, package, unique, self.retained, counter_ports)
            kojo_finish.close_callbacks(incoming,index,frozen,package,unique,scope)
            self.finish_c.guard_pages(incoming,index,frozen,scope,self.retained)
            b2.wire(incoming, index, frozen, rows, old, package, unique, self.retained, scope, self.finish_c)
            v22p.wire(incoming, index, frozen, rows, old, package, unique, self.retained)
        for who, k in resolver.items():
            if self.reasons.get(k) == 'uncertain-boundary':
                prefixes[k] = None
        leaves.update(state)  # tentative only; ordinary collision checks still apply
        train = kojo_dispatch.prepare(self.new, scope, package, unique, old, sources)
        equipment = kojo_equipment.prepare(self.new, scope, package, unique) if train else {}
        t_procs = {k: u for k, (_, _, u) in (train | equipment).items() if not u.method}
        t_checks = {k: dict(kind='auxiliary', status='added', old_path=None, old_line=None) for k in t_procs}
        rel_procs = {k: u for k, u in rel_ports.items() if not u.method}
        t_checks.update({k: dict(kind='auxiliary', status='added', old_path=None, old_line=None) for k in rel_procs})
        rejected = kojo_train.protected(
            build, previous, {k: index[k] for k in helpers} | t_checks, incoming | t_procs | rel_procs, leaves,
            new=self.new, scope=scope, package=package, unique=unique)
        if rel_procs.keys() & rejected.keys():
            raise ValueError('Existing route captures relation port: '+str(rel_procs.keys() & rejected.keys()))
        t_blocked = t_procs.keys() & rejected.keys()
        if fairies:
            fair.public(sources, incoming, index, rejected)
        for name in t_blocked:
            del rejected[name]
        if (t_blocked or t_procs.keys() != {kojo_dispatch.TRAIN, 'kj98_equip11', 'kj98_equip12'}
                or not (train.keys() | equipment.keys()).isdisjoint(leaves) or 'set_kojo_color' not in leaves):
            train = {}
        else:
            leaves.update(equipment)
        pages = kojo_finish.explicit_pages(incoming,index,owners,prefixes,resolver,package.labels,
                                           unique,self.retained) if self.baseline else set()
        self.private_helpers = kojo_finish.localize(
            rejected, index, incoming, frozen, helpers, declarations, package, unique, self.retained, pages
        ) if self.baseline else set()
        for page in pages:
            if 'kfd_'+page in self.private_helpers:
                r=index[page]
                self.private_runtime[r['path'],r['line']]=index['kfd_'+page]['name']
        self.private_helpers.update(k for names in private_names.values() for k in names.values())
        for key, reason in rejected.items():
            incoming.pop(key)
            self.reasons[key] = reason
        self.absent_colors = kojo_tail_dispatch.missing(
            original, rows, package, self.retained) if self.baseline else {}
        b1_colors = b1.wire(self, rows, index, incoming, frozen, old, previous, package, unique, leaves)
        self.train_callers = kojo_dispatch.activate(
            train, leaves, package, scope, rows, owners, prefixes, index, incoming, frozen,
            old, previous, resolver, unique, self.reasons, original, absent_colors=self.absent_colors)
        kojo_events.plain(self.train_callers, leaves, package, scope, original, owners, prefixes,
                          index, incoming, frozen, unique, self.retained)
        self.command_sites = set(self.train_callers)
        if kojo_dispatch.TRAIN in leaves:
            # These are direct CALLs in a body, not COMMAND entry points.
            # Keep each author's own guard, effects, branch order and result.
            for key, unit in tuple(incoming.items()):
                if (key in self.retained or key in self.command_sites or kojo_dispatch._root(index[key])
                        or not any(op.kind=='call' and type(op.value) is Call and not op.value.args
                                   and op.value.name in ('train_message','message_equip_com11','message_equip_com12')
                                   for op in unit.ops)):
                    continue
                revised, = kojo_finish.project_calls((unit,), {}, self.retained, train=True)
                incoming[key] = revised
                path = index[key]['path']
                raw, units = frozen[path]
                frozen[path] = raw, tuple(revised if u.name == key else u for u in units)
        # Compile public message routines once. All authors call the same native units.
        messages = kojo_finish.services(rows, self.new, old, scope, project_in,
                                        dict(build.profile.aliases), package, leaves) if self.baseline else {}
        if event_ports.keys() & (messages.keys() | leaves.keys() | incoming.keys()):
            raise Invalid('event-port-overlap')
        messages.update(event_ports)
        if status_ports.keys() & (messages.keys() | leaves.keys() | incoming.keys()):
            raise Invalid('status-port-overlap')
        messages.update(status_ports)
        if counter_ports.keys() & (messages.keys() | leaves.keys() | incoming.keys()):
            raise Invalid('counter-port-overlap')
        messages.update(counter_ports)
        leaves.update(messages)
        extensions = {k: incoming.get(k) for k in helpers}
        known = (kc.certified_methods(build, package) | {k: u for k, (_, u) in old.items()}
                 | same_leaves | incoming)
        known.update({k: u for k, (_, _, u) in leaves.items()})
        if rel_ports.keys() & known.keys():
            raise ValueError('Relation port overlaps candidate')
        known.update(rel_ports)
        if touch:
            kojo_touch.mob_view(self.old, self.new, build.symbols, package, unique, known)
        if self.baseline:
            kojo_dialect.installed(self.new, scope, old, package, unique, declarations, owners, previous, known, incoming)
        if self.baseline:
            v22t.events(field_a, incoming)
        field_a.attach(incoming, known, package, leaves, status_ports | a2_ports)
        targets = {k: (99999, v.source_name) for k, v in known.items()}
        self.budget -= sum(kojo_private.estimate(_size, u, targets, known, package) + 350
                           for u in rel_ports.values())
        changed = {r['name'].casefold() for r in rows if r['status'] != 'same' and r['actor'] is not None}
        changed.difference_update(k for k, reason in self.reasons.items() if reason == 'unchanged-ir')
        changed.update(r['name'].casefold() for r in previous.values()
                       if r['actor'] is not None and r['status'] in ('removed', 'ambiguous'))
        changed.update(leaves)
        changed.update(self.private_helpers)
        if self.baseline:
            changed.update(promoted)
        changed.update(self.command_sites)  # include proven same / unchanged-ir wrappers
        self.old_color_helpers = set()
        unchanged = {}
        # Helpers need not have an author registration of their own.
        for r in rows:
            name = r['name'].casefold()
            if name in changed or name not in old:
                continue
            unit = old[name][1]
            dynamic = [o for o in unit.ops if 'form' in o.kind and ('call' in o.kind or o.kind.startswith('try'))]
            color_only = (dynamic and self.baseline and r['status']=='same' and r['kind']=='auxiliary'
                          and not r['conflict'] and all(kojo_finish.default_color(op) for op in dynamic)
                          and (old[name][0],unit.header.line)==(r['old_path'],r['old_line']))
            if dynamic and not color_only:
                changed.add(name)
            else:
                unchanged[name] = {c.name for op in unit.ops for c in calls(op.value)}
                if color_only:
                    self.old_color_helpers.add(name)
        if shared:
            proofs = _explicit_shared_edges(rows, ((kc._book(index.get(key)), unit)
                                                   for key, unit in incoming.items()))
            for consumer, name in proofs:
                if name in kojo_common._FAIRY_METHODS and consumer in shared and name in index:
                    shared[consumer, name] = index[name]
            fair_grants = fair_grants - kojo_common._FAIRY_METHODS.keys()

        def owns(row, deps, needs):
            visible = kc.book_dependencies(deps, unchanged, changed)
            visible = fair.local_edges(row, deps, visible, fair_grants)
            if self.baseline:
                visible = b1.ownership(row, deps, visible, declarations, incoming)
                visible = b4.fixed_colors(row, deps, visible, declarations, known, unique, package)
            return kojo_common.same_book(row, deps, visible, declarations, shared)

        colors = {}
        edges = kojo_common.edges(leaves)
        kojo_dialect.connect(edges, changed)
        field_a.connect(edges, changed)
        a2.connect(edges)
        # New private services are optional, but every call in a selected service
        # is mandatory. Keep incoming edges to a rejected provider so _closure
        # rejects the whole dependent bundle, including a numbered TRY table.
        ports = event_ports.keys() | status_ports.keys() | counter_ports.keys()
        kojo_finish.connect({k: v for k, v in messages.items() if k not in ports},
                            edges, known, package, leaves)
        for key in sorted(ports):
            unit = messages[key][2]
            edges[key].intersection_update(leaves)
            for op in unit.ops:
                for edge in calls(op.value):
                    target = known.get(edge.name)
                    if (edge is op.value and not package.opaque and not package.labels[edge.name]
                            and _optional_miss(unit, op, known, unique)):
                        self.optional_misses.add((key, op.at.line, edge.name))
                        continue
                    try:
                        kc.checked_edge(op, edge, target, package)
                    except Invalid as exc:
                        reason = str(exc)
                        if reason == 'arity':
                            reason += f':{len(edge.args)}>{len(target.params)}'
                        self.unresolved[key].add((op.at.line, reason, edge.name))
                        self.failures.setdefault(key, (op.at.line, edge.name))
                        self.reasons[key] = reason
                        edges.pop(key, None)
                    else:
                        if (key in counter_ports and key in edges and edge.name in changed
                                and not v22g.installed(key, edge, target, old, package, incoming, leaves, sources)):
                            edges[key].add(edge.name)
        if self.baseline:
            v22f.connect(edges)
            v22w.connect(edges)
        if kojo_dispatch.TRAIN in edges:
            # Installed v17 ports were verified in prepare; never charge or
            # replace their bodies. All overlay dependencies stay in closure.
            needed = edges[kojo_dispatch.TRAIN]
            if needed - leaves.keys() != kojo_dispatch.PORTS.keys() or changed.intersection(kojo_dispatch.PORTS):
                raise ValueError('Unexpected 4.981 training port')
            edges[kojo_dispatch.TRAIN] = needed & leaves.keys()
        cost = {k: kojo_private.estimate(_size, v[2], targets, known, package) + 350
                for k, v in leaves.items() if k not in ports or k in edges}
        for k in field_a.linked:
            cost[k] += len(json.dumps(_encode(known[k].private, targets, 'kojo'),
                                      ensure_ascii=False, separators=(',', ':')).encode())
        for key, u in incoming.items():
            r = index[key]
            try:
                targets_for_calls = kojo_functions.known_for(u, frozen[r['path']][0], known, face_proof)
                empty_color = None
                if key in self.train_callers:
                    selector, color, _, _ = self.train_callers[key]
                    target = targets_for_calls.get(color)
                    if (target and not target.prefix_calls and kojo_palette._empty(target)
                            and selector == resolver[r['actor'], r['author']]):
                        empty_color = color
                deps = _dependencies(u, targets_for_calls, package, extensions, self.failures,
                                     self.previous_edges, empty_color=empty_color,
                                     c_sites=(self.finish_c,r) if self.finish_c else None, counter_keys=counter_keys,
                                     declared=unique, optional=self.optional_misses)
                if self.finish_c and not deps.isdisjoint(self.finish_c.ports):
                    deps.update(self.finish_c.required(deps,targets_for_calls,package))
                if touch and deps.intersection(('print_strw','print_strl','j98_print_str')):
                    kojo_touch.check_output(u)
                if not deps.isdisjoint(party_searches):
                    kojo_use.check_searches(u, party_searches)
                if kojo_local.KEY in deps and kojo_local.KEY in extensions:
                    kojo_local.check_calls(u)
                if key in b1_colors:
                    deps = b1.palette(deps, b1_colors[key])
                needs = _through_unchanged(deps, unchanged, changed)
                field_a.require_writers(u, needs)
                if key in field_a.wife:
                    fair.require_producers(key, needs, field_a.wife)
                if fairies and kc._book(r) in fair.BOOKS.values():
                    fair.require_producers(key, needs, wife_users)
                owner = resolver[r['actor'], r['author']]
                prefix = prefixes.get(owner)
                if prefix is None or not has_route(owner):
                    raise Invalid('selector-prefix-or-route')
                if r['kind'] == 'event' and not kojo_slots.event_route(
                        r, owners[r['actor'], r['author']], prefix, package.labels, unique):
                    raise Invalid('selector-namespace')
                if owner not in old or owner in updated_selectors:
                    needs.add(owner)
                if self.character_tables and key == kojo_characters.REG:
                    needs.update(kojo_characters.HOOKS)
                if key == kojo_author.REG and key in self.conditional:
                    needs.add(kojo_author.HOOK)
                # A color caller must bring its own revised handler. The actual
                # character is still resolved at run time by the native TRY.
                if deps.intersection(('set_kojo_color', 'chara_text', kojo_dispatch.TRAIN, 'kfa_img_talk', 'kfa_speak', 'kfa_doll')):
                    if not isinstance(prefix, str):
                        owner_row = owners[r['actor'], r['author']]
                        child_prefix = a4.color_prefix(r, u, prefix, owner_row, known) if self.baseline else None
                        if child_prefix is not None:
                            prefix = child_prefix
                        elif self.baseline and any(m.conditional(r, owner_row, known[owner], prefix, unique, package)
                                                   for m in (b4, v22h, v22p)):
                            prefix = prefix[0]
                    if not isinstance(prefix, str):
                        # event_route has already excluded the alternate event. The
                        # actual palette still certifies *all* registration exits.
                        if (not self.finish_c or (r['path'],r['line']) not in self.finish_c.jobs
                                or r['kind']!='event' or owner not in self.conditional
                                or kojo_slots.conditional_prefixes(owners[r['actor'],r['author']],known[owner]) != prefix):
                            raise Invalid('unproven-color-namespace')
                        prefix = prefix[0]
                    handler = f"m_kojo{prefix}_color_k{r['actor']}"
                    paint = known.get(handler)
                    optional_miss = self.absent_colors.get(key) == handler and paint is None
                    if not optional_miss and handler != empty_color and (not paint or paint.issues or paint.empty_candidate or not paint.ops
                            or all(op.kind in ('return', 'placeholder', 'fallthrough') for op in paint.ops)):
                        raise Invalid('unproven-color-handler')
                    if handler in changed:
                        needs.add(handler)
                    if not optional_miss:
                        colors[key] = (owner, handler)
                if not owns(r, deps, needs):
                    raise Invalid('foreign-helper')
                absent = needs - incoming.keys() - leaves.keys()
                if absent:
                    self.unresolved[key].update((u.header.line,'blocked-dependency',dep) for dep in absent)
                    self.failures[key] = (u.header.line, min(absent))
                    raise Invalid('blocked-dependency')
                new_size = kojo_private.estimate(_size, u, targets, targets_for_calls, package)
                # An isolated comparison can omit a dependency used only by the
                # discarded body. Charge full cost instead of claiming any saving.
                prior = 0
                # Retained bodies are already included in the measured previous pack.
                if key in old and key not in self.retained:
                    try:
                        prior = kojo_private.estimate(_size, old[key][1], targets, old, package, prior=True)
                    except KeyError:
                        prior = 0
            except (Invalid, KeyError, ValueError, RecursionError) as exc:
                self.reasons[key] = str(exc) if isinstance(exc, Invalid) else 'operand-contract'
                continue
            edges[key] = needs
            cost[key] = max(0, new_size - prior) + (0 if prior else 350)

        # Install only event-rooted chains. A wrapper, its selected body and
        # a new author's registration are one indivisible reachability unit.
        # A retained wrapper still reaches a changed leaf via the same exact label.
        # Each unchanged dispatcher entry owns a bundle. Its callees do not
        # own one another: sharing a helper must not join unrelated events.
        wrapper_roots = {}
        for r in active:
            name = r['name'].casefold()
            if r['implemented'] and name in unchanged and has_route(name):
                dependencies = _through_unchanged(unchanged[name], unchanged, changed)
                if (dependencies and all(dep in edges for dep in dependencies)
                        and (dependencies <= self.retained or owns(r, unchanged[name], dependencies))):
                    wrapper_roots[name] = dependencies
        projected_selectors = {v.name for _, v in projection.registrations.values()}
        # Never install the changed registration without an event-rooted chain.
        if kojo_author.REG in self.conditional:
            projected_selectors.add(kojo_author.REG)
        roots = {k: {k} for k in incoming if k in edges and k not in projected_selectors
                 and (k in updated_selectors or k not in helpers and index[k]['implemented'] and has_route(k))}
        if self.character_tables:
            for key in kojo_characters.HOOKS | {kojo_characters.REG}:
                roots.pop(key, None)
        self.participants = kojo_finish.participant_roots(
            active, old, previous, resolver, prefixes, has_route, incoming, edges) if self.baseline else {}
        for name in self.participants:
            if index[name]['implemented'] and index[name]['kind']=='event':
                roots[name]={name}
        roots.update(wrapper_roots)
        b1.restrict(roots, self, incoming, old)
        self.assistant_sites = {}
        if self.baseline:
            b3.restrict(roots, self.train_callers)
            c3.require_reset(roots, edges, self.retained)
            self.assistant_sites = b4.assistants(roots, incoming, index, old, edges, self.retained)
            self.p22_sites = v22p.roots(roots, self, incoming, index, old, edges, known)
            v22f.roots(roots, edges)
        # Retained entries still pass every signature, dependency and binding
        # check. They get first choice of space; no prior program is spliced in.
        def priority(key):
            required = roots[key]
            return (required.isdisjoint(self.retained), sum(cost[d] for d in required), key)

        count = len(rel_ports) + sum(len(g) for g in build.files.values())
        # Complete non-color chains first. A speculative color caller must
        # never prevent the installation of a previously admitted author.
        palette = None
        palette_error = None
        if 'kojo_active_info' in leaves:
            try:
                palette = kojo_palette.Palette(
                    build, package, rows, previous,
                    {who: k for who, k in resolver.items() if prefixes.get(k) is not None},
                    incoming, edges, frozen, _prefix)
            except Invalid as exc:
                palette_error = str(exc)

        def ordered_roots():
            for root in sorted(roots, key=priority):
                yield root, False
            for root in delayed:
                yield root, True

        delayed = []
        requests = {}
        for k, deferred in ordered_roots():
            bundle = set()
            for member in sorted(roots[k]):
                missing = set()
                required = _closure(member, edges, self.selected, missing=missing)
                if required is None:
                    line=index[k]['line'] if k in index else 0
                    self.unresolved[k].update((line,'blocked-closure',dep) for dep in missing)
                    self.failures[k] = (line, min(missing))
                    self.reasons[k] = 'blocked-closure'
                    break
                bundle.update(required)
            else:
                if 'kojo_active_info' in bundle and not deferred:
                    delayed.append(k)
                    continue
                if deferred:
                    if not palette:
                        self.reasons[k] = palette_error or 'palette-unavailable'
                        continue
                    active = frozenset((palette.incoming.keys() & self.selected) | (palette.incoming.keys() & bundle))
                    if active not in requests:
                        try:
                            requests[active] = palette.required(active)
                        except Invalid as exc:
                            requests[active] = str(exc)
                    required_paints = requests[active]
                    if isinstance(required_paints, str):
                        self.reasons[k] = required_paints
                        continue
                    # The handler must itself satisfy the ordinary same-book closure;
                    # it may depend on its own active selector, never install another.
                    blocked = None
                    for paint in sorted(required_paints - self.selected):
                        extra = _closure(paint, edges, self.selected)
                        if extra is None or not (extra & palette.registrations) <= active:
                            blocked = paint
                            break
                        bundle.update(extra)
                    if blocked:
                        self.reasons[k] = 'palette-open-dependency:' + blocked
                        continue
                size = sum(cost[n] for n in bundle if n not in self.retained)
                added = sum(n not in old for n in bundle)
                if size > self.budget or count + added > self.unit_limit:
                    self.reasons[k] = 'packet-capacity'
                    continue
                self.selected.update(bundle)
                self.budget -= size
                count += added
        for key, error in self.trace.errors.items():
            self.reasons[key] = error['code']
            self.failures[key] = (error['line'], error.get('target', ''))
        for key, required in self.trace.blocked.items():
            self.reasons.setdefault(key, 'blocked-dependency')
            self.failures.setdefault(key, min(required))
            self.unresolved[key].update((line, 'blocked-dependency', dep) for line, dep in required)

        # Diagnostic graph only: preserve all unselected edges, including
        # second and subsequent blockers that first-failure reporting hides.
        for caller, deps in edges.items():
            if caller not in self.selected:
                self.unresolved[caller].update((0,'requires',dep) for dep in deps-self.selected)
        for caller, (line, target) in self.failures.items():
            if caller not in self.selected and not self.unresolved.get(caller):
                self.unresolved[caller].add((line,self.reasons.get(caller,'unresolved'),target))
        self._collect_diagnostics(rows, unchanged, incoming)
        if not self.selected:
            counts = Counter(self.reasons.values()).most_common(8)
            raise ValueError(f'No complete kojo entry chains; roots={len(roots)}, rejected={counts}')
        self.command_sites.intersection_update(self.selected)
        if self.command_sites:
            extra = kojo_dispatch.finalize(leaves, self.command_sites, scope, targets, _size)
            if extra > self.budget:
                raise Invalid('command-table-capacity')
            self.budget -= extra
        self.owners = {k: resolver[index[k]['actor'], index[k]['author']] for k in self.selected if k in index}
        self.old_color_helpers.intersection_update(c.name for k in self.selected & incoming.keys()
                                                   for op in incoming[k].ops for c in calls(op.value))
        self.family_state = bool(self.selected & family_users)
        self.same_bridges = kojo_binding.bridges(
            declarations, owners, old, previous, unchanged, self.owners)
        self.color_pairs = {colors[k] for k in self.selected if k in colors}
        self.palette = palette if "kojo_active_info" in self.selected else None
        build = kojo_producers.stage(self, build, package, sources, scope, paint_grants,
                                     leaves, known, targets, _size, count)
        field_a.freeze(self.selected, leaves, index, frozen)
        kojo_common.freeze(self.selected, leaves, index, frozen)
        for k in self.selected - old.keys():
            if known[k].method:
                (package.strings if known[k].returns == 'str' else package.integer).add(k)
        merged = self._merge(build, package, sources, old, frozen, index)
        if self.baseline:
            merged = v22p.install(merged, self.selected, package, self.p22_sites)
        if self.finish_c:
            merged = self.finish_c.install(merged,sources,package,self.provenance)
        if fairies:
            merged = fair.add_ports(merged, sources, package, self.provenance, fairies)
        if relations:
            merged = kojo_touch.install(merged, sources, package, self.new, self.provenance, touch)
            merged = kojo_relations.install(merged, sources, package, self.new, self.provenance, relations)
        if fairies:
            if 'tf_native_leader' in self.selected:
                writer_scope = replace(writer_scope, methods=frozenset(writer_scope.methods) | {'tf_native_leader'})
            merged = fair.install(merged, sources, self.selected, writer_scope)
        if self.character_tables:
            merged = kojo_characters.install(merged, package, sources, self.new, self.provenance)
        # SEND may have been re-lowered by the encounter projection.
        if any(k.endswith('_danmaku') for k in self.selected):
            kojo_battle.finish(merged.files, kojo_dispatch._SEND)
        # Append declarations only after the last executable source has its stable index.
        merged = kojo_support.install(merged, self.selected, sources)
        merged = kojo_producers.install(merged, self.selected, sources, self.new)
        merged = kojo_relations.append(merged, sources, rel_decl) if relations else merged
        self.fairies = fairies is not None
        if fairies:
            merged = fair.append(merged, sources, fair_decl)
        if touch:
            merged = kojo_touch.append(merged, sources, touch[1])
        merged = field_a.install(merged, sources, self.selected, shared_log=self.finish_c is not None,
                                 family=self.family_state)
        if self.finish_c:
            merged = self.finish_c.append(merged,sources)
        self.message_services = messages.keys() & self.selected
        if self.message_services:
            merged = kojo_finish.install(merged, sources)
        if self.baseline:
            merged = ext22.append(merged, sources, self.extension_header, self.selected)
        scopes, public_actor_nos, shared_edges = _build_w3_metadata(
            merged, rows, previous, shared, self.provenance)
        return replace(merged, scopes=scopes, public_actor_nos=public_actor_nos,
                       shared_edges=shared_edges)

    def _merge(self, build, package, sources, old, frozen, index):
        files = dict(build.files)
        if kojo_dispatch.TRAIN in self.selected:
            kojo_dispatch.hook(files)
        inert = dict(build.inert)
        manifest = list(build.manifest)
        positions = {s.path: i for i, s in enumerate(manifest)}
        groups = dict(build.method_groups)
        extras, removed = defaultdict(set), defaultdict(set)
        for key in self.selected:
            extras[index[key]['path']].add(key)
            if key in old:
                removed[old[key][0]].add(key)
            else:
                package.labels[key] += 1
        for path, names in removed.items():
            group = files[path]
            keep = {u.name for u in group} - names
            projected = _view(sources[path], group, keep) if keep else b'\n' * sources[path].count(b'\n')
            sources[path] = projected
            pos = positions[path]
            manifest[pos] = replace(manifest[pos], digest=sha256(projected).hexdigest(),
                                    encoding='utf-8-sig' if projected.startswith(b'\xef\xbb\xbf') else 'utf-8')
            files[path] = tuple(u for u in group if u.name in keep)
            if not files[path]:
                reason = inert_reason(projected)
                if not reason:
                    raise ValueError('Nonempty source after projection')
                inert[path] = reason
            for name, sites in list(groups.items()):
                if any(p == path for p, _ in sites):
                    groups[name] = tuple((p, i if p != path else files[p].index(group[i])) for p, i in sites)
        for i, (path, names) in enumerate(sorted(extras.items())):
            raw, group = frozen[path]
            projected = _view(raw, group, names)
            name = path if path == kfa.SCRIPT else f'zz-kojo-delta/{i:05d}.erb'
            if name in sources or name <= manifest[-1].path:
                raise ValueError('Overlay source collision')
            sources[name] = projected
            self.provenance[name] = path
            manifest.append(Source(name, sha256(projected).hexdigest(),
                                   'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'))
            files[name] = tuple(u for u in group if u.name in names)
            if len(files[name]) != len(names):
                raise ValueError('Non-unique overlay source')
        merged = replace(build, files=files, manifest=tuple(manifest), inert=inert, method_groups=groups,
                       engine_order=build.engine_order + tuple(self.provenance))
        return merged


def _bound_chains(files, owners, bridges=None, participants=None):
    """Static potential only: selector and entry must have the same outside dispatcher."""
    by_name = {u.name: u for group in files.values() for u in group}
    routed, chains = set(), set()
    for path, units in files.items():
        if PERSONAL in path.split('/') or path.startswith('zz-kojo-delta/'):
            continue
        for unit in units:
            direct, _ = _dispatch({path: (unit,)}, linked=True)
            if not direct:
                continue
            routed.update(direct)
            reachable = set(direct)
            if participants:
                reachable.update(kojo_finish.bound_participants(direct, by_name, participants))
            pending = list(reachable)
            while pending:
                key = pending.pop()
                if owners.get(key) in direct:
                    chains.add(key)
                if key not in by_name:
                    continue
                for op in by_name[key].ops:
                    for call in calls(op.value):
                        if call.name not in reachable and (call.name.startswith('m_kojo_') or call.name in owners):
                            reachable.add(call.name)
                            pending.append(call.name)
    if bridges:
        chains.update(kojo_binding.through_same(by_name, owners, chains, bridges))
    return routed, chains


def candidate_result(rows, *, contract_ok, build_ok, diagnostics=(), base=None, checks=None):
    """One pass over actual coverage. Only the build owner supplies verified checks;
    a bound event is not evidence of execution, a signed difference or source closure.
    """
    checks = checks or {}
    total = coverage = skips = None
    events = Counter()
    routed = chain = None
    if rows is not None:
        total = coverage = routed = chain = 0
        for row in rows:
            bound = row['chain'] in (True, 'True')
            routed += row['routed'] in (True, 'True')
            chain += bound
            if (row['kind'] == 'event' and row['status'] in ('added', 'changed')
                    and row['output'] in (True, 'True')):
                total += 1
                if bound:
                    coverage += 1
                    events[row['status']] += 1
        skips = total - coverage
    added = coverage - base if base is not None and coverage is not None else None
    counts = {key: checks.get(key) for key in ('unresolved_text', 'unsigned_differences', 'semantic_errors',
              'missing', 'tier2_pending', 'unselected_author', 'native_silent', 'not_triggered')}
    syntax = checks.get('syntax_validation', 'indeterminate')
    publishable = (contract_ok is True and build_ok is True and syntax == 'passed' and skips == 0
                   and not any(d['severity'] == 'error' for d in diagnostics)
                   and all(counts[k] == 0 for k in ('unresolved_text', 'unsigned_differences', 'semantic_errors', 'missing')))
    phase_a = publishable and checks.get('phase_a_passed') is True
    return dict(base=base, added=added, coverage=coverage, total=total, skips=skips,
                events=dict(events) if rows is not None else None, routed=routed, chain=chain,
                diagnostics=list(diagnostics), contract_ok=contract_ok, syntax_validation=syntax,
                build_ok=build_ok, publishable=publishable, phase_a_passed=phase_a,
                complete=phase_a and counts['tier2_pending'] == 0, **counts)


def inspect_candidate(directory):
    """Read a historical candidate without issuing a receipt or trusting its complete bit."""
    directory = Path(directory)
    summary = json.loads(directory.with_name(directory.name + '-汇总.json').read_bytes())
    with (directory / 'coverage.csv').open(encoding='utf-8-sig', newline='') as stream:
        result = candidate_result(csv.DictReader(stream), contract_ok=summary.get('contract_ok'),
                                  build_ok=summary.get('contract_ok'), base=summary.get('base'))
    with directory.with_name(directory.name + '-跳过.csv').open(encoding='utf-8-sig', newline='') as stream:
        skips = sum(1 for _ in csv.DictReader(stream))
    if skips != result['skips'] or any(summary.get(k) != result[k] for k in ('total', 'coverage', 'added', 'skips')):
        raise ValueError('Candidate coverage does not match the original summary and skips')
    return result


PUBLIC_ACTOR = 0xffffffff


def _route_identity(row):
    """Return only an explicitly supplied route tuple; never infer it from a name."""
    for key in ('route', 'event_route', 'route_key'):
        if row.get(key) is not None:
            value = row[key]
            return tuple(value) if isinstance(value, list) else value
    fields_ = ('eventClass', 'eventKey', 'variant')
    if all(row.get(key) is not None for key in fields_):
        return tuple(row[key] for key in fields_)
    return None


def _candidate_name_unique(row, rows):
    """Allow same-book routed events only; a cross-book duplicate never wins by count."""
    book = kc._book(row)
    matches = [other for other in rows if other.get('name', '').casefold() == row['name'].casefold()]
    if not book or any(kc._book(other) != book for other in matches):
        return False
    if len(matches) == 1:
        return True
    if any(other.get('kind') != 'event' for other in matches):
        return False
    routes = [_route_identity(other) for other in matches]
    return all(route is not None for route in routes) and len(set(routes)) == len(routes)


def _explicit_shared_edges(rows, scoped_units=()):
    """Pin the three books, then require typed evidence for each extra helper."""
    from .terms import Method, is_text
    names = Counter(row.get('name', '').casefold() for row in rows)
    helper = next((row for row in rows if row.get('name', '').casefold() == kojo_common._TF), None)
    if (not helper or names[kojo_common._TF] != 1 or helper.get('kind') != 'auxiliary'
            or helper.get('actor') != 5 or helper.get('status') != 'added' or helper.get('conflict')
            or helper.get('raw_hash') != kojo_common._HELPER
            or helper.get('author') != '幻想乡最完美的三妖精' or not kc._book(helper)):
        return {}
    books = {}
    for actor, digest_ in kojo_common._REGISTERS.items():
        key = f'm_kojo_k{actor}_1'
        matches = [row for row in rows if row.get('name', '').casefold() == key]
        if (len(matches) != 1 or names[key] != 1 or matches[0].get('kind') != 'resolver'
                or matches[0].get('status') != 'added' or matches[0].get('conflict')
                or matches[0].get('actor') != actor or matches[0].get('author') != helper['author']
                or matches[0].get('raw_hash') != digest_ or not kc._book(matches[0])):
            return {}
        books[actor] = kc._book(matches[0])
    if books[5] != kc._book(helper):
        return {}
    edges = {(books[actor], kojo_common._TF): books[5] for actor in (6, 7)}
    if books != fair.BOOKS:
        return edges
    providers, consumers = defaultdict(list), defaultdict(set)
    for book, unit in scoped_units:
        if unit.name in kojo_common._FAIRY_METHODS:
            providers[unit.name].append((book, unit))
        if book not in (books[6], books[7]) or unit.issues:
            continue
        for op in unit.ops:
            for call in calls(op.value):
                if (type(call) is Method and call.name in kojo_common._FAIRY_METHODS
                        and len(call.args) == len(kojo_common._FAIRY_METHODS[call.name][1])
                        and all(a is not None and not is_text(a) for a in call.args)):
                    consumers[call.name].add(book)
    for name, (digest_, params) in kojo_common._FAIRY_METHODS.items():
        if names[name] != 1 or len(providers[name]) != 1:
            continue
        row = next(r for r in rows if r['name'].casefold() == name)
        book, unit = providers[name][0]
        if (row.get('kind') != 'auxiliary' or row.get('status') != 'added' or row.get('conflict')
                or row.get('raw_hash') != digest_ or kc._book(row) != books[5] or book != books[5]
                or unit.issues or not unit.method or unit.returns != 'int' or unit.empty_candidate
                or tuple(p.dest.bank for p in unit.params) != params
                or any(p.default is None or is_text(p.dest) for p in unit.params)
                or not any(op.kind == 'return-method' and op.value is not None for op in unit.ops)
                or any(op.kind in ('placeholder', 'fallthrough') for op in unit.ops)):
            continue
        for consumer in consumers[name]:
            edges[consumer, name] = book
    return edges


def _build_w3_metadata(build, rows, previous, shared, provenance=None):
    prefix = (BASE / PERSONAL).as_posix() + '/'
    provenance = provenance or {}
    records = list(rows) + list(previous.values())

    def logical_book(row):
        path = row.get('old_path') or row.get('path')
        if not path:
            return None
        return kc._book({**row, 'path': path})

    def public_scope(row):
        if row.get('actor') == PUBLIC_ACTOR or (row.get('kind') == 'public' and row.get('actor') is None):
            return ('public', PUBLIC_ACTOR)
        return None

    def fallback_scope(path):
        normalized = path.replace('\\', '/')
        return ('public', PUBLIC_ACTOR) if not normalized.startswith(prefix) else ('unscoped', normalized)

    by_loc = {(r.get('path'), int(r['line'])): r for r in records if r.get('path') and r.get('line')}
    path_scopes = {}
    for row in records:
        path = row.get('path')
        if not path:
            continue
        scope = public_scope(row) or logical_book(row) or fallback_scope(path)
        path_scopes.setdefault(path, scope)
        canonical = row.get('old_path')
        if canonical:
            path_scopes.setdefault(canonical, scope)
    scopes, public_actor_nos = {}, {}
    for path, group in build.files.items():
        source_path = provenance.get(path, path)
        fallback = path_scopes.get(source_path, fallback_scope(source_path))
        for slot, unit in enumerate(group):
            scope = path_scopes.get(source_path, fallback)
            row = by_loc.get((source_path, unit.header.line)) or by_loc.get((path, unit.header.line))
            if row:
                scope = public_scope(row) or logical_book(row) or fallback_scope(source_path)
            scopes[path, slot] = scope
            if scope == ('public', PUBLIC_ACTOR):
                public_actor_nos[path, slot] = PUBLIC_ACTOR
    shared_edges = {}
    for key, owner in shared.items():
        consumer, name = key if len(key) == 2 else (key, kojo_common._TF)
        owner_book = logical_book(owner)
        consumer_row = next((row for row in records if kc._book(row) == consumer), None)
        consumer_book = logical_book(consumer_row) if consumer_row else consumer
        if consumer_book and owner_book and owner['name'].casefold() == name:
            shared_edges[(consumer_book, name)] = owner_book
    return scopes, public_actor_nos, shared_edges


@dataclass
class FullInventory:
    manifest: tuple
    units: list
    blocked: list
    owners: dict
    events: dict
    gaps: dict
    source_ranges: dict
    retained: dict
    linked: bool
    ordered_winners: dict | None = None
    verified_sites: frozenset = frozenset()
    original_intervals: tuple = ()
    unsigned_events: frozenset = frozenset()
    symbols: object | None = None
    # W3 identity/evidence maps retain the real directory boundary and public actor proof.
    scopes: dict | None = None
    public_actor_nos: dict | None = None
    shared_edges: dict = field(default_factory=dict)
    xml_pages: dict = field(default_factory=dict)
    table_pages: dict = field(default_factory=dict)
    scene_order: tuple = ()
    frozen_targets: dict = field(default_factory=dict)
    counter_arm: CounterArm | None = None

    def get_owner(self, block):
        src, unit, _ = self.units[block-1]
        if unit.name in ('system_title', 'system_loadend'):
            return ('system', unit.name)
        return self.owners.get((src.path, unit.header.line), (None, src.path))


def full_inventory(root, build, profile, ledger, gaps, events, report):
    """Preserve every source, including failed declarations and unselected books.

    If global declaration binding fails, file-local compilation is measurement
    only. No resulting graph may be passed off as a linked native candidate.
    """
    from .batch import Build, game_inputs
    from .kojo_delta import read_tree, OUTPUT, unsigned_default
    from .symbols import Symbols
    from tools.authoring.validation import analyze, DiagnosticReport
    paths = game_inputs(root)
    if build is None:
        manifest = []
        for path in paths:
            data = path.read_bytes()
            manifest.append(Source(path.relative_to(root).as_posix(), sha256(data).hexdigest(),
                                   'utf-8-sig' if data.startswith(b'\xef\xbb\xbf') else 'utf-8'))
        manifest = tuple(manifest)
    else:
        manifest = build.manifest
    digests = {s.path: s.digest for s in manifest}
    if {p.relative_to(root).as_posix() for p in paths} != digests.keys():
        raise ValueError('WRITE_CONFLICT: source tree changed during inventory')
    original = defaultdict(list)
    for r in ledger:
        if r['coverage_kind'] in ('ORIGINAL_AUTHOR', 'ORIGINAL_DISPATCH', 'RETAIN_DYNAMIC'):
            original[r['source_path']].append(r)
        if digests.get(r['source_path']) != r['source_sha256']:
            raise ValueError(f"W1 source drift: {r['function_id']} {r['source_path']}")
    books, meta = read_tree(root)
    selected_counter = counter_arm(books, digests, build.inactive_paths | set(build.inert)) if build else None
    owners, event_keys, blocked = {}, {}, []
    unsigned_events = set()
    scopes, public_actor_nos = {}, {}
    shared_rows = [dict(f, status='added', book_type=book.category)
                   for book in books if book.active for f in book.functions]
    for book in books:
        for f in book.functions:
            loc = f['path'], f['line']
            if book.directory:
                owners[loc] = (book.actor, book.author)
                scopes[loc] = (book.actor, book.author, tuple(book.directory.split('/')))
            elif book.actor is None and not book.directory:
                scopes[loc] = ('public', PUBLIC_ACTOR)
                public_actor_nos[loc] = PUBLIC_ACTOR
            else:
                scopes[loc] = ('unassigned', book.directory)
            if f['kind'] == 'event' and not f['conflict'] and book.active:
                event_keys[loc] = ('kojo', book.actor, book.author, 'event', f['key'], '')
                if unsigned_default(book):
                    unsigned_events.add((loc, event_keys[loc]))
    del books
    for path in meta['unnumbered']:
        blocked.append((path, 1, 'unassigned author'))
    for row in events:
        loc = row['路径相对4.981'], int(row['首行'])
        event_keys[loc] = ('kojo', int(row['角色']), row['作者'], 'event', row['入口'], '')
        book = kc._book(dict(path=loc[0], actor=int(row['角色']), author=row['作者']))
        if book:
            scopes.setdefault(loc, book)
    if build is None:
        from .batch import scan_game_symbols
        def read(src):
            raw = (root / src.path).read_bytes()
            if sha256(raw).hexdigest() != src.digest:
                raise ValueError('WRITE_CONFLICT: ' + src.path)
            return raw
        try:
            symbols, _ = scan_game_symbols(manifest, read, profile)
        except ValueError as exc:
            # Fall back only for measurement. Keep the entire original error.
            if str(exc).startswith('WRITE_CONFLICT:'):
                raise
            blocked.append(('<declarations>', 1, str(exc)))
            symbols = Symbols(native=True, system_no_target=profile.system_no_target, compati_rand=profile.compati_rand,
                              engine_ordered=True)
            symbols.macro_names = set()
            for ordinal, src in sorted(enumerate(manifest), key=lambda pair: pair[1].path.upper() != 'CSV/_RENAME.CSV'):
                if src.kind not in ('csv', 'erh'):
                    continue
                data = (root / src.path).read_bytes()
                try:
                    if src.kind == 'csv':
                        symbols.table(src.path, data, strict=True, unbound_train_names=src.path.upper() == 'CSV/TRAIN.CSV')
                    else:
                        symbols.header(src.path, data, strict=True, source=ordinal)
                except ValueError as exc:
                    blocked.append((src.path, 1, str(exc)))
    # PA-1 must see every declaration at once. A per-file Build fabricates
    # missing required calls to other files, even when the targets are known.
    # Analysis of this inventory never upgrades it to a linked Build.
    if build is None:
        groups = {}
        for src in manifest:
            if src.kind not in ('erb', 'story'):
                continue
            data = (root / src.path).read_bytes()
            if sha256(data).hexdigest() != src.digest:
                raise ValueError('WRITE_CONFLICT: ' + src.path)
            try:
                groups[src.path] = lower(data, author=src.kind == 'story', aliases=dict(profile.aliases), symbols=symbols,
                                         source_path=src.path)
            except (ValueError, RecursionError) as exc:
                blocked.append((src.path, 1, str(exc)))
                groups[src.path] = ()
        diagnostics = analyze(Build(manifest, profile, groups, 0, symbols), DiagnosticReport())['diagnostics']
    else:
        groups = build.files
        diagnostics = report['diagnostics']
    problems = defaultdict(dict)
    # The original ERB keeps the diagnostic and the ordered IF chain. This
    # exemption belongs to full inventory only, never to editor validation.
    from .trace_sources import source_root
    historical = set()
    if (build is not None and profile.baseline == 'phase-a-game-4981' and
            Path(root).resolve() == source_root().resolve()):
        historical = {s.path for s in manifest if s.kind == 'erb' and s.path.startswith('ERB/')
                      and s.path.lower().endswith('.erb')}
    for d in diagnostics:
        if d['code'] == 'branch-shadowed' and d['path'] in historical:
            continue
        problems[d['path']].setdefault(d['line'], d['code'])
    del diagnostics
    from .binary_pack import _NATIVE_SITES, _NF_SITES, _TITLE_LOAD, _TITLE_CALL, _PHASE_SITES, _SHOP_MANAGE
    from .compiler import SHARP_SOURCE, SHARP_DIGEST, SHARP_SITES, Op
    from .compiler import (DENIED_SITES, K49_DENIED, K49_BOOK, K49_SOURCE, K49_DIGEST,
                           K49_PARENT, K49_PARENT_SHA, TIER_OWNERS)
    from .kojo_relink import SENDER, SENDER_SHA
    from .batch import frozen_arms, tier_targets
    frozen = frozen_arms(digests, events) if build is not None else {}
    pins = defaultdict(list)
    for name, (_, owner, path, digest, span) in _NATIVE_SITES.items():
        if name in SHARP_SITES or name in DENIED_SITES:
            continue  # Prove both released statements together from the bound unit below.
        token = (_TITLE_CALL if name == _TITLE_LOAD else 'CALL Real_Time_Save' if name == _SHOP_MANAGE else name.replace('.', ' ').upper()
                 if name in _PHASE_SITES else name.replace('-', '').upper())
        if name in _PHASE_SITES and name.startswith('begin.aftertrain'):
            token = 'BEGIN AFTERTRAIN'
        if name == 'shop.save':
            token = 'CALL Real_Time_Save(1001)'
        if name in ('load-character', 'load-character.mob', 'load-live'):
            token = {'load-character': 'LOADCHARA FILE', 'load-character.mob': 'LOADCHARA "TEMP_MOB"',
                     'load-live': 'LOADDATA 选择的存档位'}[name]
        pins[path].append((name, digest, ((owner, span),), token.encode('utf-8')))
    for name, (_, path, digest, sites, text, _) in _NF_SITES.items():
        pins[path].append((name, digest, sites, text.encode('utf-8')))
    verified_sites = set()
    inactive = build.inactive_paths | set(build.inert) if build is not None else set()
    source_ranges, units, retained = {}, [], {}
    pending = defaultdict(list)
    for (name, start), entries in gaps.items():
        pending[name].append((start, max(end for end, _, _ in entries)))
    personal_prefix = (BASE / PERSONAL).as_posix() + '/'
    for src in manifest:
        if src.kind not in ('erb', 'story'):
            continue
        data = (root / src.path).read_bytes()
        if sha256(data).hexdigest() != src.digest:
            raise ValueError('WRITE_CONFLICT: ' + src.path)
        # Union by physical source line, not by caller, label or identical text.
        lines = data.splitlines(keepends=True)
        starts = [0]
        for line in lines:
            starts.append(starts[-1]+len(line))
        for r in original.get(src.path, ()):
            first, last = int(r['first_line']), int(r['last_line'])
            if not (1 <= first <= last <= len(lines) and starts[first-1] == int(r['source_byte_start'])
                    and starts[last] == int(r['source_byte_end'])):
                raise ValueError(f"W1 original interval drift: {r['function_id']}")
            # Kind 7 keeps provenance even for dynamic candidates with no
            # static callers. It is not an executable route or a missing gap.
            source_ranges[src.path, first] = last, starts[first-1], starts[last]
        # One grant covers all its pinned variants. Never admit a missing,
        # inactive or unresolved sibling just because another site matched.
        for name, digest, sites, token in pins.get(src.path, ()):
            if src.digest != digest or src.path in inactive or any(
                    a <= span.line <= b for _, span in sites for a, b in pending[src.path]):
                continue
            for owner, span in sites:
                header = next((line.strip() for line in reversed(lines[:span.line-1])
                               if line.lstrip().startswith(b'@')), b'')
                if (header.partition(b'(')[0] != b'@' + owner.encode('ascii') or
                        not starts[span.line-1] <= span.start < span.stop <= starts[span.line] or
                        lines[span.line-1].strip() != token or data[span.start:span.stop] != token):
                    raise ValueError('PACK_CAPABILITY: incompatible pinned instruction: ' + name)
            verified_sites.add(name)
        for begin, end in pending[src.path]:
            if not 1 <= begin <= end <= len(lines):
                raise ValueError(f'W1/D6 span drift: {src.path}:{begin}-{end}')
            source_ranges[src.path, begin] = (end, starts[begin-1], starts[end])
        group = groups.get(src.path, ())
        issues = sorted(problems[src.path].items())
        cursor = 0
        for index, u in enumerate(group):
            loc = src.path, u.header.line
            if not src.path.startswith(personal_prefix):
                scopes.setdefault(loc, ('public', PUBLIC_ACTOR))
                public_actor_nos.setdefault(loc, PUBLIC_ACTOR)
            end = group[index+1].header.line-1 if index+1 < len(group) else len(lines)
            while cursor < len(issues) and issues[cursor][0] < u.header.line:
                cursor += 1
            cause = None
            if any(begin <= end and last >= u.header.line for begin, last in pending[src.path]):
                cause = 'unresolved source/event'
            elif u.issues:
                cause = f'{u.issues[0].code} at {u.issues[0].at.line}'
            elif cursor < len(issues) and issues[cursor][0] <= end:
                cause = 'PA-1: ' + issues[cursor][1]
            elif src.path in meta['unnumbered']:
                cause = 'unassigned author'
            if cause:
                blocked.append((*loc, cause))
            elif (src.path == SHARP_SOURCE and src.digest == SHARP_DIGEST and src.path not in inactive
                  and build is not None and u.source_name == 'CHAT_ACTION' and u.header.line == 19
                  and not u.author and not u.params and not u.method and scopes[loc] == ('public', PUBLIC_ACTOR)
                  and public_actor_nos[loc] == PUBLIC_ACTOR
                  and tuple(o for o in u.ops if o.kind == 'callsharp-offline') ==
                  tuple(Op('callsharp-offline', None, span) for span, _ in SHARP_SITES.values())):
                verified_sites.update(SHARP_SITES)
            units.append((src, u, cause))
        # Keep inert literal output of failed or unreachable units. Never insert
        # commands, expressions, labels, or a whole ERB file as a text record.
        body = []
        for n, line in enumerate(lines, 1):
            try:
                raw = line.rstrip(b'\r\n').decode('utf-8-sig').lstrip(' \t')
            except UnicodeDecodeError:
                blocked.append((src.path, n, 'encoding: text not recoverable as strict UTF-8'))
                break
            match = OUTPUT.match(raw)
            if match and match[1].upper() in ('PRINT', 'PRINTL', 'PRINTW', 'DATA'):
                text = raw[match.end():].encode('utf-8')
                if text and b'\0' not in text and not text.startswith(b'\xef\xbb\xbf'):
                    body.append((n, starts[n-1], starts[n], text))
        if body:
            retained[src.path] = body
    frozen_targets, confirmed = {}, {}
    if frozen:
        for src, u, cause in units:
            loc = src.path, u.header.line
            if loc not in frozen or src.path in inactive:
                continue
            label, actor, author = frozen[loc]
            if (cause == 'unresolved source/event' and u.source_name == label and not u.method and not u.author
                    and owners.get(loc) == (actor, author) and loc in gaps and
                    any(tag.startswith('D6:') and tier == 'Tier 2' for _, tag, tier in gaps[loc])):
                confirmed[u.name] = loc
    if build is not None:
        identities = {(r['function_id'], r['source_path'], r['source_sha256'], int(r['first_line']), r['entry'])
                      for r in ledger if r['coverage_kind'] == 'ORIGINAL_AUTHOR' and
                      r['actor'] == '49' and r['author'] == K49_BOOK[1]}
        book = (49, K49_BOOK[1], K49_BOOK)
        k49 = ({('F074.001', K49_SOURCE, K49_DIGEST, 5, 'EVENT_49_1014'),
                ('F007.022', K49_PARENT, K49_PARENT_SHA, 1952, 'M_KOJO_EVENT_K49_9')} <= identities
               and all(scopes.get(loc) == book and loc[0] not in inactive and loc not in gaps
                       for loc in ((K49_SOURCE, 5), (K49_PARENT, 1952))))
        for src, u, cause in units:
            if cause or src.path in inactive or u.method or u.author:
                continue
            if (k49 and src.path == K49_SOURCE and u.header.line == 5 and not u.params and
                    tuple(o.at for o in u.ops if o.kind == 'capability-denied') == K49_DENIED):
                verified_sites.update(n for n, (at, _) in DENIED_SITES.items() if at in K49_DENIED)
            if ((src.path, src.digest) == (SENDER, SENDER_SHA)
                    and scopes.get((src.path, u.header.line)) == ('public', PUBLIC_ACTOR)):
                for op in u.ops:
                    if TIER_OWNERS.get(op.at) != (u.source_name, u.header.line):
                        continue
                    expected = tier_targets(op, frozen)
                    if expected is None or any(confirmed.get(k) != loc for k, loc in expected.items()):
                        continue  # missing site evidence is a hard error at layout
                    if op.kind in ('try-form-args', 'try-catch-form-args'):
                        if op.routes is None or {n for n, s in op.routes if s == ('deny-tier2',)} != expected.keys():
                            continue
                    elif op.kind not in ('try-form', 'try-catch-form') or op.routes != ():
                        continue
                    frozen_targets[op.at] = tuple(sorted(expected.items()))
                    if expected:
                        verified_sites.add(f'denied.{op.at.line:04}')
    if 'shop.save' in verified_sites:
        # The host implements the qSave=0 path only. Reject a changed dependency,
        # inactive definition or ambiguous helper, even with an unchanged shop.
        from .compiler import SAVE_SOURCE, SAVE_DIGEST
        info = {
            SAVE_SOURCE: ('real_time_save', SAVE_DIGEST),
            'ERB/ステータス表示関連/INFO.ERB': ('createsaveinfo', '2436e7874bd1e3c9887c156aba2225ec88be13e24c56378cf6aee1afc8127bf2'),
            'ERB/日時天候管理.ERB': ('get_month', '1b188dcf42e1eba2a1d5042d5b93ae7198ab8fb49b7f05dc6e34a5271fbe328b'),
            'ERB/MOVEMENTS/物件関連/COMMON2.ERB': ('get_home_map', '3d428efe2f6b073f9338e6605e9a3dadcba50be9496f768c3a81021c17814d43'),
            'ERB/MOVEMENTS/物件関連/PLACE_拠点別分岐.ERB': ('get_mapname', '667c8ce6726944cc1909fc58ede3a14c43d344f768f4e9281c1abc5c8dc051c0'),
            'ERB/DLC/GENSOKYO_MAP_FIX/幻想乡地图重修.ERB': ('gmf_getbit', 'e5622183b2f3ce178ae15cda190079863708a5c3c29bad7b68bf1ef5439c03cd'),
            'ERB/魔改内容/TRANSLATION/CSV.ERB': ('name_tr', '8c237ea07dbc8aa82ebf787c0409288b79da1fdd214d1ed3f41ca5cbfce9ab7a'),
        }
        if (build is None or 'ERB/DIM.ERH' in inactive or digests.get('ERB/DIM.ERH') !=
                'a172c88a9549e17383bda82737cd95e317bd4851a0c0c51af0141eab1c1de14e'
                or any(path in inactive or digests.get(path) != digest or
                       [src.path for src, u, _ in units if u.name == name] != [path]
                       for path, (name, digest) in info.items())):
            verified_sites.remove('shop.save')
    if set(gaps) - source_ranges.keys():
        raise ValueError('W1/D6: missing source for ' + str(next(iter(set(gaps)-source_ranges.keys()))))
    winners = {}
    if build is not None:
        from .pack import _ordered_winners
        winners = {key: (path, build.files[path][slot].header.line)
                   for key, (path, slot) in _ordered_winners(build).items()}
    shared_edges = _explicit_shared_edges(shared_rows, (
        (scopes.get((src.path, unit.header.line)), unit) for src, unit, _ in units))
    xml_pages, table_pages = _registered_pages(root, digests) if build is not None else ({}, {})
    return FullInventory(
        manifest=manifest, units=units, blocked=blocked, owners=owners, events=event_keys, frozen_targets=frozen_targets,
        unsigned_events=frozenset(unsigned_events),
        counter_arm=selected_counter,
        gaps=gaps, source_ranges=source_ranges, retained=retained, linked=build is not None,
        ordered_winners=winners, verified_sites=frozenset(verified_sites),
        scene_order=tuple(build.engine_order or ()) if build is not None else (),
        original_intervals=tuple(r for group in original.values() for r in group),
        symbols=build.symbols if build else None, scopes=scopes,
        public_actor_nos=public_actor_nos, shared_edges=shared_edges, xml_pages=xml_pages, table_pages=table_pages)


def _registered_pages(root, digests):
    """Read the fixed business resources at link time. PA_GAME contains only CSV tables."""
    from .compiler import TR_INIT_DIGEST, TR_INIT_PATH, TR_MAPS
    xml_pages = {}
    if digests.get(TR_INIT_PATH) == TR_INIT_DIGEST:
        for wire, (leaf, size, digest) in TR_MAPS.items():
            asset = root / 'plugins' / leaf
            if (asset.resolve() != root.resolve() / 'plugins' / leaf or not asset.is_file()
                    or asset.stat().st_size != size or asset.stat().st_nlink != 1):
                continue
            data = asset.read_bytes()
            if sha256(data).hexdigest() == digest:
                xml_pages[wire] = data
    if digests.get('ERB/BODY_INFO/BBAS_DATASET.ERB') == '39b398c8b653a8739b7ae655a5fc1a9dc40e93c03206b505ab8ff0acdec9ef01':
        # Fixed import IDs only. Never follow a replacement link out of the game.
        for row, filename, digest in (
            (9, 'schema.xml', '2f82d14591663d07f6f97d5b7979bef1b9e9f808a2149b63c5372e2376eb1c6f'),
            (10, 'bbas_dataset.xml', 'ace2082963f0afe382d7a04d473ae1f9b427db75acf6daeddaefb4d849390ede'),
            (15, 'bbas_map_schema.xml', None), (16, 'bbas_map.xml', None)):
            asset = root / 'plugins' / filename
            if asset.resolve() != root.resolve() / 'plugins' / filename:
                continue
            if not asset.exists() and digest is None:
                xml_pages[row] = ''  # Only IDs registered as absent may return empty.
            elif digest and asset.is_file() and asset.stat().st_size <= 65536:
                payload = asset.read_bytes()
                if sha256(payload).hexdigest() == digest:
                    xml_pages[row] = payload.decode('utf-8-sig').replace('\r', '')
    # Only pre-registered distributions, read as bytes. Never open a disk
    # database, load SQL from a package, or synthesize missing business rows.
    table_pages = {}
    import sqlite3
    for module, leaf, digest, queries in (
        ('card', 'qol_card.db', 'f1f8dfe84ae3d567c6e9b3f518170234e11e558d0ffe091b3164096ec71e9e2a',
         ('SELECT * FROM _meta ORDER BY rowid', 'SELECT * FROM QOL_CARD_DB ORDER BY rowid',
          'SELECT * FROM QOL_CARD_EFFECT_DB ORDER BY rowid')),
        ('portrait', 'portrait_map.db', '8df844f5bb5021fb3b35c8dbb287402cce43499b9e49b1c9502d36055aa8205a',
         ('SELECT * FROM PORTRAIT_MAP ORDER BY rowid',)),
        ('img', 'img_index.db', 'cd6760c47fbd02b8a2009ca4aa9f4b34293210f1d032979c15a1fbcaed6b44bf',
         ('SELECT * FROM _meta ORDER BY rowid', 'SELECT * FROM chara_img_priority ORDER BY rowid'))):
        asset = root / 'plugins' / leaf
        if (asset.resolve() != root.resolve() / 'plugins' / leaf or not asset.is_file()
                or asset.stat().st_size > 262144):
            continue
        payload = asset.read_bytes()
        if sha256(payload).hexdigest() != digest:
            continue
        db = sqlite3.connect(':memory:')
        try:
            db.deserialize(payload)
            rows = [db.execute(q).fetchall() for q in queries]
            table_pages[module] = json.dumps(rows, ensure_ascii=False, separators=(',', ':'))
        finally:
            db.close()
    return xml_pages, table_pages


def run(old, new, inventory, baseline, method_source, out, retain=None, *, kojo_pair=False, checks=None):
    old, new, out = old.resolve(), new.resolve(), out.resolve()
    if any(out.is_relative_to(root) for root in (old, new, baseline.resolve())):
        raise ValueError('An isolated output directory is required')
    out.mkdir(parents=True, exist_ok=False)
    receipt = json.loads((baseline / 'receipt.json').read_bytes())
    base_file = baseline / 'native.json'
    prior = base_file.read_bytes()
    if sha256(prior).hexdigest() != receipt['pack_sha256']:
        raise ValueError('Mismatched baseline package')
    # Preserve the original shared prefix and engine order. Only exact candidate fields may follow.
    boundary = prior.rfind(b'],"shared":[')
    if boundary < 0:
        raise ValueError('Missing ordered baseline')
    original = json.loads(b'{' + prior[boundary+2:])
    del prior
    capacity = kojo_parts.TOTAL_LIMIT if kojo_pair else LIMIT
    session = KojoSession(old, new, json.loads(inventory.read_bytes()), receipt,
                          capacity - base_file.stat().st_size - 6 * 1024 * 1024)
    if kojo_pair:
        session.unit_limit = kojo_parts.TOTAL_UNITS
    if retain is not None:
        link = json.loads((retain / 'link.json').read_bytes())
        if link['baseline'] != receipt['pack_sha256'] or link['link_errors']:
            raise ValueError('Previous selection does not belong to the same base')
        with (retain / 'coverage.csv').open(encoding='utf-8-sig', newline='') as stream:
            session.retained_rows = [r for r in csv.DictReader(stream) if r['chain'] == 'True']
        prior_names = {r.get('runtime', r['name']).casefold() for r in session.retained_rows}
        if kojo_pair:
            session.previous_edges, disk_size = _previous_edges(retain, prior_names, kojo_pair=True)
        else:
            session.previous_edges = _previous_edges(retain, prior_names)
            disk_size = (retain / 'native.json').stat().st_size
        # Use observed size, not a second estimate of the same previous bodies.
        remaining = capacity - disk_size
        # The absolute limit below applies to the final serialized candidate.
        session.budget = remaining - min(6 * 1024 * 1024, remaining // 5)
    def report_result(result):
        report.update(result)
        report['optional_misses'] = sorted(session.optional_misses)
        session.complete = result['complete']
        (out / 'link.json').write_text(json.dumps(report, ensure_ascii=False), encoding='utf-8')
        print(json.dumps({k: v for k, v in report.items() if k != 'provenance'}, ensure_ascii=False))
        return report

    report = dict(baseline=receipt['pack_sha256'], provenance=session.provenance)
    try:
        build = session.build(old, Profile.native_rules(), native=True, method_source=tuple(method_source))
    except ValueError as exc:
        report['error'] = str(exc)
        report_result(candidate_result(None, contract_ok=False, build_ok=False, diagnostics=session.diagnostics))
        raise
    failures = Counter(issue.code for group in build.files.values() for u in group for issue in u.issues)
    report.update(compiler=build.compiler, ir=build.ir_version, selected=len(session.selected), link_errors=dict(failures))
    (out / 'blockers.json').write_text(json.dumps(session.failures, ensure_ascii=False), encoding='utf-8')
    (out / 'dependencies.json').write_text(json.dumps({k:sorted(v) for k,v in session.unresolved.items()
        if v and k not in session.selected},ensure_ascii=False,sort_keys=True),encoding='utf-8')
    if failures:
        for path, units in build.files.items():
            for unit in units:
                for issue in unit.issues:
                    if issue.via:
                        continue
                    session.diagnostics.append(dict(code=issue.code, severity='error', stage='link',
                        source=dict(path=session.provenance.get(path, path), first=issue.at.line,
                                    last=issue.at.line, actor=None, author=None, event=unit.name),
                        related=[], via=[[unit.name]], cause=issue.code,
                        message=f'{issue.code}: {issue.detail}' if issue.detail else issue.code, hint='检查原始调用点'))
        report_result(candidate_result(None, contract_ok=False, build_ok=False, diagnostics=session.diagnostics))
        raise ValueError(f'Candidate not closed: {failures.most_common(8)}')
    core = ext22.previous(build, session.extension_header) if session.baseline else build
    before_messages = kojo_finish.previous_layout(core) if session.message_services else core
    before_c = before_messages
    if session.finish_c:
        session.finish_c.verify_routes(build, session.selected)
        before_c = session.finish_c.verify_layout(before_messages)
    before_a = kfa.verify_layout(before_c, session.selected, shared_log=session.finish_c is not None,
                                 family=session.family_state)
    before_touch = kojo_touch.verify_layout(before_a, new)
    before_fairies = fair.verify_layout(before_touch, new) if session.fairies else before_touch
    before_dates = kojo_relations.verify_layout(before_fairies, new)
    prefix = kojo_support.expected_layout(before_dates, session.selected, original['shared'])
    kojo_producers.verify_layout(before_dates, session.selected, prefix)
    positions = {source.path: i for i, source in enumerate(build.manifest)}
    if original['engineOrder'] != dict(sorted=False, files=[positions[k] for k in build.engine_order if k not in session.provenance]):
        raise ValueError('Legacy script order changed')
    secondary = {k:v for k,v in session.participants.items() if k in session.selected}
    routed, chains = _bound_chains(build.files, session.owners, session.same_bridges, secondary)
    if session.baseline:
        chains.update(v22p.verify(build.files, session.p22_sites, session.selected, session.owners, chains))
    b4.verify(build.files, session.assistant_sites, session.selected, chains)
    if secondary.keys() - chains:
        raise Invalid('unbound-participant:' + str(sorted(secondary.keys() - chains)[:4]))
    if kojo_dispatch.TRAIN in session.selected:
        wrappers = session.command_sites
        if wrappers - chains:
            raise ValueError('Missing new author for 4.981 training')
        kojo_dispatch.bound(build.files, wrappers, session.train_callers, session.owners, chains,
                            absent_colors=session.absent_colors)
    kojo_finish.check_private(build.files, session.owners, session.private_helpers & session.selected)
    kojo_counter.verify(build,session.selected)
    if 'kfe_send' in session.selected:
        kojo_public_events.verify(build)
    kojo_finish.verify_colors(build.files, session.selected | session.old_color_helpers)
    a4.verify_routes(build.files, session.selected)
    if session.retained - chains:
        lost = {k: session.reasons.get(k, 'route') for k in sorted(session.retained - chains)}
        (out / 'lost.json').write_text(json.dumps(lost, ensure_ascii=False), encoding='utf-8')
        print('lost reasons', Counter(lost.values()).most_common(10))
        raise ValueError(f'Lost {len(session.retained - chains)} previously linked entries')
    session.projection.require_bound(session.selected, chains, session.owners, session.conditional)
    kojo_palette.verify(build, session, routed)
    kojo_producers.verify(build, session.selected, chains)
    if session.fairies:
        fair.verify(build, session.selected)
    kojo_author.verify(session.selected, session.owners, chains, routed)
    if session.character_tables:
        kojo_characters.verify(build, session, routed, chains)
        build = kojo_characters.attach(build, session.character_tables)
    kojo_alternate.verify(session.projection, build.files, session.selected, session.owners, routed, chains)
    if not any(r['kind'] == 'event' and session.projection.key(r) in chains for r in session.inventory['new']):
        raise ValueError('No verified selector and event chain')
    if 'set_kojo_color' in session.selected:
        sites = {u.name: [op for op in u.ops if op.kind == 'try-form']
                 for group in build.files.values() for u in group
                 if u.name in ('set_kojo_color', 'kojo_active_info')}
        if (len(sites.get('set_kojo_color', [])) != 1 or len(sites.get('kojo_active_info', [])) != 2
                or not all(any(steps is not None for _, steps in op.routes or ())
                           for group in sites.values() for op in group)):
            raise ValueError('Missing bound color routes')
        bound = {k: {name for op in ops for name, steps in op.routes or () if steps is not None}
                 for k, ops in sites.items()}
        if any(who not in bound['kojo_active_info'] or paint not in bound['set_kojo_color']
               for who, paint in session.color_pairs):
            raise ValueError('Unbound color handler or selector')
    details = []
    for r in session.inventory['new']:
        if r['status'] == 'same':
            continue
        key = session.projection.key(r)
        runtime = session.projection.row(r)['name'] if key is not None else ''
        private = session.private_runtime.get((r['path'],r['line']))
        if private:
            runtime, key = private, private.casefold()
        accepted = r['status'] in ('added', 'changed') and key in session.selected
        details.append(dict(actor=r['actor'], author=r['author'], name=r['name'], kind=r['kind'],
                            status=r['status'], output=r['implemented'], linked=accepted,
                            routed=accepted and key in routed, chain=accepted and key in chains,
                            reason=('' if key in chains else 'route-not-proven') if accepted else
                            ('slot-source-blocked' if key is None else session.reasons.get(key, 'not-selected')),
                            runtime=runtime))
    base = None if retain is None else sum(r['kind'] == 'event' and r['output'] == 'True'
        and r['status'] in ('added', 'changed') for r in session.retained_rows)
    result = candidate_result(details, contract_ok=True, build_ok=True, diagnostics=session.diagnostics,
                              base=base, checks=checks)
    write_csv(out / 'coverage.csv', details)
    if not result['publishable']:
        result.update(build_ok=False, phase_a_passed=False, complete=False)
        return report_result(result)
    try:
        _, pending, *_ = _full_gate(new)
        conflicts = [(path, unit.header.line) for path, group in build.files.items() for unit in group
                     if (path, unit.header.line) in pending]
        report['non_executable_intervals'] = len(pending)
        if conflicts:
            report['blocked_intersections'] = conflicts
            result.update(build_ok=False, publishable=False, phase_a_passed=False, complete=False)
            return report_result(result)
        data = _pack(build)
    except (ValueError, OSError) as exc:
        report['error'] = str(exc)
        result.update(build_ok=False, publishable=False, phase_a_passed=False, complete=False)
        report_result(result)
        raise
    result['bytes'] = len(data)
    evidence = PackReceipt(input_id(build.manifest), build.profile.variants, build.compiler,
                           build.ir_version, sha256(data).hexdigest())
    if session.character_tables:
        kojo_characters.tables(old, new, out / 'tables')
    _publish(out / 'native.etw', data)
    _publish(out / 'receipt.json', json.dumps(asdict(evidence), sort_keys=True).encode('utf-8'))
    return report_result(result)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--inspect', type=Path, help='Read historical coverage and skips without building')
    for arg in ('old', 'new', 'inventory', 'baseline', 'out'):
        parser.add_argument('--' + arg, type=Path)
    parser.add_argument('--kojo-pair', action='store_true', help='Private ordered two-part candidate only')
    parser.add_argument('--retain', type=Path, help='Previous candidate directory on the same base')
    parser.add_argument('--method-source', action='append')
    args = vars(parser.parse_args(argv))
    directory = args.pop('inspect')
    if directory is not None:
        if any(args.values()):
            parser.error('--inspect cannot be combined with a build')
        print(json.dumps(inspect_candidate(directory), ensure_ascii=False))
        return 0
    for key in ('old', 'new', 'inventory', 'baseline', 'out', 'method_source'):
        if not args[key]:
            parser.error('required: --' + key.replace('_', '-'))
    return 0 if run(**args)['publishable'] else 2


if __name__ == '__main__':
    raise SystemExit(main())
