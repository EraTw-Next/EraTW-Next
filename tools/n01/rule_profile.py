"""Explicit N01 rule builds and native save copies. No implicit profile discovery.

Pin the ID printed by a trusted offline build, independently of the delivered
files. It commits to compile_rules' checked output; it is not a signature.
For migration, an omitted endpoint profile means the unmodified base and its
ID must be the base file's SHA-256. To undo, use the old data root and original
selection (no rule flags for the base); --list-recovery also uses that selection.
"""
from __future__ import annotations

import argparse
from collections.abc import Iterator
from contextlib import contextmanager
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from . import launch
from .binary_verify import verify_package
from tools.authoring.publication import publish_new


def _receipt(base_digest: str, pack_digest: str, rules: list[dict]) -> bytes:
    if not isinstance(rules, list) or not 1 <= len(rules) <= 64:
        raise ValueError('Expected a nonempty N01 rule list')
    seen = set()
    for rule in rules:
        if (not isinstance(rule, dict) or rule.keys() != {'id', 'version', 'digest'}
                or not all(isinstance(v, str) and v.isprintable() and v for v in rule.values())
                or rule['id'] in seen or not launch.DIGEST.fullmatch(rule['digest'])):
            raise ValueError('Invalid N01 rule record')
        seen.add(rule['id'])
    data = dict(schema='n01-rule-profile-1', base_sha256=base_digest, pack_sha256=pack_digest, rules=rules)
    return (json.dumps(data, sort_keys=True, indent=2) + '\n').encode('ascii')


def build(source: Path, base: Path, packages: list[Path], output: Path,
          method_source: tuple[str, ...] | None = None, *, counter_filter: bool = False) -> str:
    # The player side does not need the authoring compiler or the original ERB.
    from .rule_pack import compile_rules

    source, base, output = map(launch._local, (source, base, output))
    packages = list(map(launch._local, packages))
    if output.exists() or any(output.is_relative_to(p) for p in (source, base, *packages)):
        raise ValueError('Expected a new profile directory outside the inputs')
    raw = launch._read(base)
    merged, records = compile_rules(source, raw, packages, method_source, counter_filter=counter_filter)
    receipt = _receipt(launch._hash(raw), launch._hash(merged), records)
    with TemporaryDirectory(dir=output.parent) as folder:
        staged = Path(folder) / 'profile'
        staged.mkdir(mode=0o700)
        for name, data in (('native.etw', merged), ('receipt.json', receipt)):
            member = staged / name
            with member.open('xb') as stream:
                stream.write(data)
            if launch._read(member) != data:
                raise ValueError('WRITE_CONFLICT: rule profile readback mismatch')
        publish_new(staged, output)
    return launch._hash(receipt)


def _pinned(profile: Path, approval: str, base_digest: str, member: str) -> bytes:
    root = launch._local(profile)
    if not root.is_dir() or {p.name for p in root.iterdir()} != {member, 'receipt.json'}:
        raise ValueError('Expected a sealed N01 rule profile')
    receipt = launch._read(root / 'receipt.json')
    if launch._hash(receipt) != approval:
        raise ValueError('Unapproved N01 rule profile')
    rules = launch._decode(receipt).get('rules')
    raw = launch._read(root / member)
    digest = launch._hash(raw)
    # Reconstruct the entire receipt from the actual bytes, not a declared ID,
    # schema, filename, or a caller-controlled path inside the receipt.
    if digest == base_digest or _receipt(base_digest, digest, rules) != receipt:
        raise ValueError('Incompatible base or damaged N01 rule profile')
    return raw


def _approved(profile: Path, approval: str, base_digest: str, sources: dict, abi: str) -> bytes:
    raw = _pinned(profile, approval, base_digest, 'native.etw')
    origins = {}
    merged = verify_package(raw, source_digests=origins)
    if (merged['hostAbiAndTablesSha256'] != abi or '～N01_RULES.erb' in sources or
            origins.keys() != sources.keys() | {'～N01_RULES.erb'}):
        raise ValueError('PACK_CAPABILITY: unknown rule composition or changed table dependencies')
    return raw


@contextmanager
def selected(profile: Path, approval: str, base_pack: Path, *, expected_base: str | None = None) -> Iterator[Path]:
    """Freeze exactly the approved bytes for launch.prepare or explicit recovery."""
    base = launch._read(base_pack)
    digest = launch._hash(base)
    if expected_base is not None and digest != expected_base:
        raise ValueError('N01 base changed since launcher verification')
    sources = {}
    abi = verify_package(base, source_digests=sources)['hostAbiAndTablesSha256']
    del base
    raw = _approved(profile, approval, digest, sources, abi)
    member = launch._local(profile / 'native.etw')
    with launch._stable_pack(member):
        if launch._read(member) != raw:
            raise ValueError('WRITE_CONFLICT: selected rule pack changed')
        yield member


def _layout(packet: dict, *, composed: bool) -> bytes:
    # The external build pin covers the compiler's operation/binding proof. Also
    # compare the actual ordered declarations, ignoring only relocated positions.
    if packet.keys() - {'format', 'compiler', 'ir', 'sources', 'units', 'shared', 'engineOrder'}:
        raise ValueError('Unknown native save schema')
    declarations = []
    added = len(packet['sources']) - 1
    fields = {'source', 'name', 'header', 'localSize', 'localsSize', 'params', 'private', 'method',
              'returns', 'origins', 'placeholders', 'ops'}
    for index, unit in enumerate(packet['units']):
        if unit.keys() != fields or not isinstance(unit['private'], list):
            raise ValueError('Unknown native declaration layout')
        if composed and unit['source'] == added:
            if (any(unit[k] != [] for k in ('private', 'params', 'origins', 'placeholders'))
                    or any(unit[k] is not None for k in ('localSize', 'localsSize', 'method', 'returns'))):
                raise ValueError('Rule declared additional native storage')
            continue
        if index != len(declarations):
            raise ValueError('Native declarations must precede rule handlers')
        for decl in unit['private']:
            if not isinstance(decl, dict) or 'at' not in decl:
                raise ValueError('Invalid native private declaration')
            del decl['at']
        declarations.append([unit['source'], unit['name'], unit['localSize'], unit['localsSize'],
                             unit['params'], unit['private'], unit['method'] is not None, unit['returns']])
    if composed and len(declarations) == len(packet['units']):
        raise ValueError('Missing native rule handlers')
    return json.dumps([packet['shared'], declarations], sort_keys=True, allow_nan=False).encode()


def migrate(game: Path, base_pack: Path, data_root: Path, generation: str, output: Path, *,
            from_id: str, to_id: str, from_profile: Path | None = None, to_profile: Path | None = None) -> str:
    """Copy only a named, verified native generation to a fresh player directory."""
    if not output.is_absolute() or not isinstance(generation, str) or not launch.DIGEST.fullmatch(generation):
        raise ValueError('Expected an absolute new player directory and an explicit native generation')
    game, base_pack, data_root, output = map(launch._local, (game, base_pack, data_root, output))
    profiles = [launch._local(p) for p in (from_profile, to_profile) if p is not None]
    store = launch._local(data_root / 'n01-saves')
    if (output.exists() or any(output.is_relative_to(p) for p in (game, base_pack, data_root, *profiles))
            or any(p.is_relative_to(store) for p in profiles)
            or any(p.name.casefold() in {'n01-saves', 'n01-checkpoints'} or (p / 'session.lock').is_file()
                   for root in (data_root, output) for p in (root, *root.parents))):
        raise ValueError('Expected a new, independent player directory')
    # One validated base and one CSV snapshot for both identities. Never accept
    # a caller-supplied vault name or transfer an interrupted session/checkpoint.
    vault, base, base_digest, files = launch._selection(game, base_pack, store)
    packet = launch._decode(base)
    sources = packet['sources']
    layout = _layout(packet, composed=False)
    del packet, base

    def identity(profile: Path | None, approval: str) -> str:
        if profile is None:
            if approval != base_digest:
                raise ValueError('Expected the explicit unmodified base digest')
            return vault.name
        # Offline migration of legacy generations only; never a runtime selection.
        raw = _pinned(profile, approval, base_digest, 'native.json')
        merged = launch._check_pack(raw)
        if (len(merged) != len(sources) + 1 or not isinstance(merged[-1], dict)
                or merged[-1].get('path') != '～N01_RULES.erb'):
            raise ValueError('Unknown N01 rule composition')
        for old, new in zip(sources, merged):
            if (not isinstance(old, dict) or not isinstance(new, dict) or not isinstance(old.get('path'), str)
                    or old['path'] != new.get('path') or old['path'] == '～N01_RULES.erb'
                    or old['path'].lower().endswith('.csv') and old != new):
                raise ValueError('Changed N01 source order or CSV dependency')
        if _layout(launch._decode(raw), composed=True) != layout:
            raise ValueError('Incompatible native declaration layout')
        return launch._identity(launch._hash(raw), files)

    source = store / identity(from_profile, from_id)
    target = identity(to_profile, to_id)
    if source.name == target:
        raise ValueError('Use ordinary recovery for the same combination')
    with launch._locked_store(store):
        slots = launch._generation_slots(source, generation)
        # ModStateStore.Pack writes this marker at both ends of a bound slot.
        # Persistent official module versions include the active pack digest,
        # so opaque bytes cannot be migrated across rule profiles. Reject a
        # damaged one-sided marker too, before creating a destination.
        magic = b'ETNMOD01'
        if any(raw.startswith(magic) or raw.endswith(magic) for raw in slots.values()):
            raise ValueError('Pack-bound Mod save cannot migrate between rule profiles; use its original profile')
        new_id = launch._generation(target, slots)
        launch._require_space(output.parent, sum(map(len, slots.values())) + 64)
        with TemporaryDirectory(dir=output.parent) as folder:
            staged = Path(folder) / 'n01-saves'
            with launch._locked_store(staged, create=True):
                launch._first_generation(staged / target, new_id, slots)
                if launch._restore(staged / target) != slots:
                    raise ValueError('Native copy verification failed')
            # Never rename over an existing player directory, even an empty one.
            output.mkdir(mode=0o700)
            staged.rename(output / 'n01-saves')
    return new_id


def main(argv: list[str] | None = None) -> int:
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    commands = cli.add_subparsers(required=True, dest='command')
    author = commands.add_parser('build', allow_abbrev=False)
    author.add_argument('--source', type=Path, required=True)
    author.add_argument('--package', type=Path, action='append', default=[])
    author.add_argument('--counter-filter', action='store_true', help='Repair original debug-only OPTION 97')
    author.add_argument('--method-source', action='append')
    copy = commands.add_parser('migrate', allow_abbrev=False)
    copy.add_argument('--game', type=Path, required=True, help='Directory containing only CSV/')
    copy.add_argument('--data-root', type=Path, required=True)
    copy.add_argument('--generation', required=True)
    for end in ('from', 'to'):
        copy.add_argument(f'--{end}-profile', type=Path)
        copy.add_argument(f'--{end}-id', required=True, help='Approved build ID, or base SHA-256 without a profile')
    for cmd in (author, copy):
        cmd.add_argument('--base', type=Path, required=True)
        cmd.add_argument('--output', type=Path, required=True, help='New directory under an existing parent')
    args = cli.parse_args(argv)
    try:
        if args.command == 'build':
            methods = tuple(args.method_source) if args.method_source else None
            print(build(args.source, args.base, args.package, args.output, methods,
                        counter_filter=args.counter_filter))
        else:
            print(migrate(args.game, args.base, args.data_root, args.generation, args.output,
                          from_id=args.from_id, to_id=args.to_id,
                          from_profile=args.from_profile, to_profile=args.to_profile))
    except (OSError, ValueError) as error:
        cli.error(str(error))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
