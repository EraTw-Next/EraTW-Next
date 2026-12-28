"""Compile one closed source tree to ETWKJ001, with no legacy runtime fallback."""
from __future__ import annotations

import argparse
from collections import defaultdict
from dataclasses import asdict, dataclass, fields, is_dataclass, replace
from hashlib import sha256
import json
import os
from pathlib import Path
import sys
from tempfile import NamedTemporaryFile

from .batch import Build, Profile, same_body
from .binary_pack import encode_build, read_requirements, runtime_tables
from .binary_verify import verify_package
from tools.authoring.validation import inspect_tree
from .equivalence import equal_ir
from .compiler import COMPILER, IR_VERSION, SYSTEM_VARIABLES, BitWrite, Inclusive, PrivateMatrix, PrivateRef, Span
from .review import input_id
from .expression_rules import FOLD_MAX, FOLD_MIN, FOLD_OPERATORS, GUARD_MAX, LeftFold
from .terms import BorrowedTextVector, Call, Expr, FormCall, FormMethod, Method, Slot, is_text


def _fold_spine(tree):
    # Only flatten consecutive left children. A grouped right operand keeps
    # its own type, evaluation order and short-circuit boundary.
    if type(tree) is not Expr or tree.op not in FOLD_OPERATORS:
        return tree
    args = []
    node = tree
    while type(node) is Expr and node.op == tree.op and len(node.args) == 2:
        node, right = node.args
        args.append(right)
    args.append(node)
    limit = FOLD_MAX if tree.op == '+' else GUARD_MAX
    if not FOLD_MIN <= len(args) <= limit or any(map(is_text, args)):
        return tree
    return LeftFold(tree.op, tuple(reversed(args)))


def _encode(value, targets: dict[str, tuple[int, str]], location: str, depth: int = 3):
    # JsonDocument.Parse counts open objects and arrays, not tokens or IR nodes.
    # Unit fields start inside packet / units[] / unit; operations add ops[] / op.
    if value is None or type(value) in (str, int, bool):
        return value
    if depth >= 64:
        raise ValueError(f'{location}: JSON depth exceeds 64')
    if isinstance(value, Span):
        return list(value)
    # Only literal bounds are comparable here. The host evaluates live bounds at CASE.
    if (isinstance(value, Inclusive) and type(value.low) is type(value.high) is int
            and value.low > value.high):
        raise ValueError(f'{location}: reversed CASE bounds')
    if isinstance(value, BitWrite) and not 1 <= len(value.bits) <= 64:
        raise ValueError(f'{location}: expected 1 to 64 bit positions')
    if isinstance(value, (Call, FormCall, FormMethod, Method)) and any(a is None for a in value.args):
        raise ValueError(f'{location}: unbound argument')
    if is_dataclass(value):
        members = (f.name for f in fields(value))
    elif hasattr(value, '_fields'):
        members = value._fields
    elif isinstance(value, tuple):
        return [_encode(v, targets, location, depth + 1) for v in value]
    else:
        raise ValueError(f'{location}: unsupported IR operand')
    result = {'type': 'Slot' if isinstance(value, Slot) else type(value).__name__}
    for key in members:
        result[key] = _encode(getattr(value, key), targets, location, depth + 1)
    if isinstance(value, PrivateRef) and value.rank == 1:
        del result['rank']  # Preserve the original rank-one wire format.
    if isinstance(value, (Call, Method)):
        # N01Instructions.Bind compares the bound name to the declaration's
        # invariant lowercase. Reject expansions and folds unlike simple casing.
        index, spelling = targets[value.name]
        if len(spelling) != len(value.name) or any(c.lower() != k for c, k in zip(spelling, value.name)):
            raise ValueError(f'{location}: incompatible native call spelling')
        result['target'] = index
    return result


def compile_pack(root: Path, *, drafts: bool = False, profile: Profile = Profile(),
                 method_source: str | tuple[str, ...] | None = None, routes=(), grants=()) -> bytes:
    build, report = inspect_tree(root, profile=profile, drafts=drafts, method_source=method_source)
    _require_valid(report)
    return _pack(build, routes=routes, grants=grants)


def _require_valid(report):
    if report['status'] != 'passed':
        raise ValueError('; '.join(f"{d['path']}:{d['line']}: {d['code']} ({d['message']})"
                                   for d in report['diagnostics']))


@dataclass(frozen=True)
class PackReceipt:
    """Author-side evidence only. Not a signature, a selection grant or a wire field."""
    input_id: str
    variants: str
    compiler: str
    ir: int
    pack_sha256: str

    def matches(self, data: bytes, *, expected_input: str, expected_variants: str) -> bool:
        """Check trusted, independently pinned identities against the exact delivered bytes."""
        return (self.input_id == expected_input and self.variants == expected_variants
                and self.compiler == COMPILER and self.ir == IR_VERSION
                and self.pack_sha256 == sha256(data).hexdigest())


def compile_pack_with_receipt(root: Path, *, method_source: str | tuple[str, ...] | None = None
                              ) -> tuple[bytes, PackReceipt]:
    """Compile an explicitly selected native ERB view once. Never consume a previous receipt."""
    if method_source is None:
        raise ValueError('explicit method source required for a selection receipt')
    profile = Profile.native_rules()
    build, report = inspect_tree(root, profile=profile, method_source=method_source)
    _require_valid(report)
    data = _pack(build)
    return data, PackReceipt(input_id(build.manifest), build.profile.variants, build.compiler,
                             build.ir_version, sha256(data).hexdigest())


def _anchor_projected_spans(unit, path):
    """An adapted synthetic operation can map to an originally blank line.

    Use the actual enclosing source declaration as its provenance when there
    is no independent written token, never invent an extra byte of source.
    All nonempty source spans and the executable unit are otherwise unchanged.
    """
    def anchor(item):
        at = item.at
        if at.start != at.stop:
            return item
        header = unit.header
        if not (at.line > 0 and at.start >= 0 and header.line > 0
                and 0 <= header.start < header.stop):
            raise ValueError(f'{path}:{at.line}: invalid projected span')
        return item._replace(at=header)

    return replace(unit, ops=tuple(anchor(op) for op in unit.ops),
                   private=tuple(anchor(decl) for decl in unit.private))


def _ordered_winners(build):
    profile = build.profile
    ordered_winners = {}
    if build.ordered_labels:
        if profile.load_order == 'unknown':
            raise ValueError('missing load-order policy')
        engine_rank = {path: position for position, path in enumerate(build.engine_order)}
        locations = defaultdict(list)
        for path, group in build.files.items():
            for slot, unit in enumerate(group):
                if unit.name in build.ordered_labels:
                    locations[unit.name].append((path, slot))
        for key, sites in locations.items():
            if len(sites) > 1 and all(path in engine_rank for path, _ in sites):
                ordered_winners[key] = min(sites, key=lambda loc: (
                    engine_rank[loc[0]], build.files[loc[0]][loc[1]].header.line, loc[1]))
    if set(ordered_winners) != build.ordered_labels:
        raise ValueError('incomplete ordered labels')
    return ordered_winners


def _preflight(build: Build):
    profile = build.profile
    build.check_inert()
    # Match launch._check_tables for the native-rules profile. Chara is the only
    # nested runtime table directory; ERB/resources CSVs are provenance only.
    for source in build.manifest:
        if source.kind != 'csv':
            continue
        parts = source.path.split('/')
        if len(parts) == 2 and parts[0].casefold() == 'csv':
            continue
        if profile.adapted and len(parts) >= 2 and all(
                p and p not in ('.', '..') and p.isprintable() and not p.endswith((' ', '.'))
                and '\\' not in p and ':' not in p for p in parts):
            if (parts[0].casefold() in ('resources', 'erb') or
                    len(parts) == 3 and [p.casefold() for p in parts[:2]] == ['csv', 'chara']):
                continue
        raise ValueError(f'{source.path}:1: expected CSV/<table>.csv or verified native table path')
    # Preflight declarations in every unit, not just the entry point or reachable calls.
    for key, definition in build.symbols.macros.items():
        if key in SYSTEM_VARIABLES:
            raise ValueError(f'{definition.path}:{definition.line}: system variable macro')
    cells = 0
    shared_names = {shared.name.upper() for shared in build.symbols.shared.values()}
    for count, shared in enumerate(build.symbols.shared.values(), 1):
        cells += shared.cells
        if count > 100_000 or cells > 8_000_000:
            path = build.manifest[shared.source].path
            raise ValueError(f'{path}:{shared.line}: shared limits')
    ordered = []
    targets = {}
    origins = {}
    placeholders = {}
    ordered_winners = _ordered_winners(build)
    inactive = build.inactive_paths
    for index, source in enumerate(build.manifest):
        if source.path in build.inert or source.path in inactive:
            continue  # Still present in sources, never a callable unit or origin.
        for slot, unit in enumerate(build.files.get(source.path, ())):
            if profile.adapted:
                unit = _anchor_projected_spans(unit, source.path)
            if unit.issues:
                issue = unit.issues[0]
                raise ValueError(f'{source.path}:{issue.at.line}: {issue.code}')
            private_names = set()
            for decl in unit.private:
                name = decl.name.upper()
                if name in shared_names or name in private_names:
                    raise ValueError(f'{source.path}:{decl.at.line}: private name collides with shared or local declaration')
                private_names.add(name)
            if unit.name in ('system_title', 'system_loadend') and unit.params:
                raise ValueError(f'{source.path}:{unit.header.line}: system entry cannot take arguments')
            if unit.name != unit.source_name.casefold():
                raise ValueError(f'{source.path}:{unit.header.line}: ambiguous label')
            ranked = unit.name in ordered_winners
            if ranked and (unit.method and (unit.returns != 'str' or any(p.default is None for p in unit.params))
                           or unit.ops[0].kind == 'placeholder'):
                raise ValueError(f'{source.path}:{unit.header.line}: invalid ordered label')
            if unit.ops[0].kind == 'placeholder':
                if not profile.adapted or unit.name in placeholders:
                    raise ValueError(f'{source.path}:{unit.header.line}: invalid placeholder')
                placeholders[unit.name] = [dict(source=index, header=list(unit.header))]
                continue
            group = build.method_groups.get(unit.name)
            if group:
                pos = 1 + len(origins[unit.name]) if unit.name in targets else 0
                if not profile.adapted or not unit.method or pos >= len(group) or group[pos] != (source.path, slot):
                    raise ValueError(f'{source.path}:{unit.header.line}: invalid method group')
            if unit.name in targets and not ranked:
                primary = ordered[targets[unit.name][0]][1]
                # Compare again after argument completion. Origins are metadata,
                # not additional executions, frame allocations or label entries.
                if not profile.adapted or not (equal_ir(primary, unit) if group else same_body(primary, unit)):
                    raise ValueError(f'{source.path}:{unit.header.line}: ambiguous label')
                origin = dict(source=index, header=list(unit.header), ops=[list(op.at) for op in unit.ops])
                if group:
                    origin.update(method=list(unit.method), private=[list(d.at) for d in unit.private])
                elif unit.private:
                    # same_body above rechecks private lifetimes after argument completion.
                    origin['private'] = [list(d.at) for d in unit.private]
                origins[unit.name].append(origin)
                continue
            origins[unit.name] = []
            cells += (unit.local_size or 0) + (unit.locals_size or 0)
            if cells > 8_000_000:
                raise ValueError(f'{source.path}:{unit.header.line}: local limits')
            for decl in unit.private:
                # A reference borrows the caller's array; its storage was counted there.
                if not isinstance(decl, PrivateRef):
                    cells += decl.size * decl.second if isinstance(decl, PrivateMatrix) else decl.size
                if cells > 8_000_000:
                    raise ValueError(f'{source.path}:{decl.at.line}: private limits')
                if decl.name.upper() in SYSTEM_VARIABLES or decl.name.casefold().upper() in SYSTEM_VARIABLES:
                    raise ValueError(f'{source.path}:{decl.at.line}: system variable collision')
            if not ranked or ordered_winners[unit.name] == (source.path, slot):
                targets[unit.name] = (len(ordered), unit.source_name)
            ordered.append((index, unit))
    if any(len(origins.get(k, ())) + 1 != len(g) for k, g in build.method_groups.items()):
        raise ValueError('incomplete method origins')
    if 'system_title' not in targets:
        raise ValueError('one SYSTEM_TITLE is required for a native pack')
    engine_order = None
    if profile.load_order != 'unknown':
        if not build.engine_order:
            raise ValueError('missing engine order')
        scripts = {source.path for source in build.manifest if source.kind in ('erb', 'story')}
        if (len(build.engine_order) != len(set(build.engine_order))
                or set(build.engine_order) != scripts):
            raise ValueError('invalid engine order')
        by_path = {source.path: index for index, source in enumerate(build.manifest)}
        try:
            files = [by_path[path] for path in build.engine_order]
        except KeyError:
            raise ValueError('invalid engine order') from None
        engine_order = {'sorted': profile.load_order == 'emuera-sorted-v1', 'files': files}
    return ordered, targets, origins, placeholders, engine_order


def _pack(build: Build, *, routes=(), grants=()) -> bytes:
    ordered, _, origins, placeholders, _ = _preflight(build)
    # The editor can prove a winner while retaining each physical label.
    # A standalone v1 pack still needs explicit executable routing.
    if placeholders or build.ordered_labels:
        raise ValueError('SPEC_CONFLICT: explicit duplicate/placeholder routing required')
    supplied = tuple(sorted(grants, key=lambda b: b.id))
    grants = read_requirements(ordered)
    if supplied and supplied != grants:
        raise ValueError('PACK_CAPABILITY: expected exact native read descriptors')
    data = encode_build(build, ordered, origins, routes=routes, grants=grants)
    verify_package(data, tables=runtime_tables(build), grants=grants)
    return data


def _rule_proof(build: Build) -> dict:
    """Offline declaration/edit proof only. Never serialized or fed into the binary encoder."""
    ordered, targets, origins, placeholders, engine_order = _preflight(build)
    units = []
    for index, unit in ordered:
        path = build.manifest[index].path
        header = f'{path}:{unit.header.line}'
        ops = []
        for op in unit.ops:
            where = f'{path}:{op.at.line}'
            exact = op.exact_target
            if (build.engine_order and type(op.value) is Call
                    and (op.kind in ('trycall', 'tryjump') or op.kind == 'call' and not op.value.args)
                    and op.value.name not in targets):
                exact = exact or op.value.name
                if exact.lower() != op.value.name or any(a is None for a in op.value.args):
                    raise ValueError(f'{where}: invalid missing call')
                value = dict(type='Call', name=op.value.name, target=None,
                             args=_encode(op.value.args, targets, where, depth=6))
            elif (build.engine_order and op.kind == 'call-form-args'
                  and (len(op.value.form.fragments) == 1 or len(op.value.form.fragments) == 2
                       and op.value.form.fragments[1] == Slot('ARGS', (0,)))):
                if op.routes is None or any(steps != () for _, steps in op.routes):
                    raise ValueError(f'{where}: unbound callback')
                value = _encode(op.value, targets, where, depth=5)
                if op.routes:
                    value['targets'] = [targets[name][0] for name, _ in op.routes]
                elif len(op.value.form.fragments) == 1 and len(op.value.args) == 1:
                    value['lookup'] = 'indexed-text'
                else:
                    raise ValueError(f'{where}: unbound callback')
            elif (build.engine_order and op.kind in ('call-form-args', 'call-compound-args', 'try-form-args', 'try-catch-form-args')
                  and (op.kind == 'call-compound-args' and len(op.value.args) == 2
                       or (any(type(a) is BorrowedTextVector for a in op.value.args)
                           and not any(steps and 'borrow' in steps for _, steps in op.routes or ())))):
                if (not op.routes or any(steps != () for _, steps in op.routes)
                        or not all(type(a) is BorrowedTextVector for a in op.value.args)):
                    raise ValueError(f'{where}: unbound reference targets')
                value = _encode(op.value, targets, where, depth=5)
                value['targets'] = [targets[name][0] for name, _ in op.routes]
            elif build.engine_order and op.kind in ('try-form', 'try-form-args', 'try-catch-form', 'try-catch-form-args',
                                                    'try-catch-jump-form', 'try-catch-jump-form-args'):
                if op.routes is None:
                    raise ValueError(f'{where}: unbound TRY routes')
                form = op.value if isinstance(op.value, FormCall) else FormCall(op.value, ())
                value = _encode(form, targets, where, depth=5)
                value['routes'] = [dict(target=targets[name][0], steps=None if steps is None else list(steps))
                                   for name, steps in op.routes]
            else:
                operand = op.value
                if build.engine_order:
                    if op.kind in ('if', 'elseif'):
                        operand = _fold_spine(operand)
                    elif op.kind == 'store' and operand.operator == '=':
                        operand = operand._replace(value=_fold_spine(operand.value))
                value = _encode(operand, targets, where, depth=5)
            kind = 'trycall' if op.kind == 'try-original-name' else op.kind
            if kind in ('trycall', 'tryjump') and op.value.name in targets:
                exact = targets[op.value.name][1]
            ops.append(dict(kind=kind, value=value, at=list(op.at), exact_target=exact))
        units.append(dict(source=index, name=unit.source_name, header=list(unit.header),
                          localSize=unit.local_size, localsSize=unit.locals_size,
                          params=_encode(unit.params, targets, header), private=_encode(unit.private, targets, header),
                          method=_encode(unit.method, targets, header), returns=unit.returns,
                          origins=origins[unit.name],
                          placeholders=placeholders.get(unit.name, []), ops=ops))
    packet = dict(compiler=build.compiler, ir=build.ir_version,
                  sources=[asdict(s) for s in build.manifest], units=units,
                  shared=[d.wire() for d in build.symbols.shared.values()])
    if engine_order is not None:
        packet['engineOrder'] = engine_order
    return packet


def _publish(output: Path, data: bytes) -> None:
    # Publish only a closed, complete file. Atomic no-clobber, even if another
    # writer wins the name during compilation. Never remove a previous result.
    out = NamedTemporaryFile(dir=output.parent, delete=False)
    temp = Path(out.name)
    try:
        with out:
            out.write(data)
            out.flush()
            os.fsync(out.fileno())
        if temp.read_bytes() != data:
            raise ValueError('WRITE_CONFLICT: staged package changed')
        os.link(temp, output)
    finally:
        temp.unlink()


def _full_gate(root):
    """Resolve source and event evidence. Gaps are exclusions, not compilation failures."""
    import csv
    import io
    from .binary_pack import frozen_table
    from .trace_sources import output_root
    evidence = output_root() / 'W1'
    with (evidence / 'sources.csv').open(encoding='utf-8-sig', newline='') as f:
        rows = list(csv.DictReader(f))
    with (evidence / 'missing.csv').open(encoding='utf-8-sig', newline='') as f:
        missing = list(csv.DictReader(f))
    functions = frozen_table('04-functions-2595.csv', 2595,
                             '8eef6fb7580df11cdf469dc83353498bf3291edb2fed6dee1ca783812ee391f7')
    events = frozen_table('04-events-123.csv', 123,
                          '4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf')
    for row in events:
        if int(row['共因组']) in (13, 19, 29, 46, 47):
            row['分层'] = 'Tier 2'
    effective = io.StringIO(newline='')
    writer = csv.DictWriter(effective, fieldnames=list(events[0]))
    writer.writeheader()
    writer.writerows(events)
    if sha256(effective.getvalue().encode('utf-8-sig')).hexdigest() != (
            '0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612'):
        raise ValueError('D6: effective projection drift')
    by_id = {r['function_id']: r for r in rows}
    if len(rows) != len(by_id) or set(by_id) != {r['函数ID'] for r in functions}:
        raise ValueError('W1: incomplete or duplicate source ledger')
    reasons = defaultdict(list)
    for r in missing:
        if r['function_id'] not in by_id or any(r[k] != by_id[r['function_id']][k] for k in (
                'source_path', 'first_line', 'last_line', 'source_sha256', 'source_byte_start', 'source_byte_end')):
            raise ValueError('W1: missing row does not match the source ledger')
    absent = {r['function_id'] for r in missing}
    if len(absent) != len(missing) or absent != {r['function_id'] for r in rows if r['status'] == 'MISSING'}:
        raise ValueError('W1: inconsistent missing ledger')
    for f in functions:
        fid = f['函数ID']
        r = by_id[fid]
        if (r['source_path'], r['first_line'], r['last_line']) != (f['路径相对4.981'], f['首行'], f['末行']):
            raise ValueError(f'W1 source identity drift: {fid}')
        if (r['actor'], r['author'], r['entry']) != (f['角色'], f['作者'], f['函数']):
            raise ValueError(f'W1 source owner drift: {fid}')
    from .kojo_relink import plan
    from .trace_sources import TABLES
    frozen_files = {r['路径相对4.981']: r['源SHA256'].lower() for r in
                    frozen_table('04-files-180.csv', *TABLES['04-files-180.csv'])}
    if any(frozen_files.get(r['source_path']) != r['source_sha256'] for r in rows):
        raise ValueError('W4: source SHA differs from D2')
    links = plan(root, rows, events)
    for r in rows:
        fid, status = r['function_id'], r['status']
        # These dispositions select original inputs, never a historical alias.
        # Old missing intervals without an independent-source ruling stay pending.
        original = ((r['source_path'], int(r['first_line'])) in links.rows or
                    status == 'MISSING' and r['coverage_kind'] == 'ORIGINAL_AUTHOR' or
                    status in ('DIRECT_SOURCE', 'DYNAMIC_CANDIDATE'))
        if ((not original and status not in ('PACKED', 'MAPPED', 'RETIRED')) or not r['evidence'] or
                r['source_sha256_verified'] != 'True' or r['source_rows_verified'] != 'True'):
            path, first, last = r['source_path'], int(r['first_line']), int(r['last_line'])
            reasons[path, first].append((last, fid, status))
            print(f'W1 non-executable {fid} {status} {path}:{first}-{last}', file=sys.stderr)
    for r in events:
        path, first, last = r['路径相对4.981'], int(r['首行']), int(r['末行'])
        if (path, first) in links.tier_sources:
            continue  # source-only admission; D6 event evidence stays on its separate ledger
        reasons[path, first].append((last, 'D6:' + r['跳过CSV行'], r['分层']))
        print(f"D6 non-executable {r['跳过CSV行']} {r['分层']} {r['作者']} {r['入口']} {path}:{first}-{last}",
              file=sys.stderr)
    return rows, reasons, events, links


def _full_build(root, output, method_source, *, grants=(), compat=()):
    from .binary_pack import LIMIT, full_layout, routing_table
    from .w4_abcd_facade import prepare_inventory, publish
    from tools.authoring import validation
    root = root.resolve(strict=True)
    output = output.absolute()
    if output.resolve().is_relative_to(root) or output.exists():
        raise ValueError('Expected a fresh, isolated candidate path outside PA_SOURCE')
    expected = os.environ.get('PA_SOURCE')
    if expected and root != Path(expected).resolve(strict=True):
        raise ValueError('ROOT must match PA_SOURCE')
    rows, gaps, events, links = _full_gate(root)
    routes = routing_table()
    profile = replace(Profile.native_rules(), baseline='phase-a-game-4981', load_order='emuera-enumerated-v1')
    build, report = inspect_tree(root, profile=profile, method_source=method_source)
    first = next(iter(report['diagnostics']), None)
    if first:
        print(f'W1 first diagnostic: {first}', file=sys.stderr)
    inventory = prepare_inventory(root, build, profile, rows, gaps, events, report, links)
    from .binary_pack import native_sites
    eligible = native_sites(inventory, routes)
    if compat and tuple(compat) != eligible:
        raise ValueError('PACK_CAPABILITY: requested site not proven by original linked source')
    compat = eligible
    data, stats, bindings = full_layout(inventory, routes, grants=grants, compat=compat)
    stats['w4Relink'] = dict(w1SourcesAdmitted=sum(r['coverage_kind'] != 'ORIGINAL_AUTHOR' for r, _ in links.rows.values()),
                            w1SourceHolds=dict(links.held), parameterEventKeys=sum(k[3] == 'event' for k in inventory.w4_sender_keys),
                            iraiSenderKeys=sum(k[3] == 'irai' for k in inventory.w4_sender_keys),
                            declaredSenderEdges=len(inventory.w4_sender_sites), pendingTier1Senders=len(inventory.w4_pending_tier))
    stats['authorizedCompatSites'] = [s.route for s in compat]
    stats.update(firstDiagnostic=first, syntax=report['syntax_validation'],
                 excludedIntervals=len(gaps), d6Events=len(events), sourceFiles=len(inventory.manifest),
                 w1Intervals=sum(not fid.startswith('D6:') for items in gaps.values() for _, fid, _ in items),
                 isolated=True, publishable=False)
    # Conservation is independent of syntax. A failed binder may never license a write.
    if report['status'] != 'passed':
        guard = validation.publication(validation._workspace(root),
                                       {s.path: s.digest for s in inventory.manifest}, compiled=True)
        if guard['status'] != 'passed':
            stats['conservationError'] = guard['diagnostics'][0]
    output.parent.mkdir(parents=True, exist_ok=True)
    report_file = output.with_name(output.name + '.report.json')
    if report_file.exists():
        raise ValueError('Expected a new assessment path')
    print(json.dumps(stats, ensure_ascii=True))
    evidence = dict(stats, exclusions=inventory.blocked, diagnostics=report['diagnostics'],
                    nonExecutable=[(path, first, last, fid, status) for (path, first), items in gaps.items()
                                   for last, fid, status in items],
                    pendingEvents=[(row['跳过CSV行'], row['角色'], row['作者'], row['入口']) for row in events])
    _publish(report_file, json.dumps(evidence, ensure_ascii=False, separators=(',', ':')).encode())
    if stats.get('conservationError'):
        raise ValueError(f"W1 conservation: {stats['conservationError']}")
    if not stats['titleBound']:
        raise ValueError(f"SPEC_CONFLICT: no executable SYSTEM_TITLE: {stats['titleFailure']}; layout measured only")
    if data is None or stats['fileBytes'] > LIMIT:
        raise ValueError(f"PACK_BOUNDS: candidate bytes={stats['fileBytes']}")
    actual = {}
    verify_package(data, tables=runtime_tables(inventory), grants=bindings, compat=compat, source_digests=actual)
    expected_sources = {s.path: s.digest for s in inventory.manifest}
    if any(expected_sources.get(path) != digest for path, digest in actual.items()):
        raise ValueError('PACK_DIGEST: source manifest drift')
    publish(root, output, data)
    if output.read_bytes() != data:
        raise ValueError('WRITE_CONFLICT: isolated package readback mismatch')
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--drafts', action='store_true')
    parser.add_argument('--native-rules', action='store_true')
    parser.add_argument('--full', action='store_true', help='Compile an isolated full-source candidate and measure unresolved work')
    parser.add_argument('--method-source', action='append', help='One exact relative ERB path per independent method pair (native import only)')
    args = parser.parse_args()
    try:
        if args.full:
            if args.drafts or not args.native_rules:
                raise ValueError('--full requires --native-rules and the original tree')
        method_source = tuple(args.method_source) if args.method_source else None
        if args.output.suffix.lower() in ('.story', '.erb', '.erh', '.csv', '.sav'):
            raise ValueError('output must not be a source or save file')
        if args.full:
            return _full_build(args.root, args.output, method_source)
        profile = Profile.native_rules() if args.native_rules else Profile()
        build, report = inspect_tree(args.root, drafts=args.drafts, profile=profile, method_source=method_source)
        _require_valid(report)
        data = _pack(build)
        _publish(args.output, data)
        if args.output.read_bytes() != data:
            raise ValueError('WRITE_CONFLICT: package readback mismatch')
        report.update(writes=True, build_ok=True)
        print(json.dumps(report, ensure_ascii=True))
    except (ValueError, OSError, RecursionError) as exc:
        print(f'N01: pack failed: {exc}', file=sys.stderr)
        return 2
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
