"""Offline ETWKJ001 writer. Inputs are linked W2 programs, never serialized legacy IR."""
from __future__ import annotations

import csv
from functools import lru_cache
from hashlib import sha256
import io
import os
from pathlib import Path
from struct import Struct, pack, pack_into
import zlib

from dataclasses import dataclass, fields, is_dataclass, replace

from .compiler import Span
from .kojo_core import Binding, NodeRef, lower_units
from .terms import Call, Slot


# Fixed signatures for compiler requirements. This is not a runtime grant:
# a host must independently authorize each descriptor before opening the graph.
_READS = {'FLAG': 1, 'TARGET': 1, 'RESULT': 1, 'TALENT': 2}


def read_requirements(ordered):
    used = set()
    for _, unit in ordered:
        if any(op.kind == 'if-flag' for op in unit.ops):
            used.add('FLAG')
        todo = [op.value for op in unit.ops]
        while todo:
            v = todo.pop()
            if isinstance(v, Slot):
                used.add(v.bank)
                used.update(x for x in v.indices if isinstance(x, str))
                todo.extend(v.indices)
            elif is_dataclass(v):
                todo.extend(getattr(v, field.name) for field in fields(v))
            elif isinstance(v, tuple):
                todo.extend(v)
    return tuple(Binding(i, 'read', name, (1,)*_READS[name], 1, 1, 1)
                 for i, name in enumerate(sorted(used & _READS.keys()), 1))


def _closed_unit(unit, targets, ordered):
    # A bound, absent, literal TRY with no argument evaluation falls through.
    # Keep a real control edge and its source even if this is the only statement.
    ops = []
    for op in unit.ops:
        if op.kind in ('local-retry-point', 'local-retry-edge'):
            ops.append(op._replace(kind=op.kind.replace('retry-', '')))
        elif (ordered and op.kind in ('trycall', 'tryjump') and type(op.value) is Call and not op.value.args
                and op.value.name not in targets):
            ops.extend((op._replace(kind='if', value=1), op._replace(kind='end', value=None)))
        else:
            ops.append(op)
    # A literal trailer behind an unconditional top-level retry cannot execute.
    # No following label can enter the literal; retain its span on the edge.
    if (len(unit.ops) >= 2 and unit.ops[-2].kind == 'local-retry-edge' and
            ops[-1].kind == 'return' and type(ops[-1].value) is int and
            any(o.kind == 'return' for o in ops[:-2])):
        ops.pop()
    return replace(unit, ops=tuple(ops))

HEADER = Struct('<8sHHIQQQIIQ32s32s8s')
SECTION = Struct('<HHIQQII32s')
BLOCK = Struct('<IHBBQIIII32s')
ROUTE = Struct('<8I')
CATALOG = Struct('<HHI')
SOURCE = Struct('<I32sIIIQQ')
GRANT = Struct('<IIIBBHIq')
STRIDES = (64, 4, 4, 32, 8)
MAX_BLOCK = 262144
LIMIT = 171_000_000
MAGIC = b'ETWKJ001'
PUBLIC = 0xffffffff
TYPES = ('Void', 'I64', 'Text', 'Bool')


def frozen_table(name, count, digest):
    path = Path(os.environ.get('INPUT_ROOT', 'D:/AI_studio/ERATW-NEXT-inputs/phase-a')) / name
    raw = path.read_bytes()
    if sha256(raw).hexdigest() != digest:
        raise ValueError(f'PACK_DIGEST: frozen table drift: {path}')
    rows = list(csv.DictReader(io.StringIO(raw.decode('utf-8-sig'), newline='')))
    if len(rows) != count:
        raise ValueError(f'PACK_BOUNDS: frozen row count: {path}')
    return rows


@lru_cache(maxsize=1)
def routing_table():
    rows = frozen_table('02-routing-354.csv', 354,
                        '6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8')
    result = {'op': {}, 'type': {}, 'builtin': {}}
    for row in rows:
        bucket = result[row['类型']]
        bucket[row['旧标签']] = (len(bucket)+1, row['归属提案'] == '仅兼容侧')
    if tuple(map(len, result.values())) != (210, 48, 96):
        raise ValueError('PACK_DECODE: D1 duplicate or invalid IDs')
    return result


def _u(n):
    return pack('<I', n)


def _signature(args, result):
    return '(' + ','.join(TYPES[k] for k in args) + ')->' + TYPES[result]


def grant_digest(grants):
    trusted = bytearray()
    for b in grants:
        for part in (b.name, b.access, _signature(b.parameters, b.result)):
            raw = part.encode('utf-8')
            trusted += _u(len(raw)) + raw
        trusted += pack('<IBBH', b.id, b.mode, 1, b.permission)
    return sha256(trusted).digest()


def _host_parts(tables):
    """Hash trusted inputs, not descriptions read out of an incoming package."""
    items = {b'abi/core': sha256(b'ETWKJ001:1.0;Say,Branch,Pool,Interact,Effect,Return,Call;'
                                 b'Void,I64,Text,Bool,Read,Local,Operator,Pure,CoreCall;op=1..23;depth=64').digest(),
             b'abi/routes': sha256(b'domain,actorNO,author,eventClass,eventKey,variant;u32le;public=ffffffff').digest()}
    split = b'abi/bindings'
    items[split] = b''
    for path, digest in tables:
        key = path.encode('utf-8')
        if key in items or len(digest) != 32:
            raise ValueError('PACK_CAPABILITY: invalid table manifest')
        items[key] = digest
    keys = sorted(items)
    prefix = b''.join(_u(len(k)) + k + items[k] for k in keys if k <= split)
    suffix = b''.join(_u(len(k)) + k + items[k] for k in keys if k > split)
    return sha256(prefix), suffix


def host_digest(tables=(), grants=()):
    digest, suffix = _host_parts(tables)
    digest.update(grant_digest(grants))
    digest.update(suffix)
    return digest.digest()


def _records(rows):
    offsets = bytearray(_u(0))
    size = 0
    for row in rows:
        size += len(row)
        offsets += _u(size)
    return _u(len(rows)) + offsets + b''.join(rows)


def _pages(rows):
    page, size = [], 8
    for row in rows:
        if not row or len(row) + 12 > MAX_BLOCK:
            raise ValueError('PACK_BOUNDS: unsplittable record')
        if size + 4 + len(row) > MAX_BLOCK:
            yield page
            page, size = [], 8
        page.append(row)
        size += 4 + len(row)
    if page:
        yield page


def _assemble(blocks, boot, roots, catalog, caps, abi, *, metrics=None):
    """Seal independently stored pages, then descriptors, sections and directory."""
    deps, stored, descriptors = bytearray(), [], bytearray()
    offset = 448 + 64 * len(blocks) + sum(4 * len(d) for _, _, d in blocks)
    offset += len(boot) + len(roots) + len(catalog)
    index_size = offset
    sizes = [0]*8
    for number, (kind, raw, dependencies) in enumerate(blocks, 1):
        if not 0 < len(raw) <= MAX_BLOCK:
            raise ValueError(f'PACK_BOUNDS: block={number} size={len(raw)}')
        zipped = zlib.compress(raw)
        codec = int(len(zipped) < len(raw))
        page = zipped if codec else raw
        caps |= codec << 2
        descriptors += BLOCK.pack(number, kind, codec, 0, offset, len(page), len(raw),
                                  len(deps)//4, len(dependencies), sha256(page).digest())
        deps += b''.join(map(_u, dependencies))
        sizes[kind] += len(page)
        stored.append(page)
        offset += len(page)
    if metrics is not None:
        metrics.update(fileBytes=offset, coreBytes=sizes[1], compatBytes=sizes[2], textBytes=sizes[3],
                       indexBytes=index_size + sizes[4], metadataBytes=sum(sizes[5:]), blocks=len(blocks),
                       bootable=bool(boot and metrics.get('titleBound', True)), measuredWithinLimit=offset <= LIMIT)
        if not boot or not metrics.get('titleBound', True) or offset > LIMIT:
            return None  # Never emit a malformed or over-limit runtime file.
    if offset > LIMIT:
        raise ValueError(f'PACK_BOUNDS: stored package {offset} exceeds {LIMIT}')
    sections = (descriptors, deps, boot, roots, catalog)
    directory = bytearray()
    cursor = 448
    for kind, (stride, raw) in enumerate(zip(STRIDES, sections), 1):
        directory += SECTION.pack(kind, 0, len(raw)//stride, cursor, len(raw), stride, 0, sha256(raw).digest())
        cursor += len(raw)
    header = HEADER.pack(MAGIC, 1, 0, 0, offset, 128, len(directory), 5, len(blocks), caps,
                         sha256(directory).digest(), abi, bytes(8))
    return b''.join((header, directory, *sections, *stored))


class _Record:
    """Record positions are fixed before physical page and record IDs are assigned."""
    def __init__(self, node, signature, sources, texts):
        self.data = bytearray()
        self.links = []
        self.texts = texts
        entry = node.entry
        self.data += pack('<BBH', node.tag, entry.flags if entry else 0, len(sources))
        for source in sources:
            self.link(7, source)
        if entry:
            self.data += pack('<II', signature, len(entry.local_types)) + bytes(entry.local_types)
        v = node.value
        if node.tag == 1:
            self.template(v.template)
            self.data += pack('<IB', v.style, v.output_flags)
            self.link(1, v.next)
        elif node.tag == 2:
            self.data += _u(len(v.arms))
            for test, target in v.arms:
                self.expr(test)
                self.link(1, target)
            self.link(1, v.otherwise)
        elif node.tag == 3:
            self.data += pack('<II', v.draw_site, len(v.groups))
            for group, target in v.groups:
                self.data += _u(group)
                self.link(1, target)
        elif node.tag == 4:
            self.data += pack('<IBB', v.wait_id, v.kind, v.timing)
            self.template(v.prompt)
            self.expr(v.deadline)
            self.expr(v.default_value)
            self.data += _u(len(v.options))
            for o in v.options:
                self.data += _u(o.id)
                self.expr(o.value)
                self.template(o.label)
                self.link(1, o.target)
            for edge in (v.accepted, v.retry, v.expired, v.refresh):
                self.link(1, edge)
        elif node.tag in (5, 7):
            if node.tag == 5:
                self.data += _u(v.capability)
            else:
                self.link(1, v.target)
            self.data += _u(len(v.args))
            for arg in v.args:
                self.expr(arg)
            self.data += _u(v.destination)
            self.link(1, v.next)
        elif node.tag == 6:
            self.data.append(v.kind)
            self.expr(v.value)
            self.data.append(v.disposition)
        else:
            raise ValueError('PACK_DECODE: node tag')

    def link(self, kind, key):
        if key is not None:
            self.links.append((len(self.data), kind, key))
        self.data += bytes(8)

    def text(self, value):
        raw = value.encode('utf-8')
        self.link(3, self.texts.setdefault(raw, len(self.texts)) if raw else None)

    def template(self, parts):
        # Split only literal segments of the same template, never the Say or wait.
        parts = [piece for part in parts for piece in (
            [type(part)(1, raw.decode('utf-8'), part.format) for raw in _fragments(part.value.encode('utf-8'))]
            if part.tag == 1 and len(part.value) > (MAX_BLOCK-12)//4 else [part])]
        self.data += _u(len(parts))
        for p in parts:
            self.data.append(p.tag)
            if p.tag == 1:
                self.text(p.value)
            elif p.tag == 2:
                self.expr(p.value)
                self.data += _u(p.format)
            elif p.tag == 3:
                self.data += _u(p.value)
            else:
                raise ValueError('PACK_DECODE: segment')

    def expr(self, root):
        pending = [root]
        while pending:
            e = pending.pop()
            self.data.append(e.tag)
            if e.tag == 1:
                self.data += pack('<q', e.value)
            elif e.tag == 2:
                self.text(e.value)
            elif e.tag == 3:
                self.data.append(int(e.value))
            elif e.tag == 5:
                self.data += _u(e.value)
            elif e.tag in (4, 6, 7, 8):
                if e.tag == 8:
                    self.link(1, e.value)
                elif e.tag == 6:
                    self.data.append(e.value)
                else:
                    self.data += _u(e.value)
                self.data += _u(len(e.args))
                pending.extend(reversed(e.args))
            elif e.tag != 0:
                raise ValueError('PACK_DECODE: expression')


@dataclass(frozen=True)
class LegacyService:
    # Trusted offline, call-site specific permit, never deserialized from input.
    route: tuple
    binding: int
    path: str
    digest: str
    items: tuple  # ordered (Span, op label, tagged value) tuples


# The mount ships only these pinned, zero-argument instruction sites, not
# their enclosing procedures. IDs compact in D1 order, followed by sorted reads.
# Mirrors CompatDispatch.NativeSites. Neither the game nor the package supplies it.
_NATIVE_SITES = {
    'current-redraw': (36, 'QOL_KOJO_SELECTION', 'ERB/魔改内容/qol/qol_update.ERB',
                       '1f42e2289abc9258ed11aba9babe016a5bffe0be9b8ebebbec60f2e6a225bacd', Span(20, 784, 797)),
    'get-millisecond': (89, 'BATTLE_ATK', 'ERB/BATTLE.ERB',
                        'b167899aafca64cd823d6708d44263d3456f8ea3ec7f98a7187908cbe648fa2c', Span(86, 2439, 2453)),
    'stop-sound': (179, 'EVENTLOAD', 'ERB/SYSTEM.ERB',
                   '406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825', Span(42, 920, 929)),
}


def native_policy(names):
    names = set(names)
    grants, sites = [], []
    for name, (_, owner, path, digest, span) in _NATIVE_SITES.items():
        if name in names:
            n = len(grants)+1
            grants.append(Binding(n, 'compat', name, (), 0, 5, 4))
            route = ('system', PUBLIC, '', 'compat', name, f'{owner}:{span.line}')
            sites.append(LegacyService(route, n, path, digest, ((span, name, (0, None)),)))
    for name in sorted(names & _READS.keys()):
        grants.append(Binding(len(grants)+1, 'read', name, (1,)*_READS[name], 1, 1, 1))
    if len(names) != len(grants):
        raise ValueError('PACK_CAPABILITY: unavailable native endpoint')
    return tuple(grants), tuple(sites)


def native_sites(inventory, d1):
    # Check the linked, unblocked instruction, not a textual match in a rejected
    # function. A matching file alone never makes a callable service.
    if not inventory.linked:
        return ()
    eligible = set()
    for name, (op_id, owner, path, digest, span) in _NATIVE_SITES.items():
        if d1['op'].get(name) != (op_id, True):
            raise ValueError(f'PACK_CAPABILITY: D1 drift: {name}')
        for src, unit, cause in inventory.units:
            if (not cause and src.path == path and src.digest == digest and unit.source_name == owner
                    and not unit.issues and any(op.at == span and op.kind == name and op.value is None
                                                for op in unit.ops)):
                eligible.add(name)
    return native_policy(eligible)[1]


def native_profile(tables, abi):
    # Select only among independently defined profiles. Hash CSV once and reuse
    # the sorted suffix across the 2**7 small, fixed subsets. No binding from a
    # package, receipt or environment is used to create a grant.
    prefix, suffix = _host_parts(tables)
    names = (*_NATIVE_SITES, *sorted(_READS))
    for mask in range(1 << len(names)):
        grants, sites = native_policy(name for i, name in enumerate(names) if mask & (1 << i))
        digest = prefix.copy()
        digest.update(grant_digest(grants))
        digest.update(suffix)
        if digest.digest() == abi:
            return grants, sites
    raise ValueError('PACK_CAPABILITY: unapproved native profile or CSV mismatch')


def _legacy_value(value, services, symbols, texts, ids=None, refs=None):
    tag, arg = value
    if tag == 0 and arg is None:
        return b'\x00'
    if tag == 1 and type(arg) is int and -(1 << 63) <= arg < 1 << 63:
        return pack('<Bq', tag, arg)
    if tag == 2 and type(arg) is str:
        raw = arg.encode('utf-8')
        if b'\0' in raw or raw.startswith(b'\xef\xbb\xbf'):
            raise ValueError('PACK_DECODE: invalid legacy text')
        index = texts.setdefault(raw, len(texts)) if raw else None
        return pack('<BII', tag, *(refs[index] if raw and refs is not None else (0, 0)))
    if tag == 3 and type(arg) is bool:
        return bytes((3, arg))
    if tag == 6 and type(arg) is int and arg in services:
        return pack('<BI', tag, arg)
    if tag == 4 and type(arg) is tuple:
        return pack('<BI', tag, len(arg)) + b''.join(
            _legacy_value(v, services, symbols, texts, ids, refs) for v in arg)
    if tag == 5:
        label, members = arg
        number, allowed = routing_table()['type'].get(label, (0, False))
        if allowed and label != 'Builtin' and tuple(sorted(dict(members))) == tuple(k for k, _ in members):
            buf = bytearray(pack('<BHI', tag, number, len(members)))
            for field, child in members:
                if not field or not field.isidentifier():
                    raise ValueError('PACK_CAPABILITY: invalid legacy field')
                symbols.add((10, field))
                buf += _u(ids[10, field] if ids is not None else 0)
                buf += _legacy_value(child, services, symbols, texts, ids, refs)
            return bytes(buf)
    raise ValueError('PACK_CAPABILITY: unapproved legacy value or target')


def _legacy_pages(entries, services, symbols, texts, ids, add):
    text_refs = add(3, texts)
    sources, rows = {}, []
    for entry in entries:
        for span, _, _ in entry.items:
            key = (ids[7, entry.path], bytes.fromhex(entry.digest), span.line, span.line, 1, span.start, span.stop)
            sources.setdefault(key, len(sources))
    refs = add(7, (SOURCE.pack(*key) for key in sources))
    for entry in entries:
        items, origins = bytearray(), []
        for span, label, value in entry.items:
            key = (ids[7, entry.path], bytes.fromhex(entry.digest), span.line, span.line, 1, span.start, span.stop)
            origin = pack('<II', *refs[sources[key]])
            origins.append(origin)
            items += pack('<H', routing_table()['op'][label][0]) + origin
            items += _legacy_value(value, services, symbols, texts, ids, text_refs)
        rows.append(pack('<BBH', 1, 0, len(origins)) + b''.join(origins) +
                    pack('<II', entry.binding, len(origins)) + items)
    return add(2, rows)


def encode_programs(programs, provenance, *, grants=(), tables=(), routes=None,
                    inventory=None, metrics=None, compat=()):
    """provenance[logical block][span] contains ordered (path, digest, span) origins.
    Explicit (key, source label) pairs resolve to W2 entries before physical relocation.
    """
    programs = tuple(programs)
    grants = tuple(grants)
    entries = {p.source_name.casefold(): NodeRef(p.block, p.entry) for p in programs}
    mapped = {('system', PUBLIC, '', 'scene', name.upper(), ''): ref for name, ref in entries.items()
              if name in ('system_title', 'system_loadend')}
    for key, target in routes or ():
        if (not isinstance(key, tuple) or len(key) != 6 or type(key[1]) is not int or
                not 0 <= key[1] <= PUBLIC or not all(isinstance(key[j], str) for j in (0, 2, 3, 4, 5)) or
                not isinstance(target, str) or key in mapped or target.casefold() not in entries):
            raise ValueError(f'PACK_ROUTE: invalid/duplicate key or unresolved entry {key}: {target}')
        mapped[key] = entries[target.casefold()]
    routes = mapped
    title = ('system', PUBLIC, '', 'scene', 'SYSTEM_TITLE', '')
    if title not in routes and metrics is None:
        raise ValueError('PACK_ROUTE: missing SYSTEM_TITLE')
    symbols, legacy_texts = set(), {}
    compat = tuple(compat)
    services = {g.id for g in grants if g.mode == 5 and g.permission == 4}
    if (compat or services) and native_policy(b.name for b in grants) != (grants, compat):
        raise ValueError('PACK_CAPABILITY: unapproved service descriptor or site')
    if services != {entry.binding for entry in compat} or any(g.mode == 5 and g.permission != 4 for g in grants):
        raise ValueError('PACK_CAPABILITY: missing exact service permit')
    for number, entry in enumerate(compat, 1):
        if (entry.route in routes or entry.route == title or not 0 < len(entry.items) <= 65535 or
                len(bytes.fromhex(entry.digest)) != 32):
            raise ValueError('PACK_ROUTE: invalid legacy service')
        routes[entry.route] = NodeRef(0, number)  # relocation key only, never written
        symbols.add((7, entry.path))
        for span, label, value in entry.items:
            if not routing_table()['op'].get(label, (0, False))[1]:
                raise ValueError(f'PACK_CAPABILITY: not a legacy op: {label}')
            _legacy_value(value, services, symbols, legacy_texts)
    for domain, actor, author, event_class, event_key, variant in routes:
        symbols.update((role, text) for role, text in enumerate((domain, author, event_class, event_key, variant), 1) if text)
    for p in programs:
        symbols.add((8, _signature(p.parameters, p.result)))
        for refs in provenance[p.block].values():
            symbols.update((7, path) for path, _, _ in refs)
    for b in grants:
        symbols.update(((6, b.name), (8, _signature(b.parameters, b.result))))
    if inventory is not None:
        symbols.update((7, path) for path in inventory.retained)
        symbols.update((7, path) for path, _ in inventory.source_ranges)
    ids = {key: i for i, key in enumerate(sorted(symbols), 1)}
    def symbol_rows():
        for (role, text), n in ids.items():
            raw = text.encode('utf-8')
            yield pack('<IBI', n, role, len(raw)) + raw

    blocks, catalog, roots = [], bytearray(), bytearray()
    def add(kind, rows):
        refs = {}
        for page in _pages(rows):
            block = len(blocks) + 1
            if kind >= 5:
                catalog.extend(CATALOG.pack(kind-4, 0, block))
            for i in range(1, len(page)+1):
                refs[len(refs)] = (block, i)
            blocks.append((kind, _records(page), ()))
        return refs

    add(5, symbol_rows())
    add(6, (GRANT.pack(b.id, ids[6, b.name], ids[8, _signature(b.parameters, b.result)],
                       b.mode, 1, b.permission, 0, 0) for b in grants))
    locations = {}
    pages = []
    caps = 33 | (16 if any(b.mode == 3 for b in grants) else 0)
    if compat:
        caps |= 2
        refs = _legacy_pages(compat, services, symbols, legacy_texts, ids, add)
        locations.update((NodeRef(0, i+1), ref) for i, ref in refs.items())
    # Coalesce small units, never across a book/boot boundary. References are
    # relocated once all pages have physical block IDs, including recursion.
    sources, texts, records, logical = {}, {}, [], []
    owner = None
    def flush():
        pools = {7: add(7, (SOURCE.pack(*key) for key in sources)), 3: add(3, texts), 1: locations}
        pos = 0
        for page in _pages(r.data for r in records):
            block = len(blocks) + 1
            blocks.append(None)
            pages.append((block, records[pos:pos+len(page)], pools))
            for i in range(1, len(page)+1):
                locations[logical[pos+i-1]] = (block, i)
            pos += len(page)
        records.clear()
        sources.clear()
        texts.clear()
        logical.clear()
    used = set()
    for p in programs:
        family = p.block if inventory is None else inventory.get_owner(p.block)
        if records and (owner != family or len(records) >= 4096):
            flush()
        owner = family
        signature = ids[8, _signature(p.parameters, p.result)]
        for index, node in enumerate(p.nodes, 1):
            refs = []
            for span in node.sources:
                for path, digest, at in provenance[p.block][span]:
                    key = (ids[7, path], bytes.fromhex(digest), at.line, at.line, 1, at.start, at.stop)
                    refs.append(sources.setdefault(key, len(sources)))
                    if inventory is not None:
                        used.add((path, at.line))
            if not 1 <= len(refs) <= 65535:
                raise ValueError('PACK_DECODE: source count')
            if node.tag == 4 and node.value.timing:
                caps |= 8
            records.append(_Record(node, signature, refs, texts))
            logical.append(NodeRef(p.block, index))
    if records:
        flush()
    if inventory is not None:
        _archive(inventory, ids, used, add, metrics)
    for block, records, pools in pages:
        for record in records:
            for offset, kind, key in record.links:
                if key not in pools[kind]:
                    raise ValueError(f'PACK_DECODE: unresolved reference {key}')
                pack_into('<II', record.data, offset, *pools[kind][key])
        # References are symbolic until their target is used, not eager dependencies.
        blocks[block-1] = (1, _records([r.data for r in records]), ())
    rows = []
    for (domain, actor, author, event_class, event_key, variant), ref in routes.items():
        if ref not in locations or not domain or not event_class or not event_key:
            raise ValueError('PACK_ROUTE: missing route field or target')
        rows.append((ids[1, domain], actor, ids.get((2, author), 0), ids[3, event_class],
                     ids[4, event_key], ids.get((5, variant), 0), *locations[ref]))
    rows.sort()
    for pos in range(0, len(rows), MAX_BLOCK//32):
        page = rows[pos:pos+MAX_BLOCK//32]
        roots += ROUTE.pack(*page[0][:6], len(blocks)+1, len(page))
        blocks.append((4, b''.join(ROUTE.pack(*row) for row in page), ()))
    boot = _u(locations[routes[title]][0]) if title in routes else b''
    return _assemble(blocks, boot, roots, catalog, caps, host_digest(tables, grants), metrics=metrics)


def encode_build(build, ordered, origins, *, routes=(), grants=()):
    if build.symbols.shared or any(u.private for _, u in ordered):
        raise ValueError('SPEC_CONFLICT: no trusted storage layout for these declarations')
    targets = {u.name for group in build.files.values() for u in group}
    programs = lower_units((_closed_unit(u, targets, build.engine_order) for _, u in ordered),
                           bindings=grants)
    provenance = {}
    for p, (index, u) in zip(programs, ordered):
        source = build.manifest[index]
        spans = {}
        for i, op in enumerate(u.ops):
            refs = [(source.path, source.digest, op.at)]
            for record in origins[u.name]:
                other = build.manifest[record['source']]
                refs.append((other.path, other.digest, type(op.at)(*record['ops'][i])))
            if spans.setdefault(op.at, refs) != refs:
                raise ValueError('SPEC_CONFLICT: ambiguous projected origins')
        if (len(u.ops) >= 2 and u.ops[-2].kind == 'local-retry-edge' and
                u.ops[-1].kind == 'return' and p.nodes[-1].tag == 2):
            spans[u.ops[-2].at].extend(spans[u.ops[-1].at])
        provenance[p.block] = spans
    return encode_programs(programs, provenance, tables=runtime_tables(build), routes=routes, grants=grants)


def _fragments(raw):
    # 12 B record framing. UTF-8 continuation bytes stay with their lead byte.
    while len(raw) > MAX_BLOCK-12:
        end = MAX_BLOCK-12
        while raw[end] & 192 == 128:
            end -= 1
        yield raw[:end]
        raw = raw[end:]
    if raw:
        yield raw


def _archive(inventory, ids, used, add, metrics):
    digests = {s.path: bytes.fromhex(s.digest) for s in inventory.manifest}
    # Source intervals are real kind-7 rows, never callable stubs. Identical
    # D3/D6 ranges have one physical record and separate accounting reasons.
    ranges = {}
    for (path, first), (last, start, end) in inventory.source_ranges.items():
        ranges.setdefault(path, []).append((first, last, start, end))
    total = 0
    merged = []
    for path, values in ranges.items():
        prev = 0
        for first, last, start, end in sorted(values):
            total += max(0, end-max(prev, start))
            prev = max(prev, end)
            merged.append(SOURCE.pack(ids[7, path], digests[path], first, last, 1, start, end))
    add(7, merged)
    count = reused = retained = pending = 0
    for path, rows in inventory.retained.items():
        pool, sources = {}, []
        spans = sorted(ranges.get(path, ()), reverse=True)
        until = 0
        for line, start, end, raw in rows:
            if (path, line) in used:
                continue
            while spans and spans[-1][0] <= line:
                until = max(until, spans.pop()[1])
            if line <= until:
                pending += len(raw)
            sources.append(SOURCE.pack(ids[7, path], digests[path], line, line, 1, start, end))
            count += 1
            for part in _fragments(raw):
                if part in pool:
                    reused += len(part)
                else:
                    pool[part] = None
                    retained += len(part)
        add(3, pool)
        add(7, sources)
    metrics.update(gapSourceBytes=total, retainedLines=count, retainedTextRawBytes=retained,
                   retainedTextReuseBytes=reused, gapLiteralBytesBeforeReuse=pending)


def full_layout(inventory, d1, *, compat=(), grants=()):
    """Use W2's linker primitives so a failed unit taints its callers, not unrelated books."""
    from collections import Counter, defaultdict, deque
    from .kojo_core import _bindings, _Target, _compile, I64, TEXT, VOID
    from .terms import calls, is_text
    from .pack import _anchor_projected_spans
    names = Counter(u.name for _, u, _ in inventory.units)
    keys = Counter(inventory.events.values())
    if compat and (tuple(compat) != native_sites(inventory, d1) or any(s.route in keys for s in compat)):
        raise ValueError('PACK_CAPABILITY: unresolved or conflicting legacy site')
    targets, signatures, failed, reverse = {}, {}, {}, defaultdict(set)
    denied = Counter()
    for block, (src, u, cause) in enumerate(inventory.units, 1):
        if not cause and (not u.ops or u.adapted_return or names[u.name] != 1):
            cause = 'incomplete or ambiguous declaration'
        if not cause and u.private:
            cause = 'SPEC_CONFLICT: private storage layout not granted'
        if cause:
            failed[block] = cause
            continue
        u = _closed_unit(_anchor_projected_spans(u, src.path), names, inventory.linked)
        params = tuple(TEXT if is_text(p.dest) else I64 for p in u.params)
        result = TEXT if u.returns == 'str' else I64 if u.method or any(
            o.kind == 'return' for o in u.ops) else VOID
        signature = signatures.setdefault((params, result), len(signatures)+1)
        targets[u.name] = _Target(u, block, signature, params, result)
    reads = read_requirements((t.block, t.unit) for t in targets.values())
    bindings, permits = native_policy([b.name for b in reads] + [s.items[0][1] for s in compat])
    if (grants and tuple(grants) != bindings) or tuple(compat) != permits:
        raise ValueError('PACK_CAPABILITY: unexpected native grants or sites')
    trusted = _bindings(b for b in bindings if b.mode != 5)
    compiled = {}
    for t in targets.values():
        try:
            for op in t.unit.ops:
                for call in calls(op.value):
                    callee = targets.get(call.name.casefold())
                    if callee:
                        reverse[callee.block].add(t.block)
            compiled[t.block] = _compile(t, targets, trusted)
        except (ValueError, RecursionError) as exc:
            failed[t.block] = str(exc)
            for op in t.unit.ops:
                if d1['op'].get(op.kind, (0, False))[1]:
                    denied[op.kind] += 1
    queue = deque(failed)
    while queue:
        child = queue.popleft()
        for parent in reverse[child]:
            if parent not in failed:
                failed[parent] = f'blocked dependency: {inventory.units[child-1][1].name}'
                queue.append(parent)
    title_failure = 'missing SYSTEM_TITLE declaration'
    provenance, routes, programs = {}, [], []
    for block, (src, u, cause) in enumerate(inventory.units, 1):
        loc = src.path, u.header.line
        if block in failed:
            if not cause:
                inventory.blocked.append((*loc, failed[block]))
            if u.name == 'system_title':
                title_failure = f'{src.path}:{u.header.line}: {failed[block]}'
            continue
        program = compiled[block]
        programs.append(program)
        spans = {op.at: [(src.path, src.digest, op.at)] for op in targets[u.name].unit.ops}
        if len(u.ops) >= 2 and u.ops[-2].kind == 'local-retry-edge' and u.ops[-1].at not in spans:
            spans[u.ops[-2].at].append((src.path, src.digest, u.ops[-1].at))
        provenance[block] = spans
        key = inventory.events.get(loc)
        if key:
            if keys[key] == 1 and not program.parameters and key[2]:
                routes.append((key, program.source_name))
            else:
                inventory.blocked.append((*loc, 'ambiguous author/event or parameterized route'))
    title = next((p for p in programs if p.source_name.casefold() == 'system_title'), None)
    if title and title.parameters:
        title_failure = 'parameterized SYSTEM_TITLE'
    if not inventory.linked:
        title_failure = 'global binding failed; local graphs for measurement only: ' + title_failure
    bound = bool(inventory.linked and title and not title.parameters)
    pending = set(keys) - {key for key, _ in routes}
    # Independently paged raw fallback for the known extra route surface.
    # No fabricated DataRef or executable record for an unresolved target.
    route_bytes = len(pending) * ROUTE.size
    pages = (route_bytes + MAX_BLOCK-1)//MAX_BLOCK
    route_symbols = {(role, text) for d, _, a, c, e, v in pending
                     for role, text in enumerate((d, a, c, e, v), 1) if text}
    symbol_pages = list(_pages(pack('<IBI', i, role, len(raw)) + raw
                               for i, (role, text) in enumerate(sorted(route_symbols), 1)
                               for raw in (text.encode('utf-8'),)))
    symbol_bound = sum(len(_records(page)) + BLOCK.size + CATALOG.size for page in symbol_pages)
    # Unit failures alone form the denominator. A file diagnostic or a route
    # lacking a dispatch key is not another failed compilation unit.
    unit_failures = Counter(failed.values())
    metrics = dict(titleBound=bound, titleFailure=None if bound else title_failure,
                   unitFailures=dict(unit_failures),
                   linked=inventory.linked, units=len(inventory.units), compiledUnits=len(programs),
                   blockedUnits=len(failed), routedEvents=len(routes), pendingRouteKeys=len(pending),
                   pendingRouteRecordsBytes=route_bytes, pendingRouteRawBudget=route_bytes +
                   pages*(BLOCK.size + ROUTE.size) + symbol_bound, compatCandidates=dict(denied),
                   unknownIncrement='unbound behavior, remaining text and changes to shared pages',
                   totalUpperBound=None, sizeAccepted=False)
    data = encode_programs(programs, provenance, routes=routes, grants=bindings, compat=compat,
                           tables=runtime_tables(inventory), inventory=inventory, metrics=metrics)
    return data if bound else None, metrics, bindings


def runtime_tables(build):
    # Only CSV/ and CSV/Chara are mounted by launch. ERB/resources are provenance.
    return (('CSV/' + s.path.split('/', 1)[1], bytes.fromhex(s.digest)) for s in build.manifest
            if s.kind == 'csv' and s.path[:4].casefold() == 'csv/')
