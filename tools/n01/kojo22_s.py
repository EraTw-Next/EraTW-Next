"""V22S: leave the source guards, draws, LOCALS writes and calls in their native units."""
from dataclasses import fields
import re
from . import kojo_calls as kc, kojo21_c1 as c1
from .compiler import SoundSymbols
from .kojo21_c2 import _UI
from .kojo21_a4 import _block
from .symbols import Symbols
from .terms import Invalid, Unsupported, _index_shadowed, calls

_LIBRARY = 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB'
_SOUND = {'k30_sound_fella': (2107, 2125), 'k30_sound_vibe': (2126, 2140)}
_LIBS = {'SPTALK': 'ERB/ステータス表示関連/顔絵表示.ERB', '背景图片打印': 'ERB/魔改内容/QOL_IMAGE.ERB', 'QOL_SPTALK': 'ERB/魔改内容/PRINT系/Toolkits.ERB', 'CONVERT_STR_TO_HTML': 'ERB/魔改内容/PRINT系/Toolkits.ERB'}


_BOOKS = 'ERB/口上・メッセージ関連/個人口上/'
_ORIN = _BOOKS + '036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_イベント.ERB'
_OKUU = _BOOKS + '037 Okuu [お空]/カウンターお空/M_KOJO_K37_イベント.ERB'
_COLOR = 'M_KOJO_吧友火焔猫燐制作_COLOR_K36'
_SCENES = {
    (36, '【36】阿燐-吧友自制', _ORIN, 'm_kojo_吧友火焔猫燐制作_event_k36_1'):
        {'M_KOJO_COLOR_K37', _COLOR},
    (1, '灵梦-少女之梦', _BOOKS + '001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_functions.ERB',
     'isaac_display_com_image'): {'IMAGE_CHARA_OVERRIDE', 'PRINT_IMAGE'},
    (9, '夢美', _BOOKS + '009 Yumemi [夢美]/夢美/Lib/M_KOJO_K9_関数ライブラリ.ERB',
     'k9_すかーとめくり'): {'画像セット', '画像一斉表示'},
}


def prepare(new, scope, package, project_in, aliases):
    """Bind the new mixed-media procedure, never truncate its color argument for the old ABI."""
    if package.opaque or scope.kojo_base or not (scope.native and scope.engine_ordered and scope.headers_known):
        return {}
    result = {}

    def add(path, name, body, argc=None, required=()):
        key = 'v22s_' + name.casefold()
        if (not body.startswith('@' + name) or scope.has_shared(key)
                or package.labels[key] or package.declarations[key.upper()]
                or _index_shadowed(key.upper(), scope)):
            return
        raw = body.replace('@' + name, '@' + key.upper(), 1).encode()
        methods = [(k, data) for k, (_, data, unit) in result.items() if unit.method]
        if b'#FUNCTION' in raw.upper():
            methods.append((key, raw))
        view = kc.helper_symbols(scope, methods) if methods else scope
        try:
            group = project_in(raw, folder=path.rpartition('/')[0], aliases=dict(aliases), symbols=view)
        except (Invalid, Unsupported):
            return
        if len(group) != 1:
            return
        unit, = group
        if (unit.name != key or unit.prefix_calls or not kc.auxiliary_frame(unit)
                or argc is not None and (unit.method or len(unit.params) != argc)):
            return
        targets = {edge.name for op in unit.ops for edge in calls(op.value)}
        if set(required) <= targets:
            result[key] = (path + '#' + key, raw, unit)

    image = 'ERB/ステータス表示関連/IMAGE.ERB'
    kit = _LIBS['QOL_SPTALK']
    add(image, 'PRINT_IMAGE', _block(new, image, 'PRINT_IMAGE'), 3)
    if 'v22s_print_image' in result:
        # Keep the caller's animation / illustration guards. Only the looping
        # branch waits for input, clears its own lines and restores both clocks.
        anime = _block(new, kit, 'PRINT_ANIME').replace('CALL PRINT_IMAGE,', 'CALL V22S_PRINT_IMAGE,')
        add(kit, 'PRINT_ANIME', anime, 1, ('v22s_print_image',))

    # The real compositor must bind, including its sprite animation operations.
    # Missing VM support leaves the dependent bundle closed, never text-only.
    resource = 'ERB/リソース作成.ERB'
    compose = 'COMPOSE_SPRITE_30'
    if not package.labels[compose.casefold()]:
        add(resource, compose, _block(new, resource, compose), 0, ('画像合成',))
        if 'v22s_compose_sprite_30' in result:
            pre = _block(new, c1._PATH, c1._PRE).replace('CALL ' + compose, 'CALL V22S_' + compose)
            add(c1._PATH, c1._PRE, pre, 7, ('v22s_compose_sprite_30',))
    # The KFA color resolver is specialized for empty CUSTOM_C. These calls
    # also carry a live HTML color. Return the normalized local value instead of
    # borrowing the caller's FONTCOLOR cell (both sites use DEFAULT_HEX=-1).
    misc = 'ERB/fromEN/MISC.ERB'
    add(misc, 'SPLIT_SINGLE', _block(new, misc, 'SPLIT_SINGLE'))
    add(_UI, 'HEX_TO_HTML_COLOR', _block(new, _UI, 'HEX_TO_HTML_COLOR'))
    check = _block(new, _UI, 'HTMLCCHK')
    check = re.sub(r'(?m)^#DIMS\s+REF\s+COLOR_STR$', '#DIMS DYNAMIC COLOR_STR', check)
    check = check.replace('#FUNCTION\n', '#FUNCTIONS\n').replace('RETURNF 1', 'RETURNF COLOR_STR')
    check = check.replace('RETURNF 0', 'RETURNF HEX_TO_HTML_COLOR()')
    check = check.replace('HEX_TO_HTML_COLOR(', 'V22S_HEX_TO_HTML_COLOR(')
    add(_UI, 'HTMLCCHK', check, required=('v22s_hex_to_html_color',))

    def mixed(path, name, argc, dependencies):
        body = _block(new, path, name).partition('\n[SKIPSTART]')[0].rstrip() + '\n'
        body = re.sub(r"SIF !HTMLCCHK\(FONTCOLOR\)\s+FONTCOLOR '= HEX_TO_HTML_COLOR\(\)",
                      "FONTCOLOR '= HTMLCCHK(FONTCOLOR)", body)
        required = []
        for dep in dependencies:
            target = 'v22s_' + dep.casefold()
            if target not in result:
                return
            body = re.sub(r'(?<!\w)' + re.escape(dep) + r'(?=\s*[(,])', target.upper(), body)
            required.append(target)
        add(path, name, body, argc, required)

    # Resolve the real two-layer/figure helpers before their callers. Never
    # manufacture a portrait, default colour, size or wait for an absent branch.
    figure = _LIBS['背景图片打印']
    for name in ('GET_DEFAULT_IMAGE_FLAGS', 'EXPRESSION_NORMALIZE'):
        add(figure, name, _block(new, figure, name))
    mixed(figure, 'BUILD_XRAY_IMAGE_BLOCK', 3, ())
    mixed(figure, 'QOL_GET_BASE_RESOURCE', 9, ())
    mixed(figure, 'BUILD_MOB_IMAGE_BLOCK', 9, ())
    mixed(figure, 'BUILD_CHARA_IMAGE_BLOCK', 12, ('BUILD_XRAY_IMAGE_BLOCK', 'QOL_GET_BASE_RESOURCE'))
    mixed(figure, 'BUILD_FIGURE_HTML', 9, ('GET_DEFAULT_IMAGE_FLAGS', 'EXPRESSION_NORMALIZE',
                                           'BUILD_MOB_IMAGE_BLOCK', 'BUILD_CHARA_IMAGE_BLOCK'))
    graphics = 'ERB/グラフィック表示ライブラリ/グラフィック表示.ERB'
    mixed(graphics, '画像セット', 10, ())
    mixed(graphics, '画像一斉表示', 4, ())
    for path, name in ((_ORIN, _COLOR), (_OKUU, 'M_KOJO_COLOR_K37')):
        # These two leaf functions consist of a concrete SETCOLOR then E's
        # implicit return. Keep the procedure/return, never guess a default colour.
        body = _block(new, path, name)
        if body and all(line.startswith(('@', '#LOCAL')) or line.lstrip().upper().startswith('SETCOLOR ')
                        for line in body.splitlines()):
            def packed_rgb(m):
                rgb = tuple(int(v) for v in m.groups())
                return 'SETCOLOR 0x%02X%02X%02X' % rgb if max(rgb) <= 255 else m[0]
            body = re.sub(r'(?im)^\s*SETCOLOR\s+(\d+)\s*,\s*(\d+)\s*,\s*(\d+)[ \t]*$', packed_rgb, body)
            add(path, name, body + 'RETURN\n', 0)
    for name in ('IMAGE_KOJO_OVERRIDE', 'IMAGE_CHARA_DISPATCH'):
        mixed(image, name, 5, ())
    mixed(image, 'IMAGE_CHARA_OVERRIDE', 5, ('IMAGE_KOJO_OVERRIDE', 'IMAGE_CHARA_DISPATCH'))

    mixed(_UI, 'RESOLVE_KOJO_COLOR', 2, ('HTMLCCHK',))
    mixed(kit, 'LAYOUT_IMG_TEXT', 6, ())
    mixed(kit, 'IMG_TALK', 6, ('RESOLVE_KOJO_COLOR', 'LAYOUT_IMG_TEXT'))
    figure_dep = ('BUILD_FIGURE_HTML',) if 'v22s_build_figure_html' in result else ()
    mixed(kit, 'QOL_SPTALK', 8, ('SPLIT_SINGLE', 'RESOLVE_KOJO_COLOR', 'HTMLCCHK',
                                  'LAYOUT_IMG_TEXT', 'IMG_TALK') + figure_dep)
    add(kit, 'CONVERT_STR_TO_HTML', _block(new, kit, 'CONVERT_STR_TO_HTML'))
    # Never fold missing settings to false, or silently omit the figure layers.
    bg = '背景图片打印'
    if not package.labels[bg]:
        add(_LIBS[bg], bg, _block(new, _LIBS[bg], bg), 1)
    deps = ('QOL_SPTALK', 'CONVERT_STR_TO_HTML')
    if not package.labels[bg]:
        deps += (bg,)
    mixed(_LIBS['SPTALK'], 'SPTALK', 8, deps)
    return result


def project(raw, requests, held, scope, ports):
    if not (scope.native and scope.engine_ordered and scope.headers_known) or scope.kojo_base:
        return raw, scope
    lines = None
    for row in requests:
        name = row['name'].casefold()
        edges = _SCENES.get((row['actor'], row['author'], row['path'], name))
        if not edges or row['conflict'] or name in held:
            continue
        if lines is None:
            lines = raw.decode('utf-8').split('\n')
        for i in range(row['line'], min(row['end'], len(lines))):
            call = re.match(r'^(\s*)CALL(?:FORM)?\s+([^\s(,;]+)', lines[i], re.I)
            if call and call[2].upper() in edges and 'v22s_' + call[2].casefold() in ports:
                lines[i] = call[1] + 'CALL V22S_' + call[2].upper() + lines[i][call.end():]
    if lines is not None:
        raw = '\n'.join(lines).encode()
    local = {r['name'].casefold(): r for r in requests if r['actor'] == 30 and r['author'] == '映姫様'
             and r['path'] == _LIBRARY and not r['conflict'] and r['name'].casefold() not in held}
    if not local:
        return raw, scope
    enabled = frozenset(k for k, span in _SOUND.items() if k in local
                        and (local[k]['line'], local[k]['end']) == span and local[k]['kind'] == 'auxiliary')
    if enabled:
        scope = SoundSymbols(**{f.name: getattr(scope, f.name) for f in fields(Symbols) if f.init},
                             sound_units=enabled)
    animation = local.get('k30_blow_job_anime')
    if animation and 'v22s_print_anime' in ports and 'v22s_print_image' in ports:
        lines = raw.decode('utf-8').split('\n')
        for i in range(animation['line'], min(animation['end'], len(lines))):
            lines[i] = re.sub(r'^(\s*CALL\s+)(PRINT_ANIME|PRINT_IMAGE)(?=\s*[(,])',
                              r'\1V22S_\2', lines[i])
        raw = '\n'.join(lines).encode()
    row = local.get('k30_sptalk')
    if not row or 'v22s_sptalk' not in ports:
        return raw, scope
    pre = 'v22s_' + c1._PRE.casefold()
    if pre not in ports and c1._KEY not in ports:
        return raw, scope
    lines = raw.decode('utf-8').split('\n')
    for i in range(row['line'], min(row['end'], len(lines))):
        line = lines[i]
        if pre in ports and line.strip() == c1._SITE:
            lines[i] = line.replace(c1._PRE, pre.upper(), 1)
        elif line.strip() == 'CALL SPTALK, 30, 表情, 0, MESSAGE, 1, HTML_COLOR':
            lines[i] = line.replace('CALL SPTALK,', 'CALL V22S_SPTALK,', 1)
        elif line.strip().startswith("HTML_COLOR '= HEX_TO_HTML_COLOR(") and 'v22s_hex_to_html_color' in ports:
            key = 'v22s_hex_to_html_color'
            scope = kc.helper_symbols(scope, [(key, ports[key][1])])
            if key in scope.text_methods:
                lines[i] = line.replace('HEX_TO_HTML_COLOR(', key.upper() + '(', 1)
    return '\n'.join(lines).encode(), scope
