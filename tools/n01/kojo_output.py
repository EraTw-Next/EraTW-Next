"""Incoming kojo output dependencies. Never change the writer's symbol table."""
from __future__ import annotations

from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls
from .compiler import lower
from .kojo_indices import _read
from .symbols import Symbols
from .terms import _index_shadowed, calls


# Outside the personal inventory. Only the reviewed, self-contained methods,
# not the other definitions, initialization code or globals in those files.
_PUBLIC = {
    'SPLIT_G': ('ERB/COMMON.ERB', '154714e556100496baab428027fb0fbc264fc997db3da23579069862cac3eb3b'),
    'CAPITALIZE': ('ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB',
                   'a08ada094308fac1d71a5297216cc2a2233c173a6cc54b295994e20d98f20b09'),
}


def _public(new, symbols, package, unique):
    for name, (path, digest) in _PUBLIC.items():
        key = name.casefold()
        if (unique.get(key) or package.labels[key] or package.declarations[name]
                or _index_shadowed(name, symbols) or not (new / path).is_file()):
            continue
        raw = _read(new, path)
        matches = list(re.finditer(rb'(?ims)^@' + name.encode() + rb'\b.*?(?=^@|\Z)', raw))
        if len(matches) != 1 or sha256(matches[0].group()).hexdigest() != digest:
            continue
        block = matches[0]
        # Keep both the file-relative line and byte offsets for the source map.
        view = re.sub(rb'[^\r\n]', b' ', raw[:block.start()]) + block.group()
        # #FUNCTIONS checks its own typed grant during lowering. Keep this
        # provisional scope local until the complete leaf passes frame checks.
        local = kojo_calls.helper_symbols(symbols, [(key, view)])
        if key not in local.text_methods:
            continue
        group = lower(view, author=False, aliases={}, symbols=local)
        if len(group) != 1:
            continue
        unit, = group
        if (unit.source_name == name and unit.method and unit.returns == 'str'
                and kojo_calls.auxiliary_frame(unit)
                and not any(edge for op in unit.ops for edge in calls(op.value))):
            yield key, (path, view, unit)


def _book_views(new, symbols, package, index):
    # This is the book's switch, not a fixed dialogue choice. Only the index
    # is constant; both reads and writes must still resolve to the live cell.
    anchor = index.get('k11_ze')
    name = 'K11EN_ZE'
    if (not anchor or anchor['actor'] != 11 or anchor['kind'] != 'auxiliary' or anchor['status'] != 'added'
            or anchor['raw_hash'] != '577e89fbcb4c5cf81ead6146d7c3d6fa164b2809a9a6677e2f0ed5949d2323f8'
            or _index_shadowed(name, symbols) or package.declarations[name] or package.labels[name.casefold()]
            or ('CFLAG', name) in symbols.names or symbols.sum_sizes.get('CFLAG', 0) <= 1091):
        return {}
    folder = anchor['path'].rpartition('/')[0]
    path = folder + '/M_KOJO_K11_TR.ERH'
    if not (new / path).is_relative_to(new) or not (new / path).is_file():
        return {}
    header = Symbols(native=True, engine_ordered=True)
    header.header(path, _read(new, path))
    if header.constant(name) != 1091:
        return {}
    return {folder: replace(symbols, constants={**symbols.constants, name: header.constants[name]},
                            constant_keys={**symbols.constant_keys, name: name}, reserved=symbols.reserved | {name})}


def prepare(new, symbols, package, unique, index):
    """After helper_symbols: return fallback view, per-folder views, and public leaves.

    unique counts all incoming labels; index contains admitted personal rows.
    Bind and charge each (path, projected bytes, unit) only through a selected
    caller's dependency closure. A parse grant alone must never select a leaf.
    """
    if not (symbols.native and symbols.engine_ordered and not symbols.kojo_base and not package.opaque):
        return symbols, {}, {}
    leaves = dict(_public(new, symbols, package, unique))
    granted = frozenset(leaves)
    view = replace(symbols, methods=frozenset(symbols.methods) | granted,
                   text_methods=symbols.text_methods | granted)
    return view, _book_views(new, view, package, index), leaves
