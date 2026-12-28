"""Incoming-only kojo method scopes. Never install a public procedure or a global header."""
from collections import defaultdict
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import lower
from .kojo_indices import _read
from .terms import Invalid, _index_shadowed, calls


# Complete reference blocks, dependencies before callers. PRINT_MALE_CN keeps
# the custom GOTO, all CASE arms and the actual result-preserving SPLIT_SINGLE.
_PUBLIC = {
    'ERB/COMMON.ERB': {
        'IS_MALE': 'f3045793ae2c40da91f4b6baec387531b5ee8db8b7c793ca981bbaa83fcd51f9',
    },
    'ERB/fromEN/MISC.ERB': {
        'SPLIT_SINGLE': '3956f4022d0b8b2eb42c84764ebaab2b76361c66a189ac8da42f10e97b7da572',
    },
    'ERB/魔改内容/TRANSLATION/GRAMMAR_CN.ERB': {
        'PRINT_MALE_CN': 'b9e6349d226191c279ab7eb8eaaa4674d4f2b4230ea17252fa8db3c5df4ffac3',
        'HE_SHE_CN': '8e8f746cfee0103a5abf8b7dd3be182d92c9886776de46e46f40aa7fecba7313',
        'HIS_HER_CN': 'bdc4ffc8f302e4161ad3f13d2afcc5723c568538e2f654157a67649721972ad5',
        'HIM_HER_CN': 'e1ea23f190999af67aa72b2b99907db301608bb4049cb574247c7497de427947',
        'HIS_HERS_CN': '993a134fe34b90d0f14f5f434ab347ffca7ba54e7adffe0a35d46bb0667409d1',
        'HES_SHES_CN': '58e944db51d49c7fa7ec57eb9284cd8b2085486cd9d353114d5f07e236c86d9b',
        'HIMSELF_HERSELF_CN': 'b291a7eaa502abf88b072da309dd457ff8c854c1a2be9a9d9639242f5296246e',
    },
}


def prepare(new, scope, package, unique):
    """Before kojo_output.prepare. Return an incoming view and dependency-only units."""
    common = {}
    gender = scope.names.get(('TALENT', '性別'))
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not gender or gender.number != 2 or _index_shadowed('性別', scope)):
        return scope, common
    for path, methods in _PUBLIC.items():
        raw = _read(new, path)
        for name, digest in methods.items():
            key = name.casefold()
            if unique.get(key) or package.labels[key] or package.declarations[name] or _index_shadowed(name, scope):
                continue
            matches = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
            if len(matches) != 1 or sha256(matches[0].group()).hexdigest() != digest:
                continue
            block = matches[0]
            local = kc.helper_symbols(scope, [(key, block.group())])
            if key not in local.methods:
                continue
            view = re.sub(rb'[^\r\n]', b' ', raw[:block.start()]) + block.group()
            group = lower(view, author=False, aliases={}, symbols=local)
            if len(group) != 1:
                continue
            unit, = group
            if unit.source_name != name or not unit.method or not kc.auxiliary_frame(unit):
                continue
            try:
                for op in unit.ops:
                    for edge in calls(op.value):
                        kc.checked_edge(op, edge, common[edge.name][2], package)
            except (KeyError, Invalid):
                continue
            common[key] = path, view, unit
            scope = local
    return scope, common


def edges(leaves):
    """Seed the existing closure with actual public calls, not just zero-cost leaves."""
    return {k: {edge.name for op in u.ops for edge in calls(op.value)} for k, (_, _, u) in leaves.items()}


def freeze(selected, leaves, index, frozen):
    """Combine selected disjoint intervals, including D's SPLIT_G in COMMON.ERB."""
    by_file = defaultdict(list)
    for key in selected & leaves.keys():
        path, view, unit = leaves[key]
        by_file[path].append((unit.header.start, view, unit))
        index[key] = {'path': path}
    for path, entries in by_file.items():
        if path in frozen:
            raise ValueError('Public source overlaps personal scope')
        entries.sort(key=lambda item: item[0])
        raw = bytearray(entries[-1][1])
        end = 0
        for start, view, unit in entries:
            if not end <= start < len(view):
                raise ValueError('Overlapping public method blocks')
            raw[start:len(view)] = view[start:]
            end = len(view)
        frozen[path] = bytes(raw), tuple(u for _, _, u in entries)


_TF = 'tf_player_name'
_FAIRY_METHODS = {
    'tf_text_color': ('fe32e47669fb5be6ec5277dbf7e8c2f5a8df18963fd493fac9168d36c92aff5b', ('TF_TEXT_NO',)),
    'tfdp_taste': ('647b96fdc5aafff12d3f83803084838d5d9d756a2e820d98cc5c7ed7e69658cf', ('TFDP_NO', 'TFDP_OBJECT')),
}
_HELPER = 'd62bad26b40895f26a699dbcfd7c0fec579ae539bc85ee475d4166ae3ccf69d4'
_REGISTERS = {
    5: 'f0a0a53f721790755c4f24325c48d977e4d57212af1bad2b2f909f64a5c5ec1a',
    6: '3a808e037510fe86deed2bdc6ce9223e4c915e09f2834ac2bea5f71f4b034dc6',
    7: 'ac0e3854026943989c241fdc20e289b814104a90d234d774da33a8040cff1e17',
}


def share(methods, index, unique, package, scope):
    """After the inventory digest and auxiliary_candidate gates, before per-book lowering."""
    owner = index.get(_TF)
    if (not owner or owner['kind'] != 'auxiliary' or owner['actor'] != 5 or owner['conflict']
            or owner['status'] != 'added' or owner['raw_hash'] != _HELPER or unique[_TF] != 1
            or owner['author'] != '幻想乡最完美的三妖精' or package.opaque or package.labels[_TF]
            or package.declarations[_TF.upper()] or _index_shadowed(_TF.upper(), scope)):
        return {}
    books = {}
    for actor, digest in _REGISTERS.items():
        key = f'm_kojo_k{actor}_1'
        reg = index.get(key)
        if (not reg or reg['kind'] != 'resolver' or reg['status'] != 'added' or reg['conflict']
                or reg['actor'] != actor or reg['author'] != owner['author'] or reg['raw_hash'] != digest
                or unique[key] != 1 or package.labels[key] or not kc._book(reg)):
            return {}
        books[actor] = kc._book(reg)
    if books[5] != kc._book(owner):
        return {}
    blocks = [raw for k, raw in methods.get(books[5], ()) if k == _TF]
    if len(blocks) != 1 or sha256(blocks[0]).hexdigest() != _HELPER:
        return {}
    for actor in (6, 7):
        methods.setdefault(books[actor], []).append((_TF, blocks[0]))
    # Parse permission only. Actual edges require a typed direct call below.
    for name, (digest, _) in _FAIRY_METHODS.items():
        helper = index.get(name)
        bodies = [raw for key, raw in methods[books[5]] if key == name]
        if (not helper or kc._book(helper) != books[5] or helper['kind'] != 'auxiliary'
                or helper['status'] != 'added' or helper['conflict'] or helper['raw_hash'] != digest
                or unique[name] != 1 or package.labels[name] or package.declarations[name.upper()]
                or _index_shadowed(name.upper(), scope) or len(bodies) != 1 or sha256(bodies[0]).hexdigest() != digest):
            continue
        for actor in (6, 7):
            methods[books[actor]].append((name, bodies[0]))
    return {books[i]: owner for i in (6, 7)}


def same_book(row, direct, visible, declarations, shared):
    """Only a direct event→formatter edge may cross; do not remove it from the bundle."""
    owner = shared.get(kc._book(row))
    if (owner and row['kind'] == 'event' and not row['conflict'] and row['book_type'] == '实装候选'
            and _TF in direct and declarations.get(_TF) is owner):
        visible = visible - {_TF}
    if owner and not row['conflict'] and row['book_type'] == '实装候选':
        for name in _FAIRY_METHODS.keys() & direct:
            provider = shared.get((kc._book(row), name))
            if provider and declarations.get(name) is provider:
                visible = visible - {name}
    return kc.same_book(row, visible, declarations)
