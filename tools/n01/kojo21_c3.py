"""C3: guarded, local projection onto native cells and touch providers."""
from dataclasses import replace
import re

_OWNERS = {'m_kojo_message_com_k159_413_1': (159, '159 先代'), 'm_kojo_message_com_k11_89_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'm_kojo_别人版_message_com_k23_301_1': (23, '妖夢別人改変版'), 'm_kojo_message_custom_scom_k140_12': (140, '夜空的碎片龙'), 'm_kojo_message_custom_scom_k140_12_2': (140, '夜空的碎片龙'), 'm_kojo_message_custom_scom_k140_21': (140, '夜空的碎片龙'), 'm_kojo_event_k11_aftertrain_end': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'm_kojo_event_k27_1': (27, 'リグル'), 'k11_woohoo_spotcheck': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'k63_devour': (63, '影狼'), 'k77_backhome_cum': (77, '你好秋姑娘'), 'k125_danmaku_footsex': (125, '米歇尔制口上')}
_CELLS = {'m_kojo_event_k27_1': {'卷心菜': ('ITEM', 351, ('キャベツ', '卷心菜', '捲心菜')), '山葡萄': ('ITEM', 665, ('ヤマブドウ', '山葡萄')), '胡萝卜': ('ITEM', 382, ('にんじん', 'ニンジン', '胡萝卜', '胡蘿蔔')), '蜂蜜': ('ITEM', 627, ('はちみつ', '蜂蜜')), '马铃薯': ('ITEM', 372, ('イモ', '馬鈴薯', '马铃薯'))}, 'k125_danmaku_footsex': {'足交经验': ('EXP', 30, ('足交経験', '足交經驗', '足交经验'))}, 'k77_backhome_cum': {'挿入経験': ('TCVAR', 429, ('挿入経験', '插入經驗', '插入经验'))}, 'k63_devour': {'妊娠日程倍率': ('FLAG', 1056, ('妊娠日程倍率',))}, 'm_kojo_message_com_k11_89_1': {'ゴム内': ('TCVAR', 114, ('ゴム内', '套套內', '套套内'))}, 'm_kojo_别人版_message_com_k23_301_1': {'前回料理評価値': ('TCVAR', 308, ('前一回料理評價值', '前一回料理评价值', '前回料理評価値'))}}
_DISH = {'DISH_饭团': '101', 'DISH_司康饼': '112', 'DISH_三明治': '113', 'DISH_汉堡': '114', 'DISH_凉拌菜': '123', 'DISH_墨西哥卷饼': '126', 'DISH_奶酪番茄沙拉': '127', 'DISH_煎蛋卷': '131', 'DISH_章鱼烧': '151', 'DISH_肉包': '153', 'DISH_烧麦': '155', 'DISH_照烧鱼': '158', 'DISH_天妇罗': '163', 'DISH_炸鱼＆薯条': '174', 'DISH_味噌汤': '181', 'DISH_杯面': '185', 'DISH_盛的满满的饭': '201', 'DISH_鸡蛋拌饭': '202', 'DISH_酱菜大碗饭': '205', 'DISH_杂烩粥': '207', 'DISH_咖喱饭': '217', 'DISH_鱼糜寿司': '221', 'DISH_荞麦面': '231', 'DISH_乌冬面': '232', 'DISH_素面': '233', 'DISH_拉面': '234', 'DISH_涮涮锅': '245', 'DISH_炖菜': '247', 'DISH_芝士焗菜': '250', 'DISH_油淋鸡': '264', 'DISH_炒蔬菜': '266', 'DISH_姜汁烧肉': '267', 'DISH_牛扒': '268', 'DISH_汉堡肉': '269', 'DISH_鸸鹋肉': '281', 'DISH_兴奋剂高汤': '282', 'DISH_银吉兽料理': '283', 'DISH_草莓蛋糕': '301', 'DISH_奶油蛋糕': '304', 'DISH_派': '305', 'DISH_水果挞': '306', 'DISH_布丁': '311', 'DISH_果冻': '312', 'DISH_曲奇': '316', 'DISH_蜂蜜蛋糕': '320', 'DISH_团子': '321', 'DISH_羊羹': '322', 'DISH_大福': '323', 'DISH_水果拼盘': '327'}
_POSE = {'m_kojo_message_custom_scom_k140_12': 3, 'm_kojo_message_custom_scom_k140_12_2': 3, 'm_kojo_message_custom_scom_k140_21': 8}
_SPOT = 'k11_woohoo_spotcheck'
_RESET = 'm_kojo_event_k11_aftertrain_end'
_MEAL = 'm_kojo_message_com_k159_413_1'


def _dish_cases(code):
    # Only exact equality on the dish bank. Decimal text is injective on
    # integers, including the -1 sentinel. Leave nested random switches intact.
    changes = {}
    stack = []
    for i,s in enumerate(code):
        if s.startswith('SELECTCASE '):
            stack.append((i,{}))
        elif s == 'ENDSELECT' and stack:
            start, cases = stack.pop()
            if code[start] != 'SELECTCASE FLAG:料理' or '158' not in cases.values():
                continue
            if None in cases.values():
                continue
            changes[start] = 'SELECTCASE TOSTR(FLAG:料理)'
            changes.update({j:'CASE "'+n+'"' for j,n in cases.items()})
        elif s.startswith('CASE ') and stack:
            val = s[5:].strip()
            stack[-1][1][i] = val if re.fullmatch(r'-?(?:0|[1-9]\d*)',val) else _DISH.get(val)
    return changes


def _column(key, code, native):
    changes = {}
    for label,(bank,slot,aliases) in _CELLS[key].items():
        # Consult the pre-projection symbol table, never a name contributed
        # by this or another incoming lane. No name means no storage grant.
        cells = {native.names[bank,w].number for w in aliases if (bank,w) in native.names}
        if cells != {slot}:
            continue
        for i,s in enumerate(code):
            if not s.startswith(('ITEM:', 'EXP:', 'TCVAR:', 'CFLAG:', 'IF ', 'ELSEIF ')):
                continue
            pattern = r'\b('+bank+r':(?:(?:\w+|\[\[妖梦\]\]):)?)'+re.escape(label)+r'\b'
            updated = re.sub(pattern,lambda m:m[1]+str(slot),changes.get(i,s))
            if updated != s:
                changes[i] = updated
    return changes


def _partner(code, part):
    # SET12/SET21 read the current and preceding pose, in this order.
    # L_PARTNER is the original dynamic destination. No persistent scratch.
    pattern = ['IF ADD_SEX_MODULE_CHARA:0 == TARGET', 'L_PARTNER = ADD_SEX_MODULE_CHARA:1',
               'ELSE', 'L_PARTNER = ADD_SEX_MODULE_CHARA:0', 'ENDIF']
    if '#DIM DYNAMIC L_PARTNER' not in code:
        return {}
    for i in range(1,len(code)-4):
        if code[i:i+5] == pattern:
            return {i:f'L_PARTNER = ADD_MASTER_POSE_TR(PLAYER,{part},1,0)',
                    i+1:'IF L_PARTNER == TARGET', i+2:f'L_PARTNER = ADD_MASTER_POSE_TR(PLAYER,{part},1,1)',
                    i+3:'', i+4:'ENDIF'}
    return {}


def _mushroom(key,code):
    # The only two assignments of EjacChange are paired with CFLAG 1092.
    # Preserve the two writes at their original source positions, including
    # the reset guard. The closure dependency below is mandatory.
    if key == _SPOT:
        flag = 'TFLAG:EjacChange = 1'
        tests = [i for i,s in enumerate(code) if s.startswith('IF TALENT:恋人 && ') and s.endswith(' && TFLAG:EjacChange != 1')]
        if len(tests) == 1 and code.count(flag) == 1:
            i = code.index(flag)
            if tests[0] < i and code[i+1:i+2] == ['CFLAG:1092 = 1']:
                return {tests[0]:code[tests[0]].replace('TFLAG:EjacChange','CFLAG:11:1092'), i:'CFLAG:11:1092 = 1'}
    elif key == _RESET and code.count('TFLAG:EjacChange = 0') == 1:
        i = code.index('TFLAG:EjacChange = 0')
        if i >= 3 and code[i-3] == 'IF CFLAG:11:1092' and code[i-1] == 'CFLAG:11:1092 = 0':
            return {i:'CFLAG:11:1092 = 0'}
    return {}


def project_incoming(raw, requests, held, scope, native, rel_ports):
    """After tail_forms.view, before project_in. native is build.symbols."""
    lines = None
    for r in requests:
        key = r['name'].casefold()
        if key in held or r.get('conflict'):
            continue
        book = (r['actor'],r['author'])
        if key == 'm_kojo_message_com_k158_413_1' and book == (158,'先代'):
            key = _MEAL
        elif _OWNERS.get(key) != book:
            continue
        if lines is None:
            lines = raw.decode('utf-8').split('\n')
        start = int(r['line']) - 1
        code = [s.partition(';')[0].strip() for s in lines[start:int(r['end'])]]
        if key == _MEAL:
            if not code or code[0].casefold() != '@'+_MEAL:
                continue
            edits = _dish_cases(code)
        elif key in _POSE:
            provider = rel_ports.get('add_master_pose_tr')
            if not provider or not provider.method or provider.issues or not provider.ops or provider.returns == 'str':
                continue
            edits = _partner(code,_POSE[key])
            if edits:
                scope = replace(scope,methods=frozenset(scope.methods) | {'add_master_pose_tr'})
        elif key in _CELLS:
            edits = _column(key,code,native)
        else:
            edits = _mushroom(key,code)
        for i,value in edits.items():
            old = lines[start+i]
            lines[start+i] = old.replace(code[i],value,1)
    return (raw if lines is None else '\n'.join(lines).encode()), scope


def require_reset(roots, edges, retained):
    """After kojo_events.restrict, before priority/closure. Never create a root."""
    if _SPOT in edges and _SPOT not in retained:
        if _RESET in roots and _RESET in edges:
            edges[_SPOT] = edges[_SPOT] | {_RESET}
        else:
            # The writer cannot be admitted without a dispatched cleanup.
            del edges[_SPOT]
