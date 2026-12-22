"""P20: private incoming services. No global labels or new persistent fields.

Before counter_keys: counter_ports.update(prepare(new, scope, package,
    project_in, aliases, counter_ports)) on the baseline lane only.
After wardrobe.project, before physical_spans: group = project(group,
    retained, counter_ports). Leave all checked_edge and closure passes intact.
"""
from dataclasses import replace
import re

from . import kojo_calls as kc, kojo_finish, kojo_wardrobe as wardrobe
from .kojo_finish_a import _block
from .kojo_indices import _read
from .terms import Call, Invalid, Literal, _index_shadowed


_SITES = {
    'add_kiss': frozenset((
        'm_kojo_风神少女_message_com_k29_350_1',
        'm_kojo_风神少女_message_com_k29_352_1',
    )),
    'ctrl_clothes_set': frozenset((
        'm_kojo_event_k30_10',
        'm_kojo_f98s1_message_com_k98_350_1',
        'm_kojo_message_counter_k30_51_1',
        'm_kojo_tpp_message_com_k43_271',
    )),
    'kfa_current_clothes_set': frozenset((
        'm_kojo_event_k139_2',
        'm_kojo_event_k42_2',
        'm_kojo_message_com_k42_350_1',
    )),
    'kfa_doku_km_renew_target': frozenset((
        'chen_angrytalk',
        'm_kojo_moka_message_com_k24_301_1',
        'm_kojo_moka_message_com_k24_302_1',
        'm_kojo_moka_message_com_k24_305_1',
        'm_kojo_moka_message_com_k24_306_1',
        'm_kojo_moka_message_com_k24_307_1',
        'm_kojo_moka_message_com_k24_309_1',
        'm_kojo_moka_message_com_k24_330_1',
        'm_kojo_moka_message_com_k24_410_1',
        'm_kojo_moka_message_com_k24_411_1',
        'm_kojo_moka_message_com_k24_danmaku',
        'm_kojo_moka_message_markcng_k24',
        'm_kojo_moka_spevent_k24_2',
    )),
    'set_firstkiss_background': frozenset((
        'kfd_satomai_talentsetting',
        'kojo_option_k79_result_1',
        'toyohime_settings',
    )),
    'special_firstkiss_cn': frozenset((
        'm_kojo_message_com_k82_352_1',
    )),
}

_OUTFIT = """SIF TCVAR:ARG:911
RETURNF TCVAR:ARG:911
SIF INRANGE(CFLAG:ARG:656, 1, 400) && CFLAG:ARG:656 != 100
RETURNF CFLAG:ARG:656
IF CFLAG:ARG:656 == 100 || CFLAG:ARG:7 == 1000
IF (FLAG:1047 && !TEQUIP:ARG:1) || (!FLAG:1047 && !TEQUIP:ARG:1 && !TEQUIP:ARG:0) || (BATHROOM(CFLAG:ARG:300) && !TFLAG:227)
SIF CFLAG:ARG:610 == 3
RETURNF 64
SIF CFLAG:ARG:609 == 4
RETURNF 55
SIF CFLAG:ARG:609 == 5
RETURNF 66
ENDIF
SIF EQUIP:ARG:15 == 4 && (EQUIP:ARG:16 == 18 || EQUIP:ARG:16 == 4 || EQUIP:ARG:17 == 5)
RETURNF 94
SIF EQUIP:ARG:11 == 21 && EQUIP:ARG:17 == 6
RETURNF 3
SIF EQUIP:ARG:14 == 1 && EQUIP:ARG:18 == 4
RETURNF 4
SIF EQUIP:ARG:11 == 6 && EQUIP:ARG:16 == 18
RETURNF 5
SIF EQUIP:ARG:13 == (GETBIT(TALENT:ARG:2, 0) ? 6 # 0)
RETURNF 8
SIF EQUIP:ARG:11 == 6 && EQUIP:ARG:16 == 16
RETURNF 9
SIF EQUIP:ARG:15 == 4 && EQUIP:ARG:16 == 15
RETURNF 10
SIF EQUIP:ARG:1 == 5 && EQUIP:ARG:15 == 1
RETURNF 12
SIF EQUIP:ARG:1 == 2 && EQUIP:ARG:15 == 4 && EQUIP:ARG:17 == 1
RETURNF 14
SIF EQUIP:ARG:15 == 1 && EQUIP:ARG:16 == 13 && EQUIP:ARG:17 == 4 && EQUIP:ARG:19 == 5
RETURNF 17
SIF EQUIP:ARG:6 == 34
RETURNF 26
SIF EQUIP:ARG:9 == 9
RETURNF 27
SIF EQUIP:ARG:9 == 8
RETURNF 28
SIF EQUIP:ARG:9 == 7
RETURNF 29
SIF EQUIP:ARG:9 == 6
RETURNF 30
SIF EQUIP:ARG:14 == 3
RETURNF 31
SIF EQUIP:ARG:13 == 8
RETURNF 32
SIF EQUIP:ARG:13 == 2
RETURNF 33
SIF EQUIP:ARG:11 == 3 && EQUIP:ARG:16 == 3
RETURNF 34
SIF EQUIP:ARG:15 == 3
RETURNF 35
SIF EQUIP:ARG:2 == 13 && EQUIP:ARG:13 == 8
RETURNF 40
SIF EQUIP:ARG:13 == 13
RETURNF 43
SIF EQUIP:ARG:13 == 20
RETURNF 44
SIF EQUIP:ARG:9 == 2
RETURNF 45
SIF EQUIP:ARG:9 == 3
RETURNF 46
SIF (ARG == 54) && EQUIP:ARG:9 == 14
RETURNF 47
SIF EQUIP:ARG:11 == 12 && EQUIP:ARG:18 == 22
RETURNF 48
SIF EQUIP:ARG:16 == 27
RETURNF 49
SIF EQUIP:ARG:15 == 16 && EQUIP:ARG:16 == 5
RETURNF 50
SIF EQUIP:ARG:13 == 3 && EQUIP:ARG:18 == 0
RETURNF 51
SIF EQUIP:ARG:6 == 31 && EQUIP:ARG:7 == 19
RETURNF 52
SIF EQUIP:ARG:6 == 32 && EQUIP:ARG:7 == 20
RETURNF 53
SIF EQUIP:ARG:5 == 1 && EQUIP:ARG:7 == 2
RETURNF 54
SIF EQUIP:ARG:9 == 4
RETURNF 55
SIF EQUIP:ARG:13 == 10
RETURNF 56
SIF EQUIP:ARG:15 == (GETBIT(TALENT:ARG:2, 0) ? 13 # 0)
RETURNF 57
SIF EQUIP:ARG:2 == 22 && EQUIP:ARG:15 == (GETBIT(TALENT:ARG:2, 0) ? 7 # 0)
RETURNF 58
SIF EQUIP:ARG:14 == 7
RETURNF 59
SIF EQUIP:ARG:6 == 0 && EQUIP:ARG:7 == 0 && EQUIP:ARG:11 == 0 && EQUIP:ARG:15 == 0 && EQUIP:ARG:16 == 13
RETURNF 60
SIF EQUIP:ARG:13 == 16
RETURNF 61
SIF EQUIP:ARG:16 == 20
RETURNF 62
SIF EQUIP:ARG:13 == 9
RETURNF 63
SIF EQUIP:ARG:10 == 3
RETURNF 64
SIF EQUIP:ARG:11 == 6 && EQUIP:ARG:14 == 8 && EQUIP:ARG:18 == 17
RETURNF 65
SIF EQUIP:ARG:9 == 5
RETURNF 66
SIF EQUIP:ARG:13 == 7
RETURNF 67
SIF EQUIP:ARG:14 == 4
RETURNF 68
SIF EQUIP:ARG:14 == 6
RETURNF 69
SIF EQUIP:ARG:2 == 10 && EQUIP:ARG:11 == 10 && EQUIP:ARG:18 == 14
RETURNF 70
SIF EQUIP:ARG:14 == 1 && EQUIP:ARG:22 == 1
RETURNF 71
SIF EQUIP:ARG:15 == 1 && EQUIP:ARG:16 == 16
RETURNF 72
SIF EQUIP:ARG:13 == 4
RETURNF 73
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:17 == 2
RETURNF 74
SIF EQUIP:ARG:1 == 14 && EQUIP:ARG:14 == 1
RETURNF 75
SIF EQUIP:ARG:13 == 3 && EQUIP:ARG:18 == 18
RETURNF 76
SIF EQUIP:ARG:13 == 18
RETURNF 77
SIF EQUIP:ARG:15 == 11 && EQUIP:ARG:16 == 24
RETURNF 78
SIF EQUIP:ARG:11 == 4 && EQUIP:ARG:16 == 6
RETURNF 79
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:17 == 4
RETURNF 80
SIF EQUIP:ARG:11 == 9 && EQUIP:ARG:16 == 11
RETURNF 81
SIF EQUIP:ARG:14 == 10
RETURNF 82
SIF EQUIP:ARG:14 == 9
RETURNF 83
SIF EQUIP:ARG:15 == 16 && EQUIP:ARG:16 == 13
RETURNF 84
SIF EQUIP:ARG:11 == 21 && EQUIP:ARG:16 == 13 && EQUIP:ARG:18 == 14
RETURNF 85
SIF EQUIP:ARG:15 == 12 && EQUIP:ARG:16 == 29
RETURNF 86
SIF EQUIP:ARG:10 == 7
RETURNF 87
SIF EQUIP:ARG:11 == 7 && EQUIP:ARG:16 == 7
RETURNF 88
SIF EQUIP:ARG:1 == 7 && EQUIP:ARG:14 == 1
RETURNF 89
SIF EQUIP:ARG:14 == 1 && EQUIP:ARG:18 == 16
RETURNF 90
SIF EQUIP:ARG:11 == 14 && EQUIP:ARG:16 == 30
RETURNF 91
SIF EQUIP:ARG:14 == 91
RETURNF 92
SIF EQUIP:ARG:7 == 13
RETURNF 93
SIF EQUIP:ARG:15 == 4 && EQUIP:ARG:16 == 18
RETURNF 94
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:16 == 32
RETURNF 95
SIF EQUIP:ARG:11 == 4 && EQUIP:ARG:16 == 31
RETURNF 96
SIF EQUIP:ARG:13 == 21
RETURNF 97
SIF EQUIP:ARG:13 == 24
RETURNF 98
SIF EQUIP:ARG:13 == 26
RETURNF 99
SIF EQUIP:ARG:14 == 92
RETURNF 101
SIF EQUIP:ARG:15 == 2 && EQUIP:ARG:18 == 24
RETURNF 102
SIF EQUIP:ARG:16 == 33
RETURNF 103
SIF EQUIP:ARG:9 == 1
RETURNF 104
SIF EQUIP:ARG:13 == 14
RETURNF 105
SIF EQUIP:ARG:10 == 1
RETURNF 106
SIF EQUIP:ARG:13 == 30
RETURNF 107
SIF EQUIP:ARG:11 == 21 && EQUIP:ARG:17 == 6 && EQUIP:ARG:18 == 14
RETURNF 108
SIF EQUIP:ARG:13 == 31
RETURNF 109
SIF EQUIP:ARG:13 == 32
RETURNF 110
SIF EQUIP:ARG:13 == 33
RETURNF 111
SIF EQUIP:ARG:13 == 25
RETURNF 112
SIF EQUIP:ARG:13 == 34
RETURNF 113
SIF EQUIP:ARG:1 == 18 && EQUIP:ARG:7 == 22
RETURNF 120
SIF EQUIP:ARG:9 == 12
RETURNF 121
SIF EQUIP:ARG:15 == 12 && EQUIP:ARG:18 == 20
RETURNF 122
SIF EQUIP:ARG:9 == 13
RETURNF 123
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:16 == 26
RETURNF 124
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:16 == 25
RETURNF 125
SIF EQUIP:ARG:10 == 4
RETURNF 126
SIF EQUIP:ARG:10 == 5
RETURNF 127
SIF EQUIP:ARG:14 == 11
RETURNF 128
SIF EQUIP:ARG:13 == 22
RETURNF 129
SIF EQUIP:ARG:10 == 6
RETURNF 130
SIF EQUIP:ARG:9 == 15
RETURNF 131
SIF EQUIP:ARG:15 == 15 && EQUIP:ARG:16 == 28
RETURNF 132
SIF EQUIP:ARG:9 == 16
RETURNF 133
SIF EQUIP:ARG:10 == 1 && EQUIP:ARG:11 == 13 && EQUIP:ARG:18 == 23
RETURNF 134
SIF EQUIP:ARG:15 == 18
RETURNF 135
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:16 == 35
RETURNF 136
SIF EQUIP:ARG:13 == 28
RETURNF 137
SIF EQUIP:ARG:13 == 29
RETURNF 138
SIF EQUIP:ARG:15 == 19 && EQUIP:ARG:16 == 36
RETURNF 139
SIF EQUIP:ARG:13 == 37
RETURNF 141
SIF EQUIP:ARG:9 == 17
RETURNF 142
SIF EQUIP:ARG:9 == 18
RETURNF 143
SIF EQUIP:ARG:6 == 31 && EQUIP:ARG:7 == 24
RETURNF 144
SIF EQUIP:ARG:13 == 38
RETURNF 145
SIF EQUIP:ARG:13 == 44
RETURNF 146
SIF EQUIP:ARG:13 == 39
RETURNF 147
SIF EQUIP:ARG:13 == 40
RETURNF 148
SIF EQUIP:ARG:13 == 41
RETURNF 149
SIF EQUIP:ARG:17 == 1 && EQUIP:ARG:18 == 16
RETURNF 150
SIF EQUIP:ARG:2 == 133 && EQUIP:ARG:13 == 42
RETURNF 151
SIF EQUIP:ARG:10 == 8
RETURNF 152
SIF EQUIP:ARG:13 == 43
RETURNF 153
SIF EQUIP:ARG:16 == 37
RETURNF 154
SIF EQUIP:ARG:9 == 19
RETURNF 155
SIF EQUIP:ARG:13 == 45
RETURNF 156
SIF EQUIP:ARG:13 == 23 && EQUIP:ARG:18 == 26
RETURNF 157
SIF EQUIP:ARG:13 == 46
RETURNF 158
SIF EQUIP:ARG:9 == 20
RETURNF 159
SIF EQUIP:ARG:13 == 47
RETURNF 160
SIF EQUIP:ARG:14 == 93 && EQUIP:ARG:22 == 1
RETURNF 161
SIF EQUIP:ARG:13 == 48
RETURNF 162
SIF EQUIP:ARG:13 == 49
RETURNF 163
SIF EQUIP:ARG:13 == 50
RETURNF 164
SIF EQUIP:ARG:11 == 23 && EQUIP:ARG:16 == 29
RETURNF 165
SIF EQUIP:ARG:13 == 51
RETURNF 166
SIF EQUIP:ARG:13 == 52
RETURNF 167
SIF EQUIP:ARG:15 == 14 && EQUIP:ARG:16 == 38
RETURNF 168
SIF EQUIP:ARG:14 == 94
RETURNF 169
SIF EQUIP:ARG:13 == 53
RETURNF 170
SIF EQUIP:ARG:13 == 54
RETURNF 171
ENDIF
RETURNF CFLAG:ARG:7
"""

_DOKU = 'ERB/魔改内容/DokuToolLib/DOKU_MINI_TOOL.ERB'
_BACKGROUND = 'ERB/魔改内容/Misc.ERB'
_SPECIAL = 'ERB/fromEN/Virgin_Process.ERB'
_CURRENT = 'ERB/魔改内容/qol/qol_CLOTHES.ERB'
_MODES = ('現在衣装の変更_全裸', '現在衣装の変更_下着姿')


def _body(new, path, name):
    return _block(_read(new, path).decode('utf-8-sig').replace('\r\n', '\n'), name)


def _control(new):
    source = _body(new, wardrobe.CLOTH, 'CTRL_CLOTHES_SET')
    # Only these literal modes can reach this two-argument specialization.
    # Keep the descending loop, time-stop exception and the live selector.
    arms = []
    for mode in _MODES:
        arm = re.search(r'(?ms)^CASE "' + mode + r'"\n.*?(?=^CASE |^ENDSELECT)', source)
        if not arm:
            raise Invalid('tail-clothes-mode')
        arms.append(arm[0])
    body = ''.join(arms).replace('FLAG:時間停止', 'FLAG:70').replace(':靴', ':3')
    body = body.replace(':帽子', ':2').replace(':上半身着衣状況', ':1').replace(':上衣脱衣完毕', ':5')
    # KOJO_ACTIVE_INFO must resolve via checked_edge, so the constant TRY's
    # missing-target catch is unreachable. The optional author TRY stays live.
    if 'TRYCCALLFORM KOJO_ACTIVE_INFO(C_ID)\n\tTRYCALLFORM CTRL_CLOTHES_SET_K{C_ID}%RESULTS%\nCATCH\nENDCATCH' not in source:
        raise Invalid('tail-clothes-selector')
    return ('@KFT_CTRL_CLOTHES_SET(C_ID, TYPE)\n#LOCALSIZE 1\n#LOCALSSIZE 1\n'
            '#DIM C_ID\n#DIMS TYPE\nSELECTCASE TYPE\n' + body + 'ENDSELECT\n'
            'CALL KOJO_ACTIVE_INFO(C_ID)\nTRYCALLFORM CTRL_CLOTHES_SET_K{C_ID}%RESULTS%\n')


def _kiss(new, path, label):
    body = _body(new, path, label).replace('@' + label + '(', '@KFT_' + label + '(')
    for tag, n in (('初吻丧失纪念日', 510), ('初吻丧失互动对象', 511), ('初吻丧失目标对象', 512),
                   ('初吻位置', 40), ('初吻丧失履历', 45), ('キス未経験', 6), ('约会中', 12), ('現在位置', 300)):
        body = body.replace(':' + tag, ':' + str(n))
    # Same home map contract as kojo_relations.script, not truthiness of map ID.
    body = re.sub(r'CHK_DATENOW\((CFLAG:(?:ARG|MASTER):12)\)', r'(\1 != MAIN_MAP)', body)
    return body.replace('CALL SET_FIRSTKISS(', 'CALL KJ98_FIRSTKISS(')


def prepare(new, scope, package, project_in, aliases, counter_ports):
    if package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base or not scope.headers_known:
        return {}
    # M98 definitions already belong to leaves. Only rename the typed calls,
    # preserving their full operands and every numbered reaction procedure.
    names = {k.casefold(): 'm98_' + k.casefold() for k in (*wardrobe.SHOW, 'PANTSNAME')}
    for key, (path, raw, unit) in tuple(counter_ports.items()):
        if key.startswith('kfr_'):
            revised, = wardrobe.project((unit,), names)
            if revised is not unit:
                counter_ports[key] = path, raw, revised

    result = {}
    def add(path, key, body, arity, method=False):
        if (not body or package.labels[key] or package.declarations[key.upper()] or key in counter_ports
                or _index_shadowed(key.upper(), scope)):
            return
        raw = body.encode()
        view = kc.helper_symbols(scope, [(key, raw)]) if method else scope
        if method and key not in view.methods:
            return
        group = project_in(raw, folder=path.rpartition('/')[0], aliases=dict(aliases), symbols=view)
        if len(group) != 1:
            return
        u, = group
        if (u.name != key or bool(u.method) != method or len(u.params) != arity or u.prefix_calls
                or not kc.auxiliary_frame(u)):
            return
        result[key] = path + '#' + key, raw, u

    # The original routine still handles zero, saves/restores FLAG:7 and
    # writes TFLAG:104 from the post-event TARGET. KFE owns EVENT dispatch.
    doku = _body(new, _DOKU, 'DOKU_KM_RENEW_TARGET')
    event = 'CALL KOJO_MESSAGE_SEND("EVENT",666666, ARG,-1,-1)'
    if doku.count(event) == 1 and doku.count('KOJO_MESSAGE_SEND') == 1:
        doku = doku.replace('@DOKU_KM_RENEW_TARGET(', '@KFT_DOKU_KM_RENEW_TARGET(')
        add(_DOKU, 'kft_doku_km_renew_target', doku.replace(event, event.replace('KOJO_MESSAGE_SEND', 'KFE_SEND')), 1)
    add(wardrobe.CLOTH, 'kft_ctrl_clothes_set', _control(new), 2)
    add(_BACKGROUND, 'kft_set_firstkiss_background', _kiss(new, _BACKGROUND, 'SET_FIRSTKISS_BACKGROUND'), 2)
    add(_SPECIAL, 'kft_special_firstkiss_cn', _kiss(new, _SPECIAL, 'SPECIAL_FIRSTKISS_CN'), 2)
    if _OUTFIT:
        add(_CURRENT, 'kft_current_clothes_set',
            '@KFT_CURRENT_CLOTHES_SET(ARG)\n#LOCALSIZE 1\n#LOCALSSIZE 1\n#FUNCTION\n' + _OUTFIT, 1, True)
    return result


def project(group, retained, ports):
    """Incoming runtime names only; no change to previous or unproven calls."""
    def one(unit):
        if unit.issues or unit.name in retained:
            return unit
        aliases = {}
        for name, allowed in _SITES.items():
            if unit.name not in allowed:
                continue
            target = 'kj98_add_kiss' if name == 'add_kiss' else 'kft_' + name.removeprefix('kfa_')
            if target not in ports and name != 'add_kiss':
                continue
            if name == 'ctrl_clothes_set':
                sites = [o for o in unit.ops if type(o.value) is Call and o.value.name == name]
                if not sites or any(o.kind != 'call' or o.exact_target or len(o.value.args) != 2
                        or not isinstance(o.value.args[1], Literal) or o.value.args[1].text not in _MODES for o in sites):
                    continue
            aliases[name] = target
        if not aliases:
            return unit
        revised, = kojo_finish.project_calls((unit,), aliases, retained)
        return revised
    return tuple(map(one, group))
