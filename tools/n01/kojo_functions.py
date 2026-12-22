"""4.981 method adapters. The candidate still owns provenance, edges and selection."""
from collections import ChainMap
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_indices as indices
from .compiler import lower
from .equivalence import equal_ir
from .symbols import Symbols
from .terms import Expr, Invalid, Literal, TextMethod, _index_shadowed, calls


# These are complete reviewed source definitions. External signatures stay
# identical. No static private storage is transferred between implementations.
_PICK = 'k17_rs'
_NR = 'm_kojo_k103_randnr'
_LAYOUTS = {
    _PICK: (17, 'アリス', '256c5cb50ce4034981c60015993b9c6e9efac94865427ec10c6f415832241e20',
            '2375b3e57c9dcefd75b08249e00b21bfe6d228286a7042b23772bec3baf02bc9'),
    _NR: (103, '強気デレ夢子', 'e76989289e8096cf1fab051c0254145dcebd017e47630056ef9443dff8e70384',
          '1610913cabb951ef52a18f736054e27c409748247b5572908cbfbf071be3b73f'),
}


def compatible(row, previous, prior, unit, scope, raw):
    """Only on a verified changed auxiliary candidate; never modify either ABI."""
    key = unit.name
    if key not in _LAYOUTS:
        return False
    actor, author, old_hash, new_hash = _LAYOUTS[key]
    before = previous.get((row['old_path'], row['old_line']))
    if (row['status'] != 'changed' or row['kind'] != 'auxiliary' or row['conflict']
            or (row['actor'], row['author'], row['raw_hash']) != (actor, author, new_hash)
            or not before or before['raw_hash'] != old_hash or before['conflict']
            or before['name'] != prior.source_name or prior.source_name != unit.source_name
            or row['name'] != unit.source_name or prior.header.line != row['old_line']
            or not prior.method or not unit.method or not prior.ops or prior.issues or prior.empty_candidate
            or not kc.auxiliary_frame(unit) or not equal_ir(prior.params, unit.params)
            or prior.returns != unit.returns or (unit.local_size, unit.locals_size) != (1, 1)):
        return False
    # Reparse the exact block without any folder projection. In particular,
    # don't accept a projected label, a different RNG or an extra nested call.
    lines = raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
    block = '\n'.join(lines[row['line']-1:row['end']]).encode()
    if sha256(block).hexdigest() != new_hash:
        return False
    group = lower(block, author=False, aliases={}, symbols=scope)
    if len(group) != 1 or not equal_ir(group[0], unit):
        return False
    edges = [c.name for op in unit.ops for c in calls(op.value)]
    if key == _PICK:
        # SPLIT overwrites a fresh vector. The swap-with-last, RESULTS stores
        # and all draws belong to the release code, not the old ARRAYREMOVE.
        return (not edges and unit.returns == 'str' and len(unit.private) == 3
                and all(d.dynamic for d in unit.private))
    return not unit.private and unit.returns == 'int' and edges == ['randnr']


_DICT = 'ERB/ステータス表示関連/CN_GRAPHIC/_Dictionary.ERB'
_SUPPORT = 'ERB/魔改内容/SUPPORT.ERB'
_PUBLIC = {
    'DIC_SET': '115b2333019c8f60625b69e52ad673428c78d4ef35e9e7dccc9dd2cdd832681b',
    'DIC_CONTAINSKEY': '46c886a6809c18e5bb82dadda7fdc1f76dcadd9576968f65cf0462284b0ee0b0',
    'DIC_GET': 'e3263046d7a38f615f5e110b4226c8592701c48d4c54fb843413d62733852165',
    'RANDNR': '68beba080836d80f1665682fc0999eae8976ecb5e53ecd42d4a2a5a69b4c83d3',
}


def _rng(new, scope, package, unique):
    # The DIC routines write all four temporary shared slots. Reuse exactly
    # those v17 slots; never introduce a header or replace an old dictionary.
    header = _DICT[:-1] + 'H'
    reference = Symbols(native=True, engine_ordered=True)
    reference.header(header, indices._read(new, header))
    for name in ('_DIC_INDEX_OPEN', '_DIC_INDEX_CLOSE', '_DICTIONARY_LEFT', '_DICTIONARY_RIGHT'):
        prior = scope.shared.get(name)
        if (not prior or name not in reference.shared
                or replace(prior, source=0, line=0) != replace(reference.shared[name], source=0, line=0)):
            return {}
    sources = {_DICT: indices._read(new, _DICT), _SUPPORT: indices._read(new, _SUPPORT)}
    result = {}
    for name, digest in _PUBLIC.items():
        path = _SUPPORT if name == 'RANDNR' else _DICT
        raw = sources[path]
        hits = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
        if len(hits) != 1 or sha256(hits[0].group()).hexdigest() != digest:
            return {}
        # Same-width alpha conversion on the four reviewed intervals only.
        # DIC_* headers and the three calls in RANDNR are the only matches.
        block, count = re.subn(rb'\bDIC_(?=(?:GET|SET|CONTAINSKEY)\()', b'O98_', hits[0].group())
        label = name.replace('DIC_', 'O98_')
        key = label.casefold()
        if (count != (3 if name == 'RANDNR' else 1) or unique.get(key) or package.labels[key]
                or package.declarations[label] or _index_shadowed(label, scope)):
            return {}
        scope = kc.helper_symbols(scope, [(key, block)])
        masked = re.sub(rb'[^\r\n]', b' ', raw[:hits[0].start()]) + block
        group = lower(masked, author=False, aliases={}, symbols=scope)
        if len(group) != 1:
            return {}
        u, = group
        if u.source_name != label or not u.method or not kc.auxiliary_frame(u):
            return {}
        seen = set()
        try:
            for op in u.ops:
                for edge in calls(op.value):
                    kc.checked_edge(op, edge, result[edge.name][2], package)
                    seen.add(edge.name)
        except (KeyError, Invalid):
            return {}
        if seen != (result.keys() if name == 'RANDNR' else set()):
            return {}
        result[key] = path, masked, u
    return result


def prepare(old_root, new, scope, package, unique, old, eligible):
    """Return the optional RNG closure and evidence for projected tag guards."""
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return {}, None
    rng = _rng(new, scope, package, unique) if _NR in eligible else {}
    face = old.get('alcohol_face')
    if not face or face[0] != 'ERB/COMMON.ERB' or package.labels['alcohol_face'] != 1 or unique.get('alcohol_face'):
        return rng, None
    tags = indices._face_tags(old_root, new, scope, indices._header(new))
    if len(tags) != 4:
        return rng, None
    # _face_tags attests the exact three source bodies and all eight constants.
    # Match the actual old IR as well: no assumption about a same-named stub.
    raw = indices._read(old_root, face[0])
    block = re.search(rb'(?ims)^@ALCOHOL_FACE\b.*?(?=^@|\Z)', raw)
    u = face[1]
    if not block or u.header.line != raw.count(b'\n', 0, block.start()) + 1 or not u.adapted_return:
        return rng, None
    parsed = lower(block.group(), author=False, aliases={}, symbols=scope)
    view = replace(u, adapted_return=False)
    if (len(parsed) != 1 or not equal_ir(parsed[0], u) or not kc.auxiliary_frame(view)
            or any(any(calls(op.value)) for op in u.ops)):
        return rng, None
    return rng, (tags, view)


def method_scope(scope, row, rng):
    # Grant the real RANDNR declaration only to the owning wrapper's file.
    if rng and row and row['raw_hash'] == _LAYOUTS[_NR][3]:
        return replace(scope, methods=frozenset(scope.methods) | {'randnr'})
    return scope


def _comparisons(value):
    if isinstance(value, Expr):
        if (value.op in ('==', '!=') and type(value.args[0]) is TextMethod
                and value.args[0].name == 'alcohol_face' and type(value.args[1]) is Literal):
            yield value.op, value.args[1].text
        else:
            for part in value.args:
                yield from _comparisons(part)


def known_for(unit, raw, known, proof):
    """Per-caller only. Never grant v17's padded/translated string to a print.

    The four tag mappings are bijective. Require every use to be a projected
    comparison, including both short-circuit arms and nested argument reads.
    """
    used = False
    for op in unit.ops:
        count = 0
        for edge in calls(op.value):
            if edge.name == 'randnr' and unit.name != _NR:
                raise Invalid('unproved-randnr-caller')
            if edge.name == _PICK and len(edge.args) >= 3:
                n = edge.args[2]
                if n is not None and (type(n) is not int or not 0 <= n <= 100):
                    raise Invalid('unproved-results-capacity')
            if edge.name == 'alcohol_face':
                count += 1
        if not count or not proof:
            continue
        tags, target = proof
        text = raw[op.at.start:op.at.stop].decode('utf-8').partition(';')[0].rstrip()
        expected = [(m['op'], tags.get(m['tag'])) for m in indices._COMPARE.finditer(text) if m['lhs']]
        if (op.kind not in ('if', 'elseif') or len(expected) != count
                or expected != list(_comparisons(op.value))):
            return known
        used = True
    return ChainMap({'alcohol_face': target}, known) if used else known
