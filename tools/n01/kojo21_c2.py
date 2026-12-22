"""C2 release effects. Private ports are subject to the ordinary closure checks."""
from dataclasses import replace
import re

from . import kojo_calls as kc, kojo_tail_forms as tail
from .kojo_finish_a import _block
from .kojo_indices import _read
from .terms import Invalid, _index_shadowed

_OWNERS = {'k60_first_greeting_of_day_lines': (60, 'Parsee'), 'k60_date_anger': (60, 'Parsee'), 'k60_date_anger_penalty': (60, 'Parsee'), 'k60_custom_date_reaction_loving_lustful': (60, 'Parsee'), 'm_kojo_egg_event_k60_1': (60, 'Parsee'), 'k60_custom_date_reaction_tsundere_passive_aggressive': (60, 'Parsee'), 'k60_cheating_on_someone_other_than_parsee': (60, 'Parsee'), 'm_kojo_tokicoli_event_k18_17': (18, '莉莉白口上测试版v1.01(23.1.25)'), 'm_kojo_event_k75_31': (75, 'メディスン'), 'k75_poison_xxx': (75, 'メディスン'), 'm_kojo_spevent_k122_2': (122, '賑やかし舞【122】'), 'm_kojo_审查中_event_k23_lost_virgin_stop': (23, '妖梦口上0.004α'), 'k23_chkreason': (23, '妖梦口上0.004α'), 'm_kojo_审查中_event_k23_permission_1': (23, '妖梦口上0.004α'), 'm_kojo_审查中_event_k23_permission_2': (23, '妖梦口上0.004α'), 'k11_blast': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'm_kojo_event_k11_eventcomend': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'm_kojo_message_com_k11_danmaku': (11, 'eraTW用霧雨魔理沙口上ver,0.03'), 'm_kojo_message_com_k122_352': (122, '賑やかし舞【122】'), 'm_kojo_message_com_k122_352_1': (122, '賑やかし舞【122】'), 'm_kojo_雾雨迷境_event_k11_31': (11, '雾雨迷境'), 'm_kojo_自制_spevent_k26_2': (26, '紫_夜空的碎片'), 'm_kojo_egg_spevent_k50_2': (50, '芙兰朵露海外版'), 'm_kojo_event_k139_child_raising_oyasumi': (139, '典'), 'kfd_k139_incest': (139, '典'), 'k77_making_weirdtea_shizuha': (77, '你好秋姑娘'), 'm_kojo_event_k77_31': (77, '你好秋姑娘'), 'm_kojo_event_k72_15': (72, '永琳'), 'm_kojo_arima_encounter_k141': (141, '千亦'), 'f_kojo_k141_prints_rainbow': (141, '千亦'), 'm_kojo_arima_event_k141_gift': (141, '千亦'), 'm_kojo_arima_message_com_k141_danmaku': (141, '千亦'), 'k60_get_bridge_passerby_trouble': (60, 'Parsee'), 'm_kojo_egg_message_com_k60_304': (60, 'Parsee'), 'm_kojo_egg_message_com_k60_304_1': (60, 'Parsee'), 'm_kojo_egg_event_k60_28': (60, 'Parsee'), 'k60_first_undressing': (60, 'Parsee'), 'k60_full_undressing': (60, 'Parsee'), 'm_kojo_event_k122_21': (122, '賑やかし舞【122】'), 'm_kojo_message_com_k39_140': (39, 'ひねくれナズー口上'), 'm_kojo_message_com_k39_140_1': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_60_1': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_60': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_61_1': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_61': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_62': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_62_1': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_3_1': (39, 'ひねくれナズー口上'), 'm_kojo_message_scom_k39_3': (39, 'ひねくれナズー口上')}
_UI = 'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB'
_FX = 'ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB'
_AFTER = 'ERB/イベント関連/AFTER_AFFAIR.ERB'
_GRAMMAR = 'ERB/fromEN/EnglishGrammar/GRAMMAR.ERB'
_LIB = {
    _UI: 'HEX_R HEX_G HEX_B RGB_TO_HSV HSV_TO_RGB COLOR_LERP_HSV',
    _FX: 'FADE FADEIN FADEOUT FADE_CLINE FULLCUTIN ANIMATION_BGCOLOR_TRANSITION KEYTYPING',
    _AFTER: 'SOAKED_PART EXPR_VAR',
    _GRAMMAR: 'ARTICLE ARTICLE_PANTIES',
    'ERB/fromEN/MISC.ERB': 'RUNOFF SPLIT_CHECK PLURAL_PANTIES',
    'ERB/イベント関連/妊娠関連/OGAMITAOSHI.ERB': 'SHOW_LOVEPOWER',
}
_NAMES = {name for names in _LIB.values() for name in names.split()}
_REF = re.compile(r'\b(' + '|'.join(sorted(_NAMES)) + r')(?=\s*\()')
_ENTRY = re.compile(r'^([ \t]*CALL[ \t]+)(FADEIN|FADEOUT|FADE_CLINE|FADE|FULLCUTIN|KEYTYPING|RUNOFF|SHOW_LOVEPOWER|ANIMATION_BGCOLOR_TRANSITION)(?=\s*[(,])', re.I)


def _typing(body):
    # Both exits in the original jump to the same final print. On a click
    # recompute all replacement pairs once, without advancing the outer I.
    lines = [s.strip() for s in body.splitlines() if s.strip() and not s.lstrip().startswith(';')]
    if (lines.count('GOTO KEYTYPING_SKIP') != 2 or '$KEYTYPING_SKIP' not in lines
            or 'IF MESSKIP()' not in lines or 'GETKEYTRIGGERED 0x01' not in lines):
        return ''
    start = lines.index('IF MESSKIP()')
    click = lines.index('GOTO KEYTYPING_SKIP', lines.index('GOTO KEYTYPING_SKIP') + 1)
    end = lines.index('$KEYTYPING_SKIP')
    if lines[click + 1:click + 5] != ['ENDIF', 'TWAIT L_DELAY, 1', 'CLEARLINE (LINECOUNT - L_LINE_START)', 'NEXT']:
        return ''
    lines[click] = 'L_INTERRUPTED = 1\nBREAK'
    lines[click + 4] += '\nIF L_INTERRUPTED\nBREAK\nENDIF'
    lines[end] = 'ENDIF'
    lines[lines.index('GOTO KEYTYPING_SKIP'):lines.index('GETKEYTRIGGERED 0x01')] = ['ELSE']
    lines.insert(1, '#DIM DYNAMIC L_INTERRUPTED')
    return '\n'.join(lines) + '\nRETURN\n'


def _body(name, body):
    if name == 'KEYTYPING':
        body = _typing(body)
    elif name == 'FADE':
        body = body.replace('REPEAT L_EXTRA_LINES', 'FOR COUNT, 0, L_EXTRA_LINES').replace('REND', 'NEXT')
    elif name in {'ANIMATION_BGCOLOR_TRANSITION', 'FADE_CLINE', 'SHOW_LOVEPOWER', 'RUNOFF'}:
        body += 'RETURN\n'
        if name == 'RUNOFF':
            body = body.replace('SUKIMA()', '(99 + MAIN_MAP * 100)').replace(':デート中', ':约会中')
            body = body.replace(':行動', ':行动').replace(':拠点来訪', ':据点来访')
    elif name == 'HSV_TO_RGB':
        # All source operands are single local bytes, including the S=0 arm.
        body = re.sub(r'RGB_TO_HEX\((L_\w+), (L_\w+), (L_\w+)\)', r'(\1 * 65536 + \2 * 256 + \3)', body)
    elif name == 'FULLCUTIN':
        body = body.replace('RGB_TO_HEX(0,0,30)', '30').replace('RGB_TO_HEX(20,10,0)', '1313280')
    elif name == 'SOAKED_PART':
        body = re.sub(r'SOAKED_OR_NOT\("([VA])_SEMINAL", CID\)',
                      lambda m: '(J98_充填率(CID,' + ('1' if m[1] == 'V' else '2') + ',1) >= 30)', body)
    elif name == 'ARTICLE_PANTIES':
        body += 'RETURNF ""\n'
    if not body.startswith('@' + name):
        return ''
    # Preserve whole signatures (including omitted arguments and VOID slots).
    return _REF.sub(r'V21C2_\1', body)


def prepare(new, scope, package, project_in, aliases):
    if package.opaque or not scope.native or scope.kojo_base or not scope.engine_ordered or not scope.headers_known:
        return {}
    sources = {}
    for path, names in _LIB.items():
        text = _read(new, path).decode('utf-8-sig').replace('\r\n', '\n')
        for name in names.split():
            key = 'v21c2_' + name.casefold()
            if package.labels[key] or package.declarations[key.upper()] or _index_shadowed(key.upper(), scope):
                continue
            block = _block(text, name)
            if block and (body := _body(name, block)):
                sources[key] = path, body.encode()
    symbols = kc.helper_symbols(scope, [(k, raw) for k, (_, raw) in sources.items()])
    # The existing touch lane installs this method; a parse grant is not a
    # binding. checked_edge still requires its actual three-argument call.
    symbols = replace(symbols, methods=frozenset(symbols.methods) | {'j98_充填率'})
    result = {}
    for key, (path, raw) in sources.items():
        try:
            units = project_in(raw, folder=path.rpartition('/')[0], aliases=dict(aliases), symbols=symbols)
        except Invalid:
            continue
        if len(units) != 1:
            continue
        u, = units
        if (u.name == key and not u.prefix_calls and kc.auxiliary_frame(u)
                and bool(u.method) == (b'#FUNCTION' in raw)):
            result[key] = path + '#' + key, raw, u
    return result


def _bridge(lines):
    # Retry is bounded by the source's LOCAL:1 checks. Rejoin the two menu
    # arms after their distinct prologues without copying dialogue or effects.
    code = [s.strip() for s in lines]
    retry = 'GOTO PICK_A_TROUBLEMAKER'
    if (code.count(retry) != 11 or '$PICK_A_TROUBLEMAKER' not in code or
            'GOTO STOP_HER' not in code or '$STOP_HER' not in code or
            'GOTO CHEN_VAHBIZ_BONDING' not in code or '$CHEN_VAHBIZ_BONDING' not in code):
        return
    start = code.index('$PICK_A_TROUBLEMAKER')
    last = max(i for i, s in enumerate(code) if s == retry)
    stop, join = code.index('GOTO STOP_HER'), code.index('$STOP_HER')
    a, b = code.index('GOTO CHEN_VAHBIZ_BONDING'), code.index('$CHEN_VAHBIZ_BONDING')
    if (code[last+1:last+4] != ['ENDIF','ENDSELECT',''] or code[stop-1:stop+2] != ['IF RESULT == 0','GOTO STOP_HER','ELSE']
            or not start < last < stop < join < a < b or code[a+1:a+3] != ['', 'CASE 1']):
        return
    choices = [i for i in range(a) if code[i:i+2] == ['SELECTCASE RESULT','CASE 0']]
    if not choices:
        return
    top = choices[-1]
    lines[start] = 'DO'
    for i in range(start, last + 1):
        if code[i] == retry:
            lines[i] = 'CONTINUE'
    lines[last+3] = 'LOOP 0'
    lines[stop-1:stop+2] = ['IF RESULT != 0', '', '']
    lines[join] = ''
    # Match CASE 0/1 as a group, then select the original arm before its
    # first effect. No reads of RESULT after the prologue select the arm.
    lines[top+1] = 'CASE 0, 1'
    if not code[top+2]:
        lines[top+2] = 'IF RESULT == 0'
    else:
        lines[top] = 'IF RESULT == 0 || RESULT == 1'
        lines[top+1] = 'IF RESULT == 0'
        depth = 0
        for i in range(b+1, len(code)):
            if code[i].startswith('SELECTCASE '):
                depth += 1
            elif code[i] == 'ENDSELECT':
                if not depth:
                    lines[i] = 'ENDIF'
                    break
                depth -= 1
            elif not depth and code[i] in ('CASE 2','CASE 3'):
                lines[i] = 'ELSEIF RESULT == ' + code[i][-1]
    lines[a:a+3] = ['', '', 'ELSE']
    lines[b] = 'ENDIF'


def _rainbow(lines):
    # Replace only the exact E20 expansion. The hue was already computed in
    # 0..359. Keep interpolation and byte truncation in the shared HSV method.
    probe = ['色相 = L_COUNT * 360 / L_P_STR'] + [''] * 11 + [tail._HSV]
    if not tail._rgb(probe, 12):
        return
    for i in range(len(lines) - 12):
        if lines[i].strip() == probe[0] and [s.strip() for s in lines[i+4:i+13]] == probe[4:]:
            lines[i+4:i+13] = [''] * 5 + [
                'L_N_COLOR = 色相 * 65536',
                'L_N_COLOR += LIMIT(彩度, 0, 255) * 256',
                'L_N_COLOR += LIMIT(明度, 0, 255)',
                'L_N_COLOR = V21C2_HSV_TO_RGB(L_N_COLOR)']
            return


def _ruby(lines):
    # Fold only complete, literal, newline-terminated lines. The renderer
    # receives the original measured divs in order. Never estimate glyph widths.
    ruby = re.compile(r'HTML_PRINT\s+(RUBYTEMP\("[^"\\]*","[^"\\]*"\))\s*,\s*1')
    for i in range(len(lines) - 6):
        seq = [s.strip() for s in lines[i:i+7]]
        if (not re.fullmatch('PRINTFORM 「…?', seq[0]) or seq[2] != 'PRINTFORM 、'
                or seq[4] != seq[2] or seq[6] != 'PRINTFORMW 」'):
            continue
        parts = [ruby.fullmatch(seq[j]) for j in (1,3,5)]
        if all(parts):
            html = ' + "、" + '.join(m[1] for m in parts)
            lines[i:i+7] = ['HTML_PRINT "' + seq[0].split(' ',1)[1] + '" + ' + html + ' + "」"'] + ['']*5 + ['WAIT']


def project_incoming(raw, requests, held, ports, scope):
    """After tail_forms.view; return raw, method_scope before project_in."""
    lines = None
    methods = set()
    for row in requests:
        key = row['name'].casefold()
        if (key in held or row.get('conflict') or key not in _OWNERS
                or _OWNERS[key] != (row['actor'], row['author'])):
            continue
        if lines is None:
            lines = raw.decode('utf-8').split('\n')
        start, end = int(row['line']) - 1, int(row['end'])
        part = [s.removesuffix('\r') for s in lines[start:end]]
        if key == 'k60_get_bridge_passerby_trouble':
            _bridge(part)
        if key == 'm_kojo_message_com_k39_140_1':
            _ruby(part)
        if key == 'f_kojo_k141_prints_rainbow' and 'v21c2_hsv_to_rgb' in ports:
            _rainbow(part)
            methods.add('v21c2_hsv_to_rgb')
        for i, s in enumerate(part):
            call = _ENTRY.match(s)
            if call and 'v21c2_' + call[2].casefold() in ports:
                s = call[1] + 'V21C2_' + call[2].upper() + s[call.end():]
            if key == 'k77_making_weirdtea_shizuha':
                s = re.sub(r'\bTCVAR:77:MAKING_WEIRDTEA\b', 'TCVAR:77:352', s)
            if s.lstrip().startswith('PRINTFORM'):
                for name in ('ARTICLE_PANTIES','ARTICLE','SOAKED_PART'):
                    method = 'v21c2_' + name.casefold()
                    if method in ports and '%' + name + '(' in s:
                        s = s.replace('%' + name + '(', '%V21C2_' + name + '(')
                        methods.add(method)
            part[i] = s
        lines[start:end] = [s + ('\r' if old.endswith('\r') else '')
                            for s,old in zip(part,lines[start:end],strict=True)]
    if methods:
        texts = {k for k in methods if ports[k][2].returns == 'str'}
        scope = replace(scope, methods=frozenset(scope.methods) | methods, text_methods=scope.text_methods | texts)
    return (raw if lines is None else '\n'.join(lines).encode()), scope
