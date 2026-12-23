"""Offline ETWKJ001 writer. Inputs are linked W2 programs, never serialized legacy IR."""
from __future__ import annotations

from hashlib import sha256
from struct import Struct, pack, pack_into
import zlib

from .kojo_core import NodeRef, lower_units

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


def _u(n):
    return pack('<I', n)


def _signature(args, result):
    return '(' + ','.join(TYPES[k] for k in args) + ')->' + TYPES[result]


def host_digest(tables=(), grants=()):
    """Hash trusted inputs, not descriptions read out of an incoming package."""
    items = {b'abi/core': sha256(b'ETWKJ001:1.0;Say,Branch,Pool,Interact,Effect,Return,Call;'
                                 b'Void,I64,Text,Bool,Read,Local,Operator,Pure,CoreCall;op=1..23;depth=64').digest(),
             b'abi/routes': sha256(b'domain,actorNO,author,eventClass,eventKey,variant;u32le;public=ffffffff').digest()}
    trusted = bytearray()
    for b in grants:
        for part in (b.name, b.access, _signature(b.parameters, b.result)):
            raw = part.encode('utf-8')
            trusted += _u(len(raw)) + raw
        trusted += pack('<IBBH', b.id, b.mode, 1, b.permission)
    items[b'abi/bindings'] = sha256(trusted).digest()
    for path, digest in tables:
        key = path.encode('utf-8')
        if key in items or len(digest) != 32:
            raise ValueError('PACK_CAPABILITY: invalid table manifest')
        items[key] = digest
    return sha256(b''.join(_u(len(k)) + k + items[k] for k in sorted(items))).digest()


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


def _assemble(blocks, boot, roots, catalog, caps, abi):
    """Seal independently stored pages, then descriptors, sections and directory."""
    deps, stored, descriptors = bytearray(), [], bytearray()
    offset = 448 + 64 * len(blocks) + sum(4 * len(d) for _, _, d in blocks)
    offset += len(boot) + len(roots) + len(catalog)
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
        stored.append(page)
        offset += len(page)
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


def encode_programs(programs, provenance, *, grants=(), tables=(), routes=None):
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
    if title not in routes:
        raise ValueError('PACK_ROUTE: missing SYSTEM_TITLE')
    symbols = set()
    for domain, actor, author, event_class, event_key, variant in routes:
        symbols.update((role, text) for role, text in enumerate((domain, author, event_class, event_key, variant), 1) if text)
    for p in programs:
        symbols.add((8, _signature(p.parameters, p.result)))
        for refs in provenance[p.block].values():
            symbols.update((7, path) for path, _, _ in refs)
    for b in grants:
        symbols.update(((6, b.name), (8, _signature(b.parameters, b.result))))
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
    for p in programs:
        signature = ids[8, _signature(p.parameters, p.result)]
        sources, texts, records = {}, {}, []
        for node in p.nodes:
            refs = []
            for span in node.sources:
                for path, digest, at in provenance[p.block][span]:
                    key = (ids[7, path], bytes.fromhex(digest), at.line, at.line, 1, at.start, at.stop)
                    refs.append(sources.setdefault(key, len(sources)))
            if not 1 <= len(refs) <= 65535:
                raise ValueError('PACK_DECODE: source count')
            if node.tag == 4 and node.value.timing:
                caps |= 8
            records.append(_Record(node, signature, refs, texts))
        # Per-unit pools avoid making the title refer to character-private text.
        pools = {7: add(7, (SOURCE.pack(*key) for key in sources)), 3: add(3, texts), 1: locations}
        pos = 0
        for page in _pages(r.data for r in records):
            block = len(blocks) + 1
            blocks.append(None)
            pages.append((block, records[pos:pos+len(page)], pools))
            for i in range(1, len(page)+1):
                locations[NodeRef(p.block, pos+i)] = (block, i)
            pos += len(page)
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
    return _assemble(blocks, _u(locations[routes[title]][0]), roots, catalog, caps, host_digest(tables, grants))


def encode_build(build, ordered, origins, *, routes=(), grants=()):
    if build.symbols.shared or any(u.private for _, u in ordered):
        raise ValueError('SPEC_CONFLICT: no trusted storage layout for these declarations')
    programs = lower_units((u for _, u in ordered), bindings=grants)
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
        provenance[p.block] = spans
    return encode_programs(programs, provenance, tables=runtime_tables(build), routes=routes, grants=grants)


def runtime_tables(build):
    # Only CSV/ and CSV/Chara are mounted by launch. ERB/resources are provenance.
    return (('CSV/' + s.path.split('/', 1)[1], bytes.fromhex(s.digest)) for s in build.manifest
            if s.kind == 'csv' and s.path[:4].casefold() == 'csv/')
