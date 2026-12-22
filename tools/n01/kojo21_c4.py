"""C4, incoming-only. Keep existing method, ownership and closure validation."""
from dataclasses import replace
import re

from . import kojo_calls as kc
from .kojo_finish_a import _block
from .kojo_indices import _read
from .terms import Invalid, _index_shadowed, calls

_JOBS = {'m_kojo_egg_message_com_k60_300_other': (60, 'Parsee', 'other'), 'yuma_affiliation_talk': (143, '尤魔', 'join'), 'm_kojo_message_com_k11_88_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'lips'), 'm_kojo_message_com_k143_302_1': (143, '尤魔', 'nr'), 'm_kojo_message_com_k151_332_1': (151, 'YuugenMagan', 'brace'), 'm_kojo_egg_event_k60_14': (60, 'Parsee', 'dish'), 'm_kojo_审查中_encounter_k23': (23, '妖梦口上0.004α', 'place'), 'm_kojo_message_palamcng_b_k117': (117, '幻月', 'voice'), 'xxx_chen_name_set': (24, '橙 别人版', 'retry'), 'm_kojo_event_k70_1_mainmap': (70, '小鈴', 'follow'), 'm_kojo_event_k139_1': (139, '典', 'house'), 'm_kojo_event_k70_1': (70, '小鈴', 'follow')}
_BOOK = 'ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB'
_VOICE = 'ERB/fromEN/lib/SYNONYMS.ERB'
_YUMA = 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB'
_DRAW = 'RANDNR(8,"K143_302_恋慕")'
_FOLLOW = 'M_KOJO_K70_FOLLOWER'
_ENTER = 'M_KOJO_EVENT_K70_1_ENTER_SUZUNAAN'


def _read_block(new,path,name):
    return _block(_read(new,path).decode('utf-8-sig').replace('\r\n','\n'),name)


def _voice(body):
    # This call passes ("l", 3, RAND(3,7), "rand"). SPLIT_G also draws
    # for the singleton mode and the empty MATCH_SPLIT result, every turn.
    pool = re.search(r'(?m)^\s*CASE "light", "l", ""\s*\n\s*(LOCALS = %SPLIT_G\("[^"\n]+"\)%)', body)
    if not pool or 'ELSEIF SPLIT_CHECK(ARGS:1, "rand")' not in body:
        return ''
    branch = body.split('ELSEIF SPLIT_CHECK(ARGS:1, "rand")',1)[1]
    match = re.match(r'\s*(IF RAND:2\n.*?LOCAL:2 = 0[^\n]*\n\s*ENDIF)\s*ELSE\b',branch,re.S)
    if not match or 'RETURNF CAP_PROCESS(strOut, ARG)' not in body:
        return ''
    return ('@V21C4_VOICE(ARG:1)\n#FUNCTIONS\n#LOCALSIZE 3\n#LOCALSSIZE 2\n'
            '#DIMS DYNAMIC strOut\n#DIMS DYNAMIC strMode\n#DIMS DYNAMIC strFlag\n'
            'VARSET LOCAL\nDO\nstrMode \'= SPLIT_G("l")\nstrFlag \'= SPLIT_G("", "_")\n'
            +pool[1]+'\n'+match[1]+'\nARG:1 -= 1\n'
            'strOut += (LOCAL:1 ? LOCALS # TOLOWER(LOCALS)) + (ARG:1 > 0 ? LOCALS:1 # "")\n'
            'LOOP ARG:1 > 0\nRETURNF TOUPPER(SUBSTRING(strOut,0,1)) + SUBSTRING(strOut,1,-1)\n')


def prepare(new,scope,package,project_in,aliases,rng):
    if package.opaque or not scope.native or scope.kojo_base or not scope.engine_ordered or not scope.headers_known:
        return {}
    result = {}
    def add(path,key,body,argc,kind,nums=(),texts=()):
        if (not body or package.labels[key] or package.declarations[key.upper()]
                or _index_shadowed(key.upper(),scope)):
            return
        raw = body.encode()
        view = replace(scope,methods=frozenset(scope.methods)|set(nums)|set(texts),
                       text_methods=scope.text_methods|set(texts))
        view = kc.helper_symbols(view,[(key,raw)])
        try:
            units = project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except Invalid:
            return
        if len(units)!=1:
            return
        u, = units
        if (u.name == key and len(u.params)==argc and not u.prefix_calls and kc.auxiliary_frame(u)
                and (u.returns if u.method else None)==kind):
            result[key] = path+'#'+key,raw,u

    add(_VOICE,'v21c4_voice',_voice(_read_block(new,_VOICE,'MOAN')),1,'str',texts=('split_g',))
    # Only the exact, source-attested literal call is accepted. The dictionary
    # and the RANDNR frame are the same reviewed objects used by K103.
    if {'randnr','o98_set','o98_get','o98_containskey'} <= rng.keys():
        src = _read_block(new,_YUMA,'M_KOJO_MESSAGE_COM_K143_302_1')
        if src.count(_DRAW)==1 and src.count('RANDNR(')==1 and 'SELECTCASE '+_DRAW in src:
            add(_YUMA,'v21c4_draw','@V21C4_DRAW()\n#FUNCTION\nRETURNF '+_DRAW+'\n',0,'int',nums=('randnr',))
            if 'v21c4_draw' in result:
                unit = result['v21c4_draw'][2]
                try:
                    for op in unit.ops:
                        for edge in calls(op.value):
                            kc.checked_edge(op,edge,rng['randnr'][2],package)
                except Invalid:
                    result.pop('v21c4_draw')
    book = _read(new,_BOOK).decode('utf-8-sig').replace('\r\n','\n')
    follower = _block(book,_FOLLOW)
    enter = _block(book,_ENTER)
    if follower.startswith('@'+_FOLLOW+'\n#FUNCTION\n') and enter.startswith('@'+_ENTER+'(付き添い)'):
        # The same book supplies the text methods. Do not edit the public
        # procedure whose predecessor has a different signature.
        follower = follower.replace('@'+_FOLLOW,'@V21C4_FOLLOWER()').replace('GET_TARGETNUM()', 'KFC_GET_TARGETNUM()')
        add(_BOOK,'v21c4_follower',follower,0,'int',nums=('kfc_get_targetnum',))
        enter = enter.replace('@'+_ENTER,'@V21C4_ENTER').replace('P226小铃私室','226')
        add(_BOOK,'v21c4_enter',enter+'RETURN\n',1,None,nums=('has_any_companion',),
            texts=('m_kojo_k70_balance','m_kojo_k70_aisatsu'))
    return result


def _retry(lines):
    # Reuse the source prompts. All three confirmations are identical, but
    # the custom name path does not assign LOCAL. Keep that distinction.
    c = [s.partition(';')[0].strip() for s in lines]
    if (c.count('$RE_INPUT')!=1 or c.count('GOTO RE_INPUT')!=7 or
            c.count('GOTO NAMESET_CASE0')!=1 or c.count('GOTO NAMESET_CASE1')!=1):
        return
    base = c.index('$RE_INPUT')
    def get(a,b):
        return c[base+a-16:base+b-15]
    if (get(40,42)!=['SELECTCASE RESULT','CASE 0','$NAMESET_CASE0'] or
            get(54,57)!=["LOCALS '= ARGS",'LOCAL = 0','CASE 1','$NAMESET_CASE1'] or
            get(69,72)!=["LOCALS '= CALLNAME:(ARG*24)",'LOCAL = 1','','CASE 2'] or
            get(81,86)!=['SELECTCASE LOCALS:1','CASE LOCALS','GOTO NAMESET_CASE0','CASE CALLNAME:(ARG*24)','GOTO NAMESET_CASE1','CASE ""'] or
            get(120,123)!=["LOCALS '= LOCALS:1",'CASEELSE','GOTO RE_INPUT','ENDSELECT'] or
            get(44,53)!=get(59,68) or get(44,53)!=get(110,119) or
            any(get(95,96)) or base<2 or any(c[1:base-2]) or 'V21C4_ROUTE' in '\n'.join(lines)):
        return
    first = base+24
    # ARG normalization precedes the retry. Keep the input RESULT intact,
    # including on an INPUTS path which matches one of the original names.
    if c[base-2:base]!=['SIF ARG','ARG = 1'] or base<4:
        return
    body = ['V21C4_ROUTE = RESULT','IF V21C4_ROUTE == 2',*get(73,79),
            'IF LOCALS:1 == LOCALS','V21C4_ROUTE = 0','ELSEIF LOCALS:1 == CALLNAME:(ARG*24)',
            'V21C4_ROUTE = 1','ELSEIF LOCALS:1 == ""',*get(87,88),'ELSE',*get(90,90),
            'IF !ARG',*get(100,109),'ENDIF','ELSEIF V21C4_ROUTE != 0 && V21C4_ROUTE != 1',
            'CONTINUE','ENDIF',*get(110,119),'IF V21C4_ROUTE == 0',*get(54,55),
            'ELSEIF V21C4_ROUTE == 1',*get(69,70),'ELSE',*get(120,120),'ENDIF','BREAK','LOOP 1']
    if len(body)>84:
        return
    lines[1] = '#DIM DYNAMIC V21C4_ROUTE'
    lines[base] = 'DO'
    lines[first:first+84] = ['CONTINUE' if s=='GOTO RE_INPUT' else s for s in body]+['']*(84-len(body))


def _join(lines):
    for i in range(len(lines)-5):
        part = [s.strip() for s in lines[i:i+6]]
        if (part[0]=='{' and part[5]=='}' and part[1].startswith(('SELECTCASE IFRAND("0TO7",', 'SELECTCASE KFA_IFRAND("0TO7",'))
                and part[4]=='"14TO16", 1)' and all(s.endswith(',') for s in part[1:4])
                and part[2].startswith('"8", TALENT:') and part[3].startswith('"11", TALENT:')
                and all(';' not in s for s in part)):
            expr = ' '.join(part[1:5]).replace('SELECTCASE IFRAND(', 'SELECTCASE KFA_IFRAND(')
            lines[i:i+6] = ['',expr,'','','','']


def project_incoming(raw, requests, held, scope, providers, ports):
    """After tail_forms.view; providers=field_a.units, ports=counter_ports."""
    lines = None
    methods, texts = set(),set()
    def grant(key,kind):
        unit = ports[key][2] if key in ports else providers.get(key)
        if not unit or unit.issues or not unit.ops or not unit.method or unit.returns!=kind:
            return False
        methods.add(key)
        if kind=='str':
            texts.add(key)
        return True
    for r in requests:
        key = r['name'].casefold()
        job = _JOBS.get(key)
        if (not job or key in held or r.get('conflict') or job[:2]!=(r['actor'],r['author'])):
            continue
        op = job[2]
        if lines is None:
            lines = raw.decode('utf-8').split('\n')
        start,end = int(r['line'])-1,int(r['end'])
        old = lines[start:end]
        part = [s.removesuffix('\r') for s in old]
        if op=='retry':
            _retry(part)
        if op=='join' and grant('kfa_ifrand','int'):
            _join(part)
        for i,s in enumerate(part):
            c = s.strip()
            if op=='brace' and re.fullmatch(r'PRINTFORML [^{}%\\]+}[^{}%\\]+',c):
                s = s.replace('}', '%UNICODE(125)%',1)
            elif op=='place' and (c.startswith('IF ') or (c.startswith('PRINTFORM') and r'\@' in c)):
                s = re.sub(r'(INRANGE\(CFLAG:MASTER:初期位置,\s*)(?:620|P620冥界之门),\s*P629西行妖\)',r'\g<1>620, 629)',s)
            elif op=='house' and c=='IF !IS_IN_BUILDING(854,140)':
                s = 'IF !(TFLAG:232 != 3 && (CFLAG:140:現在位置 == 854 || INRANGE(CFLAG:140:現在位置,860,874)))'
            elif op=='dish' and c=='IF DISH_DRG || VAR_OR_DEFAULT("DISH_LEWD")' and scope.headers_known:
                if not scope.has_shared('DISH_LEWD') and 'DISH_LEWD' not in scope.reserved:
                    s = 'IF DISH_DRG'
            elif op=='voice' and c.startswith('PRINTFORMW ') and '%MOAN(,,RAND(3,7),"rand")%' in s and grant('v21c4_voice','str'):
                s = s.replace('%MOAN(,,RAND(3,7),"rand")%', '%V21C4_VOICE(RAND(3,7))%')
            elif op=='nr' and c=='SELECTCASE '+_DRAW and grant('v21c4_draw','int'):
                s = 'SELECTCASE V21C4_DRAW()'
            elif op=='lips' and c.startswith('PRINTFORMW ') and grant('kfa_randlips_cn','str'):
                s = re.sub(r'\b(?:KFA_)?RANDLIPS_CN\(,\(TALENT:恋慕 \? "heart:name" # ""\)\s*\)',
                           'KFA_RANDLIPS_CN(-1,TALENT:恋慕 ? "heart:name" # "")',s)
            elif op=='other':
                if c.startswith(('IF ','ELSEIF ')) and 'LOVER_COUNT()' in s and grant('kfa_lover_count','int'):
                    s = re.sub(r'\bLOVER_COUNT\(\)','KFA_LOVER_COUNT()',s)
                elif c.startswith('PRINTFORM'):
                    if '%PARSE("你暗自得意")%' in s and grant('kfa_parse','str'):
                        s = s.replace('%PARSE(', '%KFA_PARSE(')
                    if '%MOAN_CN("l")%' in s and grant('kfa_moan_cn','str'):
                        s = s.replace('%MOAN_CN("l")%', '%KFA_MOAN_CN("l",3,0,"")%')
                elif c.startswith('CALL PRINT_DIALOGUE, @"') and c.endswith('", "w"') and 'kfa_print_dialogue' in providers:
                    s = s.replace('CALL PRINT_DIALOGUE,','CALL KFA_PRINT_DIALOGUE,',1)
            elif op=='follow' and _FOLLOW+'()' in s and grant('v21c4_follower','int'):
                if c.startswith(('IF ','SELECTCASE ','CALL '+_ENTER+'(')):
                    s = s.replace(_FOLLOW+'()','V21C4_FOLLOWER()')
                    if 'v21c4_enter' in ports:
                        s = s.replace('CALL '+_ENTER+'(', 'CALL V21C4_ENTER(')
            part[i] = s
        lines[start:end] = [s + ('\r' if prev.endswith('\r') else '') for s,prev in zip(part,old,strict=True)]
    if methods:
        scope = replace(scope,methods=frozenset(scope.methods)|methods,text_methods=scope.text_methods|texts)
    return (raw if lines is None else '\n'.join(lines).encode()),scope
