"""4.981 relationship ports for the private candidate only (never the v17 scan)."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .batch import Source
from .compiler import lower
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Invalid


GROUP = 'ERB/fromEN/Addition/Group Dates/MOREDATES'
DATES = GROUP + '_HELPERS.ERB'
CONFIG = GROUP + '_CONFIG.ERB'
OPTION = 'ERB/SHOP関連/OPTION.ERB'
SATORI = 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB'
COMMON = 'ERB/COMMON.ERB'
DATE = 'ERB/イベント関連/DATE_CMN.ERB'
FIRST = 'ERB/ステータス計算関連/TRACHECK_LOST_VIRGIN.ERB'
MISC = 'ERB/魔改内容/Misc.ERB'
SCRIPT = 'zz-kojo-delta/99998.erb'
HEADER = 'zz-kojo-delta/relations.erh'
_LOCK = {
    GROUP + '.ERH': '2e98e11a4dd81eb6901894399bad6f21d0e84a5628cb8e063b7e82427b2291ec',
    DATES: '4d344906453c379dfe042f89d4147f6552cc21d41767dd7c9a4d667753cd1ba7',
    CONFIG: '5d70a92ac08afa5bde38ca1d49e3a66c46c1052c289c0ceb73e8ac405ef5d8ea',
    OPTION: '07ed5482621572a6305a7dde5bbe5565517b433d23ceeddac8bdda8220ce362b',
    SATORI: 'ad1ca041e846bf9def76dea494ab669546af0d10b6f26b70f268c0ddb65c1426',
    COMMON: '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c',
    DATE: 'c0ddef6b7dd63505599a31a3869cdea286765f3741700af7e86ef4180bf6fc3a',
    FIRST: '9d8e3996ec7587e00dc1930373ac4531923ef291d129b20f5bb033d4a7d95d04',
    MISC: '61e7d37de13e7cfb3c5e65813ca1b5dc1eed79285b7b8bd07983e3d9de51ee7e',
}


def _read_locked(new, path):
    raw = _read(new, path)
    if sha256(raw).hexdigest() != _LOCK[path]:
        raise ValueError('Unreviewed relation source: ' + path)
    return raw.decode('utf-8-sig').replace('\r\n', '\n')


def _block(text, name):
    block, = re.findall(r'(?ms)^@' + name + r'\b.*?(?=^@|\Z)', text)
    return '\n'.join(line for line in block.splitlines() if line.strip() and not line.lstrip().startswith(';')) + '\n'


def _source(name, raw):
    return Source(name, sha256(raw).hexdigest(), 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8')


def header(new):
    # Preserve the reference capacity, including the 200-cell copy loop in REMOVE.
    dim = _read(new, 'ERB/DIM.ERH').decode('utf-8-sig')
    if not re.search(r'(?m)^#DIM CONST 人物数量上限 = 300\b', dim):
        raise Invalid('date-capacity')
    lines = [line.split(';')[0].strip().replace('人物数量上限', '300').removesuffix(' = 0')
             for line in _read_locked(new, GROUP+'.ERH').splitlines()
             if line.startswith('#DIM SAVEDATA ') and 'HouseInvitationStatus' not in line]
    return ('\n'.join(lines)+'\n').encode()


def _fields(raw, pos):
    view = Symbols(native=True, engine_ordered=True, macro_names=set())
    view.header(HEADER, raw, strict=True, source=pos)
    if [(k.upper(), d.size) for k, d in view.shared.items()] != [
            ('MOREDATE', 1), ('DATEES', 300), ('DATESPREVLIKE', 300), ('NUMBEROFDATES', 1), ('特殊同行者', 1)
    ] or any(not d.save or d.chara or d.kind != 'int' for d in view.shared.values()):
        raise Invalid('date-fields')
    return view.shared


def _extend(scope, fields):
    if any(scope.has_shared(k) or k.upper() in scope.reserved or k.casefold() in scope.methods for k in fields):
        raise Invalid('date-state-conflict')
    return replace(scope, shared=scope.shared | fields, reserved=scope.reserved | {k.upper() for k in fields})


def append(build, sources, raw):
    if HEADER in sources or HEADER <= build.manifest[-1].path:
        raise Invalid('date-order')
    scope = _extend(build.symbols, _fields(raw, len(build.manifest)))
    sources[HEADER] = raw
    return replace(build, symbols=scope, manifest=(*build.manifest, _source(HEADER, raw)))


def verify_layout(build, new):
    # Return the preceding manifest only after validating the complete suffix.
    raw = header(new)
    fields = _fields(raw, len(build.manifest)-1)
    actual = list(build.symbols.shared.items())
    if build.manifest[-1] != _source(HEADER, raw) or actual[-len(fields):] != list(fields.items()):
        raise Invalid('date-layout')
    prior = replace(build.symbols, shared=dict(actual[:-len(fields)]))
    return replace(build, manifest=build.manifest[:-1], symbols=prior)


_DATE_NAMES = '''IS_IN_GROUP_DATE IS_DATING_WITH_PLAYER IS_TSUKIAU GET_DATE_PARTNER HAS_DATE_PARTNER
SET_SPECIAL_COMPANION CLEAR_SPECIAL_COMPANION HAS_SPECIAL_COMPANION GET_SPECIAL_COMPANION
HAS_ANY_COMPANION GET_ANY_COMPANION ADD_TO_GROUP_DATE SET_DATE_PARTNER CLEAR_DATE_PARTNER
CLEAN_GROUP_DATES REMOVE_FROM_GROUP_DATE'''.split()


def _kiss(new, common):
    # Private copies: don't change the ABI or effects of old ADD_KISS/AddEXP.
    mutual = _block(common, 'MUTUAL_KISS').replace('CALL ADD_KISS(', 'CALL KJ98_ADD_KISS(')
    add = _block(_read_locked(new, DATE), 'ADD_KISS').replace('@ADD_KISS(', '@KJ98_ADD_KISS(')
    add = add.replace('CALL SET_FIRSTKISS(', 'CALL KJ98_FIRSTKISS(')
    # The only AddEXP actuals in this pinned block are exp slots 41 and 27.
    add = add.replace('AddEXP("愛情経験",', 'KJ98_EXP(41,').replace('AddEXP("接吻经验",', 'KJ98_EXP(27,')
    first = _block(_read_locked(new, FIRST), 'SET_FIRSTKISS').replace('@SET_FIRSTKISS(', '@KJ98_FIRSTKISS(')
    for key, value in [('本回初吻', '18'), ('初吻丧失纪念日', '510'), ('初吻丧失互动对象', '511'),
                       ('初吻丧失目标对象', '512'), ('初吻丧失履历', '45')]:
        first = first.replace(':'+key, ':'+value)
    # Specialize QOL_ADDEXP to PRINT_MODE=0. No SQL database in the old host:
    # use the two canonical 4.981 table names and the existing native color port.
    exp = _block(_read_locked(new, MISC), 'QOL_ADDEXP')
    exp = exp.replace('QOL_ADDEXP(EXP_ID, C_ID, MOD_NUM, PRINT_MODE)', 'KJ98_EXP(EXP_ID, C_ID, MOD_NUM)')
    exp = exp.replace('#DIM DYNAMIC PRINT_MODE\n', '').replace('PRINT_MODE != -1 && ', '')
    pos = exp.index('LABEL = %EXP_TR(EXP_ID)%')
    positive, negative = re.findall(r'(?m)^\s*(CALL COLORMESSAGE\(.*?, C_(?:YELLOW|RED), 2, 1\))', exp)
    exp = exp[:pos] + '''IF EXP_ID == 41
        LABEL = 爱情经验
    ELSE
        LABEL = 接吻经验
    ENDIF
    IF ACTUAL_MOD > 0
        ''' + positive + '\n    ELSE\n        ' + negative + '\n    ENDIF\nENDIF\nRETURN 1\n'
    # Both the Japanese alias (ADD_KISS) and Chinese CSV label (SET_FIRSTKISS) are CFLAG:1.
    return ((mutual + add + first + exp).replace('キス未経験', '無接吻経験')
            .replace('既成事実', '既成事實').replace('既成事实', '既成事實'))


def script(new):
    dates = _read_locked(new, DATES)
    text = ''.join(_block(dates, name) for name in _DATE_NAMES)
    text += _block(_read_locked(new, CONFIG).split('[SKIPSTART]')[0], 'MOREDATEDLC')
    for left, right in [('デート相手','约会的对象'), ('デート前好感度','约会前好感度'), ('デート中','约会中'),
                        ('GET_HOME_MAP()', 'MAIN_MAP'), ('人物数量上限', '300')]:
        text = text.replace(left, right)
    # Private spelling so the historical #49 method and all its old callers survive.
    satori = _read_locked(new, SATORI)
    text += (_block(satori, '陷落状态') + _block(satori, '陥落状態')).replace('陷落状态', 'KJ98FALLCORE').replace('陥落状態', 'KJ98FALLSTAT')
    common = _read_locked(new, COMMON)
    text += _block(common, 'IS_FALLEN').replace('セフレ','炮友') + _block(common, 'IS_ANGRY')
    text += _kiss(new, common)
    return text.encode()


def incoming(raw, book):
    # Only 4.981 condition expressions, never printed strings, headers or old code.
    # ASCII names have exactly the same UTF-8 width as their four Han characters.
    if not book or book[:2] not in {(15, '少女長咲夜'), (61, '妹紅'), (69, 'マミゾウ'), (85, '一輪試作'), (49, 'さとり')}:
        return raw
    def rewrite(m):
        return re.sub(r'(?<!\w)(陥落状態|陷落状态)(?=[ \t]*\()',
                      lambda token: 'KJ98FALLSTAT' if token[1] == '陥落状態' else 'KJ98FALLCORE', m[0])
    text = raw.decode('utf-8')
    return re.sub(r'(?im)^[ \t]*(?:SIF|IF|ELSEIF|SELECTCASE|RETURNF|WHILE)\b[^\r\n;"\']*', rewrite, text).encode()


_MOVE = 'ERB/MOVEMENTS/'
_EV = 'ERB/イベント関連/'
_GO = _EV + 'お出かけイベント/'
_COM = 'ERB/コマンド関連/COMF/'
_SET = 'ERB/SET_CMN.ERB'
_SUB = _MOVE + 'MOVEMENT_SUB.ERB'
_JOB = _MOVE + 'JOB_仕事開始終了処理.ERB'
_WALK = _MOVE + 'MOVEMENT2.ERB'
_SLEEP = _MOVE + 'SLEEP.ERB'
_OTHER = _MOVE + '物件関連/OTHERREGION.ERB'
_MOB = _COM + '日常系/MOBGIRL_NEWPLAN.ERB'
_TRANSFER = _COM + '日常系/COMF464 特殊地域間移動.ERB'
# Exact v17 writers, in source order. Zero means global end; '-' removes a member.
_WRITES = {
    _SET: ('0', 'C_ID'), _JOB: ('-', 'ARG'), _SUB: ('ARG', '-'),
    _WALK: ('LOCAL', '-', 'LOCAL', '-', '-', '-'), _SLEEP: ('LOCAL', '-'),
    _EV+'EVENTCOMEND.ERB': ('0',)*5, _EV+'デート終了タイムアップ処理.ERB': ('0',),
    _EV+'守矢くじ.ERB': ('お相手',), 'ERB/コマンド関連/USERCOM.ERB': ('TARGET',),
    _COM+'外出系/COMF697 部屋を訪ねる.ERB': ('家主',), _COM+'日常系/COMF405 出掛ける.ERB': ('0',),
    _EV+'情事発覚.ERB': ('!ARG',), _GO+'GO_OUT_EV01_モブ子エンカウント.ERB': ('!TARGET',),
    _GO+'GO_OUT_EV06_獣の恩返し.ERB': ('!RANDOM_CHARANUM',), _TRANSFER: ('!LOCAL',),
    _MOB: ('!RANDOM_CHARANUM', '!0'),
}
LEGACY = (*_WRITES, OPTION, _OTHER)


def project(path, raw, new):
    text = raw.decode('utf-8')
    nl = '\r\n' if '\r\n' in text else '\n'
    def swap(before, after, count=1):
        nonlocal text
        if text.count(before) != count:
            raise ValueError(f'Date port drift: {path} {before}')
        text = text.replace(before, after)
    if path == OPTION:
        option = _read_locked(new, OPTION)
        case = option[option.index('CASE 39\n'):option.index('CASE 41\n')]
        swap('CASE 36'+nl, case.replace('\n', nl)+'CASE 36'+nl)
        swap('CASE "日常行动中的暴风现象"', 'CASE "多人约会"'+nl+'\tCALL MOREDATEDLC'+nl+'CASE "日常行动中的暴风现象"')
    elif path == _OTHER:
        # v17 already calls SET_DATE for each companion, including the focus.
        swap('ELSEIF 同行人数() == 2', 'ELSEIF MOREDATE || 同行人数() == 2')
        swap('带着两妹纸前往', '带着同行者前往')
    else:
        writes = iter(_WRITES[path])
        def writer(m):
            kind = next(writes)
            if m[2] != ('0' if kind == '-' else kind.lstrip('!')):
                raise ValueError(f'Date writer drift: {path} {m[2]}')
            if kind in ('0', '!0'):
                call = 'CLEAR_SPECIAL_COMPANION' if kind == '!0' else 'CLEAR_DATE_PARTNER'
                body = [f'CALL {call}()', 'SIF MOREDATE', '\tCALL CLEAN_GROUP_DATES']
                if path == _SET:  # SET_DATE(99) retains 同行, unlike CLEAN_GROUP_DATES.
                    body = [body[0], 'IF MOREDATE', '\tFOR LOCAL, 0, NumberOfDates',
                            '\t\tCFLAG:(Datees:LOCAL):约会中 = MAIN_MAP', '\t\tCFLAG:(Datees:LOCAL):現在位置 = GET_ENTRANCE(MAIN_MAP)',
                            '\tNEXT', '\tNumberOfDates = 0', '\tDatees = 0', '\tDatesPrevLike = 0', 'ENDIF']
            elif kind == '-':
                body = ['IF MOREDATE', '\tCALL REMOVE_FROM_GROUP_DATE(ARG)', 'ELSE', '\tCALL CLEAR_DATE_PARTNER()', 'ENDIF']
            elif kind.startswith('!'):
                body = [f'CALL SET_SPECIAL_COMPANION({m[2]})']
            else:
                body = [f'CALL SET_DATE_PARTNER({kind})']
            return m[1] + (nl+m[1]).join(body)
        text = re.sub(r'(?m)^([ \t]*)FLAG:约会的对象 = (\w+)(?=[ \t]*(?:;|\r?$))', writer, text)
        if next(writes, None) is not None:
            raise ValueError('Missing date writer: '+path)
        if path in (_WALK, _SLEEP):
            # Don't rescan map IDs as partners after group removal.
            swap('IF CHK_DATENOW(CFLAG:(LOCAL):约会中)', 'IF !MOREDATE && CHK_DATENOW(CFLAG:(LOCAL):约会中)', 2 if path == _WALK else 1)
        if path in (_JOB, _WALK, _SUB, _SLEEP):
            text = re.sub(r'(?m)(CALL CLEAR_DATE_PARTNER\(\)\r?\n[ \t]*ENDIF\r?\n)([ \t]*)(TFLAG:约会前好感度 = 0)',
                          r'\1\2SIF !MOREDATE'+nl+r'\2\t\3', text)
            text = text.replace('FLAG:约会的对象 == ARG', 'IS_DATING_WITH_PLAYER(ARG)')
        if path == _SUB:
            swap('IF CFLAG:ARG:態度 && !FLAG:约会的对象', 'IF CFLAG:ARG:態度 && (MOREDATE || !HAS_ANY_COMPANION())')
        if path == _TRANSFER:
            swap('FLAG:约会的对象', 'GET_ANY_COMPANION()', 2)
        if path.startswith(_GO):
            swap('FLAG:约会的对象', 'GET_ANY_COMPANION()')
    return text.encode()


def scope_for(scope, raw, decl):
    blocks = [(m[1].casefold(), m[0].encode()) for m in re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)', raw.decode())]
    return kc.helper_symbols(_extend(scope, _fields(decl, 0)), blocks)


def prepare(build, new, package, unique):
    raw, decl = script(new), header(new)
    scope = scope_for(build.symbols, raw, decl)
    group = lower(raw, author=False, aliases=dict(build.profile.aliases), symbols=scope)
    ports = {u.name: u for u in group}
    errors = [(u.name, e.at.line, e.code) for u in group for e in u.issues]
    if errors or len(ports) != len(group) or len(group) != len(_DATE_NAMES)+9:
        raise ValueError(f'Relation ports: {len(group)} {errors[:8]}')
    for k, u in ports.items():
        if (package.labels[k] or package.declarations[k.upper()] or unique.get(k) or not u.ops
                or u.method and k not in scope.methods or k.upper() in scope.builtins):
            raise ValueError('Relation port conflict: '+k)
    return raw, decl, ports


def install(build, sources, package, new, provenance, prepared):
    raw, decl, ports = prepared
    if SCRIPT in sources or SCRIPT <= build.manifest[-1].path:
        raise Invalid('date-script-order')
    files, manifest = dict(build.files), list(build.manifest)
    positions = {s.path:i for i,s in enumerate(manifest)}
    view = scope_for(build.symbols, raw, decl)
    for path in LEGACY:
        changed = project(path, sources[path], new)
        group = lower(changed, author=False, aliases=dict(build.profile.aliases), symbols=view)
        errors = [(u.name, e.at.line, e.code) for u in group for e in u.issues]
        if errors or [u.name for u in group] != [u.name for u in files[path]]:
            raise ValueError(f'Unbound date producer: {path} {errors[:5]}')
        sources[path], files[path] = changed, group
        manifest[positions[path]] = _source(path, changed)
    changed = replace(build, files=files, manifest=tuple(manifest))
    return add_ports(changed, sources, package, provenance, prepared)


def add_ports(build, sources, package, provenance, prepared):
    raw, _, ports = prepared
    package.labels.update(ports.keys())
    package.integer.update(k for k, u in ports.items() if u.method)
    sources[SCRIPT] = raw
    provenance[SCRIPT] = ' + '.join(_LOCK)
    return replace(build, files={**build.files, SCRIPT: tuple(ports.values())},
                   manifest=(*build.manifest, _source(SCRIPT, raw)), engine_order=(*build.engine_order, SCRIPT))
