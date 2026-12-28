"""Visual release ports. Preserve original per-line layout and native rendering."""
from dataclasses import replace
import re

from . import kojo21_a3 as a3, kojo21_c2 as c2, kojo_calls as kc
from .kojo_indices import _read
from .terms import Invalid, Literal, _index_shadowed

_OG = 'ERB/イベント関連/妊娠関連/OGAMITAOSHI.ERB'
_OWNERS = {
    'm_kojo_egg_event_k60_1': (60, 'Parsee'),
    'm_kojo_encounter_k140': (140, '夜空的碎片龙'),
    'm_kojo_tokicoli_event_k18_17': (18, '莉莉白口上测试版v1.01(23.1.25)'),
    'm_kojo_event_k75_31': (75, 'メディスン'),
    'm_kojo_spevent_k122_2': (122, '賑やかし舞【122】'),
    'm_kojo_审查中_event_k23_lost_virgin_stop': (23, '妖梦口上0.004α'),
    'm_kojo_审查中_event_k23_permission_1': (23, '妖梦口上0.004α'),
    'm_kojo_审查中_event_k23_permission_2': (23, '妖梦口上0.004α'),
    'm_kojo_event_k11_eventcomend': (11, 'eraTW用霧雨魔理沙口上ver,0.03'),
    'm_kojo_message_com_k11_danmaku': (11, 'eraTW用霧雨魔理沙口上ver,0.03'),
    'm_kojo_message_com_k122_352': (122, '賑やかし舞【122】'),
    'm_kojo_message_com_k122_352_1': (122, '賑やかし舞【122】'),
    'm_kojo_雾雨迷境_event_k11_31': (11, '雾雨迷境'),
    'm_kojo_自制_spevent_k26_2': (26, '紫_夜空的碎片'),
    'm_kojo_egg_spevent_k50_2': (50, '芙兰朵露海外版'),
    'm_kojo_event_k139_child_raising_oyasumi': (139, '典'),
    'm_kojo_幽香南风天_event_k68_custom_wedding': (68, '幽香南风天'),
    'm_kojo_event_k11_15': (11, 'eraTW用霧雨魔理沙口上ver,0.03'),
    'm_kojo_event_k11_25': (11, 'eraTW用霧雨魔理沙口上ver,0.03'),
    'm_kojo_egg_event_k60_permission_1': (60, 'Parsee'),
    'm_kojo_egg_event_k60_permission_2': (60, 'Parsee'),
    'm_kojo_egg_message_com_k60_350': (60, 'Parsee'),
    'm_kojo_egg_message_com_k60_350_1': (60, 'Parsee'),
    'm_kojo_event_k72_15': (72, '永琳'),
    'm_kojo_egg_message_com_k60_304': (60, 'Parsee'),
    'm_kojo_egg_message_com_k60_304_1': (60, 'Parsee'),
    'm_kojo_event_k122_21': (122, '賑やかし舞【122】'),
    'm_kojo_egg_message_com_k120_300': (120, '阿吽海外版'),
    'm_kojo_egg_message_com_k120_300_1': (120, '阿吽海外版'),
    'm_kojo_message_com_k39_140': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_60': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_61': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_62': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_3': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_60_1': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_61_1': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_62_1': (39, 'ひねくれナズー口上'),
    'm_kojo_message_scom_k39_3_1': (39, 'ひねくれナズー口上'),
    'm_kojo_message_com_k39_140_1': (39, 'ひねくれナズー口上'),
    'k60_cheating_on_someone_other_than_parsee': (60, 'Parsee'),
    'k60_custom_date_reaction_loving_lustful': (60, 'Parsee'),
    'k60_custom_date_reaction_tsundere_passive_aggressive': (60, 'Parsee'),
    'k60_date_anger': (60, 'Parsee'),
    'k60_date_anger_penalty': (60, 'Parsee'),
    'k60_first_greeting_of_day_lines': (60, 'Parsee'),
    'k23_chkreason': (23, '妖梦口上0.004α'),
    'k60_netori_reaction': (60, 'Parsee'),
    'k60_get_bridge_passerby_trouble': (60, 'Parsee'),
    '我是奶龙我是奶龙': (140, '夜空的碎片龙'),
}


def _typing(body):
    # Preserve SPLIT, both substitution loops and the two exits. The command
    # form of the edge-triggered read also writes RESULT before the first frame.
    code = c2._typing(body)
    if not code or code.count('GETKEYTRIGGERED 0x01') != 1:
        return ''
    head, _, timed = code.partition('GETKEYTRIGGERED 0x01\n')
    outer = 'FOR I, 0, L_TOKEN_CNT, 2\n'
    inner = 'FOR J, 0, STRLENS(L_TOKENS:I), L_CHUNK_SIZE\n'
    stop_j = 'NEXT\nIF L_INTERRUPTED\n'
    stop_i = 'NEXT\nENDIF\nPRINTS L_FINAL_STR'
    if (not timed.startswith(outer) or timed.count(outer) != 2 or inner not in timed
            or stop_j not in timed or stop_i not in timed):
        return ''
    timed = timed.replace(outer, 'I = 0\nWHILE I < L_TOKEN_CNT\n', 1)
    timed = timed.replace(inner, 'J = 0\nWHILE J < STRLENS(L_TOKENS:I)\n', 1)
    timed = timed.replace(stop_j, 'J += L_CHUNK_SIZE\nWEND\nIF L_INTERRUPTED\n', 1)
    timed = timed.replace(stop_i, 'I += 2\nWEND\nENDIF\nPRINTS L_FINAL_STR', 1)
    code = head + 'RESULT = GETKEYTRIGGERED(1)\n' + timed
    code = code.replace('GETKEYTRIGGERED(0x01)', 'GETKEYTRIGGERED(1)')
    # SPLIT_CHECK receives exactly one lowercase token here. Its remaining
    # default alternatives are uppercase NULL, impossible in TOLOWER(flags).
    return re.sub(r'SPLIT_CHECK\(TOLOWER\(L_FLAGS\), "(d|dc|l|w)"\)',
                  r'STRCOUNT(TOLOWER(L_FLAGS), "(^|:)\1($|:)")', code)


def _group(body):
    # The sole caller writes eight literals just before the call. COMMENT is
    # read-only and never escapes; bind the elements once, in the same order.
    if ('#DIMS REF COMMENT' not in body or body.count('COMMENT:(LOCAL:1)') != 2
            or 'CALL FADEINL(' not in body or 'REDRAW PREV_REDRAW' not in body):
        return ''
    args = ', '.join('COMMENT:'+str(i) for i in range(8))
    body = body.replace('@FADEIN_GROUP(COMMENT, ', '@FADEIN_GROUP('+args+', ', 1)
    body = body.replace('#DIMS REF COMMENT', '#DIMS DYNAMIC COMMENT,8', 1)
    return body.replace('CALL FADEINL(', 'CALL V22G_FADEINL(') + 'RETURN\n'


def prepare(new, scope, package, project_in, aliases, old):
    if (package.opaque or not scope.native or scope.kojo_base or not scope.engine_ordered
            or not scope.headers_known or scope.macro_names is None):
        return {}
    out = {}
    cache = {}

    def add(path, name, argc, returns=None, transform=None):
        key = 'v22g_' + name.casefold()
        if (package.labels[key] or package.declarations[key.upper()] or scope.has_shared(key)
                or _index_shadowed(key.upper(), scope)):
            return
        if path not in cache:
            cache[path] = _read(new, path).decode('utf-8-sig').replace('\r\n', '\n')
        matches = re.findall(r'(?ims)^@'+re.escape(name)+r'\b.*?(?=^@|\Z)', cache[path])
        if len(matches) != 1:
            return
        body = matches[0].rstrip()+'\n'
        if transform:
            body = transform(body)
        if not body.startswith('@'+name):
            return
        raw = body.replace('@'+name, '@'+key.upper(), 1).encode()
        view = kc.helper_symbols(scope, [(key,raw)]) if returns else scope
        if returns and (key not in view.methods or (key in view.text_methods) != (returns == 'str')):
            return
        if name == 'SHOKKAN_PART':
            # Parse rights only. The normal port checker must see both real producers.
            view = replace(view, methods=frozenset(view.methods) | {'j98_充填率','v21c2_expr_var'},
                           text_methods=view.text_methods | {'v21c2_expr_var'})
        try:
            group = project_in(raw, folder=path.rpartition('/')[0], aliases=dict(aliases), symbols=view)
        except Invalid:
            return
        if len(group) != 1:
            return
        u, = group
        if (u.name == key and (argc is None or len(u.params) == argc) and u.returns == returns
                and bool(u.method) == bool(returns) and not u.prefix_calls and kc.auxiliary_frame(u)):
            out[key] = path+'#'+key, raw, u

    if 'HTML_STRINGLEN' in package.builtins:
        add(a3._LIB, 'RUBYTEMP', 2, 'str')
    if 'GETKEYTRIGGERED' in package.builtins:
        add(c2._FX, 'KEYTYPING', 4, transform=_typing)
    add(_OG, 'SHOW_REASONWALL', 2, transform=lambda b: b+'RETURN\n')
    add('ERB/fromEN/DEBUG/DEBUG_FUNC.ERB', 'CALMME', 1)
    # Both operations must read the same persistent LOCAL, never a fresh copy
    # in RETURNLINE. Keep the installed ANIME_CONFIG/ONCE bank and C2 fades.
    line_lib = 'ERB/method_from_eratohoЯeverse/PANIMATION.ERB'
    add(line_lib, 'SAVELINE', 1)
    if 'v22g_saveline' in out:
        def cutin(body):
            body = c2._body('FULLCUTIN', body).replace('@V21C2_FULLCUTIN(', '@FULLCUTIN(', 1)
            return (body.replace('CALL SAVELINE', 'CALL V22G_SAVELINE')
                        .replace('CALL RETURNLINE', 'CALL V22G_SAVELINE, 1'))
        add(c2._FX, 'FULLCUTIN', 34, transform=cutin)
    add(c2._UI, 'HEX_TO_HTML_COLOR', 1, 'str')
    def sensation(body):
        # Same live measurement as C2, but a different predicate and RNG arm.
        if body.count('SOAKED_OR_NOT(') != 2 or 'EXPR_VAR(' not in body:
            return ''
        return (body.replace('SOAKED_OR_NOT("A_SEMINAL", CID)', '(J98_充填率(CID,2,1) >= 30)')
                    .replace('SOAKED_OR_NOT("V_SEMINAL", CID)', '(J98_充填率(CID,1,1) >= 30)')
                    .replace('EXPR_VAR(', 'V21C2_EXPR_VAR('))
    add(c2._AFTER, 'SHOKKAN_PART', 1, 'str', sensation)
    add(c2._FX, 'FADEINL', 32, transform=lambda b: b.replace('CALL FADE(', 'CALL V21C2_FADE('))
    if 'v22g_fadeinl' in out:
        add(c2._FX, 'FADEIN_GROUP', 11, transform=_group)
    # Never assume the previous adapted return is a usable size predicate.
    # A complete release method at the installed library location is required.
    if '挿入不可' in old and package.labels['挿入不可'] == 1:
        path, unit = old['挿入不可']
        if unit.method and unit.returns == 'int' and unit.params:
            # The new eligibility check uses the live player trait before
            # consulting the two character builds. Keep the VM's signed tiers.
            def eligibility(_):
                return """@挿入不可(ARG)
#FUNCTION
#DIM V22G_OFFSET
SIF ARG == PLAYER || !GETBIT(TALENT:PLAYER:2,1)
    RETURNF 0
SELECTCASE TALENT:PLAYER:250
CASE 0,3,4
    V22G_OFFSET = 0
CASE 1
    V22G_OFFSET = -1
CASE 2
    V22G_OFFSET = -2
CASE 6
    V22G_OFFSET = 1
CASE 5,10
    V22G_OFFSET = 2
ENDSELECT
SELECTCASE (TALENT:PLAYER:100 - TALENT:ARG:100) * 2 + V22G_OFFSET
CASE IS > 8
    RETURNF 3
CASE 5 TO 8
    RETURNF 2
CASE 3 TO 4
    RETURNF 1
CASE IS < -6
    RETURNF -2
CASE -6 TO -3
    RETURNF -1
ENDSELECT
RETURNF 0
"""
            add(path, '挿入不可', 1, 'int', transform=eligibility)
    return out


def installed(key, edge, target, old, package, incoming, leaves, sources):
    """Called ONLY following checked_edge. A moved public label still uses the
    installed settings bank, not a fresh private copy of LOCAL:0..5."""
    if (key not in {'v21c2_fade','v21c2_fade_cline','v21c2_fullcutin','v22g_fullcutin'}
            or edge.name != 'anime_config' or edge.name in incoming or edge.name in leaves
            or package.opaque or package.labels[edge.name] != 1 or edge.name not in old
            or len(edge.args) != 1 or not isinstance(edge.args[0], Literal)):
        return False
    path, reader = old[edge.name]
    mode = edge.args[0].text
    if (reader is not target or not reader.method or reader.returns != 'int' or len(reader.params) != 2
            or mode not in {'FADE','FULLCUTIN','ONCE'} or path not in sources):
        return False
    text = sources[path].decode('utf-8-sig').replace('\r\n','\n')
    blocks = re.findall(r'(?ims)^@ANIME_CONFIG\b.*?(?=^@|\Z)', text)
    if len(blocks) != 1:
        return False
    code = '\n'.join(line.partition(';')[0].strip().upper() for line in blocks[0].splitlines())
    return (all('"'+item+'"' in code for item in (mode,'ONCE','TIMES','FORCE'))
            and 'MESSKIP()' in code and 'GETBIT(' in code and 'LOCAL:5' in code)


def _lyrics(lines):
    for i, line in enumerate(lines):
        if line.strip() != 'CALL FADEIN_GROUP,LINES,8,150,8' or i < 10:
            continue
        chunk = [s.strip() for s in lines[i-10:i]]
        if (chunk[0] != '{' or chunk[-1] != '}' or not chunk[1].startswith("LINES '= ")
                or not all(s.endswith(',') for s in chunk[1:8])):
            continue
        args = [s.removesuffix(',') for s in chunk[1:-1]]
        args[0] = args[0].removeprefix("LINES '= ")
        if all(re.fullmatch(r'@"[^"%{}\\]*"', s) for s in args):
            lines[i-10:i] = ['']*10
            lines[i] = 'CALL V22G_FADEIN_GROUP,'+','.join(args)+',8,150,8'


def project(raw, requests, held, scope, ports):
    # Run before C2's old line fold. The two-argument HTML_PRINT op preserves
    # punctuation, full-width indentation, the live print buffer and PRINTFORMW.
    lines = None
    methods = set()
    pregnancy_readers = {'m_kojo_egg_message_com_k120_300_1', 'm_kojo_event_k11_15', 'm_kojo_event_k11_25'}
    for row in requests:
        k = row['name'].casefold()
        if (k in held or row.get('conflict') or
                _OWNERS.get(k) != (row['actor'],row['author'])):
            continue
        if lines is None:
            lines = raw.decode('utf-8').split('\n')
        a,z = row['line']-1,row['end']
        part = [s.removesuffix('\r') for s in lines[a:z]]
        if not part or not re.match(r'^\s*@'+re.escape(k)+r'\b', part[0].lstrip('\ufeff').casefold()):
            continue
        if k in pregnancy_readers:
            from .kojo_finish_b import pregnancy_scope
            scope = pregnancy_scope(scope)
        if k == '我是奶龙我是奶龙' and 'v22g_fadein_group' in ports:
            _lyrics(part)
        for i,s in enumerate(part):
            t = s.lstrip()
            if k == a3._RUBY:
                if t.startswith('HTML_PRINT RUBYTEMP(') and 'v22g_rubytemp' in ports:
                    s = s.replace('HTML_PRINT RUBYTEMP(', 'HTML_PRINT V22G_RUBYTEMP(', 1)
                    methods.add('v22g_rubytemp')
            if k == 'm_kojo_event_k72_15' and t.startswith('PRINTFORM') and '%SHOKKAN_PART(' in t and 'v22g_shokkan_part' in ports:
                s = s.replace('%SHOKKAN_PART(', '%V22G_SHOKKAN_PART(')
                methods.add('v22g_shokkan_part')
            if (k == 'm_kojo_幽香南风天_event_k68_custom_wedding' and t.startswith('CALL IMG_TALK,')
                    and 'HEX_TO_HTML_COLOR(GETDEFCOLOR())' in t and 'v22g_hex_to_html_color' in ports):
                s = s.replace('HEX_TO_HTML_COLOR(GETDEFCOLOR())','V22G_HEX_TO_HTML_COLOR(GETDEFCOLOR())')
                methods.add('v22g_hex_to_html_color')
            m = re.match(r'^(\s*CALL\s+)(KEYTYPING|SHOW_REASONWALL|FULLCUTIN|CALMME)(?=\s*[(,])', s, re.I)
            if m and 'v22g_'+m[2].casefold() in ports:
                s = m[1]+'V22G_'+m[2].upper()+s[m.end():]
            part[i] = s
        lines[a:z] = [s+('\r' if prev.endswith('\r') else '') for s,prev in zip(part,lines[a:z],strict=True)]
    if methods:
        scope = replace(scope, methods=frozenset(scope.methods) | methods,
                        text_methods=scope.text_methods | {k for k in methods if ports[k][2].returns == 'str'})
    return (raw if lines is None else '\n'.join(lines).encode()), scope
