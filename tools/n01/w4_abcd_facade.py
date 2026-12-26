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
from .terms import Call, Literal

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


def _frame_layout(inv, programs, provenance, routes):
    # Only surviving original sender arms qualify. A clone at the same coordinate is not the original.
    physical = [p for p in programs if p.block <= inv.physical_count]
    counts = Counter(inv.events.values())
    live = {(inv.units[p.block-1][0].path, inv.units[p.block-1][1].header.line): p.block for p in physical}
    sites, calls = {}, set()
    for p in physical:
        src, u, cause = inv.units[p.block-1]
        if not cause and (src.path, src.digest, u.name) == (c.SENDER, c.SENDER_SHA, 'kojo_message_send'):
            calls.update((span.line, n.value.target.block) for n in p.nodes if n.tag == 7 for span in n.sources)
            sites.update((op.at.line, dict(op.routes)) for op in u.ops if op.routes is not None
                         and op.kind in ('try-form', 'try-form-args') and op.at.line in c.INPUTS)
    eligible = {}
    for key, loc in inv.w4_sender_keys.items():
        ln = inv.w4_links.senders[key][0]
        name = inv.w4_links.rows[loc][0]['entry'].casefold()
        if (key[3] == 'event' and counts[key] == 1 and inv.events.get(loc) == key
                and inv.owners.get(loc) == key[1:3] and inv.w4_sender_sites.get((c.SENDER, ln, key)) == loc
                and (ln, live.get(loc)) in calls and sites.get(ln, {}).get(name) is not None
                and inv.shared_edges.get((('public', 0xffffffff), name)) == c.book(loc[0])):
            eligible[key] = loc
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
    # Current external Start(route) cannot seed typed locals. Nonempty layouts stay pending.
    view, emitted, provenance = c.register_frame_routes(view, physical, provenance, routes, host_frames=())
    appended = routes[after_a:]
    done = {(*eligible[k], 'ambiguous author/event or parameterized route') for k, _ in appended}
    inv.blocked[:] = [item for item in inv.blocked if item not in done]
    return view, [*programs, *emitted[len(physical):]], provenance, len(appended), len(routes)-cut


def encode_layout(programs, provenance, *, routes, inventory, metrics, **kwargs):
    """Drop-in for full_layout's final encode; original physical/REF counts stay untouched."""
    if isinstance(inventory, _Inventory) and metrics['titleBound']:
        routes = list(routes)
        inventory, programs, provenance, extra, delta = _frame_layout(inventory, programs, provenance, routes)
        pending = set(inventory.events.values()) - {key for key, _ in routes}
        rb = len(pending) * wire.ROUTE.size
        symbols = {(role, text) for d_, _, a, cat, e, v in pending
                   for role, text in enumerate((d_, a, cat, e, v), 1) if text}
        pages = wire._pages(wire.pack('<IBI', i, role, len(b)) + b
                            for i, (role, text) in enumerate(sorted(symbols), 1) for b in (text.encode(),))
        budget = rb + ((rb + wire.MAX_BLOCK-1)//wire.MAX_BLOCK)*(wire.BLOCK.size + wire.ROUTE.size)
        budget += sum(len(wire._records(p)) + wire.BLOCK.size + wire.CATALOG.size for p in pages)
        metrics.update(routedEvents=metrics['routedEvents']+delta, w4FrameShims=extra, pendingRouteKeys=len(pending),
                       pendingRouteRecordsBytes=rb, pendingRouteRawBudget=budget)
    return wire.encode_programs(programs, provenance, routes=routes, inventory=inventory, metrics=metrics, **kwargs)


def _install_file(src, dest):
    # Windows rename never replaces an existing name. POSIX rename would overwrite it.
    (os.rename if os.name == 'nt' else os.link)(src, dest)


def publish(root, output, data):
    """Call after package/source verification. Sidecar first, primary is the no-clobber commit marker."""
    from .character_art import publish_f002
    with TemporaryDirectory(dir=output.parent) as tmp:
        main = Path(tmp) / output.name
        with main.open('xb') as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        if main.read_bytes() != data:
            raise ValueError('W4: staged primary changed')
        side = publish_f002(root, main, sha256(data).hexdigest())
        dest = output.with_name(side.name)
        identity = side.stat()
        _install_file(side, dest)
        try:
            _install_file(main, output)
        except BaseException:
            if dest.exists() and os.path.samestat(identity, dest.stat()):
                dest.unlink()
            raise
