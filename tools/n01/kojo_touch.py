"""Private 4.981 touch producer, its legacy entry points and closed tagged output."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_relations as rel, kojo_support
from .compiler import lower
from .equivalence import equal_ir
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Call, ConditionalText, Format, Invalid, Literal, TextChoice, calls


SCRIPT = 'zz-kojo-delta/99997.erb'
HEADER = 'zz-kojo-delta/t-touch.erh'
ACTIVE = 'ERB/fromEN/Addition/ADD_ACTIVE_TOUCH.ERB'
POSE = 'ERB/ステータス計算関連/SOURCE/SOURCE_POSE.ERB'
TURN = 'ERB/イベント関連/EVENTCOMEND2.ERB'
MENU = 'ERB/コマンド関連/USERCOM_コマンド表示処理.ERB'
COMMON = 'ERB/COMMON.ERB'
SOURCE = 'ERB/ステータス計算関連/SOURCE/SOURCE.ERB'
STANDING = 'ERB/fromEN/Addition/ADD_STANDING_SEX.ERB'
SYS = 'ERB/fromEN/SYS_FUNCTIONS.ERB'
LOOK = 'ERB/ステータス表示関連/Look.ERB'
COM = 'ERB/コマンド関連/COMF/COMF26 抜く.ERB'
PRINT = 'ERB/魔改内容/PRINT系/Print_&_Input.ERB'
CUSTOM = 'ERB/fromEN/Custom_Commands/Add_Custom_Commands.ERH'
CONSTANTS = 'ERB/fromEN/SEX_CONSTANTS.ERH'
DIM = 'ERB/DIM.ERH'
_LOCK = {
    ACTIVE: '432c464cc932a472826cb23ca5ef6e7a6f185e8fd652e24f598fff693eff65a1',
    ACTIVE[:-1]+'H': 'e16acf7f57eba0d2e1c2122e5fb1c117e6ff14bb2ee6295584d398001810a09d',
    STANDING: '805462c0a0ca59302291b51c6d7de25270232cb7a3b3af86bbe14572bc6f7c07',
    SYS: 'ad9ac848b61314459e4d88b7f240acf77423bc76fad29aee46696f7f6ac8f7fe',
    POSE: '4d3cdd147be5bb976e683e4060e3b019134d20357639699a55d36760d395fcd0',
    LOOK: 'cc3f2f3c28c559c573395dadab9f9b176c4816346852b9b28d2dc7452df7ea67',
    COMMON: '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c',
    COM: '3e9685d46983c6115a58dc5e4ff08ea4ca4229590584a73240cf7080cee4cff8',
    PRINT: '503460d1fda6a34fd4870d6c21da5e34f69742bc9bcb42035ab2ea00a530e1bb',
    CUSTOM: 'b7cb92484c9747c3896427e3d3b3b81714f8dfe6da40302b9cafd0a023eecc65',
    CONSTANTS: '7a1bfd9708a7e7f9e633406da4e73f06727514a961fbd15baf9e24601e7b2130',
    DIM: 'a172c88a9549e17383bda82737cd95e317bd4851a0c0c51af0141eab1c1de14e',
}
_OLD = {
    POSE: '0103e766516145e413b403c74f046585d2aaed3b98c51d941e0d7fe9da7f942f',
    SOURCE: '76d4b73bbc540093f34bc942ae6e790c18c18fe7b080a2ba12e73068dbac87ec',
    TURN: 'df93d4ac3a26d72a04ec09a700ab048eefb64c9f15e5bdc665eba09539f40acd',
    COMMON: '2fe31fe367842813cf88d99a78bc79b563d154962a3e532f89e70af3b346d68c',
    MENU: 'c1d22c6a3309e8d02076542657cd2cc89eb478892229d3cd5045fcaea9897413',
}


def _text(new, path):
    raw = _read(new, path)
    if sha256(raw).hexdigest() != _LOCK[path]:
        raise Invalid('touch-release:'+path)
    return raw.decode('utf-8-sig').replace('\r\n','\n')


def _one(text, old, new):
    if text.count(old) != 1:
        raise Invalid('touch-anchor:'+old)
    return text.replace(old, new)


def header(new):
    lines = [s.partition(';')[0].strip() for s in _text(new,ACTIVE[:-1]+'H').splitlines() if s.startswith('#DIM')]
    # Keep the original constants visible to G; resolve named lengths before
    # appending, since the base header resolution pass has already finished.
    lines = [s.replace(', ADD_MAXTOUCH', ', 50').replace(', ADD_MAXTEMPTOUCH', ', 10') for s in lines]
    for path, key in [(CUSTOM,'#DIM ADD_SELECTCUSTOMCOM = -1'),
                      (COM[:-1]+'H','#DIMS COM26_MESSAGE_FLAG'), (COM[:-1]+'H','#DIM COM26_体位_RECORD')]:
        src = _read(new,path).decode('utf-8-sig')
        if [s.partition(';')[0].strip() for s in src.splitlines()].count(key) != 1:
            raise Invalid('touch-command-decl:'+key)
        # N01 permits only nonnegative shared initializers. Store command+1;
        # the single read in the producer decodes it, including default -1.
        lines.append('#DIM J98_CUSTOM_PLUS_ONE' if path == CUSTOM else key)
    return ('\n'.join(lines)+'\n').encode()


def _fields(raw, index):
    s = Symbols(native=True, engine_ordered=True, macro_names=set())
    s.header(HEADER,raw,strict=True,source=index)
    if (not kojo_support._touch_ready(s) or len(s.shared) != 19
            or not kojo_support._saved(s,'ADD_TOUCH_MARK_REMOVE',50)
            or not kojo_support._saved(s,'ADD_TOUCH_POSE',50)
            or not kojo_support._saved(s,'ADD_TEMPTOUCH_POSE',10)
            or s.shared['J98_CUSTOM_PLUS_ONE'].initial is not None
            or s.shared['COM26_MESSAGE_FLAG'].kind != 'str'):
        raise Invalid('touch-declarations:'+repr(list(s.shared)))
    return s


def extend(scope, raw, index=0):
    extra = _fields(raw,index)
    if any(k in scope.reserved or scope.constant(k) is not None for k in extra.constants):
        raise Invalid('touch-constant-conflict')
    return replace(rel._extend(scope,extra.shared), constants=scope.constants | extra.constants,
                   shared_text_headers=scope.shared_text_headers | extra.shared_text_headers,
                   reserved=scope.reserved | extra.reserved)


def append(build, sources, raw):
    if HEADER in sources or HEADER <= build.manifest[-1].path:
        raise Invalid('touch-order')
    scope = extend(build.symbols,raw,len(build.manifest))
    sources[HEADER] = raw
    return replace(build,symbols=scope,manifest=(*build.manifest,rel._source(HEADER,raw)))


def verify_layout(build, new):
    raw = header(new)
    extra = _fields(raw,len(build.manifest)-1)
    actual = list(build.symbols.shared.items())
    n = len(extra.shared)
    if (build.manifest[-1] != rel._source(HEADER,raw) or actual[-n:] != list(extra.shared.items())
            or any(build.symbols.constants.get(k) != v for k,v in extra.constants.items())):
        raise Invalid('touch-layout')
    before = replace(build.symbols,shared=dict(actual[:-n]), reserved=build.symbols.reserved-extra.reserved,
                     shared_text_headers=build.symbols.shared_text_headers-extra.shared_text_headers,
                     constants={k:v for k,v in build.symbols.constants.items() if k not in extra.constants})
    return replace(build,symbols=before,manifest=build.manifest[:-1])


# These are the columns read/written by the pinned producer, not general aliases.
_COLUMNS = {
    'TEQUIP': '13:バイブ 14:アナルバイブ 15:アナルビーズ 21:浣腸 35:コンドーム 41:乳首吸い 42:胸揉み 45:継続キス 50:Ｖセックス 51:Ａセックス 110:体位',
    'FLAG': '70:時間停止', 'TFLAG': '151:前回の特殊COM 193:SELECTCOMの分岐',
    'CFLAG': '300:現在位置 313:睡眠 316:衰弱 317:うふふ 331:イタズラ 334:陪睡中 344:時間停止行動 9118:STANDING_TOGGLE',
    'TALENT': '2:性別 9:妊娠願望 100:体型 223:力持ち', 'TCVAR':'145:烂醉',
    'ABL':'34:膣射中毒 35:肛射中毒 54:膣 55:アナル', 'BASE':'2:射精',
    'EX':'14:膣内精液 15:アナル内精液 18:子宮内精液 25:精液残量 26:アナル精液残量 80:妊娠判定用精液量',
    'ITEM':'20:气垫床',
}


def columns(new):
    result = {}
    for bank, fields in _COLUMNS.items():
        table = {tuple(line.split(',')[:2]) for ext in ('csv','als') for line in
                 _read(new,f'CSV/{bank}.{ext}').decode('utf-8-sig').splitlines()}
        pairs = [tuple(f.split(':')) for f in fields.split()]
        if not set(pairs) <= table:
            raise Invalid('touch-columns:'+bank+repr(set(pairs)-table))
        result[bank] = {key:n for n,key in pairs}
    return result


def constants(new):
    text = '\n'.join(_text(new,p) for p in (DIM,CONSTANTS,CUSTOM))
    return dict(re.findall(r'(?m)^#DIM CONST ((?:SET_|POSE_)\w+|EJAC_ENDURANCE_LIMIT|ADD_CUSTOM_COM)\s*=\s*(\d+)\b',text))


def _resolve(text,new):
    for bank, labels in columns(new).items():
        text = re.sub(r'\b('+bank+r':(?:\w+:)?)(\w+)\b',lambda m:m[1]+labels.get(m[2],m[2]), text)
    const = constants(new)
    return re.sub(r'\b\w+\b',lambda m:const.get(m[0],m[0]),text)


def _block(text, name):
    return '\n'.join(s.partition(';')[0].strip() for s in rel._block(text,name).splitlines())+'\n'


def bodies(new):
    # Follow actual calls transitively, never import debug displays or the
    # independent custom-command availability layer from this shared file.
    active = _text(new,ACTIVE)
    blocks = {m[1]:_block(active,m[1]) for m in re.finditer(r'(?m)^@(\w+)',active)}
    pending = ['ADD_TOUCH_SUCCESSION_TR','ADD_TOUCH_INCREMENT','ADD_TOUCH_CLEAR','ADD_TOUCH_CLEAR_CHARA',
               'ADD_TEMPTOUCH_CLEAR','ADD_MASTER_POSE_TR','ADD_TOUCH_RESET_M_TR','ADD_TOUCH_RESET_T_TR',
               'ADD_TOUCH_SET_TR','ADD_挿入解除_TR']
    keep = {}
    while pending:
        name = pending.pop()
        if name in keep:
            continue
        keep[name] = blocks[name]
        pending.extend(k for k in re.findall(r'\bADD_\w+',blocks[name]) if k in blocks and k != name)
    for path, names in [(STANDING,('CAN_STANDING_SEX','CAN_NORMAL_SEX','NORMAL_OR_STANDING_POSE')),
                        (SYS,('IS_STANDING_SEX',)), (LOOK,('充填率',)), (COM,('COM26_TOUCH',)),
                        (COMMON,('SHIRAHU','HAS_PENIS')), (POSE,('插入解除',))]:
        text = _text(new,path)
        for name in names:
            block = _block(text,name)
            if name == '插入解除':
                block = block.partition('\nRETURN\n')[0]+'\nRETURN\n'
            keep[name] = block
    return keep


# Same installed v17 method and same non-GMF home services. The only
# uncertain path is the implicit numeric return when no room bit matches.
_MOB = {
    'WITH_MOB': ('MOB.ERB','cef7ac844db11f3760105a8f4263df0422877a254e863d96d38133e7dde280e8',
                 '3c670be47224a621227af9be5aff0fc8ada72c623dbb8376d50b828f23476736'),
    'AT_HOME': ('COMMON2.ERB','211eb44a32ef27987c18a367e68bafe8fabda5cfe9affa9ca447e5983e3ac783',
                '9b9e55cd988c34b70b90b80fe03a6b484751d14d170561b351685ebeef0c0e49'),
    'IN_HOME': ('COMMON2.ERB','efd8ff26421d5af6f923511a62e32e02900c0b27f5b1afbb3cf82482d72b1fe6',
                '8e505f513bd9faee15a0b3ee59c896063fa45b29d3e45fe0eec983ce3e6463d1'),
    'MINROOM': ('PLACE_拠点共通.ERB','7969b3bed2aa22472916a8f632b61ce9fe5ca446f28992b64d05632955408eed',
                'ed9ed05f37f9d063e09904554dc547b699b906862dd0d7cd60cbcb98bfe9683d'),
}


def mob_blocks(root, release):
    result = {}
    for name,(file,old,new) in _MOB.items():
        raw = _read(root,'ERB/MOVEMENTS/物件関連/'+file)
        matches = re.findall(rb'(?ms)^@'+name.encode()+rb'\b.*?(?=^@|\Z)',raw)
        if len(matches)!=1 or sha256(matches[0]).hexdigest()!=(new if release else old):
            return {}
        result[name.casefold()] = matches[0]
    return result


def mob_view(old,new,scope,package,unique,known):
    if (scope.has_shared('GMF_MAXROOM') or scope.constant('場所_路人')!=1<<20
            or any(not kojo_support._saved(scope,k,n) for k,n in
                   [('MAIN_MAP',1),('MAXROOM',1),('ROOMDATA',100)])):
        return
    prior, release = mob_blocks(old,False), mob_blocks(new,True)
    if not prior or not release:
        return
    for key,raw in prior.items():
        actual = known.get(key)
        if not actual or package.labels[key]!=1 or unique.get(key) or actual.issues:
            return
        parsed = lower(raw,author=False,aliases={},symbols=scope)
        if len(parsed)!=1 or not equal_ir(actual,parsed[0]):
            return
    target, = lower(release['with_mob']+b'\nRETURNF 0\n',author=False,aliases={},symbols=scope)
    actual = known['with_mob']
    if (actual.adapted_return and kc.auxiliary_frame(target)
            and equal_ir(actual,replace(target,adapted_return=True))):
        # A checking view only: no edits to the installed label, IR or calls.
        known['with_mob'] = target


def _output(new):
    # STYLE_EFFECTS.ERB is inside SKIPSTART. These are the active wrappers.
    text = _text(new,PRINT)
    core = _block(text,'PRINT_STR')
    # Buffered HTML is unavailable in N01. Only the closed input language in
    # check_output can reach these labels. Keep SPLIT, styling, WAIT and RESULT.
    core = core[:core.index('CASE "H",')] + core[core.index('CASE "Ｂ",'):]
    core = core.replace('PRINT_STR(', 'J98_PRINT_STR(')
    return core + ''.join(_block(text,k).replace('CALL PRINT_STR,','CALL J98_PRINT_STR,')
                          for k in ('PRINT_STRL','PRINT_STRW'))


def _strings(value):
    if isinstance(value,str):
        return [value]
    if isinstance(value,Literal):
        return [value.text]
    if isinstance(value,(ConditionalText,TextChoice)):
        return _strings(value.yes)+_strings(value.no)
    if isinstance(value,Format):
        options = ['']
        for part in value.fragments:
            suffix = _strings(part)
            if len(options)*len(suffix) > 32:
                raise Invalid('touch-print-branches')
            options = [a+b for a in options for b in suffix]
        return options
    raise Invalid('touch-print-dynamic')


def check_output(unit):
    for op in unit.ops:
        edge = op.value
        if not isinstance(edge,Call):
            continue
        if edge.name == 'j98_print_str':
            raise Invalid('touch-print-private')
        if edge.name not in ('print_strw','print_strl'):
            continue
        if op.kind != 'call' or len(edge.args) != 1:
            raise Invalid('touch-print-arguments')
        for text in _strings(edge.args[0]):
            parts = text.split('@')
            if len(parts)>300 or any(p.upper() in ('H','HEART','HPH','／／／','BPB','RGB','HEX') for p in parts):
                raise Invalid('touch-print-html-or-color')


def script(new):
    text = _resolve(''.join(bodies(new).values()),new)
    text = _one(text,'SELECTCASE ADD_SELECTCUSTOMCOM','SELECTCASE J98_CUSTOM_PLUS_ONE - 1')
    # This release uses the same spelling for a procedure and a saved array.
    text = re.sub(r'(?m)(^@|^CALL )ADD_TEMPTOUCH_RESET(?=\()',r'\1J98_TEMP_RESET',text)
    for name in ('SHIRAHU','HAS_PENIS','充填率'):
        text = re.sub(r'\b'+name+r'(?=\()', 'J98_'+name, text)
    # GOTO into an IF is equivalent to skipping the permanent loop in this
    # one routine. Neither the mode nor ONLY_NOW can change inside that loop.
    text = _one(text,'SIF ONLY_NOW && ADD_TEMPTOUCHMODE\nGOTO SETTEMPTOUCH',
                'IF !(ONLY_NOW && ADD_TEMPTOUCHMODE)')
    text = _one(text,'IF ADD_TEMPTOUCHMODE\n$SETTEMPTOUCH','ENDIF\nIF ADD_TEMPTOUCHMODE')
    return (text + _output(new)).encode()


def prepare(build,new,package,unique):
    raw, decl = script(new), header(new)
    scope = extend(build.symbols,decl)
    scope = kc.helper_symbols(scope,[(m[1].casefold(),m[0].encode()) for m in
                                     re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)',raw.decode())])
    group = lower(raw,author=False,aliases=dict(build.profile.aliases),symbols=scope)
    ports = {u.name:u for u in group}
    errors = [(u.name,e.code,e.at.line,raw.decode().splitlines()[e.at.line-1][:88]) for u in group for e in u.issues]
    if errors or len(ports)!=len(group) or len(group)!=raw.count(b'\n@')+1:
        raise ValueError(f'Touch ports: {len(ports)} {errors[:15]}')
    for key,u in ports.items():
        if (package.labels[key] or package.declarations[key.upper()] or unique.get(key) or not u.ops
                or u.method and key not in scope.methods or key.upper() in scope.builtins):
            raise Invalid('touch-port:'+key)
    return raw,decl,ports


def entries(new):
    text = _text(new,POSE)
    result = {'TOUCH_SUCCESSION':'@TOUCH_SUCCESSION(ARG)\nCALL ADD_TOUCH_SUCCESSION_TR(ARG)\n'}
    for name in ('TOUCH_SET','TOUCH_RESET_M','TOUCH_RESET_T','挿入解除'):
        result[name] = _block(text,name).partition('\nRETURN\n')[0]+'\nRETURN\n'
    result['MASTER_POSE'] = _block(text,'MASTER_POSE').partition('\nVARSET LOCAL')[0]+'\n'
    return result


def project(path, raw, new):
    if sha256(raw).hexdigest() != _OLD[path]:
        raise Invalid('touch-base:'+path)
    text = raw.decode('utf-8')
    nl = '\r\n' if '\r\n' in text else '\n'
    text = text.replace('\r\n','\n')
    if path == POSE:
        for key,block in entries(new).items():
            original, = re.findall(r'(?ms)^@'+key+r'\b.*?(?=^@|\Z)',text)
            text = _one(text,original,block)
    elif path == TURN:
        text = _one(text,'\nTFLAG:192 = 0\n','\nSIF CFLAG:MASTER:317\n\tCALL ADD_TOUCH_INCREMENT\nTFLAG:192 = 0\n')
        text = _one(text,'\n@诶嘿嘿中特殊事件\n','\nVARSET COM26_MESSAGE_FLAG\n\n@诶嘿嘿中特殊事件\n')
    elif path == COMMON:
        text = _one(text,'\nIF CFLAG:MASTER:诶嘿嘿\n',
                    '\nIF ARG == 0 || (CFLAG:MASTER:317 && CMATCH(CFLAG:317, 0, 1, CHARANUM) >= CHARANUM - 1)\n')
        text = _one(text,'\tTEQUIP:MASTER:下半身挪開状態 = 0\nENDIF',
                    '\tTEQUIP:MASTER:下半身挪開状態 = 0\n\tCALL ADD_TOUCH_CLEAR()\nENDIF')
        text = _one(text,'\nSIF GETBIT(FLAG:潜伏,0)\n','\nCALL ADD_TOUCH_CLEAR_CHARA(ARG)\nSIF GETBIT(FLAG:潜伏,0)\n')
    elif path == MENU:
        text = _one(text,'\nFOR LOCAL,0,800\n','\nCALL ADD_TOUCH_SET_OLD_FIELDS(1)\nRESULT = 0\nFOR LOCAL,0,800\n')
    return text.replace('\n',nl).encode()


def install(build,sources,package,new,provenance,prepared):
    raw,decl,ports = prepared
    if (sha256(sources[SOURCE]).hexdigest() != _OLD[SOURCE] or
            sources[SOURCE].count(b'CALL TOUCH_SUCCESSION(TARGET)') != 1 or
            SCRIPT in sources or SCRIPT <= build.manifest[-1].path):
        raise Invalid('touch-entry-or-order')
    scope = extend(build.symbols,decl)
    scope = replace(scope,methods=scope.methods | {k for k,u in ports.items() if u.method})
    files,manifest = dict(build.files),list(build.manifest)
    positions = {s.path:i for i,s in enumerate(manifest)}
    for path in (POSE,TURN,COMMON,MENU):
        changed = project(path,sources[path],new)
        group = lower(changed,author=False,aliases=dict(build.profile.aliases),symbols=scope)
        errors = [(u.name,e.at.line,e.code) for u in group for e in u.issues]
        if errors or [u.name for u in files[path]] != [u.name for u in group]:
            raise ValueError(f'Touch entry: {path} {errors[:6]}')
        # The earlier resume producer owns EVENTTRAIN at the unchanged prefix.
        files[path] = tuple(old if path==COMMON and old.name=='eventtrain' else u
                            for u,old in zip(group,files[path],strict=True))
        sources[path] = changed
        manifest[positions[path]] = rel._source(path,changed)
    return add_ports(replace(build,files=files,manifest=tuple(manifest)),sources,package,provenance,prepared)


def add_ports(build,sources,package,provenance,prepared):
    raw,_,ports = prepared
    package.labels.update(ports.keys())
    package.integer.update(k for k,u in ports.items() if u.method)
    sources[SCRIPT] = raw
    provenance[SCRIPT] = ' + '.join(_LOCK)
    return replace(build,files={**build.files,SCRIPT:tuple(ports.values())},
                   manifest=(*build.manifest,rel._source(SCRIPT,raw)), engine_order=(*build.engine_order,SCRIPT))
