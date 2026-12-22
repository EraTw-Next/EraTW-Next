"""A3. Value ABI witnesses for pinned incoming events, never a binding exemption."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_finish, kojo_frames, kojo_support
from .compiler import Private, PrivateText
from .kojo_indices import _read
from .terms import Invalid, Literal, Slot, SharedTextSlot, _index_shadowed

_FRAMES = {'m_kojo_momo_message_com_k10_danmaku': (10, '萃香 自制别人', 40, 'fb57293c118969fceea75c49673ae94a0be9945e9c1633765a67efb259c75736'), 'm_kojo_event_k30_gift': (30, '映姫様', 7461, 'a7f399ba5e5aed9c4d800360d44411b8bec7836f7a6d603b43e5d309f4ca1c7f'), 'm_kojo_spevent_k39_1': (39, 'ひねくれナズー口上', 863, 'f7f94873c96fd849bee26e3029027b96fbd80c541d7a4ef80d1e7c2aea7c8436'), 'm_kojo_spevent_k39_3': (39, 'ひねくれナズー口上', 1185, 'c8fd1df2331b08ad95be4b56d5dfc0e423749c5100df3edbdf5aff68c3209e24'), 'm_kojo_egg_message_com_k51_300': (51, 'Nitori', 24, '3ca360788b3e98b298380851133337dd17a26ac6d72a15f9f76c1cee721139f9'), 'm_kojo_meilingnewvision_message_com_k58_411_1': (58, '新制美鈴口上', 36684, '0d1b776467d338235361ab04ddaa070de7890535e4775d066138ec52aee0b268'), 'm_kojo_event_k70_1_enter_suzunaan': (70, '小鈴', 1893, '0b819ce3523c0a63bb321dbb01623fd1eb7d3b9b9e9a801e0f02175261a4028c'), 'm_kojo_event_k72_17': (72, '永琳', 5537, '1442540878a224b9bbeb8d449c2bc5af05df675a9270585dd01eeda7c2f18a31'), 'm_kojo_cb風_encounter_k74': (74, 'キャノボ風レティ', 135, '2146a1a52ef897c81d305f409395ee09b338f95a7e4c6d543af319e09c0d0716'), 'm_kojo_message_com_k77_446': (77, '你好秋姑娘', 10549, '4290c60a61469b174eb6e4ba1a7126bd9f79cfc4cf4460dbb210846e9604a3cb'), 'm_kojo_message_com_k98_411_1': (98, '依姫', 3114, '6afc7b0d97fa7fb0cb89b35089251788c8c102cbed79c0d6a9781a864a164e88'), 'm_kojo_message_com_k109_411_1': (109, 'ドレミー', 10091, '78749728776c5f46cabe9cc805d15904b62beeb9bcd32e775fc002e5976e5d30'), 'm_kojo_message_com_k120_danmaku': (120, '賑やかしあうん【120】', 5, 'ddf70ba319237662195b0184b9c2f8396ecc5903010ea43c744207141064c5b8')}
_TIMED = {'m_kojo_meilingnewvision_message_com_k58_411_1','m_kojo_message_com_k98_411_1','m_kojo_message_com_k109_411_1'}
_GIFT = 'm_kojo_event_k30_gift'
_BATTLE = {'m_kojo_momo_message_com_k10_danmaku','m_kojo_message_com_k120_danmaku'}
_SP = {'m_kojo_spevent_k39_1','m_kojo_spevent_k39_3'}
_EGG = 'm_kojo_egg_message_com_k51_300'
_ITEM = 'm_kojo_message_com_k77_446'
_VISIT = 'm_kojo_event_k70_1_enter_suzunaan'
_EVENT = 'm_kojo_event_k72_17'
_MEET = 'm_kojo_cb風_encounter_k74'
_RUBY = 'm_kojo_message_com_k39_140_1'
_BASE = 'ERB/口上・メッセージ関連/個人口上/'
_LIB = _BASE+'039 Nazrin [ナズーリン]/ひねくれナズー口上/M_KOJO_K39_関数ライブラリ.ERB'
_MAP = 'ERB/MOVEMENTS/物件関連/PLACE_拠点別分岐.ERB'
_HELLO = _BASE+'111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_イベント.ERB'
_VOICE = _BASE+'090 Seiga [青娥]/青娥/M_KOJO_K90_性交系コマンド.ERB'
_SETUP = _BASE+'122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_イベント.ERB'


def _abi(u):
    private = {d.name:d for d in u.private}
    if len(private)!=len(u.private) or any(type(d) not in (Private,PrivateText) for d in u.private):
        return None
    args = []
    seen = set()
    for p in u.params:
        dest = p.dest
        if dest in seen or len(dest.indices)!=1 or type(dest.indices[0]) is not int:
            return None
        seen.add(dest)
        if dest.bank in ('ARG','ARGS'):
            text = dest.bank=='ARGS'
            if type(dest) is not Slot or not 0<=dest.indices[0]<(100 if text else 200):
                return None
        else:
            d = private.get(dest.bank)
            if d is None or d.size!=1 or d.initial or d.const or dest.indices!=(0,):
                return None
            text = type(d) is PrivateText
            if type(dest) is not (SharedTextSlot if text else Slot):
                return None
        if p.default!=(Literal('') if text else 0):
            return None
        args.append('S' if text else 'I')
    return ''.join(args)


def frame(r,u,retained,prior=None):
    k = u.name
    if (k in retained or k not in _FRAMES or r['kind']!='event' or r['conflict'] or u.prefix_calls
            or u.method or u.returns is not None or not kc.auxiliary_frame(u) or r['name']!=u.source_name
            or r['line']!=u.header.line or (r['actor'],r['author'],r['line'],r['raw_hash'])!=_FRAMES[k]):
        return False
    # The binder still passes each argument to its original, distinct release
    # cell. Only caller-visible types and defaults are compared across editions.
    layout = _abi(u)
    expected = ('SII' if k in _BATTLE else 'IIISS' if k==_GIFT else 'II' if k in _SP or k==_EVENT
                else 'I' if k in (_VISIT,_EGG) else '')
    if layout!=expected:
        return False
    dests = tuple(p.dest for p in u.params)
    if k in _BATTLE and dests[0]!=Slot('ARGS',(0,)):
        return False
    if k in _SP and dests!=(Slot('ARG',(0,)),Slot('DATE_SCORE',(0,))):
        return False
    if k==_EVENT and dests!=(Slot('ARG',(0,)),Slot('ARG',(1,))):
        return False
    if k==_GIFT and dests[0]!=Slot('ARG',(0,)):
        return False
    if k==_EGG and (len(u.private)!=2 or not all(d.dynamic and d.size==1 and not d.initial and type(d) is Private for d in u.private)):
        return False
    if k in _TIMED:
        # FISHER_YATES_SHAFFLE(4) writes the permutation 0..3 before the
        # four reads; both RAND:4 and 3 - 正解 are in that very same range.
        if ({d.name for d in u.private}!={'正解','経験値','制限時間','倍率','FEINT','イカサマ'}
                or not all(type(d) is Private and d.size==1 and not d.initial and not d.const and not d.dynamic for d in u.private)
                or (u.local_size or 200)<11 or (u.locals_size or 100)<4):
            return False
    elif k==_ITEM:
        # The immutable eight-entry table is indexed only inside the pinned
        # FOR 0..VARSIZE-1. ITEMDATA sees one value, not the table by ref.
        fixed = [d for d in u.private if not d.dynamic]
        if (len(fixed)!=1 or type(fixed[0]) is not PrivateText or fixed[0].name!='ITEM_TYPE'
                or fixed[0].size!=8 or len(fixed[0].initial)!=8 or len(u.private)!=5
                or any(d.size!=1 or d.initial for d in u.private if d.dynamic)):
            return False
    elif not kojo_frames._bounded(u,(200,100)):
        return False
    if prior is None:
        return r['status']=='added' and (k in _TIMED or k in (_ITEM,_EGG))
    if (r['status']!='changed' or prior.name!=k or prior.issues or prior.method or prior.returns is not None
            or prior.prefix_calls or not prior.ops):
        return False
    previous = _abi(prior)
    if previous is None:
        return False
    # A trailing score/player argument may be omitted only where it has no
    # observable use. K10's sole player SELECT has six empty arms (source pin).
    if previous!=layout and not (k in _BATTLE and previous=='SI' or k in _SP and previous=='I'):
        return False
    # Keep non-argument persistent cells and initializers. Only the pinned
    # counters/timed scratch may have been translated, in declaration order.
    def persistent(unit):
        params = {p.dest.bank for p in unit.params}
        return [d for d in unit.private if not d.dynamic and not d.const and d.name not in params]
    old,new = persistent(prior),persistent(u)
    if not old:
        return True
    if len(old)!=len(new):
        return False
    return all(type(a) is type(b) and (a.name==b.name or k in _TIMED or k==_EVENT)
               and a._replace(name=b.name,at=b.at)==b for a,b in zip(old,new))


# SELECTCASE evaluates its selector once. A backwards TO is a conjunction
# of inclusive bounds, not a reason to swap endpoints or discard the body.
_CASES = {
    'work': ('IS > 200','200 TO -300'),
    'work2': ('IS > 750','750 TO 200','200 TO -200'),
    'bond': ('1 TO 24','30 TO 34,60 TO 64','40 TO 44,70 TO 74','50 TO 44'),
    'lives': ('4','3 TO 1','0'),
}
_RANGE = {'m_kojo_event_k44_13':('work','work2'),'m_kojo_spevent_k103_3':('bond',),
          'm_kojo_message_com_k122_danmaku':('lives',),'m_kojo_message_com_k123_danmaku':('lives',)}


def _selector(tag):
    code = '@V21A3_'+tag.upper()+'(ARG)\n#FUNCTION\n'
    for index,test in enumerate(_CASES[tag],1):
        choices = []
        for term in test.split(','):
            if ' TO ' in term:
                lo,hi = term.split(' TO ')
                choices.append(f'({lo} <= ARG && ARG <= {hi})')
            elif term.startswith('IS '):
                choices.append('ARG '+term[3:])
            else:
                choices.append('ARG == '+term)
        code += 'SIF '+' || '.join(choices)+'\n    RETURNF '+str(index)+'\n'
    return code+'RETURNF 0\n'


def _body(new,path,label):
    raw = _read(new,path).decode('utf-8-sig').replace('\r\n','\n')
    matches = re.findall(r'(?ims)^@'+re.escape(label)+r'\b.*?(?=^[ \t]*@|\Z)',raw)
    if len(matches)!=1:
        return ''
    return matches[0].replace('@'+label,'@V21A3_'+label,1).rstrip()+'\n'


def prepare(new,scope,package,project_in,aliases,unique,ports):
    if package.opaque or not scope.native or not scope.engine_ordered or not scope.headers_known or scope.kojo_base:
        return {}
    result = {}
    def add(path,tag,body,argc,returns=None):
        key = 'v21a3_'+tag.casefold()
        if (not body or key in ports or key in result or unique.get(key) or package.labels[key]
                or package.declarations[key.upper()] or scope.has_shared(key) or _index_shadowed(key.upper(),scope)):
            return
        raw = body.encode()
        view = kc.helper_symbols(scope,[(key,raw)]) if returns else scope
        if returns and (key not in view.methods or (key in view.text_methods)!=(returns=='str')):
            return
        try:
            group = project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except Invalid:
            return
        if len(group)!=1:
            return
        u, = group
        if (u.name==key and len(u.params)==argc and u.returns==returns and bool(u.method)==bool(returns)
                and not u.prefix_calls and kc.auxiliary_frame(u)):
            result[key] = path+'#'+key,raw,u
    for tag in _CASES:
        add(_MAP,tag,_selector(tag),1,'int')
    # This call always passes 1. Preserve the actual location value (no /100)
    # and the short-name CASEELSE. Long names would require NAME_TR.
    body = _body(new,_MAP,'GET_MAPNAME')
    if body.count('IF ARG:1\n')==1 and '\nELSE\n' in body:
        body = body.split('\nELSE\n',1)[0].replace('IF ARG:1\n','')+'\n'
        add(_MAP,'get_mapname',body,2,'str')
    label = 'M_KOJO_EVENT_K111_1_HELLO'
    body = _body(new,_HELLO,label)
    if 'CASEELSE' in body and 'SELECTCASE RAND:6' in body:
        add(_HELLO,label,body+'RETURNF ""\n',0,'str')
    label = 'SEIGAHANYOUAEGI1'
    body = _body(new,_VOICE,label)
    if 'IF RAND:12' in body and 'PRINTFORMW' in body:
        add(_VOICE,label,body,0)
    label = 'SATOMAI_TALENTSETTING'
    body = _body(new,_SETUP,label)
    if body and 'kft_set_firstkiss_background' in ports:
        for word,n in [('処女喪失記念日',502),('処女喪失履歴',46),('肛门处女丧失履历',47),('接吻经验',27),
                       ('Ｖ経験',1),('Ｖ性交経験',20),('Ａ経験',2),('Ａ性交経験',21),('精液経験',14),
                       ('膣射経験',16),('肛射経験',17),('処女',0),('狂気',141)]:
            body = body.replace(':ARG:'+word,':ARG:'+str(n))
        body = body.replace('[[舞]]','122').replace('[[里乃]]','123').replace('C_YELLOW','0xFFFF00')
        body = body.replace('CALL SET_FIRSTKISS_BACKGROUND(', 'CALL KFT_SET_FIRSTKISS_BACKGROUND(')
        add(_SETUP,label,body,1)
    # Never infer pixel lengths from character counts. Leave the provider
    # absent if either live font measurement primitive cannot be lowered.
    body = _body(new,_LIB,'RUBYTEMP')
    if body.count('HTML_STRINGLEN(')==2 and body.count('GETCONFIG(')==2:
        add(_LIB,'rubytemp',body,2,'str')
    return result


def _ranges(lines,tag):
    # Only flat SELECTs with the identified complete ordered arm list.
    begin = None
    for i,line in enumerate(lines):
        code = line.partition(';')[0].strip()
        if code.startswith('SELECTCASE '):
            begin,arms = i,[]
        elif begin is not None and code.startswith('CASE '):
            arms.append((i,code[5:].strip()))
        elif begin is not None and code=='ENDSELECT':
            if tuple(v for _,v in arms)==_CASES[tag]:
                old = lines[begin].partition(';')[0].strip()
                value = old[len('SELECTCASE '):]
                lines[begin] = lines[begin].replace(old,'SELECTCASE V21A3_'+tag.upper()+'('+value+')',1)
                for j,(idx,_) in enumerate(arms,1):
                    lines[idx] = re.sub(r'^(\s*CASE\s+)[^;\r\n]+',lambda m:m[1]+str(j),lines[idx])
                return True
            begin = None
    return False


def _ruby(lines):
    # Each group immediately follows PRINTL. Three pure measurements and
    # unformatted punctuation make a single completed HTML line, then WAIT.
    # Retain full-width spaces, the leading ellipsis and every subsequent CALL.
    fragment = re.compile(r'HTML_PRINT\s+RUBYTEMP(\("[^"%{}<>;\\]+","[^"%{}<>;\\]+"\))\s*,\s*1')
    groups = []
    for i,line in enumerate(lines):
        if not fragment.fullmatch(line.strip()) or i<2 or i+5>=len(lines) or lines[i-2].strip()!='PRINTL':
            continue
        first = re.fullmatch(r'PRINTFORM[ \t]+(「[　…]*)',lines[i-1].lstrip(' \t').rstrip('\r'))
        fields = [fragment.fullmatch(lines[i+n].strip()) for n in (0,2,4)]
        if (not first or not all(fields) or lines[i+5].strip()!='PRINTFORMW 」'
                or any(lines[i+n].strip()!='PRINTFORM 、' for n in (1,3))):
            return False
        pieces = ['"'+first[1]+'"']
        for n,field in enumerate(fields):
            if n:
                pieces.append('"、"')
            pieces.append('V21A3_RUBYTEMP'+field[1])
        groups.append((i,'HTML_PRINT '+' + '.join(pieces+['"」"'])))
    if len(groups)!=4 or sum('HTML_PRINT RUBYTEMP(' in x for x in lines)!=12:
        return False
    for i,code in groups:
        lines[i-1:i+6] = [code,'','','','','','WAIT']
    return True


_HELLO_USERS = {'m_kojo_event_k111_1_mainmap','m_kojo_event_k111_5'}
_FALL = {'m_kojo_event_k61_3','m_kojo_event_k61_child_daily_寺子屋'}
_TARGETS = _HELLO_USERS | _FALL | _RANGE.keys() | {_RUBY,_EGG,'m_kojo_message_com_k44_605_1',
    'm_kojo_event_k17_14','m_kojo_event_k54_1','m_kojo_message_scom_k66_7_1','kojo_option_k123_result_1'}


def project(raw,requests,held,scope,ports,providers,rel_ports,leaves):
    lines = None
    methods = {}
    def grant(key,unit,kind):
        if (not unit or unit.name!=key or not unit.method or unit.returns!=kind or unit.issues or not unit.ops
                or scope.has_shared(key) or key.upper() in scope.reserved or (kind=='int' and key in scope.text_methods)):
            return False
        methods[key] = kind
        return True
    def private(suffix,kind='str'):
        key = 'v21a3_'+suffix
        return key in ports and grant(key,ports[key][2],kind)
    for r in requests:
        k = r['name'].casefold()
        if k in held or k not in _TARGETS or r['conflict']:
            continue
        if lines is None:
            lines = raw.decode('utf8').split('\n')
        a,z = r['line']-1,r['end']
        part = lines[a:z]
        if not part or not re.match(r'^\s*@'+re.escape(k)+r'\b',part[0].casefold().lstrip('\ufeff')):
            continue
        text = '\n'.join(part)
        if k in _RANGE:
            if not all(private(t,'int') and _ranges(part,t) for t in _RANGE[k]):
                continue
            text = '\n'.join(part)
        elif k==_RUBY and private('rubytemp') and _ruby(part):
            text = '\n'.join(part)
        elif k==_EGG:
            # Avoid colliding with the command bank. This is a private scalar
            # passed by value, not the public COUNTER identifier.
            text = re.sub(r'(?m)^([ \t]*(?:@|#DIM |SIF |CALL )[^;"\n]*?)\bCounter\b',r'\1V21A3_COUNT',text)
        elif k in _HELLO_USERS and private('m_kojo_event_k111_1_hello'):
            text = text.replace('%M_KOJO_EVENT_K111_1_HELLO()%','%V21A3_M_KOJO_EVENT_K111_1_HELLO()%')
        elif k in _FALL and grant('kj98fallstat',rel_ports.get('kj98fallstat'),'int'):
            # kojo_relations.incoming already covers plain condition lines.
            text = re.sub(r'(\\@\s*)陥落状態\(\)(?=\s*>=\s*4\s*\?)',r'\1KJ98FALLSTAT()',text)
        elif k=='m_kojo_event_k17_14' and grant('kfa_taste_reaction',providers.get('kfa_taste_reaction'),'int'):
            text = re.sub(r'(?m)^([ \t]*(?:ELSE)?IF [^;\n]*)',lambda m:re.sub(r'\bTASTE_REACTION(?=\("(?:辣|甜|芥末|酸)"\))','KFA_TASTE_REACTION',m[0]),text)
        elif k=='m_kojo_event_k54_1':
            name = kojo_support._NAME_CALLS['get_tribename']
            if name in leaves and grant(name,leaves[name][2],'str'):
                text = re.sub(r'\bGET_TRIBENAME\(MASTER,\s*(?:GETNUM\(TALENT,\s*"妖怪"\)|191)\)',name.upper()+'(MASTER,191)',text)
        elif k=='m_kojo_message_com_k44_605_1' and private('get_mapname'):
            text = re.sub(r'%GET_MAPNAME\(CFLAG:44:(?:現在位置|300),\s*1\)%','%V21A3_GET_MAPNAME(CFLAG:44:300,1)%',text)
        elif k=='m_kojo_message_scom_k66_7_1' and 'v21a3_seigahanyouaegi1' in ports:
            text = re.sub(r'(?m)^([ \t]*CALL[ \t]+)SEIGAHANYOUAEGI1(?=[ \t\r]*(?:;|$))',r'\1V21A3_SEIGAHANYOUAEGI1',text)
        elif k=='kojo_option_k123_result_1' and 'v21a3_satomai_talentsetting' in ports:
            text = text.replace('CALL SATOMAI_TALENTSETTING(123)','CALL V21A3_SATOMAI_TALENTSETTING(123)')
        if text.count('\n')==len(part)-1:
            lines[a:z] = text.split('\n')
    if methods:
        scope = replace(scope,methods=frozenset(scope.methods)|methods.keys(),
                        text_methods=frozenset(scope.text_methods)|{k for k,v in methods.items() if v=='str'})
    return (raw if lines is None else '\n'.join(lines).encode()),scope
