"""Only the two f0d1 sites not covered by the later whole-family handlers."""
from re import fullmatch

from .kojo_relink import SENDER, SENDER_SHA, book


K49 = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_New_Api.ERB'
QOL = 'ERB/ステータス表示関連/QOL_能力表示.ERB'
QOL_SHA = '8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc'


def counter_target(src, line, rendered, selected_scope, inventory, live, *, selected_digest):
    """Return the live, selected author's :79 target; never export it to the public namespace."""
    if ((src.kind, src.path, src.digest, line) != ('erb', SENDER, SENDER_SHA, 1244)
            or not inventory.linked or not inventory.scopes or selected_scope != book(K49)
            or not selected_digest or not fullmatch(r'[0-9a-f]{64}', selected_digest)
            or not rendered.casefold().endswith('_message_messagecheck_pri_general_k49')):
        return None
    hits = []
    for block, target in live.items():
        original, unit, cause = inventory.units[block - 1]
        if (cause or original.kind != 'erb' or (original.path, original.digest) != (K49, selected_digest)
                or unit.header.line != 79
                or unit.source_name.casefold() != rendered.casefold()
                or target.unit.source_name.casefold() != rendered.casefold() or target.unit.header.line != 79
                or target.unit.method or target.parameters != (1, 2)):
            continue
        if inventory.scopes.get((K49, 79)) == selected_scope:
            hits.append(block)
    if len(hits) > 1:
        raise ValueError('SPEC_CONFLICT: ambiguous active author')
    return hits[0] if hits else None


def qol_sort_call(src, unit, line, operands, *, system_frame, current_frame, private, value, bound_ref, invoke):
    """Called only from the active original system frame. Keep E's sorting and REF permutation.

    private(name) resolves the current label's actual private variable handle; operands contain
    those handles (or literal 1). value(handle) reads in that frame. bound_ref guards CHARA_LIST.
    Nonmatches return None without invoking an engine method; no dynamic name becomes a core grant.
    """
    if (system_frame is None or current_frame is not system_frame
            or (src.kind, src.path, src.digest) != ('erb', QOL, QOL_SHA)
            or unit.author or unit.method or (unit.source_name, unit.header.line) != ('QOL_SORT_LIST', 272)):
        return None
    if line in (300, 302):
        variable = private('VAR_STR')
        if (len(operands) != (2 if line == 300 else 1) or variable is None
                or operands[0] is not variable
                or (line == 300 and (type(operands[1]) is not int or operands[1] != 1))):
            return None
        key = value(operands[0])
        if not isinstance(key, str) or not fullmatch(r'(?:BASE|ABL|MARK|TALENT|CFLAG):-?[0-9]+:-?[0-9]+', key):
            return None
        return invoke('EXISTVAR', (key, 1)) if line == 300 else invoke('GETVAR', (key,))
    names = ('SORT_VALUES', 'LINKED_ARRAYS', 'IS_ASC', 'CHARA_CNT')
    if (line != 309 or len(operands) != 4 or any(op is None or op is not private(n)
            for op, n in zip(operands, names))):
        return None
    links = value(operands[1])
    target = private('CHARA_LIST')
    if target is None or links not in (('CHARA_LIST',), ['CHARA_LIST']) or not bound_ref(target):
        return None
    return invoke('ARRAYMSORTEX', operands)
