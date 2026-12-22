"""Private 4.981 equipment messages for the incoming TRAIN_MESSAGE only."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import lower
from .kojo_indices import _read
from .kojo_state import _available
from .symbols import Symbols, canonical_key
from .terms import Invalid, Parameter, Slot, _index_shadowed, calls


_EVENT = 'ERB/口上・メッセージ関連/EVENT_MESSAGE.ERB'
_COM = 'ERB/コマンド関連/COMF/'
# Complete blocks in dependency order. Do not bind any of the v17 homonyms.
_BLOCKS = {
    'TEXTR': ('KJ98R', 'ERB/COMMON.ERB',
              '43138c79e79d2a0996c309472187192fda1977bb4b735aeaed685101e7c9e33a'),
    '上半身内衣チェック': ('KJ98_CLOTH', 'ERB/衣服/CLOTHES.ERB',
                     'd3eb104190a778218158be7e6c98c8aa7b4e5237e923e3a19fe2b1fb5dd30993'),
    'NIPPLE_DESCRIPTION': ('KJ98_NIPPLE', _EVENT,
                           '232c422f3ea9f7027183dbafe62972a97a5aba445aac257ecf4c39b974de751f'),
    'OPPAI_DESCRIPTION': ('KJ98_OPPAI', _EVENT,
                          '25ee4e190b5d386b76764b0dfe8d368e4edd1547d13ea4ad615e71344a7e74f7'),
    'MESSAGE_EQUIP_COM11': ('KJ98_EQUIP11', _COM + 'COMF11 乳首吸い.ERB',
                            '6975d310cc72bfc4b0b733dfeec0ff3c0896e10950f704b5f0f7f5c5d99ea973'),
    'MESSAGE_EQUIP_COM12': ('KJ98_EQUIP12', _COM + 'COMF12 胸揉み.ERB',
                            'a6ddb5f8791a54648930d91eb8a50527084426c934e19a896d03b75a853eb7af'),
}
_COLUMNS = {
    'EX': {'Ｂ絶頂': 3}, 'PALAM': {'快Ｂ': 3, '情欲': 11}, 'ABL': {'Ｂ感覚': 3, '戦闘能力': 42},
    'TALENT': {'性別': 2, '淫乳': 76, '受虐狂': 83, '体型': 100, '胸围': 105, '母乳体質': 149, '半白澤': 166},
    'FLAG': {'Look表示用乳房': 1032, 'Look表示用乳头': 1033},
    'CFLAG': {'睡眠': 313, '上半身内衣确认': 663, '睡衣上半身内衣确认': 665},
}


def _scope(new, scope):
    # kojo_indices already grants the shared spellings. These three pairs
    # lack the old spelling in ALS; never publish them to other callers.
    names = scope.names.copy()
    reference = Symbols(native=True, engine_ordered=True)
    for bank, pairs in [('FLAG', [('Look表示用乳头', 'Look表示用乳頭')]),
                        ('CFLAG', [('上半身内衣确认', '上半身内衣確認'), ('睡衣上半身内衣确认', '睡衣上半身内衣確認')])]:
        path = f'CSV/{bank}.csv'
        reference.table(path, _read(new, path), strict=True)
        for label, prior in pairs:
            before = names.get((bank, prior))
            after = reference.names.get((bank, label))
            if not before or not after or after.number != before.number:
                return None
            names.setdefault((bank, label), before)
    for bank, fields in _COLUMNS.items():
        for label, column in fields.items():
            entry = names.get((bank, label))
            if not entry or entry.number != column or _index_shadowed(canonical_key(label), scope):
                return None
    return replace(scope, names=names)


def prepare(new, scope, package, unique):
    """After kojo_indices.prepare. Guard the two procedures with the caller's
    foreign_helpers pass, then include only as dependency leaves, never roots.
    """
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or scope.compati_rand is not False or scope.system_no_target is not False
            or not all(_available(label, scope, package, unique) for label, _, _ in _BLOCKS.values())):
        return {}
    local = _scope(new, scope)
    if local is None:
        return {}
    leaves = {}
    for name, (label, path, digest) in _BLOCKS.items():
        raw = _read(new, path)
        matches = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\(.*?(?=^[ \t]*@|\Z)', raw))
        if len(matches) != 1 or sha256(matches[0][0]).hexdigest() != digest:
            return {}
        block = matches[0][0]
        # Keep byte offsets and all implicit TARGET reads. The only explicit
        # role substitution is the original SIF ARG == -1 in each procedure.
        for original, (private, _, _) in _BLOCKS.items():
            token = original.encode() + b'('
            block = block.replace(token, (private.encode() + b'(').ljust(len(token)))
        if label == 'KJ98_CLOTH':
            # CALLF discards the natural integer return. Keep BOTH CFLAG stores
            # in the actual method; add only the structural tail required by N01.
            block += b'RETURNF 0\r\n'
        key = label.casefold()
        local = kc.helper_symbols(local, [(key, block)])
        view = re.sub(rb'[^\r\n]', b' ', raw[:matches[0].start()]) + block
        group = lower(view, author=False, aliases={}, symbols=local)
        if len(group) != 1:
            return {}
        unit, = group
        if unit.source_name != label or not kc.auxiliary_frame(unit):
            return {}
        if name.startswith('MESSAGE_'):
            if unit.method or unit.params != (Parameter(Slot('ARG', (0,)), -1),):
                return {}
        elif not unit.method or key not in local.methods:
            return {}
        try:
            for op in unit.ops:
                for edge in calls(op.value):
                    kc.checked_edge(op, edge, leaves[edge.name][2], package)
        except (Invalid, KeyError):
            return {}
        leaves[key] = path, view, unit
    return leaves
