"""W4 build boundaries. Never turn a proven source interval into proof that a body ran."""
from collections import Counter
from dataclasses import dataclass, fields, replace
from hashlib import sha256
import os
from pathlib import Path
from tempfile import TemporaryDirectory

from . import binary_pack as wire, kojo_dispatch as dispatch, kojo_relink as c, w4_d_pack as d
from .kojo_calls import auxiliary_frame
from .kojo_candidate import FullInventory
from .kojo_slots import aunn_com300_sources
from .terms import Builtin, Call, FormCall, Literal, Slot

__all__ = ['prepare_inventory', 'project_command', 'encode_layout', 'publish']


@dataclass
class _Inventory(FullInventory):
    # FullInventory is replaced by the physical-frame and REF passes. These are NOT wire fields.
    w4_links: object = None
    w4_sender_keys: dict | None = None
    w4_sender_sites: dict | None = None
    w4_pending_tier: dict | None = None
    physical_count: int = 0
    aunn_keys: tuple = ()
    frozen_sources: frozenset = frozenset()


def _a_tickets(pins, events, gaps):
    pending = dict(gaps)
    proofs = {}
    for (path, first, last, fid), key in pins.items():
        loc, ticket = (path, first), (last, fid, 'Tier 1')
        matching = [r for r in events if 'D6:' + r['跳过CSV行'] == fid]
        if len(matching) != 1:
            return dict(gaps), {}
        row = matching[0]
        if ((row['路径相对4.981'], int(row['首行']), int(row['末行']), row['共因组'], row['分层'],
             int(row['角色']), row['作者'], row['入口']) != (path, first, last, '01', 'Tier 1', *key[1:3], key[4])
                or pending.get(loc, []).count(ticket) != 1):
            return dict(gaps), {}
        left = [item for item in pending[loc] if item != ticket]
        if left:
            pending[loc] = left  # W1 and unrelated D6 tickets still veto this interval
        else:
            del pending[loc]
        proofs[loc] = last, key
    return (pending, proofs) if len(proofs) == 2 else (dict(gaps), {})


def prepare_inventory(root, build, profile, rows, gaps, events, report, links):
    """Replace pack's full_inventory + install pair; no new grants on a measurement build."""
    digests = {s.path: s.digest for s in build.manifest} if build else {}
    pins = aunn_com300_sources(build.files, digests, build.symbols) if build else {}
    pending, proofs = _a_tickets(pins, events, gaps)
    links = replace(links, tier=dict(links.tier), tier_sources=dict(links.tier_sources))
    base = d.inventory(root, build, profile, rows, pending, events, report, links)
    if build is None:
        digests = {s.path: s.digest for s in base.manifest}
    inv = _Inventory(**{f.name: getattr(base, f.name) for f in fields(FullInventory)},
                     physical_count=len(base.units), aunn_keys=tuple(proofs[k][1] for k in sorted(proofs)))
    if proofs:
        path = next(iter(proofs))[0]
        original = c.Original((root / path).read_bytes())
        for loc, (end, key) in proofs.items():
            if (original.sha != digests[path] or inv.events.get(loc) != key or inv.owners.get(loc) != key[1:3]
                    or original.heads.get(loc[1]) != key[4].casefold()):
                raise ValueError('W4/A original owner or range changed')
            interval = (end, original.offsets[loc[1]-1], original.offsets[end])
            if loc not in pending and inv.source_ranges.setdefault(loc, interval) != interval:
                raise ValueError('W4/A competing source range')
    _install_c(inv, links)
    # Retain every original ledger interval in kind 7, even when the historical
    # package supplied a mapping. One physical interval serves both ledgers.
    for row in rows:
        loc = row['source_path'], int(row['first_line'])
        span = tuple(int(row[k]) for k in ('last_line', 'source_byte_start', 'source_byte_end'))
        if inv.source_ranges.setdefault(loc, span) != span:
            raise ValueError('W4: competing W1 range: ' + row['function_id'])
    for row in events:
        path, first, last = row['路径相对4.981'], int(row['首行']), int(row['末行'])
        if (path, first) not in inv.source_ranges:
            source = c.Original((root / path).read_bytes())
            if source.sha != digests.get(path) or not 1 <= first <= last < len(source.offsets):
                raise ValueError('W4: missing event source: ' + path)
            inv.source_ranges[path, first] = (last, source.offsets[first-1], source.offsets[last])
        if inv.source_ranges[path, first][0] != last:
            raise ValueError('W4: competing event range: ' + path)

    # A frozen special is an archive obligation, never a public entry. Require
    # the existing source/owner proof AND the pinned denial site. A W1 ticket
    # at the same coordinate is still outstanding in its own right.
    denied = {loc for targets in inv.frozen_targets.values() for _, loc in targets}
    inv.frozen_sources = frozenset(loc for loc in denied if loc in pending and all(
        fid.startswith('D6:') and tier == 'Tier 2' for _, fid, tier in pending[loc]))
    for loc in inv.frozen_sources:
        inv.events.pop(loc, None)
    gaps.clear()
    gaps.update(pending)
    return inv


def _install_c(inv, links):
    before = inv.shared_edges.copy()
    c.install(inv, links)
    if any(inv.shared_edges.get(k) != v for k, v in before.items()):
        raise ValueError('W4/C competing sender owner')


@dataclass(frozen=True)
class _Command:
    entry: tuple
    specific: str | None
    calls: tuple

    def required(self, unit):
        """At bound: verify the actual typed calls, then give their names to the existing owner check."""
        names = {edge.name for edge in self.calls}
        direct = tuple(op.value for op in unit.ops if op.kind == 'call' and op.value.name in names)
        if direct != self.calls:
            raise ValueError('W4: missing or repeated bound checker: ' + unit.name)
        return names


def project_command(row, scope, present, peer, declared, paint, *, templates=None):
    """In activate after same-book/old-edition vetoes; None means reject, not an absent checker."""
    if not dispatch._root(row):
        return None
    pri, spec = present(priority=True), present(priority=False)
    for name in (pri, spec):
        if name is not None:
            unit = peer(name)
            if (unit is None or unit.name != name or unit.method or not auxiliary_frame(unit)
                    or declared.get(name, {}).get('kind') != 'auxiliary'):
                return None
    if spec and peer(spec).params:
        return None
    if templates is None:
        templates = {}
    shape = bool(pri or spec), paint is not None
    if shape not in templates:
        templates[shape] = dispatch._prologue(scope, shape[0], paint=shape[1])
    entry = templates[shape]
    calls = (Call(spec, ()),) if spec else ()
    if pri:
        key = row['key'].upper()
        cmd, kind = int(key.rsplit('_', 1)[1]), ('SCOM' if '_SCOM_' in key else 'COM')
        entry = d.priority_prelude(scope, peer(pri), peer(spec) if spec else None, cmd, kind,
                                   paint=paint is not None, template=entry)
        if entry is None:
            return None
        calls = (Call(pri, (cmd, Literal(kind))), *calls)
    return _Command(tuple(entry), spec, calls)


def sender_call(inv, caller, child, ops, index):
    """A shared name alone cannot authorize a foreign dynamic call."""
    from .batch import _try_steps
    if (not isinstance(inv, _Inventory) or not inv.linked or not inv.w4_links or not inv.scopes
            or caller > inv.physical_count or child > inv.physical_count or not index):
        return False
    source, unit, cause = inv.units[caller-1]
    target, body, blocked = inv.units[child-1]
    op, case = ops[index], ops[index-1]
    line, loc = op.at.line, (target.path, body.header.line)
    public = ('public', 0xffffffff)
    provider = c.book(target.path)
    if (cause or blocked or source.kind != 'erb' or target.kind != 'erb'
            or (source.path, source.digest, unit.source_name, unit.header.line) !=
               (c.SENDER, c.SENDER_SHA, 'KOJO_MESSAGE_SEND', 17)
            or unit.method or unit.author or unit.issues or body.author or body.method or body.issues
            or inv.scopes.get((source.path, 17)) != public or not provider or inv.scopes.get(loc) != provider
            or inv.owners.get(loc) != provider[:2] or inv.shared_edges.get((public, body.name)) != provider
            or op.kind != 'call' or type(op.value) is not Call or op.value.name != body.name
            or case.at != op.at or case.kind != 'case' or case.value != (Builtin('TOUPPER', (Literal(body.name),)),)):
        return False
    sites = [s for s in unit.ops if s.at == op.at and s.routes is not None and
             s.kind in ('try-form','try-form-args','try-catch-form','try-catch-form-args')]
    if len(sites) != 1:
        return False
    site = sites[0]
    args = site.value.args if type(site.value) is FormCall else ()
    steps = _try_steps(args, body.params)
    if (steps is None or [p for n, p in site.routes if n == body.name] != [steps]
            or op.value.args != wire._form_values(args, steps)):
        return False
    daily = getattr(inv.w4_links, 'w4_d', {}).get(loc)
    if daily:
        return (daily.site == line and daily.digest == target.digest and daily.key[1:3] == provider[:2]
                and daily.key[4].casefold() == body.name and args == d._ARGS.get(line))
    key = next((k for k, target_loc in inv.w4_sender_keys.items() if target_loc == loc), None)
    return (key is not None and inv.w4_sender_sites.get((c.SENDER, line, key)) == loc
            and inv.w4_links.bind(source.path, line, key, args, target, body) is not None)


def _host_frame(inv, sender, site, target, key, loc, name):
    """Require the live typed CALL at the original selector, before publishing its host entry."""
    from .compiler import TIER_SEND
    from .kojo_core import CoreExpr, I64, TEXT, NodeRef
    from .scan_routes import _W3_PARAMETER_ROOT_IDS
    source, unit, _ = inv.units[sender.block-1]
    row, role = inv.w4_links.rows[loc]
    line = site.at.line
    if (line not in (106, 194, 196) or line != 106 and site.at not in TIER_SEND
            or role != 'event' or unit.header.line != 17 or len(unit.params) != 10
            or row.get('function_id') not in _W3_PARAMETER_ROOT_IDS or row.get('coverage_kind') != 'ORIGINAL_AUTHOR'
            or site.kind != 'try-form-args' or not isinstance(site.value, FormCall)
            or not inv.scopes or inv.scopes.get((source.path, 17)) != ('public', 0xffffffff)):
        return None
    layout = c.INPUTS[line]
    actual = tuple(Slot(bank, (index,)) for bank, index in layout)
    if site.value.args != actual or dict(site.routes).get(name) != ('pass',) * len(actual):
        return None
    formals = tuple(p.dest for p in unit.params)
    if len(sender.parameters) != len(formals) or any(formals.count(cell) != 1 for cell in actual):
        return None
    expected = tuple(CoreExpr(5, formals.index(cell)+1, (), TEXT if cell.bank == 'ARGS' else I64) for cell in actual)
    if target.parameters != tuple(e.type for e in expected) or any(
            sender.parameters[e.value-1] != e.type for e in expected):
        return None
    # An arm can survive the source pass but lose its body in the final graph.
    # The selected call must still forward those exact slots, once, to that entry.
    dest = NodeRef(target.block, target.entry)
    calls = [n.value for n in sender.nodes if n.tag == 7 and n.sources == (site.at,) and n.value.target == dest]
    if len(calls) != 1 or calls[0].args != expected:
        return None
    return key, c.SENDER_SHA, line, layout


def _frame_layout(inv, programs, provenance, routes):
    # Only surviving original sender arms qualify. A clone at the same coordinate is not the original.
    physical = [p for p in programs if p.block <= inv.physical_count]
    counts = Counter(inv.events.values())
    live = {(inv.units[p.block-1][0].path, inv.units[p.block-1][1].header.line): p.block for p in physical}
    sites, calls, senders = {}, set(), []
    for p in physical:
        src, u, cause = inv.units[p.block-1]
        if not cause and (src.path, src.digest, u.name) == (c.SENDER, c.SENDER_SHA, 'kojo_message_send'):
            senders.append(p)
            calls.update((span.line, n.value.target.block) for n in p.nodes if n.tag == 7 for span in n.sources)
            sites.update((op.at.line, op) for op in u.ops if op.routes is not None
                         and op.kind in ('try-form', 'try-form-args') and op.at.line in c.INPUTS)
    eligible = {}
    by_block = {p.block: p for p in physical}
    host_frames = set()
    for key, loc in inv.w4_sender_keys.items():
        ln = inv.w4_links.senders[key][0]
        name = inv.w4_links.rows[loc][0]['entry'].casefold()
        if (len(senders) == 1 and key[3] == 'event' and counts[key] == 1 and inv.events.get(loc) == key
                and inv.owners.get(loc) == key[1:3] and inv.w4_sender_sites.get((c.SENDER, ln, key)) == loc
                and (ln, live.get(loc)) in calls and ln in sites and dict(sites[ln].routes).get(name) is not None
                and inv.shared_edges.get((('public', 0xffffffff), name)) == c.book(loc[0])):
            eligible[key] = loc
            proof = _host_frame(inv, senders[0], sites[ln], by_block[live[loc]], key, loc, name)
            if proof is not None:
                host_frames.add(proof)
    view = replace(inv, w4_sender_keys=eligible)
    cut = len(routes)
    # A specialized clone must not accidentally publish an unseeded or foreign frontend entry.
    routes[:] = [(k, b) for k, b in routes if not (k in inv.w4_sender_keys and k[3] == 'event')
                 and not (k in inv.aunn_keys and b > inv.physical_count)]
    if inv.aunn_keys:
        parent, child = (dict(routes).get(k) for k in inv.aunn_keys)
        if not any(p.block == parent and any(n.tag == 7 and n.value.target.block == child for n in p.nodes)
                   for p in physical):
            routes[:] = [(k, v) for k, v in routes if k not in inv.aunn_keys]
    after_a = len(routes)
    view, emitted, provenance = c.register_frame_routes(view, physical, provenance, routes, host_frames=host_frames)
    appended = routes[after_a:]
    done = {(*eligible[k], 'ambiguous author/event or parameterized route') for k, _ in appended}
    inv.blocked[:] = [item for item in inv.blocked if item not in done]
    return view, [*programs, *emitted[len(physical):]], provenance, len(appended), len(routes)-cut


def encode_layout(programs, provenance, *, routes, inventory, metrics, **kwargs):
    """Drop-in for full_layout's final encode; original physical/REF counts stay untouched."""
    if isinstance(inventory, _Inventory) and metrics['titleBound']:
        routes = list(routes)
        inventory, programs, provenance, extra, delta = _frame_layout(inventory, programs, provenance, routes)
        metrics.update(routedEvents=metrics['routedEvents']+delta, w4FrameShims=extra)
    return wire.encode_programs(programs, provenance, routes=routes, inventory=inventory, metrics=metrics, **kwargs)


def _install_file(src, dest):
    # Windows rename never replaces an existing name. POSIX rename would overwrite it.
    (os.rename if os.name == 'nt' else os.link)(src, dest)


def publish(root, output, data, *, finalize=None, formal=False):
    """Install a verified version directory atomically, or a no-clobber isolated pair."""
    from .character_art import publish_f002, validate_f002

    parent = output.parent.parent if formal else output.parent
    if formal and (finalize is None or output.name != 'native.etw' or os.path.lexists(output.parent)):
        raise ValueError('W4: formal output must be a new version directory')
    with TemporaryDirectory(prefix='.w3-', dir=parent) as tmp:
        stage = Path(tmp) / 'candidate'
        stage.mkdir()
        main = stage / output.name
        with main.open('xb') as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        if main.read_bytes() != data:
            raise ValueError('W4: staged primary changed')
        pin = sha256(data).hexdigest()
        side = publish_f002(root, main, pin)
        validate_f002(side, pin)
        report = finalize(main) if finalize else None
        if formal:
            for path in stage.rglob('*'):
                if path.is_file():
                    with path.open('r+b') as stream:
                        os.fsync(stream.fileno())
            if os.path.lexists(output.parent):
                raise FileExistsError(output.parent)
            stage.rename(output.parent)
            return
        # Never replace a sibling in a shared diagnostic output directory.
        # Install the receipt last, after every file it accounts for.
        installed = []
        created = None
        try:
            assets = [side]
            if report is not None:
                assets.append(stage / 'native.identity')
                text = stage / 'text'
                if text.is_dir() and any(text.iterdir()):
                    folder = output.parent / 'text'
                    folder.mkdir()
                    created = folder
                    assets.extend(sorted(text.iterdir()))
            assets.append(main)
            if report is not None:
                assets.append(report)
            for src in assets:
                identity, dest = src.stat(), output.parent / src.relative_to(stage)
                _install_file(src, dest)
                installed.append((identity, dest))
        except BaseException:
            for identity, dest in reversed(installed):
                if dest.exists() and os.path.samestat(identity, dest.stat()):
                    dest.unlink()
            if created and not any(created.iterdir()):
                created.rmdir()
            raise
