"""Release-native presentation imports. Unhandled instructions stay on the rejecting path."""
import ast
from functools import lru_cache
from hashlib import sha256
from pathlib import Path
import re

from .compiler import Op, TITLE_DIGEST
from .terms import (Builtin, Choice, Expr, Format, Literal, Slot,
                    Store, TextStore, _index_shadowed, arguments, expression, formatted)

# The game manifest owns these instructions; neither a basename nor a .story is sufficient.
SOURCES = {
    'ERB/TITLE.ERB': (TITLE_DIGEST, (19, 22)),
    'ERB/イベント関連/EVENTCOMEND.ERB': ('c2b31ac69523074a8b4efd3810d7e1f29200619ab581914e1948961e9e13e006', (24,)),
    'ERB/SHOP関連/OPTION.ERB': ('07ed5482621572a6305a7dde5bbe5565517b433d23ceeddac8bdda8220ce362b', (1005,)),
    'ERB/CASINO/CASINO.ERB': ('54a7d73c623c6fa07ea5d6becf7725bd91deb98989661e1e863b8eee838ac702', (14,)),
    'ERB/DLC/魔法DLC/魔法相关函数.ERB': ('b86fe961dcbfd635636df2cc64bafdd88bf2fa9f8c7208852b0472a138dee650',(122,125)),
    'ERB/BBAS_MOB/MOB_SYSTEM_HELPERS.ERB': ('90929f7a9375189f11ab4fb938a14437624b807ee55b21dc6b5ba208b508b8a5', (527, 553, 554)),
    'ERB/BODY_INFO/GET_BODY_SETS.ERB': ('c0dd40affd1d7c2fa1413742c3155247b84685e4c849487f2ee905e2cd3b18de', (113,)),
    'ERB/BODY_INFO/PRINT_STATE_BODYGRAPH.ERB': ('901c158c4ba26ad0d20b2c92f8ad0071c8ad6e4c49f3b88d85a54bd7f48be8ab', (102,)),
    'ERB/BODY_INFO/SHOW_PANTIES.ERB': ('4ad34bd9e5376903ade294fe7757b5bdc9fb5f968e56394fc00ba8cec9701cc4', (114,)),
    'ERB/COMMON.ERB': ('2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c', (4050, 4052)),
    'ERB/COMMON_J.ERB': ('b7636182f81d66c8f5f9daaad6b67ea00336f522ddec69f069db86f3bf3764d8', (87,)),
    'ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_APPEARANCE.ERB': ('0b58ba623f9020fe868c964094fb1aee271abcd82fda77c14c50675e5d246b4d', (206,)),
    'ERB/DLC/MEDICINE/DRUG_MENU.ERB': ('da292f32060e5c5e2dc9587484b3886b771d7de483452cf0420d88d744755574', (290, 292, 293, 318, 321, 322, 323, 340, 341)),
    'ERB/DLC/MEDICINE/MEDICAL_BILLS.ERB': ('f0a25628c65471bdb771054bcb0c952a5366ba683ff9edd27fd142f8abdb75e3', (85,)),
    'ERB/DLC/开锁系统.ERB': ('c4998d8834ef6ef7554681060a732f2d91abe468973ce84c3058f4aa0486a722', (230,)),
    'ERB/DLC/音乐补丁/音乐播放.ERB': ('16d13836081293452f19ad9ebc3d6731524991157bcb9d5b4f39fe5e8f1eef8c', (469, 471)),
    'ERB/SHOP関連/TUTORIAL.ERB': ('347fb282609423ae6ac9c19a55e371741df3750557a7cab53e04efd3161acddf', (901,)),
    'ERB/fromEN/DEBUG/DEBUG_MENU.ERB': ('1799085e8363d15abe52a9337729814c37b3653ffe3c3843c88d20bc7532f4f5', (1151,)),
    'ERB/コマンド関連/COMF/依頼/FUNC_IRAI.ERB': ('87bfbea1d8436d0bf846115233ca6ac400dd77c43070de95b1fec83ae07aef81', (1269,)),
    'ERB/ステータス表示関連/モブ子表示.ERB': ('bbef87154faeda98d7fd83615cdc779ba0c7dd4a0a9cc45e3d32e085a720082d', (159, 160, 161, 162, 163, 164, 165, 166, 167, 168, 169, 170)),
    'ERB/ステータス表示関連/モブ店員関連.ERB': ('52d7d2912e27802fdfafbdf38b13931731c1dc61e5277be3faa8e9fc6c01db24', (568, 569, 570, 571, 572, 573)),
    'ERB/ステータス計算関連/押し倒され.ERB': ('db65ae0ed4fbe9a48031a92b9ba20a0a21cc835bf0c6d9bb12fbfc962d8b4a42', (217, 229, 232, 255, 262)),
    'ERB/魔改内容/DAIRICN_PLAYER_SPRITE.ERB': ('91d22a4a21f5061b91eb97f404954de64b7cd7977381552f1e480b0d36556bb5', (70, 79, 84, 91)),
    'ERB/魔改内容/QOL_IMAGE.ERB': ('19d35a6a071f597626f5fe68cbc74b87cb1f6dd46cd937230c8f36a8f629a53c', (951, 955, 2425)),
    'ERB/魔改内容/qol/qol_card.ERB': ('7376060db4f4306eedcb4d83b2e3ea8ec0a4bb26650c17dd09d99a09c03917a8', (762, 768, 772, 776, 780, 784, 788, 792, 802, 806, 812, 815, 823, 829, 834, 836)),
}
SPRITES = {
    'ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_APPEARANCE.ERB': 'child',
    'ERB/ステータス表示関連/モブ子表示.ERB': 'mob',
    'ERB/ステータス表示関連/モブ店員関連.ERB': 'shop',
    'ERB/魔改内容/DAIRICN_PLAYER_SPRITE.ERB': 'cache',
}

SPRITE = 'qol.w52.boot22_sprite'
TIMER = 'GETANIMETIMER'
TIMER_WRITE = 'host.boot22.anime_timer'
_INTERVALS = {
    'ERB/キャラデータ/Chara_data_25_藍.ERB':
        ('618c03bd01d0a5d11a4a7274aa449682c6b0e525348db1a9ba6cdee60d036078', (280, 9611, 9630), (282, 9640, 9664)),
    'ERB/キャラデータ/Chara_data_2_る～こと.ERB':
        ('e3f0e33690aed513c8a63adac06b7cfb6de2ebbae85ad864d672ebe2eaed866d', (255, 8619, 8638), (257, 8648, 8672)),
    'ERB/魔改内容/PRINT系/Toolkits.ERB':
        ('d49e3ef66a0e56c5f09e9286ea27fa77d16ee6552e9a3966f24135cb6541988c', (318, 9767, 9783), (325, 9955, 9976)),
}
SOURCES.update({path: (sha, (start[0], restore[0])) for path, (sha, start, restore) in _INTERVALS.items()})

# Mirror Boot22Ui.Allows: multiple source rows may share one zero-argument effect.
PINS = {wire: frozenset((path, SOURCES[path][0], row, start, stop) for path, row, start, stop in sites)
        for wire, sites in {
    'host.boot22.clearbox': (('ERB/DLC/开锁系统.ERB', 230, 10803, 10817),),
    'host.boot22.resetbg': (('ERB/SHOP関連/TUTORIAL.ERB', 901, 78464, 78476), ('ERB/TITLE.ERB', 19, 303, 315)),
    TIMER_WRITE: [(path, *span) for path, (_, start, restore) in _INTERVALS.items() for span in (start, restore)],
    'host.boot22.timer100': (('ERB/TITLE.ERB', 22, 337, 354), ('ERB/イベント関連/EVENTCOMEND.ERB', 24, 769, 786),
                             ('ERB/SHOP関連/OPTION.ERB', 1005, 29231, 29249)),
    SPRITE + '.child': (('ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_APPEARANCE.ERB', 206, 6684, 6736),),
    SPRITE + '.mob': [('ERB/ステータス表示関連/モブ子表示.ERB', 159+i, 6714+52*i, 6764+52*i) for i in range(12)],
    SPRITE + '.shop': [('ERB/ステータス表示関連/モブ店員関連.ERB', 568+i, 21701+50*i, 21749+50*i) for i in range(6)],
    SPRITE + '.cache': [('ERB/魔改内容/DAIRICN_PLAYER_SPRITE.ERB', *span) for span in (
        (70, 3644, 3715), (79, 3836, 3884), (84, 3962, 4010), (91, 4111, 4148))],
}.items()}
# The list viewer and its serializer use one declared in-memory XML document.
# Pin the active rows only (in particular not the disabled sort/filter writer).
ROSTER = 'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERB'
ROSTER_FUNC = 'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB'
LIST = 'qol.w52.boot22_list.'
BAD_CONTINUE = 'host.boot22.continue_error'
LIST_ARGS = {LIST + 'get': (2,), LIST + 'getattr': (2,), LIST + 'add': (2, 2),
             LIST + 'column': (2, 2), LIST + 'attr': (2, 2, 2), LIST + 'cell': (2, 1, 1, 1, 1, 2, 2)}
_LIST_SITES = {
    LIST + 'get': ((195,8462,8544),(201,8696,8774),(203,8810,8885),(205,8918,8996),
                   (210,9081,9151),(217,9316,9400),(219,9440,9541),(222,9695,9811)),
    LIST + 'getattr': ((224,9852,9981),(226,10021,10151),(228,10198,10327),(230,10373,10502)),
    LIST + 'cell': ((325,14330,14471),(327,14485,14634)),
    BAD_CONTINUE: ((931,38975,38985),),
    LIST + 'add': ((863,27165,27251),(870,27371,27536),(904,29346,29446)),
    LIST + 'column': ((875,27624,27768),),
    LIST + 'attr': ((876,27770,27915),(877,27917,28069),(878,28071,28225),(879,28227,28382)),
}
_LIST_LINES = {}
for _path, _sha, _kinds in (
        (ROSTER, '34bd0aa95f255ab9694892a8e9003d55f55a89e55f594b242831319a4292915a',
         (LIST+'get', LIST+'getattr', LIST+'cell', BAD_CONTINUE)),
        (ROSTER_FUNC, '9ef4a9c1e4e822954cb9fdafbf8b952ed76dcfbbedd0f76e75687272f9363f5d',
         (LIST+'add', LIST+'column', LIST+'attr'))):
    SOURCES[_path] = (_sha, tuple(row for k in _kinds for row, _, _ in _LIST_SITES[k]))
    for _k in _kinds:
        PINS[_k] = frozenset((_path, _sha, *span) for span in _LIST_SITES[_k])
        _LIST_LINES.update({(_path, *span): _k for span in _LIST_SITES[_k]})


def _alignments():
    # The host's typed collection expression is a literal list of tuples in
    # both languages. Read only that literal, never a file named by the game.
    host = Path(__file__).resolve().parents[2] / 'integrations/gemuera/KojoHost/W3Boot22IoGfx.cs'
    _, begin, body = host.read_text(encoding='utf-8-sig').partition(' AlignmentFiles() =>\n')
    rows, end, _ = body.partition('\n        ];')
    if not begin or not end:
        raise ValueError('PACK_CAPABILITY: missing display alignment sites')
    pins = {'host.boot22.' + d: set() for d in ('center', 'left', 'right')}
    for path_sha, path, sites in ast.literal_eval(rows.strip() + ']'):
        digest = path_sha.lower()
        expected, lines = SOURCES.get(path, (digest, ()))
        if digest != expected or not re.fullmatch('[0-9a-f]{64}', digest):
            raise ValueError('PACK_CAPABILITY: mismatched display source')
        for row, start, stop, text in sites:
            name, direction = text.lower().split()
            if name != 'alignment' or row in lines or not 0 <= start < stop:
                raise ValueError('PACK_CAPABILITY: invalid display site')
            pins['host.boot22.' + direction].add((path, digest, row, start, stop))
            lines += (row,)
        SOURCES[path] = digest, lines
    return {name: frozenset(sites) for name, sites in pins.items()}


ALIGNMENTS = _alignments()
PINS.update(ALIGNMENTS)


# Only the formal declaration can write this role. Ordinary SET still
# has no write.PLAYER grant, even in these same procedures.
PLAYER_INPUT = 'host.boot22.player'
PLAYER_HEADERS = {
    'CAN_COM702': ('ERB/コマンド関連/COMF/700 自慰系/COMF702 セルフフェラ(慰).ERB',
                   '8e3b8f8494aee357aff1fb33b961ed20418307946f5d61412c534788ad822bfe', 60, 1905, 1924),
    'CAN_COM708': ('ERB/コマンド関連/COMF/700 自慰系/COMF708 秘貝開帳(慰).ERB',
                   'c56713c3511f678d7d7b5e2c9ac42be03c04bf87f18c6190f66c5a220bb23511', 62, 1882, 1901),
    'EQUIP_COM712': ('ERB/コマンド関連/COMF/700 自慰系/COMF712 胸揉み(慰).ERB',
                     '1b609d20cb87fdfdf8a3993a6179bc0e3c12474e8992a951e862a16d6b84d993', 55, 1593, 1614),
    'CAN_COM713': ('ERB/コマンド関連/COMF/700 自慰系/COMF713 アナル開帳(慰).ERB',
                   '72aaae5a76e0e1c98b44c602921284ca333f980fa4d17e715f2063f079c95bcc', 62, 1874, 1893),
    'EQUIP_COM742': ('ERB/コマンド関連/COMF/700 自慰系/COMF742 クリキャップ(慰).ERB',
                     'b2ed0745c31bb2562de03ee725a58a6e95f12acb341ab73457f5a97c13091a26', 49, 1370, 1391),
    'EQUIP_COM743': ('ERB/コマンド関連/COMF/700 自慰系/COMF743 オナホール(慰).ERB',
                     '5e4f9b63fc7d773a9dcbf16870b1d86a9a53981c0d25c42c3475f56f68b23d56', 50, 1471, 1492),
    'EQUIP_COM744': ('ERB/コマンド関連/COMF/700 自慰系/COMF744 バイブ(慰).ERB',
                     '6865de13a847f19f04199f9df95f4ee0585687dd0e087be5bea458ff7b46c118', 74, 2035, 2056),
    'EQUIP_COM745': ('ERB/コマンド関連/COMF/700 自慰系/COMF745 アナルバイブ(慰).ERB',
                     '28383ad27070f1fbd120bee0a7ef34ed228afaac81b326f6bce42253ac037a43', 58, 1753, 1774),
    'EQUIP_COM746': ('ERB/コマンド関連/COMF/700 自慰系/COMF746 アナルビーズ(慰).ERB',
                     '72330822f8c6e95a22173eb0334f328bd865e3bb99b8a7eb3150a77bd792e525', 67, 1971, 1992),
    'EQUIP_COM747': ('ERB/コマンド関連/COMF/700 自慰系/COMF747 ニプルキャップ(慰).ERB',
                     '5cb4bfdef331b6e88c0942748035c8160875799ad88bb011aa75e601ddd187ba', 47, 1366, 1387),
    'EQUIP_COM748': ('ERB/コマンド関連/COMF/700 自慰系/COMF748 搾乳機(慰).ERB',
                     'c72402d5348431ff87d92dee1042533a503b817953013a608a1f66a7fde9f804', 47, 1409, 1430),
}
PINS[PLAYER_INPUT] = frozenset(PLAYER_HEADERS.values())


def _list_decl(s, name):
    # Reuse the loader's registered spelling, row, axes, flags and initializers.
    # Only approved_bank at link time can authenticate the manifest entry itself.
    from dataclasses import replace
    from .binary_pack import _ERH
    decl = s.shared_decl(name)
    registered = _ERH.get('erh.' + name)
    if (registered and decl and decl.source >= 0 and name not in s.macro_names and name not in s.macros
            and decl == replace(registered, source=decl.source)):
        return decl


def roster(path, raw, owner, at, line, s):
    from .compiler import call_value
    from .terms import Method, SharedTextSlot, is_text
    wire = _LIST_LINES.get((path, *at))
    if (not wire or _digest(raw) != SOURCES[path][0] or raw[at.start:at.stop].decode('utf8').strip() != line.strip()
            or owner != ('show_chara_list_dt' if path == ROSTER else 'list_by_dt_savexml')
            or s.author_source or not (s.native and s.game and s.engine_ordered and s.headers_known) or s.macro_names is None):
        return None
    if wire == BAD_CONTINUE:
        return Op(wire, None, at)
    if wire == LIST + 'cell':
        # Keep the real method as a link dependency until frame specialization.
        actors, column = _list_decl(s, 'CHRLIST'), _list_decl(s, 'COLUMN_NAME')
        if (not actors or not column or actors.source != column.source
                or s.text_constant('DEF_LIST_BY_DTNAME') != 'DATATABLE_FOR_CHARALIST'
                or s.shared_decl('DEF_LIST_BY_DTNAME').source != actors.source
                or any(_index_shadowed(n, s) for n in ('DT_CELL_SET', 'TOINT'))
                or 'get_int_by_name_elem' not in s.methods or 'get_int_by_name_elem' in s.text_methods
                or {'DEF_LIST_BY_DTNAME', 'GET_INT_BY_NAME_ELEM'} & s.macro_names
                or any(s.private.get(x) != 1 or x in s.private_text for x in ('L_TEMP', 'CNT_0', 'CNT_1', 'CNT_CHR'))
                or any(s.private.get(x) != size or s.private_text.get(x) != x for x, size in (('L_DTNAME', 1), ('L_ELEMENT', 5)))):
            return None
        arg = line.split('DT_CELL_SET', 1)[1].strip()
        parts = arguments(',' + (arg[1:-1] if at.line == 327 else arg))
        actual = tuple(call_value(x, s) for x in parts)
        if (len(actual) != 5 or actual[:2] != (SharedTextSlot('L_DTNAME', (0,)), Slot('L_TEMP', (0,)))
                or type(actual[3]) is not Method or actual[3].name != 'get_int_by_name_elem' or actual[4] != 1):
            return None
        value = Builtin('closed.list_cell', actual)
        if at.line == 327:
            return Op('print-values', (value,), at)
    else:
        doc = _list_decl(s, 'LIST_BY_DT_XML')
        text = line.strip()
        conditional = text.startswith('IF XML_GET(')
        command, arg = ('XML_GET', text[11:-1]) if conditional else text.split(None, 1)
        if not doc or _index_shadowed(command, s):
            return None
        # The pinned XML_* constants name literal nodes/attributes, not arbitrary XPath fragments.
        for key in set(re.findall(r'\bXML_\w+', arg)):
            if (key in s.macro_names or s.text_constant(key) != key.removeprefix('XML_ATTR_')
                    or s.shared_decl(key).source != doc.source):
                return None
        fields = arguments(',' + arg)
        if fields[0] != doc.name:
            return None
        if command == 'XML_GET':
            if (_index_shadowed('RESULTS', s) or fields[2:] !=
                    (('RESULTS', '1') if wire == LIST+'getattr' else ('RESULTS',))):
                return None
            args = (call_value(fields[1], s),)
        else:
            end = 1 + len(LIST_ARGS[wire])
            if fields[end:] != (() if wire == LIST+'add' else ('0', '1')):
                return None
            args = tuple(call_value(f, s) for f in fields[1:end])
        if not all(map(is_text, args)):
            return None
        value = Builtin(wire, args)
        if conditional:
            return Op('if', value, at)
    if _index_shadowed('RESULT', s):
        return None
    return Op('store', Store(Slot('RESULT',(0,)), value), at)


UI = {'ALIGNMENT': 'align', 'RESETBGCOLOR': 'resetbg', 'CLEARTEXTBOX': 'clearbox', 'SETANIMETIMER': 'timer100'}
DEBUG = {'DEBUGPRINT', 'DEBUGPRINTL', 'DEBUGPRINTFORM', 'DEBUGPRINTFORML'}
METHODS = {'SPRITECREATED', 'HTML_POPPRINTINGSTR', 'GETSOUNDORBGMINFO'}
COMMANDS = set(UI) | DEBUG | METHODS | {'SPRITEDISPOSE','SETCOLOR','PRINTFORM','PRINTFORML','PRINTPLAINFORM','LOCALS'}

def descriptors(effects, pure):
    """Call once when constructing the native registry; grants are still per witnessed use."""
    from .w3_batch_caps_funcs import BATCH
    for owner in SPRITES.values(): BATCH[SPRITE+'.'+owner] = ('effect', (2,), 1, 6, 4, 1)
    for wire, args in LIST_ARGS.items():
        BATCH[wire] = ('effect', args, 1, 4, 4, 1)
    effects[BAD_CONTINUE] = ((), 0, 4)
    pure[TIMER] = ((), 1)
    effects[PLAYER_INPUT] = ((1,), 0, 4)
    effects.update({name: ((1,) if name == TIMER_WRITE else (), 0, 6) for name in PINS
                    if name.startswith('host.boot22.') and name not in (BAD_CONTINUE, PLAYER_INPUT)})

@lru_cache(maxsize=4)
def _digest(raw):
    return sha256(raw).hexdigest()

def _literal_exponents(value):
    # These pinned fields contain no quoted terms or nested format strings.
    atom = r'(?<![\w.])([1-8])e([345])(?![\w.])'
    def field(m):
        return '{' + re.sub(atom, lambda n: str(int(n[1])*10**int(n[2])), m[1]) + '}'
    return re.sub(r'\{([\w()+:/\s-]+)\}', field, value) if not ('"' in value or '\\' in value) else value

def statement(path, raw, at, line, s, *, author, method, release, spell_columns=None):
    """None falls through to the normal parser. () consumes just this release DEBUG instruction."""
    token = line.split(None, 1)
    if not token: return None
    key = token[0].upper()
    pin = SOURCES.get(path)
    if (key not in COMMANDS or author or s.author_source or not (s.native and s.game and s.engine_ordered and s.headers_known)
            or not pin or at.line not in pin[1] or _digest(raw) != pin[0]
            or _index_shadowed(key, s) and key != 'LOCALS'):
        return None
    original = raw[at.start:at.stop].decode('utf-8').strip()
    if key == 'ALIGNMENT':
        original = original.partition(';')[0].rstrip()
    if original != line.strip():
        return None
    arg = token[1] if len(token) == 2 else ''
    def op(kind, value=None): return (Op(kind, value, at),)
    if key in DEBUG:
        return () if release else None
    if key in UI:
        if key == 'ALIGNMENT':
            wire = arg.lower()
            if method or (path, pin[0], *at) not in ALIGNMENTS.get('host.boot22.' + wire, ()):
                return None
        elif key == 'SETANIMETIMER':
            if path in _INTERVALS and not method:
                if (arg not in ('30', 'L_TIMER') or s.private.get('L_TIMER') != 1
                        or 'L_TIMER' in s.private_text or s.readonly_integer('L_TIMER')
                        or (path, pin[0], *at) not in PINS[TIMER_WRITE]):
                    return None
                return op(TIMER_WRITE, 30 if arg == '30' else Slot('L_TIMER', (0,)))
            if arg != '100' or method: return None
            wire = UI[key]
        elif arg: return None
        else: wire = UI[key]
        return op('host.boot22.' + wire)
    if key == 'SETCOLOR' and arg == 'RED, GREEN, BLUE' and 'COLOR_FROMRGB' in s.builtins and all(
            s.private.get(k) == 1 and k not in s.macro_names and k not in s.private_text for k in ('RED','GREEN','BLUE')):
        # Three fixed frame reads (no fault or draw). E also rejects channels outside [0,255].
        return op('foreground', Builtin('COLOR_FROMRGB', tuple(Slot(k,(0,)) for k in ('RED','GREEN','BLUE'))))
    if key == 'LOCALS' and (m := re.fullmatch(r'= \{ARG, ARG:1 \? 0 # ([56])\}(%LOCALS%)?', arg)):
        width = Choice(Slot('ARG',(1,)), 0, int(m[1]))
        field = Builtin('format.integer',(Slot('ARG',(0,)),width,0))
        dest = Slot('LOCALS',(0,))
        return op('text-store', TextStore(dest, Format((field,dest)) if m[2] else field))
    if path == 'ERB/CASINO/CASINO.ERB' and key == 'PRINTFORML':
        # Leave both declared calls on the normal dependency graph. Do not precompute CM_LIMIT.
        if 'STRLENS' not in s.builtins or _index_shadowed('STRLENS',s): return None
        number = expression('三桁区切(CM_LIMIT)',s,actual=True)
        money = expression('金額表示(MONEY)',s,actual=True)
        from .terms import TextMethod
        if not all(type(it) is TextMethod for it in (number,money)): return None
        width = Expr('+',(39,Builtin('STRLENS',(number,))))
        parts = (Builtin('format.text',(Literal('你拥有的￥'),width,1)),Builtin('format.text',(money,13,0)))
        return op('format',Format(parts))+op('newline')
    if path.endswith('/魔法相关函数.ERB') and key in ('PRINTFORM','PRINTPLAINFORM'):
        # Only the ordered manifest's real dimension-2 CSV may prove that this name means column 0.
        d = s.shared_decl('M_SPELL')
        if (spell_columns != ('CSV/M_SPELL@2.csv','ebc5fcb8f102f2ba7994176a91e45b6f78175499d7e999c0950ae7b35b9ac6f7')
                or not d or (d.kind,d.size,d.second,d.chara) != ('int',100,3,False)
                or 'M_SPELL' in s.private or {'M_SPELL','符咒数量'} & (s.macro_names | s.macros.keys())): return None
        body = formatted(arg.replace('M_SPELL:ARG:符咒数量','M_SPELL:ARG:0'),s,dialogue=True,ordinary=key=='PRINTFORM')
        return op('format' if key=='PRINTFORM' else 'plain-format',body)
    if key in ('PRINTFORM','PRINTFORML') and (changed := _literal_exponents(arg)) != arg:
        body = formatted(changed, s, dialogue=True, ordinary=True)
        return op('format',body) + (op('newline') if key.endswith('L') else ())
    if key in METHODS:
        if key not in s.builtins: return None
        fields = arguments(',' + arg) if arg else ()
        if key == 'SPRITECREATED' and fields == ('"bodyGraph_X"',):
            value = Builtin(key,(Literal('bodyGraph_X'),))
        elif key == 'GETSOUNDORBGMINFO' and len(fields) == 2:
            value = expression(key+'('+arg+')', s)
        elif key == 'HTML_POPPRINTINGSTR' and not fields:
            return op('string-store', TextStore(Slot('RESULTS',(0,)), Builtin(key,())))
        else: return None
        return op('store', Store(Slot('RESULT',(0,)),value))
    if key == 'SPRITEDISPOSE' and arg.startswith('@"') and arg.endswith('"'):
        # E evaluates the name BEFORE looking up the sprite. No eager unguarded GID operands.
        value = formatted(arg[2:-1],s,dialogue=True)
        from .terms import Index
        def own(v):
            return (type(v) in (int,str) or isinstance(v,Index) and own(v.value) or
                    isinstance(v,Slot) and v.bank.upper() in s.private and all(map(own,v.indices)))
        if not isinstance(value,Format) or not all(map(own,value.fragments)): return None
        return op('store',Store(Slot('RESULT',(0,)),Builtin(SPRITE+'.'+SPRITES[path],(value,))))
    return None
