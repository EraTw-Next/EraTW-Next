"""4.981 A2: incoming-only projections; all external calls stay checked."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_support as support, kojo_wardrobe as wardrobe, kojo_tail_forms as forms
from .kojo_finish_a import _block, MISC, DEMAND
from .kojo_indices import _read
from .terms import Invalid, _index_shadowed, calls

_Q = 'ERB/魔改内容/Misc.ERB'
_W = 'ERB/魔改内容/qol/qol_weather.ERB'
_C = 'ERB/fromEN/QOL/QOL_CLOTHES_MISC.ERB'
_D = 'ERB/コマンド関連/USERCOM_服を脱がせる.ERB'
_G = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
_FORCE = ('WEATHER', 'RAINBOW', 'WIND_VE')
_ORDERED = ('Ｖ経験','異常経験','苦痛快楽経験','緊縛経験','精液経験','奉仕快楽経験')
_LEVEL = {'Ｃ感觉':0,'Ｖ感觉':1,'Ｂ感觉':3,'欲望':11,'技巧':12,'露出癖':14,'自慰中毒':30,'料理技能':44,'指':50,'胸':52,'腰':53}
_SITES = {
    'weather': {'k63_ask_otsukimi','m_kojo_message_com_k63_411_1','yuka_sw_event3','m_kojo_幽香南风天_message_com_k68_304_1','m_kojo_message_com_k99_605_1'},
    'rain': {'m_kojo_三色之花_message_com_k135_410_1'},
    'front': {'m_kojo_message_com_k43_330_1','m_kojo_momo_message_com_k10_330_1'},
    'kiss': {'satomai_talentsetting'},
    'label': {'简易做爱','k23_autosex'},
    'ordered': {'kojo_option_k79_result_1'},
    'gain': {'m_kojo_小图书馆_spevent_k54_3','m_kojo_铃紫苑_event_k126_31','m_kojo_小图书馆_message_com_k54_300_1'},
    'ability': {'kojo_option_k139_result_2','kojo_option_k66_result_1','kojo_option_k143_result_1'},
    'gift': {'k151_holiday_greetings'},
    'strip': {'m_kojo_tpp_event_k43_9','m_kojo_tpp_event_k43_30','k43_danmusese'},
    'outfit': {'m_kojo_少女之梦_event_k1_custom_wedding'},
}
_KIND = {k:tag for tag,keys in _SITES.items() for k in keys}


def _text(new,path):
    return _read(new,path).decode('utf-8-sig').replace('\r\n','\n')


def _columns(new,bank):
    result = {}
    for ext in ('csv','als'):
        for n,k in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',_text(new,'CSV/'+bank+'.'+ext)):
            result.setdefault(k.strip(),int(n))
    return result


def _exp(new):
    names = {int(n):k.strip() for n,k in re.findall(r'(?m)^(\d+),([^,;\r\n]+)',_text(new,'CSV/EXP.csv'))}
    tr = wardrobe._table({wardrobe.XML:_read(new,'plugins/tw_csv_chs.xml')})
    original = _block(_text(new,'ERB/魔改内容/TRANSLATION/CSV.ERB'),'EXP_TR')
    warning = next(s for s in original.splitlines() if s.startswith('PRINTFORML ') and '%EXPNAME:ARG%' in s)
    code = '@V21A2_LABEL(ARG)\n#FUNCTIONS\nSELECTCASE ARG\n'
    for n,k in sorted(names.items()):
        code += f'CASE {n}\n'
        if not tr.get(k):
            code += warning.replace('%EXPNAME:ARG%',k)+'\n'
        code += 'RETURNF '+wardrobe._literal(tr.get(k) or k)+'\n'
    yield _Q,'label',1,code+'ENDSELECT\n'+warning.replace('%EXPNAME:ARG%','')+'\nRETURNF ""\n'
    src = _text(new,_Q)
    ids = _columns(new,'EXP')
    if not all(n in names for n in (70,74,75,76,79,84,85)):
        return
    # All admitted numeric IDs and aliases have a nonempty release name.
    body = _block(src,'QOL_ADDEXP')
    start = body.index('CURRENT_VAL = EXP:')
    check = body.index('SIF EXP_ID < 0')
    body = (body[:check]+body[start:]).replace('EXP_TR(EXP_ID)','V21A2_LABEL(EXP_ID)')
    body = body.replace('C_YELLOW','0xFFFF00').replace('C_RED','0xFF0000')
    for tag,mode in [('gain',0),('ordered',2)]:
        part = body.replace('@QOL_ADDEXP(EXP_ID, C_ID, MOD_NUM, PRINT_MODE)', '@V21A2_'+tag.upper()+'(EXP_ID, C_ID, MOD_NUM)')
        part = part.replace('#DIM DYNAMIC PRINT_MODE\n','').replace('PRINT_MODE != -1 && ','')
        def arm(m):
            return next(line for line in m[1].split('CASE '+str(mode)+'\n',1)[1].splitlines() if 'CALL COLORMESSAGE' in line)
        part = re.sub(r'(?s)SELECTCASE PRINT_MODE(.*?)ENDSELECT',arm,part)
        if tag == 'ordered':
            if not all(ids.get(s) in names for s in _ORDERED):
                continue
            # The fourth argument is always literal 1 (QOL print mode 2).
            select = 'SELECTCASE ENUM\n'+''.join(f'CASE "{s}"\nEXP_ID = {ids[s]}\n' for s in _ORDERED)+'ENDSELECT\n'
            part = part.replace('(EXP_ID, C_ID, MOD_NUM)', '(ENUM, C_ID, MOD_NUM, OutputMode)\n#DIMS DYNAMIC ENUM\n#DIM DYNAMIC OutputMode')
            part = part.replace('SIF MOD_NUM ==',select+'SIF MOD_NUM ==')
        yield _Q,tag,4 if mode else 3,part


def _front(new):
    category = '下半身下着_ずらし可能'
    path = wardrobe.GARMENTS+'/CLOTHES_METH_'+category+'.ERB'
    garments = wardrobe._arms(_text(new,path),category,'透ける_前')
    actors = '\n'.join(_text(new,p.relative_to(new).as_posix()) for p in sorted((new/wardrobe.ACTORS).glob('*.ERB')))
    code = '@V21A2_FRONT(ARG,ARG:1)\n#FUNCTION\nSELECTCASE ARG:1\n'
    dynamic = {'@"{UNIQUE_UNDERWARE_TRANSPARENCY_FRONT(ARG)}"':'固有下着透ける_前',
               '@"{UNIQUE_UNDERWARE_SWIMMING_TRANSPARENCY_FRONT(ARG)}"':'固有泳衣半透明_前'}
    for n,v in sorted(garments.items()):
        if v in dynamic:
            values = wardrobe._arms(actors,'キャラデータ',dynamic[v])
            if set(values.values())-{'"0"','"1"','""'}:
                return
            code += f'CASE {n}\n'
            selected = [i for i,x in values.items() if x=='"1"']
            if selected:
                code += 'SELECTCASE ARG\n'+''.join(f'CASE {i}\nRETURNF 1\n' for i in sorted(selected))+'ENDSELECT\n'
            code += 'RETURNF 0\n'
        elif v=='"1"':
            code += f'CASE {n}\nRETURNF 1\n'
        elif v not in ('"0"','""'):
            return
    yield path,'front',2,code+'ENDSELECT\nRETURNF 0\n'


def _weather(new,scope,leaves):
    bit,home = (support._NAMES[k] for k in ('GMF_GETBIT','GET_HOME_MAP'))
    if not support._saved(scope,'MAIN_MAP') or not {bit.lower(),home.lower(),support._NAME_CALLS['chk_datenow']} <= leaves.keys():
        return
    # AT_AREA -> VISITOR_LOCATION composed with the nine weather tests. The
    # remaining room ranges in maps 0..5 map to the ordinary region. 790 is
    # exempt from rain but not a separate slot. 1010 precedes the lunar test.
    code = f"""@V21A2_REGION()
#FUNCTION
#LOCALSIZE 2
LOCAL = CFLAG:MASTER:300
IF {bit}("幻想乡大地图")
    LOCAL:1 = LOCAL / 100
ELSE
    LOCAL:1 = {home}()
ENDIF
IF LOCAL == 98 + LOCAL:1 * 100
    LOCAL = CFLAG:(CFLAG:MASTER:336):358
ELSEIF MAIN_MAP == LOCAL / 100
    SELECTCASE LOCAL
    CASE 123 TO 134,138,139,720 TO 730,830 TO 842
        RETURNF 6
    CASE 601
        RETURNF 1
    CASE 604,610 TO 618
        RETURNF 2
    CASE 620 TO 639
        RETURNF 3
    CASE 605 TO 607,640 TO 655
        RETURNF 4
    CASE 600 TO 699
        RETURNF 1
    CASE 749 TO 762
        RETURNF 10
    CASE 900 TO 999
        RETURNF 5
    CASE 1001,1050 TO 1059
        RETURNF 7
    CASE 1000 TO 1099
        RETURNF 8
    CASE 1100 TO 1199
        RETURNF 9
    ENDSELECT
    RETURNF 0
ENDIF
SELECTCASE LOCAL
CASE 610,620
    RETURNF 1
CASE 640
    RETURNF 2
CASE 630,650,660
    RETURNF 3
CASE 670,680,690
    RETURNF 4
CASE 900 TO 999
    RETURNF 5
CASE 160,170,750,890
    RETURNF 6
CASE 1010
    RETURNF 7
CASE 1000 TO 1099
    RETURNF 8
CASE 1100 TO 1199
    RETURNF 9
CASE 790
    RETURNF 10
ENDSELECT
RETURNF 0
"""
    yield _W,'region',0,code
    yield _W,'rain',0,'@V21A2_RAIN()\n#FUNCTION\nLOCAL = V21A2_REGION()\nRETURNF LOCAL == 2 || LOCAL >= 4\n'
    if not support._saved(scope,'WIND_VELOCITY') or not all(support._saved(scope,'GENSOKYO_'+x+'_SYSTEM',10) for x in _FORCE):
        return
    text = _text(new,_W)
    for x,src in zip(_FORCE,('TIME:5','TIME:7','WIND_VELOCITY')):
        bank = 'GENSOKYO_'+x+'_SYSTEM'
        original = _block(text,'qol_FORCESET_REGION_'+x+'_SYSTEM')
        if len(re.findall(bank+r':天系_\w+ = '+src+r'\b',original))!=10:
            return
        yield _W,x.lower(),0,'@V21A2_'+x+'\n#LOCALSIZE 1\nLOCAL = V21A2_REGION()\nSIF LOCAL == 10\n    LOCAL = 0\n'+bank+':LOCAL = '+src+'\n'


def _ability(new):
    src = _text(new,MISC)
    part = _block(src,'SET_ABL_AND_XP_PART')
    before = part[:part.index('SELECTCASE ABL_ID')]
    before = before.replace('VARSET LOCAL','SIF ABL_LEVEL <= 0\n    RETURN\nVARSET LOCAL')
    cols = {b:_columns(new,b) for b in ('ABL','EXP','TCVAR','Talent','CFLAG','FLAG')}
    def numeric(body):
        def cell(m):
            name = 'Talent' if m[1]=='TALENT' else m[1]
            return m[1]+m[2]+str(cols[name][m[3]])
        return re.sub(r'\b(ABL|EXP|TCVAR|TALENT|CFLAG|FLAG)(:(?:CHARA:|\(ARG:2\):)?)([^\W\d_][\w]*)\b',
                      lambda m:cell(m) if not m[3].isascii() else m[0],body).replace('GETBIT (','GETBIT(')
    for label in ('腰','胸','指','料理技能'):
        tag = 'level_'+str(_LEVEL[label])
        arm = re.search(r'(?ms)^\tCASE ABL_'+label+r'\n(.*?)(?=^\tCASE )',part)
        if arm:
            code = before.replace('@SET_ABL_AND_XP_PART','@V21A2_'+tag.upper())+arm[1]+'ABL:CHARA:ABL_ID = ABL_LEVEL\n'
            code = re.sub(r'(LOCAL:\d+)\s*\+\+',r'\1 += 1',code).replace('LOCAL:4--','LOCAL:4 -= 1')
            yield MISC,tag,3,numeric(code)
    # Preserve both demand calls, including rate initialization on zero,
    # negative sentinels, and the original per-index writeback order.
    demand = _text(new,DEMAND)
    tail = part[part.rindex('CASEELSE')+len('CASEELSE'):].split('ENDSELECT',1)[0]
    for n in (3,11,12,14,1,0,30):
        body = before.replace('@SET_ABL_AND_XP_PART','@V21A2_LEVEL_'+str(n))
        if n==30:
            body = body.replace('VARSET LOCAL','CALL V21A2_LEVEL_0(CHARA,0,ABL_LEVEL+1)\nCALL V21A2_LEVEL_14(CHARA,14,ABL_LEVEL+1)\nVARSET LOCAL')
        loop = tail
        for kind in ('JUEL','EXP'):
            name = kind+'_DEMAND_'+str(n)
            helper = _block(demand,name)
            if not helper:
                return
            helper = helper.replace('@'+name,'@V21A2_'+name)
            yield DEMAND,name.lower(),3,numeric(helper)
            expr = 'V21A2_'+name+'(LOCAL,LOCAL:1,CHARA)'
            # The dispatcher scales nonnegative values only.
            call = kind+'_DEMAND(ABL_ID,LOCAL,LOCAL:1,CHARA)'
            assign = 'LOCAL:2 = '+expr+'\nSIF LOCAL:2 >= 0\n    LOCAL:2 = KFA_CALC_ABL_DEMAND(ABL_ID,LOCAL:2)'
            if kind=='JUEL':
                loop = loop.replace('SIF '+call+' < 0',assign+'\nSIF LOCAL:2 < 0')
            else:
                loop = loop.replace('LOCAL:2 = '+call,assign)
        yield MISC,'level_'+str(n),3,body+loop+'ABL:CHARA:ABL_ID = ABL_LEVEL\n'


def _char(scope,key,n):
    d = scope.shared_decl(key)
    return (d and d.name==key and d.save and d.chara and d.kind=='int' and d.size==n and not d.global_save
            and d.second is None and d.third is None and d.const_values is None)


def _outfit(new,scope):
    if not all(_char(scope,'EVENT_CLOTHING_SET_'+k,10) for k in ('STACK','SOURCE','PARAM')):
        return
    sets = _text(new,'ERB/OBJ/CLASS/METH_衣装セット.ERB')
    if not all(re.search(r'CASE OBJKEY_名前\s+RETURNF "[^"\n]+"',_block(sets,'F衣装セット'+n)) for n in ('5','69')):
        return
    src = _text(new,_C)
    active = _block(src,'EVENT_CLOTHES_ACTIVE')
    yield _C,'active',3,active.replace('@EVENT_CLOTHES_ACTIVE','@V21A2_ACTIVE')
    body = _block(src,'SET_EVENT_CLOTHES')
    # Nonempty names verified for the two literal sets; no runtime name warning.
    body = body[:body.index('IF SET_ID && GETMETH_STR')]+body[body.index('IF SET_ID && SET_ID =='):]
    yield _C,'outfit',4,body.replace('@SET_EVENT_CLOTHES','@V21A2_OUTFIT').replace('EVENT_CLOTHES_ACTIVE(','V21A2_ACTIVE(').replace(':EVENT_CLOTHING_SET',':911')


def _strip(new):
    src = _block(_text(new,_D),'脱衣処理')
    control = _block(_text(new,wardrobe.CLOTH),'CTRL_CLOTHES_SET')
    arm = re.search(r'(?ms)^CASE "現在衣装の変更_半脱"\n(.*?)(?=^CASE )',control)
    if arm and 'TRYCALLFORM CTRL_CLOTHES_SET_K{C_ID}%RESULTS%' in control:
        raw = arm[1].replace(':上半身下着１',':7').replace(':上半身裸露状态',':3').replace(':ズボン',':11')
        yield wardrobe.CLOTH,'half_control',1,'@V21A2_HALF_CONTROL(C_ID)\n#DIM C_ID\n'+raw+'CALL KOJO_ACTIVE_INFO(C_ID)\nTRYCALLFORM CTRL_CLOTHES_SET_K{C_ID}%RESULTS%\n'
    for mode,tag in [('半脱','half'),('くすねる','take'),('全裸','bare')]:
        arm = re.search(r'(?ms)^CASE "'+mode+r'"\n(.*?)(?=^CASE)',src)
        if not arm:
            continue
        body = arm[1].replace(' && !STRCOUNT(OP, "「表示無」")','')
        body = body.replace('CALL KOJO_MESSAGE_SEND("EVENT",','CALL KFE_SEND("EVENT",')
        body = body.replace('CALL CTRL_CLOTHES_SET(C_ID, "現在衣装の変更_半脱")','CALL V21A2_HALF_CONTROL(C_ID)')
        body = body.replace('CALL CTRL_CLOTHES_SET(','CALL KFT_CTRL_CLOTHES_SET(').replace('CALL 脱衣処理(C_ID, "くすねる")','CALL V21A2_TAKE(C_ID)')
        body = body.replace('PANTSNAME(','M98_PANTSNAME(').replace(':下半身下着２',':6').replace(':ズボン',':11')
        for key,n in [('時間停止',70),('恶作剧',331),('胖次神偷',1029),('催眠強度',9021),('没穿内裤',291),('获得胖次',293)]:
            body = body.replace(':'+key,':'+str(n))
        yield _D,tag,1,'@V21A2_'+tag.upper()+'(C_ID)\n#DIM C_ID\n'+body


def _gift(new,scope):
    if not _char(scope,'GIFT_GAVE',101):
        return
    src = _block(_text(new,_G),'KOJO_MESSAGE_SEND')
    arm = re.search(r'(?ms)^\tCASE "GIFT"\n(.*?)(?=^\tCASE )',src)
    if not arm:
        return
    send = '@V21A2_SEND(ARGS,ARG:1,ARG:2,ARG:3,ARG:4,ARGS:1,ARGS:2)\n#LOCALSIZE 1\nSIF ARG:2 == MASTER\n    RETURN -1\nRESULTS =\nRESULT = 0\nVARSET LOCAL\nRESETCOLOR\n'
    yield _G,'send',7,send+arm[1].replace('FLAG:口上文本设定','FLAG:7').replace('FLAG:口上色','FLAG:1031')
    gift = _block(_text(new,MISC),'GIFT_EVENT').replace('@GIFT_EVENT','@V21A2_GIFT')
    gift = gift.replace('GET_GIFTDATA(CFLAG:CHARA:送出的礼物, "回数")','(CFLAG:CHARA:388 / 10000000000000000)')
    yield MISC,'gift',1,gift.replace(':送出的礼物',':388').replace(':デート中',':12').replace('CALL KOJO_MESSAGE_SEND','CALL V21A2_SEND')


def prepare(new,scope,package,project_in,aliases,unique,leaves,ports):
    if package.opaque or not scope.native or not scope.engine_ordered or not scope.headers_known or scope.kojo_base:
        return {}
    sources = {}
    for batch in (_exp(new),_front(new),_ability(new),_weather(new,scope,leaves),_strip(new),_gift(new,scope),_outfit(new,scope)):
        try:
            for path,tag,argc,code in batch:
                key = 'v21a2_'+tag
                if (package.labels[key] or package.declarations[key.upper()] or unique.get(key) or key in ports or key in leaves
                        or _index_shadowed(key.upper(),scope) or scope.has_shared(key)):
                    continue
                sources[key] = path,argc,code.encode()
        except (Invalid,ValueError,KeyError,IndexError):
            # A missing table or nonliteral selector grants no new implementation.
            continue
    signatures = kc.helper_symbols(scope,[(k,r) for k,(_,_,r) in sources.items()])
    methods = {'kfa_calc_abl_demand','m98_pantsname'} | {support._NAMES[k].lower() for k in ('GET_HOME_MAP','GMF_GETBIT')}
    signatures = replace(signatures,methods=frozenset(signatures.methods)|methods,text_methods=frozenset(signatures.text_methods)|{'m98_pantsname'})
    result = {}
    for key,(path,argc,raw) in sources.items():
        try:
            group = project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=signatures)
        except Invalid:
            continue
        if len(group)!=1:
            continue
        u, = group
        if (u.name!=key or bool(u.method)!=(b'#FUNCTION' in raw) or len(u.params)!=argc or u.prefix_calls or not kc.auxiliary_frame(u)):
            continue
        result[key] = path+'#'+key,raw,u
    # Never leave an incoming rewrite pointing to a missing private helper.
    while True:
        bad = {k for k,(_,_,u) in result.items() for op in u.ops for e in calls(op.value)
               if e.name.startswith('v21a2_') and e.name not in result}
        if not bad:
            return result
        for k in bad:
            del result[k]


def connect(edges):
    # G98 map field installation is owned by CHK_DATENOW, not by A2.
    if 'v21a2_region' in edges:
        edges['v21a2_region'].add(support._NAME_CALLS['chk_datenow'])


def _line(code,tag,ports):
    def ready(name):
        return 'v21a2_'+name in ports
    if tag=='front' and ready(tag) and code.startswith('SIF '):
        prev = '(GROUPMATCH(EQUIP:TARGET:6,'+forms.FRONT+') || (EQUIP:TARGET:6 == 18 && GROUPMATCH(TARGET,10,43)))'
        if code[4:].strip()==prev or forms._FRONT.fullmatch(code[4:].strip()):
            return 'SIF V21A2_FRONT(TARGET,EQUIP:TARGET:6)'
    if tag=='rain' and ready(tag) and code.startswith(('IF ','SIF ','ELSEIF ')):
        return code.replace('IS_NO_RAIN(AT_AREA(MASTER))','V21A2_RAIN()')
    if tag=='label' and ready(tag) and code.startswith('PRINTFORML %EXP_TR(LOCAL)%'):
        return code.replace('%EXP_TR(LOCAL)%','%V21A2_LABEL(LOCAL)%')
    if not code.upper().startswith('CALL '):
        return code
    if tag=='weather' and all(ready(x.lower()) for x in _FORCE):
        m = re.fullmatch(r'CALL\s+QOL_FORCESET_REGION_(WEATHER|RAINBOW|WIND_VE)_SYSTEM(?:\(\))?',code,re.I)
        if m:
            return 'CALL V21A2_'+m[1].upper()
    if tag=='kiss' and 'kft_set_firstkiss_background' in ports and re.fullmatch(r'CALL SET_FIRSTKISS_BACKGROUND\(ARG,\s*"[^"\n]*"\)',code,re.I):
        return code.replace('SET_FIRSTKISS_BACKGROUND','KFT_SET_FIRSTKISS_BACKGROUND')
    if tag=='gain' and ready(tag) and re.fullmatch(r'CALL AddEXP_D\((70|74|75|76|79|84|85),\s*(MASTER|75|126),\s*(10|50|100|200)\)',code,re.I):
        return 'CALL V21A2_GAIN'+code[code.index('('):]
    if tag=='ordered' and ready(tag):
        m = re.fullmatch(r'CALL AddEXPOrdered\s*[,\(]\s*"(\w+)",\s*(79),\s*(\d+),\s*1\)?',code,re.I)
        if m and m[1] in _ORDERED:
            return f'CALL V21A2_ORDERED("{m[1]}",{m[2]},{m[3]},1)'
    if tag=='ability':
        m = re.fullmatch(r'CALL SET_ABL_AND_XP\((66|139|143|\[\[(?:幽々子|典|尤魔)\]\]),\s*(?:ABL_)?(\w+),\s*([2-6])\)',code,re.I)
        if m:
            n = int(m[2]) if m[2].isdecimal() else _LEVEL.get(m[2])
            if n in _LEVEL.values() and ready('level_'+str(n)):
                return f'CALL V21A2_LEVEL_{n}({m[1]},{n},{m[3]})'
    if tag=='strip':
        m = re.fullmatch(r'CALL 脱衣处理\((TARGET|MASTER|43),\s*"(全裸|半脱)"\)',code)
        if m:
            key = 'half' if m[2]=='半脱' else 'bare'
            if ready(key):
                return 'CALL V21A2_'+key.upper()+'('+m[1]+')'
    if tag=='outfit' and ready(tag):
        m = re.fullmatch(r'CALL SET_EVENT_CLOTHES\((MASTER|TARGET),\s*(5|69|\[\[白无垢\]\]),\s*(?:3|事件换装来源_宴会),\s*31\)',code)
        if m:
            return 'CALL V21A2_OUTFIT('+m[1]+','+('5' if m[2]=='5' else '69')+',3,31)'
    if tag=='gift' and ready(tag) and code=='CALL GIFT_EVENT(151)':
        return 'CALL V21A2_GIFT(151)'
    return code


def project(raw,requests,held,scope,ports):
    lines = None
    used = set()
    for row in requests:
        k = row['name'].casefold()
        if k in held or k not in _KIND:
            continue
        if lines is None:
            lines = raw.decode('utf8').split('\n')
        tag = _KIND[k]
        for i in range(row['line']-1,row['end']):
            code = lines[i].partition(';')[0].strip()
            updated = _line(code,tag,ports)
            if updated != code:
                lines[i] = lines[i].replace(code,updated,1)
                if tag in ('front','rain','label'):
                    used.add('v21a2_'+tag)
    if used:
        scope = kc.helper_symbols(scope,[(k,ports[k][1]) for k in sorted(used)])
    return (raw if lines is None else '\n'.join(lines).encode()),scope
