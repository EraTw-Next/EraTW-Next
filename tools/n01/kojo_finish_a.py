"""Incoming 4.981 pages for the six finish/A books. Execution stays in N01."""
from dataclasses import replace
import math
import re

from . import kojo_calls as kc, kojo_forms as forms, kojo_relations as rel
from .symbols import Symbols
from .compiler import lower, PrivateRef, Issue
from .kojo_indices import _read
from .terms import calls, Choice, TextChoice, Expr, Literal, Invalid, TextMethod, Format, Slot, Method

ACTORS = {11, 30, 42, 51, 63, 75}
SCRIPT = 'zz-kojo-delta/99990.erb'
BASE = 'ERB/COMMON.ERB'
SYN = 'ERB/魔改内容/TRANSLATION/SYNONYMS_CN.ERB'
MISC = 'ERB/fromEN/MISC.ERB'
PRINT = 'ERB/魔改内容/PRINT系/Print_&_Input.ERB'
DIM = 'ERB/DIM.ERH'
LIB='ERB/fromEN/lib/SYNONYMS.ERB'
BOOK_DIM = {'はたて':'Lib/K42C_はたて用DIM.ERH','雾雨迷境':'M_KOJO_K11_2_DIM.ERH', 'Nitori':'K51_DIM.ERH',
            'eraTW用霧雨魔理沙口上ver,0.03':'M_KOJO_K11_TR.ERH'}
LEX='ERB/口上・メッセージ関連/TINKO_TYPE.ERB'
FOOD='ERB/コマンド関連/COMF/日常系/'
DEMAND='ERB/ステータス計算関連/ABL/ABL_UP_DATA.ERB'
FISH='ERB/魔改内容/qol/qol_fish.ERB'
SHRINE='ERB/MOVEMENTS/物件関連/00神社/MAP_COMM_00.ERB'
PREG='ERB/イベント関連/妊娠関連/HININSHITE.ERB'
PUBLIC = {DEMAND:'JUEL_DEMAND_12 CALC_ABL_DEMAND', BASE: 'ALCOHOL_FACE IN_ROOM_MEMBER IS_DOUTEI IS_ERECT IS_STORM IS_BAD_WEATHER LOVER_COUNT IS_ENABLED IS_MET_ENABLED THINKS_IS_VIRGIN IS_DRUNK FIND_LOVER PERCENT MATCH_SPLIT GET_BUSTSIZE IS_SAMESEX MULTIPLY 金额表示',
          'ERB/ステータス表示関連/PRINT_TALENTNAME.ERB':'IS_VAMPIRE',
          'ERB/魔改内容/Misc.ERB':'IS_KISS_BACKGROUND ADDEXPORDERED',
          'ERB/fromEN/DEBUG/DEBUG_FUNC.ERB':'IKISOU',
          'ERB/fromEN/CHECK_CLO.ERB':'CURRENT_CLOTHES_SET',
          'ERB/fromEN/QOL/QOL_CLOTHES_MISC.ERB':'EVENT_设置暂时变更套装',
          'ERB/魔改内容/qol/qol_CLOTHES.ERB':'QOL_CURRENT_CLOTHES_SET',
          'ERB/魔改内容/TRANSLATION/GRAMMAR_CN.ERB':'HE_SHE_CN SON_DAUGHTER_CHILD_CN BOY_GIRL_CHILD_CN',
          'ERB/fromEN/TITLES.ERB':'TITLES',
          'ERB/fromEN/Virgin_Process.ERB':'SPECIAL_FIRSTKISS_CN',
          SYN:'KISS_CN RANDKISS_CN RANDLIPS_CN MOAN_CN', MISC:'PRINT_OUTSIDE PRINT_CLIT PLURAL_PANTIES PRINT_HASPENIS RAND_SCALING SET_ABL_AND_XP JUEL_UP_SPECIAL_ORDERED CEVENT SET_CEVENT SPLIT_CHECK_C TNAME',
          'ERB/fromEN/_TR Lib.ERB':'OPPAI_DESCRIPTION_TR',
          'ERB/衣服/CLOTHES.ERB':'上半身内衣チェック',
          LIB:'SEMEN SQUELCH FSYN', 'ERB/fromEN/EnglishGrammar/GRAMMAR.ERB':'IT_THEM_PANTIES THIS_THESE_PANTIES IT_THEY_PANTIES IS_ARE_PANTIES HAS_HAVE_PANTIES STRING_STARTS_IN VERBT_SIMPLE WORD_ENDS_IN',
          'ERB/日時天候管理.ERB':'GET_WEATHER',
          'ERB/fromEN/lib/TENSE.ERB':'PARSE SPECIAL_VERBS',
          PRINT:'PRINT_DIALOGUE PRINT_STR PRINT_STRL PRINT_STRW',
          'ERB/魔改内容/PRINT系/HTML_PRINT_Components.ERB':'HTMLFONT PRINTLINE',
          'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB':'RAND_CAP CAP_WORD STUTTER RETURN_CAP IS_CAPITALIZED',
          'ERB/ステータス表示関連/INFO.ERB':'TOKANJIT TOKANJIS',
          LEX:'TINKO', FOOD+'MOBGIRL_GENERATOR2.ERB':'GET_CN_WORD_COLOR',
          FOOD+'COMF414 食事を取る.ERB':'TASTE_REACTION',
          FOOD+'COMF448 罠を仕掛ける.ERB':'SPOIL_ENHANCEMENT',FOOD+'DISHDATA.ERB':'EHOU_DIRECTION',
          'ERB/イベント関連/贈り物関連/贈り物.ERB':'GET_GIFTDATA',
          'ERB/ステータス計算関連/ATTITUDE.ERB':'REJECT_CHECK',
          'ERB/ステータス表示関連/MOON_WATCH.ERB':'MOON_WATCH NAME_MOON', 'ERB/fromEN/lib/IFRAND.ERB':'IFRAND',
          'ERB/魔改内容/PRINT系/Toolkits.ERB':'CONVERT_STR_TO_HTML IMG_TALK LAYOUT_IMG_TEXT',
          'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB':'RESOLVE_KOJO_COLOR HEX_TO_HTML_COLOR RGB_TO_HEX',
          'ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB':'TRIPLEDOT'}


def _block(source, key):
    m = re.search(r'(?ims)^@'+key+r'\b.*?(?=^@|\Z)', source)
    return m[0].partition('\n[SKIPSTART]')[0].rstrip()+'\n' if m else ''


def _root():
    # CbrtMethod.GetIntValue truncates Math.Pow(x, 1/3); perfect cubes
    # like 64 can round down. Only the first 260 thresholds are observable:
    # -100-60-50-50 is the worst penalty, positive totals become 0.
    bounds = [n**3 + int(math.pow(n**3, 1/3) < n) for n in range(261)]
    return '''@KFA_POISON_GAIN(ARG)
#FUNCTION
#DIM DYNAMIC MIDPOINT
#DIM DYNAMIC UPPER
#DIM LIMITS,261 = ''' + ','.join(map(str,bounds)) + '''
SIF ARG < 0
    THROW CBRT関数の引数に負の値が指定されました
UPPER = 261
LOCAL = 0
WHILE UPPER - LOCAL > 1
    MIDPOINT = (UPPER + LOCAL) / 2
    IF ARG >= LIMITS:MIDPOINT
        LOCAL = MIDPOINT
    ELSE
        UPPER = MIDPOINT
    ENDIF
WEND
RETURNF LOCAL
'''


def _nearby(source, actor, members):
    # Specialize the read-only REF to each author's real list. Preserve all
    # companion requests, rank changes, first-match ordering and random draws.
    body = _block(source, 'FIND_AROUND')
    if not body:
        return ''
    body = body.replace('@FIND_AROUND(ACQUAINTANCES, MODE = 0, RANDOM_ACQUAINTANCE = 0)',
                        f'@KFA_NEAR_{actor}(MODE = 0, RANDOM_ACQUAINTANCE = 0)')
    body = body.replace('#DIM REF ACQUAINTANCES', '#DIM ACQUAINTANCES = '+members)
    body = body.replace('#LOCALSIZE 人物数量上限', '#LOCALSIZE 300')
    return body.replace('LOCAL:(VALID_CHARA_COUNT++) = CHARA', 'LOCAL:VALID_CHARA_COUNT = CHARA\nVALID_CHARA_COUNT += 1')


def _effects(source, helper, mapping=None, base=1):
    # Inline the callee on its sole REF target (private SET_RESOURCE).
    # Preserve writes, order, FOR COUNT and the explicit RETURN value.
    code=[l.strip() for l in helper.splitlines() if l.strip() and not l.lstrip().startswith(';')]
    assets=next(x for x in code if x.startswith('#DIMS レイヤ素材 ='))
    loop='\n'.join(code[code.index('L_NUM = 0'):])
    if not loop.endswith('RETURN L_NUM'):raise Invalid('unexpected layer result')
    loop=loop.replace('RETURN L_NUM','RESULT = L_NUM').replace('L_NUM','KFA_N').replace('レイヤ数','L_NUM')
    loop=loop.replace('レイヤ素材','KFA_LAYERS').replace('リソース','SET_RESOURCE')
    call = re.compile(r'CALL K30_SEARCH_EFFECT\(SET_RESOURCE, (LAYER:1|セットエフェクト), L_NUM\)')
    lines, origins = [], []
    count = 0
    physical = source.split('\n')
    for no, line in enumerate(physical):
        if not line.strip() or line.lstrip().startswith(';'):
            continue
        expanded = line.replace('#DIM L_NUM', '#DIM L_NUM\n#DIM DYNAMIC KFA_N\n'+assets.replace('レイヤ素材','KFA_LAYERS'))
        expanded, n = call.subn(lambda m: loop.replace('セットエフェクト',m[1]), expanded)
        count += n
        for item in expanded.split('\n'):
            lines.append(item)
            origins.append(no)
    if count != 2 or len(lines) > len(physical):
        return source
    if mapping is not None:
        mapping.update({base+i:base+no for i,no in enumerate(origins)})
    return '\n'.join(lines+['']*(len(physical)-len(lines)))


def _possible(value):
    if isinstance(value, TextChoice):
        return _possible(value.yes) | _possible(value.no)
    if isinstance(value, Expr) and value.op == '+' and len(value.args) == 2:
        return {a+b for a in _possible(value.args[0]) for b in _possible(value.args[1])}
    if isinstance(value, Literal):
        return {value.text}
    raise ValueError


def _form(edge, keys):
    if forms._supported(edge, keys):
        return True
    if not isinstance(edge, TextMethod) or edge.name not in ('moan_cn','groan_cn'):
        return False
    args = list(edge.args)
    for i,v in enumerate(args):
        if isinstance(v, (Choice,TextChoice)):
            return all(_form(replace(edge,args=tuple(args[:i]+[arm]+args[i+1:])), keys) for arm in (v.yes,v.no))
    if args and not isinstance(args[0],Literal) and args[0] is not None:
        try:
            return all(forms._supported(replace(edge,args=(Literal(s),*args[1:])),keys) for s in _possible(args[0]))
        except ValueError:
            return False
    return False


def _adapt(source, actor):
    # Keep one physical line per incoming line: other pages retain their
    # original address and branch boundaries even in mixed-author files.
    if actor == 30:
        # 4.981's live sender 'location == vaginal' corresponds to the real
        # legacy normal-intercourse slot 1, not slot 210 (packed in 4.981).
        source = source.replace('EJACU_GET_LOCATION(EJACU_STORAGE_LIVE, PLAYER) == 射精箇所_膣内', 'TCVAR:PLAYER:2 == 1')
        source = source.replace('FLAG:宴会举办FLAG','FLAG:30')
    if actor in (30,42):
        source = source.replace('FIND_AROUND(知り合い, ARG)', f'KFA_NEAR_{actor}(ARG)').replace('FIND_AROUND(知り合い)',f'KFA_NEAR_{actor}()')
    if actor == 75:
        source = source.replace('CBRT(CFLAG:75:1301 + CFLAG:75:1302 + CFLAG:75:1303)', 'KFA_POISON_GAIN(CFLAG:75:1301 + CFLAG:75:1302 + CFLAG:75:1303)')
        source = source.replace('ITEM:浊酒','ITEM:51')
    if actor == 42:
        source = source.replace('[[果]]','42').replace('ITEM:飞机杯','ITEM:3')
    source = source.replace('合意_うふふ','合意_诶嘿嘿').replace('OPR_单挑胜','"タイマン：勝ち"')
    source = re.sub(r'\bIS_(SELECT|PREV)COM\(TRAINNAME:T([0-9]+)[^\s,()]*\)',r'(\1COM == \2)',source)
    return source


DOLLS='ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_追加ライブラリ.ERB'


def _thickness(new):
    # The caller always asks for actor 30. GETMETH_INT returns zero when
    # either the concrete method or the requested key has no numeric answer.
    table=_read(new,'ERB/OBJ/CLASS/CLOTHES_METH/CLOTHES_METH_上半身下着_はだけ不可.ERB').decode('utf-8-sig')
    actor=_read(new,'ERB/キャラデータ/FUNCTION/FChara_data_30_映姫.ERB').decode('utf-8-sig')
    choices={'UNIQUE_UNDERWARE_TOP_THICK':'固有下着生地厚さ',
             'UNIQUE_UNDERWARE_SWIMMING_TOP_THICK':'固有泳衣布料厚度'}
    cases=[]
    for name,i in re.findall(r'(?m)^@(F上半身下着_はだけ不可([0-9]+))\(',table):
        value=re.search(r'CASE OBJKEY_生地厚さ\s+RETURNF ([^\r\n]+)',_block(table,name))
        if not value:continue
        expr=value[1].strip()
        special=re.fullmatch(r'@"\{(\w+)\(ARG\)\}"',expr)
        if special:
            field=choices[special[1]]
            found=re.search(r'CASE OBJKEY_'+field+r'\s+RETURNF "([0-9]+)"',actor)
            if not found:
                if 'CASE OBJKEY_'+field in actor:raise Invalid('nonliteral actor thickness')
                continue
            val=found[1]
        else:
            if not re.fullmatch('"[0-9]+"',expr):raise Invalid('nonliteral garment thickness')
            val=expr.strip('"')
        cases.append(f'CASE {i}\nRETURNF {val}\n')
    if not cases:raise Invalid('no garment metadata')
    return '@THICKNESS(ARG)\n#FUNCTION\nSELECTCASE ARG\n'+''.join(cases)+'ENDSELECT\nRETURNF 0\n'


def _greeting(text):
    # 1, 2 and 6 enter GREETING unconditionally; 7 does so only on the
    # already-seen path. All of them terminate with WAIT/RETURN 1. Preserve
    # the original number of lines and the lazy, single ONCE invocation.
    text=text.replace('\r\n','\n')
    if text.count('GOTO GREETING')!=3 or 'SIF !ONCE("DateGreeting",0,51)' not in text:
        raise Invalid('unknown greeting control flow')
    text=text.replace('IF ARG == 1\n','IF GROUPMATCH(ARG,1,2,6) || (ARG == 7 && !ONCE("DateGreeting",0,51))\n',1)
    text=text.replace('$GREETING','')
    text=re.sub(r'(?m)^ELSEIF ARG == [26][ \t]*\n[ \t]*GOTO GREETING[ \t]*\n[ \t]*RETURN 1', '\n\n',text)
    text=re.sub(r'SIF !ONCE\("DateGreeting",0,51\)\s*\n[ \t]*GOTO GREETING','\n',text)
    if 'GREETING' in text:raise Invalid('incomplete greeting')
    return text


def _diary(new, page):
    # NAME_TR: the two SQL maps are immutable XML inputs. This call site
    # passes only literals assigned to TEMP_NAME in the same function.
    from xml.etree import ElementTree as ET
    values = set(re.findall(r'(?m)^\s*TEMP_NAME[ \t]*=[ \t]*([^\s;]+)',page))
    if not values or re.search(r'(?m)^\s*TEMP_NAME\s*(?:\+=|\'=|=\s*[%{])',page):
        raise Invalid('unbounded diary place')
    mapped = {}
    for xml in ('tw_csv_chs','tw_taste_chs'):
        for p in ET.fromstring(_read(new, 'plugins/'+xml+'.xml')).findall('p'):
            k,v=p.findtext('k'),p.findtext('v')
            if k in values and v:
                mapped.setdefault(k,v)
    text = '@KFA_PLACE(ARGS)\n#FUNCTIONS\n'
    for key, val in sorted(mapped.items()):
        if not re.fullmatch(r'[\w・～·－（） ]+',key+val):
            raise Invalid('unsupported place text')
        text+=f'SIF ARGS == "{key}"\n    RETURNF "{val}"\n'
    return text+'RETURNF ARGS\n'


def _insert(body):
    # The REF callee changes the two counters and returns a string. Inline
    # those operations in each caller, never in shared state. Its LOCALS is
    # separate. STRING_ENDS_IN checks the literal terminal ! or ? here.
    lines=body[body.index("strCharName '="):body.index('RETURNF strOut')]
    lines=lines.replace('strOut','strInsert').replace('LOCALS','strMark')
    lines=re.sub(r'(?m)^\s*SIF STRING_ENDS_IN[^\n]+', '\nSIF STRCOUNT(strCharName, "[!?]$")', lines)
    return "strInsert '= \"\"\n"+lines


def _voice(key, body, insert):
    # Full random pool and loop, including both sides of a lazy conditional.
    # For validated modes only, the diagnostics blocks cannot execute.
    body=body.replace('#FUNCTIONS', '#FUNCTIONS\n#DIMS DYNAMIC strCharName\n#DIMS DYNAMIC strInsert\n#DIMS DYNAMIC strMark')
    if key=='MOAN_CN':
        body=body[:body.index('SETCOLOR C_RED')]+body[body.index("strPool '= SPLIT_G(strPoolLight)", body.index('SETCOLOR C_RED')):]
        body=body.replace('RETURNF CAP_PROCESS(strOut, ARG)', 'SIF ARG == 4\n    RETURNF RAND_CAP(strOut)\nSIF ARG == 5\n    RETURNF CAP_WORD(strOut)\n'+forms._CAP)
        body=re.sub(r'(?m)^\s*strOut \+= strPool \+ \(--ARG:1[^\n]+',lambda m:'\nstrOut += strPool\nARG:1 -= 1\nIF ARG:1 > 0\n'+insert+'strOut += strInsert + " "\nENDIF',body)
        body=body.replace('strOut += (nInitCount || nCapStatus ? strPool # TOLOWER(strPool)) + (--ARG:1 > 0 ? strSep # "")', '''IF nInitCount || nCapStatus
strOut += strPool
ELSE
strOut += TOLOWER(strPool)
ENDIF
ARG:1 -= 1
SIF ARG:1 > 0
strOut += strSep''')
        return body
    body=body[:body.index('IF ARG != -1')]+body[body.index('ARG = RAND:4'):]
    output=[]
    for raw in body.splitlines():
        line=raw.strip()
        if 'RANDLIPS_NAMEHEART_INSERT(' not in line:
            output.append(raw.replace('LOOP INRANGE(nTemp++, 0, 6)', 'nTemp += 1\nLOOP INRANGE(nTemp - 1, 0, 6)'))
            continue
        conditional=output[-1].strip()=='SIF PERCENT(30)'
        if conditional:output[-1]='IF PERCENT(30)'
        if line.startswith('strTemp +='):
            output.extend(('strTemp += '+line.split('%')[1],insert,'strTemp += strInsert + " "'))
        elif line.startswith('strTemp:2'):
            output.extend((insert,'''strTemp:2 '= strInsert + " "'''))
        elif line.startswith('RETURNF'):
            output.extend(('strTemp += RANDKISS_CN(strType)',insert,
                           '''strInsert += " " + FSYN_CN("嘴唇闷音")''',
                           'SIF PERCENT(30)','    strTemp += strInsert','RETURNF strTemp'))
        else:raise Invalid('unexpected name/heart insertion')
        if conditional:output.append('ENDIF')
    return '\n'.join(output)+'\nRETURNF ""\n'


def _dialogue(body):
    # All six books use the ordinary or wait forms, no target/color arguments.
    # Keep the original BREAKENG width, reset, wait and color restoration.
    return body[:body.index('IF CHARA')]+'''PRINTSL BREAKENG("「" + L_STR + "」", 0, "\\n　", STRLENS(DRAWLINESTR) - 19)
'''+body[body.index('SIF SPLIT_CHECK(TOLOWER(L_FLAGS), "w")'):]


def _dress(new,source):
    # The sole input is outfit 94. Resolve getters against the release table,
    # not against currently equipped items. Absent parts use GETMETH_INT's 0.
    table=_block(_read(new,'ERB/OBJ/CLASS/METH_衣装セット.ERB').decode('utf-8-sig'),'F衣装セット94')
    slots={name:int(pos) for pos,name in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',_read(new,'CSV/EQUIP.csv').decode('utf-8-sig'))}
    renames={name.strip():int(num) for num,name in re.findall(r'(?m)^([0-9]+)\s*,([^;\n,]+)',_read(new,'CSV/_Rename.csv').decode('utf-8-sig'))}
    parts=re.findall(r'CASE EQUIPNAME_(\w+)\s+RETURNF @"\{\[\[(.+?)\]\]\}"',table)
    if len(parts)!=4 or 'RETURNF "巫女装束"' not in table:return ''
    arms=''.join(f'CASE {slots[k]}\nEQUIP:C_ID:LOCAL = {renames[v]}\n' for k,v in parts)
    source=source.replace(next(l for l in source.splitlines() if l.startswith('IF STRLENS(GETMETH_STR')), 'IF SET_ID == 94')
    return re.sub(r'EQUIP:C_ID:\(LOCAL\) = GETMETH_INT[^\n]+','SELECTCASE LOCAL\n'+arms+'CASEELSE\nEQUIP:C_ID:LOCAL = 0\nENDSELECT',source)


def _experience(new):
    # In this book only: positive gains, mode 0 → QOL_ADDEXP mode 1.
    # Bind literal aliases and labels from the same tables used by EXP_TR.
    from xml.etree import ElementTree as ET
    aliases={k:int(i) for i,k in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',_read(new,'CSV/EXP.als').decode('utf-8-sig'))}
    names={int(i):k for i,k in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',_read(new,'CSV/EXP.csv').decode('utf-8-sig'))}
    tr={p.findtext('k'):p.findtext('v') for p in ET.fromstring(_read(new,'plugins/tw_csv_chs.xml')).findall('p')}
    arms=''
    for k in EXP_KEYS:
        slot=aliases[k];label=tr[names[slot]]
        arms+=f'CASE "{k}"\nEXP_ID = {slot}\nLABEL = {label}\n'
    return """@ADDEXPORDERED(ENUM, C_ID, MOD_NUM)
#DIMS DYNAMIC ENUM
#DIM DYNAMIC C_ID
#DIM DYNAMIC MOD_NUM
#DIM DYNAMIC EXP_ID
#DIM DYNAMIC ACTUAL_MOD
#DIMS DYNAMIC LABEL
SELECTCASE ENUM
"""+arms+"""CASEELSE
    THROW KFA invalid EXP alias
ENDSELECT
SIF MOD_NUM == 0 || !INRANGE(C_ID, 0, CHARANUM - 1)
    RETURN 0
ACTUAL_MOD = MAX(EXP:C_ID:EXP_ID + MOD_NUM, 0) - EXP:C_ID:EXP_ID
EXP:C_ID:EXP_ID += ACTUAL_MOD
TCVAR:C_ID:(400 + EXP_ID) += ACTUAL_MOD
IF ACTUAL_MOD > 0
    CALL COLORMESSAGE(@"%CALLNAME:C_ID%的%LABEL% ＋{ACTUAL_MOD}", 0xFFFF00, 2)
ELSEIF ACTUAL_MOD < 0
    CALL COLORMESSAGE(@"%CALLNAME:C_ID%的%LABEL% －{-ACTUAL_MOD}", 0xFF0000, 2)
ENDIF
RETURN 1
"""


EXP_KEYS=('奉仕快楽経験','精液経験','精飲経験','露出快楽経験','料理経験')


HEADER='zz-kojo-delta/u-a.erh'
RESET='ERB/NEWGAME/NEWGAME_VIRGINITY.ERB'
EVENTS={'kfa_cevent','kfa_set_cevent'}
NEAR={'k51_egg_child_exists_nearby','k51_egg_random_child_nearby'}
FAMILY={'k30_insensible_pregnancy','k30_child_independence'}


BORN='kfa_birth_event_count'
BIRTH='ERB/イベント関連/妊娠関連/BIRTH.ERB'
GROW='ERB/イベント関連/妊娠関連/出産経過.ERB'
COUNTERS='ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB'
MOVEMENT='ERB/イベント関連/妊娠関連/CHILD_MOVEMENT.ERB'
MORNING='ERB/イベント関連/BEFORETRAIN.ERB'


def recovery(new,capacity):
    """Recover missing overlay marks, never replay v17's already settled counts."""
    reference=_block(_read(new,GROW).decode('utf-8-sig'),'EVENTLOAD')
    if ('(DAY-CHILD_BIRTHDAY:LOCAL:COUNT)+1 >= CHILD_自立' not in reference
            or 'CHILD_INDEPENDENT:LOCAL:COUNT = 1' not in reference
            or 'IF CFLAG:LOCAL:子供人数 > 0' not in reference):
        raise Invalid('family recovery source')
    age,=re.findall(r'(?m)^#DIM CONST CHILD_自立\s*=\s*(\d+)\b',_read(new,DIM).decode('utf-8-sig'))
    notice, = [l.strip() for l in reference.splitlines() if l.strip().startswith('PRINTFORMDL ') and 'CHILDNAME:' in l]
    notice=notice.replace(':LOCAL',':KFA_WHO').replace(':COUNT',':KFA_SLOT')
    # This is projected inside EVENTLOAD, before both normal and train resumes.
    # Dedicated counters leave LOCAL, COUNT and user-facing results untouched.
    return f"""@KFA_RECOVER_FAMILY
#DIM DYNAMIC KFA_WHO
#DIM DYNAMIC KFA_SLOT
FOR KFA_WHO, 0, CHARANUM
    IF CFLAG:KFA_WHO:912 > 0
        FOR KFA_SLOT, 1, {capacity+1}
            SIF CHILDNAME:KFA_WHO:KFA_SLOT == ""
                CONTINUE
            IF CHILD_BIRTHDAY:KFA_WHO:KFA_SLOT > 0 && DAY - CHILD_BIRTHDAY:KFA_WHO:KFA_SLOT + 1 >= {age} && !KFA_INDEPENDENT:KFA_WHO:KFA_SLOT
                {notice}
                KFA_INDEPENDENT:KFA_WHO:KFA_SLOT = 1
            ENDIF
        NEXT
    ENDIF
NEXT
"""


def _restore_family(files,view,new):
    path='ERB/SYSTEM.ERB'
    unit,=(u for u in files[path] if u.name=='eventload')
    cap=view.shared['KFA_INDEPENDENT'].size-1
    if not cap or any(view.shared[k].size!=cap+1 for k in ('CHILDNAME','CHILD_BIRTHDAY')):
        raise Invalid('family recovery shape')
    part,=lower(recovery(new,cap).encode(),author=False,aliases={},symbols=view)
    if (part.issues or not part.ops or len(part.private)!=2 or unit.ops[0].kind!='get-time'
            or {d.name for d in part.private}&{d.name for d in unit.private}):
        raise Invalid('family recovery hook:'+str(part.issues[:1]))
    anchor=unit.ops[0].at
    private=tuple(d._replace(at=anchor) for d in part.private)
    ops=tuple(o._replace(at=anchor) for o in part.ops)
    revised=replace(unit,private=unit.private+private,ops=ops+unit.ops)
    files[path]=tuple(revised if u is unit else u for u in files[path])


def _record_hooks(files, view, selected, *, family=False):
    # Receive the actual two scene-visibility writes. Never resimulate movement,
    # call RAND again, or infer presence from the last depicted child alone.
    # Only the new K51 readers see this non-saved index. No RESULT writes.
    def splice(path, name, match, lines):
        u,=(u for u in files[path] if u.name==name)
        i,=(i for i,op in enumerate(u.ops) if match(op))
        raw=('@'+name+'\n#DIM CHARA\n#DIM CHILDNUM\n'+lines+'\n').encode()
        part,=lower(raw,author=False,aliases={},symbols=view)
        if part.issues or not part.ops or any(op.kind not in ('if','store','end') for op in part.ops):
            raise Invalid('KFA record writer: '+name)
        extra=tuple(op._replace(at=u.ops[i].at) for op in part.ops)
        # On independence, the release sets the flag before choosing a home.
        at=i if path==GROW else i+1
        files[path]=tuple(replace(u,ops=u.ops[:at]+extra+u.ops[at:]) if x is u else x for x in files[path])
    if BORN in selected:
        # The new counter advances once per BIRTH, not once per child. Only
        # K42's positive test is used. A reset must not resurrect old records.
        splice(BIRTH,'birth',lambda op:op.kind=='store' and op.value.dest==Slot('EXP',('ARG',81)),
               'IF NO:ARG == 42\nKFA_BORN:ARG:0 += 1\nKFA_BORN:ARG:1 = 1\nENDIF')
        splice(RESET,'reset_chara',lambda op:op.kind=='store' and op.value.dest.bank=='MAXBASE',
               'IF !LOCAL && NO:ARG == 42\nKFA_BORN:ARG:0 = 0\nKFA_BORN:ARG:1 = 1\nENDIF')
    if selected & FAMILY or family:
        splice(BIRTH,'birth',lambda op:op.kind=='store' and op.value.dest.bank=='CHILD_BIRTHDAY',
               'SIF INRANGE(CHILDNUM, 1, 10)\nKFA_INDEPENDENT:ARG:CHILDNUM = 0')
        splice(GROW,'出産経過',lambda op:op.kind=='call' and op.value.name=='自立先選定',
               'SIF INRANGE(CHILDNUM, 1, 10)\nKFA_INDEPENDENT:ARG:CHILDNUM = 1')
    if not selected & NEAR:return
    def shown(op):return op.kind=='store' and op.value.dest==Slot('TFLAG',(226,))
    splice(MORNING,'eventtrain',lambda op:op.kind=='call' and op.value.name=='goodmorning',
           'KFA_COUNT = 0\nKFA_REFRESH:0 = 1')
    splice(MOVEMENT,'child_description',shown,
           'KFA_REFRESH:0 = !KFA_REFRESH:1 || KFA_REFRESH:2 != TIME || KFA_REFRESH:3 != CFLAG:MASTER:現在位置\n'
           'IF KFA_REFRESH:0\nKFA_COUNT = 0\nKFA_REFRESH:1 = 1\nKFA_REFRESH:2 = TIME\n'
           'KFA_REFRESH:3 = CFLAG:MASTER:現在位置\nENDIF')
    for key in ('child_movement','child_movement_2'):
        gate='KFA_REFRESH:0 && KFA_COUNT < 100'
        if key=='child_movement_2':
            # The older loop does not reset RESULT for each sibling. The
            # current independent-child rule requires both location tests.
            gate+=' && CHILD_AREA:CHARA:CHILDNUM / 100 != MAIN_MAP && CFLAG:MASTER:現在位置 == CHILD_AREA:CHARA:CHILDNUM'
        splice(MOVEMENT,key,shown,'IF '+gate+'\nKFA_NEARBY:KFA_COUNT = CHILDNUM * 1000 + CHARA\nKFA_COUNT += 1\nENDIF')


def _declaration(selected, *, family=False):
    # New fields follow the old manifest; no pre-existing slot is repurposed.
    raw=b''
    if selected & EVENTS:raw+=b'#DIMS SAVEDATA CHARADATA KFA_LOG, 1\n'
    if 'kfa_tname' in selected:raw+=b'#DIMS CHARADATA KFA_TITLE, 2\n'
    if 'kfa_calc_abl_demand' in selected:raw+=b'#DIM GLOBAL SAVEDATA KFA_RATE, 100\n'
    if BORN in selected:raw+=b'#DIM SAVEDATA CHARADATA KFA_BORN, 2\n'
    if selected & FAMILY or family:raw+=b'#DIM SAVEDATA CHARADATA KFA_INDEPENDENT, 11\n'
    if selected & NEAR:raw+=b'#DIM KFA_NEARBY, 100\n#DIM KFA_COUNT\n#DIM KFA_REFRESH, 4\n'
    return raw


def _fields(raw,index):
    decl=Symbols(native=True,engine_ordered=True,macro_names=set())
    decl.header(HEADER,raw,strict=True,source=index)
    if len(decl.shared)!=len(raw.splitlines()):raise Invalid('KFA state declaration')
    return decl.shared


def verify_layout(build,selected, *, shared_log=False, family=False):
    raw=_declaration(selected | EVENTS if shared_log else selected, family=family)
    if not raw:return build
    added=_fields(raw,len(build.manifest)-1)
    actual=list(build.symbols.shared.items());n=len(added)
    if build.manifest[-1]!=rel._source(HEADER,raw) or actual[-n:]!=list(added.items()):
        raise Invalid('KFA layout')
    symbols=replace(build.symbols,shared=dict(actual[:-n]),reserved=build.symbols.reserved-added.keys())
    return replace(build,symbols=symbols,manifest=build.manifest[:-1])


# The general overlay guard refuses REF. These are two installed native
# primitives, not borrowed user functions from a different author. Validate
# the actual argument identity with the binder itself, then let it bind again
# against the final executable; never replace an array by its first element.
BORROW={'画像合成':({'k30_print_vibe_date','k30_print_ahegao','k30_select_pants_type'},'G_ID'),
        'func_fisher_yates_shaffle':({'k30_talk_normal','k30_talk_strange_tshirt','kunkun_kagerou','m_kojo_message_com_k30_270'},'LOCAL')}


def checked_edge(unit,op,edge,target,package,*,extensions=None,existing=False):
    if edge.name not in BORROW or unit.name not in BORROW[edge.name][0]:
        return kc.checked_edge(op,edge,target,package,extensions=extensions,existing=existing)
    from .batch import _procedure_borrows
    method=edge.name=='func_fisher_yates_shaffle'
    if (not target or target.name!=edge.name or target.issues or not target.ops or target.empty_candidate
            or package.opaque or package.labels[edge.name]!=1 or extensions and edge.name in extensions
            or op.value is not edge or op.exact_target or unit.method or bool(target.method)!=method
            or op.kind!=('call-method' if method else 'call') or (method and (type(edge)!=Method or target.returns!='int'))
            or not edge.args or edge.args[0]!=Slot(BORROW[edge.name][1],(0,))):
        raise Invalid('unproven-local-borrow')
    refs={d.name:d for d in target.private if isinstance(d,PrivateRef)}
    if len(refs)!=1 or not target.params or target.params[0].dest.bank not in refs:
        raise Invalid('unexpected-ref-layout')
    _procedure_borrows(unit,target,edge,refs)


COLOR_USERS={'m_kojo_message_markcng_k11','m_kojo_message_com_k11_626_1','m_kojo_message_palamcng_c_k11'}


def color(unit,op,known):
    if (unit.name in COLOR_USERS and op.kind=='try-form' and
            op.value==Format(('M_KOJO_COLOR_K',Slot('NO',('TARGET',))))):
        paint=known.get('m_kojo_color_k11')
        if paint and paint.ops and not paint.method and not paint.issues and not paint.params:
            return paint.name


def _dish_names(new):
    # K63_WADAI:1 persists a previous dish name. Read that string, not
    # today's DISH_NAME. NAME_TR tries CSV_MAP before TASTE_MAP.
    from xml.etree import ElementTree as ET
    table={}
    for xml in ('tw_csv_chs','tw_taste_chs'):
        for p in ET.fromstring(_read(new, 'plugins/'+xml+'.xml')).findall('p'):
            key,value=p.findtext('k'),p.findtext('v')
            if value and key and not key.isspace():table.setdefault(key,value)
    table={k:v for k,v in table.items() if k!=v}
    # Private string initializers cannot contain an escape. Keep those
    # keys as expressions using Emuera's ordinary UNICODE builtin.
    escaped=''
    def literal(x):return '"'+x.replace('\\','" + UNICODE(92) + "').replace(';','" + UNICODE(59) + "')+'"'
    for k,x in list(table.items()):
        if re.search(r'[;\\\\]',k+x):
            escaped+=f'SIF ARGS == ({literal(k)})\n    RETURNF {literal(x)}\n'
            del table[k]
    def column(items):
        return ','.join('"'+x.replace('\\','\\\\')+'"' for x in items)
    # String equality is literal; FINDELEMENT on non-literal text treats
    # the user's dish as a pattern. Keep both columns private to this label.
    count=len(table)
    return (f'@DISH_LOOKUP(ARGS)\n#FUNCTIONS\n#LOCALSIZE 1\n#LOCALSSIZE 1\n'
            f'#DIMS KFA_KEYS,{count} = {column(table)}\n'
            f'#DIMS KFA_VALUES,{count} = {column(table.values())}\n'
            f'{escaped}FOR LOCAL,0,{count}\nSIF KFA_KEYS:LOCAL == ARGS\n    RETURNF KFA_VALUES:LOCAL\nNEXT\nRETURNF ARGS\n')


TASTE_KEYS=('辣','甜','芥末','酸')


def _taste(new,body):
    # All four actual calls have one literal key. A repeated slash or a
    # leading/trailing slash represents no ingredient. Translate only keys
    # whose image under TASTE_TR can equal one of the four compared values.
    from xml.etree import ElementTree as ET
    table={}
    for xml in ('tw_taste_chs','tw_csv_chs'):
        for p in ET.fromstring(_read(new, 'plugins/'+xml+'.xml')).findall('p'):
            if p.findtext('v'):table.setdefault(p.findtext('k'),p.findtext('v'))
    if any(table.get(k,k)!=k for k in TASTE_KEYS):raise Invalid('KFA taste keys')
    cases=''.join(f'CASE "{k}"\nKFA_TAGS:LOCAL = {v}\n' for k,v in table.items() if k!=v and v in TASTE_KEYS)
    return (body.split('SIF TASTE_MULTI_COUNT',1)[0]+
            '#DIMS DYNAMIC KFA_TAGS,1000\n#DIM DYNAMIC KFA_TASTE_COUNT\n#DIM DYNAMIC KFA_HITS\n'
            '#DIMS DYNAMIC KFA_SOURCE\nKFA_SOURCE \'= REPLACE(DISH_TASTE, "\\/+", "/")\nSPLIT KFA_SOURCE, "/", KFA_TAGS, KFA_TASTE_COUNT\nFOR LOCAL,0,MIN(1000,KFA_TASTE_COUNT)\n'
            'SELECTCASE KFA_TAGS:LOCAL\n'+cases+'ENDSELECT\nSIF KFA_TAGS:LOCAL == ARGS\n'
            '    KFA_HITS += 1\nNEXT\nRETURNF KFA_HITS >= 5\n')


def _fish(new):
    # The registration function is the sole static source of all columns.
    # Keep the consumer's conditional text and the draw inside the size call.
    script=_read(new,FISH).decode('utf-8-sig').replace('\r\n','\n')
    reg=_block(script,'QOL_FISH_DATA_REGISTER')
    data=re.findall(r'CALL QOL_FISH_DATA_SET\((\d+), "([^"]+)",\s*QOL_FISH_MODE_SIZE_MAX_RAND, (\d+), (\d+), [^\n]+\n[^\n]*?, (\d+),\s*"([^"\n]*)", (\d+), "([^"\n]*)"\)',reg)
    if len(data)!=39 or {int(r[0]) for r in data}!=set(range(1,41))-{21}:raise Invalid('KFA fish table')
    ports={}
    for name,col in [('FISH_NAME',1),('FISHING_SIZE',2),('QOL_FISH_GET_ITEM_ID',4),('QOL_FISH_GET_DESC',5),
                     ('QOL_FISH_GET_DESC_MODE',6),('QOL_FISH_GET_DESC_DIFF',7)]:
        text=col in (1,5,7)
        lines=[f'@{name}(ARG)', '#FUNCTIONS' if text else '#FUNCTION','SELECTCASE ARG']
        for row in data:
            val=f'"{row[col]}"' if text else row[col]
            if col==2:val=f'MAX(RAND:{row[2]}, {row[3]})'
            lines.extend(('CASE '+row[0],'RETURNF '+val))
        lines.extend(('ENDSELECT','RETURNF ""' if text else 'RETURNF 0'))
        ports[name]='\n'.join(lines)+'\n'
    ports['FISHING_EXPLANATION']=_block(script,'QOL_FISHING_EXPLANATION').replace('@QOL_FISHING_EXPLANATION','@FISHING_EXPLANATION')
    return ports


def _items(new):
    # The incoming CSV_MAP covers every populated 4.981 item, including
    # names where the legacy number still has a traditional spelling.
    from xml.etree import ElementTree as ET
    mapping={p.findtext('k'):p.findtext('v') for p in ET.fromstring(_read(new,'plugins/tw_csv_chs.xml')).findall('p')}
    items=_read(new,'CSV/Item.csv').decode('utf-8-sig')
    names={int(i):v.strip() for i,v in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',items)}
    if not names or any(not mapping.get(v) or '"' in mapping[v] for v in names.values()):
        raise Invalid('KFA item name map')
    # Table is private; do not change ITEMNAME or the shared shop inventory.
    values=','.join('"'+(mapping[names[i]] if i in names else '')+'"' for i in range(1200))
    return ('@ITEMNAME_TR(ARG)\n#FUNCTIONS\n#DIMS TRANSLATION,1200 = '+values+
            '\nSIF TRANSLATION:ARG != ""\n    RETURNF TRANSLATION:ARG\n'
            'PRINTFORML ※未能找到翻译，请保存日志报错\nRETURNF TRANSLATION:ARG\n')


def child_lookup(new, capacity):
    # Both editions store children in a ring; use the native bank length,
    # including its one-based final slot at an exact multiple of capacity.
    path='ERB/fromEN/QOL/Qol_MC_Child.ERB'
    body=_block(_read(new,path).decode('utf-8-sig'),'CHILD_NUMBER')
    if not capacity or body.count('MAXCHILD')!=3:
        raise Invalid('child-number-ring')
    return body.replace('MAXCHILD',str(capacity)).replace('CFLAG:CHARA:子供人数','CFLAG:CHARA:912')


def voice_service(text):
    # A forced mode jumps straight into a pool. It must not evaluate either
    # the 20% gate or the weighted draw which precedes that pool.
    parts={name:_block(text,name) for name in ('AEGI_LEVEL','AEGI_PATTERN','AEGI_F')}
    body=parts['AEGI_PATTERN']
    jump=body[body.index('SELECTCASE ARG:1'):body.index('ENDSELECT')+9]
    targets=re.findall(r'CASE (\d+)\s+GOTO (\w+)',jump)
    labels=list(re.finditer(r'(?m)^([ \t]*)\$(\w+pt)\b[^\n]*\n',body))
    if [k for k,_ in targets]!=list('12345') or [m[2] for m in labels]!=[key for _,key in targets]:
        raise Invalid('pattern dispatch table')
    arms=['SELECTCASE ARG:1']
    for (number,_),label in zip(targets,labels):
        first=label.end()
        end=body.index('ENDSELECT',first)+9
        if 'SELECTCASE LOCAL' not in body[first:end]:raise Invalid('pattern branch')
        arms.extend(['CASE '+number,body[first:end],'RETURNF LOCALS'])
    arms.append('ENDSELECT')
    body=re.sub(r'(?m)^[ \t]*\$[CVABM]pt\b[^\n]*','',body.replace(jump,'\n'.join(arms)))
    parts['AEGI_PATTERN']=body.replace(':自动喘息',':561')
    parts['AEGI_LEVEL']+='RETURNF 0\n'
    return parts


def auto_service(new,voice,base):
    # The mounted profile lacks both the DLC redispatcher and the custom
    # command dispatcher. Only ordinary SELECTCOM callers are eligible.
    commands=[]
    root='ERB/コマンド関連/COMF/'
    for path in (new/root).glob('COMF*.ERB'):
        if not re.match(r'COMF\d+',path.name):continue
        raw=_read(new,root+path.name)
        if 'BIT_オート喘ぎ禁止'.encode() not in raw:continue
        for n,body in re.findall(r'(?ims)^@COM(\d+)_TAGS\b(.*?)(?=^@|\Z)',raw.decode('utf-8-sig')):
            code=[l.partition(';')[0].strip() for l in body.splitlines() if l.partition(';')[0].strip()]
            if 'SETBIT LOCAL, BIT_オート喘ぎ禁止' not in code:continue
            if code[-1]!='RETURNF LOCAL' or any(l.startswith(('IF ','SIF ','ELSE','GOTO ')) for l in code):
                raise Invalid('conditional tag')
            commands.append(int(n))
    if not commands:raise Invalid('missing tag set')
    core=_block(voice,'AUTO_AEGI')
    header,_,rest=core.partition('SIF Setting_FLAG:逆推口上找补 && 自动喘息阻碍')
    if not rest or 'SIF AUTO_AEGI_BLOCKED_ADD_CUSTOM()' not in rest:raise Invalid('auto gates')
    core=(header+rest[rest.index('SIF !SHIRAHU(ARG)'):rest.index('SIF COM_TAGS_CHECK(')]
          +'SIF GROUPMATCH(SELECTCOM,'+','.join(map(str,sorted(commands)))+')\nRETURN 0\n'
          +rest[rest.index('喘ぎ强度 = AEGI_LEVEL(ARG)'):])
    core=core.replace('CALL HPH_PRINT,','CALL KFA_HPH_PRINT,').replace('!SHIRAHU(ARG)','!AUTO_AWAKE(ARG)')
    core=core.replace('CFLAG:ARG:诶嘿嘿','CFLAG:ARG:317')
    awake=_block(base,'SHIRAHU').replace('@SHIRAHU','@AUTO_AWAKE').replace('FLAG:時間停止 ','FLAG:70 ')
    return {'AUTO_AWAKE':awake+'RETURNF 0\n','AUTO_AEGI':core}


def talent_service(new,source):
    # GET_TALENTNAME's default mode: immutable numeric CASE pairs and the
    # translated binary fallback. Do not expose lists or computed branches.
    from xml.etree import ElementTree as ET
    body=_block(source,'GET_TALENTNAME')
    table={node.findtext('k'):node.findtext('v') for node in
           ET.fromstring(_read(new,'plugins/tw_csv_chs.xml')).findall('p')}
    choices={}
    enum=set()
    for key,block in re.findall(r'(?ms)^\tCASE ([\d, ]+)[^\n]*\n(.*?)(?=^\tCASE|^ENDSELECT)',body):
        enum.update(int(i) for i in key.split(','))
        cells=[s.split(';')[0].strip() for s in block.splitlines() if s.split(';')[0].strip()]
        if not key.isdecimal() or len(cells)!=2:continue
        pair=dict(re.findall(r'^(L_TVALUE|L_TNAME)\s*=\s*(.*)$','\n'.join(cells),re.M))
        if len(pair)!=2:continue
        numbers=pair['L_TVALUE'].split('%ARG_SW%')
        labels=pair['L_TNAME'].split('%ARG_SW%')
        if (len(labels)!=len(numbers) or any(not re.fullmatch(r'-?\d+',i) for i in numbers)
                or any(re.search(r'[%{}"\\]',v) for v in labels)):continue
        choices[int(key)]=list(zip(numbers,labels))
    rows=['@GET_TALENTNAME(ARG,ARG:1)','#FUNCTIONS','SELECTCASE ARG']
    for key,pairs in sorted(choices.items()):
        rows+=['CASE '+str(key),'SELECTCASE ARG:1']
        for number,label in pairs:rows+=['CASE '+number,'RETURNF "'+label+'"']
        rows.append('ENDSELECT')
    for number,key in re.findall(r'(?m)^(\d+),([^,;\n\r]+)',_read(new,'CSV/Talent.csv').decode('utf-8-sig')):
        label=table.get(key.strip())
        if int(number) in enum or not label or re.search(r'["\\\r\n]',label):continue
        if int(number) in choices:raise Invalid('duplicate talent id')
        choices[int(number)]=None
        rows+=['CASE '+number,'SIF ARG:1','RETURNF "'+label+'"']
    return '\n'.join(rows+['ENDSELECT','RETURNF ""','']),frozenset(choices)


def mark_body(source):
    if 'HTMLFONT("❤" * L_COUNT' not in source or 'HTMLFONT("///" * L_COUNT' not in source:
        raise Invalid('mark-source')
    return '''@MARK(ARG)
#DIMS DYNAMIC ORIGINAL_FONT
ORIGINAL_FONT '= GETFONT()
LOCAL = GETCOLOR()
SETCOLOR C_H_PINK
IF ARG
    SIF CHKFONT("Times New Roman")
        SETFONT "Times New Roman"
    PRINT ❤
ELSE
    SIF CHKFONT("MS Gothic")
        SETFONT "MS Gothic"
    PRINT ///
ENDIF
SETFONT ORIGINAL_FONT
SETCOLOR LOCAL
'''


def _special(key, body, scripts):
    if key == 'QUAKE':
        # REPEAT consumes COUNT and evaluates the bound once. FOR uses the
        # same counter here; the inner loop cannot change L_LINES.
        if body.count('REPEAT L_LINES')!=1 or body.count('REND')!=1:
            raise Invalid('quake-loop')
        return body.replace('REPEAT L_LINES','FOR COUNT, 0, L_LINES').replace('REND','NEXT')
    if key == 'HPH_PRINT':
        # Same rendering primitives as PRINT_STR. Form D/W/L flags are
        # preserved; string operands are already evaluated once by the caller.
        body = body.replace('CALL SHYMARK','CALL KFA_MARK(0)').replace('CALL HEARTMARK','CALL KFA_MARK(1)')
        body = body.replace('JUMP PRINT_STR','JUMP KFA_PRINT_STR')
        return re.sub(r'(?im)^([ \t]*)PRINTS(D?[WL]?)\s+@"(%\w+%)"',r'\1PRINTFORM\2 \3',body)
    if key=='IN_ROOM_MEMBER':
        # Only the TALENT selector (max, skill 105) is used here. Preserve
        # both the first-match rule and the random tie breaker.
        head=body.split('SELECTCASE ARGS:1')[0]
        branch=body.split('CASE INROOM_TALENT')[1].split('CASE INROOM_RAND')[0]
        return head+branch.replace('INROOM_MAX','"MAX"').replace('INROOM_MIN','"MIN"').replace('IF LOCAL:3++ == 0','LOCAL:3 += 1\nIF LOCAL:3 == 1')
    if key in ('ALCOHOL_FACE','TOKANJIS','EHOU_DIRECTION'):return body+'RETURNF ""\n'
    if key in ('GET_CN_WORD_COLOR','GET_GIFTDATA','SPOIL_ENHANCEMENT','REJECT_CHECK'):return body+'RETURNF 0\n'
    if key in ('上半身内衣チェック','下半身内衣チェック'):
        return body.replace('内衣确认','内衣確認')+'RETURNF 0\n'
    if key=='SPECIAL_VERBS':return body+'RETURNF ""\n'
    if key=='PARSE':
        # Callers supply a single unseparated CJK word. PARSE's English
        # pronoun tests all miss; the conjugation and RESULT restoration stay.
        return (body[:body.index(';ATW: if ARG:2')] +
                body[body.index('IF SPECIAL_VERBS(ARGS)'):body.index('ELSEIF WORD_COUNT == 2')].rsplit('ENDIF',1)[0]
                .replace('CONJUGATOR(@"%ARGS%:s",1)','VERBT_SIMPLE(ARGS,1)')+
                'RESULT = STORED_RESULT\nRETURNF ARGS\n')
    if key=='PRINT_STR':
        return body.replace('CALL SHYMARK','CALL KFA_MARK(0)').replace('CALL HEARTMARK','CALL KFA_MARK(1)')
    if key=='CALC_ABL_DEMAND':
        return body.replace('DEFAULT_ABL_UP_RAIT','100').replace('ABL_UP_RAIT:', 'KFA_RATE:')
    if key=='JUEL_UP_SPECIAL_ORDERED':
        # Sole call uses 習得(13), 技巧(12) and normal output. No C/V/A/B/M
        # sensitivity modifier is taken for ABL 12. Keep the live demand.
        before=body[:body.index('UP_ABL = GETNUM')]
        return (before+'UP_ABL = 12\nUP_JL = 13\nLOCAL = JUEL_DEMAND_12(PATTERN,UP_JL,ARG)\n'
                'SIF LOCAL >= 0\n    LOCAL = CALC_ABL_DEMAND(UP_ABL,LOCAL)\n'
                + body[body.index('上升量 = MAX'):body.index('IF OutputMode == 1')]
                + body.split('ELSEIF OUTPUTMODE == 0',1)[1].split('ENDIF',1)[0].replace('%PALAM_TR(PALAMNAME:UP_JL)%','习得'))
    if key in ('CEVENT','SET_CEVENT'):
        body=body.replace('cEvent:ARG:0','KFA_LOG:ARG:0')
        return body+('RETURNF 0\n' if key=='SET_CEVENT' else '')
    if key=='TITLES':return body.replace('[[帕露西]]','60')
    if key=='TNAME':
        body=body.replace('CUSTOM_TITLE:ARG:CT_TITLES','KFA_TITLE:ARG:0').replace('CUSTOM_TITLE:ARG:CT_EXCLUDED_THE','KFA_TITLE:ARG:1')
        body=body.replace('CSTR:ARG:モブ子種族','CSTR:ARG:20')
        return re.sub(r'(?ms)^\{\n(.*?)^\}',lambda m:''.join(l.strip() for l in m[1].splitlines()),body)

    if key in ('RANDLIPS_CN','MOAN_CN'):
        ins=_insert(_block(scripts[LIB],'RANDLIPS_NAMEHEART_INSERT'))
        return _voice(key,body,ins)
    if key=='PRINT_DIALOGUE':return _dialogue(body)
    if key=='MATCH_SPLIT':return body+'RETURNF ""\n'
    if key=='RANDKISS_CN':return body+'RETURNF ""\n'
    if key=='RESOLVE_KOJO_COLOR':
        # K63 always calls IMG_TALK with five args; CUSTOM_C is empty.
        body=body[:body.index('IF CUSTOM_C !=')]+'IF CID > 0'+body.split('ELSEIF CID > 0',1)[1]
        return body
    if key=='NAME_MOON':return body.replace('NAME_MOON =','MOON_TABLE =').replace('NAME_MOON:MOON','MOON_TABLE:MOON')
    if key=='MOON_WATCH':return body+'RETURNF 0\n'
    if key=='IS_DRUNK':return body+'RETURNF 0\n'
    if key=='GET_BUSTSIZE':return body.replace('TALENT:ARG:胸围','TALENT:ARG:105')
    if key=='IFRAND':
        body=body.replace('VARSIZE("CONDITION")','20').replace('VARSIZE("RANDARRAY")','10000')
        return body
    if key=='TRIPLEDOT':return body.replace('PRINTSDL L_STR','PRINTFORMDL %L_STR%')
    return body


def compatible(row, u, before=None):
    if row['actor'] not in ACTORS or not u.ops or u.issues or row['kind']=='resolver':
        return False
    if any(isinstance(p,PrivateRef) for p in u.private) or any(p.default is None for p in u.params):
        return False
    if before is None:
        return row['kind']=='event' and not u.method and all(p.dest.bank in ('ARG','ARGS') for p in u.params)
    # The local arrays and private cells are owned by this label; changed
    # parameters must preserve every position of the installed call ABI.
    if bool(before.method)!=bool(u.method) or before.returns!=u.returns:
        return False
    if u.params==before.params:return True
    if u.name in ('k30_diary_place','k30_pre_org_mes_a'):
        return len(u.params)==2 and before.params==u.params[:1] and u.params[1].default==0
    return False


def _fc(unit):
    for op in (*unit.ops,*unit.prefix_calls):
        yield from calls(op.value)


def _modes(u, talent_numbers):
    for edge in _fc(u):
        if edge.name=='kfa_aegi_f' and edge.args:return False
        if edge.name=='kfa_get_talentname' and (len(edge.args)!=2 or type(edge.args[0]) is not int
                or edge.args[0] not in talent_numbers):return False
        if edge.name=='kfa_split_m':
            # Sampling without replacement requires enough distinct entries.
            if len(edge.args)!=3:return False
            pool,sep,count=edge.args
            if not isinstance(pool,Literal) or type(count) is not int:return False
            if not 0<=count<=min(100,len(set(pool.text.split(':'))-{''})):return False
        if edge.name=='kfa_mail_order_description':return False
        if edge.name=='kfa_taste_reaction' and edge.args not in tuple((Literal(x),) for x in TASTE_KEYS):return False
        if edge.name=='kfa_in_room_member' and (len(edge.args)!=4 or edge.args[0]!=Literal('MAX') or edge.args[2:]!=(Literal('TALENT'),105)):return False
        if edge.name=='kfa_doll' and u.name!='k75_poison_xxx':return False
        if edge.name=='kfa_parse' and not (len(edge.args)==1 and isinstance(edge.args[0],Literal)
                and re.fullmatch(r'[一-鿿]+',edge.args[0].text)):return False
        if edge.name=='kfa_juel_up_special_ordered' and edge.args!=(51,Literal('習得'),Literal('技巧'),200):return False
        if edge.name=='kfa_event_设置暂时变更套装' and edge.args!=(94,):return False
        if edge.name=='kfa_set_abl_and_xp' and edge.args!=(51,43,3):return False
        if edge.name=='kfa_addexpordered' and (len(edge.args)!=3 or edge.args[0] not in tuple(map(Literal,EXP_KEYS))):return False
        if edge.name=='kfa_img_talk':
            if u.name!='k63_print_img' or len(edge.args)!=5 or edge.args[2:4]!=(63,1):return False
        if edge.name=='kfa_resolve_kojo_color':return False
        if edge.name=='kfa_print_dialogue':
            if len(edge.args) not in (1,2) or (len(edge.args)==2 and edge.args[1] not in (None,Literal('w'),Literal(''))):return False
        elif edge.name=='kfa_randlips_cn':
            if edge.args and edge.args[0] not in (None,0,1,2,3,Expr('-', (1,))):return False
        elif edge.name=='kfa_moan_cn':
            # Full count and flags are runtime expressions in 4.981. Only
            # the mode and capitalization choices were specialized.
            mode,cap=(edge.args+(None,None))[:2]
            try: modes=_possible(mode) if mode is not None else {'l'}
            except ValueError:return False
            if cap not in (None,0,1,2,3,4,5):return False
            if any(set(m.split(':'))-{'','l','light','m','mild','h','heavy','r','rand'} for m in modes):return False
    return True


class Adapter:
    def __init__(self, new, scope, package, index, ports, fairies):
        self.new = new
        self.raw = b''
        self.units = {}
        self.group = ()
        self.errors = {}
        self.constants = {}
        self.enabled=any(r['actor'] in ACTORS for r in index.values())
        self.active = set()
        self.event_writers={}
        self.tests={}
        local_methods={'day_to_date','is_standing_sex','充填率','shirahu','has_penis','has_any_companion','get_any_companion','is_child','is_nonhuman',
                       'split_check','split_single','split_g','is_male','cond_str','fsyn_cn','capitalize','uncapitalize','slur','breakeng'}
        self.shared = {k:u.returns=='str' for k,u in ports.items() if u.method and k in local_methods}
        self.fairies=fairies
        self.wife=set()
        self.vectors={}
        self.family_slots=False
        self.talent_numbers=frozenset()
        if not self.enabled:return
        self.wife_installed=scope.has_shared('KJI_WIFE')
        self.numbers={}
        self.food={}
        for header in (DIM,'ERB/DIM_als.ERH','ERB/MOVEMENTS/物件関連/PLACE_ERH.ERH','ERB/MOVEMENTS/物件関連/PLACE_ERH_als.ERH','ERB/Headers/AutoConst_DISH.ERH'):
            data=_read(new,header).decode('utf-8-sig')
            for k,v in re.findall(r'(?m)^#DIM CONST (\S+)\s*=\s*([0-9]+)(?=\s|;|$)',data):
                if k.startswith('DISH_'):self.food[k]=v
                elif k.startswith('P') or 0<=int(v)<=1100:self.numbers[k]=int(v)
        data=_read(new,DIM).decode('utf-8-sig')
        self.places=set(re.findall(r'(?m)^#DIM CONST (\S+)\s*=\s*([0-9]+)\b',data))
        self.places={key for key,val in self.places if 10<=int(val)<=1100 and int(val)%10==0}
        from . import kojo_phrase, kojo_kitchen
        self.tastes={k:kojo_kitchen._LEGACY.get(v,v) for k,v in kojo_phrase._tags(new,'TASTE',package).items()}
        types=_read(new,kojo_kitchen._TYPE).decode('utf-8-sig')
        self.tastes.update({k:kojo_kitchen._LEGACY.get(v,v) for k,v in re.findall(r'(?m)^#DIMS CONST (DISHTYPE_\w+) = "(\w+)"',types)})
        self.dates=kojo_phrase._calendar(new,new,package)  # use festival predicates only, not GET_MONTH
        self.months=kojo_phrase._tags(new,'MONTH',package)
        self.rename_numbers = {'FLAG:获得胖次种数':'FLAG:700','[[ぬえ]]':'41','神社縁側':'40','場所_天の声':'場所_天之声','ラブホ':'950','INROOM_TALENT':'"TALENT"','WEATHER_EX_台风':'"台风"',
            '[[パチュリー]]':'54','[[ルーミア]]':'12','POSE_DOGGYSTYLE':'2','TCVAR:イきそう':'TCVAR:107','FLAG:おみくじ契約':'FLAG:76','TEQUIP:焦らしモード':'TEQUIP:80','[[にとり]]':'51','TCVAR:30:百合经验':'TCVAR:30:451','OPR_单挑负':'"タイマン：負け"','OPR_左':'"左"','MAXCHILD':'100',
            '套装范围 + [[灵梦]]':'400 + 1', ' 太陽の畑,':' 470,','連れ込み宿':'260','森の入り口':'510','古木の大樹':'530',
            'MAP湖':'3','MAP神社':'0','ITEM:保温壶':'ITEM:35','ITEM:鬼杀酒':'ITEM:53','CFLAG:ダメ出し':'CFLAG:17',
            'TCVAR:30:Ａ絶頂経験':'TCVAR:30:408','TCVAR:MASTER:百合经验':'TCVAR:MASTER:451',
            '汚れ_精液':'4','ABL_教养':'43','[[巫女装束]]':'94','ALCOHOL_醉酒':'"醉酒"','ALCOHOL_不省人事':'"不省人事"','INROOM_MAX':'"MAX"','MOON_中秋名月':'"十五夜 -中秋的名月-"'}
        self.rename_numbers.update({k:'"'+v+'"' for k,v in re.findall(r'(?m)^#DIMS CONST (OPR_(?:大混战|团队战)\w+) = "([^"]+)"',data)})
        scripts = {p:_read(new,p).decode('utf-8-sig').replace('\r\n','\n') for p in PUBLIC}
        # This function continues after an internal disabled section.
        scripts[LEX]=re.sub(r'(?ms)^\[SKIPSTART\].*?^\[SKIPEND\]', '',scripts[LEX])
        blocks = {key:_block(scripts[p],key) for p,names in PUBLIC.items() for key in names.split()}
        # Library-only labels are lowered and referenced through typed calls.
        # Do not enroll these in the text rewriting regex for author code.
        protocol = {key:_block(scripts[BASE],key) for key in (
            'MASTER_IS_VIRGIN','IS_MALE','IS_FEMALE','IS_FUTA','IS_VIRGIN',
            'EXPOSURE_CHARA_IS_SHY','SPLIT_M')}
        effects=scripts['ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB']
        clothes=scripts['ERB/衣服/CLOTHES.ERB']
        protocol['下半身内衣チェック']=_special('下半身内衣チェック',_block(clothes,'下半身内衣チェック'),scripts)
        protocol['QUAKE']=_special('QUAKE',_block(effects,'QUAKE'),scripts)
        protocol['GET_TALENTNAME'],self.talent_numbers=talent_service(new,scripts['ERB/ステータス表示関連/PRINT_TALENTNAME.ERB'])
        voice=_read(new,'ERB/口上・メッセージ関連/AUTO_AEGI.ERB').decode('utf-8-sig')
        protocol.update(voice_service(voice))
        if not any(scope.has_shared(k) for k in ('自动喘息阻碍','ADD_SELECTCUSTOMCOM')):
            protocol.update(auto_service(new,voice,scripts[BASE]))
        protocol['TEXTR']=_block(scripts[BASE],'TEXTR')
        protocol['BL']=_block(scripts['ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'],'BL')
        tool='ERB/魔改内容/DokuToolLib/DOKU_MINI_TOOL.ERB'
        protocol['DOKU_KM_RENEW_TARGET']=_block(_read(new,tool).decode('utf-8-sig'),'DOKU_KM_RENEW_TARGET')
        # Installed profile has no magic DLC. Use the current selection and
        # item slots from the 4.981 predicate, not the legacy TARGET override.
        if not scope.has_shared('MAGIC_DLC'):
            pred=_block(_read(new,PREG).decode('utf-8-sig').replace('\r\n','\n'),'妊娠可否')
            pred=re.sub(r'(?m)^\s*SIF TCVAR:ARG:避孕魔法 && MAGIC_DLC\n\s*RETURNF 0\n','\n',pred)
            pred=pred.replace('口服避孕药','口服避孕薬').replace('儿童人数','兒童人数')
            for tag,expr in [('人形','TALENT:ARG:人形'),('幽霊','TALENT:ARG:幽霊'),('蓬莱人','(TALENT:ARG:追加種族 == 4)')]:
                pred=pred.replace(f'CHECK_CHARA(ARG, "{tag}")',expr)
            blocks['妊娠可否']=pred
        blocks.update(_fish(new))
        # UPDATE_SET_PREGNANCY_COUNTERS recovers older records by distinct
        # nonzero birthdays, not by EXP or the number of children. Keep the
        # real inner loop and use the visible slots of the installed banks.
        family_banks=('CHILDNAME','CHILD_BIRTHDAY','CHILD_LOVE','CHILD_SEX','CHILD_AREA','CHILD_BIRTHDATE','CHILD_WEATHER')
        self.family_slots=all(name in scope.shared and scope.shared[name].size==11 for name in family_banks)
        if self.family_slots:
            protocol['CHILD_NUMBER']=child_lookup(new,scope.shared['CHILDNAME'].size-1)
            count=_block(_read(new,COUNTERS).decode('utf-8-sig'),'BIRTH_EVENT_COUNT')
            blocks['BIRTH_EVENT_COUNT']=count.replace('MAXCHILD','10')
        # COM300 already guards the map with GET_MAPID == MAP神社.
        shrine=_block(_read(new,SHRINE).decode('utf-8-sig'),'MAP_AREASELECT_0')
        blocks['SHRINE']=re.sub(r'P\d+[\w·]+',lambda m:str(self.numbers.get(m[0],m[0])),shrine).replace(
            '@MAP_AREASELECT_0(ARG)','@SHRINE(ARG)\n').replace('#FUNCTION','#FUNCTION\nSIF !ARG\n    ARG = CFLAG:MASTER:現在位置')+'RETURNF 0\n'
        # Same inline non-newline rendering as the other finish lane. The
        # two markup instructions take no operands in PRINT_STR. Do not narrow
        # its input grammar (tokens may also come from run-time names).
        blocks['MARK']=mark_body(scripts[PRINT])
        blocks['HPH_PRINT']=_block(scripts[PRINT],'HPH_PRINT')
        blocks['EXPENSIVE']='''@EXPENSIVE(ARG)
#FUNCTION
IF ITEMPRICE:ARG >= 30000
    RETURNF 1
ENDIF
RETURNF 0
'''
        # The array is local, its immutable release initializer is the whole
        # domain. The caller still executes the shuffle and exclusions first.
        self.checks=()
        flavor=index.get('k30_flavor_mes_v')
        if flavor:
            page=_block(_read(new,flavor['path']).decode('utf-8-sig'),flavor['name'])
            values=re.search(r'(?m)^#DIM CHECK = ([0-9, ]+)',page)
            if values and not re.search(r'(?mi)^\s*(?:VARSET CHECK|CHECK:)',page):
                self.checks=tuple(map(int,values[1].split(',')))
                blocks['ABLE']='@ABLE(ARG)\nSELECTCASE ARG\n'+''.join(
                    f'CASE {i}\nCALL COM_ABLE{i}\n' for i in self.checks)+'CASEELSE\nTHROW KFA invalid position\nENDSELECT\nRETURN RESULT\n'
        self.characters={key.strip():num for num,key in re.findall(r'(?m)^([0-9]+)\s*,([^;\n,]+)',_read(new,'CSV/_Rename.csv').decode('utf-8-sig')) if int(num)<200}
        item=_block(_read(new,'ERB/アイテム解説.ERB').decode('utf-8-sig'),'ITEM_EXPLANATION')
        item=re.sub(r'\[\[(\w+)\]\]',lambda m:self.characters.get(m[1],m[0]),item)
        blocks['ITEM_EXPLANATION']=item.replace('ITEM:酿造许可证','ITEM:988')
        # The only fallback call has FROM_ITEM_EXPLANATION=1: never recurse.
        mail=_block(scripts['ERB/fromEN/_TR Lib.ERB'],'MAIL_ORDER_DESCRIPTION')
        blocks['MAIL_ORDER_DESCRIPTION']=mail.split('IF !FROM_ITEM_EXPLANATION')[0]+'RETURNF ""\n'
        blocks['THICKNESS']=_thickness(new)
        # Use a complete renderer for STR modes without altering old callers.
        blocks['SPEAK']=_block(scripts[PRINT],'CHARA_TEXT').replace('@CHARA_TEXT','@SPEAK')
        blocks['PRINT_SPECIAL']=_block(scripts[PRINT],'PRINT_SPECIAL')
        # Keep the 4.981 pair private. The installed K17_GET_DOLL is an
        # independent changed entry and must not be captured by this book.
        dolls=_read(new,DOLLS).decode('utf-8-sig').replace('K17C_CF_人形台词表示设定','K17C_CF_人形台詞表示設定')
        blocks['DOLL']=_block(dolls,'K17_人形台词').replace('@K17_人形台词','@DOLL').replace('K17_GET_DOLL(', 'KFA_FIND_DOLL(')
        blocks['FIND_DOLL']=_block(dolls,'K17_GET_DOLL').replace('@K17_GET_DOLL','@FIND_DOLL')
        self.no_morelover=not scope.has_shared('MORELOVER') and scope.constant('MORELOVER') is None
        blocks['TASTE_REACTION']=_taste(new,blocks['TASTE_REACTION'])
        blocks['ITEMNAME_TR']=_items(new)
        if '草の根と雑談' in index:blocks['DISH_LOOKUP']=_dish_names(new)
        blocks['ADDEXPORDERED']=_experience(new)
        blocks['EVENT_设置暂时变更套装']=_dress(new,blocks['EVENT_设置暂时变更套装'])
        part=_block(scripts[MISC],'SET_ABL_AND_XP_PART')
        blocks['SET_ABL_AND_XP']=part[:part.index('SELECTCASE ABL_ID')].replace('@SET_ABL_AND_XP_PART','@SET_ABL_AND_XP')+part.split('CASE ABL_教养',1)[1].split('CASE ABL_料理技能',1)[0]+'ABL:CHARA:ABL_ID = ABL_LEVEL\n'
        # Only literal noun calls (no verb flags); preserve the optional
        # actor and nested unqualified calls, both SPLIT_G draws and choices.
        words=_block(scripts[SYN],'FSYN_CN')
        cases=words[words.index('CASE "飞机杯"'):words.index('CASE "胸部_describe"')]
        blocks['NOUN']=words[:words.index('CASE "融化"')].replace('@FSYN_CN','@NOUN')+cases+'ENDSELECT\nRETURNF SPLIT_G(strPool)\n'
        # Read-only REF. Both 30 callers pass the first three LOCALS;
        # no string can be changed by the renderer. Retain waits and REDRAW.
        printer=_block(scripts[BASE],'PRINT_GROUP')
        blocks['TRIO']=printer.replace('@PRINT_GROUP(COMMENT,', '@TRIO(COMMENT:0, COMMENT:1, COMMENT:2,').replace('#DIMS REF COMMENT ', '#DIMS DYNAMIC COMMENT,3 ')
        # Long IFRAND conditions contain only comparisons of built-in slots.
        # Split the pure predicates, keeping all method calls in their exact
        # positions. The operation and RAND ordering of IFRAND itself is unchanged.
        long=index.get('m_kojo_message_com_k11_65_1')
        if long:
            page=_block(_read(new,long['path']).decode('utf-8-sig'),long['name'])
            for tag,cond in re.findall(r'"(D[0-9]+)", ([^,\n]+)(?=, "D[0-9]+")',page):
                if '||' not in cond or not re.fullmatch(r'(?:(?:PALAM|PALAMLV|NOWEX|TEQUIP|TCVAR|ABL):[\w:]+|[ 0-9<>=!()&|])+',cond):continue
                label='CHECK_'+tag
                if label in blocks:continue
                blocks[label]='@'+label+'()\n#FUNCTION\nRETURNF '+cond+'\n'
                self.tests[cond]='KFA_'+label+'()'
        blocks['POISON_GAIN'] = _root()
        # Non-DLC receiver. The original master calls only use BASE 0/1/6
        # with notices off. Keep the new maximum and current-value clamps.
        counter=index.get('k75_poison_counter')
        if counter and not scope.has_shared('MAGIC_DLC'):
            page=_read(new,counter['path']).decode('utf-8-sig')
            poison=_block(page,'K75_POISON_MAIN')
            if poison:
                for name,slot in [('体力',0),('気力',1),('精力',6)]:
                    poison=poison.replace('BASE_'+name,str(slot))
                buff=_block(scripts[BASE],'BUFF_BASE')
                base=buff.split('IF !MAGIC_DLC',1)
                live=[l.strip() for l in poison.splitlines() if l.strip().startswith('CALL BUFF_BASE(')]
                if len(base)==2 and len(live)==3 and all(l.endswith(', 0)') for l in live):
                    blocks['POISON_MAIN']=poison.replace('@K75_POISON_MAIN','@POISON_MAIN').replace('CALL BUFF_BASE(', 'CALL KFA_BUFF(')
                    blocks['BUFF']=base[0].replace('@BUFF_BASE','@BUFF')+base[1].split('SIF メッセージ',1)[0].replace('BASE_酒气','15')+'\n'
        if counter and 'POISON_MAIN' not in blocks:
            raise Invalid('missing non-DLC poison path')
        effect=index.get('k30_search_effect')
        self.effect=_block(_read(new,effect['path']).decode('utf-8-sig'),'K30_SEARCH_EFFECT') if effect else ''
        row=index.get('k30_diary_place')
        if row:
            page=_block(_read(new,row['path']).decode('utf-8-sig'),'K30_DIARY_PLACE')
            blocks['PLACE']=_diary(new,page)
        # Discover a read-only constant vector from the *calling* book rather
        # than reusing another edition's list. The delegated return must be
        # the first instruction; only declarations and comments can precede it.
        for row in index.values():
            if row['kind']!='auxiliary' or not row['name'].casefold().endswith('_find_around'):
                continue
            lines=_read(new,row['path']).decode('utf-8-sig').splitlines()[row['line']-1:row['end']]
            code=[l.split(';')[0].strip() for l in lines if l.split(';')[0].strip()]
            first=next((l for l in code[1:] if not l.startswith('#')), '')
            m=re.fullmatch(r'RETURNF FIND_AROUND\((\w+)(, ARG)?\)',first)
            if not m:continue
            init=[v for l in code if (v:=re.fullmatch(r'#DIM '+re.escape(m[1])+r'(?:,\s*(\d+))?\s*=\s*([\d, ]+)',l))]
            if len(init)!=1:continue
            values=[int(v.strip()) for v in init[0][2].split(',')]
            if init[0][1] and int(init[0][1])!=len(values):continue
            tag=str(row['actor'])
            label='NEAR_'+tag
            body=_nearby(scripts[MISC],tag,','.join(map(str,values)))
            if not body or blocks.setdefault(label,body)!=body:raise Invalid('conflicting reference vectors')
            self.vectors[row['path'],row['line']]=(first,'RETURNF KFA_'+label+('(ARG)' if m[2] else '()'))
        # Calls with direct argument commas are procedures, not methods.
        self.procedures=re.compile(r'(?im)^(\s*CALL[ \t]+)('+'|'.join(k for k,b in blocks.items() if b and '#FUNCTION' not in b)+r')(?=\s*,)')
        self.rename = re.compile(r'(?<![\w])('+'|'.join(key for key in blocks if blocks[key] and key not in ('NOUN','BUFF','PLACE','POISON_MAIN','POISON_GAIN','FIND_DOLL','DOLL','MARK','ABLE','SPEAK','THICKNESS','EXPENSIVE','TRIO'))+r')(?=[ \t]*\(|[ \t]*$)',re.I|re.M)
        payload = []
        for key,body in blocks.items():
            if not body:
                continue
            if package.labels['kfa_'+key.lower()] or package.declarations['KFA_'+key]:
                raise Invalid('duplicate KFA port')
            body = re.sub('(?i)^@'+key+r'\b','@KFA_'+key,_special(key,body,scripts),count=1)
            body = body.replace(' = - 1',' = -1')
            body = self.rename.sub(lambda m:'KFA_'+m[1].upper(),body)
            for text,number in [('素面',0),('ほろ酔い',1),('酔いどれ',2),('ぐでぐで',3)]:
                body = body.replace('酒気_'+text,str(number))
            body = self.procedures.sub(lambda m:m[1]+'KFA_'+m[2].upper(),body)
            payload.append(body)
        extra_names = sorted(set(protocol) | {'IS_DOUTEI'})
        for key,body in protocol.items():
            if not body or package.labels['kfa_'+key.lower()] or package.declarations['KFA_'+key]:
                raise Invalid('additional provider: '+key)
            body = re.sub(r'(?i)^@'+key+r'\b','@KFA_'+key,body,count=1)
            body = re.sub(r'\b('+'|'.join(extra_names)+r')(?=\()',r'KFA_\1',body)
            payload.append(body)
        self.raw = ('\n'.join(payload)+'\n').encode()
        local = rel._extend(self.scope(scope, None),_fields(_declaration(EVENTS | {'kfa_tname','kfa_calc_abl_demand'}),0))
        self.group=tuple(lower(self.raw,author=False,aliases={},symbols=local))
        for u in self.group:
            if u.issues:
                x=u.issues[0];self.errors[u.name]=(x.code,self.raw.decode().splitlines()[x.at.line-1][:90])
            elif u.ops and u.name.startswith('kfa_'):
                self.units[u.name] = u

    def scope(self, scope, row):
        if not self.enabled or row and row['actor'] not in ACTORS:
            if self.enabled and row and any(path.rpartition('/')[0]==row['path'].rpartition('/')[0] for path,_ in self.vectors):
                return replace(scope,methods=frozenset(scope.methods)|{k for k in self.units if k.startswith('kfa_near_')})
            return scope
        methods = {m[1].casefold():'#FUNCTIONS' in m[0] for m in re.finditer(r'(?ms)^@(KFA_\w+).*?(?=^@|\Z)',self.raw.decode()) if '#FUNCTION' in m[0]}
        view = replace(scope, methods=frozenset(scope.methods)|methods.keys()|self.shared.keys(),
                       text_methods=scope.text_methods|{k for k,v in methods.items() if v}|{k for k,v in self.shared.items() if v})
        if not row:return view
        if row['actor']==51:view=rel._extend(view,_fields(_declaration(NEAR),0))
        if self.family_slots and row['actor'] in (30,42):
            view=rel._extend(view,_fields(_declaration(FAMILY if row['actor']==30 else {BORN}),0))
        if self.fairies and row['actor'] in (30,11) and not view.has_shared('KJI_WIFE'):
            from . import kojo_relations,kojo_fairies
            view=kojo_relations._extend(view,kojo_fairies.fields(self.fairies[1],0))
        view=replace(view, constants=view.constants.copy(),constant_keys=view.constant_keys.copy(),reserved=view.reserved.copy())
        from .symbols import Definition
        if row['author'] not in BOOK_DIM:return view
        path='/'.join(row['path'].split('/')[:5])+'/'+BOOK_DIM[row['author']]
        if path not in self.constants:
            self.constants[path]=_read(self.new,path).decode('utf-8-sig')
        for i,line in enumerate(self.constants[path].splitlines(),1):
            m=re.match(r'^#DIM\s+CONST\s+(\w+)\s*=\s*(\d+)\s*(?:;.*)?$',line,re.I)
            if m and view.constant(m[1]) is None and not view.has_shared(m[1]):
                view.constants[m[1]]=Definition(path,i,int(m[2]));view.constant_keys[m[1].upper()]=m[1];view.reserved.add(m[1].upper())
        return view

    def rewrite(self, raw, requests, retained):
        self.source_lines = {}
        vector_rows = [r for r in requests if (r['path'], r['line']) in self.vectors]
        if vector_rows:
            lines=raw.decode('utf8').split('\n')
            for r in vector_rows:
                if r['name'].casefold() in retained:continue
                before,after=self.vectors[r['path'],r['line']]
                for i in range(r['line'],r['end']):
                    if lines[i].partition(';')[0].strip()==before:
                        lines[i]=lines[i].replace(before,after,1)
                        break
            raw='\n'.join(lines).encode()
        if not self.enabled or not requests or requests[0]['actor'] not in ACTORS:
            return raw
        lines=raw.decode('utf8').split('\n')
        for row in requests:
            key=row['name'].casefold()
            if key in retained or row['kind']=='resolver' or row['actor'] not in ACTORS:
                continue
            start,end=row['line']-1,row['end']
            text='\n'.join(lines[start:end]);updated=_adapt(text,row['actor'])
            if self.family_slots and key=='m_kojo_message_com_k42_310_1':
                updated=updated.replace('CFLAG:BirthEventsCount > 0',
                    '(KFA_BORN:TARGET:0 > 0 || (!KFA_BORN:TARGET:1 && CFLAG:912 && BIRTH_EVENT_COUNT(TARGET) > 0))')
            if self.family_slots and key in FAMILY:
                # This package's real BIRTH stores the father at 880+slot.
                # The 4.981 EVENTLOAD recovery also marks named legacy slots
                # with a positive birthday once they reach independence.
                updated=re.sub(r'CHILD_DADDY:30:(NUM|当前孩子)',r'CFLAG:30:(880 + \1)',updated)
                updated=updated.replace('MAXCHILD','10').replace('CFLAG:罩杯提升','CFLAG:904')
                updated=updated.replace('CHILD_INDEPENDENT:30:当前孩子','KFA_INDEPENDENT:30:当前孩子')
                updated=updated.replace('CHILD_INDEPENDENT:30:搜索槽','KFA_INDEPENDENT:30:搜索槽')
            if key in NEAR:
                # This projection provides the bank if and only if either
                # reader is installed. Empty list and absent list both yield 0.
                updated=updated.replace('!EXISTVAR("nChildrenPresent")','KFA_COUNT == 0')
                updated=updated.replace('GETVAR("nChildrenPresentCount")','KFA_COUNT').replace('VAR_OR_DEFAULT("nChildrenPresentCount")','KFA_COUNT')
                updated=updated.replace('GETVAR("nChildrenPresent:LOCAL")','KFA_NEARBY:LOCAL')
            if row['actor']==11:
                updated=updated.replace('RANDLIPS_CN(,)','RANDLIPS_CN()')
                updated=updated.replace('PRINTBUTTON @"%UNICODE(0x3000) * 2%', 'PRINTBUTTON @"　　')
            if row['actor']==63:
                updated=re.sub(r'(?m)^[ \t]*\{[ \t\r]*\n([ \t]*PRINTFORMD[LW] %TEXTR\([^{}]*?\)%[ \t\r]*)\n[ \t]*\}[ \t\r]*$',
                    lambda m:''.join(x.strip(' \t\r') for x in m[1].split('\n'))+'\n'*m[0].count('\n'),updated)
            if row['actor'] in (42,75) and re.search(r'CALL CHARA_TEXT.+"STR',updated):
                updated=re.sub(r'(?m)^(\s*CALL )CHARA_TEXT\b',r'\1KFA_SPEAK',updated)
            if key=='草の根と雑談':
                updated=updated.replace('NAME_TR(K63_WADAI:1)','KFA_DISH_LOOKUP(K63_WADAI:1)')
            if key=='m_kojo_message_palamcng_a_k30_4':
                # CHECK_CHARA("蓬莱人") compares only GET_TRIBENAME's 追加種族
                # case (Talent.als 197, value 4) with TALENTVALUE_蓬莱人.
                updated=updated.replace('CHECK_CHARA(CHR, "蓬莱人")','(TALENT:CHR:追加種族 == 4)')
            if key=='m_kojo_雾雨迷境_message_com_k11_411_1':
                # Original reversed interval is a conjunction, not midnight
                # wraparound. Preserve both arms and the actual comparisons.
                updated=updated.replace('SELECTCASE TIME','SELECTCASE 1320 <= TIME && TIME <= 300').replace('CASE 1320 TO 300','CASE 1')
            if key=='k75_poison_xxx':
                updated=updated.replace('TRYCALL K17_人形台词(', 'TRYCALL KFA_DOLL(')
            if key=='m_kojo_event_k42_permission_2':
                # Both K76_BOKKI and K42_BOKKI return 4.981 IS_ERECT(MASTER).
                updated=updated.replace('K76_BOKKI()', 'IS_ERECT(MASTER)')
            if key=='m_kojo_中文自制_encounter_k42':
                updated=re.sub(r'\n;[^\n]*', '\n#DIM DYNAMIC gLineCount',updated,count=1)
            if key=='k30_talk_aftersex':
                updated=updated.replace('GETMETH_INT(30, "上半身下着_はだけ不可", EQUIP:上半身下着１, OBJKEY_生地厚さ)',
                                        'KFA_THICKNESS(EQUIP:上半身下着１)')
            if key=='m_kojo_egg_event_k51_1':
                updated=_greeting(updated)
                # COMMON.VAR_OR_DEFAULT returns the omitted second argument
                # when the optional numeric bank is absent in this edition.
                if self.no_morelover:
                    updated=updated.replace('VAR_OR_DEFAULT("MORELOVER") || IS_MALE(ARG:1)','IS_MALE(ARG:1)')
            if key=='m_kojo_event_k11_24':
                updated=re.sub(r'(?m)^[ \t]*(?:;[^\n]*)?\n[ \t]*SELECTCASE CFLAG:1097\+\+', 'CFLAG:1097 += 1\nSELECTCASE CFLAG:1097 - 1',updated)
            if key=='k51_egg_conversation_interaction':
                # Keep all preceding cases (including gaps). Use the two
                # comment lines for the nested dynamic comparison and return.
                updated=re.sub(r'CASE CHARANUM-1[ \t\r]*\n[ \t]*;[^\n]*', 'CASEELSE\nIF Character == CHARANUM-1',updated)
                updated=re.sub(r'CASEELSE[ \t\r]*\n[ \t]*;如果没有目标角色[^\n]*\n[ \t]*RETURN 0', 'ELSE\nRETURN 0\nENDIF',updated)
            if key=='m_kojo_message_com_k63_332_1':updated=updated.replace('SELECTCASE COM_STR','SELECTCASE COM_STR == ITEMNAME:568').replace('CASE ITEMNAME:568','CASE 1')
            if key=='m_kojo_message_com_k11_65_1':
                for test,call in sorted(self.tests.items(),key=lambda pair:-len(pair[0])):
                    updated=updated.replace(', '+test+', "D',', '+call+', "D')
            if key in ('m_kojo_message_com_k30_270','k30_ellipses'):
                updated=updated.replace('CALL PRINT_GROUP(LOCALS, 3,','CALL KFA_TRIO(LOCALS:0,LOCALS:1,LOCALS:2,3,')
            if key=='m_kojo_message_com_k11_300_1':
                updated=updated.replace('MAP_AREASELECT(GET_MAPID(CFLAG:現在位置), CFLAG:現在位置)','KFA_SHRINE(CFLAG:現在位置)')
                updated=re.sub(r'\[\[(\w+)\]\]', lambda m:self.characters.get(m[1],m[0]),updated)
                updated=re.sub(r'(?m)^[ \t]*CASE [^;()\n]+',lambda m:re.sub(r'[\w·～・]+',lambda t:str(self.numbers.get(t[0],t[0])) if not t[0].isascii() else t[0],m[0]),updated)
            if key=='m_kojo_message_com_k11_332_1':
                updated=updated.replace('ITEMPRICE:(ALC_ID(COM_STR)) >= 30000','KFA_EXPENSIVE(ALC_ID(COM_STR))')
            if self.checks and key=='k30_flavor_mes_v':
                updated=updated.replace('CALLFORM COM_ABLE{CHECK:(SHAFFLE_ARRAY:COUNT)}','CALL KFA_ABLE(CHECK:(SHAFFLE_ARRAY:COUNT))')
            if key=='k75_poison_counter':updated=updated.replace('CALL K75_POISON_MAIN(', 'CALL KFA_POISON_MAIN(')
            if key=='k30_print_butt_image' and self.effect:updated=_effects(updated, self.effect, self.source_lines, start+1)
            if key=='k30_diary_place':updated=updated.replace('CASE 霧の湖,','CASE 310,').replace('NAME_TR(TEMP_NAME)','KFA_PLACE(TEMP_NAME)')
            if (self.fairies or self.wife_installed) and row['actor'] in (11,30):
                updated,count=re.subn(r'(?mi)^([ \t]*(?:IF|ELSEIF|SIF|RETURNF)\b[^;\n]*?)\bTALENT:(?:(30|11|TARGET):)?妻\b',
                    lambda m:m[1]+'KJI_WIFE:'+(m[2] or 'TARGET')+':0',updated)
                if count:self.wife.add(key)
            updated=re.sub(r'(?i)\bFSYN_CN\("(肛门|ass)",,51\)',r'FSYN_CN("\1")',updated)
            updated=re.sub(r'(?i)\bFSYN_CN(?=\("(?:balls|vagina|chest|chest:big|chest:non|胸部:norm|onahole|阴道)")', 'KFA_NOUN',updated)
            if row['actor']==51:
                updated=updated.replace('FSYN_CN(@"%SPLIT_G(@"anus:ass")%",,51)', 'KFA_NOUN(SPLIT_G("anus:ass"),,51)').replace('FSYN_CN(@"anus")','FSYN_CN("anus")')
            updated=self.procedures.sub(lambda m:m[1]+'KFA_'+m[2].upper(),updated)
            updated=self.rename.sub(lambda m:'KFA_'+m[1].upper(),updated)
            def constants(line):
                code,sep,comment=line.partition(';')
                if not code.strip():return line
                for token,slot in self.rename_numbers.items():
                    if token not in code:continue
                    if token in ('ラブホ','神社縁側','連れ込み宿','森の入り口','古木の大樹') and not re.match(r'^\s*(?:CASE |IF |ELSEIF |SIF |LOCAL\b|RETURNF )',code):continue
                    code=code.replace(token,slot)
                if 'CHILD_' in code and re.match(r'^\s*(?:CASE |IF |ELSEIF |SIF |RETURNF )',code):
                    code=re.sub(r'\bCHILD_\w+',lambda m:str(self.numbers.get(m[0],m[0])),code)
                if 'MONTH_' in code:
                    code=re.sub(r'GET_MONTH\(\)\s*==\s*(MONTH_\w+)',lambda m:'GET_MONTH() == "'+self.months[m[1]]+'"' if m[1] in self.months else m[0],code)
                if 'FESTIVAL_' in code:
                    code=re.sub(r'FESTIVAL\(\)\s*==\s*(FESTIVAL_\w+)',lambda m:self.dates.get(('FESTIVAL',m[1]),m[0]),code)
                if 'DISHTYPE_' in code:
                    code=re.sub(r'\b(DISH_TYPE\s*(?:==|!=)\s*)(DISHTYPE_\w+)',lambda m:m[1]+'"'+self.tastes[m[2]]+'"' if m[2] in self.tastes else m[0],code)
                if 'TASTE_' in code or 'DISHTYPE_' in code:
                    code=re.sub(r'ESCAPE\(((?:DISHTYPE|TASTE)_[\w·]+)\s*\+\s*"/"\)',lambda m:'"'+self.tastes[m[1]]+'/"' if m[1] in self.tastes and re.fullmatch(r'[\w·]+',self.tastes[m[1]]) else m[0],code)
                    if 'DISH_TASTE' in code:
                        code=re.sub(r'\b(TASTE_[\w·]+)(?=\s*\+\s*"/")',lambda m:'"'+self.tastes[m[1]]+'"' if m[1] in self.tastes else m[0],code)
                if 'DISH_' in code:
                    code=re.sub(r'\bDISH_[^\s,()&|]+',lambda m:self.food.get(m[0],m[0]),code)
                if re.match(r'^\s*(?:CASE |IF |ELSEIF |SIF |LOCAL\b|RETURNF )',code):
                    # Map symbols in tests and CASE bounds, never free text.
                    pieces=code.split('"')
                    for i in range(0,len(pieces),2):
                        pieces[i]=re.sub(r'(?<![\w:])(?:P\d+[\w·～・]+|[一-鿿][\w～・·]*)',lambda m:str(self.numbers.get(m[0],m[0])) if m[0] in self.places or m[0].startswith('P') else m[0],pieces[i])
                    code='"'.join(pieces)
                return code+sep+comment
            updated='\n'.join(map(constants,updated.split('\n')))
            if updated.count('\n')!=text.count('\n'):raise Invalid('KFA location drift: '+key)
            lines[start:end]=updated.split('\n');self.active.add(key)
        return '\n'.join(lines).encode()

    def compatible(self,row,u,before=None):
        return u.name in self.active and compatible(row,u,before)

    def frames(self,lookup):
        # N01's typed implicit method return is the 4.981 fall-through.
        # Keep the actual loaded frame, expose its explicit tail to the checker.
        for site,u in lookup.items():
            if u.name not in self.active or not u.method or not u.adapted_return or not u.ops:
                continue
            tail=u.ops[-1]
            if ((u.returns=='int' and tail.kind=='return-method' and tail.value==0) or
                    (u.returns=='str' and tail.kind=='return-text-method' and tail.value==Literal(''))):
                lookup[site]=replace(u,adapted_return=False)

    def frame_group(self,group,lookup):
        self.frames(lookup)
        return tuple(lookup.get((u.name,u.header.line),u) if u.name in self.active and u.adapted_return else u for u in group)

    def attach(self,incoming,known,package,leaves,services):
        for k,u in incoming.items():
            if k not in self.active:continue
            for edge in _fc(u):
                if edge.name=='kfa_set_cevent' and isinstance(edge.args[0],Literal):self.event_writers[edge.args[0].text]=k
        # Validate actual method signatures on the very same units. Keep only
        # successful transitive closures reachable from an incoming book.
        # Public providers can also be selected by other books through the
        # checked shared-method map. Materialize each used definition only once.
        wanted={e.name for u in incoming.values() for e in _fc(u) if e.name in self.units}
        wanted.update(e.name for _,_,u in services.values() for e in _fc(u) if e.name in self.units)
        pending=list(wanted)
        while pending:
            for edge in _fc(self.units[pending.pop()]):
                if edge.name in self.units and edge.name not in wanted:
                    wanted.add(edge.name);pending.append(edge.name)
        if wanted & known.keys():raise Invalid('KFA collision')
        while True:
            targets=known | {k:self.units[k] for k in wanted}
            rejected=set()
            for k in wanted:
                u=self.units[k]
                try:
                    if k=='kfa_doll':
                        site,=[op for op in u.ops if op.kind=='try-form']
                        if site.value!=Format(('M_KOJO_COLOR_K',Slot('NO',('TARGET',)))):
                            raise Invalid('unproven doll color callback')
                    if not kc.auxiliary_frame(u):raise Invalid('private-frame')
                    for op in (*u.ops,*u.prefix_calls):
                        for edge in calls(op.value):
                            kc.checked_edge(op,edge,targets.get(edge.name),package)
                except Invalid as error:
                    self.errors[k]=str(error)
                    rejected.add(k)
            if not rejected:break
            wanted-=rejected
        self.linked=wanted
        for k in sorted(wanted):
            known[k]=self.units[k]
            leaves[k]=SCRIPT,self.raw,self.units[k]

    def require_writers(self,u,needs):
        if u.name not in self.active:return
        for edge in _fc(u):
            if edge.name=='kfa_cevent':
                if not isinstance(edge.args[0],Literal) or edge.args[0].text not in self.event_writers:
                    raise Invalid('missing-cevent-writer')
                needs.add(self.event_writers[edge.args[0].text])

    def connect(self,edges,changed):
        # Installed ports are already in known and were checked in attach.
        # Every reference to a new port still counts against closure and cost.
        for k in self.linked:
            edges[k].update(e.name for e in _fc(self.units[k]))
            edges[k].intersection_update(changed)
            if k=='kfa_quake':
                # Already bound against the installed animation settings reader.
                # The release uses the very same QUAKE bit, once and force state.
                edges[k].discard('anime_config')

    def freeze(self,selected,leaves,index,frozen):
        for k in self.linked:leaves.pop(k)
        if self.linked & selected:
            frozen[SCRIPT]=self.raw,self.group
            for k in self.linked & selected:index[k]={'path':SCRIPT}

    def install(self,build,sources,selected, *, shared_log=False, family=False):
        raw=_declaration(selected | EVENTS if shared_log else selected, family=family)
        if not raw:return build
        if HEADER in sources or HEADER<=build.manifest[-1].path:raise Invalid('KFA state order')
        view=rel._extend(build.symbols,_fields(raw,len(build.manifest)))
        files=dict(build.files)
        _record_hooks(files,view,selected,family=family)
        if family or selected & FAMILY:
            _restore_family(files,view,self.new)
        if shared_log or selected & EVENTS:
            # The only external reset of cEvent is the public RESET_CHARA.
            # Insert its real CLEAR_CEVENT store after the last restore loop.
            clear=_block(_read(self.new,MISC).decode('utf-8-sig'),'CLEAR_CEVENT')
            clear=clear.replace('cEvent:ARG:0','KFA_LOG:ARG:0')+'RETURNF 0\n'
            clear_scope=kc.helper_symbols(view,[('clear_cevent',clear.encode())])
            code,=lower(clear.encode(),author=False,aliases={},symbols=clear_scope)
            unit,=(u for u in files[RESET] if u.name=='reset_chara')
            if code.issues or [o.kind for o in code.ops]!=['string-store','return-method'] or unit.ops[-1].kind!='next':
                raise Invalid('KFA reset hook')
            store=code.ops[0]._replace(at=unit.ops[-1].at)
            files[RESET]=tuple(replace(u,ops=(*u.ops,store)) if u is unit else u for u in files[RESET])
        sources[HEADER]=raw
        return replace(build,files=files,symbols=view,manifest=(*build.manifest,rel._source(HEADER,raw)))

    def guard(self, group,rules):
        group=tuple(replace(u,issues=(Issue('kfa-mode',u.header),)) if not u.issues and not _modes(u,self.talent_numbers) else u for u in group)
        if not rules:return group
        checked=forms.guard(group,rules)
        return tuple(u if u.name in self.active and not u.issues and checked_u.issues and
                     all(_form(c,rules[c.name]) for op in (*u.ops,*u.prefix_calls) for c in calls(op.value) if c.name in rules)
                     else checked_u for u,checked_u in zip(group,checked))


def load(new,scope,package,index,ports=None,fairies=None):
    return Adapter(new,scope,package,index,ports or {},fairies)
