"""Private 4.981 B-message closure; the v17 public procedures stay installed."""
from dataclasses import replace
import re
from xml.etree import ElementTree

from . import kojo_calls, kojo_relations
from .kojo_indices import _read
from .terms import Invalid


MESSAGE = 'ERB/口上・メッセージ関連/EVENT_MESSAGE_ORGASM.ERB'
MILK = 'ERB/fromEN/Addition/Add_Milk.ERB'
INFO = 'ERB/fromEN/QOL/QoL_DetailedInfo.ERH'
ITEM = 'ERB/魔改内容/Misc.ERB'
REDIRECT = {'palam_message_b': 'kfs_palam_message_b'}
DECL: bytes = (b'#DIM SAVEDATA KFS_nMilkCount\n#DIM SAVEDATA KFS_nMilkHint\n'
               b'#DIM CHARADATA SAVEDATA KFS_Qol_Info_Count_Array, 65\n')


def _text(new, path):
    return _read(new, path).decode('utf-8-sig').replace('\r\n', '\n')


def _view(scope):
    from .kojo_finish import fields as message_fields
    fields = message_fields(0)
    for key, expected in list(fields.items()):
        prior = scope.shared_decl(key)
        if prior:
            if replace(prior, source=expected.source, line=expected.line) != expected:
                raise Invalid('status-field:' + key)
            del fields[key]
    # These two existing overlay methods are typed here, bound by finish.connect.
    return replace(kojo_relations._extend(scope, fields), dialogue_operands=True,
                   methods=frozenset(scope.methods) | {'j98_shirahu', 'kfa_multiply'})


def _milk(new, scope, milk, item):
    info = _text(new, INFO)
    state = _text(new, MILK[:-1] + 'H').strip() + '\n'
    state += re.search(r'(?m)^#DIM CHARADATA SAVEDATA Qol_Info_Count_Array, \d+', info)[0] + '\n'
    if state.replace('SAVEDATA ', 'SAVEDATA KFS_').encode() != DECL:
        raise Invalid('status-state')
    counters = dict(re.findall(r'(?m)^#DIM CONST (Qol_Count_\w+) = (\d+)\b', info))
    milk = re.sub(r'\bQol_Count_\w+', lambda m: counters[m[0]], milk)
    milk = re.sub(r'\b(nMilkCount|nMilkHint|Qol_Info_Count_Array)\b', r'KFS_\1', milk)
    milk = milk.replace('SHIRAHU(', 'J98_SHIRAHU(').replace('MULTIPLY(', 'KFA_MULTIPLY(')

    # v17 has storage but no names for the two bottles. Resolve only these
    # literal GET_ITEM/LOST_ITEM calls as the release wrappers do, not via
    # GETNUM on the old table. Keep the actual clamp, writes, color and return.
    table = _text(new, 'CSV/Item.csv')
    common = _text(new, 'ERB/COMMON.ERB')
    tr = ElementTree.fromstring(_read(new, 'plugins/tw_csv_chs.xml'))
    names = {p.findtext('k'): p.findtext('v') for p in tr.findall('p')}
    for proc, label, slot, sign in [('LOST_ITEM', '瓶', 990, '-'), ('GET_ITEM', '奶瓶', 991, '')]:
        body = kojo_relations._block(common, proc)
        call = f'CALL {proc}("{label}", 1, 1)'
        if (re.findall(r'(?m)^(\d+),' + label + ',', table) != [str(slot)] or names.get(label) != label
                or scope.sum_sizes['ITEM'] <= slot or any(bank == 'ITEM' and d.number == slot
                    for (bank, _), d in scope.names.items())
                or f'CALL QOL_SHOW_SET_ITEM(ITEM_ID, {sign}ITEM_NUM, PRINT_TYPE)\nRETURN RESULT' not in body
                or milk.count(call) != 1):
            raise Invalid('status-item:' + label)
        milk = milk.replace('ITEM:' + label, f'ITEM:{slot}')
        milk = milk.replace(call, f'CALL KFS_QOL_SHOW_SET_ITEM({slot}, {sign}1, 1)')
    item = item.replace('ITEM_ID < 0 || ITEM_ID >= VARSIZE("ITEM") || ITEMNAME:ITEM_ID == ""',
                        'ITEM_ID != 990 && ITEM_ID != 991')
    item = item.replace('LABEL = %NAME_TR(ITEMNAME:ITEM_ID)%', '''LABEL '= ITEM_ID == 990 ? "瓶" # "奶瓶"''')
    return milk, item


def prepare(new, scope, package, project_in, aliases):
    from .kojo_finish import project
    view = _view(scope)
    message = _text(new, MESSAGE)
    units = {}
    for path, text, name, arity in (
            (MESSAGE, message, 'PALAM_MESSAGE_B', 0),
            (MESSAGE, message, 'PrintMilkAndOmorashi', 2),
            (MILK, _text(new, MILK), 'Add_Milking', 2),
            (ITEM, _text(new, ITEM), 'QOL_SHOW_SET_ITEM', 3)):
        match, = re.finditer(r'(?ms)^@' + name + r'\b.*?(?=^@|\Z)', text)
        units[name] = (path, text.count('\n', 0, match.start()), arity, match[0])
    milk, item = _milk(new, scope, units['Add_Milking'][3], units['QOL_SHOW_SET_ITEM'][3])
    special = {'Add_Milking': milk, 'QOL_SHOW_SET_ITEM': item}
    leaves = {}
    for name, (path, before, arity, body) in units.items():
        key = 'kfs_' + name.casefold()
        if package.labels[key] or package.declarations[key.upper()]:
            raise Invalid('status-owner:' + key)
        body = project(special.get(name, body))
        body = re.sub(r'(?m)^([ \t]*CALL )(?=PrintMilkAndOmorashi\(|Add_Milking\()', r'\1KFS_', body)
        raw = ('\n' * before + '@KFS_' + body[1:]).encode()
        unit, = project_in(raw, folder=path.rpartition('/')[0], aliases=aliases, symbols=view)
        if (unit.name != key or unit.header.line != before + 1 or unit.method
                or len(unit.params) != arity or not kojo_calls.auxiliary_frame(unit)):
            raise Invalid(f'status-abi:{key}:{unit.issues[:3]}')
        leaves[key] = path + '#' + key, raw, unit
    return leaves
