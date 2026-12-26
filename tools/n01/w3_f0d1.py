"""One selected author arm in the original KOJO_MESSAGE_SEND_COUNTER."""
from dataclasses import dataclass

from .kojo_relink import SENDER, SENDER_SHA, book
from .terms import Builtin, Call, FormCall, Literal, Slot, is_text


K49 = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_New_Api.ERB'
QOL = 'ERB/ステータス表示関連/QOL_能力表示.ERB'
QOL_SHA = '8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc'
QOL_LINES = {'qolexists': 300, 'qolvalue': 302, 'qolsort': 309}
QOL_SORT = ('SORT_VALUES', 'LINKED_ARRAYS', 'IS_ASC', 'CHARA_CNT')


def sort_operands(unit, op, hosted, formals, rewrite):
    """Bind the sole writable formal and two private vectors of this activation."""
    keys, names, order, count = QOL_SORT
    if (unit.author or unit.method or (unit.source_name, unit.header.line, op.at.line)
            != ('QOL_SORT_LIST', 272, 309) or op.value != QOL_SORT or 'CHARA_LIST' not in formals
            or any(k in formals for k in QOL_SORT) or 'CHARA_LIST' not in hosted
            or hosted['CHARA_LIST'][0] != 'frame.d.i' or len(hosted['CHARA_LIST'][2]) != 1):
        raise ValueError('CAPABILITY_DENIED: unbound QOL sort REF')

    def vector(key, suffix):
        if key not in hosted or not hosted[key][0].endswith(suffix) or len(hosted[key][2]) != 1:
            raise ValueError('CAPABILITY_DENIED: unbound QOL sort vector')
        wire, number, (size,) = hosted[key]
        return number, size, 2 if wire.startswith('frame.d.') else 3

    _, formal, (size,) = hosted['CHARA_LIST']
    return Builtin('frame.d.i.qolsort', (formal, size, 0, *vector(keys, '.i'), *vector(names, '.s'),
                                         rewrite(Slot(order, (0,))), rewrite(Slot(count, (0,)))))


@dataclass(frozen=True)
class CounterArm:
    scope: tuple
    digest: str
    label: str


def counter_arm(books, digests, inactive):
    """Capture the active book before the physical declarations are discarded."""
    if (digests.get(SENDER) != SENDER_SHA or not digests.get(K49)
            or SENDER in inactive or K49 in inactive):
        return None
    hits = []
    for owner in books:
        if not owner.active or owner.actor != 49:
            continue
        scope = owner.actor, owner.author, tuple(owner.directory.split('/'))
        if scope != book(K49):
            continue
        for entry in owner.functions:
            label = entry['name'].casefold()
            if ((entry['path'], entry['line']) == (K49, 79) and not entry['conflict']
                    and label.startswith('m_kojo') and label.endswith('_message_messagecheck_pri_general_k49')):
                hits.append(CounterArm(scope, digests[K49], label))
    return hits[0] if len(hits) == 1 else None


def counter_target(src, caller, ops, index, inventory, live, block):
    """Resolve only the call emitted inside this CASE, never a public lookup.

    The normal SELECT still renders the entire sender key at runtime. Other
    keys, failed conversion and the CATCH body stay with the ordinary linker.
    """
    arm = inventory.counter_arm
    op = ops[index]
    if (not arm or not inventory.linked or not inventory.scopes or arm.scope != book(K49)
            or (src.kind, src.path, src.digest, op.at.line) != ('erb', SENDER, SENDER_SHA, 1244)
            or caller.author or caller.method or caller.issues
            or (caller.source_name, caller.header.line) != ('KOJO_MESSAGE_SEND_COUNTER', 1217)
            or not index or op.kind != 'call' or type(op.value) is not Call or op.value.name != arm.label
            or ops[index-1].at != op.at or ops[index-1].kind != 'case'
            or ops[index-1].value != (Builtin('TOUPPER', (Literal(arm.label),)),)):
        return None
    sites = [s for s in caller.ops if s.at == op.at and s.kind == 'try-catch-form-args'
             and type(s.value) is FormCall and s.routes and any(type(f) is not str for f in s.value.form.fragments)]
    if len(sites) != 1 or [steps for key, steps in sites[0].routes if key == arm.label] != [('pass', 'pass')]:
        return None
    original, unit, cause = inventory.units[block - 1]
    target = live.get(block)
    loc = original.path, unit.header.line
    if (cause or not target or loc != (K49, 79) or original.kind != 'erb' or original.digest != arm.digest
            or inventory.scopes.get(loc) != arm.scope or inventory.owners.get(loc) != arm.scope[:2]
            or unit.author or unit.method or unit.issues or unit.source_name.casefold() != arm.label
            or target.unit.source_name != unit.source_name or target.unit.header != unit.header
            or target.unit.method or target.parameters != (1, 2)
            or tuple(map(is_text, op.value.args)) != (False, True)):
        return None
    return block
