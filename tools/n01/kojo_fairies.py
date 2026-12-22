"""The 4.981 three-book script. No declarations or aliases in the v17 input scan."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_relations as rel
from .compiler import lower
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Invalid, calls

AUTHOR = '幻想乡最完美的三妖精'
BOOKS = {i: (i, AUTHOR, (folder, AUTHOR)) for i, folder in enumerate(
    ('005 Sunny [サニー]', '006 Luna [ルナ]', '007 Star [スター]'), 5)}
ROOT = 'ERB/口上・メッセージ関連/個人口上/'
DIR = {i: ROOT + '/'.join(book[2]) + '/' for i, book in BOOKS.items()}
TF = DIR[5] + 'THREE_FAIRIES_'
MARRIAGE = 'ERB/fromEN/Addition/Marriage/'
PROPOSE = MARRIAGE + 'Add_CUSTOM_COM13 Propose.ERB'
DISH = 'ERB/Headers/DISHTYPE_TAGS.ERH'
SEND = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
SHOP = 'ERB/SHOP関連/SHOP.ERB'
COM = 'ERB/コマンド関連/COMF/'
COM270 = COM + 'COMF270-299KOJO.ERB'
COMMANDS = {COM + '日常系/COMF' + name + '.ERB': name[:3] for name in (
    '301 お茶を淹れる', '304 仕事を手伝う', '368 自由行動に付き合う', '436 読書', '445 採集する')}
END = 'ERB/イベント関連/EVENTCOMEND.ERB'
SCRIPT = 'zz-kojo-delta/99996.erb'
HEADER = 'zz-kojo-delta/s-fairies.erh'
LOCK = {
    PROPOSE: '96ABF6E6C127EBE68A3A5FC71F185D35B95882F5BF8B239BA56EEDC38E72A59E',
    rel.MISC: '61E7D37DE13E7CFB3C5E65813CA1B5DC1EED79285B7B8BD07983E3D9DE51EE7E',
    DISH: '5B2F176E0E1BC1A3CC2D68C29E5EE2F17451E0526F90A0CC92FA056F74A656C9',
    TF+'THEME.ERB': '424ACEEEF7704C1EA2F902D628ECBA9B924341FA7ED811B6D783807ADDC4B9CA',
    TF+'PLACE.ERH': '4E0D8533EF87E810D72D6AA877B744B070CDFB3304782C7C1F08E3BB98DD3586',
    TF+'THEME.ERH': 'D9C00E266CE0E3BB9186C60820F3558246D840BCEB0B748872DDF6B61E27FD87',
    TF+'DAILY_FILL.ERH': 'FA6CAC090A299557F84A14214CF6F5A21FBF22A8CE73E3C4E9697AE97AE331A0',
    DIR[5]+'M_KOJO_K5_MARRIAGE.ERB': '442FE22F759E94B5A06E8922DAA1EE70743C4BCF771B1DFCC6DBA53811DAF3E0',
    DIR[6]+'M_KOJO_K6_MARRIAGE.ERB': '95723343FBD30084A6730F15E9A6B8F07D5C7A9B0134F4D782A9E2FE1FBB1253',
    DIR[7]+'M_KOJO_K7_MARRIAGE.ERB': '13506D0F63B43026EB50460518FDDF0F6EAFD6F3880A7B1FA779FB88B43CAE9C',
}
# Only the three nullary slots share the public TRY domain. CAN_COM is typed separately.
PUBLIC = {f'kojo_三妖精_{kind}_k{i}_0': line for i in BOOKS for kind, line in (
    ('com_name', 1045), ('com_able', 1048), ('com', 1054))}
REG = {f'm_kojo_k{i}_1' for i in BOOKS}
INIT = {f'm_kojo_三妖精_flagsetting_k{i}' for i in BOOKS}


def require(test, msg):
    if not test:
        raise Invalid('fairies-' + msg)


def locked(new, path):
    data = _read(new, path)
    require(sha256(data).hexdigest().upper() == LOCK[path], path)
    return data.decode('utf-8-sig').replace('\r\n', '\n')


def header(new):
    # Transient fields really are transient, in particular the 30-minute meeting window.
    data = []
    for path, names in [(TF+'PLACE.ERH', 'TFPT_PENDING TFPT_MET_DAY TFPT_MET_TIME'),
                        (TF+'DAILY_FILL.ERH', 'TFDF_LAST_PICK'),
                        (TF+'NATIVE.ERH', 'TF_NATIVE_KOJOCOM_INIT'),
                        (TF+'THEME.ERH', 'TFT_READ_DAY TFT_READ_TIME TFT_BOOK TFT_TEA_DAY TFT_TEA_ROOM '
                         'TFT_GATHER_DAY TFT_ITEM TFT_WORK_DAY TFT_TREE_READ_DAY TFT_TREE_READ_ROOM '
                         'TFT_GATHER_BEFORE TFT_SEEN_MASK TFT_CMD TFT_ITEM_SUM'),
                        (MARRIAGE+'Add_Marriage.ERH', 'LEGAL_SPOUSE MARRIAGE_STATE')]:
        text = locked(new, path) if path in LOCK else _read(new, path).decode('utf-8-sig')
        for name in names.split():
            line, = re.findall(r'(?m)^#DIM (?:SAVEDATA )?'+name+r'\b[^;\r\n]*', text)
            data.append(line.strip())
    require(data[4] == '#DIM SAVEDATA TF_NATIVE_KOJOCOM_INIT, 3' and
            data[-2:] == ['#DIM SAVEDATA LEGAL_SPOUSE','#DIM SAVEDATA MARRIAGE_STATE'], 'header')
    # Talent 221, Item 989, TFLAG 913 and QoL engagement log have no compatible v17 producers.
    data.extend(['#DIM CHARADATA SAVEDATA KJI_WIFE, 1', '#DIM SAVEDATA KJI_RINGS',
                 '#DIM SAVEDATA KJI_PROPOSED_DAY', '#DIM CHARADATA SAVEDATA KJI_ENGAGED_DAY, 1'])
    return ('\n'.join(data)+'\n').encode()


def fields(raw, pos):
    scope = Symbols(native=True, engine_ordered=True, macro_names=set())
    scope.header(HEADER, raw, strict=True, source=pos)
    require(len(scope.shared) == len(raw.splitlines()), 'fields')
    return scope.shared


def append(build, sources, decl):
    require(HEADER not in sources and build.manifest[-1].path == rel.HEADER, 'order')
    scope = rel._extend(build.symbols, fields(decl, len(build.manifest)))
    sources[HEADER] = decl
    return replace(build, symbols=scope, manifest=(*build.manifest, rel._source(HEADER, decl)))


def verify_layout(build, new):
    raw = header(new)
    suffix = list(fields(raw, len(build.manifest)-1).items())
    actual = list(build.symbols.shared.items())
    require(build.manifest[-1] == rel._source(HEADER, raw) and build.manifest[-2].path == rel.HEADER
            and actual[-len(suffix):] == suffix and not (dict(actual[:-len(suffix)]).keys() & dict(suffix).keys()), 'layout')
    prior = replace(build.symbols, shared=dict(actual[:-len(suffix)]))
    return replace(build, manifest=build.manifest[:-1], symbols=prior)


def adapt(text):
    # Restrict translations to logical/assignment statements, never authors' dialogue.
    def expr(m):
        s = re.sub(r'\bTALENT:(?:(\w+):)?妻\b', lambda a:'KJI_WIFE:'+(a[1] or 'TARGET')+':0', m[0])
        for key, value in [(':機嫌', ':15'), (':うふふ', ':317'), (':接吻经验', ':27'),
                           ('TFLAG:ProposedToday', '(KJI_PROPOSED_DAY == DAY + 1)'),
                           ('ITEM:結婚指輪', 'KJI_RINGS'), ('ITEM:结婚戒指', 'KJI_RINGS'),
                           ('FLAG:デート相手','FLAG:73')]:
            s = re.sub(re.escape(key)+r'\b', value, s)
        # No polygamy or magic-grimoire DLC in v17. Specialize the disabled branches only.
        return s.replace('MARRIAGE_STATE && !FLAG:一夫多妻', 'MARRIAGE_STATE').replace(' || M_TFLAG:魔导书', '')
    text = re.sub(r'(?mi)^[ \t]*(?:IF|ELSEIF|SIF|RETURNF|KJI_WIFE:|TALENT:|ITEM:)[^;\n\r]*', expr, text)
    return re.sub(r'(?m)^([ \t]*CASE )DISHTYPE_(轻食|主食|甜点)\b',
                  lambda m:m[1]+'"'+('軽食' if m[2]=='轻食' and ',' not in text[m.end():text.find('\n',m.end())] else m[2])+'"', text)


def script(new):
    for bank, row in [('Talent','221,妻,'),('Item','989,结婚戒指,1000000,'),('TFLAG','913,ProposedToday,'),('TCVAR','18,本回初吻')]:
        require(any(s.startswith(row) for s in _read(new,'CSV/'+bank+'.csv').decode('utf-8-sig').splitlines()), bank)
    dish = locked(new, DISH)
    require(all(f'#DIMS CONST DISHTYPE_{x} = "{x}"' in dish for x in ('轻食','主食','甜点')), 'dish')
    src = locked(new, PROPOSE)
    text = ''.join(rel._block(src, name) for name in ('ADD_CUSTOM_COM13','ADD_CUSTOM_COM_ABLE13','ADD_PROPOSAL_CHECK'))
    text, count = re.subn(r'(?ms)^IF CA_ENABLED && CA_ENTITY_UID:TARGET:0\n.*?^ENDIF\n', '', text)
    require(count == 2, 'non-CA')
    text = text.replace('SIF FLAG:一夫多妻 && TALENT:妻','SIF TALENT:妻')
    text = text.replace('CALL QoL_Info_Write(TARGET, Qol_Dates_Engagement)', 'KJI_ENGAGED_DAY:TARGET:0 = DAY')
    text = text.replace('TFLAG:ProposedToday = 1', 'KJI_PROPOSED_DAY = DAY + 1')
    text += rel._block(locked(new, rel.MISC), 'IS_FIRSTKISS_TURN').replace(':キス未経験',':6').replace(':本回初吻',':18')
    text = adapt(text) + '''@KJI_BUY_RING
SIF MONEY < 1000000
    RETURN 0
MONEY -= 1000000
KJI_RINGS ++
RETURN 1
'''
    require('KJI_WIFE:TARGET:0 = 1' in text and 'KJI_RINGS --' in text and 'FLAG:一夫多妻' not in text, 'proposal')
    # KOJO%RESULTS%_COM_K also matches KOJO_三妖精_CAN_COM_K when RESULTS
    # ends in _CAN. Keep those one-argument bodies outside this nullary domain.
    text += '@KJI_CAN_270(TFP_SHOW)\n#DIM DYNAMIC TFP_SHOW\nSELECTCASE NO:TARGET\n'
    for i in BOOKS:
        entry = f'KOJO_三妖精_CAN_COM_K{i}_0'
        block = rel._block(locked(new, DIR[i]+f'M_KOJO_K{i}_MARRIAGE.ERB'), entry)
        signature = f'@{entry}(TFP_SHOW)\n#DIM DYNAMIC TFP_SHOW\n'
        require(block.startswith(signature), entry)
        text += f'CASE {i}\n' + block[len(signature):]
    return (text + 'ENDSELECT\nRETURN -1\n').encode()


def scope_for(view, raw, decl):
    blocks = [(m[1].casefold(), m[0].encode()) for m in re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)',raw.decode())]
    return kc.helper_symbols(rel._extend(view, fields(decl, 0)), blocks)


def prepare(new, scope, package, unique, aliases):
    raw, decl = script(new), header(new)
    view = scope_for(scope, raw, decl)
    group = lower(raw, author=False, aliases=aliases, symbols=view)
    ports = {u.name:u for u in group}
    require(len(ports) == len(group) == 6 and 'kji_can_270' in ports, 'ports')
    for key, u in ports.items():
        require(not (package.labels[key] or package.declarations[key.upper()] or unique.get(key) or
                     key.upper() in scope.builtins or u.issues or not u.ops), key+str(u.issues[:1]))
    return raw, decl, ports


def share(methods, shared, index, unique, eligible):
    # The original common.share proof pins all three resolver digests and TF_PLAYER_NAME.
    require(set(shared) >= {BOOKS[6], BOOKS[7]} and all(k in index for k in REG), 'owners')
    grants = set()
    for book in BOOKS.values():
        for key, raw in tuple(methods.get(book, ())):
            if not key.startswith('tf') or key not in eligible or key in grants:
                continue
            row = index[key]
            if kc._book(row) != book or row['status'] != 'added' or unique[key] != 1 or row['conflict']:
                continue
            if book[0] != 5 and not re.fullmatch(r'tfd[cfpv]_(text|wine)_k'+str(book[0]),key):
                continue
            if key.startswith('tf26_') and row['path'] != TF+'FAMILY_CONTEXT.ERB':
                continue
            if not re.fullmatch(r'tf(?:26_\w+|_[a-z0-9_]+|d[cfpv]_\w+|pt_\w+|t_\w+|i_\w+|a_\w+)', key):
                continue
            grants.add(key)
            if b'#FUNCTION' in raw.upper() and key != 'tf_player_name':
                for peer in BOOKS.values():
                    if book != peer:
                        methods[peer].append((key, raw))
    return grants


def local_edges(row, direct, visible, grants):
    if kc._book(row) not in BOOKS.values():
        return visible
    return visible - (direct & grants)


def project(path, raw, requests, wife_users):
    # All requests have already passed the original inventory digest gate. Keep the
    # substituted stream together with the new IR for _view() and the dispatch audit.
    if path in LOCK:
        require(sha256(raw).hexdigest().upper() == LOCK[path], path)
    text = raw.decode('utf-8-sig').replace('\r\n','\n')
    for m in re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)', text):
        if re.search(r'(?mi)^\s*(?:ELSEIF|SIF|IF|RETURNF)\b[^;\n]*\bTALENT:(?:\w+:)?妻\b',m[0]):
            wife_users.add(m[1].casefold())
    text = adapt(text)
    if path == TF+'THEME.ERB':
        # Only the NOTE journal owns this slice. No fake farming levels, skill promotions or weather.
        lines = text.split('\n')
        for start,end in [(58,67),(70,77),(92,92),(99,102)]:
            for i in range(start-1,end):
                lines[i] = ''
        text = '\n'.join(lines)
    if path.startswith(TF+'DAILY_'):
        # The original guards restrict the runtime NO (not the character index) to 5..7.
        # Each arm evaluates the original arguments once, including RAND, and retains RESULT.
        new_lines, offsets = [], {}
        for number, line in enumerate(text.split('\n'),1):
            offsets[number] = len(new_lines) + 1
            match = re.fullmatch(r'\s*CALLFORM (TFD[CFPV]_(?:TEXT|WINE)_K)\{NO:TARGET\}(\(.+\))\s*',line)
            if match:
                new_lines.append('SELECTCASE NO:TARGET')
                for i in BOOKS:
                    new_lines.extend([f'CASE {i}',f'CALL {match[1]}{i}{match[2]}'])
                new_lines.append('ENDSELECT')
            else:
                new_lines.append(line)
        requests = [dict(r, line=offsets[r['line']]) for r in requests]
        text = '\n'.join(new_lines)
    return text.encode('utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'), requests


def public(sources, incoming, index, rejected):
    # These are public KOJO contract endpoints. The final bound routes are checked again
    # for unauthorized extra callers (including TRY misses), not just positive dispatch.
    require(sha256(sources[SEND]).hexdigest().upper() == '3BA446CBFD78365B6F85DD748C6934FC3BD2FFF957744C92BA01698B6BA29FD1'
            and sha256(sources[COM270]).hexdigest().upper() == 'BF80B86CBF82B8B80CB16AFB1F80532988292157BFC481ACB2056282BE508787', 'sender')
    for key in PUBLIC:
        if key not in incoming or rejected.get(key) != 'foreign-caller':
            continue
        row, u = index[key], incoming[key]
        actor = row['actor']
        require(kc._book(row) == BOOKS[actor] and row['path'] == DIR[actor]+f'M_KOJO_K{actor}_MARRIAGE.ERB'
                and row['status'] == 'added' and not u.method and kc.auxiliary_frame(u)
                and not u.params, 'public-'+key)
        del rejected[key]


def require_producers(key, needs, wife_users):
    if key in wife_users or key in PUBLIC:
        needs.update(PUBLIC)
        needs.update(INIT)
    if key == 'tfpt_just_met':
        needs.update(REG | {'tfpt_mark_encounter'})
    if key == 'tft_note':
        needs.update(('tft_before','tft_after','tf_native_leader'))


def writer(path, raw, selected):
    encoding = 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
    s = raw.decode(encoding).replace('\r\n','\n')
    def once(anchor, change):
        nonlocal s
        require(s.count(anchor) == 1, path+':'+anchor)
        s = s.replace(anchor, change)
    if path == SHOP:
        require('989' not in s, 'ring-key')
        once('PRINTLC [987]', 'PRINTFORML [989] - 结婚戒指（1000000） 持有 {KJI_RINGS}\nPRINTLC [987]')
        once('ELSEIF RESULT == 987', 'ELSEIF RESULT == 989\n\tCALL KJI_BUY_RING\nELSEIF RESULT == 987')
    elif path == SEND:
        # If a full encounter is blocked elsewhere, retain exactly its initial mark at
        # the real, visible registered encounter; don't duplicate it for an installed body.
        missing = [str(i) for i in BOOKS if f'm_kojo_三妖精_encounter_k{i}' not in selected]
        lines = s.split('\n')
        if 'tfpt_just_met' in selected and missing:
            require('CASE "ENCOUNTER"' in lines[28] and 'ENCOUNTER_K' in lines[47] and
                    lines[38].lstrip().startswith(';') and lines[43].lstrip().startswith(';'), 'encounter')
            guard = ' || '.join('NO:TARGET == '+i for i in missing)
            lines[38:44] = lines[39:43] + [f'SIF FLAG:口上文本設定 > 0 && RESULTS == "_三妖精" && ({guard})',
                                            '    CALL TFPT_MARK_ENCOUNTER(NO:TARGET)']
        if PUBLIC.keys() <= selected:
            require(lines[1057].lstrip().startswith(';') and lines[1058].strip()=='CASE 3'
                    and '_CAN_COM_K' in lines[1059] and lines[1065].lstrip().startswith(';'), 'can-com')
            lines[1057:1066] = [lines[1058],
                'SIF RESULTS == "_三妖精" && ARG:3 == 0 && GROUPMATCH(NO:TARGET,5,6,7)',
                '    JUMP KJI_CAN_270(ARG:4)', *lines[1059:1065]]
        s = '\n'.join(lines)
    elif path == END:
        once('CALL TURN_RESET', 'IF GROUPMATCH(SELECTCOM,301,304,368,436,445) && TF_NATIVE_LEADER() >= 0\n'
             '    CALL TFT_AFTER()\nENDIF\nCALL TURN_RESET')
    else:
        found, = re.finditer(r'(?m)^@COM'+COMMANDS[path]+r'[ \t]*\n(?:^(?:#|;)[^\n]*\n|^[ \t]*\n)*',s)
        s = s[:found.end()]+'SIF TF_NATIVE_LEADER() >= 0\n    CALL TFT_BEFORE()\n'+s[found.end():]
    return s.encode(encoding)


def add_ports(build, sources, package, provenance, prepared):
    raw, _, ports = prepared
    require(SCRIPT not in sources and build.manifest[-1].path < SCRIPT, 'port-order')
    package.labels.update(ports.keys())
    package.integer.update(k for k,u in ports.items() if u.method)
    sources[SCRIPT] = raw
    provenance[SCRIPT] = PROPOSE+' + '+rel.MISC+' + CSV/Item.csv'
    return replace(build, files={**build.files, SCRIPT:tuple(ports.values())},
                   manifest=(*build.manifest, rel._source(SCRIPT,raw)), engine_order=(*build.engine_order,SCRIPT))


def install(build, sources, selected, view):
    from . import kojo_dispatch
    paths = []
    if selected & PUBLIC.keys():
        require(PUBLIC.keys() <= selected and INIT <= selected, 'partial-proposal')
        paths.append(SHOP)
    if 'tfpt_just_met' in selected or selected & PUBLIC.keys():
        paths.append(SEND)
    if 'tft_note' in selected:
        paths.extend([*COMMANDS, END])
    files, manifest = dict(build.files), list(build.manifest)
    pos = {s.path:i for i,s in enumerate(manifest)}
    for path in paths:
        data = writer(path, sources[path], selected)
        if data == sources[path]:
            continue
        group = lower(data, author=False, aliases=dict(build.profile.aliases), symbols=view)
        errors = [(u.name,e.at.line,e.code) for u in group for e in u.issues]
        require(not errors and [u.name for u in group] == [u.name for u in files[path]], path+str(errors[:4]))
        if path == SEND and kojo_dispatch.TRAIN in selected:
            group = tuple(kojo_dispatch.arm(u) if u.name == 'kojo_message_send' else u for u in group)
        sources[path], manifest[pos[path]], files[path] = data, rel._source(path,data), group
    return replace(build, files=files, manifest=tuple(manifest))


def verify(build, selected):
    if not selected & PUBLIC.keys():
        return
    reached = set()
    for path, units in build.files.items():
        for u in units:
            for op in u.ops:
                for edge in calls(op.value):
                    if edge.name in PUBLIC:
                        # Each command checks its own availability before and after confirmation.
                        require(u.name in PUBLIC and '_com_k' in u.name and op.kind == 'call'
                                and edge is op.value and not edge.args
                                and edge.name == u.name.replace('_com_k', '_com_able_k'),
                                'direct-capture-' + edge.name)
                for key, steps in op.routes or ():
                    if key in PUBLIC and steps is not None:
                        require(path == SEND and u.name == 'kojo_message_send' and op.at.line == PUBLIC[key], 'capture-'+key)
                        reached.add(key)
    require(reached == PUBLIC.keys() and REG <= selected, 'com-routes: '+str(sorted((PUBLIC.keys()-reached) | (REG-selected))))



def family_fields(text, new, capacity):
    """Ordinary v17 family records: inspect occupied slots, not the release's larger table."""
    if not any(t in text for t in ('MAXCHILD','CHILD_',':NESTING')):
        return text
    require(capacity==10,'unexpected v17 family layout')
    dim=_read(new,'ERB/DIM.ERH').decode('utf-8-sig')
    ages=dict(re.findall(r'(?m)^#DIM CONST (CHILD_\w+)\s*=\s*(\d+)\b',dim))
    require('CHILD_自立' in ages and 'CHILD_自立前' in ages,'family ages')
    # The optional expanded producer is absent in the ordinary profile.
    # The v17 Talent 311 is unrelated and must never be read as NESTING.
    def adapt_line(m):
        code=m[0]
        if code.lstrip().upper().startswith(('#','@','PRINT','DATA')):
            return code
        code=re.sub(r' \|\| TALENT:\w+:NESTING\b|TALENT:\w+:NESTING \|\| | && !TALENT:\w+:NESTING\b','',code)
        code=re.sub(r'\bCHILD_DADDY:(\w+):(\w+)', r'CFLAG:\1:(880 + \2)',code)
        code=re.sub(r'\bCHILD_INDEPENDENT:(\w+):(\w+)',r'KFA_INDEPENDENT:\1:\2',code)
        return re.sub(r'"(?:[^"\\]|\\.)*"|\bCHILD_\w+\b|\bMAXCHILD\b',
                      lambda x:str(capacity) if x[0]=='MAXCHILD' else ages.get(x[0],x[0]),code)
    return re.sub(r'(?m)^[^;\r\n]+',adapt_line,text)
