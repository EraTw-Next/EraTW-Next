"""4.981 fairy idol lane, ordinary v17 map and banquet profile.

Append decl(new) once to the candidate-only extension header. Grant that
header in prepare and project, not in the original build. connect runs after
A2; roots(roots, edges) following c3.require_reset additionally allows the
real 271 / job / contest / concert entry points to close independently.
Run install after all old-file relowering and the extension header append.
"""
from dataclasses import replace
import re

from . import kojo_calls as kc, kojo_fairies as fair, kojo_relations as rel
from .compiler import Op, lower
from .kojo_indices import _read
from .terms import Builtin, Call, Expr, Invalid, Literal, Slot

_IDOL = fair.TF + 'IDOL.ERB'
_CUP = fair.TF + 'CONTEST.ERB'
_NATIVE = fair.TF + 'NATIVE.ERB'
_DAILY = fair.TF + 'DAILY_VARIANTS.ERB'
_AUX = {'TF_NATIVE_AFF', 'TF_NATIVE_TRUST', 'TF_NATIVE_READY'}
_STATE = re.compile(r'\b(?:TFI_(?:COUNT|LAST_DAY|SCORE|GRAD_DAY|FLOOR|JOB_DAY|PLAN_DAY|PLAN_PLACE|DEBUT|PLAYERS|PAID)|TFC_(?:STATE|DATE|PLACE|INVITER|CHALLENGER|REMIND_DAY|PROMPTED|REPORTED|FAIRY_SCORE|BAND_SCORE|WINNER|COMPANION|SIDE|PRACTICE|PRACTICE_COUNT|ROSTER_DAY|BUSY|CROWD)|TF_NATIVE_(?:AFF|TRUST|READY)|CUSTOM_JOB_DESC)\b')


def _text(new, path):
    return _read(new, path).decode('utf-8-sig').replace('\r\n', '\n')


def _private(line):
    return _STATE.sub(lambda m: 'V22F_' + m[0], line).replace('人物数量上限', '300')


def decl(new):
    if not re.search(r'(?m)^#DIM CONST 人物数量上限\s*=\s*300\b', _text(new, 'ERB/DIM.ERH')):
        raise Invalid('v22f-character-limit')
    out = []
    for path in (_IDOL, _CUP, _NATIVE):
        for line in _text(new, path[:-1]+'H').splitlines():
            m = re.match(r'^#DIM (?:SAVEDATA )?(\w+)', line)
            if not m or (path == _NATIVE and m[1] not in _AUX):
                continue
            if not _STATE.fullmatch(m[1]):
                raise Invalid('v22f-layout-'+m[1])
            out.append(_private(line.partition(';')[0].strip()))
    # Only the job caption cell is used. Just like CUSTOM_JOB_DESC this is
    # character-local, not saved; EVENTLOAD rebuilds it from the approved job.
    out.append('#DIMS CHARADATA V22F_CUSTOM_JOB_DESC, 1')
    return ('\n'.join(out)+'\n').encode()


def _commands(new, slot, key):
    # Keep all four public COM modes, but no new wildcard KOJO labels. Each
    # speaker's own name, eligibility, help and action come from that book.
    show = 'TFI_SHOW' if slot == 1 else 'TFC_SHOW'
    code = [f'@{key}(ARG,{show})', '#DIM DYNAMIC '+show, 'SELECTCASE NO:TARGET']
    for no in fair.BOOKS:
        path = fair.DIR[no] + f'M_KOJO_K{no}_IDOL.ERB'
        src = _text(new,path)
        code += ['CASE '+str(no), 'SELECTCASE ARG']
        for n, kind in enumerate(('COM_NAME','COM_ABLE','COM','CAN_COM')):
            body = rel._block(src, f'KOJO_三妖精_{kind}_K{no}_{slot}').splitlines()[1:]
            if n == 3:
                if body[0].strip() != '#DIM DYNAMIC '+show:
                    raise Invalid('v22f-show-parameter')
                body = body[1:]
            code += ['CASE '+str(n), *body]
        code += ['ENDSELECT']
    return '\n'.join(code+['ENDSELECT','RETURN 0',''])


def _sources(new):
    for slot,key in ((1,'V22F_CLASS'),(2,'V22F_CUP')):
        yield fair.DIR[5]+'M_KOJO_K5_IDOL.ERB', _commands(new,slot,key)
    # Source CALC_RANK has REF outputs. Extract its ordinary-profile integer
    # thresholds rather than binding a REF argument to a temporary value.
    ranks = rel._block(_text(new, 'ERB/COMMON.ERB'), 'CALC_RANK')
    for scale, name in (('MAX_50000','LOVE'),('MAX_20000','TRUST')):
        body = ranks.split('CASE "'+scale+'"',1)[1].split('ENDSELECT',1)[0]
        cuts = re.findall(r'CASE IS >=\s*(\d+)\s+RANK\s*=\s*(\d+)',body)
        if [int(b) for a,b in cuts] != list(range(9)) or 'RANK_NUM = 10' not in body:
            raise Invalid('v22f-rank-'+scale)
        yield 'ERB/COMMON.ERB', '@V22F_'+name+'(ARG)\n#FUNCTION\n' + ''.join(
            f'SIF ARG >= {a}\n    RETURNF {b}\n' for a,b in cuts) + 'RETURNF 9\n'
    # Resolve the actual ordinary-map table for the installed 0..10 profile.
    # Unlike a third-party helper with an implicit return, the private method
    # has a typed zero result for a missing replacement, as the VM does.
    path = 'ERB/MOVEMENTS/物件関連/PLACE_拠点別分岐.ERB'
    original = rel._block(_text(new, path), 'GET_MAP_REPLACEMENT')
    arms = re.findall(r'CASE (\d+)\s+OUTID = MAP_SEARCH_REPLACEMENT_(\d+)\(ARG\)', original)
    if arms == [(str(i), str(i)) for i in range(12)] and 'SIF OUTID > 0' in original:
        yield path, ('@V22F_MAP(ARG)\n#FUNCTION\n#DIM DYNAMIC V22F_ID\n'
                     'V22F_ID = GET_MAPID(ARG)\nSIF MAIN_MAP == V22F_ID\n    RETURNF ARG\n'
                     'SELECTCASE V22F_ID\n' + ''.join(
                         f'CASE {i}\n    V22F_ID = MAP_SEARCH_REPLACEMENT_{i}(ARG)\n' for i in range(11))
                     + 'CASEELSE\n    V22F_ID = ARG\nENDSELECT\nRETURNF MAX(0,V22F_ID)\n')
    yield _IDOL, """@V22F_WORK(ARG)
CALL TFI_WORK_SCENE(ARG)
RETURN RESULT
"""
    yield _DAILY, """@V22F_PERFORM()
CALL TFDV_ROUTE(416)
RETURN RESULT
"""
    yield _IDOL, """@V22F_JOB(ARG)
SIF !TF_SCRIPT_ON(ARG)
    RETURN 0
CALL TFI_JOB_SETUP(ARG)
RETURN RESULT
"""
    # EVENTLOAD snapshots the real TCVAR schedule before resuming TRAIN.
    # Rebuild only the transient label. Never restart a cancelled shift.
    job = rel._block(_text(new,_IDOL), 'TFI_JOB_SETUP')
    caption, = [line for line in job.splitlines() if line.startswith('CUSTOM_JOB_DESC:TFI_I:')]
    yield _IDOL, """@V22F_RECOVER()
#DIM DYNAMIC TFI_I
#DIM DYNAMIC TFI_N
FOR TFI_N, 5, 8
    TFI_I = TFI_INDEX(TFI_N)
    SIF TFI_I < 0 || TCVAR:TFI_I:325 < 0 || TCVAR:TFI_I:326 < 0 || !TFI_IS_JOB(TFI_I)
        CONTINUE
""" + caption + '\nNEXT\nRETURN 0\n'
    # The ordinary profile has no ADD_BANQUETS reservations 44/45. Only
    # roll back this subsystem's live booking and same-day matching job.
    yield _NATIVE, """@V22F_SYNC()
#DIM DYNAMIC V22F_N
#DIM DYNAMIC V22F_I
FOR V22F_N, 5, 8
    V22F_I = TFI_INDEX(V22F_N)
    SIF V22F_I < 0
        CONTINUE
    IF TF_SCRIPT_ON(V22F_I)
        CALL TF_NATIVE_ENABLE_KOJOCOM(V22F_N)
    ELSEIF TFI_JOB_DAY:(V22F_N - 5) == DAY && TFI_PLAN_DAY == DAY && TFI_PLAN_PLACE && CFLAG:V22F_I:350 == 45 && CFLAG:V22F_I:326 == GET_MAP_REPLACEMENT(TFI_PLAN_PLACE)
        BASE:V22F_I:13 = 0
        CFLAG:V22F_I:325 = 0
        CALL 仕事内容設定(V22F_I)
    ENDIF
NEXT
RETURN 0
"""
    yield _CUP, """@V22F_TICK(ARG)
IF !TF_SCRIPT_ALL()
    SIF GROUPMATCH(TFC_STATE,1,2)
        TFC_STATE = 0
    RETURN 0
ENDIF
SIF TF_NATIVE_LEADER() < 0
    RETURN 0
CALL TFC_TICK(ARG)
RETURN 0
"""
    # Snapshot immediately on COM416 entry. The only positive RETURN in the
    # installed command is its final one, after all listener writes.
    before = rel._block(_text(new,_NATIVE), 'TF_NATIVE_BEFORE_COM')
    listeners = before.split('IF SELECTCOM == 416\n',1)[1].split('ELSEIF SELECTCOM == 418',1)[0]
    yield _NATIVE, """@V22F_BEFORE()
#DIM DYNAMIC TFN_I
#DIM DYNAMIC TFN_P
CALL TFI_CONCERT_RESET()
VARSET TF_NATIVE_READY
SIF TF_NATIVE_LEADER() < 0
    RETURN 0
""" + listeners + 'RETURN 0\n'
    yield _NATIVE, """@V22F_AFTER()
SIF TF_NATIVE_LEADER() < 0
    RETURN 0
CALL TF_NATIVE_CONCERT_BONUS()
RETURN 0
"""


# Verified ordinary cells shared by the old movement, performance and job
# routines. BANQUET 9106 is not an index of the v17 CFLAG bank.
_COLUMNS = {'工作開始':325,'工作結束':326,'沒法幫忙':315,'工资':316,'礼物':324,'着替え':190,
            '職場':326,'職種':350,'工作量':13,'現在位置':300,'约会中':12,'大荒れ予報の日':237,
            '音楽知識':161,'音楽技能':45,'演奏経験':79,'舞踏経験':83,'演奏参加':298,'演奏日時':299,
            '使用楽器':141,'信頼度':4,'好感度':2,'産休中':914,'招待':336,'宴会参加':20,'同行':320}
_COL = re.compile(r':('+'|'.join(_COLUMNS)+r')\b')


def _adapt(code):
    code = _COL.sub(lambda m: ':'+str(_COLUMNS[m[1]]),code)
    code = code.replace('GET_MAP_REPLACEMENT(', 'V22F_MAP(')
    return _private(code.replace('P202中央广场','202').replace('P811境内','811').replace('JOB_音楽','45'))


def prepare(new,scope,package,project_in,aliases):
    # Parsing visibility only. All calls, including to K5 helpers, are
    # checked against the actual typed targets by the main counter pass.
    methods = {'tf_script_on','tf_script_all','tf_native_leader','tfi_index','tfi_is_job',
               'tfi_gate','tfi_slot','tfi_concert_ready'}
    view = replace(scope,dialogue_operands=True,methods=frozenset(scope.methods)|methods)
    result = {}
    # A generated method has to be visible while lowering its own header,
    # not just later when an incoming body references it.
    definitions = list(_sources(new))
    view = kc.helper_symbols(view, [(src[1:].partition('(')[0].casefold(), src.encode())
                                    for _, src in definitions if '#FUNCTION' in src])
    for path,src in definitions:
        key = src[1:].partition('(')[0].casefold()
        if package.labels[key] or package.declarations[key.upper()] or key in result:
            raise Invalid('v22f-name-'+key)
        raw = _adapt(src).encode()
        group = project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        if len(group) != 1 or group[0].name != key or group[0].prefix_calls or not kc.auxiliary_frame(group[0]):
            print('v22f unavailable:', key, [u.issues[:2] for u in group[:2]])
            continue
        result[key] = path+'#'+key, raw, group[0]
    return result


def _rewrite(code):
    # TFI_MENU only: replace the label and its exact seven-line choice
    # transfer with a structured retry. An invalid number never shifts a bit.
    code = code.replace('$TFI_CHOOSE','WHILE 1')
    code = re.sub(r'(?m)^IF INRANGE\(TFI_PICK, 5, 7\)\n[ \t]+SIF !GETBIT\(TFI_M, TFI_PICK - 5\)\n[ \t]+GOTO TFI_CHOOSE\n[ \t]+TFI_M = 1 << \(TFI_PICK - 5\)\nELSEIF TFI_PICK != 8\n[ \t]+GOTO TFI_CHOOSE\nENDIF$',
                  'SIF TFI_PICK == 8\n    BREAK\nSIF !INRANGE(TFI_PICK,5,7) || !GETBIT(TFI_M,TFI_PICK-5)\n    CONTINUE\nTFI_M = 1 << (TFI_PICK-5)\nBREAK\nWEND',code)
    code = _adapt(code)
    code = re.sub(r'CALLF CALC_RANK\(CFLAG:TFI_I:2, "MAX_50000", TFI_R, TFI_N\)',
                  'TFI_R = V22F_LOVE(CFLAG:TFI_I:2)',code)
    code = code.replace('SIF TFI_N != 10 || TFI_R > 4','SIF TFI_R > 4')
    code = code.replace('CALLF CALC_RANK(CFLAG:TFI_I:4, "MAX_20000", TFI_R, TFI_N)',
                        'TFI_R = V22F_TRUST(CFLAG:TFI_I:4)')
    code = code.replace('RETURNF TFI_N == 10 && TFI_R <= 5','RETURNF TFI_R <= 5')
    code = code.replace('YOUBI_MATCH(DAY, "木日")','GROUPMATCH(DAY % 7,4,0)')
    # The old scheduler has a single banquet and stores participation and
    # work types 48..51, not a separate new-DLC booking table.
    code = code.replace('ADD_BANQUET_PREVENT_MOVEMENT(TFI_I)',
                        '(FLAG:30 > 0 && GROUPMATCH(CFLAG:TFI_I:350,48,49,50))')
    code = re.sub(r'CFLAG:(TFC_I|TFCROWD_I):BANQUET\b',
                  r'(CFLAG:\1:20 || (FLAG:30 > 0 && INRANGE(CFLAG:\1:350,48,51)))',code)
    # The installed GET_JOBPLACE and GET_MAP_REPLACEMENT use MAIN_MAP.
    # Use that same projection on both sides, never borrow a GMF-only slot.
    code = re.sub(r'(?m)^IF GMF_GETBIT\("幻想乡大地图"\)\n[ \t]+RETURNF CFLAG:TFI_I:326 == V22F_TFI_PLAN_PLACE\nENDIF$',
                  '\n\n',code)
    # QUICK_SWITCH_MAP on an ordinary map sets the outing map and places
    # followers at the entrance. TRAVEL immediately places the same followers
    # and remembered crowd at the stage, with no intervening user code.
    code = re.sub(r'(?m)^IF GMF_GETBIT\("幻想乡大地图"\)\n[^\n]*\n[ \t]+CALL QUICK_SWITCH_MAP\(GET_MAPID\(V22F_TFC_PLACE\), 0, GMF_MAP_MODE \? 2 # 1\)\nELSEIF MAIN_MAP != GET_MAPID\(V22F_TFC_PLACE\)\n[ \t]+CALL QUICK_SWITCH_MAP\(GET_MAPID\(V22F_TFC_PLACE\)\)\nENDIF$',
                  'IF MAIN_MAP != GET_MAPID(V22F_TFC_PLACE)\n    CFLAG:MASTER:12 = GET_MAPID(V22F_TFC_PLACE)\nENDIF\n\n\n',code)
    return code


def project(raw,requests,held,scope,ports):
    if not requests or requests[0]['author'] != fair.AUTHOR:
        return raw,scope
    path = requests[0]['path']
    lines = raw.decode('utf8').split('\n')
    methods = ('v22f_love','v22f_trust','v22f_map')
    scope = kc.helper_symbols(scope, [(k,ports[k][1]) for k in methods if k in ports])
    for row in requests:
        key = row['name'].casefold()
        if key in held:
            continue
        first,last = row['line']-1,row['end']
        if path in (_IDOL,_CUP,fair.TF+'CONTEST_TEXT.ERB') or key in ('tfdv_stage','tf_native_concert_bonus'):
            src = '\n'.join(lines[first:last])
            revised = _rewrite(src)
            if src.count('\n') != revised.count('\n'):
                raise Invalid('v22f-span-'+key)
            lines[first:last] = revised.split('\n')
        elif re.fullmatch(r'm_kojo_三妖精_event_k[567]_13',key):
            for i in range(first,last):
                lines[i] = lines[i].replace('CALL TFI_WORK_SCENE(TARGET)','CALL V22F_WORK(TARGET)')
        elif re.fullmatch(r'm_kojo_三妖精_message_com_k[567]_416_1',key):
            for i in range(first,last):
                lines[i] = lines[i].replace('CALL TFDV_ROUTE(416)','CALL V22F_PERFORM()')
    return '\n'.join(lines).encode(),scope


# These are state dependencies, not invented calls. install binds each
# writer to an existing VM hot path. No writer is called by a read method.
_REQUIRED = {
    'v22f_class': {'v22f_sync'},
    'v22f_job': {'v22f_class','v22f_recover'},
    'v22f_work': {'v22f_job'},
    'v22f_tick': {'v22f_job','v22f_cup'},
    'v22f_cup': {'v22f_tick'},
    'v22f_perform': {'v22f_tick'},
    'v22f_before': {'v22f_class','v22f_after'},
    'v22f_after': {'v22f_before'},
}


def connect(edges):
    for name, required in _REQUIRED.items():
        if name in edges:
            edges[name].update(required)


def roots(roots,edges):
    # After the incoming pass: the ordinary event graph has no 271/272
    # implementation roots. Register only hooks actually installed below.
    for k in ('v22f_class','v22f_job','v22f_tick','v22f_before'):
        if k in edges:
            roots[k] = {k}
    for reader, writer in (('tfi_is_job','v22f_job'),('tfdv_stage','v22f_tick')):
        if reader in edges:
            edges[reader].add(writer)


def install(build,selected):
    if 'v22f_class' not in selected:
        return build
    files = dict(build.files)
    for k,needs in _REQUIRED.items():
        if k in selected and not needs <= selected:
            raise Invalid('v22f-incomplete-'+k)

    def splice(name,edit,path=None):
        (p,u), = [(p,u) for p,group in files.items() if path is None or p==path
                  for u in group if u.name == name]
        revised = replace(u,ops=tuple(edit(u.ops)))
        files[p] = tuple(revised if x is u else x for x in files[p])

    def dispatch(ops):
        i, = [i for i,o in enumerate(ops) if o.kind=='select' and o.at.line==1042
              and o.value==Slot('ARG',(1,))]
        at = ops[i].at
        actor = Builtin('GROUPMATCH',(Slot('NO',('TARGET',)),5,6,7))
        book = Expr('==',(Slot('RESULTS',(0,)),Literal('_三妖精')))
        added = []
        for n, service in ((1,'v22f_class'),(2,'v22f_cup')):
            if service not in selected:
                continue
            slot = Expr('==',(Slot('ARG',(3,)),n))
            gate = Expr('&&',(Expr('&&',(book,slot)),actor))
            added.extend((Op('if',gate,at),Op('jump',Call(service,(Slot('ARG',(1,)),Slot('ARG',(4,)))),at),
                          Op('end',None,at)))
        return (*ops[:i],*added,*ops[i:])
    splice('kojo_message_send',dispatch,fair.SEND)

    def schedule(ops):
        # After the existing busy/banquet/maternity returns and -1 reset;
        # on success run the existing GET_JOBPLACE postlude exactly once.
        i, = [i for i,o in enumerate(ops) if o.at.line==68 and o.kind=='select' and o.value==Slot('ARG',(0,))]
        j, = [i for i,o in enumerate(ops) if o.at.line==991 and o.kind=='end-select']
        if j<=i or ops[j+1].kind!='if' or ops[j+2].value.value.name!='get_jobplace':
            raise Invalid('v22f-job-postlude')
        return (*ops[:i],Op('call',Call('v22f_job',(Slot('ARG',(0,)),)),ops[i].at),
                Op('if',Expr('!',(Slot('RESULT',(0,)),)),ops[i].at),*ops[i:j+1],
                Op('end',None,ops[j].at),*ops[j+1:])

    def caption(ops):
        view = replace(build.symbols,methods=frozenset(build.symbols.methods)|{'tfi_is_job'})
        raw = b'@V22F_CAPTION(ARG)\n#FUNCTIONS\nSIF ARG >= 0 && ARG < CHARANUM && TCVAR:ARG:325 >= 0 && TCVAR:ARG:326 >= 0 && TFI_IS_JOB(ARG)\n    RETURNF V22F_CUSTOM_JOB_DESC:ARG:0\nRETURNF ""\n'
        view = kc.helper_symbols(view, [('v22f_caption', raw)])
        part, = lower(raw,author=False,aliases=dict(build.profile.aliases),symbols=view)
        if (part.issues or [op.kind for op in part.ops] != ['if','return-text-method','end','return-text-method']
                or part.ops[-1].value != Literal('')):
            raise Invalid('v22f-caption:'+str(part.issues[:1]))
        # The false branch runs the installed GET_JOBNAME body, not the fragment's standalone tail.
        return tuple(o._replace(at=ops[0].at) for o in part.ops[:-1])+ops

    if 'v22f_job' in selected:
        splice('仕事内容設定',schedule)
        splice('get_jobname',caption)
        splice('eventload',lambda ops:(Op('call',Call('v22f_recover',()),ops[0].at),*ops),'ERB/SYSTEM.ERB')

    def advance(at,ui):
        yield Op('call',Call('v22f_sync',()),at)
        if 'v22f_tick' in selected:
            yield Op('call',Call('v22f_tick',(ui,)),at)

    def tail(ops):
        return (*ops,*advance(ops[-1].at,1))
    splice('eventtrain',tail,'ERB/イベント関連/BEFORETRAIN.ERB')
    splice('eventcomend',tail,fair.END)

    def night(ops):
        for o in ops:
            if o.kind=='call' and o.value.name=='dailyevent':
                yield from advance(o.at,0)
            yield o
            if o.kind=='call' and o.value.name=='chara_diary_aftertrain':
                yield from advance(o.at,0)
    splice('eventend',night,'ERB/イベント関連/AFTERTRA.ERB')

    def concert(ops):
        if ops[-1].kind!='return' or ops[-1].value!=1 or ops[0].value.dest!=Slot('TFLAG',(141,)):
            raise Invalid('v22f-com416-boundaries')
        return (Op('call',Call('v22f_before',()),ops[0].at),*ops[:-1],
                Op('call',Call('v22f_after',()),ops[-1].at),ops[-1])
    if 'v22f_before' in selected:
        splice('com416',concert)
    return replace(build,files=files)
