"""Isolated adapters for the ten finish/B actor numbers. No change to the base loader."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_fairies as fair, kojo_relations as rel, kojo_calls as kc
from .compiler import lower, Private, PrivateText
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Slot, SharedTextSlot, Literal, Format, Invalid, calls

ACTORS = {5,6,7,17,47,49,54,60,120,139}
HEADER = 'zz-kojo-delta/u-b.erh'
SCRIPT = 'zz-kojo-delta/99991.erb'
HOME = 'ERB/イベント関連/妊娠関連/'
BIRTH = HOME+'BIRTH.ERB'
# 4.981 CFLAG.als:301-303. These are distinct saved cells on the original
# character, not derived values. In particular births != babies in the last litter.
PREGNANCY_COUNTS = {'WithChildCount': ('孩子数', 9170), 'BirthEventsCount': ('出生事件数', 9171),
                    'LatestChildCount': ('LatestChildCount', 9172)}


def pregnancy_scope(scope):
    """Expose 4.981 count names only where the installed CFLAG table proves the same columns."""
    names = scope.names
    bindings = {}
    for alias, (primary, column) in PREGNANCY_COUNTS.items():
        key = 'CFLAG', alias
        existing = names.get(key)
        original = names.get(('CFLAG', primary))
        if any(row.number != column for row in (existing, original) if row is not None):
            raise Invalid('conflicting pregnancy count column: ' + alias)
        if existing is None and original is not None:
            bindings[key] = original
    return replace(scope, names=names | bindings) if bindings else scope


def pregnancy_reads(symbols, actor=None):
    """Bind the three live native reads together; missing old-save/schema evidence is not zero."""
    from .terms import slot
    symbols = pregnancy_scope(symbols)
    if not all(('CFLAG', name) in symbols.names for name in PREGNANCY_COUNTS):
        return None
    prefix = 'CFLAG:' if actor is None else f'CFLAG:{actor}:'
    return {name: slot(prefix + name, symbols) for name in PREGNANCY_COUNTS}


GROW = HOME+'出産経過.ERB'
ORIGINS = {BIRTH:'73a96094b529b6b7b1d11dedbf5678731e6fc2ec63cf2f6a4c9d91e0437fcba8',
           GROW:'7c3acee1826a2e206d21a2626932dd4c701389aaab0a17c13bb2dff32250a4d0'}
COMMON = 'ERB/COMMON.ERB'
PRINT = 'ERB/魔改内容/PRINT系/Print_&_Input.ERB'
SYN = 'ERB/魔改内容/TRANSLATION/SYNONYMS_CN.ERB'
SEX = 'ERB/fromEN/SEX_CONSTANTS.ERH'
TAGS = ('ERB/DIM.ERH','ERB/Headers/FESTIVAL_TAGS.ERH','ERB/Headers/CHILDACT_TAGS.ERH','ERB/Headers/EQUIPNAME_TAGS.ERH','ERB/Headers/STONE_TAGS.ERH',SEX)
_MAP = {'命莲寺境内':'命蓮寺境内','大图书馆':'大図書館','古木的大树':'古木的大樹','雾雨魔法店':'霧雨魔法店',
        '人偶的洋馆':'人偶的洋館','无缘冢':'無縁塚','白玉楼庭院':'白玉楼庭','旧地狱街道':'旧地獄街道','旧地狱温泉':'旧地獄温泉','废洋馆':'廃洋館',
        '倒垂的柳树下':'倒垂的柳樹下','广场':'広場','长屋街':'長屋街','雾之湖':'霧之湖','正门':'正門','兔的洞穴':'兎的洞穴',
        '无名之丘':'無名之丘','太阳花田':'太陽花田','地狱':'地獄','山麓树海':'山麓樹海','玄武之泽':'玄武之澤',
        '绝景之丘':'絶景之丘','幻想风穴':'幻想風穴','地狱的深道':'地獄的深道','地灵殿':'地霊殿','静海':'寧靜海'}


def text(root,path):
    return _read(root,path).decode('utf-8-sig').replace('\r\n','\n')


def require(ok,detail):
    if not ok:
        raise ValueError('finish/B: '+str(detail))


def header(new):
    # Keep the producer's real ten-slot ring; slot 0 is not a child. Save the
    # independent flag on the character so swapping character indices is safe.
    src = text(new,'ERB/fromEN/TR_VARS.ERH')
    require(re.search(r'#DIM CHARADATA SAVEDATA CHILD_INDEPENDENT,\s*MAXCHILD \+ 1\b',src),'independent')
    parsee = text(new,fair.ROOT+'060 Parsee [パルスィ]/Parsee/K60_2C_PARSEEDIM.ERH')
    require('#DIM SAVEDATA ParseeRants, 5' in parsee and '#DIM SAVEDATA nParseeLoversBrokenUpWith' in parsee,'Parsee state')
    require('CFLAG:ARG:BirthEventsCount++' in text(new,BIRTH),'birth events')
    a=text(new,ALICE)
    require(all(re.search(r'(?m)^#DIM CONST K17C_'+k+r'\s*=\s*'+v+r'\b',a) for k,v in
                [('人形','0,K17C_上海,K17C_蓬莱'),('上海','1'),('蓬莱','2'),('受向妄想数','7'),('攻向妄想数','7'),
                 ('妄想,K17C_妄想种类数','K17C_受向妄想数,K17C_攻向妄想数')]),'Alice arrays')
    # Native shared numeric initializers use inferred size. Both tables are
    # read-only in all projected routines (private, no writer or SAVEDATA).
    return (b'#DIM KFB_DOLL = 0, 1, 2\n#DIM KFB_TOPICS = 7, 7\n'
            b'#DIM CHARADATA SAVEDATA KFB_INDEPENDENT, 11\n'
            b'#DIM CHARADATA SAVEDATA KFB_BIRTHS, 1\n'  # Reserved legacy save slot; no reader/writer.
            b'#DIM CHARADATA SAVEDATA KFB_INITIAL, 6\n'
            b'#DIM SAVEDATA KFB_RANTS, 5\n#DIM SAVEDATA KFB_BREAKUPS\n'
            b'#DIM CHARADATA SAVEDATA KFB_STANDING, 1\n'
            b'#DIM CHARADATA SAVEDATA KFB_STRONG, 1\n'
            b'#DIM KFB_ROLL\n#DIM KFB_LINES\n')


def fields(raw,pos):
    s = Symbols(native=True,engine_ordered=True,macro_names=set())
    s.header(HEADER,raw,strict=True,source=pos)
    require(len(s.shared)==len(raw.splitlines()) and all(k.startswith('KFB_') for k in s.shared),'fields')
    return s.shared


def append(build,sources,decl):
    require(HEADER not in sources and build.manifest[-1].path < HEADER,'header-order')
    scope = rel._extend(build.symbols,fields(decl,len(build.manifest)))
    sources[HEADER]=decl
    return replace(build,symbols=scope,manifest=(*build.manifest,rel._source(HEADER,decl)))


def verify_layout(build,new):
    decl=header(new)
    tail=list(fields(decl,len(build.manifest)-1).items())
    actual=list(build.symbols.shared.items())
    require(build.manifest[-1]==rel._source(HEADER,decl) and actual[-len(tail):]==tail
            and not (dict(actual[:-len(tail)]).keys() & dict(tail).keys()),'layout')
    return replace(build,manifest=build.manifest[:-1],symbols=replace(build.symbols,shared=dict(actual[:-len(tail)])))


def child_update(birth):
    return ('SIF INRANGE(NO:ARG, 5, 7) && INRANGE(CHILDNUM, 1, 10)\n'
            '    KFB_INDEPENDENT:ARG:CHILDNUM = '+str(int(not birth)))


def writer(path,raw):
    require(sha256(raw).hexdigest()==ORIGINS[path],path)
    birth=path==BIRTH
    anchor=('CHILD_BIRTHDAY:ARG:CHILDNUM = DAY' if birth else 'CALL 自立先選定(ARG, CHILDNUM)').encode()
    require(raw.count(anchor)==1,'child writer')
    nl=b'\r\n' if b'\r\n' in raw else b'\n'
    patch=child_update(birth).encode().replace(b'\n',nl)
    insert=anchor+nl+patch if birth else patch+nl+anchor
    return raw.replace(anchor,insert)


def install(build,sources,scope,decl):
    files=dict(build.files); manifest=list(build.manifest)
    view=rel._extend(scope,fields(decl,0))
    for path in ORIGINS:
        data=writer(path,sources[path])
        group=lower(data,author=False,aliases=dict(build.profile.aliases),symbols=view)
        errors=[(u.name,e.code,e.at.line) for u in group for e in u.issues]
        require(not errors and [u.name for u in group]==[u.name for u in files[path]],(path,errors[:3]))
        manifest[next(i for i,v in enumerate(manifest) if v.path==path)]=rel._source(path,data)
        sources[path]=data; files[path]=group
    return replace(build,manifest=tuple(manifest),files=files)


def labels(old,new):
    before=text(old,TAGS[0]); after=text(new,TAGS[0]); result={}
    require(all(re.search(r'(?m)^#DIMS? CHARADATA SAVEDATA '+k+r',\s*11\b',before)
                for k in ('CHILDNAME','CHILD_BIRTHDAY','CHILD_ACT')),'child capacity')
    meal=fair.COM+'日常系/COMF414 食事を取る.ERB'
    require('STRCOUNT(DISH_TASTE, TASTE_不新鲜了 + "/")' in text(new,meal) and
            'STRCOUNT(DISH_TASTE, "劣化/")' in text(old,meal),'freshness producer')
    focus=rel._block(text(new,'ERB/fromEN/Addition/Group Dates/MOREDATES_HELPERS.ERB'),'IS_DATE_FOCUS_IN')
    require('FINDELEMENT(LIST, FLAG:约会的对象)' in focus and 'RETURNF L_FOUND > -1' in focus and
            all('73,约会的对象' in text(root,'CSV/FLAG.csv') for root in (old,new)),'date focus')
    fill=rel._block(text(new,'ERB/イベント関連/AFTER_AFFAIR.ERB'),'SOAKED_OR_NOT')
    require(all(f'充填率(角色编号,{i},1)' in fill for i in (1,2)) and fill.count('充填率 = 30')==2,'accumulated fill')
    fish=text(old,fair.COM+'外出系/COMF621 釣りをする.ERB')
    catches=re.findall(r'(?m)^\s*RETURNF\s+([^;\n]+)',rel._block(fish,'FISHING_CATCH'))
    require(catches and all(n.strip().isdigit() and (int(n)<=60 or int(n) in (606,609,643,706))
                            for n in catches),'catch domain')
    for k,v in _MAP.items():
        match=re.search(r'(?m)^#DIM CONST '+k+r'\s*=\s*(\d+)\b',after)
        if match and re.search(r'(?m)^#DIM CONST '+v+r'\s*=\s*'+match[1]+r'\b',before):
            result[k]=match[1]
    for path in TAGS:
        data=after if path==TAGS[0] else text(new,path)
        for k,v in re.findall(r'(?m)^#DIMS? CONST ((?:OPR|EQUIPNAME|CHILDACT|STONE|FESTIVAL|POSE)_\w+)\s*=\s*("[^"\r\n]*"|\d+)',data):
            result[k]=v
    ages=dict(re.findall(r'(?m)^#DIM CONST (CHILD_\w+)\s*=\s*(\d+)\b',after))
    for name in ('よちよち','語彙','自立前','自立','就学','喋る','玩具','しつけ','離乳','つかまり立ち'):
        result['CHILD_'+name]=ages['CHILD_'+name]
    result['MAXCHILD']='10'
    equip={s.split(',')[1]:s.split(',')[0] for s in text(new,'CSV/Equip.csv').splitlines() if re.match(r'^\d+,',s)}
    legacy={s.split(',')[0]:s.split(',')[1] for s in text(old,'CSV/Equip.csv').splitlines() if re.match(r'^\d+,',s)}
    result['slots']={k:equip[v[1:-1]] for k,v in result.items() if k.startswith('EQUIPNAME_')
                     and v[1:-1] in equip and equip[v[1:-1]] in legacy}
    # Use the document's real numeric aliases; reject polysemous absent entries.
    names={}
    for no,key in re.findall(r'(?m)^\s*(\d+)\s*,\s*([^\s,;]+)',text(new,'CSV/_Rename.csv')):
        if int(no)<=160:
            names.setdefault(key,set()).add(int(no))
    result['aliases']={k:next(iter(v)) for k,v in names.items() if len(v)==1}
    return result


def grant(index,eligible,unique,methods):
    # The three selectors were proved together by fair.share. These are
    # direct calls into one common family file; no caller loses a needs edge.
    extra={k for k in index.keys() & eligible if k.startswith('tf26_') and unique[k]==1
           and kc._book(index[k])==fair.BOOKS[5] and index[k]['status']=='added'
           and index[k]['path']==fair.TF+'FAMILY_CONTEXT.ERB'}
    for k,raw in methods[fair.BOOKS[5]]:
        if k in extra and b'#FUNCTION' in raw.upper():
            for i in (6,7):
                methods[fair.BOOKS[i]].append((k,raw))
    # Unlike the base common edge, the childcare pages also call the name
    # method from auxiliary procedures. fair.share has already proved its owner.
    require('tf_player_name' in eligible and unique['tf_player_name']==1,'name method')
    return extra | {'tf_player_name'}


_TAG = re.compile(r'"[^"\r\n]*"|\b(?:OPR|EQUIPNAME|CHILDACT|STONE|FESTIVAL|POSE|CHILD)_\w+\b|\bMAXCHILD\b|\b(?:'+'|'.join(_MAP)+r')\b')
_CHILD = re.compile(r'\bCHILD_INDEPENDENT:(\w+):(\w+)')
_DAD = re.compile(r'\bCHILD_DADDY:(\w+):(\w+)')


def family(line,tags):
    # Only the ordinary pregnancy system exists in this host. In 4.981
    # PREGNANCY_NESTER requires USE_EXPANDED_PREGNANCY_OPTIONS. In ordinary
    # play pregnancy progress lives in CFLAG, never the repurposed TALENT 311.
    line=re.sub(r'\s*\|\| TALENT:(?:TF_N|[567]):NESTING\b','',line)
    line=re.sub(r'\bTALENT:(?:(?:TF_N|[567]):)?NESTING \|\| ','',line)
    line=re.sub(r' && !TALENT:TF_N:NESTING\b','',line)
    line=_DAD.sub(r'CFLAG:\1:(880 + \2)',line)
    line=_CHILD.sub(r'KFB_INDEPENDENT:\1:\2',line)
    line=re.sub(r'%(OPR_\w+)%',lambda m:tags[m[1]][1:-1] if m[1] in tags else m[0],line)
    return line


def project(raw,book,state):
    if not book or book[0] not in ACTORS:
        return raw
    tf=book in fair.BOOKS.values()
    actor=book[0]
    tags=state['tags']
    if actor==49 and book[1]!='古明地觉TOKI':
        state={**state,'renames':{}}
    def adapt(row):
        line,sep,comment=row.partition(';')
        h=line.lstrip()
        if actor==139 and re.match(r'#DIM DYNAMIC \w+耳组\s*=',h):
            return local(line,actor,state)+sep+comment
        if not h or h.startswith('#') or h.startswith('[') and not h.startswith('[['):
            return row
        if book[:2] in ((17,'アリス'),(49,'古明地觉TOKI')):
            # The private verified equipment entries default ARG to -1 and
            # then assign TARGET, exactly like the no-actual-argument calls.
            line=re.sub(r'^(\s*CALL\s+)MESSAGE_EQUIP_COM(11|12)(\s*)$',r'\1KJ98_EQUIP\2(TARGET)\3',line)
        if actor==139 and not h.startswith(('DATA','PRINT')):
            line=line.replace('STRCOUNT(DISH_TASTE, TASTE_不新鲜了 + "/")','STRCOUNT(DISH_TASTE, "劣化/")')
        if actor==60 and h.startswith('PRINT'):
            line=re.sub(r'(TEQUIP:TARGET:体位\s*==\s*)(POSE_\w+)',
                        lambda m:m[1]+tags.get(m[2],m[2]),line)
        if 'GET_TALENTNAME(' in line:
            line=re.sub(r'\bGET_TALENTNAME(?=\(\s*(?:14|62|72|81|105|121)\s*,\s*(?:-?\d+|TALENT:47:105)\s*\))','KFB_TALENT',line)
        if 'FESTIVAL(' in line and not h.startswith('@'):
            line=re.sub(r'\bFESTIVAL\(\)', 'KFB_FESTIVAL()',line)
        if actor==47:
            line=re.sub(r'\bAEGI_F\(\)','KFB_AEGI_F()',line)
        if actor==17:
            line=re.sub(r'GETNUM\(EQUIP,\s*(EQUIPNAME_\w+)\)',lambda m:tags['slots'].get(m[1],m[0]),line)
            # The new table does not contain 上半身１. GETNUM returns -1 for a missing name.
            line=line.replace('GETNUM(EQUIP,"上半身１")','(-1)')
        if not h.startswith(('PRINT','DATA','DEBUGPRINT','HTML_PRINT')):
            if tf:
                line=family(line,tags)
            if not h.startswith('@'):
                line=_TAG.sub(lambda m:tags.get(m[0],m[0]) if tf or not m[0].startswith(('MAXCHILD','CHILD_')) else m[0],line)
        line=local(line,actor,state)
        return line+sep+comment
    encoding='utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
    return '\n'.join(adapt(line) for line in raw.decode(encoding).split('\n')).encode(encoding)


_NAMES={'勇仪':64,'勇儀':64,'龍':140,'果':42,'文':29,'椛':65,'慧音':67,'麟':160,'帕露西':60,'パルスィ':60}
_LOCALS={'ITEM:振动棒':'ITEM:4','ITEM:肛用振动棒':'ITEM:5','ITEM:阴蒂夹':'ITEM:2','ITEM:乳头夹':'ITEM:10',
         'ITEM:营养强化剂':'ITEM:518','TALENT:MASTER:让妖精怀孕':'TALENT:MASTER:261','ITEM:穿戴式假阴茎':'ITEM:12','ITEM:精力剂『天元凸破』':'ITEM:506','ITEM:兔符「开运大纹」':'ITEM:130','ITEM:甜品食材':'ITEM:84','ITEM:鱼':'ITEM:707','ITEM:好吃的鱼':'ITEM:708','TALENT:PLAYER:器用な指':'TALENT:PLAYER:51',
          'BASE:49:胸围':'BASE:49:22','BASE:49:腰围':'BASE:49:23','BASE:49:臀围':'BASE:49:24',
          'TCVAR:Ｖ絶頂経験':'TCVAR:407','TRAINNAME:T410扫除':'TRAINNAME:410'}
_METHODS=('FIND_LOVER','LOVER_COUNT','IS_MALE','IS_FEMALE','IS_FUTA','HAS_PENIS','HAS_VAGINA','IS_DOUTEI','IS_VIRGIN',
          'THINKS_IS_VIRGIN','MASTER_IS_VIRGIN','EXPOSURE_CHARA_IS_SHY','HETEROSEX','SPLIT_G','MATCH_SPLIT','COND_STR','SPLIT_M')
_EXTRA=('ORGASM_COUNT','PLURAL_PANTIES','SPLIT_SINGLE','SPLIT_CHECK','SLUR','IS_CHILD')
_POSE=('IS_STANDING_SEX','CAN_NORMAL_SEX','CAN_STANDING_SEX')
_STAT='ERB/ステータス計算関連/TRACHECK_ABLUP.ERB'
_INPUT='ERB/コマンド関連/USERCOM.ERB'
_MENU='ERB/コマンド関連/USERCOM_コマンド表示処理.ERB'
_USER='IF RESULT == -9118 && TARGET != MASTER && NO:TARGET == 47 && CFLAG:TARGET:317\n    KFB_STANDING:TARGET:0 = !KFB_STANDING:TARGET:0\n    RETURN -1\nENDIF'
_SHOW='IF TARGET != MASTER && NO:TARGET == 47 && CFLAG:TARGET:317\n    PRINTBUTTON "[站立式]", -9118\n    PRINTPLAIN =\nENDIF'


def standing(new):
    # Do not overwrite old TALENT:223 or CFLAG:9118. The release's permanent
    # trait comes from the character initialization table or SOURCE_ABLUP.
    init=text(new,'ERB/fromEN/Addition/ADD_EXTENDED_TRAITS.ERB')
    numbers=re.findall(r'(?ms)^@ADD_EXTENDED_TRAITS_SET_(\d+)\(ARG\)[^@]*?\nCALL ADD_EXTENDED_TRAIT_力持ち\(ARG, 1\)',init)
    require(len(numbers)==16 and 'CFLAG:TARGET:ABS(RESULT) = !CFLAG:TARGET:ABS(RESULT)' in text(new,_INPUT),'standing')
    innate='(PLAYER > 0 && GROUPMATCH(NO:PLAYER,'+','.join(numbers)+'))'
    src=text(new,'ERB/fromEN/Addition/ADD_STANDING_SEX.ERB')
    for name in _POSE:
        s=rel._block(text(new,'ERB/fromEN/SYS_FUNCTIONS.ERB') if name==_POSE[0] else src,name)
        yield (s.replace('CFLAG:STANDING_TOGGLE','KFB_STANDING:TARGET:0').replace(':イタズラ',':331')
               .replace('ITEM:气垫床','ITEM:20').replace('TALENT:PLAYER:力持ち','(KFB_STRONG:PLAYER:0 || '+innate+')'))


def stance_writers(old,new):
    from . import kojo_touch as touch
    current=text(new,_STAT)
    start=current.index('IF ABL:ARG:腰 >= 4 && ABL:ARG:戦闘能力 >= 4 && !TALENT:ARG:大力士')
    raw=current[start:current.index('\nENDIF',current.index('IF EXP:ARG:伐採経験 >= 1000 && !TALENT:ARG:大力士',start))+6]
    require(raw.count('TALENT:ARG:大力士 = 1')==2,'training')
    # Only carry the flag used by #47. Do not emit the extra global event or
    # change the default UI, game rules, or level-up messages for other actors.
    state='\n'.join(x.replace('TALENT:ARG:大力士','KFB_STRONG:ARG:0') for x in raw.splitlines()
                    if x.strip().startswith(('IF ','TALENT:','ENDIF')))
    require(sha256(_read(old,_STAT)).hexdigest()=='b4fd8fb087537252495d2d7e4b8d92b015780c7fa2ba918f346438b2c82eb18f','training writer')
    return {_INPUT:(rel.project(_INPUT,_read(old,_INPUT),new),'$LOOP_USERCOM',_USER,True),
            _MENU:(touch.project(_MENU,_read(old,_MENU),new),'CALL 过滤器表示',_SHOW,True),
            _STAT:(_read(old,_STAT),'IF !TALENT:ARG:調合知識 && TALENT:ARG:調合Lv >= 3 && ABL:ARG:教養 >= 3',state,False)}


def menu(build,sources,old,new,decl,scope,touch):
    from . import kojo_touch
    writes=stance_writers(old,new)
    files,manifest=dict(build.files),list(build.manifest)
    for path,(prior,where,code,after) in writes.items():
        anchor=where.encode();nl=b'\r\n' if b'\r\n' in prior else b'\n'
        require(prior==sources[path] and prior.count(anchor)==1,'stale writer '+path)
        code=code.encode().replace(b'\n',nl)
        raw=prior.replace(anchor,anchor+nl+code if after else code+nl+anchor)
        view=scope if path==_INPUT else build.symbols
        if path==_MENU:
            view=kojo_touch.extend(view,touch[1]);view=methods(view,touch[0])
        view=rel._extend(view,fields(decl,0))
        group=lower(raw,author=False,aliases=dict(build.profile.aliases),symbols=view)
        errors=[(u.name,e.code,e.at.line) for u in group for e in u.issues]
        require(not errors and [u.name for u in group]==[u.name for u in files[path]],(path,errors[:3]))
        manifest[next(i for i,v in enumerate(manifest) if v.path==path)]=rel._source(path,raw)
        sources[path]=raw;files[path]=group
    return replace(build,manifest=tuple(manifest),files=files)


_CALENDAR='ERB/イベント関連/祭日イベント.ERB'
_VOICE='ERB/口上・メッセージ関連/AUTO_AEGI.ERB'
_PRINT=('HPH_PRINT','PRINT_STR','PRINT_STRL','PRINT_STRW')
_STYLE=('DIGIT_GROUP','CAP_PROCESS','CAPITALIZE','UNCAPITALIZE','RAND_CAP','CAP_WORD','BL')
_SYN=('KISS_CN','RANDKISS_CN','MOAN_CN','GROAN_CN','RANDLIPS_CN','FSYN_CN')
_RENAME=re.compile(r'\b('+'|'.join(_METHODS+_EXTRA+_POSE+_PRINT+_STYLE+_SYN+('ARTICLE','ARTICLE_PANTIES','PERCENT','GET_BUSTSIZE','STRING_ENDS_IN'))+r')(?=\s*\(|\s*,)')


def local(line,actor,state):
    if actor not in (17,49,47,54,60,120,139):
        return line
    if '[[' in line:
        aliases=state['tags']['aliases'] | _NAMES
        line=re.sub(r'\[\[(\w+)\]\]',lambda m:str(aliases[m[1]]) if m[1] in aliases else m[0],line)
    if ':' in line:
        for key,v in _LOCALS.items():
            if key in line:
                line=line.replace(key,v)
    if actor==17:
        line=re.sub(r'\bK17C_人形(?=[:,])','KFB_DOLL',line)
        line=re.sub(r'\bK17C_妄想(?=:)','KFB_TOPICS',line)
    if actor==54:
        line=re.sub(r'^(\s*(?:GOTO\s+|\$))([^\s!！]+[!！]\w+)(\s*)$',
                    lambda m:m[1]+'KFB_'+sha256(m[2].encode()).hexdigest()[:14]+m[3],line)
    if actor==17 and 'k17_date_hitogomi_message' in state.get('renames',{}):
        line=re.sub(r'\bK17_DATE_HITOGOMI_MESSAGE\b','KFB_K17_DATE_HITOGOMI_MESSAGE',line)
    if actor==49 and 'train_message1' in state.get('renames',{}):
        line=re.sub(r'(?i)\b(?:TRAIN_MESSAGE1|MESSAGE1_COM\d+)\b',lambda m:state['renames'].get(m[0].casefold(),m[0]),line)
        line=line.replace('下半身内衣チェック(', 'KFB_LOWER_CHECK(')
        line=line.replace('ITEMNAME_TR(', 'KFB_ITEMNAME_TR(')
        line=line.replace('TRYCCALLFORM MESSAGE1_COM{SELECTCOM}','TRYCCALLFORM KFB_MESSAGE1_COM{SELECTCOM}')
    if actor==120:
        line=re.sub(r'\bITEMNAME_TR\(', 'KFB_ITEMNAME_TR(',line)
        line=line.replace('ITEM_EXPLANATION(TFLAG:193)','KFB_CATCH_DESCRIPTION(TFLAG:193)')
    if actor==60:
        # PARSE with a single CJK word takes SPECIAL_VERBS' miss, then
        # CONJUGATOR(:s,1) -> VERBT_SIMPLE, including its literal final s.
        line=re.sub(r'\bPARSE\("([一-鿿]+)"(?:,\s*1)?\)',r'KFB_PARSE_WORD("\1")',line)
        line=line.replace('PRINT_CLIT()', 'KFB_PRINT_CLIT()')
        line=re.sub(r'\bSOAKED_OR_NOT\("([VA])_SEMINAL"\)',
                    lambda m:'(J98_充填率(TARGET,'+('1' if m[1]=='V' else '2')+',1) >= 30)',line)
        for n,key in enumerate(PARSEE_FIELDS):
            line=re.sub(r'\bCFLAG:(?:(TARGET|60):)?K60EN_PARSEE_'+key+r'\b',lambda m:'KFB_INITIAL:'+(m[1] or 'TARGET')+':'+str(n),line)
        line=re.sub(r'\bParseeRants\b','KFB_RANTS',line)
        line=re.sub(r'\bnParseeLoversBrokenUpWith\b','KFB_BREAKUPS',line)
    if actor in (60,139):
        line=re.sub(r'\bgLineCount\b','KFB_LINES',line)
    if actor in (47,60,120,139) and '@"' in line:
        line=line.replace('+++','%CALLNAME:MASTER%')
    if actor in (47,60,120,139,54,17):
        # Only the one-literal Chinese default calls use the projected pool.
        def named(m):
            if m[1]=='FSYN_CN' and not re.match(r'\(\s*"(?!胸部_describe|假阳具)[一-鿿]+(?::[a-z]+)?"\s*\)',line[m.end():]):
                return m[0]
            return 'KFB_'+m[1]
        line=_RENAME.sub(named,line)
    if actor==139:
        line=re.sub(r'\bIS_DATE_FOCUS_IN\((\w+耳组)\)',r'(FLAG:73 && FINDELEMENT(\1,FLAG:73) > -1)',line)
        line=line.replace('FIND_AROUND(知り合い)','KFB_AROUND()')
        line=re.sub(r'\bTCVAR:((?:MASTER:)?)([ＣＶＡＢＭ])絶頂経験\b',lambda m:'TCVAR:'+m[1]+str(dict(zip('ＣＶＡＢＭ',[406,407,408,409,490]))[m[2]]),line)
        line=re.sub(r'\bIS_IN_BUILDING\(854(?=[,)])','KFB_IN_854(854',line)
        line=re.sub(r'(?i)(?<!\w)K139_\w+',lambda m:state.get('renames',{}).get(m[0].casefold(),m[0]),line)
    return line


def methods(scope,raw):
    return kc.helper_symbols(scope,[(m[1].casefold(),m[0].encode()) for m in re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)',raw.decode())])


PARSEE=fair.ROOT+'060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB'
PARSEE_FIELDS=('STARTING_VIRGINITY','STARTING_GENDER','STARTING_GENITALS',
               'MASTER_STARTING_AGE','MASTER_STARTING_GENDER','TEMP_LOVE_HOTEL_PERMISSION')


def parsee(new):
    raw=_read(new,PARSEE)
    require(sha256(raw).hexdigest()=='53d2d6634f3dab682a6f0148c91b02c6021d02b618d8f77f11e91d637d1f7620','Parsee event')
    s=raw.decode('utf-8-sig').replace('\r\n','\n')
    meet=rel._block(s,'M_KOJO_EGG_ENCOUNTER_K60')
    before=rel._block(s,'K60_BEFORETRAIN')
    a=meet.index('CFLAG:K60EN_PARSEE_STARTING_VIRGINITY =')
    b=meet.index('DEBUGPRINTFORML',a)
    c=before.index('IF GETBIT(CFLAG:[[パルスィ]]:K60EN_PARSEE_TEMP_LOVE_HOTEL_PERMISSION, 0)')
    require('VARSET ParseeRants, -1' in meet,'rants')
    src=('@KFB_INITIALIZE\n'+meet[a:b]+'VARSET ParseeRants, -1\nRETURN RESULT\n'
         '@KFB_MORNING\n'+before[c:before.index('ENDIF',c)+5]+'\nRETURN RESULT\n')
    return '\n'.join(local(t.replace(':既成事実 ',':1 '),60,{'tags':{'aliases':{}}}) for t in src.split('\n'))


def parsee_send(raw,selected):
    # Keep the existing SEND resolution, color, TRY, and physical route lines.
    enc='utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
    nl='\r\n' if b'\r\n' in raw else '\n'
    a=raw.decode(enc).split(nl)
    if 'm_kojo_egg_encounter_k60' not in selected:
        require('ENCOUNTER_K' in a[47] and all(t.lstrip().startswith(';') for t in a[51:53]),'encounter SEND')
        a[48:53]=['SIF NO:TARGET == 60 && RESULTS == "_EGG"','    CALL KFB_INITIALIZE',*a[48:51]]
    require('_BEFORETRAIN%RESULTS%' in a[934] and all(a[i].lstrip().startswith(';') for i in (938,943)),'morning SEND')
    a[935:944]=['SIF NO:TARGET == 60 && RESULTS == "_EGG"','    CALL KFB_MORNING',*a[935:938],*a[939:943]]
    return nl.join(a).encode(enc)


def encounter(build,sources,scope,state,selected):
    from . import kojo_dispatch
    path=fair.SEND
    data=parsee_send(sources[path],selected)
    view=methods(rel._extend(scope,fields(state['decl'],0)),state['raw'])
    group=lower(data,author=False,aliases=dict(build.profile.aliases),symbols=view)
    errors=[(u.name,e.at.line,e.code) for u in group for e in u.issues]
    require(not errors and [u.name for u in group]==[u.name for u in build.files[path]],(path,errors[:4]))
    if kojo_dispatch.TRAIN in selected:
        group=tuple(kojo_dispatch.arm(u) if u.name=='kojo_message_send' else u for u in group)
    sources[path]=data
    return replace(build,files={**build.files,path:group},manifest=tuple(
        rel._source(path,data) if entry.path==path else entry for entry in build.manifest))


ALICE=fair.ROOT+'017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_追加ライブラリ.ERH'
ITEM_MAP='plugins/tw_csv_chs.xml'


def extra(new):
    # Specialize only K139's one immutable six-entry REF. Match priority,
    # companion precedence, and the single random draw from the release.
    around=rel._block(text(new,'ERB/fromEN/MISC.ERB'),'FIND_AROUND')
    require(around.count('LOCAL:(VALID_CHARA_COUNT++)')==3 and '#DIM CONST 人物数量上限 = 300' in text(new,TAGS[0]),'nearby')
    around=around.replace(around.splitlines()[0],'@KFB_AROUND()').replace('#LOCALSIZE 人物数量上限','#LOCALSIZE 300')
    around=around.replace('#DIM REF ACQUAINTANCES','#DIM CONST ACQUAINTANCES, 6 = 140,142,141,29,42,65')
    around=around.replace('LOCAL:(VALID_CHARA_COUNT++) = CHARA','LOCAL:VALID_CHARA_COUNT = CHARA\nVALID_CHARA_COUNT += 1')
    yield around.replace('RAND(VALID_CHARA_COUNT)','RAND:VALID_CHARA_COUNT')
    # TOKI calls this for its flag side effect, not the implicit method result.
    cloth=rel._block(text(new,'ERB/衣服/CLOTHES.ERB'),'下半身内衣チェック')
    yield cloth.replace('@下半身内衣チェック','@KFB_LOWER_CHECK').replace('内衣确认','内衣確認')+'RETURNF 0\n'
    grammar=text(new,'ERB/fromEN/EnglishGrammar/GRAMMAR.ERB')
    yield rel._block(grammar,'ARTICLE')
    yield rel._block(grammar,'ARTICLE_PANTIES')+'RETURNF ""\n'
    # Fixed numeric Item.csv data and CSV_MAP: neither execute SQL nor borrow
    # the old localized item name. Preserve the real diagnostic on a miss.
    require('SQL_IMPORT_MAP_XML "TR_DB", "CSV_MAP", "'+ITEM_MAP+'"' in text(new,'ERB/魔改内容/qol/qol_db.ERB'),'CSV_MAP')
    import xml.etree.ElementTree as ET
    tr={p.findtext('k'):p.findtext('v') for p in ET.fromstring(text(new,ITEM_MAP))}
    out=['@KFB_ITEMNAME_TR(ARG)','#FUNCTIONS','#DIMS DYNAMIC KFB_LABEL','SELECTCASE ARG']
    for no,name in re.findall(r'(?m)^(\d+),([^,;\n]+)',text(new,'CSV/Item.csv')):
        name=name.strip(); value=tr.get(name)
        require(not any(x in (value or name) for x in ('"','\\','\n')),'item spelling')
        out.extend(['CASE '+no,('RETURNF "'+value+'"') if value else ('KFB_LABEL \'= "'+name+'"')])
    out+=['ENDSELECT','PRINTFORML ※未能找到%KFB_LABEL%翻译，请保存日志报错','RETURNF KFB_LABEL','']
    yield '\n'.join(out)


def script(new):
    # Namespace private functions and all their internal calls, including
    # method defaults. Preserve SELECT, RAND/SPLIT consumption and their order.
    sources={p:text(new,p) for p in (COMMON,'ERB/fromEN/MISC.ERB',PRINT)}
    parts=[]
    for name in _METHODS+('PERCENT','GET_BUSTSIZE')+_EXTRA:
        data=rel._block(sources[COMMON if name not in _EXTRA else 'ERB/fromEN/MISC.ERB'],name)
        if name in ('MATCH_SPLIT','COND_STR'):
            data+='RETURNF ""\n'
        if name=='FIND_LOVER':
            data=data.replace('ARG = - 1','ARG = -1')
        if name=='IS_CHILD':
            data+='RETURNF 0\n'
        parts.append(data.replace(':胸围',':105'))
    # #47 only invokes the no-argument form. ARG:2 is therefore zero, so
    # the five override GOTOs (1..5) cannot run. All real draws stay intact.
    voice=text(new,_VOICE)
    for name in ('AEGI_F','AEGI_LEVEL','AEGI_PATTERN'):
        block=rel._block(voice,name)
        if name=='AEGI_LEVEL':
            block+='RETURNF 0\n'
        if name=='AEGI_PATTERN':
            jump=block[block.index('SELECTCASE ARG:1'):block.index('ENDSELECT')+9]
            require(re.findall('CASE (\\d+)',jump)==list('12345') and jump.count('GOTO ')==5,'pattern scope')
            block=re.sub(r'(?m)^\s*\$[CVABM]pt[^\n]*\n','\n',block.replace(jump,''))
        parts.append(re.sub(r'\bAEGI_(?:F|LEVEL|PATTERN)\b',lambda m:'KFB_'+m[0],block.replace(':自动喘息',':561')))
    parts.append(rel._block(text(new,_CALENDAR),'FESTIVAL').replace('@FESTIVAL','@KFB_FESTIVAL')+'RETURNF ""\n')
    parts.extend(standing(new))
    parts.append(parsee(new))
    parts.extend(words(new))
    parts.extend(extra(new))
    # 854 is the only building queried here. GETMAP_BUILDING_8 selects the
    # entrance and 860..874 unless the alternate map (3) is active.
    rooms=text(new,'ERB/MOVEMENTS/物件関連/08山頂/MAP_COMM_08.ERB')
    domain=rel._block(rooms,'GETMAP_BUILDING_8')
    require(domain.count('CASE P854龙宅前院, P860龙宅一楼走廊 TO P874大露台')==2,'building')
    parts.append('''@KFB_IN_854(ARG,ARG:1)
#FUNCTION
SIF !ARG:1
    ARG:1 = MASTER
LOCAL = CFLAG:(ARG:1):現在位置
RETURNF ARG == 854 && TFLAG:地圖切換 != 3 && (LOCAL == 854 || INRANGE(LOCAL,860,874))
''')
    # Preserve original style scope. N01 uses the visible glyph, font and
    # color in place of HTMLFONT, restoring the caller's current state.
    printing=sources[PRINT]
    require('HTMLFONT("❤" * L_COUNT' in printing and 'HTMLFONT("///" * L_COUNT' in printing,'marks')
    parts.append('''@KFB_MARK(ARG)
#DIMS DYNAMIC KFB_FONT
KFB_FONT '= GETFONT()
LOCAL = GETCOLOR()
SETCOLOR 0xFF69B4
IF ARG
    SETFONT "Times New Roman"
    PRINT ❤
ELSE
    SETFONT "MS Gothic"
    PRINT ///
ENDIF
SETFONT KFB_FONT
SETCOLOR LOCAL
''')
    for name in _PRINT:
        block=rel._block(printing,name).replace('CALL HEARTMARK','CALL KFB_MARK(1)').replace('CALL SHYMARK','CALL KFB_MARK(0)')
        block=re.sub(r'PRINTSD([WL]?) @"%(L_STR|L_PRINT_PART)%"',r'PRINTFORMD\1 %\2%',block)
        if name=='PRINT_STR':
            block=block.replace('RGB_TO_HEX(TOINT(L_PARAMS:0), TOINT(L_PARAMS:1), TOINT(L_PARAMS:2))','TOINT(L_PARAMS:0)*65536 + TOINT(L_PARAMS:1)*256 + TOINT(L_PARAMS:2)')
        parts.append(block)
    parts.append(rel._block(sources['ERB/fromEN/MISC.ERB'],'PRINT_CLIT').replace('@PRINT_CLIT','@KFB_PRINT_CLIT'))
    tense=text(new,'ERB/fromEN/lib/TENSE.ERB')
    grammar=text(new,'ERB/fromEN/EnglishGrammar/GRAMMAR.ERB')
    require('CONJUGATOR(@"%ARGS%:s",1)' in rel._block(tense,'PARSE') and
            'VERBT_SIMPLE(SPLIT_SINGLE(ARGS:0), ARG:0)' in rel._block(grammar,'CONJUGATOR') and
            not re.search(r'CASE "[一-鿿]',rel._block(tense,'SPECIAL_VERBS')),'single word')
    suffix=rel._block(grammar,'VERBT_SIMPLE').split('ELSE ;add "s"')[1].split('ENDIF')[0]
    require('"$1s"' in suffix,'verb ending')
    parts.append('@KFB_PARSE_WORD(ARGS:0)\n#FUNCTIONS\n'+suffix+'RETURNF ARGS:0\n')
    # COM621 reaches the explanation on 21 or a miscellaneous catch. Use
    # the release's direct description first, then its mail-order fallback.
    main=rel._block(text(new,'ERB/アイテム解説.ERB'),'ITEM_EXPLANATION')
    mail=rel._block(text(new,'ERB/fromEN/_TR Lib.ERB'),'MAIL_ORDER_DESCRIPTION')
    require('MAIL_ORDER_DESCRIPTION(ARG,1)' in main and 'RETURNF "??????"' in main,'item fallback')
    case=r'(?m)^\s*CASE (\d+)\s*\n\s*(RETURNF "[^"\r\n]*")'
    descriptions=dict(re.findall(case,mail)) | dict(re.findall(case,main))
    out=['@KFB_CATCH_DESCRIPTION(ARG)','#FUNCTIONS','SELECTCASE ARG']
    for key in ('21','606','609','643','706'):
        out.extend(['CASE '+key,descriptions[key]])
    parts.append('\n'.join(out+['ENDSELECT','RETURNF "??????"','']))
    return _RENAME.sub(r'KFB_\1',''.join(parts)).encode()


def prepare(old,new,scope,package,unique,aliases):
    decl=header(new);raw=script(new)
    view=methods(rel._extend(scope,fields(decl,0)),raw)
    group=lower(raw,author=False,aliases=aliases,symbols=view)
    ports={u.name:u for u in group}
    require(len(ports)==len(group)==raw.count(b'\n@')+1,'port count')
    for k,u in ports.items():
        require(k.startswith('kfb_') and not (package.labels[k] or package.declarations[k.upper()] or unique.get(k)
                or k.upper() in scope.builtins or u.issues or not u.ops or u.method and k not in view.methods),(k,u.issues[:1]))
    return dict(tags=labels(old,new),raw=raw,decl=decl,ports=ports)


def add_ports(build,sources,package,provenance,state):
    raw=state['raw'];ports=state['ports']
    require(SCRIPT not in sources and build.manifest[-1].path < SCRIPT,'port order')
    package.labels.update(ports.keys())
    for k,u in ports.items():
        if u.method:
            (package.strings if u.returns=='str' else package.integer).add(k)
    sources[SCRIPT]=raw
    provenance[SCRIPT]=' + '.join((ALICE,'ERB/衣服/CLOTHES.ERB',ITEM_MAP,'CSV/Item.csv','ERB/魔改内容/TRANSLATION/CSV.ERB',_CALENDAR,_VOICE,PARSEE,COMMON,PRINT,SYN,SEX,'ERB/fromEN/MISC.ERB','ERB/fromEN/SYS_FUNCTIONS.ERB',
        'ERB/fromEN/Addition/ADD_STANDING_SEX.ERB','ERB/fromEN/Addition/ADD_EXTENDED_TRAITS.ERB',
        'ERB/fromEN/lib/SYNONYMS.ERB','ERB/fromEN/EnglishGrammar/GRAMMAR.ERB','ERB/fromEN/lib/TENSE.ERB',
        'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB','ERB/ステータス表示関連/PRINT_TALENTNAME.ERB',
        'ERB/アイテム解説.ERB','ERB/fromEN/_TR Lib.ERB','ERB/MOVEMENTS/物件関連/08山頂/MAP_COMM_08.ERB'))
    return replace(build,files={**build.files,SCRIPT:tuple(ports.values())},
                   manifest=(*build.manifest,rel._source(SCRIPT,raw)),engine_order=(*build.engine_order,SCRIPT))


def talents(new):
    src=text(new,'ERB/ステータス表示関連/PRINT_TALENTNAME.ERB')
    csv=text(new,'CSV/Talent.csv')
    code=['@KFB_TALENT(ARG, ARG:1)','#FUNCTIONS','SELECTCASE ARG']
    for i in (81,105,121):
        m=re.search(r'(?m)^\s*CASE '+str(i)+r'\s+L_TVALUE = (.+)\n\s*L_TNAME = (.+)',src)
        require(m,'enum '+str(i))
        code.extend(['CASE '+str(i),'SELECTCASE ARG:1'])
        for a,b in zip(m[1].split('%ARG_SW%'),m[2].split('%ARG_SW%'),strict=True):
            code.extend(['CASE '+str(int(a)), 'RETURNF "'+b+'"'])
        code.append('ENDSELECT')
    for i in (14,62,72):
        value=re.search(r'(?m)^'+str(i)+r',([^,]+),',csv)[1]
        code.extend(['CASE '+str(i),'SIF ARG:1','RETURNF "'+value+'"'])
    return '\n'.join(code+['ENDSELECT','RETURNF ""',''])


# FSYN_CN's callers here have one string argument only. Specialize the real
# default-actor arms, retaining the original alternatives, random draws and
# diagnostic fallback. English inflection is unreachable for these CJK keys.
def dictionary(data):
    s=rel._block(data,'FSYN_CN')
    s=re.sub(r'(?ms)^CASE "胸部_describe".*?(?=^CASE "丰腴")','',s)
    s=re.sub(r'(?ms)^CASE "假阳具".*?(?=^CASE "蛋蛋")','',s)
    s=re.sub(r'(?ms)(^CASE "阴道"[^\n]*\n)\tIF nCharaNum >= 0\n.*?^\tELSE\n(.*?)^\tENDIF\n',r'\1\2',s)
    s=s.split('IF STRCOUNT(strPool,')[0]+'RETURNF strPool\n'
    require('strPool = %SPLIT_G(strPool)%' in s and 'IS_CHILD(' not in s,'dictionary')
    return s


def nameheart(new):
    raw=rel._block(text(new,'ERB/fromEN/lib/SYNONYMS.ERB'),'RANDLIPS_NAMEHEART_INSERT')
    # Inline the REF operation in its two callers. Keep name/heart counters
    # local to the active frame, not RESULT or globals. Preserve short circuit.
    s=raw[raw.index('strCharName \'='):].split('RETURNF strOut')[0]
    s=s.replace('strOut','B_JOIN').replace('LOCALS','B_SUFFIX').replace('RAND: 2','RAND:2')
    return 'B_JOIN =\n'+s


def inline_ref(data,insert):
    needle='RANDLIPS_NAMEHEART_INSERT(nNameCount, nHeartCount, strFlag)'
    pieces=[]
    for line in data.splitlines():
        key=line.strip()
        if key.startswith('#DIMS DYNAMIC strFlag'):
            pieces.extend(['#DIMS DYNAMIC strCharName','#DIMS DYNAMIC B_JOIN','#DIMS DYNAMIC B_SUFFIX','#DIMS DYNAMIC B_TMP'])
        if '--ARG:1' in key:
            pre,post=key.split(' + (--ARG:1 > 0 ? ')
            pieces.extend([pre,'ARG:1 -= 1','IF ARG:1 > 0'])
            if needle in post:
                pieces.append(insert)
            pieces.extend(['strOut += '+post.split(' # "")')[0].replace(needle,'B_JOIN'),'ENDIF'])
        elif needle in key:
            if key.startswith('SIF PERCENT'):
                raise ValueError('Unexpected single-line branch')
            guarded=pieces[-1].strip()=='SIF PERCENT(30)'
            if guarded:
                pieces[-1]='IF PERCENT(30)'
            if key.startswith('RETURNF'):
                pieces.extend(["B_TMP '= RANDKISS_CN(strType)",insert,
                    'RETURNF strTemp + B_TMP + COND_STR(B_JOIN + " " + FSYN_CN("嘴唇闷音"), PERCENT(30))'])
            elif key.startswith('strTemp +='):
                expr=key.split('%')[1]
                pieces.extend(["B_TMP '= "+expr,insert,'strTemp += B_TMP + B_JOIN + " "'])
            else:
                pieces.extend([insert,line.replace(needle,'B_JOIN')])
            if guarded:
                pieces.append('ENDIF')
        elif 'nTemp++' in line:
            pieces.extend(['nTemp += 1',line.replace('nTemp++','nTemp - 1')])
        else:
            pieces.append(line)
    return '\n'.join(pieces)+'\n'


def words(new):
    style=text(new,'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB')
    data=text(new,SYN)
    yield talents(new)
    yield rel._block(text(new,'ERB/fromEN/EnglishGrammar/GRAMMAR.ERB'),'STRING_ENDS_IN')
    insert=nameheart(new)
    for name in _STYLE+_SYN:
        s=dictionary(data) if name=='FSYN_CN' else rel._block(style if name in _STYLE else data,name)
        if name in ('MOAN_CN','RANDLIPS_CN','GROAN_CN'):
            s=inline_ref(s,insert)
        if name in ('CAP_PROCESS','RANDKISS_CN','RANDLIPS_CN'):
            s+='RETURNF ""\n'
        yield s


def isolate(rows,package,new):
    # One new definition in the signed book vs legacy labels in another
    # edition. Rewrite only this author's references, never the old definitions.
    from collections import Counter
    names=Counter(r['name'].casefold() for r in rows)
    aliases={}; result=[];books={}
    changed={r['name'].casefold() for r in rows if r['actor']==49 and r['status']=='changed'}
    for r in rows:
        key=r['name'].casefold()
        toki=(r['actor']==49 and r['author']=='古明地觉TOKI')
        if (toki and r['kind']=='event' and r['status']=='same' and r['implemented']
                and re.fullmatch(r'm_kojo_toki_message_com_k49_\d+',key)):
            if r['path'] not in books:
                books[r['path']]=text(new,r['path']).split('\n')
            block=books[r['path']][r['line']-1:r['end']]
            if key+'_1' in changed and any(t.strip()=='CALL TRAIN_MESSAGE1' for t in block):
                require(sha256('\n'.join(block).encode()).hexdigest()==r['raw_hash'],key)
                r=dict(r,status='changed')
        if (toki and r['kind']=='auxiliary' and re.fullmatch(r'(?:train_message1|message1_com\d+)',key)
                and names[key]==1 and not r['conflict'] and r['status'] in ('changed','ambiguous')):
            name='KFB_'+r['name']
            require(not names[name.casefold()] and not package.labels[name.casefold()],name)
            aliases[key]=name
            r=dict(r,name=name,status='added',old_path=None,old_line=None)
        if (r['actor']==139 and r['author']=='典' and key.startswith('k139_') and r['kind']=='auxiliary'
                and r['status'] in ('ambiguous','added') and names[key]==1 and not r['conflict']
                and (package.labels[key] or r['status']=='ambiguous')):
            name='KFB_'+r['name']
            require(not names[name.casefold()] and not package.labels[name.casefold()],name)
            aliases[key]=name
            r=dict(r,name=name,status='added',old_path=None,old_line=None)
        if (r['actor']==17 and r['author']=='アリス' and r['kind']=='auxiliary' and r['status']=='same'
                and key=='k17_date_hitogomi_message' and not r['conflict'] and names[key]==1):
            # Same label is a dynamic bridge. Lower the verified new source in
            # the private namespace so its color edge is checked like the others.
            label='KFB_'+r['name']
            require(not names[label.casefold()] and not package.labels[label.casefold()],label)
            aliases[key]=label
            r=dict(r,name=label,status='added',old_path=None,old_line=None)
        result.append(r)
    return result,aliases


def rekey(methods,aliases):
    for book,declared in methods.items():
        if book[:2]!=(139,'典'):
            continue
        for i,(key,raw) in enumerate(declared):
            if key.startswith('kfb_') and key[4:] in aliases:
                original=key[4:]
                require(raw.lower().startswith(b'@'+original.encode()),'alias declaration')
                declared[i]=key,b'@KFB_'+raw[1:]


def prove(raw,requests,lookup,eligible,declarations,scope):
    from . import kojo_dialect
    lines=None
    for r in requests:
        key,line=r['name'].casefold(),r['line']
        u=lookup.get((key,line))
        if (key not in eligible or declarations.get(key) is not r or r['conflict'] or not u
                or not u.adapted_return or u.issues or u.source_name!=r['name']):
            continue
        if lines is None:
            lines=raw.decode('utf-8-sig').replace('\r\n','\n').split('\n')
        source='\n'.join(lines[line-1:r['end']]).encode()
        if sha256(source).hexdigest()!=r['raw_hash']:
            checked=kojo_dialect.witness(u,source,scope)
            if checked:
                lookup[key,line]=checked


def compatible(row,old,u):
    # A translated private identifier is not an externally visible ABI.
    # Preserve type, capacity, static lifetime, initialization and parameter
    # cells. No ref transfers and no slot reordering.
    if (row['actor']!=17 or row['author']!='アリス' or u.name!=old.name or u.params!=old.params
            or (u.returns,bool(u.method),u.local_size,u.locals_size)!=(old.returns,bool(old.method),old.local_size,old.locals_size)
            or not kc.auxiliary_frame(u) or len(old.private)!=len(u.private) or not u.private or old.issues):
        return False
    return all(type(a) is type(b) and type(a) in (Private,PrivateText) and a._replace(name=b.name,at=b.at)==b
               for a,b in zip(old.private,u.private))


def event(row,u):
    if (row['kind']!='event' or row['actor'] not in ACTORS or row['status']!='added' or not kc.auxiliary_frame(u)
            or u.method or u.returns is not None or u.prefix_calls or not u.name.startswith('m_kojo_')):
        return False
    if not all(type(d) in (Private,PrivateText) and 1<=d.size<=512 for d in u.private):
        return False
    layout=tuple((p.dest,p.default) for p in u.params)
    if kc._book(row) in fair.BOOKS.values() and u.name.endswith('_mushi_battle'):
        # KOJO_MESSAGE_SEND:834/841 both pass (ARGS:1,ARG:1) by value.
        if len(u.private)<2:
            return False
        phase,result=u.private[:2]
        return (type(phase) is PrivateText and type(result) is Private
                and all(d.dynamic and d.size==1 and not d.initial and not d.const for d in (phase,result))
                and layout==((SharedTextSlot(phase.name,(0,)),Literal('')),(Slot(result.name,(0,)),0)))
    if kc._book(row) in fair.BOOKS.values() and u.name.endswith(('_family26_named','_family26_progress','_aftertrain_end')):
        return layout==((Slot('ARGS',(0,)),Literal('')),(Slot('ARG',(0,)),0),(Slot('ARG',(1,)),0))
    return layout in ((),((Slot('ARG',(0,)),0),),
              ((Slot('ARG',(0,)),0),(Slot('ARG',(1,)),0)),((Slot('ARG',(0,)),0),(Slot('ARGS',(0,)),Literal(''))))


def project_file(raw,book,state,requests):
    projected=project(raw,book,state)
    # Non-requested physical wrappers must keep their original digest. Do not
    # project neighbouring routines simply because they share an ERB file.
    keep={r['line'] for r in requests}
    if keep and len(raw.splitlines())>=max(keep):
        out=[];active=False
        for i,(a,b) in enumerate(zip(raw.split(b'\n'),projected.split(b'\n'),strict=True),1):
            if a.removeprefix(b'\xef\xbb\xbf').lstrip().startswith(b'@'):
                active=i in keep
            out.append(b if active else a)
        projected=b'\n'.join(out)
    if book in fair.BOOKS.values():
        projected=projected.replace(b'#DIM DYNAMIC TF_RS, 500',b'#DIM DYNAMIC TF_RS, 1500').replace(b'#DIMS DYNAMIC TF_RSS, 200',b'#DIMS DYNAMIC TF_RSS, 100')
    if book[:2]==(139,'典'):
        if b'KFB_AROUND()' in projected:
            require('#DIM 知り合い,6 = 140, 142, 141, 29, 42, 65' in projected.decode(),'K139 list')
        # A variable CASE on text is a single comparison, not a constant case.
        rx=rb'(?im)^SELECTCASE KFB_SPLIT_SINGLE\(ARGS\)[ \t]*\r?\n[ \t]*CASE CALLNAME:ARG\r?\n([^\n]+)\n[ \t]*CASEELSE\r?\n([^\n]+)\n([^\n]+)\nENDSELECT'
        projected=re.sub(rx,rb'IF KFB_SPLIT_SINGLE(ARGS) == CALLNAME:ARG\n\n\1\nELSE\n\2\n\3\nENDIF',projected)
    if book[:2]!=(17,'アリス'):
        return projected,requests
    # Lower the six actual topic targets as six real edges. iRand already
    # holds the single RAND draw, so no branch evaluates it a second time.
    enc='utf-8-sig' if projected.startswith(b'\xef\xbb\xbf') else 'utf-8'
    s=projected.decode(enc)
    # Keep the height of each original routine: later dispatch records use
    # physical source line numbers even after this projection.
    names={r['name'].casefold() for r in requests}
    def rewrite(m):
        if m[1].casefold() not in names:
            return m[0]
        block=m[0];before=block.count('\n')
        if m[1]=='K17_自慰暴露追加事件':
            require('#DIM REF pRand' in block and '(ARG,pRand,ARG:2=K17C_ID)' in block,'ref ABI')
            block=block.replace('(ARG,pRand,ARG:2=K17C_ID)','(ARG,ARG:2=K17C_ID)').replace('#DIM REF pRand','')
            block=re.sub(r'\bpRand\b','KFB_ROLL',block)
        def ref(x):
            return f'KFB_ROLL = {x[2]}\nTRYCALL K17_自慰暴露追加事件({x[1]})\n{x[2]} = KFB_ROLL'
        block=re.sub(r'(?m)^[ \t]*TRYCALL K17_自慰暴露追加事件\((ARG|2),(iRand(?::1)?)\)[ \t]*\r?$',ref,block)
        hit=re.search(r'(?m)^[ \t]*TRYCALLFORM (M_KOJO_MESSAGE_COM_K17_300_1_话题_)\{iRand\}\(iRTnum\)[ \t]*\r?$',block)
        if hit:
            require('#DIM CONST 话题数 = 6' in block and 'iRand= RAND:话题数' in block,'topic bound')
            seq=['SELECTCASE iRand']
            for i in range(6):
                seq.extend(['CASE '+str(i),'CALL '+hit[1]+str(i)+'(iRTnum)'])
            block=block[:hit.start()]+'\n'.join(seq+['ENDSELECT'])+block[hit.end():]
        n=block.count('\n')-before
        if n:
            block,count=re.subn(r'(?m)^[ \t]*;[^\n]*\n','',block,count=n)
            require(n==count,'source coordinates')
        return block
    s=re.sub(r'(?ms)^@(\w+).*?(?=^@|\Z)',rewrite,s)
    return s.encode(enc),requests


def dispatch(unit,op,known,package):
    if unit.name=='kfb_train_message1' and isinstance(op.value,Format) and not package.opaque:
        f=op.value.fragments
        if op.kind=='try-catch-form':
            return f in (('MESSAGE_SCOM',Slot('TFLAG',(50,))),('KFB_MESSAGE1_COM',Slot('SELECTCOM',(0,))))
        return op.kind=='try-form' and f in (
            ('M_KOJO_K',Slot('NO',(49,)),'_',Slot('CFLAG',(49,998))),
            ('M_KOJO_K',Slot('NO',(49,))),('M_KOJO',Slot('RESULTS',(0,)),'_COLOR_K',Slot('NO',(49,))))
    if (not unit.name.startswith(('k17_','kfb_k17_')) or op.kind!='try-form' or not isinstance(op.value,Format)
            or len(op.value.fragments)!=2 or package.opaque):
        return False
    stem,slot=op.value.fragments
    if not isinstance(stem,str) or not isinstance(slot,Slot):
        return False
    stem=stem.upper()
    if stem=='M_KOJO_COLOR_K':
        return (slot in (Slot('TARGET',(0,)),Slot('NO',('TARGET',)),Slot('NO',('ARG',)))
                and 'm_kojo_color_k17' in known)
    if unit.name=='k17_message':
        return (stem,slot) in (('MESSAGE_SCOM',Slot('TFLAG',(50,))),('MESSAGE_COM',Slot('SELECTCOM',(0,))))
    return (unit.name=='k17_cll_counter_reactionmessage' and stem=='EVENT_COUNTER_MESSAGE'
            and slot==Slot('TCVAR',('TARGET',20)))


def targets(unit,op,known,declarations):
    # Draw the real author color edge. Numeric command/SCOM/counter names
    # remain on their native whole-package TRY domain, not a guessed switch.
    stem=op.value.fragments[0].casefold()
    if unit.name=='kfb_train_message1':
        if stem=='kfb_message1_com':
            domain={k for k in declarations if re.fullmatch('kfb_message1_com[0-9]+',k)}
            if not domain or not domain<=known.keys():
                raise Invalid('toki-narration-domain-open')
            return domain
        if stem=='m_kojo':
            return {'m_kojo_toki_color_k49'}
        if stem=='m_kojo_k':
            # Like SEND, use the installed resolver table, including misses.
            # The owner of this private procedure is checked by the caller.
            if 'm_kojo_k49_1' not in known:
                raise Invalid('toki-selector-open')
            return set()
    if stem=='m_kojo_color_k':
        return {'m_kojo_color_k17'}
    return {k for k in known if k.startswith(stem) and k[len(stem):].isdecimal()}


def optional(unit,op,edge,known,package):
    # Engine-ordered native TRY has a real target=None encoding. Preserve the
    # instruction, actual arguments and exact spelling. Never synthesize a body.
    return (not package.opaque and op.exact_target=='SET_KOJOCOLOR' and op.kind=='trycall' and edge is op.value
            and edge.name=='set_kojocolor' and edge.args==(Slot('TARGET',(0,)),)
            and not package.labels[edge.name] and edge.name not in known
            and unit.name in {'patchouli_gasping_voice','m_kojo_event_k54_3',
                              'm_kojo_message_com_k54_300_1','m_kojo_message_com_k54_310_1'})


def wire(op,targets,encode):
    if op.kind=='trycall' and getattr(op.value,'name',None)=='set_kojocolor' and op.value.name not in targets:
        return dict(type='Call',name=op.value.name,target=None,args=encode(op.value.args,targets,'kojo',6))
    return encode(op.value,targets,'kojo',5)
