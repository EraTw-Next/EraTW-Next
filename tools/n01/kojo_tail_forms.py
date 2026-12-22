"""Generated E20 incoming projection, rev19a unlinked sites only."""
import re
from dataclasses import replace


# The indices are in the receiver's tables (not 4.981's positions).
_COLUMNS = {
    'TCVAR': {'Ｃ絶頂経験': 406, 'Ｖ絶頂経験': 407, 'Ａ絶頂経験': 408,
              'Ｂ絶頂経験': 409, 'Ｍ絶頂経験': 490, 'V挿入管理フラグ': 100},
    'BASE': {'胸围': 22, '腰围': 23, '臀围': 24},
    'FLAG': {'路人受孕数': 77}, 'ITEM': {'来历不明的肉': 705},
    'TRAINNAME': {'T410扫除': 410},
    'CFLAG': {'YOU_TURNDOWN_LOVECONFESSION_COUNT': 1005},
}
_CELL = re.compile(r'(?<![\w:])(TCVAR|BASE|FLAG|ITEM|TRAINNAME|CFLAG):(?:(\w+|\[\[\w+\]\]):)?(\w+)\b')
_PERCENT = re.compile(r'\bGETPERCENT\((BASE:\w+),\s*(MAXBASE:\w+)\)')
_HOUSE = re.compile(r'\bIS_IN_BUILDING\(854(?:,\s*(MASTER|TARGET))?\)')
_GROAN = re.compile(r'\bGROAN_CN\("([嗯咕呃])"\)')
_FRONT = re.compile(r'\bGETMETH_INT\(TARGET,\s*"下半身下着_ずらし可能",\s*EQUIP:TARGET:下半身下着２,\s*OBJKEY_透ける_前\)')
_HSV = 'L_N_COLOR = HSV_TO_RGB((LIMIT(色相, 0, 360) << 16) | (LIMIT(彩度, 0, 255) << 8) | LIMIT(明度, 0, 255))'
_LOCATION = 'SELECTCASE EJACU_GET_LOCATION(EJACU_STORAGE_LIVE, PLAYER)'
_CASES = {'口': 4, '胸': 5, '膣内': 1, 'アナル': 2}


def _house(m):
    # GETMAP_BUILDING_8: map switch 3 has no such building. A zero
    # optional character means MASTER even when supplied explicitly.
    who = 'MASTER' if not m[1] or m[1] == 'MASTER' else '(TARGET ? TARGET # MASTER)'
    place = 'CFLAG:' + who + ':現在位置'
    return f'(TFLAG:232 != 3 && ({place} == 854 || INRANGE({place},860,874)))'


def _rgb(lines, i):
    # The hue loop already computes 0..359. Reuse its two integer scratch
    # cells; no new frame or clobber of saturation, brightness or saved color.
    # F is needed only until assigning the final packed color in an arm.
    if i < 12 or lines[i-12].strip() != '色相 = L_COUNT * 360 / L_P_STR':
        return False
    if any(s.partition(';')[0].strip() for s in lines[i-11:i]):
        return False
    sat, v, f = 'LIMIT(彩度,0,255)', 'LIMIT(明度,0,255)', 'L_N_COLOR'
    p = f'({v} * (255 - {sat}) / 255)'
    q = f'({v} * (255 - {sat} * {f} / 255) / 255)'
    t = f'({v} * (255 - {sat} * (255 - {f}) / 255) / 255)'
    # Two adjoining sextants have the same maximum channel. Keep the
    # release's integer truncation before the second multiplication.
    def pair(a, b):
        return f'((色相 / 60) % 2 == 0 ? {a} # {b})'
    def packed(r, g, b):
        return f'L_N_COLOR = {r} * 65536 + {g} * 256 + {b}'
    code = ['L_N_COLOR = (色相 * 255 / 60) % 255', 'SELECTCASE 色相 / 60',
            'CASE 0,1', packed(pair(v,q),pair(t,v),p),
            'CASE 2,3', packed(p,pair(v,q),pair(t,v)),
            'CASE 4,5', packed(pair(t,v),p,pair(v,q)), 'ENDSELECT']
    lines[i+1-len(code):i+1] = code
    return True


def _custom_names(lines, code):
    # A jump to CASEELSE after removing the marker bypasses the comparison.
    # Keep precisely one evaluation of SPLIT_SINGLE on the normal edge.
    try:
        i = code.index('GOTO CUSTOM')
    except ValueError:
        return False
    if (i < 2 or i + 10 >= len(code) or code[i-2:i+5] != [
            'IF STRFIND(ARGS, "_") >= 0', 'ARGS \'= REPLACE(ARGS, "_", "")',
            'GOTO CUSTOM', 'ENDIF', '', 'SELECTCASE SPLIT_SINGLE(ARGS)', 'CASE CALLNAME:ARG']
            or code[i+6:i+8] != ['CASEELSE', '$CUSTOM'] or code[i+9:i+11] != ['ENDSELECT','RETURNF LOCALS']
            or not code[i+5].startswith('LOCALS = %CALLNAME:ARG%') or not code[i+8].startswith("LOCALS '= IS_CHILD(")):
        return False
    lines[i:i+5] = ['', '', '', '', 'ELSEIF SPLIT_SINGLE(ARGS) == CALLNAME:ARG']
    lines[i+6:i+8] = ['RETURNF LOCALS', 'ENDIF']
    lines[i+9] = ''
    return True


def _menu(lines, code):
    # Input retries do not redraw. Selection retries redraw from the saved
    # line count; retain the original input, clears, waits and early return.
    if code.count('$LOOP') != 1 or code.count('$INPUT_LOOP') != 1:
        return False
    outer, inner = code.index('$LOOP'), code.index('$INPUT_LOOP')
    edges = [i for i,s in enumerate(code) if s == 'GOTO LOOP']
    if (not outer < inner or not edges or min(edges) <= inner or code[inner+1:inner+3] != ['INPUT','IF RESULT == 0']
            or code.count('GOTO INPUT_LOOP') != 1 or any(s.startswith(('DO ', 'FOR ', 'WHILE ', 'REPEAT ')) or s == 'DO' for s in code)):
        return False
    end = code.index('GOTO INPUT_LOOP')
    if (max(edges) >= end or code[end-4:end+4] != ['ELSEIF RESULT == 999','RETURN 1','ELSE','CLEARLINE 1',
                                                  'GOTO INPUT_LOOP','ENDIF','','']):
        return False
    lines[outer] = lines[inner] = 'DO'
    for i in edges:
        lines[i] = 'BREAK'
    lines[end] = 'CONTINUE'
    lines[end+2:end+4] = ['LOOP 1','LOOP 1']
    for i in range(outer, inner):
        lines[i] = re.sub(r'\bgLineCount\b', 'KFC_STATE_gLineCount', lines[i])
    return True


def _adapt(lines, actor, allowed):
    code = [s.partition(';')[0].strip() for s in lines]
    changed = {}
    def hit(i, rule):
        changed.setdefault(i, set()).add(rule)
    if 'menu' in allowed and _menu(lines, code):
        hit(code.index('$LOOP'), 'menu')
        hit(code.index('$LOOP') + 2, 'menu')
    if 'custom' in allowed and _custom_names(lines, code):
        hit(code.index('GOTO CUSTOM'), 'custom')
        hit(code.index('CASE CALLNAME:ARG'), 'custom')
    if 'location' in allowed and _LOCATION in code:
        j = code.index(_LOCATION)
        if 'ENDSELECT' in code[j+1:]:
            stop = code.index('ENDSELECT', j+1)
            cases = {i:c.split('_',1)[1] for i,c in enumerate(code) if j < i < stop and c.startswith('CASE 射精箇所_')}
            if set(cases.values()) == _CASES.keys() and sum(c.startswith('CASE ') for c in code[j:stop]) == 4:
                lines[j] = 'SELECTCASE TCVAR:PLAYER:2'
                hit(j, 'location')
                for i, k in cases.items():
                    lines[i] = 'CASE ' + str(_CASES[k])
                    hit(i, 'location')
    if 'label' in allowed:
        for i,c in enumerate(code):
            if re.fullmatch(r'\$\w+[！!]\w+',c) and code.count(c) == 1 and 'GOTO '+c[1:] in code:
                tag = 'E20_LOCAL_' + str(i)
                if any(tag in s for s in code):
                    continue
                for k,s in enumerate(code):
                    if s in (c,'GOTO '+c[1:]):
                        lines[k] = lines[k].replace(c[1:],tag,1)
                        hit(k,'label')
    for i,c in enumerate(code):
        if i == 0 or not c or c.startswith(('#','@')):
            continue
        if c == '{' and 'join' in allowed and '}' in code[i+1:]:
            end = code.index('}',i+1)
            body = code[i+1:end]
            if (body and re.match(r'CALL (?:CHOICE|FADEIN)\s*,', body[0]) and all(t.endswith(',') for t in body[:-1])
                    and all(';' not in t and t.count('"') % 2 == 0 for t in lines[i+1:end])
                    and all(t.startswith(('"','GETBIT(')) for t in body[1:]) and body[-1].endswith('"')):
                lines[i:end+1] = ['', ' '.join(body)] + ['']*(end-i-1)
                hit(i,'join')
            continue
        if 'hsv' in allowed and c == _HSV and _rgb(lines,i):
            hit(i,'hsv')
            continue
        if 'brace' in allowed and re.fullmatch(r'PRINTFORM[LW]?\s+}[^%{\\}]+',c):
            lines[i] = lines[i].replace('}', '%UNICODE(125)%', 1)
            hit(i,'brace')
            continue
        if c.startswith('PRINT') and not c.startswith(('PRINTFORM','PRINTSINGLEFORM')):
            continue
        text, sep, note = lines[i].partition(';')
        def sub(key, pattern, transform):
            nonlocal text
            if key in allowed:
                updated = re.sub(pattern, transform, text)
                if updated != text:
                    hit(i,key)
                    text = updated
        def column(m):
            n = _COLUMNS[m[1]].get(m[3])
            if n is None or (m[3] == 'YOU_TURNDOWN_LOVECONFESSION_COUNT' and actor != 77):
                return m[0]
            return m[0][:-len(m[3])] + str(n)
        if c.startswith(('IF ','ELSEIF ','SIF ','SELECTCASE ','RETURNF ','ITEM:', 'CFLAG:', 'TCVAR:')) or any(ch in c for ch in ('%', '{',r'\@')):
            sub('column', _CELL, column)
        if c.startswith(('IF ','ELSEIF ','SIF ')):
            sub('percent', _PERCENT, lambda m: f'({m[2]} == 0 ? 0 # ({m[1]} * 100 / {m[2]}))')
            sub('frozen', r'\bQOL_TIMESTOP_IS_FROZEN\(([1-9]\d*)\)', r'(FLAG:70 && !CFLAG:\1:344)')
            sub('building', _HOUSE, _house)
            sub('focus', r'\bIS_DATE_FOCUS_IN\((\w+组)\)', lambda m: f'(FLAG:73 && FINDELEMENT({m[1]},FLAG:73) > -1)' if any(re.match(r'#DIM (?:DYNAMIC )?'+re.escape(m[1])+r'\s*=',s) for s in code) else m[0])
            sub('near',r'\bK(\d+)_FIND_AROUND\(\)',lambda m: 'KFA_NEAR_'+m[1]+'()' if int(m[1]) == actor else m[0])
            if actor in (10,43):
                sub('front',_FRONT,lambda m: '(GROUPMATCH(EQUIP:TARGET:6,'+FRONT+') || (EQUIP:TARGET:6 == 18 && GROUPMATCH(TARGET,10,43)))')
        if c.startswith(('SIF ','IF ','ELSEIF ','SELECTCASE ')):
            sub('count',r'\bORGASM_COUNT\((\d+|TARGET|\[\[帕露西\]\])\)',lambda m: '('+' + '.join(f'EX:{m[1]}:{j}' for j in range(5))+')')
        if c.startswith(('PRINTFORM','CALL ')):
            sub('groan',_GROAN,lambda m: 'GROAN_CN("'+{'嗯':'ngh','咕':'guh','呃':'ack'}[m[1]]+'")')
            sub('place',r'(?<=初期位置, )P621庭院, P629西行妖(?=\))','621, 629')
            sub('dessert',r'(?<=DISH_TYPE == )DISHTYPE_甜点\b','"甜点"')
            sub('pose',r'(?<=体位 == )POSE_DOGGYSTYLE\b',POSE)
            sub('costume',r'(?<=, )事件换装来源_宴会(?=, 31\))','3')
            sub('equip',r'(?<=:TARGET:)EQUIP_下半身下着２\b','6')
        if actor == 69 and c == '''VALUE '= @"_%K69_ROLE%"''' and 'role' in allowed:
            text = 'VALUE = _ROLE1'
            hit(i,'role')
        lines[i] = text + sep + note
    return changed


def _jobs(requests, retained):
    for row in requests:
        name = row['name'].casefold()
        job = JOBS.get((row['path'], int(row['line'])))
        if not job or row.get('conflict') or row.get('kind') == 'resolver':
            continue
        names, rules = job
        if name in names and not any(k in retained for k in names):
            yield row, rules


def project(raw, requests, retained):
    lines = None
    for row,rules in _jobs(requests,retained):
        if not rules - {'method'}:
            continue
        if lines is None:
            lines = raw.decode('utf8').split('\n')
        a,z = int(row['line'])-1, int(row['end'])
        part = [s.removesuffix('\r') for s in lines[a:z]]
        _adapt(part, int(row['actor']), rules)
        lines[a:z] = [s + ('\r' if prev.endswith('\r') else '') for s,prev in zip(part,lines[a:z],strict=True)]
    return raw if lines is None else '\n'.join(lines).encode('utf8')


def view(scope, requests, retained, package, unique, providers):
    """After bulk_terms.view, before project_in. No replacement of existing names."""
    methods = set()
    for row,rules in _jobs(requests,retained):
        if 'method' in rules:
            for key in GRANTS.get((row['path'],int(row['line'])),()):
                if unique.get(key) == 1 and not package.declarations[key.upper()] and not package.labels[key]:
                    methods.add(key)
        if 'near' in rules:
            key = 'kfa_near_' + str(row['actor'])
            u = providers.get(key)
            if u and u.method and u.returns == 'int' and not u.issues and u.ops:
                methods.add(key)
    methods = {k for k in methods if k.upper() not in scope.reserved and not scope.has_shared(k) and k not in scope.text_methods}
    return replace(scope, methods=frozenset(scope.methods) | methods) if methods else scope

FRONT = '2,3,4,5,6,7,10,11,12,13,14,15,16,19,20,21,22,23,25,31,32,33,34'
POSE = '2'
JOBS = {('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 125): (('m_kojo_少女之梦_event_k1_custom_wedding',),
                                                                                {'costume'}),
 ('ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_セクハラコマンド.ERB', 2049): (('m_kojo_momo_message_com_k10_330_1',),
                                                                                {'front'}),
 ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 2702): (('m_kojo_event_k11_15',),
                                                                                            {'percent'}),
 ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_絶頂.ERB', 13): (('m_kojo_message_palamcng_b_k11',),
                                                                                        {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/咲夜不坠之月/飞刀自制counter.ERB', 7): (('kojo_oldcounter_able_k15',),
                                                                     {'frozen'}),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/Lilywhite_cosplay.erb', 1): (('lilycos',),
                                                                                             {'equip'}),
 ('ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖梦口上0.004α/妖梦，保守，但是不保守/M_KOJO_K23_1_イベント.ERB', 158): (('m_kojo_审查中_encounter_k23',),
                                                                                            {'place'}),
 ('ERB/口上・メッセージ関連/個人口上/027 Wriggle [リグル]/リグル/M_KOJO_K27_イベント.ERB', 514): (('m_kojo_event_k27_1',),
                                                                          {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/英语区猫燐/M_KOJO_K36_日常系コマンド.ERB', 617): (('m_kojo_eng01_message_com_k36_332_1',),
                                                                           {'percent'}),
 ('ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB', 3816): (('m_kojo_message_com_k43_330_1',),
                                                                       {'front'}),
 ('ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉TOKI/古明地觉/M_KOJO_K49_日常系コマンド.ERB', 27): (('m_kojo_toki_message_com_k49_300_1',),
                                                                                     {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/ぱちぇ/M_KOJO_K54_イベント.ERB', 286): (('m_kojo_event_k54_1',),
                                                                              {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/小图书馆/M_KOJO_K54_2_日常系指令.ERB', 55): (('m_kojo_小图书馆_message_com_k54_300_1',),
                                                                                 {'label'}),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 4854): (('m_kojo_egg_event_k60_15',),
                                                                                {'count'}),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_絶頂.ERB', 1497): (('m_kojo_egg_message_palamcng_a_k60_1',),
                                                                              {'pose'}),
 ('ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_イベント.ERB', 134): (('k61_confession_nameset_process',),
                                                                      {'join'}),
 ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_MARRIAGE.ERB', 171): (('m_kojo_幽香南风天_event_k68_custom_wedding',),
                                                                               {'costume'}),
 ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB', 681): (('yuka_sw_timetalk',), {'method'}),
 ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB', 1725): (('日期差',), {'method'}),
 ('ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB', 496): (('k69_callkojo',),
                                                                                   {'role'}),
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 275): (('m_kojo_k70_follower',),
                                                                          {'method'}),
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 1252): (('m_kojo_event_k70_1',),
                                                                           {'method'}),
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 1508): (('m_kojo_event_k70_1_mainmap',),
                                                                           {'method'}),
 ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 944): (('m_kojo_spevent_k77_2',),
                                                                          {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 6825): (('m_kojo_event_k77_31',),
                                                                           {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_00_専用関数.ERB', 1010): (('m_kojo_k103_call_zamen',),
                                                                                {'location'}),
 ('ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_イベント.ERB', 721): (('m_kojo_event_k111_1',),
                                                                                      {'focus'}),
 ('ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB', 5681): (('m_kojo_message_com_k111_414_1',),
                                                                                          {'dessert'}),
 ('ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_セクハラコマンド.ERB', 227): (('m_kojo_egg_message_com_k120_314_1',),
                                                                              {'groan'}),
 ('ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_セクハラコマンド.ERB', 414): (('m_kojo_egg_message_com_k120_318_1',),
                                                                              {'groan'}),
 ('ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_イベント.ERB', 1890): (('m_kojo_event_k122_21',),
                                                                                      {'join'}),
 ('ERB/口上・メッセージ関連/個人口上/127 Eika [瓔花]/瓔花/M_KOJO_K127_日常系コマンド.ERB', 681): (('m_kojo_k127_talkset',),
                                                                         {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_イベント.ERB', 2039): (('m_kojo_event_k139_1',),
                                                                        {'building', 'near'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_性交系コマンド.ERB', 11): (('m_kojo_message_com_k139_60_1',),
                                                                         {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_愛撫系コマンド.ERB', 5831): (('m_kojo_message_com_k139_23_1',),
                                                                           {'column'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_日常系コマンド.ERB', 23): (('m_kojo_message_com_k139_300_1',),
                                                                         {'building', 'near'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_日常系コマンド.ERB', 3678): (('m_kojo_message_com_k139_332_1',),
                                                                           {'building', 'near'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_日常系コマンド.ERB', 14888): (('m_kojo_message_com_k139_405_1',),
                                                                            {'focus'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_関数ライブラリ.ERB', 437): (('k139_option',), {'menu'}),
 ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_関数ライブラリ.ERB', 497): (('k139_print_child',), {'custom'}),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB', 186): (('m_kojo_event_k140_custom_wedding',
                                                                                'm_kojo_f140s1_event_k140_custom_wedding'),
                                                                               {'costume'}),
 ('ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/Lib/M_KOJO_K141_ユーザー関数.ERB', 66): (('f_kojo_k141_prints_rainbow',),
                                                                              {'hsv'})}
GRANTS = {('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB', 681): {'日期差'},
 ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB', 1725): {'日期差'},
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 275): {'m_kojo_k70_follower'},
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 1252): {'m_kojo_k70_follower'},
 ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 1508): {'m_kojo_k70_follower'}}
