"""ETWKJ001 independent structural readback. This is not a host acceptance receipt."""
from __future__ import annotations

from bisect import bisect_right
from hashlib import sha256
from io import BytesIO
from struct import unpack_from, iter_unpack
import zlib

from .binary_pack import (HEADER, SECTION, BLOCK, ROUTE, CATALOG, SOURCE, GRANT, STRIDES,
                          MAX_BLOCK, MAGIC, LIMIT, TYPES, host_digest, _DISPATCH, dispatch_name, dispatch_signature,
                          WIDE_OWNERS, system_source, _NATIVE_SITES)
from .builtin_rules import VARIABLE_READS
from .terms import pure_signature


def _need(ok, code='PACK_DECODE', detail=''):
    if not ok:
        raise ValueError(f'{code}: {detail}')


def _digest(data, expected, detail):
    _need(sha256(data).digest() == expected, 'PACK_DIGEST', detail)


def _ids(data):
    return tuple(row[0] for row in iter_unpack('<I', data))


def records(raw):
    _need(len(raw) >= 12, 'PACK_BOUNDS', 'record table')
    n, = unpack_from('<I', raw)
    start = 8 + 4*n
    _need(n > 0 and start <= len(raw), 'PACK_BOUNDS', 'record count')
    offsets = _ids(raw[4:start])
    _need(offsets[0] == 0 and offsets[-1] == len(raw)-start, detail='record extent')
    for a, b in zip(offsets, offsets[1:]):
        _need(a < b <= len(raw)-start, 'PACK_BOUNDS', 'record offsets')
        yield raw[start+a:start+b]


class PackageView:
    """Caller owns the stable read-only stream. Cold reopen requires a trusted prior identity."""
    def __init__(self, stream, identity):
        self._open(stream)
        _need(all(identity.get(k) == v for k, v in self.header_identity.items()), 'PACK_DIGEST', 'cold identity')
        for n in self.boot:
            self.block(n)
        for n, row in self.blocks.items():
            if row[1] == 6:
                self.block(n)

    def _read(self, pos, size):
        _need(pos + size <= self.size, 'PACK_BOUNDS', f'offset={pos} bytes={size}')
        self.stream.seek(pos)
        data = self.stream.read(size)
        _need(len(data) == size, 'PACK_BOUNDS', f'truncated offset={pos}')
        return data

    def _open(self, stream):
        self.stream = stream
        self.size = stream.seek(0, 2)
        raw = self._read(0, 128)
        magic, major, minor, flags, size, start, length, sections, count, caps, directory_hash, abi, tail = HEADER.unpack(raw)
        _need((magic, major, minor) == (MAGIC, 1, 0), 'PACK_VERSION', 'header')
        _need(size == self.size <= LIMIT and start == 128 and length == 320 and sections == 5 and count,
              'PACK_BOUNDS', 'header')
        _need(not flags and not any(tail), detail='reserved header fields')
        _need(caps & 33 == 33 and not caps & ~63, 'PACK_CAPABILITY', 'requiredCaps')
        self.caps, self.abi = caps, abi
        self.header_identity = dict(format='ETWKJ001', fileBytes=size, headerSha256=sha256(raw).hexdigest(),
                                    dirSha256=directory_hash.hex(), hostAbiAndTablesSha256=abi.hex())
        directory = self._read(start, 320)
        _digest(directory, directory_hash, 'directory')
        offset, contents = 448, []
        for i, row in enumerate(SECTION.iter_unpack(directory), 1):
            kind, reserved, n, pos, length, stride, extra, digest = row
            _need(kind == i and not reserved and not extra, detail=f'section={i}')
            _need(stride == STRIDES[i-1] and pos == offset and n*stride == length,
                  'PACK_BOUNDS', f'section={i} offset={pos}')
            chunk = self._read(pos, length)
            _digest(chunk, digest, f'section={i} offset={pos}')
            contents.append(chunk)
            offset += length
        desc, deps, boot, roots, catalog = contents
        self.catalog = catalog
        self.blocks, self.deps = {}, _ids(deps)
        _need(len(desc) == count*64, 'PACK_BOUNDS', 'block count')
        dep_end = 0
        for i, row in enumerate(BLOCK.iter_unpack(desc), 1):
            n, kind, codec, reserved, pos, stored, decoded, begin, length, digest = row
            _need(n == i and 1 <= kind <= 7 and not reserved and codec in (0, 1), detail=f'block={i}')
            _need(pos == offset and 1 <= stored <= MAX_BLOCK and 1 <= decoded <= MAX_BLOCK
                  and (stored < decoded if codec else stored == decoded)
                  and begin == dep_end and begin+length <= len(self.deps),
                  'PACK_BOUNDS', f'block={i} offset={pos}')
            _need((not codec or caps & 4) and (kind != 2 or caps & 2), 'PACK_CAPABILITY', f'block={i}')
            last = 0
            dep_end = begin + length
            for dep in self.deps[begin:dep_end]:
                _need(last < dep <= count and dep != i, detail=f'dependency block={i}')
                last = dep
            self.blocks[n] = row
            offset += stored
        _need(offset == size and dep_end == len(self.deps), 'PACK_BOUNDS', 'file extent')
        self.boot = _ids(boot)
        _need(self.boot and len(set(self.boot)) == len(self.boot) and set(self.boot) <= self.blocks.keys(),
              detail='BOOT')
        self.roots = tuple(ROUTE.iter_unpack(roots))
        self.keys = tuple(r[:6] for r in self.roots)
        _need(self.keys and all(a < b for a, b in zip(self.keys, self.keys[1:])) and
              all(1 <= r[7] <= 8192 for r in self.roots) and
              sorted(r[6] for r in self.roots) == [n for n, r in self.blocks.items() if r[1] == 4],
              'PACK_ROUTE', 'root pages')
        expected = sorted((r[1]-4, 0, n) for n, r in self.blocks.items() if r[1] >= 5)
        _need(list(CATALOG.iter_unpack(catalog)) == expected, detail='catalog coverage')

    def block(self, number):
        _need(number in self.blocks, 'PACK_BOUNDS', f'block={number}')
        _, kind, codec, _, pos, stored, decoded, _, _, digest = self.blocks[number]
        where = f'block={number} offset={pos}'
        raw = self._read(pos, stored)
        _digest(raw, digest, where)
        if codec:
            z = zlib.decompressobj()
            try:
                raw = z.decompress(raw, decoded+1)
            except zlib.error as exc:
                raise ValueError(f'PACK_DECODE: {where}: {exc}') from exc
            _need(z.eof and not z.unused_data and not z.unconsumed_tail and len(raw) == decoded, detail=where)
        if kind == 4:
            _need(len(raw) % 32 == 0, 'PACK_ROUTE', where)
        else:
            for _ in records(raw):
                pass
        return raw

    def leaf(self, page):
        root = self.roots[page]
        rows = tuple(ROUTE.iter_unpack(self.block(root[6])))
        _need(len(rows) == root[7] and rows[0][:6] == root[:6] and
              all(a[:6] < b[:6] for a, b in zip(rows, rows[1:])) and
              (page+1 == len(self.keys) or rows[-1][:6] < self.keys[page+1]),
              'PACK_ROUTE', f'leaf block={root[6]}')
        return rows

    def layout(self):
        from .binary_pack import layout_bytes
        sizes = [0]*8
        for row in self.blocks.values():
            sizes[row[1]] += row[5]
        return layout_bytes(self.blocks[1][4], sizes, len(self.blocks))

    def routes(self):
        """Decode six-part keys from symbol pages and actual leaf rows, including unsigned authors."""
        graph = _Graph(self, ())
        for block, row in self.blocks.items():
            if row[1] == 5:
                for value in records(self.block(block)):
                    graph.catalog_record(5, value)
        for page in range(len(self.keys)):
            for row in self.leaf(page):
                d, a, c, e, v = graph.route_symbols(row)
                yield (d, row[1], a, c, e, v), row[6:]

    def resolve(self, key):
        page = bisect_right(self.keys, key)-1
        if page < 0:
            return None
        rows = self.leaf(page)
        i = bisect_right(rows, key, key=lambda row: row[:6])-1
        return rows[i][6:] if i >= 0 and rows[i][:6] == key else None


class _Cursor:
    def __init__(self, data):
        self.data, self.pos = data, 0

    def take(self, n):
        p = self.pos
        _need(p+n <= len(self.data), 'PACK_BOUNDS', f'record offset={p}')
        self.pos += n
        return self.data[p:self.pos]

    def u(self, n=4):
        return int.from_bytes(self.take(n), 'little')

    def ref(self):
        return self.u(), self.u()

    def done(self):
        _need(self.pos == len(self.data), detail=f'trailing record bytes offset={self.pos}')


def _operator(op, args):
    _need(1 <= op <= 23 and len(args) == (1 if op in (14, 15, 20) else 3 if op == 16 else 2))
    if op in (6, 7):
        _need(args[0] == args[1] != 0)
        return 3
    if op == 16:
        _need(args[0] == 3 and args[1] == args[2] != 0)
        return args[1]
    expected = 3 if op in (12, 13, 14) else 2 if op == 23 else 1
    _need(all(v == expected for v in args), detail='operand types')
    return 3 if 8 <= op <= 14 else expected


class _Graph:
    def __init__(self, view, grants, observe=None):
        self.observe = observe
        self.view, self.grants = view, grants
        self.symbols, self.signatures, self.bindings = {}, {}, {}
        self.nodes, self.entries, self.counts = {}, {}, {}
        self.sources = sha256()
        self.paths = {}
        self.wide = any(g.name.startswith('wide.') for g in grants)
        self.source_classes, self.wide_decls, self.owners = {}, {}, {}
        self.foreign, self.large, self.parents = set(), set(), {}
        self.barriers = set()

    def symbol(self, n, role):
        _need(n in self.symbols and self.symbols[n][0] == role, detail=f'symbol={n} role={role}')
        return self.symbols[n][1]

    def route_symbols(self, row):
        return tuple(self.symbol(n, role) if n or role not in (2, 5) else ''
                     for role, n in enumerate((row[0], *row[2:6]), 1))

    def data_ref(self, key, kind):
        b, r = key
        if kind == 3 and key == (0, 0):
            return
        _need(0 < r <= self.counts.get(b, 0) and self.view.blocks[b][1] == kind, detail=f'reference={key}')

    def catalog_record(self, kind, data):
        if kind == 5:
            r = _Cursor(data)
            n, role = r.u(), r.u(1)
            text = r.take(r.u()).decode('utf-8')
            r.done()
            _need(n == len(self.symbols)+1 and 1 <= role <= 10 and text and not text.startswith('\ufeff')
                  and '\x00' not in text and
                  (n == 1 or self.symbols[n-1] < (role, text)), detail='symbol order')
            self.symbols[n] = role, text
            if role == 8:
                args, sep, result = text.partition(')->')
                _need(sep and args.startswith('(') and result in TYPES, detail='signature')
                params = args[1:].split(',') if args[1:] else []
                _need(all(p in TYPES[1:] for p in params), detail='parameter types')
                self.signatures[n] = tuple(TYPES.index(p) for p in params), TYPES.index(result)
        elif kind == 6:
            _need(len(data) == GRANT.size)
            n, name, sig, mode, scope, perm, owner, limit = GRANT.unpack(data)
            _need(n == len(self.bindings)+1 and sig in self.signatures and 1 <= mode <= 7 and
                  1 <= scope <= 5 and perm <= 7 and limit >= 0, detail='binding')
            _need(0 < n <= len(self.grants), 'PACK_CAPABILITY', f'no trusted binding={n}')
            grant = self.grants[n-1]
            _need((n, self.symbol(name, 6), self.signatures[sig], mode, scope, perm, owner, limit) ==
                  (grant.id, grant.name, (grant.parameters, grant.result), grant.mode, grant.scope, grant.permission, grant.owner, grant.limit)
                  and (mode != 5 or self.view.caps & 2)
                  and (mode != 3 or self.view.caps & 16), 'PACK_CAPABILITY', f'binding={n}')
            if grant.name in VARIABLE_READS:
                _need(grant.access == 'pure' and pure_signature(grant.name) == self.signatures[sig]
                      and (mode, scope, perm, owner, limit) == (1, 1, 4, 0, 0),
                      'PACK_CAPABILITY', 'native variable query')
            if grant.name == 'GETANIMETIMER':
                _need(grant.access == 'pure' and self.signatures[sig] == ((), 1)
                      and (mode, scope, perm, owner, limit) == (1, 1, 4, 0, 0),
                      'PACK_CAPABILITY', 'animation timer')
            if grant.name.startswith(('host.boot22.', 'qol.w52.boot22_sprite.', 'qol.w52.boot22_list.')):
                from .w3_boot22_io_gfx import PINS, SPRITE, LIST_ARGS, BAD_CONTINUE, PLAYER_INPUT, TIMER_WRITE
                shape = ((2,), 1) if grant.name.startswith(SPRITE + '.') else ((), 0)
                if grant.name in LIST_ARGS:
                    shape = (LIST_ARGS[grant.name], 1)
                if grant.name in (PLAYER_INPUT, TIMER_WRITE):
                    shape = ((1,), 0)
                expected_mode = 4 if grant.name in LIST_ARGS or grant.name in (BAD_CONTINUE, PLAYER_INPUT) else 6
                _need(grant.name in PINS and grant.access == 'effect' and self.signatures[sig] == shape
                      and (mode, scope, perm, owner, limit) == (expected_mode, 1, 4, 0, 0),
                      'PACK_CAPABILITY', 'boot22 effect')
            if grant.name == 'host.dt_ids':
                _need(grant.access == 'effect' and self.signatures[sig] == ((2, 2, 2), 2)
                      and (mode, scope, perm, owner, limit) == (4, 1, 4, 0, 0),
                      'PACK_CAPABILITY', 'table IDs')
            self.bindings[n] = grant
        else:
            _need(len(data) == SOURCE.size, detail='source width')
            path, digest, first, last, occurrence, start, end = SOURCE.unpack(data)
            name = self.symbol(path, 7)
            _need('\\' not in name and ':' not in name and all(p not in ('', '.', '..') for p in name.split('/'))
                  and any(digest) and self.paths.setdefault(name, digest) == digest and 0 < first <= last
                  and occurrence and start < end, detail=f'source={name}:{first}-{last}')
            self.sources.update(data)

    def _origin(self, ref):
        block, row = ref
        path, digest, first, last, occurrence, start, stop = SOURCE.unpack(
            tuple(records(self.view.block(block)))[row-1])
        return self.symbol(path, 7), digest.hex(), first, last, occurrence, start, stop

    def prefix(self, key, data):
        r = _Cursor(data)
        tag, flags, count = r.u(1), r.u(1), r.u(2)
        _need(1 <= tag <= 7 and flags in (0, 1, 3) and count, detail=f'node={key} tag={tag} flags={flags}')
        first_source = r.ref()
        self.data_ref(first_source, 7)
        extra = tuple(r.ref() for _ in range(count-1))
        for origin in extra:
            self.data_ref(origin, 7)
        if self.wide:
            cls = self.source_classes[first_source[0]][first_source[1]]
            if not cls or any(not self.source_classes[b][i] for b, i in extra):
                self.foreign.add(key)
            elif cls > 1 and all(self.source_classes[b][i] == cls for b, i in extra):
                self.owners[key] = cls, sum(self.wide_decls.get(ref) == cls for ref in extra)
        if flags:
            sig = r.u()
            _need(sig in self.signatures, detail='entry signature')
            args, result = self.signatures[sig]
            slots = r.take(r.u())
            _need(slots.startswith(bytes(args)) and all(t in (1, 2, 3) for t in slots)
                  and (flags != 3 or result != 0), detail='entry layout')
            self.entries[key] = (flags, args, result, slots)
        if tag == 4:
            from .compiler import DENIED_SITES, SHARP_SITES
            wait = int.from_bytes(data[r.pos:r.pos+4], 'little')
            sealed = None
            if wait == 0xfffffffe:
                from .binary_pack import _PHASE_SITES, _TITLE_FIRST
                site = self._origin(first_source)
                name = next((wire for wire, (_, path, digest, pin, start) in _PHASE_SITES.items()
                             if site == (path, digest, pin.line, pin.line, 1, start, pin.stop)), None)
                expected = _TITLE_FIRST[1:3] if name == 'begin.first' else ()
                _need(name and len(extra) == len(expected) and flags <= 1 and (not expected or not flags) and all(
                    self._origin(ref) == (*site[:2], op.at.line, op.at.line, 1, op.at.start, op.at.stop)
                    for ref, op in zip(extra, expected)), 'PACK_CAPABILITY', 'BEGIN source')
                sealed = name
            for name, (span, reserved) in (SHARP_SITES | DENIED_SITES).items():
                if wait != reserved:
                    continue
                _need(flags == 0 and count == 1 and self._origin(first_source) ==
                      (*_NATIVE_SITES[name][2:4], span.line, span.line, 1, span.start, span.stop),
                      'PACK_CAPABILITY', 'sealed refusal rendezvous')
                sealed = name
            if sealed:
                # Untimed Interact: kind, timing, empty prompt, two Void literals, no options.
                body = _Cursor(data[r.pos+4:])
                shape = (body.u(1), body.u(1), body.u(), body.u(1), body.u(1), body.u())
                _need(any(b.name == sealed and b.mode == 5 for b in self.grants)
                      and shape == (1, 0, 0, 0, 0, 0) and body.ref() != (0, 0)
                      and all(body.ref() == (0, 0) for _ in range(3)),
                      'PACK_CAPABILITY', 'BEGIN rendezvous' if wait == 0xfffffffe else 'sealed refusal rendezvous')
                body.done()
        if tag == 5:
            cap = unpack_from('<I', data, r.pos)[0] if len(data) - r.pos >= 4 else 0
            grant = self.bindings.get(cap)
            if grant and grant.name.startswith('host.tr_'):
                from .compiler import TR_INIT_PATH, TR_INIT_DIGEST, TR_SITES
                block, row = first_source
                path, sha, first, last, occurrence, start, stop = SOURCE.unpack(tuple(records(self.view.block(block)))[row-1])
                _need(count == occurrence == 1 and first == last and
                      (self.symbol(path, 7), sha.hex()) == (TR_INIT_PATH, TR_INIT_DIGEST) and
                      TR_SITES.get(grant.name) == (first, start, stop), 'PACK_CAPABILITY', 'translation source')
            if grant and grant.name.endswith(('.qolexists', '.qolvalue', '.qolsort')):
                from .w3_f0d1 import QOL, QOL_SHA, QOL_LINES
                block, row = first_source
                path, sha, first, last, occurrence, _, _ = SOURCE.unpack(tuple(records(self.view.block(block)))[row-1])
                _need(count == occurrence == 1 and (self.symbol(path, 7), sha.hex()) == (QOL, QOL_SHA)
                      and first == last == QOL_LINES[grant.name.split('.')[-1]],
                      'PACK_CAPABILITY', 'QOL sort source')
            if grant and grant.name.startswith(('system.', 'host.ifrand.')):
                from .builtin_rules import SYSTEM_EFFECTS, IFRAND_EFFECTS
                from .binary_pack import system_source
                shape = SYSTEM_EFFECTS.get(grant.name) or IFRAND_EFFECTS.get(grant.name)
                _need(shape == (grant.parameters, grant.result, grant.mode) and grant.access == 'effect'
                      and (grant.scope, grant.permission, grant.owner, grant.limit) == (1, 4, 0, 0),
                      'PACK_CAPABILITY', 'ordered service')
                if grant.name == 'system.title-globals':
                    from .binary_pack import _TITLE_LOAD, _TITLE_START
                    _need(count == 4 and not flags, 'PACK_CAPABILITY', 'title global sequence')
                    for ref, op in zip((first_source, *extra), _TITLE_START[1:]):
                        at = op.at
                        _need(self._origin(ref) == (*_NATIVE_SITES[_TITLE_LOAD][2:4], at.line, at.line, 1, at.start, at.stop),
                              'PACK_CAPABILITY', 'title global source')
                elif grant.name in SYSTEM_EFFECTS:
                    block, row = first_source
                    origin = tuple(records(self.view.block(block)))[row-1]
                    path, sha, first, last, occurrence, start, stop = SOURCE.unpack(origin)
                    _need(count == 1 and occurrence == 1 and first <= last and start < stop and
                          system_source(self.symbol(path, 7)), 'PACK_CAPABILITY', 'system source')
                    if grant.name.endswith('-input-macro'):
                        from .builtin_rules import MACRO_SOURCE, macro_site
                        _need(first == last and (self.symbol(path, 7), sha.hex()) == MACRO_SOURCE
                              and macro_site(grant.name[7:], first), 'PACK_CAPABILITY', 'input macro source')
            if grant and grant.name == 'host.bgi':
                block, row = first_source
                path, sha, first, last, occurrence, start, stop = SOURCE.unpack(tuple(records(self.view.block(block)))[row-1])
                _need(count == 1 and (first, last, occurrence, start, stop) == (150, 150, 1, 4557, 4587)
                      and self.symbol(path, 7) == 'ERB/魔改内容/Misc.ERB'
                      and sha.hex() == '61e7d37de13e7cfb3c5e65813ca1b5dc1eed79285b7b8bd07983e3d9de51ee7e',
                      'PACK_CAPABILITY', 'image source')
            if grant and grant.name.startswith('host.xml.'):
                offsets = {9: (145, 185), 10: (187, 235), 15: (318, 367), 16: (369, 413)}
                block, row = first_source
                origin = tuple(records(self.view.block(block)))[row-1]
                path, sha, first, last, occurrence, start, stop = SOURCE.unpack(origin)
                _need(count == 1 and first == last and occurrence == 1 and grant.name == f'host.xml.{first}'
                      and offsets.get(first) == (start, stop) and self.symbol(path, 7) == 'ERB/BODY_INFO/BBAS_DATASET.ERB'
                      and sha.hex() == '39b398c8b653a8739b7ae655a5fc1a9dc40e93c03206b505ab8ff0acdec9ef01',
                      'PACK_CAPABILITY', 'XML source')
            if grant and grant.name.startswith(('host.boot22.', 'qol.w52.boot22_sprite.', 'qol.w52.boot22_list.')):
                from .w3_boot22_io_gfx import PINS, PLAYER_INPUT
                block, row = first_source
                origin = tuple(records(self.view.block(block)))[row-1]
                path, sha, first, last, occurrence, start, stop = SOURCE.unpack(origin)
                _need(count == 1 and first == last and occurrence == 1 and
                      (self.symbol(path, 7), sha.hex(), first, start, stop) in PINS[grant.name],
                      'PACK_CAPABILITY', 'boot22 source')
                if grant.name == PLAYER_INPUT:
                    body = _Cursor(data[r.pos+4:])
                    _need(flags == 1 and args == (1,) and body.u() == 1 and body.u(1) == 5 and body.u() == 1,
                          'PACK_CAPABILITY', 'PLAYER entry')
            elif grant and (grant.name.startswith('qol.w52.') or grant.name == 'write.w52.NO'):
                from .w3_batch_caps_funcs import BATCH, NO_PIN, SQL_PINS
                _need(BATCH.get(grant.name) == (grant.access, grant.parameters, grant.result, grant.mode,
                                                grant.permission, grant.scope) and not grant.owner and not grant.limit,
                      'PACK_CAPABILITY', 'batch effect')
                pin = NO_PIN if grant.name == 'write.w52.NO' else SQL_PINS.get(grant.name)
                if pin:
                    block, row = first_source
                    origin = tuple(records(self.view.block(block)))[row-1]
                    path, sha, first, last, occurrence, start, stop = SOURCE.unpack(origin)
                    _need(count == 1 and first == last and occurrence == 1 and
                          (self.symbol(path, 7), sha.hex(), first, start, stop) == pin,
                          'PACK_CAPABILITY', 'batch source')
            elif grant and grant.name.startswith('qol.'):
                from .terms import QOL_SITES, native_signature
                _need(count == 1 and native_signature(grant.name) == (grant.parameters, grant.result, grant.mode),
                      'PACK_CAPABILITY', 'qol effect')
                _, module, line = grant.name.split('.')
                stem, _, digest, _, _ = QOL_SITES[module]
                folder = 'TRANSLATION' if module == 'csv' else 'qol'
                block, row = first_source
                origin = tuple(records(self.view.block(block)))[row-1]
                path, sha, first, last, occurrence, _, _ = SOURCE.unpack(origin)
                _need((self.symbol(path, 7), sha.hex(), first, last, occurrence) ==
                      (f'ERB/魔改内容/{folder}/{stem}.ERB', digest, int(line), int(line), 1), 'PACK_CAPABILITY', 'qol site')
        self.nodes[key] = tag, data[r.pos:]

    def binding(self, n, modes, permission):
        b = self.bindings.get(n)
        _need(b is not None and b.mode in modes and b.permission & permission,
              'PACK_CAPABILITY', f'binding={n}')
        return b.parameters, b.result

    def target(self, ref, pure):
        _need(ref in self.entries and (not pure or self.entries[ref][0] == 3), detail=f'call={ref}')
        if self.wide or self.observe:
            self.parents.setdefault(ref, set()).add(self.start)
        return self.entries[ref][1:3]

    def slot(self, n):
        _need(0 < n <= len(self.slots), detail=f'slot={n}')
        return self.slots[n-1]

    def expr(self, r):
        # Prefix traversal is bounded by bytes consumed, never by Python recursion.
        pending, types = [None], []
        while pending:
            frame = pending.pop()
            if frame is not None:
                op, sig, start = frame
                args = tuple(types[start:])
                del types[start:]
                if sig is None:
                    types.append(_operator(op, args))
                else:
                    _need(sig[0] == args and sig[1] != 0, detail='call argument types')
                    types.append(sig[1])
                continue
            tag = r.u(1)
            if tag == 1:
                r.take(8)
            elif tag == 2:
                self.data_ref(r.ref(), 3)
            elif tag == 3:
                _need(r.u(1) <= 1)
            elif tag == 5:
                tag = self.slot(r.u())
            elif tag in (4, 6, 7, 8):
                op, sig = 0, None
                if tag == 6:
                    op = r.u(1)
                elif tag == 8:
                    sig = self.target(r.ref(), True)
                else:
                    binding = r.u()
                    sig = self.binding(binding, (1,), 1 if tag == 4 else 4)
                    if tag == 7 and self.pure:
                        _need(self.bindings[binding].name != 'GETANIMETIMER',
                              'PACK_CAPABILITY', 'animation timer in pure entry')
                n = r.u()
                _need(n <= len(r.data)-r.pos and n + len(pending) <= len(r.data),
                      'PACK_BOUNDS', 'expression children')
                pending.append((op, sig, len(types)))
                pending.extend([None]*n)
                continue
            else:
                _need(tag == 0, detail=f'expression={tag}')
            types.append(tag)
        return types[0]

    def template(self, r, say=None):
        for _ in range(r.u()):
            tag = r.u(1)
            if tag == 1:
                ref = r.ref()
                self.data_ref(ref, 3)
                if say and self.observe and ref != (0, 0):
                    self.observe.literal(say, ref)
            elif tag == 2:
                _need(self.expr(r))
                fmt = r.u()
                if fmt:
                    self.symbol(fmt, 9)
            elif tag == 3:
                self.binding(r.u(), (6,), 4)
            else:
                raise ValueError('PACK_DECODE: segment')

    def title_demo(self, key):
        """The title's single timed wait owns both exits and the audio teardown."""
        from .binary_pack import _TITLE_LOAD

        def check(ok):
            _need(ok, 'PACK_CAPABILITY', 'title demo')

        def site(ref, span, name=None):
            check(ref in self.nodes)
            block, row = ref
            r = _Cursor(tuple(records(self.view.block(block)))[row-1])
            check(r.u(1) == (5 if name else 4) and r.u(1) == 0 and r.u(2) == 1)
            block, row = r.ref()
            path, sha, first, last, occurrence, start, stop = SOURCE.unpack(tuple(records(self.view.block(block)))[row-1])
            check((self.symbol(path, 7), sha.hex()) == _NATIVE_SITES[_TITLE_LOAD][2:4] and
                  first == last and occurrence == 1 and (first, start, stop) == span)
            if name:
                check(getattr(self.bindings.get(r.u()), 'name', '') == name)
            return r

        play = site(key, (145, 4203, 4306), 'aa.play')
        check(play.u() == 1 and play.u(1) == 2)
        ref = play.ref()
        self.data_ref(ref, 3)
        check(ref != (0, 0) and tuple(records(self.view.block(ref[0])))[ref[1]-1] == b'BADAPPLE' and play.u() == 0)
        wait = site(play.ref(), (166, 5105, 5196))
        check(wait.u() and wait.u(1) == wait.u(1) == 1 and wait.u() == 0 and
              wait.u(1) == 1 and wait.u(8) == 6572 * 33 and wait.u(1) == wait.u() == 0)
        end = wait.ref()
        check(wait.ref() == (0, 0) and wait.ref() == end and wait.ref() == (0, 0))
        close = site(end, (167, 5198, 5209), 'aa.close')
        check(close.u() == close.u() == 0)
        stop = site(close.ref(), (167, 5198, 5209), 'host.stop_sound')
        check(stop.u() == stop.u() == 0)

    def step(self, key):
        tag, data = self.nodes[key]
        r = _Cursor(data)
        edges = []
        def edge(required=True):
            ref = r.ref()
            if required or ref != (0, 0):
                _need(ref in self.nodes, detail=f'edge={ref}')
                edges.append(ref)
        _need(not self.pure or tag in (2, 5, 6, 7), detail='impure body')
        if tag == 1:
            self.template(r, key)
            style = r.u()
            if style:
                self.binding(style, (6,), 4)
            _need(r.u(1) < 8)
            edge()
        elif tag == 2:
            for _ in range(r.u()):
                _need(self.expr(r) == 3, detail='branch guard')
                edge()
            edge()
        elif tag == 3:
            _need(r.u())
            groups = set()
            for _ in range(r.u()):
                n = r.u()
                _need(n not in groups)
                groups.add(n)
                edge()
            _need(groups)
        elif tag == 4:
            wait, kind, timing = r.u(), r.u(1), r.u(1)
            _need(wait and 1 <= kind <= 4 and timing <= 3)
            _need(not timing or self.view.caps & 8, 'PACK_CAPABILITY', 'timing')
            self.template(r)
            pos = r.pos
            deadline, fallback = self.expr(r), self.expr(r)
            _need(deadline == 1 if timing & 1 else deadline == 0 or timing == 2 and deadline == 1)
            if data[pos] == 1:
                _need(unpack_from('<q', data, pos+1)[0] >= 0)
            _need((fallback == 0 or kind == 2 or fallback == kind-2) and (not timing & 1 or kind == 1 or fallback))
            options = set()
            for _ in range(r.u()):
                n = r.u()
                _need(n and n not in options and self.expr(r))
                options.add(n)
                self.template(r)
                edge()
            _need(bool(options) == (kind == 2))
            edge(kind != 2)
            edge(kind == 2)
            for bit in (1, 2):
                if timing & bit:
                    edge()
                else:
                    _need(r.ref() == (0, 0))
        elif tag in (5, 7):
            cap = r.u() if tag == 5 else None
            if tag == 7:
                target = r.ref()
                params, result = self.target(target, self.pure)
            elif cap:
                _need(not self.pure)
                b = self.bindings.get(cap)
                _need(b and (b.mode != 5 or dispatch_signature(b.name)), 'PACK_CAPABILITY', 'scheduler binding')
                if b.name == 'aa.play':
                    self.title_demo(key)
                if b.name == 'system.title-globals':
                    entry_tag, prefix = self.nodes[self.start]
                    _need(self.start == self.title and entry_tag == 5 and len(prefix) == 29 and
                          getattr(self.bindings.get(unpack_from('<I', prefix)[0]), 'name', '') == 'clear-lines' and
                          unpack_from('<IBqIII', prefix, 4) == (1, 1, 1, 0, *key),
                          'PACK_CAPABILITY', 'title global entry')
                from .terms import QOL_TABLES
                from .compiler import TR_MAPS
                if b.name.startswith('host.xml.') or b.name in QOL_TABLES or b.name in TR_MAPS:
                    # A fixed asset can span multiple literal text records.
                    xml = _Cursor(r.data[r.pos:])
                    digest = TR_MAPS[b.name][2] if b.name in TR_MAPS else {
                        'host.xml.9': '2cd87976183dc4f7cf16954765528c855c74b271d7580dbc140e0a0b7ca2d770',
                        'host.xml.10': '3d6995752041183648ff7758e5e419665cba0f0ae60ccc903dbcc048375e2cc8',
                    }.get(b.name, QOL_TABLES.get(b.name))
                    _need(xml.u() == len(b.parameters), 'PACK_CAPABILITY', 'resource arity')
                    content = sha256(b'\xef\xbb\xbf' if b.name in TR_MAPS else b'')
                    for _ in b.parameters:
                        _need(xml.u(1) == 2, 'PACK_CAPABILITY', 'resource operand')
                        ref = xml.ref()
                        self.data_ref(ref, 3)
                        _need((ref != (0, 0)) == bool(digest), 'PACK_CAPABILITY', 'resource reference')
                        if digest:
                            content.update(tuple(records(self.view.block(ref[0])))[ref[1]-1])
                    _need(not digest or content.hexdigest() == digest, 'PACK_CAPABILITY', 'resource content')
                if b.name.startswith(('frame.', 'wide.')):
                    from .kojo_core import FRAME_SERVICES, WIDE_SERVICES
                    large = b.name in WIDE_SERVICES
                    spec = WIDE_SERVICES if large else FRAME_SERVICES
                    _need((b.parameters, b.result, b.mode, b.permission) == spec.get(b.name)
                          and (b.scope, b.owner) == (1, 0) and b.limit in ((2048,) if large else (512, 1000)), 'PACK_CAPABILITY', 'frame grant')
                    params, result = b.parameters, b.result
                    raw = r.data[r.pos:]
                    _need(len(raw) >= 23 and raw[4] == raw[13] == 1, 'PACK_CAPABILITY', 'frame literals')
                    number, size = unpack_from('<q', raw, 5)[0], unpack_from('<q', raw, 14)[0]
                    _, _, element, action = b.name.split('.')
                    shape = b.mode, 2 if element == 's' else 1, size
                    _need(1 <= number <= 512 and 1 <= size <= b.limit and
                          (number > 2 or b.mode == 3 and number == shape[1]) and
                          self.banks.setdefault(number, shape) == shape, 'PACK_CAPABILITY', 'frame layout')
                    if large:
                        cls, declared = self.owners.get(self.start, (0, False))
                        _need(size > 1000 and declared and self.owners.get(key, (0,))[0] == cls
                              and (b.mode, element) == (2, 'i') and (cls == 2 and number == 19 and size == 1500
                              or cls == 3 and number == 10 and size == 1200),
                              'PACK_CAPABILITY', 'wide frame source')
                        self.large.add(self.start)
                    elif self.wide and b.mode == 2:
                        self.barriers.add(self.start)
                    if action in ('bind', 'lend'):
                        _need(b.limit == 1000 and key == self.declaration and len(raw) >= 40 and raw[22] == raw[31] == 1,
                              'PACK_CAPABILITY', 'frame declaration')
                        width, pos = unpack_from('<q', raw, 23)[0], unpack_from('<q', raw, 32)[0]
                        _need(width == 0 or element == 'i' and width > 0 and size % width == 0,
                              'PACK_CAPABILITY', 'frame shape')
                        layout = self.loans.setdefault(self.start, {})
                        parameters = self.entries[self.start][1]
                        _need(number not in layout and (pos == 0 if action == 'lend' else
                              number > 2 and 0 < pos <= len(parameters) and parameters[pos-1] == 1 and
                              all(x[0] != pos for x in layout.values())), 'PACK_CAPABILITY', 'frame formal')
                        layout[number] = pos, (element, size, width)
                        self.declaration = None
                    elif action == 'offset':
                        _need(b.limit in (1000, 2048) and len(raw) >= 31 and raw[22] == 1, 'PACK_CAPABILITY', 'matrix width')
                        width = unpack_from('<q', raw, 23)[0]
                        layout = self.loans.get(self.start, {})
                        _need((not large or number == 19 and width == 15) and width > 0 and size % width == 0
                              and (number not in layout or layout[number][1][2] == width),
                              'PACK_CAPABILITY', 'matrix shape')
                    elif action in ('match', 'find', 'last'):
                        _need(raw[22] != 1, 'PACK_CAPABILITY', 'unchecked search range')
                    elif action == 'captures':
                        _need(number > 2 and b.limit == 1000 and len(raw) >= 31 and raw[22] == 1,
                              'PACK_CAPABILITY', 'private capture vector')
                        groups = unpack_from('<q', raw, 23)[0]
                        _need(2 < groups <= 512 and groups != number and
                              self.banks.setdefault(groups, (3, 1, 1)) == (3, 1, 1),
                              'PACK_CAPABILITY', 'private capture count')
                    elif action in ('join', 'joinrest'):
                        loan = self.loans.get(self.start, {}).get(number)
                        _need(not large and (not loan or loan[1][2] == 0), 'PACK_CAPABILITY', 'join vector')
                    elif action == 'msort':
                        _need(b.limit == 1000 and len(raw) >= 31 and raw[22] == 1,
                              'PACK_CAPABILITY', 'paired sort literal')
                        keys = unpack_from('<q', raw, 23)[0]
                        layout = self.loans.get(self.start, {})
                        key_shape = b.mode, 1, size
                        _need(2 < number < 512 and 2 < keys < 512 and keys != number and
                              self.banks.setdefault(keys, key_shape) == key_shape and
                              all(n not in layout or layout[n] == (0, (t, size, 0))
                                  for n, t in ((keys, 'i'), (number, element))),
                              'PACK_CAPABILITY', 'paired sort vectors')
                    elif action in ('sort', 'sortrest'):
                        loan = self.loans.get(self.start, {}).get(number)
                        _need(b.limit == 1000 and (not loan or loan[1][2] == 0) and len(raw) >= 31 and
                              raw[22] == 1 and unpack_from('<q', raw, 23)[0] in (0, 1),
                              'PACK_CAPABILITY', 'frame sort')
                    elif action in ('preinc', 'predec'):
                        _need(number == 1 and len(raw) >= 31 and raw[22] == 1
                              and 0 <= unpack_from('<q', raw, 23)[0] < size, 'PACK_BOUNDS', 'prefix cell')
                    elif action == 'qolsort':
                        layout = self.loans.get(self.start, {})
                        _need(b.limit == 1000 and number in layout and layout[number][0] > 0
                              and layout[number][1] == ('i', size, 0) and len(raw) >= 85
                              and all(raw[i] == 1 for i in range(22, 85, 9)),
                              'PACK_CAPABILITY', 'QOL list REF')
                        index, keys, length, life, links, count, other = (
                            unpack_from('<q', raw, i)[0] for i in range(23, 85, 9))
                        _need(index == 0 and keys != links, 'PACK_CAPABILITY', 'QOL vectors')
                        for bank, shape in ((keys, (life, 1, length)), (links, (other, 2, count))):
                            _need(2 < bank <= 512 and bank not in layout and shape[0] in (2, 3)
                                  and 1 <= shape[2] <= b.limit and self.banks.setdefault(bank, shape) == shape,
                                  'PACK_CAPABILITY', 'QOL private vector')
                    elif action in ('qolexists', 'qolvalue'):
                        _need(number > 2 and size == 1 and b.limit == 1000 and len(raw) >= 31 and raw[22] == 1
                              and unpack_from('<q', raw, 23)[0] == 0, 'PACK_CAPABILITY', 'QOL sort field')
                    elif action in ('postinc', 'postdec'):
                        _need(number > 2 and size == 1 and len(raw) >= 31 and raw[22] == 1
                              and unpack_from('<q', raw, 23)[0] == 0, 'PACK_BOUNDS', 'postfix cell')
                    elif action == 'remove':
                        # These are E Int32 operands, not a cell index. A zero
                        # count does not even probe start; check both at invocation.
                        _need(b.permission == 2 and params == (1, 1, 1, 1) and result == 0,
                              'PACK_CAPABILITY', 'frame remove')
                    elif action != 'range' and raw[22] == 1:
                        _need(len(raw) >= 31 and 0 <= unpack_from('<q', raw, 23)[0] < size,
                              'PACK_BOUNDS', 'frame index')
                    if b.name.endswith('.fill'):
                        _need(len(raw) >= 40 and raw[22] == raw[31] == 1 and
                              0 < unpack_from('<q', raw, 32)[0] <= size - unpack_from('<q', raw, 23)[0],
                              'PACK_BOUNDS', 'frame fill')
                else:
                    params, result = self.binding(cap, (2, 3, 4, 5, 6, 7), 2 if b.mode in (2, 3) else 4)
            if tag == 7 and target in self.loan_targets:
                kinds, selectors = [], []
                for _ in range(r.u()):
                    pos = r.pos
                    kinds.append(self.expr(r))
                    selectors.append(unpack_from('<q', r.data, pos+1)[0] if r.data[pos] == 1 else None)
                self.loan_calls.append((self.start, target, selectors))
                args = tuple(kinds)
            elif cap and b.name == 'frame.s.s.captures':
                _need(r.u() == 5, 'PACK_CAPABILITY', 'private capture arity')
                args = tuple(self.expr(r) for _ in range(4))
                _need(r.pos < len(r.data) and r.data[r.pos] == 2, 'PACK_CAPABILITY', 'literal regex')
                args += (self.expr(r),)
            elif cap and b.name.endswith(('.join', '.joinrest')) and b.name.startswith('frame.'):
                _need(r.u() == len(params), 'PACK_CAPABILITY', 'frame join arity')
                kinds = []
                remaining = size
                for i in range(len(params)):
                    pos = r.pos
                    kinds.append(self.expr(r))
                    if i >= 3 and r.data[pos] == 1:
                        value = unpack_from('<q', r.data, pos+1)[0]
                        _need(0 <= value <= remaining, 'PACK_BOUNDS', 'frame join range')
                        remaining -= value
                args = tuple(kinds)
            elif cap and b.name.endswith('.range') and b.name.startswith('frame.'):
                _need(r.u() == 6, 'PACK_CAPABILITY', 'frame range arity')
                kinds = []
                for i in range(6):
                    pos = r.pos
                    kinds.append(self.expr(r))
                    if i in (2, 3, 5) and r.data[pos] == 1:
                        _need(0 <= unpack_from('<q', r.data, pos+1)[0] <= size - (i == 5),
                              'PACK_BOUNDS', 'frame search range')
                args = tuple(kinds)
            else:
                args = tuple(self.expr(r) for _ in range(r.u()))
            dest = r.u()
            if cap == 0:
                _need(args == (self.slot(dest),), detail='local assignment')
            else:
                _need(args == params and (not dest or self.slot(dest) == result), detail='statement signature')
            edge()
            if self.declaration is None:
                self.declaration = edges[-1]
            if cap and b.name in ('force-wait', 'wait-any-key'):
                tag, payload = self.nodes[edges[-1]]
                _need(tag == 4 and len(payload) >= 6 and payload[4:6] == b'\x01\x00',
                      'PACK_CAPABILITY', 'orphan key mode')
            if cap and b.name in ('host.wait_no_focus', 'host.wait_one_text', 'host.wait_expiry_only'):
                tag, payload = self.nodes[edges[-1]]
                _need(tag == 4 and len(payload) >= 6 and (b.name == 'host.wait_no_focus' or
                      payload[4:6] == (b'\x04\x01' if b.name == 'host.wait_one_text' else b'\x01\x01')),
                      'PACK_CAPABILITY', 'orphan wait mode')
            if cap and b.name in ('host.wait_options', 'host.wait_display', 'host.wait_mouse_options'):
                tag, payload = self.nodes[edges[-1]]
                marker = None
                if tag == 5:
                    # A zero-argument mode effect has exactly one next edge.
                    m = _Cursor(payload)
                    marker = getattr(self.bindings.get(m.u()), 'name', '')
                    _need(marker in ('host.wait_no_focus', 'host.wait_one_text') and not m.u() and not m.u(),
                          'PACK_CAPABILITY', 'invalid wait settings mode')
                    tag, payload = self.nodes.get(m.ref(), (0, b''))
                    m.done()
                _need(tag == 4 and len(payload) >= 6 and payload[4] in (2, 3, 4) and payload[5] == 1
                      and (b.name != 'host.wait_mouse_options' or marker == 'host.wait_no_focus' and payload[4] == 4),
                      'PACK_CAPABILITY', 'orphan wait settings')
        else:
            kind, value, disposition = r.u(1), self.expr(r), r.u(1)
            _need(self.method is None or self.method == (kind == 3), detail='mixed method return')
            self.method = kind == 3
            _need((kind == value if kind <= 2 else kind == 3 and value) and
                  (disposition <= 3 or disposition == 255) and value == self.result, detail='return type')
        r.done()
        return edges

    def legacy_value(self, r, expected, d1):
        tag, value = expected
        _need(r.u(1) == tag, 'PACK_CAPABILITY', 'legacy value tag')
        if tag == 0:
            _need(value is None)
        elif tag == 1:
            _need(type(value) is int and int.from_bytes(r.take(8), 'little', signed=True) == value, 'PACK_CAPABILITY')
        elif tag == 2:
            ref = r.ref()
            self.data_ref(ref, 3)
            text = tuple(records(self.view.block(ref[0])))[ref[1]-1] if ref != (0, 0) else b''
            _need(text == value.encode('utf-8'), 'PACK_CAPABILITY', 'legacy text')
        elif tag == 3:
            _need(type(value) is bool and r.u(1) == value, 'PACK_CAPABILITY')
        elif tag == 4:
            _need(r.u() == len(value), 'PACK_CAPABILITY')
            for child in value:
                self.legacy_value(r, child, d1)
        elif tag == 5:
            label, members = value
            number, allowed = d1['type'].get(label, (0, False))
            _need(allowed and label != 'Builtin' and r.u(2) == number and r.u() == len(members),
                  'PACK_CAPABILITY', 'legacy type')
            previous = 0
            for field, child in members:
                n = r.u()
                _need(n > previous and self.symbol(n, 10) == field, 'PACK_CAPABILITY', 'legacy field')
                previous = n
                self.legacy_value(r, child, d1)
        elif tag == 6:
            _need(r.u() == value, 'PACK_CAPABILITY')
            self.binding(value, (5,), 4)
        else:
            raise ValueError('PACK_DECODE: legacy tag')

    def legacy(self, data, permit):
        # Runtime reads only the frozen native operation subset, never INPUT_ROOT.
        from .binary_pack import _legacy_op, _NF_SITES
        r = _Cursor(data)
        _need(r.u(1) == 1 and r.u(1) == 0 and r.u(2) == len(permit.items) > 0)
        origins = [r.ref() for _ in permit.items]
        _need(r.u() == permit.binding and r.u() == len(origins), 'PACK_CAPABILITY', 'legacy binding')
        self.binding(permit.binding, (5,), 4)
        for origin, (span, label, expected) in zip(origins, permit.items):
            op = _legacy_op(label)
            _need(self.bindings[permit.binding].name == label and r.u(2) == op and r.ref() == origin,
                  'PACK_CAPABILITY', 'legacy operation')
            self.data_ref(origin, 7)
            source = tuple(records(self.view.block(origin[0])))[origin[1]-1]
            path, digest, first, last, occurrence, start, stop = SOURCE.unpack(source)
            _need((self.symbol(path, 7), digest.hex(), first, last, occurrence, start, stop) ==
                  (permit.path, permit.digest, span.line, span.line, 1, span.start, span.stop),
                  'PACK_CAPABILITY', 'legacy call site')
            payload = (4, _NF_SITES[label][-1]) if label in _NF_SITES else (0, None)
            _need(expected == payload, 'PACK_CAPABILITY', 'legacy payload')
            self.legacy_value(r, expected, None)
        r.done()

    def verify(self, compat=()):
        view = self.view
        core, legacy = [], {}
        permits = {p.route: p for p in compat}
        _need(len(permits) == len(compat) and {p.binding for p in compat} ==
              {g.id for g in self.grants if g.mode == 5 and not dispatch_signature(g.name)} and
              all(g.permission == 4 for g in self.grants if g.mode == 5), 'PACK_CAPABILITY', 'legacy permits')
        owners = {key: (i, bounds) for i, (key, bounds) in enumerate(WIDE_OWNERS.items(), 2)}
        for n, row in view.blocks.items():
            kind = row[1]
            if kind == 4:
                continue
            raw = view.block(n)
            if kind == 2:
                _need(permits, 'PACK_CAPABILITY', 'no trusted N01Compat schema')
            for i, data in enumerate(records(raw), 1):
                if kind == 1:
                    core.append(((n, i), data))
                elif kind == 2:
                    legacy[n, i] = data
                elif kind == 3:
                    _need(not data.startswith(b'\xef\xbb\xbf') and b'\x00' not in data, detail='invalid text')
                    data.decode('utf-8')
                else:
                    self.catalog_record(kind, data)
                    if kind == 7 and self.wide:
                        if i == 1:
                            self.source_classes[n] = bytearray([0])
                        path, sha, first, last, occurrence, start, stop = SOURCE.unpack(data)
                        path = self.symbol(path, 7)
                        cls = int(system_source(path) and occurrence == 1 and not any(
                            ord(c) < 32 or 127 <= ord(c) <= 159 for c in path) and all(
                            p == p.strip() and p != '口上・メッセージ関連' for p in path.split('/')))
                        owner = owners.get((path, sha.hex()))
                        if cls and owner and owner[1][0] <= first == last <= owner[1][1]:
                            cls, (_, _, pin) = owner
                            if pin == (first, start, stop):
                                self.wide_decls[n, i] = cls
                        self.source_classes[n].append(cls)
            self.counts[n] = i
        _need(len(self.bindings) == len(self.grants), 'PACK_CAPABILITY', 'binding count')
        from .terms import map_writes
        writes = {b.name for b in self.grants if (b.mode, b.permission, b.scope, b.owner, b.limit) == (3, 2, 4, 0, 0)}
        for grant in self.grants:
            if grant.name.startswith('bulk.'):
                from .binary_pack import _bulk_signature
                _need(grant.owner == grant.limit == 0 and grant.access == 'effect' and
                      _bulk_signature(grant.name) == (grant.parameters, grant.result, grant.mode, grant.permission, grant.scope)
                      and (not grant.name.startswith('bulk.msort.') or 'write.RESULT' in writes),
                      'PACK_CAPABILITY', 'whole-bank grant')
            if grant.name.startswith('map.'):
                _need(map_writes(grant.name) <= writes, 'PACK_CAPABILITY', 'map destination')
        for key, data in core:
            self.prefix(key, data)
        self.title = None
        roots, dynamic = set(), set()
        procedures = any(g.name in _DISPATCH for g in self.grants)
        methods = {(g.parameters[2:], g.result) for g in self.grants if g.mode == 5 and g.result in (1, 2)}
        for page in range(len(view.keys)):
            for row in view.leaf(page):
                key = self.route_symbols(row)
                ref = row[6:]
                if key[2] == 'compat':
                    _need(ref in legacy, 'PACK_CAPABILITY', 'compat route targets core')
                if key[2] == 'dispatch':
                    _need(ref not in roots and (procedures or methods),
                          'PACK_CAPABILITY', 'duplicate or unlicensed dispatch root')
                    dynamic.add(ref)
                    _need((self.view.caps & 2) and key[0] == 'system' and row[1] == 0xffffffff and not key[1]
                          and not key[4] and dispatch_name(key[3]) and ref in self.entries,
                          'PACK_CAPABILITY', 'not a registered public procedure')
                else:
                    _need(ref not in dynamic, 'PACK_CAPABILITY', 'aliased dispatch root')
                roots.add(ref)
                if self.wide and not (key[0] == 'system' and row[1] == 0xffffffff and not key[1] and key[2] == 'scene'):
                    self.foreign.add(ref)
                if ref in legacy:
                    route = (key[0], row[1], *key[1:])
                    permit = permits.pop(route, None)
                    _need(permit is not None and route != ('system', 0xffffffff, '', 'scene', 'SYSTEM_TITLE', ''),
                          'PACK_CAPABILITY', 'legacy route')
                    self.legacy(legacy.pop(ref), permit)
                    continue
                _need(ref in self.entries and (ref in dynamic or not self.entries[ref][1]), 'PACK_ROUTE', f'entry={ref}')
                if row[1] == 0xffffffff and key == ('system', '', 'scene', 'SYSTEM_TITLE', ''):
                    self.title = ref
        _need(not legacy and not permits, 'PACK_CAPABILITY', 'unmatched legacy routes')
        _need(self.title and self.title[0] in view.boot, 'PACK_ROUTE', 'SYSTEM_TITLE not in BOOT')
        covered = {}
        self.loans, self.loan_calls = {}, []
        self.loan_targets = {k for k in self.entries if self.nodes[k][0] == 5 and len(self.nodes[k][1]) >= 4
                             and getattr(self.bindings.get(unpack_from('<I', self.nodes[k][1])[0]), 'name', '')
                             .endswith(('.bind', '.lend'))}
        for start, (flags, _, self.result, self.slots) in self.entries.items():
            self.start = self.declaration = start
            self.banks = {}
            self.pure = flags == 3
            self.method = None
            todo = [start]
            while todo:
                key = todo.pop()
                if key in covered:
                    _need(covered[key] == start, detail='edge crossing frame')
                    continue
                covered[key] = start
                try:
                    todo.extend(self.step(key))
                except ValueError as exc:
                    raise ValueError(f'{exc} block={key[0]} node={key[1]}') from exc
            if start in dynamic:
                allowed = ((self.entries[start][1], self.result) in methods if self.method else
                           procedures and flags == 1 and not self.entries[start][1])
                _need(allowed, 'PACK_CAPABILITY', 'dispatch target signature')
        for start, layout in self.loans.items():
            _need(start not in roots or all(not pos for pos, _ in layout.values()), 'PACK_CAPABILITY', 'routed REF')
        for caller, target, selectors in self.loan_calls:
            for pos, shape in self.loans[target].values():
                if pos:
                    source = self.loans.get(caller, {}).get(selectors[pos-1])
                    _need(source and source[1] == shape, 'PACK_CAPABILITY', 'frame borrow')
        _need(covered.keys() == self.nodes.keys(), detail='unreachable core records')
        if self.large:
            _need(self.large <= self.barriers, 'PACK_CAPABILITY', 'wide frame checkpoint barrier')
            seen = set()
            for start in self.entries:
                cls, pins = self.owners.get(start, (0, 0))
                if pins:
                    _need(pins == 1 and cls not in seen, 'PACK_CAPABILITY', 'duplicate wide frame declaration')
                    seen.add(cls)
            for key, start in covered.items():
                if start in self.large:
                    _need(self.owners.get(key, (0,))[0] == self.owners[start][0],
                          'PACK_CAPABILITY', 'mixed wide entry sources')
            unsafe = {covered[k] for k in self.foreign if k in covered}
            pending = list(self.large)
            while pending:
                target = pending.pop()
                _need(target not in unsafe, 'PACK_CAPABILITY', 'foreign wide frame caller')
                for parent in self.parents.get(target, ()):
                    if parent not in self.large:
                        self.large.add(parent)
                        pending.append(parent)

        if self.observe:
            self.observe.collect(self, covered)


def _legacy_frame_profile(grants):
    if any(g.name.startswith('frame.') and g.name.endswith(('.bind', '.lend', '.offset', '.captures')) for g in grants):
        return grants
    return tuple(g._replace(limit=512) if g.name.startswith('frame.') else g for g in grants)


def native_profile(view, tables):
    # Names only select among host-owned descriptors. Check every byte of the
    # selected grant records, including order, before accepting the table hash.
    from .binary_pack import _native_descriptors
    graph = _Graph(view, ())
    rows = []
    for n, row in view.blocks.items():
        if row[1] == 5:
            for data in records(view.block(n)):
                graph.catalog_record(5, data)
        elif row[1] == 6:
            for data in records(view.block(n)):
                _need(len(data) == GRANT.size, 'PACK_CAPABILITY', 'grant width')
                rows.append(data)
    grants, sites = _native_descriptors(graph.symbol(GRANT.unpack(row)[1], 6) for row in rows)
    # Legacy frame descriptors retain their smaller, enforced ceiling. A new
    # operation can never be smuggled into that profile.
    if len(rows) == len(grants) and any(g.name.startswith('frame.') and GRANT.unpack(row)[-1] == 512
                                        for row, g in zip(rows, grants)):
        grants = _legacy_frame_profile(grants)
    graph.grants = grants
    for row in rows:
        graph.catalog_record(6, row)
    _need(view.abi == host_digest(tables, grants), 'PACK_CAPABILITY', 'unapproved profile or CSV mismatch')
    return grants, sites


def verify_package(data: bytes, *, grants=(), tables=None, source_digests=None, compat=(), native=False,
                   observe=None, layout=None) -> dict:
    """Full import. Caller can independently pin the CSV set; bindings always require grants."""
    view = PackageView.__new__(PackageView)
    view._open(BytesIO(data))
    grants = tuple(sorted(grants, key=lambda b: b.id))
    from .binary_pack import _native_descriptors
    compat = tuple(compat)
    if native:
        _need(tables is not None and not grants and not compat, 'PACK_CAPABILITY', 'native authority')
        grants, compat = native_profile(view, tables)
    elif tables is not None:
        _need(view.abi == host_digest(tables, grants), 'PACK_CAPABILITY', 'ABI/tables mismatch')
    if compat or any(b.mode == 5 for b in grants):
        expected, sites = _native_descriptors(b.name for b in grants)
        if any(g.name.startswith('frame.') and g.limit == 512 for g in grants):
            expected = _legacy_frame_profile(expected)
        _need((expected, sites) == (grants, compat), 'PACK_CAPABILITY', 'untrusted site')
    graph = _Graph(view, grants, observe)
    try:
        graph.verify(tuple(compat))
    except UnicodeDecodeError as exc:
        raise ValueError(f'PACK_DECODE: invalid UTF-8 at {exc.start}') from exc
    if source_digests is not None:
        source_digests.update((path, value.hex()) for path, value in graph.paths.items())
    if layout is not None:
        layout.update(view.layout(), entryCount=len(graph.entries), routeEntries=sum(r[7] for r in view.roots))
    digest = sha256(data).hexdigest()
    return dict(view.header_identity, packageSha256=digest, sourceManifestSha256=graph.sources.hexdigest(),
                contentRevision=digest)
