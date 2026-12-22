"""Generated V22W. Only the overlay owns the new regional and costume state."""
from dataclasses import replace
import re
from . import kojo21_a2 as a2, kojo_calls as kc, kojo_support as support
from .compiler import Op
from .terms import Call, Invalid, Unsupported, Slot, _index_shadowed, calls
from .kojo_finish_a import _block, MISC, DEMAND

_PINS = {'m_kojo_少女之梦_event_k1_custom_wedding': ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 125, '6aea066490861c87970033076683e869fa00a825d8735450c53ff507cab7f107'), 'm_kojo_momo_message_com_k10_330_1': ('ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_セクハラコマンド.ERB', 2049, 'ab4970c6cbfd66bfabbaa67fa26f5b9514505997bd6e8836afdac6d043ef194c'), 'm_kojo_tpp_event_k43_9': ('ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/M_KOJO_K43_1153_事件系.ERB', 1709, '63cd7ed354bbb15d22423a3ed0877d2ad22a9ad29b9a10fa01fd3f049d33ae8d'), 'k43_aiaizhihou': ('ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/自用代码、COM(F)更改/自用函数.ERB', 111, '99ecd92bb24fd57b4a03005e5d9cc48c03923200e5db6de619c78278bf8b10fb'), 'm_kojo_message_com_k43_330': ('ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB', 3812, '081077a033842147e88ccde563fe5d0d3d6ed575c5afb7c085f140fa0c923714'), 'm_kojo_message_com_k43_330_1': ('ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB', 3816, '0f9312a2ef0f45ce66d340b0cc67d2cad9c53517522fd3faaee6881d6a07b3bf'), 'm_kojo_小图书馆_message_com_k54_300': ('ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/小图书馆/M_KOJO_K54_2_日常系指令.ERB', 47, '04d15a5dcb3e9656be31a51ee1a7c3e95b85e2453b60615c70f8536a98b57521'), 'm_kojo_小图书馆_message_com_k54_300_1': ('ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/小图书馆/M_KOJO_K54_2_日常系指令.ERB', 55, 'fba55d7d9364abbf4e430332688239706ceb7e6e247c4bd90c9f1caea005558d'), 'm_kojo_event_k63_1': ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_イベント.ERB', 556, '362e9fb599dd2695dd7b62f42cb352ea00ee59c155c1c5d04252ecadad5d4d49'), 'm_kojo_message_com_k63_411': ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1712, '11c46719abad82ded6f2c9df9a1f3f0cc38c908e29cc691bc2dfb28a8ca46d2d'), 'm_kojo_message_com_k63_411_1': ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1717, 'ac244a711df6bd413f82b46ce5f590dbd5629cc4722a5a7664ba553051eb4779'), 'k63_ask_otsukimi': ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_独自関数.ERB', 566, '6df8d3815a989de32221b7fdd18d0b72c499343321a0229ce5b327ff97b87d94'), 'kojo_option_k66_result_1': ('ERB/口上・メッセージ関連/個人口上/066 Yuyuko [幽々子]/幽々子/口上/M_KOJO_K66_イベント.ERB', 107, '67320573f90e85374e211ce08aa006c36664cb52ceee2f4d3c49f5ade496dd9d'), 'm_kojo_encounter_k66': ('ERB/口上・メッセージ関連/個人口上/066 Yuyuko [幽々子]/幽々子/口上/M_KOJO_K66_イベント.ERB', 156, '400842daac8dcdc273d85eac058f935f379f30de9334053f36c207be9b32d74e'), 'm_kojo_幽香南风天_event_k68_1': ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_事件系.ERB', 663, 'c700559cb4b0403464b4a346c34f38639b69e321a45798ae3a4f003bf239fbc0'), 'm_kojo_幽香南风天_message_com_k68_304': ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_日常系指令.ERB', 1230, '1e250ddfed5c0f22cc3759364eea3c72e0732b381cd603a219de95ddf6cae72f'), 'm_kojo_幽香南风天_message_com_k68_304_1': ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_日常系指令.ERB', 1234, 'f979c5219966332f24c304df16d0b9c985dae5bdab4fe0cab6646a666c426f6b'), 'yuka_sw_event3': ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB', 1100, '4b743735aae4d90528ac2662bc5a0853918547a8aaa6ea8daf8b5877a822f928'), 'm_kojo_別人変身版_message_com_k69_358': ('ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB', 16, '37ba69f1320ae165febdda4a046a7e009eb2acd653409291ad4927bc42f66b3c'), 'm_kojo_別人変身版_message_com_k69_358_1': ('ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB', 23, 'd097d3dde8ec5aea9a7ad136925597d23b884aae5539481850e583ef0eb6f9a2'), 'm_kojo_別人変身版_message_com_k69_270': ('ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/of_new_kojo_api.ERB', 81, 'ebd7b87ef45cad8856874b1f63085a898a54b8900c0365d3be4e7cae6b624e6b'), 'm_kojo_message_com_k99_605': ('ERB/口上・メッセージ関連/個人口上/099 Toyohime [豊姫]/豊姫/M_KOJO_K99_日常系コマンド.ERB', 4653, 'a4e3d2cd49c8f95f0a1fad5ecd6c58ca41adc19e0f611f4f9fefdb2199413ca9'), 'm_kojo_message_com_k99_605_1': ('ERB/口上・メッセージ関連/個人口上/099 Toyohime [豊姫]/豊姫/M_KOJO_K99_日常系コマンド.ERB', 4658, '1abe5cd655a8f25ca250185f770379e0f45fcd0c269967bbf6f3b2dbd2270582'), 'm_kojo_三色之花_message_com_k135_410': ('ERB/口上・メッセージ関連/個人口上/135 Mike [ミケ]/三色之花/M_KOJO_K135_日常系指令.ERB', 4720, '48eff21a3db698e98a13ceb1f6c4a5a4f4b5e306a3e697dc90a7d689deb6a149'), 'm_kojo_三色之花_message_com_k135_410_1': ('ERB/口上・メッセージ関連/個人口上/135 Mike [ミケ]/三色之花/M_KOJO_K135_日常系指令.ERB', 4724, '31146e88ef644a491e794ffd7b40f9ad28f8a08abfb5c345b526b2e4931104ef')}
_FRONT = {2: 1, 3: 1, 4: 1, 5: 1, 6: 1, 7: 1, 10: 1, 11: 1, 12: 1, 13: 1, 14: 1, 15: 1, 16: 1, 17: 0, 18: (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 40, 42, 43, 44, 45, 46, 47, 48, 49, 50, 52, 53, 54, 55, 56, 57, 58, 59, 60, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132, 133, 134, 137, 138, 139, 141, 142, 144, 146, 147, 148, 149, 150, 153, 154, 155, 156, 157, 158, 159, 163, 164, 165), 19: 1, 20: 1, 21: 1, 22: 1, 23: 1, 24: 0, 25: 1, 26: 0, 27: 0, 28: 0, 29: 0, 30: 0, 31: 1, 32: 1, 33: 1, 34: 1, 35: (54,)}
_CHANNELS = ('WEATHER','RAINBOW','WIND_VE')
_VISUAL = 'ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB'
_SOURCE = 'ERB/ステータス計算関連/SOURCE/SOURCE_1.ERB'


def decl(new):
    # Never shadow a baseline GENSOKYO_* array or the live wind register.
    return (''.join('#DIM SAVEDATA V22W_'+x+', 10\n' for x in _CHANNELS)
            +'#DIM SAVEDATA V22W_READY\n'
            +''.join('#DIM CHARADATA SAVEDATA V22W_'+x+', 10\n' for x in ('STACK','SOURCE','PARAM'))).encode()


def _weather(new):
    src = a2._text(new,a2._W)
    # Derive the complete secondary weather matrix at each real refresh.
    constants = {'天系_'+s:i for i,s in enumerate('通用 三途 彼岸 冥界 地狱 旧狱 天界 梦境 月都 魔界'.split())}
    constants.update({'天气_'+k:v for k,v in zip('晴 阴 雨 大雨 暴雨 雾 无虹 流星 流星群 无风 强风'.split(),(1,3,4,5,14,7,0,3,4,0,1))})
    matrix = [s for s in _block(src,'qol_REGION_CHANGE_WEATHER_SYSTEM').splitlines() if s.startswith('GENSOKYO_')]
    if len(matrix)!=27:
        raise Invalid('v22w-region-matrix')
    body = '\n'.join(matrix)
    for x in _CHANNELS:
        body = body.replace('GENSOKYO_'+x+'_SYSTEM','V22W_'+x)
    body = '\n'.join(s.partition(';')[0].rstrip() for s in body.splitlines())
    body = re.sub(r'(?:天系|天气)_\w+',lambda m:str(constants[m[0]]),body)
    yield 'refresh',1,'@V22W_REFRESH(ARG)\nV22W_WEATHER:0 = TIME:5\nV22W_RAINBOW:0 = TIME:7\nV22W_WIND_VE:0 = WIND_VELOCITY\n'+body+'\nV22W_READY = 1\nRETURN ARG\n'
    region = 'LOCAL = V21A2_REGION()\nSIF LOCAL == 10\n    LOCAL = 0\n'
    seed = 'SIF !V22W_READY\n    CALL V22W_REFRESH(RESULT)\n'
    load = '@V22W_LOAD(ARG)\n'+seed+region
    for x,cell in zip(_CHANNELS,('TIME:5','TIME:7','WIND_VELOCITY')):
        source = _block(src,'qol_FORCESET_REGION_'+x+'_SYSTEM')
        if len(re.findall(r'GENSOKYO_'+x+r'_SYSTEM:天系_\w+\s*=\s*'+cell+r'\b',source))!=10:
            raise Invalid('v22w-region-channel')
        load += cell+' = V22W_'+x+':LOCAL\n'
        yield x.lower(),0,'@V22W_'+x+'_STORE\n'+seed+region+'V22W_'+x+':LOCAL = '+cell+'\n'
    yield 'load',1,load+'RETURN ARG\n'


def _front():
    # Bounded CASE groups, so the swim table is not an oversized GROUPMATCH.
    rows = ['@V22W_FRONT(ARG,ARG:1)','#FUNCTION','SELECTCASE ARG:1']
    for n,entry in sorted(_FRONT.items()):
        if not entry:
            continue
        rows.append('CASE '+str(n))
        if type(entry) is int:
            rows.append('RETURNF '+str(entry))
        else:
            rows.append('SELECTCASE ARG')
            for a in range(0,len(entry),8):
                rows.extend(('CASE '+','.join(map(str,entry[a:a+8])),'RETURNF 1'))
            rows.append('ENDSELECT')
    return '\n'.join(rows+['ENDSELECT','RETURNF 0',''])


def _levels(new):
    # For these three release branches the EXP table is empty by construction.
    # Keep the actual demand method, including rate initialization and the
    # per-index floor/writeback (negative experience must still be raised).
    data = a2._text(new,DEMAND)
    for n in (3,11,12):
        exp = _block(data,'EXP_DEMAND_'+str(n))
        ops = [s.partition(';')[0].strip() for s in exp.splitlines()[2:] if s.partition(';')[0].strip()]
        if ops not in (['RETURNF 0'],['VARSET LOCAL','RETURNF LOCAL:(ARG:1)']):
            continue
        juel = _block(data,'JUEL_DEMAND_'+str(n))
        # Pattern zero accepts every index. Its only nonzero entry is a
        # positive cost. For desire, even the alternate pattern writes no EXP;
        # the DLC's two different positive prices cannot change the floor.
        if not re.search(r'SIF ARG > [01]\s+RETURNF -1',juel) or 'RETURNF LOCAL:(ARG:1)' not in juel:
            continue
        yield 'exp'+str(n),3,exp.replace('@EXP_DEMAND_'+str(n),'@V22W_EXP'+str(n),1)
        yield 'level'+str(n),2,f"""@V22W_LEVEL{n}(ARG,ARG:1)
#LOCALSIZE 2
SIF ARG:1 <= 0
    RETURN
ABL:ARG:{n} = ARG:1 - 1
FOR LOCAL,0,100
    LOCAL:1 = KFA_CALC_ABL_DEMAND({n},V22W_EXP{n}(0,LOCAL,ARG))
    IF EXP:ARG:LOCAL < LOCAL:1
        EXP:ARG:LOCAL = LOCAL:1
        TCVAR:ARG:(400 + LOCAL) = EXP:ARG:LOCAL
    ENDIF
NEXT
ABL:ARG:{n} = ARG:1
"""
    # The fourth branch is not an empty demand: keep both EXPLV thresholds,
    # the ordered distribution, character modifiers and conditional TCVARs.
    part = _block(a2._text(new,MISC),'SET_ABL_AND_XP_PART')
    arm = re.search(r'(?ms)^\tCASE ABL_胸\n(.*?)(?=^\tCASE )',part)
    if arm:
        table = {x:a2._columns(new,'Talent' if x=='TALENT' else x) for x in ('ABL','CFLAG','TALENT','EXP','TCVAR')}
        body = arm[1].replace('ABL:CHARA:ABL_ID','ABL:66:52').replace('GETBIT (','GETBIT(')
        body = re.sub(r'\b(ABL|CFLAG|TALENT|EXP|TCVAR):CHARA:(\w+)',lambda m:m[1]+':66:'+str(table[m[1]][m[2]]),body)
        body = body.replace('LOCAL:4 ++','LOCAL:4 += 1').replace('LOCAL:4--','LOCAL:4 -= 1')
        yield 'chest',0,'@V22W_CHEST\n#LOCALSIZE 8\nVARSET LOCAL\nABL:66:52 = 3\n'+body+'\nABL:66:52 = 4\n'


def _outfit(new):
    # Only the wedding sets are admitted. Their release data are literal
    # equipment aliases. Ordinary restoration is delegated to the host.
    src = a2._text(new,a2._C)
    sets = a2._text(new,'ERB/OBJ/CLASS/METH_衣装セット.ERB')
    aliases = {s.strip():int(n) for n,s in re.findall(r'(?m)^(\d+),([^,;\n]+)',a2._text(new,'CSV/Equip.csv'))}
    rename = {s.strip():int(n) for n,s in re.findall(r'(?m)^(\d+),([^,;\n]+)',a2._text(new,'CSV/_Rename.csv'))}
    apply = '@V22W_APPLY(ARG)\nSELECTCASE TCVAR:ARG:911\n'
    for n,count in ((5,5),(69,4)):
        block = _block(sets,'F衣装セット'+str(n))
        pairs = re.findall(r'CASE EQUIPNAME_(\w+)\s+RETURNF @"\{\[\[(\w+)\]\]\}"',block)
        if len(pairs)!=count or not re.search(r'CASE OBJKEY_名前\s+RETURNF "[^"]+"',block):
            return
        apply += f'CASE {n}\nFOR LOCAL,1,23\n    EQUIP:ARG:LOCAL = 0\nNEXT\n'
        apply += ''.join(f'EQUIP:ARG:{aliases[k]} = {rename[v]}\n' for k,v in pairs)
    apply += 'CASEELSE\nCALL CHANGE_CLOTHES(ARG,"复原衣服")\nRETURN\nENDSELECT\nCALL CTRL_CLOTHES_SET(ARG,"内衣一括設定")\nCFLAG:ARG:343 = 0\n'
    yield 'apply',1,apply
    for name,tag,argc in [('EVENT_CLOTHES_ACTIVE','active',3),('SET_EVENT_CLOTHES','outfit',4),('POP_EVENT_CLOTHES','pop',3)]:
        body = _block(src,name).replace('@'+name,'@V22W_'+tag.upper(),1)
        if tag=='outfit':
            body = body[:body.index('IF SET_ID && GETMETH_STR')]+body[body.index('IF SET_ID && SET_ID =='):]
        if tag == 'pop':
            # Arguments have already been evaluated. If this layer is not
            # ours, tail-call the original implementation on the same values.
            guard = 'IF L_DEPTH < 0'
            if body.count(guard) != 1:
                return
            body = body.replace(guard, guard+'\n    JUMP POP_EVENT_CLOTHES(C_ID,L_SOURCE,L_PARAM)')
        body = body.replace('EVENT_CLOTHING_SET_','V22W_').replace(':EVENT_CLOTHING_SET',':911')
        body = body.replace('EVENT_CLOTHES_ACTIVE(','V22W_ACTIVE(').replace('CALL CHANGE_CLOTHES(C_ID, "复原衣服")','CALL V22W_APPLY(C_ID)')
        yield tag,argc,body


def _rainbow(new):
    # Both calls start at an empty line, have no prefix/suffix, zero repeats,
    # normal direction and the default font. Keep every glyph and the newline.
    colors = re.findall(r'0x[0-9A-F]{6}',_block(a2._text(new,_VISUAL),'GET_RAINBOW'))
    if len(colors)!=12:
        return ''
    code = '@V22W_PRISM(ARGS)\n#LOCALSIZE 2\nLOCALS = %GETFONT()%\nLOCAL:1 = GETCOLOR()\nSETFONT ""\nFOR LOCAL,0,STRLENSU(ARGS)\nSELECTCASE LOCAL % 12\n'
    for i,color in enumerate(colors):
        code += f'CASE {i}\nSETCOLOR {color}\n'
    return code+'ENDSELECT\nPRINTS CHARATU(ARGS,LOCAL)\nNEXT\nSETCOLOR LOCAL:1\nSETFONT LOCALS\nPRINTL\nRETURN RESULT\n'


def prepare(new,scope,package,project_in,aliases,old):
    if package.opaque or scope.kojo_base or not (scope.native and scope.engine_ordered and scope.headers_known):
        return {}
    hooks = {(k,o.value.name) for k,(_,u) in old.items()
             if k in ('show_status','show_status_body','change_timezone') or k.startswith('add_banquet_')
             for o in u.ops if o.kind=='call' and isinstance(o.value,Call)
             and (o.value.name!='pop_event_clothes' or len(o.value.args)==3 and o.value.args[1]==3)}
    weather = (('change_timezone','change_weather') in hooks and
               any((k,'change_timezone') in hooks for k in ('show_status','show_status_body')))
    pop = any(k.startswith('add_banquet_') and e=='pop_event_clothes' for k,e in hooks)
    raw = {}
    def add(path,tag,n,body):
        key = 'v22w_'+tag
        if body and not (package.labels[key] or package.declarations[key.upper()] or _index_shadowed(key.upper(),scope) or scope.has_shared(key)):
            raw[key] = path,n,body.encode()
    add(a2.wardrobe.GARMENTS+'/CLOTHES_METH_下半身下着_ずらし可能.ERB','front',2,_front())
    add(_VISUAL,'prism',1,_rainbow(new))
    source = a2._text(new,_SOURCE)
    base = _block(source,'SOURCE_REVISION1')
    if base:
        add(_SOURCE,'base_revision',1,base.replace('@SOURCE_REVISION1','@V22W_BASE_REVISION',1)+'RETURNF 0\n')
    rev = _block(source,'SOURCE_REVISION2')
    if rev and 'ENDSELECT' in rev:
        add(_SOURCE,'revision',1,rev.replace('@SOURCE_REVISION2','@V22W_REVISION',1)+'RETURNF 0\n')
    for p,stream in ((a2._W,_weather(new)),(MISC,_levels(new)),(a2._C,_outfit(new))):
        try:
            for tag,n,body in stream:
                if p==a2._W and not (weather and support._saved(scope,'WIND_VELOCITY')):
                    break
                if p==a2._C and not pop:
                    break
                if tag.upper() in _CHANNELS:
                    tag += '_store'
                add(p,tag,n,body)
        except (Invalid,ValueError,KeyError):
            continue
    view = kc.helper_symbols(scope,[(k,b) for k,(_,_,b) in raw.items()])
    view = replace(view, methods=frozenset(view.methods)|{'v21a2_region','kfa_calc_abl_demand'})
    result = {}
    for key,(path,n,b) in raw.items():
        try:
            group = project_in(b,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except (Invalid,Unsupported):
            continue
        if len(group)!=1:
            continue
        u, = group
        if u.name==key and not u.prefix_calls and kc.auxiliary_frame(u) and len(u.params)==n and bool(u.method)==(b'#FUNCTION' in b):
            result[key]=path+'#'+key,b,u
    return result


def project(raw,requests,held,scope,ports):
    lines = None
    methods = set()
    for r in requests:
        k = r['name'].casefold()
        if k in held or r['conflict']:
            continue
        tag = a2._KIND.get(k)
        if k=='k43_aiaizhihou' and r['actor']==43:
            tag='revision'
        if tag not in ('weather','gain','rain','front','ability','revision','outfit'):
            continue
        if _PINS.get(k)!=(r['path'],r['line'],r['raw_hash']):
            continue
        if lines is None:
            lines = raw.decode('utf8').split('\n')
        for i in range(r['line'],min(r['end'],len(lines))):
            code = lines[i].partition(';')[0].strip()
            out = code
            if tag=='weather':
                m = re.fullmatch(r'CALL\s+(?:QOL_FORCESET_REGION_(WEATHER|RAINBOW|WIND_VE)_SYSTEM|V21A2_(WEATHER|RAINBOW|WIND_VE))(?:\(\))?',code,re.I)
                if m and 'v21a2_region' in ports and {'v22w_load','v22w_refresh'} <= ports.keys():
                    key = 'v22w_'+(m[1] or m[2]).lower()+'_store'
                    if key in ports:
                        out='CALL '+key.upper()
            elif tag=='front' and 'v22w_front' in ports and code.startswith('SIF '):
                expr=code[4:].strip()
                prior='(GROUPMATCH(EQUIP:TARGET:6,'+a2.forms.FRONT+') || (EQUIP:TARGET:6 == 18 && GROUPMATCH(TARGET,10,43)))'
                if a2.forms._FRONT.fullmatch(expr) or expr in (prior,'V21A2_FRONT(TARGET,EQUIP:TARGET:6)'):
                    out='SIF V22W_FRONT(TARGET,EQUIP:TARGET:6)'
                    methods.add('v22w_front')
            elif tag=='rain' and 'OUTROOF(' in code and not scope.has_shared('GMF_ROOMDATA'):
                # The ordinary host already owns OUTROOF (home, guest room,
                # road 9 and outing attributes). Bind the area's rain query
                # independently, even if A2 already changed the expression.
                if 'v21a2_rain' in ports and 'v21a2_region' in ports:
                    out=out.replace('IS_NO_RAIN(AT_AREA(MASTER))','V21A2_RAIN()')
                    if 'V21A2_RAIN()' in out:
                        methods.add('v21a2_rain')
            elif tag=='revision' and 'v22w_revision' in ports and not code.startswith('PRINT'):
                out=re.sub(r'\bSOURCE_REVISION2(?=\()', 'V22W_REVISION',code,flags=re.I)
                if out!=code:
                    methods.add('v22w_revision')
            elif tag=='gain' and 'v22w_prism' in ports and re.fullmatch(r'CALL PRINT_RAINBOW2L\("[^"%{}]+"\)',code):
                out=code.replace('PRINT_RAINBOW2L','V22W_PRISM')
            elif tag=='ability' and k=='kojo_option_k66_result_1':
                m=re.fullmatch(r'CALL (?:SET_ABL_AND_XP|V21A2_LEVEL_\d+)\((?:66|\[\[幽々子\]\]),\s*(?:ABL_)?(\w+),\s*(\d+)\)',code,re.I)
                if m:
                    n=int(m[1]) if m[1].isdecimal() else a2._LEVEL.get(m[1])
                    if n in (3,11,12) and 'v22w_level'+str(n) in ports:
                        out=f'CALL V22W_LEVEL{n}(66,{m[2]})'
                    elif n==52 and m[2]=='4' and 'v22w_chest' in ports:
                        out='CALL V22W_CHEST'
            elif tag=='outfit' and {'v22w_outfit','v22w_pop','v22w_apply','v22w_active'}<=ports.keys():
                m=re.fullmatch(r'CALL (?:SET_EVENT_CLOTHES|V21A2_OUTFIT)\((MASTER|TARGET),\s*(5|69|\[\[白无垢\]\]),\s*(?:3|事件换装来源_宴会),\s*31\)',code)
                if m:
                    out=f'CALL V22W_OUTFIT({m[1]},{5 if m[2]=="5" else 69},3,31)'
            if out!=code:
                lines[i]=lines[i].replace(code,out,1)
    if methods:
        # Every entry here is already a typed numeric service in ports.
        scope=replace(scope,methods=frozenset(scope.methods)|methods)
    return (raw if lines is None else '\n'.join(lines).encode()),scope


def connect(edges):
    for x in _CHANNELS:
        k='v22w_'+x.lower()+'_store'
        if k in edges:
            edges[k].add('v22w_load')
    if 'v22w_outfit' in edges:
        edges['v22w_outfit'].add('v22w_pop')


def install(build,selected):
    weather='v22w_load' in selected
    outfits='v22w_outfit' in selected
    if not weather and not outfits:
        return build
    files=dict(build.files)
    seen=set()
    for path,group in build.files.items():
        revised=[]
        for u in group:
            ops=[]
            for op in u.ops:
                edge=op.value if op.kind=='call' and isinstance(op.value,Call) else None
                if outfits and u.name.startswith('add_banquet_') and edge and edge.name=='pop_event_clothes' and len(edge.args)==3 and edge.args[1]==3:
                    # A wedding layer belongs to this overlay, other banquet
                    # participants retain the original dispatch and return.
                    ops.extend((Op('select',edge.args[2],op.at),Op('case',(31,),op.at),
                                Op('call',Call('v22w_pop',edge.args),op.at),Op('default',None,op.at),
                                op,Op('end-select',None,op.at)))
                    seen.add('pop')
                    continue
                ops.append(op)
                if not weather or not edge:
                    continue
                if u.name in ('show_status_body','show_status') and edge.name=='change_timezone':
                    ops.append(Op('call',Call('v22w_load',(Slot('RESULT',(0,)),)),op.at))
                    seen.add('load')
                if u.name=='change_timezone' and edge.name=='change_weather':
                    ops.append(Op('call',Call('v22w_refresh',(Slot('RESULT',(0,)),)),op.at))
                    seen.add('refresh')
            revised.append(replace(u,ops=tuple(ops)) if tuple(ops)!=u.ops else u)
        files[path]=tuple(revised)
    if (weather and not {'load','refresh'}<=seen) or (outfits and 'pop' not in seen):
        raise Invalid('v22w-no-producer-or-consumer:'+str(sorted(seen)))
    return replace(build,files=files)
